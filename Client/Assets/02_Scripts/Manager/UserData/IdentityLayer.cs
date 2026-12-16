using System;
using PuzleBattleShared.Models;

/// <summary>서버가 확정한 계정 기본 정보다. 로컬 방어 골드와 진행도는 포함하지 않는다.</summary>
public sealed class UserProfile
{
    public string Uid { get; }
    public string Nickname { get; }
    public int FreeCoin { get; }
    public int PaidCoin { get; }
    public int FreeDia { get; }
    public int PaidDia { get; }
    public long TotalCoin => (long)FreeCoin + PaidCoin;
    public long TotalDia => (long)FreeDia + PaidDia;

    /// <summary>응답 <paramref name="data"/>의 값을 복사해 이후 응답 객체의 수정과 분리한다.</summary>
    internal UserProfile(UserData data)
    {
        Uid = data.uid;
        Nickname = data.nickname;
        FreeCoin = data.freeCoin;
        PaidCoin = data.paidCoin;
        FreeDia = data.freeDia;
        PaidDia = data.paidDia;
    }

    /// <summary>조회·로그인·연동 응답 <paramref name="data"/>에 계정 식별자가 있는지 검사한다.</summary>
    internal static bool IsValid(UserData data) => data != null && !string.IsNullOrWhiteSpace(data.uid);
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

    /// <summary>같은 조회를 기다리는 <paramref name="onComplete"/>와 <paramref name="onFailed"/>에 결과를 전달한다.</summary>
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

        /// <summary>현재 요청의 응답 <paramref name="data"/>만 반영한다.</summary>
        void Receive(UserData data)
        {
            if (revision != _revision)
            {
                return;
            }
            if (!UserProfile.IsValid(data))
            {
                Fail("서버 응답에 계정 정보가 없습니다.");
                return;
            }
            if (Profile != null && Profile.Uid != data.uid)
            {
                Fail("기존 계정과 다른 응답입니다. 다시 로그인해 주세요.");
                return;
            }
            SetData(data);
        }

        /// <summary>현재 요청의 실패 사유 <paramref name="error"/>만 전달한다.</summary>
        void Reject(string error)
        {
            if (revision == _revision)
            {
                Fail(error);
            }
        }

        network.Get<UserData>(Endpoint, Receive, Reject);
    }

    /// <summary>진행 중인 요청을 끝내고 늦게 도착하는 이전 응답을 무효화한다.</summary>
    private void EndRequest()
    {
        _revision++;
        IsLoading = false;
        _onLoaded = null;
        _onFailed = null;
    }

    /// <summary>최근 정상 정보는 유지하고 조회 실패 <paramref name="error"/>를 알린다.</summary>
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

    /// <summary>조회나 로그인으로 확인된 <paramref name="data"/>를 반영하고 대기 중인 조회를 완료한다.</summary>
    internal void SetData(UserData data)
    {
        Action loaded = _onLoaded;
        EndRequest();
        Profile = new UserProfile(data);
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
