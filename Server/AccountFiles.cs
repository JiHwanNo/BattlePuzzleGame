using System.Security.Cryptography;
using System.Text.Json;

namespace PuzzleGame.Server;

/// <summary>한 요청이 읽은 확정본과 그 요청에서만 변경할 판정용 사본을 관리한다.</summary>
internal sealed class AccountFiles : IProgressSession
{
    private static readonly byte[] Creating = "{\"Creating\":true}"u8.ToArray();
    /// <summary>영역별 두 파일 중 확정된 번호와 내용 검사용 해시다.</summary>
    private sealed record Part(int Slot, string Digest);

    /// <summary>각 영역의 확정본과 재전송 응답에 필요한 공통 정보만 마지막에 교체한다.</summary>
    private sealed record Manifest(int Format, string Uid, long Revision, string LastRequest, string LastKind,
        int LastFirst, int LastSecond, bool LastOption, long LastSeen, long TickAt, Grant[] Rewards, ulong PuzzleGold,
        Guid HistoryId, int HistoryPages, Part User, Part Inventory, Part Defense, Part Recent, long IdleSince = 0,
        int LastDefenseSeconds = 0, ReplayPublication[]? PendingReplays = null, ActionReceipt? Receipt = null);

    private readonly string _path;
    private readonly HistoryArchive _history;
    private readonly Dictionary<LobbyCard, Guid> _ids = new Dictionary<LobbyCard, Guid>();
    private readonly List<(string Path, long Length, DateTime Modified)> _stamps = [];
    private Manifest? _saved;
    private UserData? _user;
    private InventoryData? _inventory;
    private int _eventCount;
    public bool IsLegacy { get; private set; }
    public Account? State { get; private set; }
    /// <summary>DB 이전 시 확정된 소유 카드와 전장 상태의 연결 번호를 보존한다.</summary>
    internal Dictionary<LobbyCard, Guid> CopyCardIds() => new Dictionary<LobbyCard, Guid>(_ids);

    internal ActionReceipt? CurrentReceipt => _saved?.Receipt;
    public ReplayPublication[] PendingReplays => _saved?.PendingReplays ?? [];

    /// <summary>한 계정의 확정 파일 <paramref name="path"/>과 보관 이력 <paramref name="history"/>를 연결한다.</summary>
    internal AccountFiles(string path, HistoryArchive history)
    {
        _path = path;
        _history = history;
    }

    /// <summary>보관한 이력을 <paramref name="offset"/>부터 최대 <paramref name="limit"/>건 조회한다.</summary>
    public Task<List<History>> ReadHistoryAsync(int offset, int limit) => _history.ReadAsync(State!, offset, limit);

    /// <summary>보관한 완주 이력에서 <paramref name="recordId"/>를 찾는다.</summary>
    public Task<bool> ContainsRecordAsync(string recordId) => _history.ContainsRecordAsync(State!, recordId);

    /// <summary>같은 디렉터리에 파일이 몰리지 않도록 <paramref name="id"/>의 앞 두 자리로 나눈다.</summary>
    private string ReceiptPath(Guid id)
    {
        string key = id.ToString("N");
        return Path.Combine(Path.GetDirectoryName(_path)!, "Receipts", key[..2], key + ".json");
    }

