using System;
using System.Collections;
using UnityEngine;

/// <summary>게스트 로그인과 세션 복구, 외부 계정 연동을 관리한다. 계정 교체 전의 응답은 세대 번호로 폐기한다.</summary>
internal static class GameSession
{
#pragma warning disable CS0649
    /// <summary>게스트 생성·세션 갱신·계정 복구가 반환하는 현재 계정이다.</summary>
    [Serializable]
    private sealed class Session
    {
        public string uid, accessToken, refreshToken;
        public bool googleLinked, appleLinked, googleAvailable, appleAvailable;
    }

    /// <summary>인증 정보가 본문에 필요 없는 요청이다.</summary>
    [Serializable]
    private sealed class Empty { }

    /// <summary>단말에 저장한 재접속 자격으로 세션을 갱신한다.</summary>
    [Serializable]
    private sealed class Refresh
    {
        public string refreshToken;
    }

    /// <summary>브라우저에 열 계정 제공자와 연동 또는 복구 목적이다.</summary>
    [Serializable]
    private sealed class Start
    {
        public string provider;
        public bool link;
    }

    /// <summary>서버가 발급한 인증 시도 한 건을 조회하거나 취소한다.</summary>
    [Serializable]
    private sealed class Poll
    {
        public string pollToken;
    }

    /// <summary>서버가 확인한 브라우저 진행 정보 또는 계정 작업 결과다.</summary>
    [Serializable]
    private sealed class Result
    {
        public string url, pollToken, status;
        public Session session;
        public bool ok;
    }
#pragma warning restore CS0649

    private static string _server;
    private static Session _session;
    private static Session _pendingSave;
    private static string _pendingExpected;
    private static IDisposable _sessionLock;
    private static IDisposable _recoveryLock;
    private static Poll _unconfirmed;
    private static bool _unconfirmedLink;
    internal static string UnconfirmedBearer => _unconfirmed == null ? null : _session?.accessToken;
    private static bool _refreshing;
    private static bool _cancel;
    private static bool _expired;
    internal static bool Enabled { get; private set; }
    internal static bool Busy { get; private set; }
    internal static bool Switching { get; private set; }
    internal static int Generation { get; private set; }
    internal static string AccessToken { get; private set; }
    internal static string Uid => _session?.uid;
    internal static bool GoogleLinked => _session != null && _session.googleLinked;
    internal static bool AppleLinked => _session != null && _session.appleLinked;
    internal static bool GoogleAvailable => _session != null && _session.googleAvailable;
    internal static bool AppleAvailable => _session != null && _session.appleAvailable;

    /// <summary>새 접속에서 <paramref name="server"/>와 인증 여부 <paramref name="enabled"/>를 고정한다.</summary>
    internal static void Configure(string server, bool enabled)
    {
        Generation++;
        _unconfirmed = null;
        ReleaseRecovery();
        if (_server != server || !enabled)
        {
            ReleaseSession();
        }
        if (!Switching || _server != server || !enabled)
        {
            _pendingSave = null;
            _pendingExpected = null;
            _expired = false;
        }
        _server = server;
        Enabled = enabled;
        _session = null;
        AccessToken = null;
        Switching = Busy = _cancel = _refreshing = false;
    }

    /// <summary>다른 실행 창이 같은 자격으로 갱신해 기존 접근 권한을 무효화하지 않도록 첫 인증 전에 잠근다.</summary>
    private static bool TryAcquireSession()
    {
        if (_sessionLock != null)
        {
            return true;
        }
        try
        {
            _sessionLock = DeviceSessionStore.AcquireSession(_server);
        }
        catch (System.IO.IOException)
        {
            Debug.LogWarning("같은 서버에 접속 중인 다른 게임 창을 닫고 다시 시도하세요.");
            return false;
        }
        catch (Exception)
        {
            Debug.LogError("기기 계정의 실행 잠금을 확보할 수 없습니다.");
            return false;
        }
        if (_sessionLock != null)
        {
            Application.quitting += ReleaseSession;
        }
        return true;
    }

    /// <summary>인증 종료나 에디터 플레이 종료 시 실행 잠금과 남은 복구 잠금을 해제한다.</summary>
    private static void ReleaseSession()
    {
        if (_sessionLock != null)
        {
            Application.quitting -= ReleaseSession;
            ReleaseRecovery();
            _sessionLock.Dispose();
            _sessionLock = null;
        }
    }

