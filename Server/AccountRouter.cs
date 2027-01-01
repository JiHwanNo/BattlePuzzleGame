using System.Net;
using Microsoft.Extensions.Primitives;

namespace PuzzleGame.Server;

/// <summary>개발용 계정 선택을 검증하고 같은 저장 폴더의 모든 요청을 한 처리기로 보낸다.</summary>
internal sealed class AccountRouter
{
    /// <summary>잠금 대기와 원격 매칭 중에도 처리기가 교체되지 않도록 사용 중인 요청 수를 센다.</summary>
    private sealed class Entry(AccountStore store)
    {
        internal readonly AccountStore Store = store;
        internal int Users;
        internal long IdleSince;
    }

    private readonly Dictionary<string, Entry> _stores = new Dictionary<string, Entry>(StringComparer.Ordinal);
    private readonly IAccountProfiles _profiles;
    private readonly ProgressActions _actions;
    private readonly GameRules _rules;
    private readonly S3ReplayStore _replays;
    private readonly ILogger<AccountStore> _log;
    private readonly bool _enableDevUid;
    private readonly bool _localAccount;
    private readonly GameSessions _sessions;
    private readonly ProgressStorage _storage;
    private long _nextCleanup;

    /// <summary>개발 설정 <paramref name="configuration"/>, <paramref name="sessions"/>, <paramref name="storage"/>와 계정 조회 <paramref name="profiles"/>를 연결한다.
    /// <paramref name="actions"/>, <paramref name="rules"/>, <paramref name="log"/>, <paramref name="replays"/>는 계정 간 공유한다.</summary>
    public AccountRouter(IConfiguration configuration, GameSessions sessions, IAccountProfiles profiles, ProgressActions actions,
        GameRules rules, ILogger<AccountStore> log, S3ReplayStore replays, ProgressStorage storage)
    {
        _storage = storage;
        _enableDevUid = configuration.GetValue<bool>("EnableDevUid");
        _localAccount = configuration.GetValue<bool>("EnableLocalAccount");
        _sessions = sessions;
        _profiles = profiles;
        _actions = actions;
        _rules = rules;
        _log = log;
        _replays = replays;
    }

    /// <summary><paramref name="request"/>의 계정을 선택한 뒤 <paramref name="name"/> 조회 또는 <paramref name="command"/> 행동을 처리한다.
    /// 이력은 <paramref name="offset"/>부터 <paramref name="limit"/>건까지 읽는다.</summary>
    internal async Task<IResult> Handle(HttpRequest request, string name, Command? command = null, int? offset = null, int? limit = null)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (offset < 0 || limit is < 1 or > 1000)
        {
            return Results.BadRequest();
        }
        bool authorized = request.Headers.ContainsKey("Authorization");
        using GameSessions.Lease? session = authorized ? await _sessions.EnterAsync(GameSessions.Bearer(request)) : null;
        if (authorized && session == null)
        {
            return Results.Unauthorized();
        }
        string? devUid = session?.Uid;
        if (request.Headers.TryGetValue("X-Dev-UID", out StringValues values))
        {
            IPAddress? remote = request.HttpContext.Connection.RemoteIpAddress;
            if (authorized || !_enableDevUid || remote == null || !IPAddress.IsLoopback(remote))
            {
                return Results.StatusCode(403);
            }
            devUid = values.ToString();
            if (values.Count != 1 || !PlayerProfile.IsValidDevUid(devUid))
            {
                return Results.BadRequest();
            }
        }
        if (devUid == null && !_localAccount)
        {
            return Results.Unauthorized();
        }
        // 기기 저장본은 기존 로컬 기본 계정에서만 이관한다.
        if (devUid != null && command != null && (!string.IsNullOrEmpty(command.LegacyBoard) ||
            command.LegacyRecords?.Length > 0 || command.LegacyFullAt != 0))
        {
            return Results.BadRequest();
        }
        AccountLocation? location = await _profiles.ReadAsync(devUid);
        if (location == null)
        {
            return Results.StatusCode(503);
        }
        if (command != null && command.Uid != location.Profile.Uid)
        {
            return Results.BadRequest();
        }
        if (session != null && !TryCheckProgressFile(session.Uid, location.Directory))
        {
            return Results.StatusCode(503);
        }
        using GameSessions.Lease? test = session == null ? await _sessions.EnterDevelopmentAsync(location.Profile.Uid) : null;
        Entry entry = Acquire(location.Directory);
        try
        {
            IResult result = await entry.Store.Handle(location.Profile, request, name, command, offset, limit);
            if (session != null && command?.Kind == "open" && !TryCheckProgressFile(session.Uid, location.Directory))
            {
                return Results.StatusCode(503);
            }
            return result;
        }
        finally
        {
            lock (_stores)
            {
                entry.Users--;
                entry.IdleSince = Environment.TickCount64;
            }
        }
    }

    /// <summary>게스트 <paramref name="uid"/>의 <paramref name="directory"/>에 생성된 진행 파일을 확인한다.
    /// 최초 저장 후 인증 목록 쓰기만 실패한 경우에도 같은 요청으로 재시도할 수 있도록 실패를 반환한다.</summary>
    private bool TryCheckProgressFile(string uid, string directory)
    {
        try
        {
            return _sessions.CheckProgressFile(uid, directory);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("게스트 진행 파일 생성 이력 기록 실패 ({Kind})", error.GetType().Name);
            return false;
        }
    }

    /// <summary>관리자가 초기화한 <paramref name="uid"/>와 <paramref name="directory"/>의 매칭 제안과 처리기 사본을 폐기한다.</summary>
    internal void Forget(string uid, string directory)
    {
        lock (_stores)
        {
            _stores.Remove(directory);
            _rules.ForgetRotation(uid);
        }
    }

    /// <summary><paramref name="directory"/> 처리기를 확보한다. 만료가 최대 5분인 제안을 보호하기 위해 10분간 사용하지 않은 처리기만 정리한다.</summary>
    private Entry Acquire(string directory)
    {
        lock (_stores)
        {
            long now = Environment.TickCount64;
            if (now >= _nextCleanup)
            {
                _nextCleanup = now + 60_000;
                foreach (KeyValuePair<string, Entry> pair in _stores)
                {
                    if (pair.Value.Users == 0 && now - pair.Value.IdleSince >= 600_000)
                    {
                        _stores.Remove(pair.Key);
                    }
                }
            }
            if (!_stores.TryGetValue(directory, out Entry? entry))
            {
                entry = new Entry(new AccountStore(directory, _profiles, _actions, _rules, _log, _replays, _storage));
                _stores.Add(directory, entry);
            }
            entry.Users++;
            return entry;
        }
    }
}