    /// <summary>확정 파일의 최신 영수증과 이전에 보관한 <paramref name="id"/>의 영수증을 확인한다.</summary>
    public async Task<ActionReceipt?> FindReceiptAsync(Guid id)
    {
        if (_saved?.Receipt?.Id == id)
        {
            return _saved.Receipt;
        }
        try
        {
            await using FileStream stream = File.OpenRead(ReceiptPath(id));
            return await JsonSerializer.DeserializeAsync<ActionReceipt>(stream, GameRules.Fields)
                ?? throw new InvalidDataException("보관된 영수증이 비었습니다.");
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary><paramref name="name"/> 영역의 <paramref name="slot"/>번 파일 경로를 구한다.</summary>
    private string PartPath(string name, int slot) => Path.Combine(Path.GetDirectoryName(_path)!, $"{name}.{slot}.json");

    /// <summary><paramref name="name"/>의 확정본 <paramref name="part"/>을 검증하고 <paramref name="options"/>로 읽는다.</summary>
    private async Task<T> ReadPartAsync<T>(string name, Part part, JsonSerializerOptions? options = null) where T : class
    {
        byte[] bytes = await File.ReadAllBytesAsync(PartPath(name, part.Slot));
        if (Convert.ToHexString(SHA256.HashData(bytes)) != part.Digest)
        {
            throw new InvalidDataException("저장 영역 내용 불일치");
        }
        return JsonSerializer.Deserialize<T>(bytes, options ?? GameRules.Fields)
            ?? throw new InvalidDataException("저장 영역이 비어 있습니다.");
    }

    /// <summary><paramref name="query"/> 조회에 필요한 영역을 읽는다. 변경 요청은 전체를 복원하고 기존 단일 저장본도 지원한다.</summary>
    public async Task LoadAsync(string? query)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(_path);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            // 확정 파일만 잃어버린 계정을 새 계정으로 덮어쓰지 않는다.
            if (File.Exists(_path + ".legacy") || File.Exists(_path + ".next") ||
                Directory.Exists(Path.Combine(Path.GetDirectoryName(_path)!, "History")) ||
                Directory.Exists(Path.Combine(Path.GetDirectoryName(_path)!, "Receipts")) ||
                HasPart("user") || HasPart("inventory") || HasPart("defense") || HasPart("recent"))
            {
                throw new InvalidDataException("기존 계정의 확정 파일이 없습니다.");
            }
            return;
        }
        if (bytes.AsSpan().SequenceEqual(Creating))
        {
            return;
        }
        using JsonDocument document = JsonDocument.Parse(bytes);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("계정 저장 형식 오류");
        }
        if (document.RootElement.TryGetProperty("Format", out _))
        {
            _saved = document.RootElement.Deserialize<Manifest>(GameRules.Fields);
            if (_saved == null || _saved.Format != 1 || _saved.User is not { Slot: 0 or 1 } ||
                _saved.Inventory is not { Slot: 0 or 1 } || _saved.Defense is not { Slot: 0 or 1 } ||
                _saved.Recent is not { Slot: 0 or 1 } || _saved.Rewards == null)
            {
                throw new InvalidDataException("저장 영역 정보 오류");
            }
            if (_saved.Receipt != null)
            {
                if (!Guid.TryParseExact(_saved.LastRequest, "N", out Guid request) || _saved.Receipt.Revision != _saved.Revision)
                {
                    throw new InvalidDataException("확정본의 영수증 번호가 잘못됐습니다.");
                }
                _saved.Receipt.Validate(_saved.Uid, request, _saved.Revision);
            }
            State = await RestoreAsync(_saved, query);
        }
        else
        {
            IsLegacy = true;
            State = document.RootElement.Deserialize<Account>(GameRules.Fields);
        }
        if (State == null || State.Board == null || State.Revision < 1 || State.Events == null ||
            State.PaidGold > State.Board.Gold || State.FreeDia > ulong.MaxValue - State.PaidDia ||
            State.ExtraLives > ulong.MaxValue - PlayerLives.Capacity || State.HistoryPages < 0 || State.HistoryPages > int.MaxValue / HistoryArchive.PageSize ||
            (State.HistoryPages > 0 && State.HistoryId == Guid.Empty))
        {
            throw new InvalidDataException("계정 저장 형식 오류");
        }
        _eventCount = State.Events.Count;
    }

    /// <summary><paramref name="name"/> 영역의 파일이 하나라도 남아 있는지 검사한다.</summary>
    private bool HasPart(string name) => File.Exists(PartPath(name, 0)) || File.Exists(PartPath(name, 1));

    /// <summary><paramref name="saved"/>가 가리키는 파일만 사용해 <paramref name="query"/>에 필요한 공용 모델을 만든다.</summary>
    private async Task<Account> RestoreAsync(Manifest saved, string? query)
    {
        DefenseData? defense = null;
        if (query is null or "progress" or "cards" or "snapshot" or "session")
        {
            defense = await ReadPartAsync<DefenseData>("defense", saved.Defense, DefenseData.Fields);
            if (defense.Board == null || defense.States == null)
            {
                throw new InvalidDataException("전장 정보 누락");
            }
        }
        Account account = new Account
        {
            Uid = saved.Uid, Board = defense?.Board ?? new LobbyDefenseBoard.Progress(),
            Revision = saved.Revision, LastRequest = saved.LastRequest, LastKind = saved.LastKind,
            LastFirst = saved.LastFirst, LastSecond = saved.LastSecond, LastOption = saved.LastOption,
            LastSeen = saved.LastSeen, IdleSince = saved.IdleSince, LastDefenseSeconds = saved.LastDefenseSeconds,
            TickAt = saved.TickAt, Rewards = saved.Rewards, PuzzleGold = saved.PuzzleGold,
            HistoryId = saved.HistoryId, HistoryPages = saved.HistoryPages
        };
        if (query is not ("cards" or "history"))
        {
            _user = await ReadPartAsync<UserData>("user", saved.User);
            _user.Restore(account);
        }
        if (query is null or "cards" or "snapshot")
        {
            _inventory = await ReadPartAsync<InventoryData>("inventory", saved.Inventory);
            _inventory.Restore(account, _ids, defense!.States);
        }
        if (query is null or "history")
        {
            account.Events = await ReadPartAsync<List<History>>("recent", saved.Recent);
        }
        return account;
    }

    /// <summary><paramref name="value"/>를 <paramref name="options"/>로 변환하고 <paramref name="previous"/>와 다를 때만
    /// <paramref name="name"/>의 비활성 파일에 기록한다.</summary>
    private async Task<Part> StageAsync<T>(string name, Part? previous, T value, JsonSerializerOptions? options = null)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, options ?? GameRules.Fields);
        string digest = Convert.ToHexString(SHA256.HashData(bytes));
        if (previous?.Digest == digest)
        {
            return previous;
        }
        int slot = previous?.Slot == 0 ? 1 : 0;
        await File.WriteAllBytesAsync(PartPath(name, slot), bytes);
        return new Part(slot, digest);
    }

    /// <summary><paramref name="account"/>의 변경 번호와 <paramref name="pendingReplays"/>, <paramref name="receipt"/>를 함께 확정한다.</summary>
    public async Task SaveAsync(Account account, ReplayPublication[] pendingReplays, ActionReceipt receipt)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // 이미 확정된 영수증만 따로 보관한다. 다음 확정본 교체가 실패해도 미승인 요청은 노출되지 않는다.
        if (_saved?.Receipt is ActionReceipt previous)
        {
            string path = ReceiptPath(previous.Id);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await AccountStore.WriteAsync(path, previous);
        }
        await _history.ArchiveAsync(account);
        // 첫 생성 도중 중단된 경우에만 미확정 영역 파일을 다시 쓸 수 있게 한다.
        if (_saved == null && !IsLegacy && !File.Exists(_path))
        {
            await File.WriteAllBytesAsync(_path + ".creating", Creating);
            File.Move(_path + ".creating", _path);
        }
        UserData current = UserData.Capture(account);
        Part user = _saved != null && current == _user ? _saved.User :
            await StageAsync("user", _saved?.User, current);
        _user = current;
        bool migratedHealth = _inventory != null && _inventory.RecoveryVersion != account.Board.RecoveryVersion;
        Part inventory;
        if (_saved != null && _inventory!.Matches(account, _ids))
        {
            inventory = _saved.Inventory;
        }
        else
        {
            _inventory = InventoryData.Capture(account, _ids);
            inventory = await StageAsync("inventory", _saved?.Inventory, _inventory);
        }
        // 함께 처리한 전투가 없는 접속 확인과 팩 요청만 기존 전장 파일을 재사용한다.
        Part defense = _saved != null && !migratedHealth && account.LastDefenseSeconds == 0 && (account.LastKind == "heartbeat" || CardPack.IsCommand(account.LastKind))
            ? _saved.Defense
            : await StageAsync("defense", _saved?.Defense, DefenseData.Capture(account.Board, _ids), DefenseData.Fields);
        // 이력은 뒤에 추가하거나 묶음으로 옮기기만 한다.
        Part recent = _saved != null && _eventCount == account.Events.Count && _saved.HistoryPages == account.HistoryPages
            ? _saved.Recent : await StageAsync("recent", _saved?.Recent, account.Events);
        Manifest next = new Manifest(1, account.Uid, account.Revision, account.LastRequest, account.LastKind,
            account.LastFirst, account.LastSecond, account.LastOption, account.LastSeen, account.TickAt,
            account.Rewards, account.PuzzleGold,
            account.HistoryId, account.HistoryPages, user, inventory, defense, recent, account.IdleSince, account.LastDefenseSeconds,
            pendingReplays.Length == 0 ? null : pendingReplays, receipt);
        if (IsLegacy)
        {
            await File.WriteAllBytesAsync(_path + ".next", JsonSerializer.SerializeToUtf8Bytes(next, GameRules.Fields));
            File.Replace(_path + ".next", _path, _path + ".legacy");
            IsLegacy = false;
        }
        else
        {
            await AccountStore.WriteAsync(_path, next);
        }
        _saved = next;
        State = account;
        _eventCount = account.Events.Count;
    }

    /// <summary>변경 번호와 거래 결과는 유지하고 게시가 끝난 <paramref name="publication"/>만 대기 목록에서 지운다.</summary>
    public async Task MarkPublishedAsync(ReplayPublication publication)
    {
        ReplayPublication[] remaining = Array.FindAll(PendingReplays, item => item.RecordId != publication.RecordId);
        Manifest next = _saved! with { PendingReplays = remaining.Length == 0 ? null : remaining };
        await AccountStore.WriteAsync(_path, next);
        _saved = next;
    }

    /// <summary>연속 전투에서 재사용할 확정본의 크기와 시각을 기억한다.</summary>
    internal void RememberFiles()
    {
        _stamps.Clear();
        Remember(_path);
        Remember(PartPath("user", _saved!.User.Slot));
        Remember(PartPath("inventory", _saved.Inventory.Slot));
        Remember(PartPath("defense", _saved.Defense.Slot));
        Remember(PartPath("recent", _saved.Recent.Slot));
    }

    /// <summary>확정된 <paramref name="path"/>의 파일 정보를 기록한다.</summary>
    private void Remember(string path)
    {
        FileInfo file = new FileInfo(path);
        _stamps.Add((path, file.Length, file.LastWriteTimeUtc));
    }

    /// <summary>계정 파일이 하나라도 외부에서 교체됐으면 직전 전투 사본을 폐기한다.</summary>
    internal bool Unchanged()
    {
        foreach ((string path, long length, DateTime modified) in _stamps)
        {
            FileInfo file = new FileInfo(path);
            if (!file.Exists || file.Length != length || file.LastWriteTimeUtc != modified)
            {
                return false;
            }
        }
        return true;
    }
}
