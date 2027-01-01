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

    /// <summary>계정마다 한 개의 접근 권한만 둔다.</summary>
    private sealed record Access(string Hash, DateTimeOffset Until);
    private readonly object _gate = new object();
    private readonly string _file;
    private readonly DatabaseAccounts? _database;
    private readonly IProviderLogin _providers;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, Access> _access = new Dictionary<string, Access>();
    private readonly Dictionary<string, int> _active = new Dictionary<string, int>();
    private Dictionary<string, SessionAccount> _accounts = new Dictionary<string, SessionAccount>();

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
                _accounts = _database.Load();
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

    /// <summary><paramref name="account"/>의 변경과 <paramref name="previous"/> 세션 만료를 함께 확정한다.
    /// 정리가 끝난 경우 <paramref name="remove"/>로 해당 행을 지운다.</summary>
    private void Commit(SessionAccount account, SessionAccount? previous = null, bool remove = false)
    {
        Dictionary<string, SessionAccount> next = new Dictionary<string, SessionAccount>(_accounts);
        if (previous != null)
        {
            // 다른 계정 복구로 접근 수단이 사라진 미연동 게스트는 정리한다. 같은 UID를 연동하면 아래에서 덮어쓴다.
            next[previous.Uid] = previous with
            {
                RefreshHash = null, Deleting = previous.Google == null && previous.Apple == null
            };
        }
        next[account.Uid] = account;
        if (remove)
        {
            next.Remove(account.Uid);
        }
        if (_database != null)
        {
            _database.Commit(account, !_accounts.ContainsKey(account.Uid), previous == null ? null : next[previous.Uid], remove);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            SaveFile(JsonSerializer.SerializeToUtf8Bytes(next));
        }
        if (account.RefreshHash == null || !_accounts.TryGetValue(account.Uid, out SessionAccount? old) ||
            old.RefreshHash != account.RefreshHash)
        {
            _access.Remove(account.Uid);
        }
        _accounts = next;
        if (previous != null)
        {
            _access.Remove(previous.Uid);
        }
    }

    /// <summary><paramref name="account"/>의 <paramref name="refresh"/> 자격에 짧은 접근 권한을 발급한다.</summary>
    private LoginSession Issue(SessionAccount account, string refresh)
    {
        string token = Token();
        _access[account.Uid] = new Access(Digest(token), _time.GetUtcNow().AddMinutes(15));
        return new LoginSession(account.Uid, token, refresh, account.Google != null, account.Apple != null,
            _providers.IsConfigured("google"), _providers.IsConfigured("apple"));
    }

    /// <summary>기기 저장본을 가져오지 않는 새 게스트를 생성한다.</summary>
    internal LoginSession Guest()
    {
        lock (_gate)
        {
            string refresh = Token();
            SessionAccount account = new SessionAccount("g." + Guid.NewGuid().ToString("N"), Digest(refresh));
            Commit(account);
            return Issue(account, refresh);
        }
    }

    /// <summary>현재 세션의 <paramref name="refresh"/>만 복귀를 허용한다. 응답 유실 시 같은 자격으로 재시도한다.</summary>
    internal LoginSession? Refresh(string? refresh)
    {
        if (refresh == null || refresh.Length != 43)
        {
            return null;
        }
        string hash = Digest(refresh);
        lock (_gate)
        {
            SessionAccount? account = _accounts.Values.FirstOrDefault(row => row.RefreshHash == hash && !row.Deleting);
            if (account == null)
            {
                return null;
            }
            _database?.VerifyOwner();
            return Issue(account, refresh);
        }
    }

    /// <summary><paramref name="token"/>의 유효 기한과 현재 세션을 확인한다.</summary>
    internal SessionAccount? Identify(string? token)
    {
        if (token == null)
        {
            return null;
        }
        string hash = Digest(token);
        lock (_gate)
        {
            foreach ((string uid, Access access) in _access)
            {
                if (access.Hash == hash && access.Until > _time.GetUtcNow())
                {
                    _database?.VerifyOwner();
                    return _accounts[uid];
                }
            }
            return null;
        }
    }

    /// <summary><paramref name="token"/>으로 승인한 게임 요청이 끝날 때까지 계정 교체를 막는다.</summary>
    internal Lease? Enter(string? token)
    {
        lock (_gate)
        {
            SessionAccount? account = Identify(token);
            if (account == null)
            {
                return null;
            }
            _active[account.Uid] = _active.GetValueOrDefault(account.Uid) + 1;
            return new Lease(this, account.Uid);
        }
    }

    /// <summary>개발 UID <paramref name="uid"/>도 쓰기 중에는 초기화할 수 없도록 추적한다.</summary>
    internal Lease EnterDevelopment(string uid)
    {
        lock (_gate)
        {
            _database?.VerifyOwner();
            _active[uid] = _active.GetValueOrDefault(uid) + 1;
            return new Lease(this, uid);
        }
    }

    /// <summary><paramref name="owner"/>가 시작한 <paramref name="provider"/>의 검증된 <paramref name="identity"/>를
    /// <paramref name="link"/>에 따라 현재 계정에 연결하거나 기존 계정으로 복귀한다.</summary>
    internal LoginSession? Complete(SessionAccount owner, string provider, ProviderIdentity identity, bool link)
    {
        lock (_gate)
        {
            if (!_accounts.TryGetValue(owner.Uid, out SessionAccount? current) || current.Deleting ||
                current.RefreshHash == null || current.RefreshHash != owner.RefreshHash)
            {
                throw new InvalidOperationException("cancelled");
            }
            bool google = provider == "google";
            SessionAccount? target = _accounts.Values.FirstOrDefault(row =>
                (google ? row.Google : row.Apple) == identity.Subject);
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
            if (!link && (_active.ContainsKey(current.Uid) || _active.ContainsKey(target.Uid)))
            {
                return null;
            }
            if (!google && identity.ProtectedGrant != null)
            {
                target = target with { AppleGrant = identity.ProtectedGrant };
            }
            // 같은 UID에 로그인 수단을 붙일 때는 응답이 유실돼도 기존 기기의 갱신 자격을 유지한다.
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
    }

    /// <summary><paramref name="token"/>의 세션을 끝낸다. <paramref name="delete"/> 요청은 영구 삭제 대기로 저장한다.</summary>
    internal IResult End(string? token, bool delete)
    {
        lock (_gate)
        {
            SessionAccount? account = Identify(token);
            if (account == null)
            {
                return Results.Unauthorized();
            }
            if (_active.ContainsKey(account.Uid) || (!delete && account.Google == null && account.Apple == null))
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
    }

    /// <summary><paramref name="uid"/>의 진행 파일이 <paramref name="directory"/>에 생성된 이력을 남긴다.
    /// 저장된 적 있는 진행 파일이 사라지면 새 게임으로 덮어쓰지 않는다.</summary>
    internal bool CheckProgressFile(string uid, string directory)
    {
        // DB는 계정과 진행 존재 여부를 한 트랜잭션에서 기록하고 조회 시 함께 검사한다.
        if (_database != null)
        {
            return true;
        }
        bool exists = File.Exists(Path.Combine(directory, "progress.json"));
        lock (_gate)
        {
            SessionAccount account = _accounts[uid];
            if (account.HasProgressFile)
            {
                return exists;
            }
            if (exists)
            {
                Commit(account with { HasProgressFile = true });
            }
            return true;
        }
    }

    /// <summary>게시 전에 <paramref name="uid"/>의 정리 대상 <paramref name="bucket"/>을 기록한다.</summary>
    internal void TrackPublication(string uid, string bucket)
    {
        if (!IsGuestUid(uid))
        {
            return;
        }
        lock (_gate)
        {
            SessionAccount account = _accounts[uid];
            string[] buckets = account.Buckets ?? [];
            if (!buckets.Contains(bucket))
            {
                Commit(account with { Buckets = [.. buckets, bucket] });
            }
        }
    }

    /// <summary>재시작 후에도 남아 있는 탈퇴 요청을 찾는다.</summary>
    internal SessionAccount[] PendingRemoval()
    {
        lock (_gate)
        {
            SessionAccount[] pending = _accounts.Values.Where(row => row.Deleting).ToArray();
            if (pending.Length > 0)
            {
                _database?.VerifyOwner();
            }
            return pending;
        }
    }

    /// <summary><paramref name="account"/>의 남은 정리 작업만 보관한다. 모두 끝나면 인증 기록을 제거한다.</summary>
    internal void SaveRemoval(SessionAccount account)
    {
        lock (_gate)
        {
            if (account.Deleting)
            {
                bool finished = account.AppleGrant == null && account.Buckets is not { Length: > 0 };
                if (finished || _accounts[account.Uid] != account)
                {
                    Commit(account, remove: finished);
                }
            }
        }
    }
}
