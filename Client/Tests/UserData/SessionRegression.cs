using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>실제 세션 코루틴과 모의 서버를 함께 실행한다.</summary>
internal static class SessionRegression
{
    private const string Server = "https://example.invalid";
    private const string Guest = """{"uid":"guest","accessToken":"a","refreshToken":"r","googleAvailable":true}""";
    private const string Linked = """{"uid":"guest","accessToken":"b","refreshToken":"","googleAvailable":true,"googleLinked":true}""";
    private static readonly Queue<(string Path, string Reply)> _replies = new();
    private static string _replaceDuringRequest;
    private static readonly JsonSerializerOptions _options = new() { IncludeFields = true };

    /// <summary><paramref name="valid"/>가 거짓이면 <paramref name="context"/> 검사를 중단한다.</summary>
    private static void Check(bool valid, string context)
    {
        if (!valid)
        {
            throw new InvalidOperationException(context);
        }
    }

    /// <summary>모의 요청 <paramref name="path"/>의 <paramref name="body"/>를 검사하고
    /// 예상된 응답을 <paramref name="success"/> 또는 <paramref name="failure"/>에 전달한다.</summary>
    internal static IEnumerator Send<T, R>(string path, T body, Action<R> success, Action<string> failure)
    {
        (string expected, string response) = _replies.Dequeue();
        Check(path == "auth/" + expected, path);
        if (expected == "refresh")
        {
            string sent = JsonSerializer.SerializeToElement(body, _options).GetProperty("refreshToken").GetString();
            Check(sent == DeviceSessionStore.Token, "저장된 자격으로 복구");
        }
        if (_replaceDuringRequest != null)
        {
            DeviceSessionStore.Token = _replaceDuringRequest;
            _replaceDuringRequest = null;
        }
        if (expected == "poll" && response.StartsWith("HTTP ", StringComparison.Ordinal))
        {
            try
            {
                DeviceSessionStore.TryReplace(Server, "r", null);
            }
            catch (InvalidOperationException)
            {
                Check(DeviceSessionStore.Locked, "복구 승인 중 다른 창의 자격 삭제 차단");
            }
            Check(DeviceSessionStore.Token == "r", "복구 확정 전후 기기 자격 보존");
            GameSession.CancelSocial();
        }
        if (response.StartsWith("HTTP ", StringComparison.Ordinal))
        {
            failure?.Invoke(response);
        }
        else
        {
            success?.Invoke(JsonSerializer.Deserialize<R>(response, _options));
        }
        yield break;
    }

    /// <summary>검사할 <paramref name="routine"/>과 하위 요청을 끝까지 실행한다.</summary>
    internal static void Run(IEnumerator routine)
    {
        while (routine.MoveNext())
        {
            if (routine.Current is IEnumerator nested)
            {
                Run(nested);
            }
        }
    }

