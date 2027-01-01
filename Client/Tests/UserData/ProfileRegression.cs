using System;
using System.Threading;
using PuzleBattleShared.Models;

/// <summary>실제 서버에 접속하지 않고 응답 순서와 실패를 제어한다.</summary>
internal sealed class NetworkManager
{
    public static NetworkManager Instance { get; set; }
    public string TestUid { get; set; }
    public bool IsInitialized { get; private set; }
    public int Requests { get; private set; }
    public Action<UserIdentity> Respond;
    public Action<SessionCheck.Status> RespondSession;
    public CancellationToken SessionToken;
    public Action<string> Fail;
    public Action<AuthLoginResponse> Authorize;

    /// <summary>네트워크 준비 상태를 기록한다.</summary>
    public void Initialize() => IsInitialized = true;

    /// <summary>기본 정보 요청의 경로를 검증하고 성공·실패 콜백을 보관한다.</summary>
    public void Get<T>(string endpoint, Action<T> success, Action<string> failure, CancellationToken cancellation = default)
    {
        if (IsInitialized && endpoint == "user/session")
        {
            SessionToken = cancellation;
            RespondSession = data => success((T)(object)data);
            Fail = failure;
            return;
        }
        if (!IsInitialized || endpoint != "user/identity")
        {
            throw new InvalidOperationException("잘못된 기본 정보 요청");
        }
        Requests++;
        Respond = data => success((T)(object)data);
        Fail = failure;
    }

    /// <summary>계정 요청의 경로와 본문을 확인하고 응답 전달 시점을 테스트에서 정한다.</summary>
    public object Post<T, R>(string endpoint, T body, Action<R> success, Action<string> failure)
    {
        if (body is not AuthLoginRequest)
        {
            return SessionRegression.Send(endpoint, body, success, failure);
        }
        if (!IsInitialized || (endpoint != "auth/login" && endpoint != "auth/link"))
        {
            failure("잘못된 계정 요청");
            return null;
        }
        Authorize = data => success((R)(object)data);
        return null;
    }

    /// <summary>브라우저 인증과 종료 요청 <paramref name="routine"/>을 순서대로 완료한다.</summary>
    public void StartCoroutine(System.Collections.IEnumerator routine) => SessionRegression.Run(routine);
}

/// <summary>서버에서 확인한 프로필만 사용하고 오래된 응답을 거르는지 검사한다.</summary>
internal static class ProfileRegression
{
    /// <summary>검사 결과가 거짓이면 실패한 동작을 알린다.</summary>
    private static void Check(bool valid, string message)
    {
        if (!valid)
        {
            throw new InvalidOperationException(message);
        }
    }

    /// <summary>모의 <paramref name="network"/>에서 진행 저장·씬 이동이 취소한 조회의 늦은 성공과 실패를 검사한다.</summary>
    private static void CheckSession(NetworkManager network)
    {
        SessionCheck session = new SessionCheck();
        int replies = 0;
        SessionCheck.Status received = null;
        session.Request(_ => replies++);
        CancellationToken old = network.SessionToken;
        Action<SessionCheck.Status> late = network.RespondSession;
        Action<string> error = network.Fail;
        session.Request(_ => replies++);
        Check(network.SessionToken == old, "진행 중인 접속 확인 중복 방지");
        session.Cancel();
        Check(old.IsCancellationRequested, "씬 전환 시 조회 취소");
        session.Request(status => received = status);
        SessionCheck.Status current = new SessionCheck.Status { uid = "b", revision = 4, dataVersion = "v", serverUtc = 1 };
        late(current);
        error("이전 통신 실패");
        Check(replies == 0 && received == null, "취소한 접속 확인의 성공·오류 무시");
        network.RespondSession(current);
        Check(received == current, "취소 뒤 새 조회의 응답 반영");
        session.Request(status => received = status);
        network.Fail("연결 끊김");
        Check(received == null, "현재 요청의 통신 실패 전달");
    }

    /// <summary>개발용 UID를 무시하는 구형 서버의 기본 계정 응답으로 진행하지 않는지 <paramref name="network"/>에서 확인한다.</summary>
    private static void CheckTestUid(NetworkManager network)
    {
        IdentityLayer identity = new IdentityLayer();
        string error = null;
        network.TestUid = "Dev_10001";
        identity.Request(null, message => error = message);
        network.Respond(new UserIdentity { uid = "dev_10001", nickname = "기본", serverUtc = 1 });
        Check(!identity.IsVerified && identity.Profile == null && error != null, "첫 조회부터 개발용 UID의 대소문자 확인");
        identity.Request(null, null);
        network.Respond(new UserIdentity { uid = "Dev_10001", nickname = "첫째", serverUtc = 2 });
        Check(identity.IsVerified && identity.Profile.Uid == network.TestUid, "개발용 UID가 일치하는 응답만 적용");
        network.TestUid = string.Empty;
    }

