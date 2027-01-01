using System;
using System.Threading;
using PuzleBattleShared.Models;

/// <summary>필수 계정 조회나 진행 저장과 독립적으로 접속을 확인한다. 새 행동이 시작되면 이전 조회를 폐기한다.</summary>
internal sealed class SessionCheck
{
    /// <summary>계정과 판정 버전을 대조하고 경과 시간 표시만 갱신하는 읽기 전용 응답이다.</summary>
    [Serializable]
    internal sealed class Status
    {
#pragma warning disable CS0649
        public string uid;
        public long revision;
        public string dataVersion;
        public long serverUtc;
        public int idleWaves;
#pragma warning restore CS0649
    }

    private CancellationTokenSource _active;
    internal bool InFlight => _active != null;

    /// <summary>중복 조회를 생략하고 현재 요청의 응답 또는 실패 시 null을 <paramref name="completed"/>에 전달한다.</summary>
    internal void Request(Action<Status> completed)
    {
        if (_active != null)
        {
            return;
        }
        CancellationTokenSource request = new CancellationTokenSource();
        _active = request;

        /// <summary>취소되지 않은 요청의 <paramref name="status"/>만 반영한다.</summary>
        void Finish(Status status)
        {
            if (_active != request)
            {
                return;
            }
            _active = null;
            request.Dispose();
            completed(status);
        }

        NetworkManager.Instance.Get<Status>("user/session", Finish, _ => Finish(null), request.Token);
    }

    /// <summary>취소 과정에서 도착하는 오류도 무시하도록 먼저 현재 요청을 분리한다.</summary>
    internal void Cancel()
    {
        CancellationTokenSource request = _active;
        _active = null;
        request?.Cancel();
        request?.Dispose();
    }
}

/// <summary>카드와 진행도를 제외한 유저 정보 응답이다. 충전 시각은 UTC 초 단위다.</summary>
[Serializable]
public sealed class UserIdentity
{
    public string uid;
    public string nickname;
    public string leagueRank;
    public string localStore;
    public ulong freeGold;
    public ulong paidGold;
    public ulong freeDia;
    public ulong paidDia;
    public ulong lives;
    public long serverUtc;
    public long fullAtUtc;
    public long nextLifeAtUtc;
    public long revision;

    /// <summary>영수증이 서버의 현재 번호 <paramref name="latestRevision"/>나 최근 조회한 같은 계정의 <paramref name="profile"/>보다 오래됐는지 확인한다.</summary>
    internal bool IsOutdated(long latestRevision, UserProfile profile) =>
        latestRevision > revision || (profile != null && profile.Uid == uid && profile.Revision > revision);

    /// <summary>같은 계정·변경 번호에서 승인 이후 조회한 <paramref name="profile"/>의 서버 시각과 충전된 라이프를 유지한다.</summary>
    internal UserProfile ProfileForReceipt(UserProfile profile)
    {
        if (profile != null && profile.Uid == uid && profile.Revision == revision && profile.ServerUtc > serverUtc)
        {
            return profile;
        }
        return new UserProfile(this);
    }
}

/// <summary>마지막 서버 확인 시점의 유저 정보다.</summary>
public sealed class UserProfile
{
    public string Uid { get; }
    public string Nickname { get; }
    public string LeagueRank { get; }
    internal string LocalStore { get; }
    public ulong FreeGold { get; }
    public ulong PaidGold { get; }
    public ulong FreeDia { get; }
    public ulong PaidDia { get; }
    public ulong Lives { get; }
    public long FullAtUtc { get; }
    public long NextLifeAtUtc { get; }
    public long ServerUtc { get; }
    public long Revision { get; }
    public ulong TotalGold => FreeGold + PaidGold;
    public ulong TotalDia => FreeDia + PaidDia;

    /// <summary>응답 <paramref name="data"/>의 값을 복사해 이후 응답 객체의 수정과 분리한다.</summary>
    internal UserProfile(UserIdentity data)
    {
        Uid = data.uid;
        Nickname = data.nickname;
        LeagueRank = data.leagueRank;
        LocalStore = data.localStore;
        FreeGold = data.freeGold;
        PaidGold = data.paidGold;
        FreeDia = data.freeDia;
        PaidDia = data.paidDia;
        Lives = data.lives;
        FullAtUtc = data.fullAtUtc;
        NextLifeAtUtc = data.nextLifeAtUtc;
        ServerUtc = data.serverUtc;
        Revision = data.revision;
    }

    /// <summary>조회·로그인·연동 응답 <paramref name="data"/>에 계정 식별자가 있는지 검사한다.</summary>
    internal static bool IsValid(UserData data) => data != null && !string.IsNullOrWhiteSpace(data.uid) &&
        data.freeCoin >= 0 && data.paidCoin >= 0 && data.freeDia >= 0 && data.paidDia >= 0;