    /// <summary>게스트 최초 발급, 앱 재접속, 재인증, 연동, 세션 만료를 검사한다.</summary>
    internal static void Verify()
    {
        Check(!GameSession.IsSecure("http://example.invalid") && GameSession.IsSecure(Server) &&
            GameSession.IsSecure("http://127.0.0.1:7777"), "인증 전송 주소 제한");
        VerifyExclusiveSession();
        GameSession.Configure(Server, true);
        _replies.Enqueue(("guest", Guest));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.Uid == "guest" && DeviceSessionStore.Token == "r", "첫 접속 계정 저장");
        Check(DeviceSessionStore.SessionLocked, "접속 성공 후 실행 잠금 유지");
        GameSession.Configure(Server, true);
        _replies.Enqueue(("refresh", "HTTP 503 unavailable"));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.AccessToken == null && DeviceSessionStore.Token == "r", "서버 장애 중 새 계정 생성 금지");
        Check(!DeviceSessionStore.SessionLocked, "최초 접속 실패 후 다른 창의 재시도 허용");
        _replies.Enqueue(("refresh", Guest));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.AccessToken == "a", "재접속 복구");
        _replies.Enqueue(("refresh", Guest.Replace("\"a\"", "\"new\"")));
        Run(GameSession.EnsureAccess("a"));
        Run(GameSession.EnsureAccess("a"));
        Check(GameSession.AccessToken == "new", "늦은 401은 같은 갱신 결과 재사용");
        _replies.Enqueue(("start", """{"url":"https://accounts.google.com/o/oauth2/v2/auth","pollToken":"p"}"""));
        _replies.Enqueue(("poll", """{"status":"ok","session":""" + Linked + "}"));
        string result = "pending";
        GameSession.Social("google", true, value => result = value);
        Check(result == null && GameSession.GoogleLinked && DeviceSessionStore.Token == "r", "연동 후 같은 계정 유지");
        _replies.Enqueue(("logout", "HTTP 503 unavailable"));
        GameSession.Logout(value => result = value);
        Check(result == "no_recovery" && DeviceSessionStore.Token == "r" && !GameSession.Switching,
            "유일한 제공자 중단 시 로그아웃 거절");
        _replies.Enqueue(("logout", """{"ok":true}"""));
        GameSession.Logout(value => result = value);
        Check(result == null && GameSession.Switching && DeviceSessionStore.Token == null, "종료 승인 후 세션 초기화");
        GameSession.Configure(Server, true);
        DeviceSessionStore.Token = "r";
        _replies.Enqueue(("refresh", "HTTP 401 unauthorized"));
        _replies.Enqueue(("guest", Guest));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.AccessToken == "a", "이전 세션 만료 시 시작 화면에서 게스트 복구");
        Check(GameSession.TakeExpiryNotice() && !GameSession.TakeExpiryNotice(), "자동 복구 안내 한 번만 표시");
        _replies.Enqueue(("refresh", "HTTP 401 unauthorized"));
        Run(GameSession.EnsureAccess("a"));
        Check(GameSession.Switching && GameSession.Uid == null && _replies.Count == 0, "플레이 중 세션 만료 시 타이틀 복귀");
        GameSession.Configure(Server, true);
        Check(GameSession.TakeExpiryNotice(), "타이틀 재진입 후에도 세션 만료 안내 유지");
        VerifySharedStore();
        VerifyCancel();
        UnityEngine.Application.Quit();
        Check(!DeviceSessionStore.SessionLocked, "게임 종료 후 실행 잠금 해제");
    }

    /// <summary>다른 창이 실행 중이면 최초 발급과 자동 갱신 요청 모두 서버로 보내지 않는다.</summary>
    private static void VerifyExclusiveSession()
    {
        GameSession.Configure(Server, true);
        using (DeviceSessionStore.AcquireSession(Server))
        {
            Run(GameSession.EnsureAccess(null));
            Check(GameSession.AccessToken == null && DeviceSessionStore.Token == null, "다른 창 실행 중 게스트 발급 차단");
            DeviceSessionStore.Token = "r";
            Run(GameSession.EnsureAccess(null));
            Check(GameSession.AccessToken == null && DeviceSessionStore.Token == "r", "다른 창 실행 중 갱신 차단");
        }
        _replies.Enqueue(("refresh", Guest));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.AccessToken == "a" && DeviceSessionStore.SessionLocked, "다른 창 종료 후 갱신 재시도");
        GameSession.Configure("https://another.invalid", true);
        Check(!DeviceSessionStore.SessionLocked, "서버 변경 시 이전 서버 잠금 해제");
        DeviceSessionStore.Token = null;
    }

    /// <summary>갱신·최초 발급·종료 응답이 다른 창의 자격을 지우거나 덮어쓰지 않는지 확인한다.</summary>
    private static void VerifySharedStore()
    {
        foreach (string response in new[] { Guest, "HTTP 401 unauthorized" })
        {
            GameSession.Configure(Server, true);
            DeviceSessionStore.Token = "r";
            _replaceDuringRequest = "other";
            _replies.Enqueue(("refresh", response));
            Run(GameSession.EnsureAccess(null));
            Check(GameSession.Switching && DeviceSessionStore.Token == "other", "늦은 갱신 응답");
        }
        GameSession.Configure(Server, true);
        DeviceSessionStore.Token = null;
        _replaceDuringRequest = "other";
        _replies.Enqueue(("guest", Guest));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.Switching && DeviceSessionStore.Token == "other", "동시 최초 발급");
        GameSession.Configure(Server, true);
        DeviceSessionStore.Token = "r";
        _replies.Enqueue(("refresh", Guest));
        Run(GameSession.EnsureAccess(null));
        _replaceDuringRequest = "other";
        _replies.Enqueue(("delete", """{"ok":true}"""));
        GameSession.DeleteAccount(error => { });
        Check(GameSession.Switching && DeviceSessionStore.Token == "other", "다른 창에서 교체한 자격 보존");
    }

    /// <summary>취소 응답 유실 시 재조회하며 확정된 복구와 결과 미확인을 구분한다.</summary>
    private static void VerifyCancel()
    {
        GameSession.Configure(Server, true);
        DeviceSessionStore.Token = "r";
        _replies.Enqueue(("refresh", Guest));
        Run(GameSession.EnsureAccess(null));
        const string start = """{"url":"https://accounts.google.com/o/oauth2/v2/auth","pollToken":"p"}""";
        const string failure = "HTTP 503 unavailable";
        _replies.Enqueue(("start", start));
        _replies.Enqueue(("poll", failure));
        _replies.Enqueue(("cancel", failure));
        _replies.Enqueue(("cancel", failure));
        _replies.Enqueue(("cancel", failure));
        string result = null;
        GameSession.Social("google", false, value => result = value);
        Check(result == "network" && !GameSession.Busy && DeviceSessionStore.Token == "r", "취소 결과 미확인");
        Check(GameSession.UnconfirmedBearer == "a" && DeviceSessionStore.Locked, "이전 자격으로 재조회 대기");
        _replies.Enqueue(("cancel", failure));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.UnconfirmedBearer == "a" && DeviceSessionStore.Token == "r", "통신 실패 중 승인 결과 유지");
        _replies.Enqueue(("cancel", """{"status":"ok","session":{"uid":"other","accessToken":"b","refreshToken":"new"}}"""));
        Run(GameSession.EnsureAccess(null));
        Check(GameSession.Switching && DeviceSessionStore.Token == "new" && !DeviceSessionStore.Locked, "기존 갱신 전 복구 확인");
        GameSession.Configure(Server, true);
        DeviceSessionStore.Token = "r";
        _replies.Enqueue(("refresh", Guest));
        Run(GameSession.EnsureAccess(null));
        _replies.Enqueue(("start", start));
        _replies.Enqueue(("poll", failure));
        _replies.Enqueue(("cancel", failure));
        _replies.Enqueue(("cancel", """{"status":"ok","session":{"uid":"other","accessToken":"b","refreshToken":"new"}}"""));
        GameSession.Social("google", false, value => result = value);
        Check(result == null && GameSession.Switching && DeviceSessionStore.Token == "new" && _replies.Count == 0,
            "취소 재시도에서 복구 성공 확인");
    }
}

