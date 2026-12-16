using System;
using PuzleBattleShared.Models;

/// <summary>
/// 로그인 및 계정 연동 레이어.
/// 게스트, 구글, 애플, 페이스북 계정과 서버 유저 데이터를 연결합니다.
/// </summary>
public class AuthLayer
{
    private const string LOGIN_ENDPOINT = "auth/login";
    private const string LINK_ENDPOINT = "auth/link";

    private int _revision;

    public AuthLoginResponse LastResponse { get; private set; }
    public bool IsLoggedIn { get; private set; }

    /// <summary>제공자와 계정 식별자, 닉네임, 이메일, 기존 유저 ID로 로그인을 요청하고 성공 또는 실패를 알린다.</summary>
    public void Login(
        AuthProvider provider,
        string providerUserId,
        string nickname,
        string email,
        string uid,
        Action<AuthLoginResponse> onComplete,
        Action<string> onFailed)
    {
        AuthLoginRequest request = new AuthLoginRequest
        {
            provider = provider,
            providerUserId = providerUserId,
            uid = uid,
            nickname = nickname,
            email = email
        };

        Send(LOGIN_ENDPOINT, request, onComplete, onFailed);
    }

    /// <summary>현재 유저 ID에 제공자와 계정 식별자, 이메일을 연동하고 성공 또는 실패를 알린다.</summary>
    public void Link(
        string uid,
        AuthProvider provider,
        string providerUserId,
        string email,
        Action<AuthLoginResponse> onComplete,
        Action<string> onFailed)
    {
        AuthLoginRequest request = new AuthLoginRequest
        {
            uid = uid,
            provider = provider,
            providerUserId = providerUserId,
            email = email
        };

        Send(LINK_ENDPOINT, request, onComplete, onFailed);
    }

    /// <summary>지정 경로에 계정 요청을 보내고 최신 요청의 성공 또는 실패만 호출자에게 전달한다.</summary>
    private void Send(string endpoint, AuthLoginRequest request, Action<AuthLoginResponse> onComplete, Action<string> onFailed)
    {
        int revision = ++_revision;

        /// <summary>서버 실패 또는 응답 검증 오류 <paramref name="error"/>를 전달한다.</summary>
        void Reject(string error)
        {
            if (onFailed != null)
            {
                onFailed(revision == _revision ? error : "이전 계정 요청이 취소되었습니다.");
            }
        }

        /// <summary>로그아웃이나 새 요청 전의 <paramref name="response"/>가 현재 계정을 덮어쓰지 않게 한다.</summary>
        void Receive(AuthLoginResponse response)
        {
            if (revision != _revision || response == null || !UserProfile.IsValid(response.user))
            {
                Reject("서버 응답에 계정 정보가 없습니다.");
                return;
            }
            LastResponse = response;
            IsLoggedIn = true;
            if (onComplete != null)
            {
                onComplete(response);
            }
        }

        NetworkManager network = NetworkManager.Instance;
        if (network == null)
        {
            Reject("네트워크 매니저가 준비되지 않았습니다.");
            return;
        }
        if (!network.IsInitialized)
        {
            network.Initialize();
        }
        network.Post<AuthLoginRequest, AuthLoginResponse>(endpoint, request, Receive, Reject);
    }

    /// <summary>진행 중인 응답을 무효화하고 로그인 상태를 비운다.</summary>
    public void Clear()
    {
        _revision++;
        LastResponse = null;
        IsLoggedIn = false;
    }
}