    /// <summary>기존 서버의 응답과 재전송 영수증을 최신 조회 번호에 따라 구분한다.</summary>
    private static void CheckReceiptRevision()
    {
        UserIdentity receipt = new UserIdentity { uid = "a", revision = 8, freeGold = 50, serverUtc = 100, lives = 1 };
        UserProfile previous = new UserProfile(new UserIdentity { uid = "a", revision = 7, serverUtc = 200 });
        Check(!receipt.IsOutdated(0, previous), "현재 번호를 보내지 않는 구형 서버의 정상 승인");
        Check(!receipt.IsOutdated(8, new UserProfile(receipt)), "같은 번호의 직전 승인 재전송");
        Check(receipt.IsOutdated(9, previous), "승인 이후 다른 행동이 확정된 영수증 차단");
        UserProfile latest = new UserProfile(new UserIdentity { uid = "a", revision = 10, freeGold = 200 });
        Check(receipt.IsOutdated(0, latest) && receipt.IsOutdated(8, latest), "재접속 조회보다 오래된 잔액 차단");
        IdentityLayer identity = new IdentityLayer();
        identity.SetData(new UserIdentity { uid = "a", revision = 8, freeGold = 50, serverUtc = 700, lives = 2 });
        identity.SetProfile(receipt.ProfileForReceipt(identity.Profile));
        Check(identity.Profile.ServerUtc == 700 && identity.Profile.Lives == 2, "동일 승인 재전송 시 재접속 시각과 충전된 라이프 유지");
        Check(receipt.ProfileForReceipt(previous).FreeGold == 50, "변경 번호가 다르면 늦은 조회 시각보다 새 승인 우선");
        UserProfile other = new UserProfile(new UserIdentity { uid = "b", revision = 8, serverUtc = 700 });
        Check(receipt.ProfileForReceipt(other).Uid == "a", "같은 변경 번호라도 다른 UID의 프로필 제외");
        UserProfile earlier = new UserProfile(new UserIdentity { uid = "a", revision = 8, serverUtc = 90 });
        Check(receipt.ProfileForReceipt(earlier).ServerUtc == 100, "조회 이후 승인한 영수증의 시각 적용");
    }

    /// <summary>기본 정보 조회·재시도와 계정 전환 순서를 검증한다.</summary>
    private static void Main()
    {
        IdentityLayer identity = new IdentityLayer();
        int success = 0;
        int failure = 0;
        int changes = 0;
        identity.Changed += profile => changes++;
        Action loaded = () => success++;
        Action<string> failed = error => failure++;

        identity.Request(loaded, failed);
        Check(!identity.IsVerified && !identity.IsLoading && failure == 1, "네트워크 미준비");
        NetworkManager network = new NetworkManager();
        NetworkManager.Instance = network;
        identity.Request(loaded, failed);
        identity.Request(loaded, failed);
        Check(network.Requests == 1 && identity.IsLoading, "중복 요청 합류");
        network.Fail("연결 실패");
        Check(failure == 3 && success == 0 && identity.Profile == null, "더미 계정 금지");
        identity.Request(loaded, failed);
        network.Respond(new UserIdentity { uid = "  " });
        Check(!identity.IsVerified && failure == 4, "빈 ID 차단");

        UserIdentity data = new UserIdentity { uid = "a", nickname = "첫째", serverUtc = 1, lives = 5, freeDia = ulong.MaxValue - 1, paidDia = 1, freeGold = 3, paidGold = 4 };
        Check(new UserProfile(data).LeagueRank == null, "리그 등급이 없는 기존 응답");
        data.leagueRank = "실버 II";
        identity.Request(loaded, failed);
        identity.Request(loaded, failed);
        network.Respond(data);
        data.freeDia = ulong.MaxValue;
        Check(!UserProfile.IsValid(data), "무료·유료 다이아 합계 초과 차단");
        data.freeDia = 0;
        data.leagueRank = null;
        Check(identity.Profile.LeagueRank == "실버 II", "리그 등급 응답 복사");
        Check(identity.IsVerified && changes == 1 && success == 2, "합류한 요청 완료");
        Check(identity.Profile.TotalDia == ulong.MaxValue && identity.Profile.TotalGold == 7, "응답 복사와 합계");

        identity.Request(loaded, failed);
        network.Fail("갱신 실패");
        Check(!identity.IsVerified && identity.Profile.Uid == "a" && changes == 1, "이전 프로필로 진행 금지");
        identity.Request(loaded, failed);
        network.Respond(new UserIdentity { uid = "b", nickname = "둘째", serverUtc = 2 });
        Check(!identity.IsVerified && identity.Profile.Uid == "a", "다른 계정 응답 차단");

        identity.Request(loaded, failed);
        Action<UserIdentity> late = network.Respond;
        AuthLayer auth = new AuthLayer();
        auth.Login(default, "", "", "", "", result => identity.SetLoginData(result.user), failed);
        network.Authorize(new AuthLoginResponse { user = new UserData { uid = "b" } });
        late(data);
        Check(identity.IsVerified && identity.Profile.Uid == "b" && changes == 2, "계정 전환 후 이전 조회 무시");
        auth.Link("b", default, "", "", result => identity.SetLoginData(result.user), failed);
        identity.Request(loaded, failed);
        auth.Clear();
        identity.Clear();
        network.Respond(data);
        network.Authorize(new AuthLoginResponse { user = new UserData { uid = data.uid } });
        Check(!identity.IsVerified && !auth.IsLoggedIn && identity.Profile == null && changes == 3, "로그아웃 후 응답 무시");
        CheckSession(network);
        CheckTestUid(network);
        CheckReceiptRevision();
        SessionRegression.Verify();
        PendingActionRegression.Verify();
        Console.WriteLine("프로필, 계정 전환, 게스트 복구·갱신, 로그아웃 및 대기 요청 복구 검사 통과");
    }
}
