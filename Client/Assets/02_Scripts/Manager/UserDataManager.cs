using System;
using UnityEngine;
using PuzleBattleShared.Models;

/// <summary>
/// 유저 데이터를 관리하는 싱글톤 매니저.
/// 서버에서 유저 데이터를 로드하고 접근을 제공합니다.
/// </summary>
public class UserDataManager : MonoBehaviour
{
    private static UserDataManager _instance;

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static UserDataManager Instance => _instance;

    /// <summary>서버가 확인한 현재 계정 정보다. 첫 조회 전이나 로그아웃 후에는 비어 있다.</summary>
    public UserProfile Profile => Identity.Profile;

    /// <summary>기본 정보 갱신과 로그아웃을 화면에 알린다.</summary>
    public event Action<UserProfile> ProfileChanged
    {
        add => Identity.Changed += value;
        remove => Identity.Changed -= value;
    }

    public IdentityLayer Identity { get; } = new IdentityLayer();
    public AuthLayer Auth { get; } = new AuthLayer();

    /// <summary>
    /// 싱글톤 인스턴스 등록 및 중복 방지
    /// </summary>
    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
    }

    /// <summary>필수 확인 단계에서 캐시를 사용하지 않고 현재 조회의 성공 또는 실패까지 기다린다.</summary>
    public System.Collections.IEnumerator VerifyIdentity()
    {
        LoadIdentity(null, null, true);
        while (Identity.IsLoading)
        {
            yield return null;
        }
    }

    /// <summary>유저 정보 확인 후 <paramref name="lobby"/> 진입에 필요한 카드와 진행도까지 기다린다.</summary>
    internal System.Collections.IEnumerator VerifyProgress(bool lobby)
    {
        yield return VerifyIdentity();
        if (Identity.IsVerified)
        {
            yield return ServerProgress.Connect(Identity, lobby);
        }
    }

    /// <summary>기본 정보를 조회해 성공·실패를 알린다. 강제 갱신이면 캐시를 건너뛰고 진행 중인 요청에 합류한다.</summary>
    public void LoadIdentity(Action onComplete, Action<string> onFailed, bool forceRefresh = false)
    {
        if (Identity.IsVerified && !forceRefresh)
        {
            if (onComplete != null)
            {
                onComplete();
            }
            return;
        }
        Identity.Request(onComplete, onFailed);
    }

    /// <summary>
    /// 서버 로그인 API를 호출하고 응답 유저 데이터를 Identity에 반영합니다.
    /// </summary>
    public void Login(
        AuthProvider provider,
        string providerUserId,
        string nickname,
        string email,
        Action<AuthLoginResponse> onComplete,
        Action<string> onFailed)
    {
        Auth.Login(
            provider,
            providerUserId,
            nickname,
            email,
            Identity.IsVerified ? Profile.Uid : string.Empty,
            response => ApplyAccount(response, onComplete),
            onFailed
        );
    }

    /// <summary>
    /// 현재 Identity 유저에 소셜 계정을 연동합니다.
    /// </summary>
    public void LinkAuthAccount(
        AuthProvider provider,
        string providerUserId,
        string email,
        Action<AuthLoginResponse> onComplete,
        Action<string> onFailed)
    {
        if (!Identity.IsVerified)
        {
            string error = "[UserDataManager] 연동할 유저 데이터가 없습니다. LoadIdentity 또는 Login을 먼저 호출하세요.";
            Debug.LogError(error);
            if (onFailed != null)
            {
                onFailed(error);
            }
            return;
        }

        Auth.Link(
            Profile.Uid,
            provider,
            providerUserId,
            email,
            response => ApplyAccount(response, onComplete),
            onFailed
        );
    }

    /// <summary>검증된 로그인·연동 응답을 먼저 반영한 뒤 호출자에게 알린다.</summary>
    private void ApplyAccount(AuthLoginResponse response, Action<AuthLoginResponse> onComplete)
    {
        if (Profile != null && Profile.Uid != response.user.uid)
        {
            ServerProgress.Clear();
            LobbyFieldSkin.ResetSelection();
        }
        Identity.SetLoginData(response.user);
        if (onComplete != null)
        {
            onComplete(response);
        }
    }

    /// <summary>로그아웃 시 진행 중인 계정 요청과 기본 정보를 함께 정리한다.</summary>
    public void ClearAll()
    {
        Auth.Clear();
        ServerProgress.Clear();
        StageInjection.ResetForAccount();
        LobbyFieldSkin.ResetSelection();
        Identity.Clear();
    }
}
