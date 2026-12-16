using System.Text.Json;
using System.Text.Json.Nodes;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>단일 테스트 계정의 행동을 순차 처리하고 계정·카드·진행·기록을 한 번에 교체한다.</summary>
internal sealed class AccountStore
{
    private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
    private readonly LocalProfileStore _profiles;
    private readonly ProgressActions _actions;
    private readonly GameRules _rules;
    private readonly string _path;
    private readonly ILogger<AccountStore> _log;
    private Account? _lastTick;
    private DateTime _tickWriteTime;
    private long _tickFileSize;

    /// <summary><paramref name="environment"/>의 저장 경로와 <paramref name="profiles"/> 기본 정보, <paramref name="actions"/> 처리기, 데이터 버전을 대조할 <paramref name="rules"/>, <paramref name="log"/>를 연결한다.</summary>
    public AccountStore(IHostEnvironment environment, LocalProfileStore profiles, ProgressActions actions, GameRules rules, ILogger<AccountStore> log)
    {
        _path = Path.Combine(environment.ContentRootPath, "App_Data", "progress.json");
        _profiles = profiles;
        _actions = actions;
        _rules = rules;
        _log = log;
    }

    /// <summary>조회 <paramref name="request"/>와 선택적 <paramref name="command"/>를 순서대로 처리한다.</summary>
    internal async Task<IResult> Handle(HttpRequest request, Command? command)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        await _gate.WaitAsync();
        try
        {
            PlayerProfile? profile = await _profiles.ReadAsync();
            if (profile == null)
            {
                return Results.StatusCode(503);
            }
            Account? account = command == null ? null : TakeTickState(command);
            if (account == null && File.Exists(_path))
            {
                account = JsonSerializer.Deserialize<Account>(await File.ReadAllTextAsync(_path), GameRules.Fields);
                if (account == null || account.Board == null || account.Revision < 1)
                {
                    return Results.StatusCode(503);
                }
            }
            if (account != null && account.Uid != profile.Uid)
            {
                return Results.StatusCode(503);
            }
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (command == null)
            {
                return Read(request.Path.Value!, account, profile, now);
            }
            return await Commit(command, profile, account, now);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
        {
            _log.LogWarning("진행도 저장소 오류 {Type}", error.GetType().Name);
            return Results.StatusCode(503);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>기본 정보 <paramref name="profile"/>와 진행도 <paramref name="account"/>에서 <paramref name="path"/>의 항목만 <paramref name="now"/> 기준으로 읽는다.</summary>
    private static IResult Read(string path, Account? account, PlayerProfile profile, long now)
    {
        if (path == "/user/identity")
        {
            if (account == null)
            {
                return Results.Ok(new { profile.Uid, profile.Nickname, profile.FreeGold, profile.PaidGold,
                    profile.FreeDia, profile.PaidDia, lives = PlayerLives.Capacity, fullAtUtc = 0, nextLifeAtUtc = 0, serverUtc = now, revision = 0 });
            }
            return Results.Ok(account.Identity(profile, now));
        }
        if (account == null)
        {
            return Results.Conflict();
        }
        if (path == "/user/replays")
        {
            return Results.Ok(new { account.Revision, account.Records });
        }
        if (path == "/user/history")
        {
            return Results.Ok(new { account.Revision, account.Events });
        }
        // Unity JsonUtility의 필드 이름을 보존한다. 잔액과 정산 기준은 별도의 서버 전용 값이다.
        JsonObject board = JsonSerializer.SerializeToNode(account.Board, GameRules.Fields)!.AsObject();
        JsonObject cards = new JsonObject();
        foreach (string key in new[] { "Cards", nameof(LobbyDefenseBoard.Progress.CardPoints), nameof(LobbyDefenseBoard.Progress.AllCardPoint) })
        {
            JsonNode? value = board[key];
            board.Remove(key);
            cards[key] = value;
        }
        if (path == "/user/cards")
        {
            return Results.Ok(new { account.Revision, inventory = cards });
        }
        foreach (string key in new[] { "Gold", "HasAwayBaseline", "AccountedAwaySeconds", "PendingPuzzleFrames", "IdleRemainder" })
        {
            board.Remove(key);
        }
        return Results.Ok(new { account.Revision, account.Motion, defense = board });
    }

    /// <summary>쓰기 잠금 안에서 <paramref name="command"/>가 연속 전투 요청이면 직전에 저장한 계정을 한 번만 넘긴다.</summary>
    private Account? TakeTickState(Command command)
    {
        // 다음 판정 중 거부되거나 저장에 실패해도 변경된 사본을 다시 쓰지 않는다.
        Account? saved = _lastTick;
        _lastTick = null;
        if (saved == null || command.Kind != "tick" || saved.Revision != command.Revision || saved.Uid != command.Uid)
        {
            return null;
        }
        FileInfo file = new FileInfo(_path);
        if (!file.Exists || file.LastWriteTimeUtc != _tickWriteTime || file.Length != _tickFileSize)
        {
            return null;
        }
        return saved;
    }

    /// <summary><paramref name="cmd"/>를 <paramref name="profile"/>의 <paramref name="account"/> 사본에 적용하고 <paramref name="now"/> 기준으로 한 번만 확정한다.</summary>
    private async Task<IResult> Commit(Command cmd, PlayerProfile profile, Account? account, long now)
    {
        if (cmd.Uid != profile.Uid || !Guid.TryParseExact(cmd.RequestId, "N", out _) || string.IsNullOrEmpty(cmd.Kind))
        {
            return Results.BadRequest();
        }
        if (account != null && account.LastRequest == cmd.RequestId && account.LastKind == cmd.Kind && account.Revision == cmd.Revision + 1)
        {
            return Receipt(account, profile, now);
        }
        // 클라이언트가 다른 게임 데이터로 예측한 행동은 판정하지 않고 데이터부터 맞추게 한다. 이미 확정한 요청의 재전송은 위에서 그대로 답한다.
        if (cmd.Data != _rules.DataVersion)
        {
            return Results.StatusCode(412);
        }
        if (cmd.Revision != (account?.Revision ?? 0) || (account == null && cmd.Kind != "open"))
        {
            return Results.Conflict();
        }
        try
        {
            if (account == null)
            {
                account = _actions.Create(profile, cmd, now);
            }
            else if (!string.IsNullOrEmpty(cmd.LegacyBoard) || cmd.LegacyRecords?.Length > 0)
            {
                return Results.BadRequest();
            }
            if (!_actions.Apply(account, cmd, now))
            {
                return Results.UnprocessableEntity();
            }
        }
        catch (Exception error) when (error is InvalidDataException or JsonException or ArgumentException or OverflowException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            _log.LogWarning("진행 요청 거부 {Type}", error.GetType().Name);
            return Results.UnprocessableEntity();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temp = _path + ".next";
        await File.WriteAllBytesAsync(temp, JsonSerializer.SerializeToUtf8Bytes(account, GameRules.Fields));
        File.Move(temp, _path, true);
        if (cmd.Kind == "tick")
        {
            FileInfo file = new FileInfo(_path);
            _tickWriteTime = file.LastWriteTimeUtc;
            _tickFileSize = file.Length;
            _lastTick = account;
        }
        return Receipt(account, profile, now);
    }

    /// <summary>처리한 <paramref name="account"/>의 거래와 <paramref name="profile"/> 기본 정보를 <paramref name="now"/> 시각에 동기화한다.</summary>
    private static IResult Receipt(Account account, PlayerProfile profile, long now) => Results.Ok(new
    {
        user = account.Identity(profile, now), account.Seed, account.Rewards, account.PuzzleGold,
        account.LastRequest, allCardPoint = account.Board.AllCardPoint, idleWaves = account.Board.IdleWaves
    });
}
