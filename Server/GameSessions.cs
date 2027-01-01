using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace PuzzleGame.Server;

/// <summary>UID에 연결된 제공자 식별자와 갱신 토큰의 다이제스트다.</summary>
internal sealed record SessionAccount(string Uid, string? RefreshHash, string? Google = null, string? Apple = null,
    string? AppleGrant = null, bool Deleting = false, string[]? Buckets = null, bool HasProgressFile = false);

/// <summary>게임 잔액은 별도로 identity에서 조회한다.</summary>
internal sealed record LoginSession(string Uid, string AccessToken, string RefreshToken, bool GoogleLinked,
    bool AppleLinked, bool GoogleAvailable, bool AppleAvailable);

/// <summary>단일 서버에서 계정 연결과 세션 교체를 직렬화한다. 접근 권한은 메모리에서만 유지한다.</summary>
internal sealed partial class GameSessions : IDisposable
{
    /// <summary>처리 중인 요청이 있는 계정은 탈퇴하거나 다른 기기로 넘기지 않는다.</summary>
    internal sealed class Lease(GameSessions owner, string uid) : IDisposable
    {
        internal readonly string Uid = uid;

        /// <summary>사용을 끝낸 요청 수를 반영한다.</summary>
        public void Dispose()
        {
            lock (owner._gate)
            {
                if (--owner._active[Uid] == 0)
                {
                    owner._active.Remove(Uid);
                }
            }
        }
    }

    private readonly object _fileGate = new object();
    private readonly object _gate = new object();
    private readonly string _file;
    private readonly DatabaseAccounts? _database;
    private readonly IProviderLogin _providers;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, int> _active = new Dictionary<string, int>();
    private readonly Dictionary<string, SessionAccount> _accounts = new Dictionary<string, SessionAccount>();