/// <summary>검사용 단말에 복구 정보만 보관한다.</summary>
internal static class DeviceSessionStore
{
    internal static string Token;
    internal static bool Locked;
    internal static bool SessionLocked;

    /// <summary>실행 잠금은 자격 교체 시 사용하는 잠금과 독립적이다.</summary>
    private sealed class SessionGuard : IDisposable
    {
        /// <summary>실행 창의 접속을 끝낸다.</summary>
        public void Dispose() => SessionLocked = false;
    }

    /// <summary>모의 <paramref name="server"/>에 대한 다른 창의 동시 접속을 차단한다.</summary>
    internal static IDisposable AcquireSession(string server)
    {
        if (SessionLocked)
        {
            throw new System.IO.IOException("다른 창에서 접속 중");
        }
        SessionLocked = true;
        return new SessionGuard();
    }

    /// <summary>다른 창에서 같은 기기 자격을 변경하지 못하는 기간을 확인한다.</summary>
    private sealed class Guard : IDisposable
    {
        /// <summary>승인 결과를 처리한 뒤 잠금을 푼다.</summary>
        public void Dispose() => Locked = false;
    }

    /// <summary>모의 <paramref name="server"/>에 대해 복구 중 다른 창의 변경을 차단한다.</summary>
    internal static IDisposable Acquire(string server)
    {
        if (Locked)
        {
            throw new InvalidOperationException("이미 사용 중인 저장소");
        }
        Locked = true;
        return new Guard();
    }

    /// <summary>모의 서버 <paramref name="server"/>의 자격을 조회한다.</summary>
    internal static string Read(string server) => Token;
    /// <summary>모의 서버 <paramref name="server"/>에서 <paramref name="expected"/>가 일치하면 <paramref name="next"/>를 저장한다.</summary>
    internal static bool TryReplace(string server, string expected, string next, IDisposable held = null)
    {
        if (Locked && held == null)
        {
            throw new InvalidOperationException("다른 창에서 복구 중");
        }
        if (Token != expected)
        {
            return false;
        }
        Token = next;
        return true;
    }
}

/// <summary>서버 명령을 보낼 수 있는 로비를 가정한다.</summary>
internal static class ServerProgress
{
    internal static bool CanAct => true;
    /// <summary>검사 환경에는 정기 요청이 없다.</summary>
    internal static void CancelSessionCheck() { }
}

/// <summary>타이틀 이동 시점만 관찰한다.</summary>
internal sealed class Main
{
    internal static Main Instance { get; } = new Main();
    /// <summary>테스트에서는 씬 로드를 생략한다.</summary>
    internal void RestartAccount() { }
}

namespace UnityEngine
{
    /// <summary>테스트 동안 안내 로그를 생략한다.</summary>
    internal static class Debug
    {
        /// <summary>오류 <paramref name="message"/>를 무시한다.</summary>
        internal static void LogError(string message) { }
        /// <summary>경고 <paramref name="message"/>를 무시한다.</summary>
        internal static void LogWarning(string message) { }
    }
    /// <summary>브라우저에서 돌아온 상태를 가정한다.</summary>
    internal static class Application
    {
        internal static event Action quitting;
        /// <summary>플레이 종료를 알린다.</summary>
        internal static void Quit() => quitting?.Invoke();
        internal static bool isFocused => true;
        /// <summary>브라우저 주소 <paramref name="url"/>를 외부에 전달하지 않는다.</summary>
        internal static void OpenURL(string url) { }
    }
    /// <summary>대기 루프마다 가상 시간을 1초씩 진행한다.</summary>
    internal static class Time
    {
        private static double _now;
        internal static double realtimeSinceStartupAsDouble => _now++;
    }
}