    /// <summary>서버 응답 <paramref name="data"/>에 진행 확인에 필요한 정보가 있는지 검사한다.</summary>
    internal static bool IsValid(UserIdentity data) => data != null && !string.IsNullOrWhiteSpace(data.uid) &&
        !string.IsNullOrWhiteSpace(data.nickname) && data.serverUtc > 0 && data.revision >= 0 &&
        data.fullAtUtc >= 0 && data.nextLifeAtUtc >= 0 &&
        data.freeGold <= ulong.MaxValue - data.paidGold && data.freeDia <= ulong.MaxValue - data.paidDia;
}

/// <summary>기본 정보 조회를 하나로 합치고 현재 계정의 마지막 정상 응답을 보관한다.</summary>
public sealed class IdentityLayer
{
    private const string Endpoint = "user/identity";
    private int _revision;
    private Action _onLoaded;
    private Action<string> _onFailed;

    public UserProfile Profile { get; private set; }
    /// <summary>이전 표시 정보와 별개로 마지막 서버 확인이 유효한지 나타낸다.</summary>
    public bool IsVerified { get; private set; }
    public bool IsLoading { get; private set; }
    public event Action<UserProfile> Changed;

    /// <summary>조회 결과를 <paramref name="onComplete"/> 또는 <paramref name="onFailed"/>로 알린다.</summary>
    public void Request(Action onComplete, Action<string> onFailed)
    {
        _onLoaded += onComplete;
        _onFailed += onFailed;
        if (IsLoading)
        {
            return;
        }
        IsLoading = true;
        int revision = _revision;
        NetworkManager network = NetworkManager.Instance;
        if (network == null)
        {
            Fail("네트워크 매니저가 준비되지 않았습니다.");
            return;
        }
        if (!network.IsInitialized)
        {
            network.Initialize();
        }

        /// <summary>최신 <paramref name="data"/>만 반영한다.</summary>
        void Receive(UserIdentity data)
        {
            if (revision != _revision)
            {
                return;
            }
            if (!UserProfile.IsValid(data))
            {
                Fail("계정 정보가 올바르지 않습니다.");
                return;
            }
            if (!string.IsNullOrEmpty(network.TestUid) && network.TestUid != data.uid)
            {
                Fail("서버 응답과 Test UID가 다릅니다. 로컬 서버의 개발 계정 설정을 확인해 주세요.");
                return;
            }
            if (GameSession.Enabled && GameSession.Uid != data.uid)
            {
                Fail("로그인한 계정과 기본 정보의 UID가 다릅니다.");
                return;
            }
            if (Profile != null && Profile.Uid != data.uid)
            {
                Fail("계정이 다릅니다. 다시 로그인해 주세요.");
                return;
            }
            SetData(data);
        }

        /// <summary>현재 요청의 <paramref name="error"/>를 알린다.</summary>
        void Reject(string error)
        {
            if (revision == _revision)
            {
                Fail(error);
            }
        }

        network.Get<UserIdentity>(Endpoint, Receive, Reject);
    }

    /// <summary>진행 중인 요청을 끝내고 늦게 도착하는 이전 응답을 무효화한다.</summary>
    private void EndRequest()
    {
        _revision++;
        IsLoading = false;
        _onLoaded = null;
        _onFailed = null;
    }

    /// <summary>프로필을 유지하고 <paramref name="error"/>를 알린다.</summary>
    private void Fail(string error)
    {
        Action<string> failed = _onFailed;
        EndRequest();
        IsVerified = false;
        if (failed != null)
        {
            failed(error);
        }
    }

    /// <summary>기존 로그인 응답 <paramref name="data"/>의 코인 필드를 골드로 변환한다.</summary>
    internal void SetLoginData(UserData data)
    {
        SetData(new UserIdentity
        {
            uid = data.uid, nickname = data.nickname, freeGold = (ulong)data.freeCoin, paidGold = (ulong)data.paidCoin,
            freeDia = (ulong)data.freeDia, paidDia = (ulong)data.paidDia
        });
    }

    /// <summary>유저 정보 <paramref name="data"/>로 대기 중인 조회를 완료한다.</summary>
    internal void SetData(UserIdentity data) => SetProfile(new UserProfile(data));

    /// <summary>선택한 최신 <paramref name="profile"/>을 반영하고 조회와 변경 알림을 완료한다.</summary>
    internal void SetProfile(UserProfile profile)
    {
        Action loaded = _onLoaded;
        EndRequest();
        Profile = profile;
        IsVerified = true;
        if (Changed != null)
        {
            Changed(Profile);
        }
        if (loaded != null)
        {
            loaded();
        }
    }

    /// <summary>로그아웃 시 프로필을 비우고 대기 중인 조회에 취소를 알린다.</summary>
    public void Clear()
    {
        Action<string> failed = _onFailed;
        EndRequest();
        Profile = null;
        IsVerified = false;
        if (Changed != null)
        {
            Changed(null);
        }
        if (failed != null)
        {
            failed("계정이 초기화되어 기본 정보 요청을 취소했습니다.");
        }
    }
}