    /// <summary><paramref name="storage"/>의 인증 목록을 복원하고 <paramref name="providers"/>와 <paramref name="time"/>을 사용한다.
    /// DB 연결이 끊기면 <paramref name="lifetime"/>으로 종료를 요청한다.</summary>
    public GameSessions(ProgressStorage storage, IProviderLogin providers, TimeProvider time, IHostApplicationLifetime lifetime)
    {
        _providers = providers;
        _time = time;
        string root = storage.Root;
        _file = Path.Combine(root, "Auth", "accounts.json");
        if (storage.Database != null)
        {
            // 001의 진행 없는 연동 계정이나 탈퇴 대기도 명시적으로 이전해야 한다.
            if (File.Exists(_file) && JsonSerializer.Deserialize<Dictionary<string, SessionAccount>>(
                    File.ReadAllBytes(_file)) is not { Count: 0 })
            {
                throw new InvalidDataException("기존 DB 인증 파일을 확인하세요. --import-db-auth 적용 후 파일을 별도 보관하세요.");
            }
            _database = new DatabaseAccounts(storage.Database, lifetime);
            try
            {
                _pending = _database.LoadPending();
            }
            catch
            {
                _database.Dispose();
                throw;
            }
            return;
        }
        string marker = Path.Combine(root, "auth.initialized");
        bool exists = File.Exists(_file);
        if (exists)
        {
            _accounts = JsonSerializer.Deserialize<Dictionary<string, SessionAccount>>(File.ReadAllBytes(_file))
                ?? throw new InvalidDataException("인증 계정 파일이 비었습니다.");
            foreach ((string uid, SessionAccount account) in _accounts)
            {
                ValidateAccount(uid, account);
                IndexFile(account, true);
                if (account.Deleting)
                {
                    _pending.Add(uid, account);
                }
            }
        }
        VerifyGuestFolders(root);
        if (!exists)
        {
            if (File.Exists(marker) || Directory.Exists(Path.GetDirectoryName(_file)))
            {
                throw new InvalidDataException("인증 목록이 없습니다. 진행 데이터와 함께 accounts.json을 복원하세요.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            using FileStream initial = File.Open(_file, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(initial, _accounts);
        }
        if (!File.Exists(marker))
        {
            using FileStream initialized = File.Open(marker, FileMode.CreateNew, FileAccess.Write);
        }
    }

    /// <summary>인증 목록의 키 <paramref name="uid"/>와 저장한 <paramref name="account"/>의 접속 자격을 확인한다.</summary>
    internal static void ValidateAccount(string uid, SessionAccount account)
    {
        if (account == null || uid != account.Uid || !IsGuestUid(uid))
        {
            throw new InvalidDataException("인증 계정 식별자 오류");
        }
        bool guest = !account.Deleting && account.Google == null && account.Apple == null;
        string? hash = account.RefreshHash;
        if ((guest && hash == null) || (hash != null && (hash.Length != 64 || !hash.All(char.IsAsciiHexDigitUpper))))
        {
            throw new InvalidDataException("인증 목록의 갱신 정보가 올바르지 않습니다.");
        }
    }

    /// <summary>서버 종료 시 인증 DB 전용 연결을 반납한다.</summary>
    public void Dispose() => _database?.Dispose();

    /// <summary><paramref name="root"/>에 남은 게스트 진행 폴더가 구버전 또는 일부만 복원된 인증 목록에서 빠졌는지 확인한다.</summary>
    private void VerifyGuestFolders(string root)
    {
        string accounts = Path.Combine(root, "Accounts");
        if (!Directory.Exists(accounts))
        {
            return;
        }
        string prefix = Convert.ToHexString(Encoding.ASCII.GetBytes("g."));
        foreach (string folder in Directory.EnumerateDirectories(accounts, prefix + "*"))
        {
            string name = Path.GetFileName(folder);
            if (name.Length != 68 || !name.All(Uri.IsHexDigit))
            {
                continue;
            }
            string uid = Encoding.ASCII.GetString(Convert.FromHexString(name));
            if (IsGuestUid(uid) && !_accounts.ContainsKey(uid))
            {
                throw new InvalidDataException("게스트 진행과 인증 목록이 일치하지 않습니다. 같은 시점의 백업을 복원하세요.");
            }
        }
    }

    /// <summary>개발용 식별자와 구별되는 서버 발급 <paramref name="uid"/>인지 검사한다.</summary>
    internal static bool IsGuestUid(string uid) => uid.StartsWith("g.", StringComparison.Ordinal) &&
        Guid.TryParseExact(uid.AsSpan(2), "N", out _);

    /// <summary>세션 및 브라우저 요청마다 독립된 난수를 발급한다.</summary>
    internal static string Token() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    /// <summary>비교할 <paramref name="token"/>을 다이제스트로 변환한다.</summary>
    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary><paramref name="request"/>의 단일 접근 토큰을 읽는다.</summary>
    internal static string? Bearer(HttpRequest request)
    {
        string value = request.Headers.Authorization.ToString();
        if (value.Length != 50 || !value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return value.Substring(7);
    }

    /// <summary>Windows에서 짧은 공유 충돌이 발생하면 같은 확정본 <paramref name="payload"/>으로만 교체를 재시도한다.</summary>
    private void SaveFile(byte[] payload)
    {
        string pending = _file + ".next";
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.WriteAllBytes(pending, payload);
                File.Move(pending, _file, true);
                return;
            }
            catch (Exception error) when (OperatingSystem.IsWindows() && attempt < 5 &&
                error is IOException or UnauthorizedAccessException && (error.HResult & 0xffff) is 5 or 32 or 33)
            {
                // 저장 폴더를 읽는 프로세스가 파일을 놓을 때까지 최대 310ms만 기다린다.
                Thread.Sleep(10 << attempt);
            }
        }
    }

    /// <summary>파일의 <paramref name="account"/>와 <paramref name="previous"/>를 함께 저장하고
    /// <paramref name="remove"/>이면 정리가 끝난 대상을 제외한다. 실패하면 바꾼 행만 되돌린다.</summary>
    private void CommitFile(SessionAccount account, SessionAccount? previous, bool remove)
    {
        lock (_fileGate)
        {
            SessionAccount? old = _accounts.GetValueOrDefault(account.Uid);
            SessionAccount? source = previous == null ? null : _accounts[previous.Uid];
            if (previous != null)
            {
                _accounts[previous.Uid] = previous;
            }
            if (remove)
            {
                _accounts.Remove(account.Uid);
            }
            else
            {
                _accounts[account.Uid] = account;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                SaveFile(JsonSerializer.SerializeToUtf8Bytes(_accounts));
            }
            catch
            {
                if (old == null)
                {
                    _accounts.Remove(account.Uid);
                }
                else
                {
                    _accounts[old.Uid] = old;
                }
                if (source != null)
                {
                    _accounts[source.Uid] = source;
                }
                throw;
            }
            if (source != null)
            {
                IndexFile(source, false);
                IndexFile(previous!, true);
            }
            if (old != null)
            {
                IndexFile(old, false);
            }
            if (!remove)
            {
                IndexFile(account, true);
            }
        }
    }

    /// <summary>예약한 <paramref name="account"/>의 생성·변경·제거와 <paramref name="previous"/>의 세션 만료를 함께 확정한다.
    /// <paramref name="create"/>는 신규 발급, <paramref name="remove"/>는 탈퇴 정리 완료 때만 사용한다.</summary>
    private void Commit(SessionAccount account, SessionAccount? previous = null, bool create = false, bool remove = false)
    {
        SessionAccount? source = null;
        if (previous != null && previous.Uid != account.Uid)
        {
            source = previous with
            {
                RefreshHash = null, Deleting = previous.Google == null && previous.Apple == null
            };
        }
        if (_database != null)
        {
            _database.Commit(account, create, source, remove);
        }
        else
        {
            CommitFile(account, source, remove);
        }
        lock (_gate)
        {
            if (source != null)
            {
                ApplyCommitted(source, false);
            }
            ApplyCommitted(account, remove);
        }
    }

    /// <summary><paramref name="account"/>의 <paramref name="refresh"/> 자격에 짧은 접근 권한을 발급한다.</summary>
    private LoginSession Issue(SessionAccount account, string refresh)
    {
        string token = Token();
        Access access = new Access(account, Digest(token), _time.GetUtcNow().AddMinutes(15));
        lock (_gate)
        {
            Revoke(account.Uid);
            _tokens.Add(access.Hash, access);
            _byUid.Add(account.Uid, access);
            _expiry.Add(access);
        }
        return new LoginSession(account.Uid, token, refresh, account.Google != null, account.Apple != null,
            _providers.IsConfigured("google"), _providers.IsConfigured("apple"));
    }

    /// <summary>기기 저장본을 가져오지 않는 새 게스트를 생성한다.</summary>
    internal LoginSession Guest()
    {
        string refresh = Token();
        SessionAccount account = new SessionAccount("g." + Guid.NewGuid().ToString("N"), Digest(refresh));
        using Reservation change = Reserve(account.Uid);
        Commit(account, create: true);
        return Issue(account, refresh);
    }

    /// <summary>현재 세션의 <paramref name="refresh"/>만 복귀를 허용한다. 응답 유실 시 같은 자격으로 재시도한다.</summary>
    internal LoginSession? Refresh(string? refresh)
    {
        if (refresh == null || refresh.Length != 43)
        {
            return null;
        }
        string hash = Digest(refresh);
        SessionAccount? found = Find(AccountKey.Refresh, hash);
        if (found == null)
        {
            return null;
        }
        using Reservation change = Reserve(found.Uid);
        // 색인 조회와 예약 사이에 복구나 삭제가 끝났을 수 있다.
        SessionAccount? account = Find(AccountKey.Uid, found.Uid);
        if (account == null || account.Deleting || account.RefreshHash != hash)
        {
            return null;
        }
        VerifyOwner();
        return Issue(account, refresh);
    }

    /// <summary>동기 인증 경로에서도 전용 연결을 확인하며 응답을 기다리는 동안 공용 잠금을 잡지 않는다.</summary>
    private void VerifyOwner()
    {
        if (_database != null)
        {
            _database.VerifyOwnerAsync().GetAwaiter().GetResult();
        }
    }

    /// <summary>브라우저 인증에 사용할 <paramref name="token"/>이 아직 이 기기의 자격인지 확인한다.</summary>
    internal SessionAccount? Identify(string? token)
    {
        if (token == null)
        {
            return null;
        }
        string hash = Digest(token);
        SessionAccount? found = Lookup(hash);
        if (found == null)
        {
            return null;
        }
        using Reservation change = Reserve(found.Uid);
        VerifyOwner();
        return Lookup(hash);
    }

    /// <summary><paramref name="token"/>으로 승인한 게임 요청이 끝날 때까지 계정 교체를 막는다.</summary>
    internal async ValueTask<Lease?> EnterAsync(string? token)
    {
        if (token == null)
        {
            return null;
        }
        string hash = Digest(token);
        SessionAccount? found = Lookup(hash);
        if (found == null)
        {
            return null;
        }
        using Reservation change = await ReserveAsync(found.Uid);
        if (_database != null)
        {
            await _database.VerifyOwnerAsync();
        }
        return Lookup(hash) == null ? null : BeginRequest(found.Uid);
    }

    /// <summary>개발 UID <paramref name="uid"/>도 쓰기 중에는 초기화할 수 없도록 추적한다.</summary>
    internal async ValueTask<Lease> EnterDevelopmentAsync(string uid)
    {
        using Reservation change = await ReserveAsync(uid);
        if (_database != null)
        {
            await _database.VerifyOwnerAsync();
        }
        return BeginRequest(uid);
    }

    /// <summary>변경 예약을 해제하기 전에 <paramref name="uid"/>의 처리 중인 요청 수를 늘린다.</summary>
    private Lease BeginRequest(string uid)
    {
        lock (_gate)
        {
            _active[uid] = _active.GetValueOrDefault(uid) + 1;
            return new Lease(this, uid);
        }
    }

    /// <summary><paramref name="owner"/>가 시작한 <paramref name="provider"/>의 검증된 <paramref name="identity"/>를
    /// <paramref name="link"/>에 따라 현재 계정에 연결하거나 기존 계정으로 복귀한다.</summary>
    internal LoginSession? Complete(SessionAccount owner, string provider, ProviderIdentity identity, bool link)
    {
        bool google = provider == "google";
        AccountKey key = google ? AccountKey.Google : AccountKey.Apple;
        // 값이 아직 등록되지 않은 외부 계정도 한 UID에만 연결한다. 파일 색인도 저장 전에 중복을 판정한다.
        using Reservation subject = Reserve("subject:" + provider + ":" + identity.Subject);
        SessionAccount? found = Find(key, identity.Subject);
        using Reservation change = Reserve(owner.Uid, found?.Uid);
        SessionAccount? current = Find(AccountKey.Uid, owner.Uid);
        if (current == null || current.Deleting || current.RefreshHash == null || current.RefreshHash != owner.RefreshHash)
        {
            throw new InvalidOperationException("cancelled");
        }
        SessionAccount? target = Find(key, identity.Subject);
        if (target?.Uid != found?.Uid)
        {
            return null;
        }
        if (link)
        {
            string? existing = google ? current.Google : current.Apple;
            if ((target != null && target.Uid != current.Uid) || (existing != null && existing != identity.Subject))
            {
                throw new InvalidOperationException("conflict");
            }
            target = google ? current with { Google = identity.Subject } : current with { Apple = identity.Subject };
        }
        if (target == null)
        {
            throw new InvalidOperationException("not_linked");
        }
        if (target.Deleting)
        {
            throw new InvalidOperationException("conflict");
        }
        if (!link && (IsBusy(current.Uid) || IsBusy(target.Uid)))
        {
            return null;
        }
        if (!google && identity.ProtectedGrant != null)
        {
            target = target with { AppleGrant = identity.ProtectedGrant };
        }
        if (link)
        {
            Commit(target);
            return Issue(target, string.Empty);
        }
        string refresh = Token();
        target = target with { RefreshHash = Digest(refresh) };
        Commit(target, current);
        return Issue(target, refresh);
    }

    /// <summary><paramref name="token"/>의 세션을 끝낸다. <paramref name="delete"/> 요청은 영구 삭제 대기로 저장한다.</summary>
    internal IResult End(string? token, bool delete)
    {
        if (token == null)
        {
            return Results.Unauthorized();
        }
        string hash = Digest(token);
        SessionAccount? found = Lookup(hash);
        if (found == null)
        {
            return Results.Unauthorized();
        }
        using Reservation change = Reserve(found.Uid);
        SessionAccount? account = Lookup(hash);
        if (account == null)
        {
            return Results.Unauthorized();
        }
        if (IsBusy(account.Uid) || (!delete && account.Google == null && account.Apple == null))
        {
            return Results.Conflict();
        }
        if (!delete && !(account.Google != null && _providers.IsConfigured("google")) &&
            !(account.Apple != null && _providers.IsConfigured("apple")))
        {
            return Results.StatusCode(503);
        }
        Commit(account with { RefreshHash = null, Deleting = delete });
        return Results.Ok(new { ok = true });
    }

    /// <summary><paramref name="uid"/>의 진행 파일이 <paramref name="directory"/>에 생성된 이력을 남긴다.
    /// 저장된 적 있는 진행 파일이 사라지면 새 게임으로 덮어쓰지 않는다.</summary>
    internal bool CheckProgressFile(string uid, string directory)
    {
        if (_database != null)
        {
            return true;
        }
        using Reservation change = Reserve(uid);
        bool exists = File.Exists(Path.Combine(directory, "progress.json"));
        SessionAccount? account = Find(AccountKey.Uid, uid);
        if (account == null || account.HasProgressFile)
        {
            return account != null && exists;
        }
        if (exists)
        {
            Commit(account with { HasProgressFile = true });
        }
        return true;
    }

    /// <summary>게시 전에 <paramref name="uid"/>의 정리 대상 <paramref name="bucket"/>을 기록한다.</summary>
    internal void TrackPublication(string uid, string bucket)
    {
        if (!IsGuestUid(uid))
        {
            return;
        }
        using Reservation change = Reserve(uid);
        SessionAccount? account = Find(AccountKey.Uid, uid);
        if (account == null || account.Deleting)
        {
            throw new InvalidDataException("게시 대상 계정이 없습니다.");
        }
        string[] buckets = account.Buckets ?? [];
        if (!buckets.Contains(bucket))
        {
            Commit(account with { Buckets = [.. buckets, bucket] });
        }
    }

    /// <summary>만료된 접근 토큰을 정리하고 재시작 후에도 남아 있는 탈퇴 요청을 찾는다.</summary>
    internal SessionAccount[] PendingRemoval()
    {
        SessionAccount[] pending;
        lock (_gate)
        {
            ExpireTokens();
            pending = _pending.Values.ToArray();
        }
        if (pending.Length > 0)
        {
            VerifyOwner();
        }
        return pending;
    }

    /// <summary><paramref name="account"/>의 남은 정리 작업만 보관한다. 모두 끝나면 인증 기록을 제거한다.</summary>
    internal void SaveRemoval(SessionAccount account)
    {
        using Reservation change = Reserve(account.Uid);
        bool finished = account.AppleGrant == null && account.Buckets is not { Length: > 0 };
        lock (_gate)
        {
            if (!account.Deleting || !_pending.TryGetValue(account.Uid, out SessionAccount? saved) ||
                (!finished && saved == account))
            {
                return;
            }
        }
        Commit(account, remove: finished);
    }
}