    /// <summary>인증 요청 <paramref name="url"/>은 HTTPS와 로컬 개발 서버로 제한한다.</summary>
    internal static bool IsSecure(string url) => Uri.TryCreate(url, UriKind.Absolute, out Uri uri) &&
        uri.UserInfo.Length == 0 && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));

    /// <summary>이전 세션 만료 안내는 계정 복구가 끝난 첫 로딩에서 한 번만 표시한다.</summary>
    internal static bool TakeExpiryNotice()
    {
        bool show = _expired;
        _expired = false;
        return show;
    }

    /// <summary>최초 접속과 만료 응답을 한 번의 갱신으로 합친다. <paramref name="rejected"/>보다 새 토큰이 있으면 재사용한다.</summary>
    internal static IEnumerator EnsureAccess(string rejected)
    {
        if (AccessToken != null && AccessToken != rejected)
        {
            yield break;
        }
        int generation = Generation;
        if (_refreshing)
        {
            while (_refreshing && generation == Generation)
            {
                yield return null;
            }
            yield break;
        }
        _refreshing = true;
        AccessToken = null;
        try
        {
            if (!TryAcquireSession())
            {
                yield break;
            }
            if (_pendingSave != null)
            {
                Accept(_pendingSave, false, _pendingExpected);
                yield break;
            }
            if (_unconfirmed != null)
            {
                Result status = null;
                string error = null;
                yield return NetworkManager.Instance.Post<Poll, Result>("auth/cancel", _unconfirmed,
                    value => status = value, reason => error = reason);
                if (generation != Generation)
                {
                    yield break;
                }
                bool rejectedSession = error != null && error.StartsWith("HTTP 401 ", StringComparison.Ordinal);
                if (!rejectedSession && (status == null || string.IsNullOrEmpty(status.status) || status.status == "pending"))
                {
                    yield break;
                }
                _unconfirmed = null;
                if (status != null && status.status == "ok")
                {
                    FinishSocial(status.session, _unconfirmedLink, null);
                    ReleaseRecovery();
                    yield break;
                }
                ReleaseRecovery();
            }
            string refresh;
            try
            {
                refresh = _session == null ? DeviceSessionStore.Read(_server) : _session.refreshToken;
            }
            catch (Exception)
            {
                Debug.LogError("계정 복구 정보를 읽을 수 없습니다.");
                yield break;
            }
            Session received = null;
            string failure = null;
            if (!string.IsNullOrEmpty(refresh))
            {
                Session before = _session;
                yield return NetworkManager.Instance.Post<Refresh, Session>("auth/refresh",
                    new Refresh { refreshToken = refresh }, value => received = value, error => failure = error);
                if (generation != Generation || before != _session)
                {
                    yield break;
                }
                if (failure == null || !failure.StartsWith("HTTP 401 ", StringComparison.Ordinal))
                {
                    // 일시적 통신 실패나 점검 때 새 계정을 만들지 않는다.
                    Accept(received, false, refresh);
                    yield break;
                }
                if (!ClearDevice(refresh))
                {
                    yield break;
                }
                _expired = true;
                if (_session != null)
                {
                    Restart();
                    yield break;
                }
            }
            yield return NetworkManager.Instance.Post<Empty, Session>("auth/guest", new Empty(),
                value => received = value, null);
            if (generation == Generation)
            {
                Accept(received, false, null);
            }
        }
        finally
        {
            if (generation == Generation)
            {
                _refreshing = false;
                if (_session == null && _pendingSave == null)
                {
                    ReleaseSession();
                }
            }
        }
    }

    /// <summary>요청 당시의 자격 <paramref name="expected"/>를 확인하고 <paramref name="next"/>를 저장한다.
    /// <paramref name="switchAccount"/>는 명시적 계정 복구에만 허용한다.</summary>
    private static bool Accept(Session next, bool switchAccount, string expected)
    {
        if (next == null || string.IsNullOrWhiteSpace(next.uid) || string.IsNullOrWhiteSpace(next.accessToken) ||
            string.IsNullOrWhiteSpace(next.refreshToken) || (!switchAccount && _session != null && next.uid != Uid))
        {
            return false;
        }
        try
        {
            if (!DeviceSessionStore.TryReplace(_server, expected, next.refreshToken, _recoveryLock))
            {
                // 다른 실행 창이 계정을 교체한 경우 늦은 응답을 버리고 최신 저장본을 읽는다.
                _pendingSave = null;
                _pendingExpected = null;
                Restart();
                return false;
            }
        }
        catch (Exception)
        {
            Debug.LogError("계정 복구 정보를 저장할 수 없습니다.");
            _pendingSave = next;
            _pendingExpected = expected;
            AccessToken = null;
            return false;
        }
        _pendingSave = null;
        _pendingExpected = null;
        _session = next;
        AccessToken = next.accessToken;
        return true;
    }

    /// <summary>로그아웃·탈퇴·만료가 확정된 <paramref name="expected"/>만 지운다.</summary>
    private static bool ClearDevice(string expected)
    {
        try
        {
            if (!DeviceSessionStore.TryReplace(_server, expected, null, _recoveryLock))
            {
                Restart();
                return false;
            }
            return true;
        }
        catch (Exception)
        {
            Debug.LogError("계정 복구 정보를 지울 수 없습니다.");
            return false;
        }
    }

    /// <summary>확정된 복구의 저장과 취소 처리가 끝나면 다른 창의 갱신을 허용한다.</summary>
    private static void ReleaseRecovery()
    {
        _recoveryLock?.Dispose();
        _recoveryLock = null;
    }

    /// <summary>이전 화면의 늦은 응답과 요청을 차단하고 타이틀에서 인증을 다시 시작한다.</summary>
    private static void Restart()
    {
        Generation++;
        Switching = true;
        _session = null;
        AccessToken = null;
        Main.Instance.RestartAccount();
    }

    /// <summary>계정 작업을 직렬화하고 시작할 수 없으면 <paramref name="done"/>에 알린다.</summary>
    private static bool Begin(Action<string> done)
    {
        if (!Enabled || _session == null || Busy || Switching || !ServerProgress.CanAct)
        {
            done(Enabled ? "busy" : "unavailable");
            return false;
        }
        ServerProgress.CancelSessionCheck();
        Busy = true;
        _cancel = false;
        return true;
    }

    /// <summary><paramref name="provider"/> 인증으로 현재 계정을 연동하거나 복구한다. <paramref name="link"/>가 참이면 연동이며 <paramref name="done"/>에 결과를 알린다.</summary>
    internal static void Social(string provider, bool link, Action<string> done)
    {
        if (!((provider == "google" && GoogleAvailable) || (provider == "apple" && AppleAvailable)))
        {
            done("unavailable");
            return;
        }
        if (Begin(done))
        {
            NetworkManager.Instance.StartCoroutine(Browse(new Start { provider = provider, link = link }, Generation, done));
        }
    }

    /// <summary>이미 서버가 승인한 결과는 수신하고, 대기 중인 브라우저 인증을 취소한다.</summary>
    internal static void CancelSocial() => _cancel = true;

    /// <summary><paramref name="provider"/>의 공식 로그인 페이지 <paramref name="url"/>만 외부 브라우저로 보낸다.</summary>
    private static bool IsProviderUrl(string provider, string url)
    {
        string host = provider == "google" ? "accounts.google.com" : "appleid.apple.com";
        return Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Host == host;
    }

    /// <summary><paramref name="start"/>의 인증 화면을 외부 브라우저로 열고 완료를 기다린다.
    /// 같은 <paramref name="generation"/>의 <paramref name="done"/>에만 결과를 보낸다.</summary>
    private static IEnumerator Browse(Start start, int generation, Action<string> done)
    {
        Result result = null;
        NetworkManager network = NetworkManager.Instance;
        yield return network.Post<Start, Result>("auth/start", start, value => result = value, null);
        if (generation != Generation)
        {
            yield break;
        }
        if (result == null || !IsProviderUrl(start.provider, result.url) || string.IsNullOrEmpty(result.pollToken))
        {
            Busy = false;
            done("unavailable");
            yield break;
        }
        if (!start.link)
        {
            try
            {
                _recoveryLock = DeviceSessionStore.Acquire(_server);
            }
            catch (Exception)
            {
                Busy = false;
                done("storage");
                yield break;
            }
        }
        IDisposable held = _recoveryLock;
        try
        {
            yield return WaitForSocial(start.link, result, generation, done);
        }
        finally
        {
            if (_unconfirmed == null && ReferenceEquals(held, _recoveryLock))
            {
                ReleaseRecovery();
            }
        }
    }

    /// <summary><paramref name="link"/> 목적의 <paramref name="result"/>를 조회한다.
    /// <paramref name="generation"/>이 바뀌기 전까지 <paramref name="done"/>에 결과를 보낸다.</summary>
    private static IEnumerator WaitForSocial(bool link, Result result, int generation, Action<string> done)
    {
        NetworkManager network = NetworkManager.Instance;
        Poll poll = new Poll { pollToken = result.pollToken };
        if (!_cancel)
        {
            Application.OpenURL(result.url);
        }
        double timeout = Time.realtimeSinceStartupAsDouble + 300;
        double nextPoll = 0;
        int cancelFailures = 0;
        while (generation == Generation)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            bool cancel = _cancel || now >= timeout;
            if (!cancel && (!Application.isFocused || now < nextPoll))
            {
                yield return null;
                continue;
            }
            result = null;
            string endpoint = cancel ? "auth/cancel" : "auth/poll";
            yield return network.Post<Poll, Result>(endpoint, poll, value => result = value, null);
            if (generation != Generation)
            {
                yield break;
            }
            // 최종 승인 응답만 유실된 경우에는 취소 요청에서도 승인 결과를 돌려받는다.
            if (cancel && result == null)
            {
                if (++cancelFailures < 3)
                {
                    double retryAt = Time.realtimeSinceStartupAsDouble + 2;
                    while (generation == Generation && Time.realtimeSinceStartupAsDouble < retryAt)
                    {
                        yield return null;
                    }
                    continue;
                }
                // 갱신으로 이전 자격을 폐기하기 전에 원래 접근 토큰으로 승인 여부부터 다시 확인한다.
                _unconfirmed = poll;
                _unconfirmedLink = link;
                AccessToken = null;
                Busy = false;
                done("network");
                yield break;
            }
            if (cancel && result.status == "cancelled" && !_cancel)
            {
                result.status = "timeout";
            }
            if (result == null || result.status == "pending")
            {
                nextPoll = Time.realtimeSinceStartupAsDouble + 2;
                continue;
            }
            Busy = false;
            if (result.status != "ok")
            {
                done(result.status ?? "network");
                yield break;
            }
            FinishSocial(result.session, link, done);
            yield break;
        }
    }

    /// <summary>확정된 <paramref name="session"/>을 저장하고 <paramref name="link"/>가 거짓이면 타이틀로 이동한다.
    /// 최초 요청에서만 <paramref name="done"/>에 알린다.</summary>
    private static void FinishSocial(Session session, bool link, Action<string> done)
    {
        if (link && session != null && session.uid == Uid && string.IsNullOrEmpty(session.refreshToken))
        {
            session.refreshToken = _session.refreshToken;
        }
        if (!Accept(session, !link, _session.refreshToken))
        {
            done?.Invoke("storage");
            if (_pendingSave != null)
            {
                Restart();
            }
            return;
        }
        done?.Invoke(null);
        if (!link)
        {
            Restart();
        }
    }

    /// <summary>로그아웃 결과를 <paramref name="done"/>에 전달한다.</summary>
    internal static void Logout(Action<string> done) => End("auth/logout", done);

    /// <summary>계정 삭제 결과를 <paramref name="done"/>에 전달한다.</summary>
    internal static void DeleteAccount(Action<string> done) => End("auth/delete", done);

    /// <summary>서버의 <paramref name="endpoint"/>에서 계정 종료를 승인받은 후 <paramref name="done"/>에 알린다.</summary>
    private static void End(string endpoint, Action<string> done)
    {
        if (Begin(done))
        {
            NetworkManager.Instance.StartCoroutine(EndSession(endpoint, Generation, done));
        }
    }

    /// <summary><paramref name="endpoint"/>의 결과를 요청 시점의 <paramref name="generation"/>에서만 <paramref name="done"/>에 전달한다.</summary>
    private static IEnumerator EndSession(string endpoint, int generation, Action<string> done)
    {
        Result result = null;
        string failure = null;
        yield return NetworkManager.Instance.Post<Empty, Result>(endpoint, new Empty(), value => result = value, error => failure = error);
        if (generation != Generation)
        {
            yield break;
        }
        Busy = false;
        if (result == null || !result.ok)
        {
            if (endpoint == "auth/logout" && failure != null && failure.StartsWith("HTTP 503 ", StringComparison.Ordinal))
            {
                done("no_recovery");
                yield break;
            }
            done(failure != null && failure.StartsWith("HTTP 409 ", StringComparison.Ordinal) ? "conflict" : "network");
            yield break;
        }
        bool cleared = ClearDevice(_session.refreshToken);
        if (!Switching)
        {
            done(cleared ? null : "storage");
            Restart();
        }
    }
}
