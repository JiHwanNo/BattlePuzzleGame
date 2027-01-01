using System;
using UnityEngine;
using System.Threading;

/// <summary>
/// 서버 통신 및 API 호출/응답을 관리하는 싱글톤 매니저.
/// HttpNetworkClient를 보유하며, 외부에 요청 메서드를 제공합니다.
/// </summary>
public class NetworkManager : MonoBehaviour
{
    private static NetworkManager _instance;
    [Tooltip("타이틀을 거치지 않고 로비·게임 씬을 직접 실행할 때의 테스트 계정 설정")]
    [SerializeField] private ServiceSettings _directEntrySettings;

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static NetworkManager Instance => _instance;

    /// <summary> HTTP 클라이언트 </summary>
    private HttpNetworkClient _client;

    /// <summary> 서버 base URL </summary>
    private string _baseUrl = "http://localhost:7777";

    /// <summary> 현재 설정된 서버 base URL </summary>
    public string BaseUrl => _baseUrl;

    /// <summary>첫 요청 전에 고정한 개발용 UID다. 빈 값이면 서버의 기본 계정을 쓴다.</summary>
    internal string TestUid { get; private set; } = string.Empty;

    /// <summary> 클라이언트 초기화 완료 여부 </summary>
    public bool IsInitialized => _client != null;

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

    /// <summary>지정한 <paramref name="baseUrl"/>을 사용한다. 씬 직접 실행 시 공용 씬에서 테스트 계정 설정을 읽는다.</summary>
    public void Initialize(string baseUrl = null)
    {
        if (baseUrl == null && _directEntrySettings != null)
        {
            string server = _directEntrySettings.ServerBaseUrl;
            if (server.Length == 0 && _directEntrySettings.Environment != ServiceEnvironment.Dev)
            {
                server = "https://server-not-configured.invalid";
            }
            Initialize(server, _directEntrySettings.TestUid, _directEntrySettings.UsesGuestLogin);
            return;
        }
        Initialize(baseUrl, string.Empty, false);
    }

    /// <summary>첫 요청 전에 <paramref name="baseUrl"/>과 <paramref name="testUid"/>, 인증 여부 <paramref name="login"/>을 적용한다.</summary>
    internal void Initialize(string baseUrl, string testUid, bool login)
    {
        if (!string.IsNullOrEmpty(baseUrl))
        {
            _baseUrl = baseUrl;
        }

        TestUid = testUid;
        GameSession.Configure(_baseUrl.TrimEnd('/'), login);
        _client = new HttpNetworkClient(this, _baseUrl, TestUid);
        Debug.Log($"[NetworkManager] 초기화 완료: {_baseUrl}");
    }

    /// <summary>
    /// GET 요청을 서버에 전송합니다.
    /// </summary>
    /// <typeparam name="TResponse">응답 데이터 타입</typeparam>
    /// <param name="endpoint">API 엔드포인트 경로</param>
    /// <param name="onSuccess">성공 시 호출되는 콜백</param>
    /// <param name="onFailed">실패 시 호출되는 콜백</param>
    /// <returns>코루틴 핸들</returns>
    /// <param name="cancellation">화면이 닫히면 조회를 취소할 수 있는 토큰</param>
    public Coroutine Get<TResponse>(string endpoint, Action<TResponse> onSuccess, Action<string> onFailed, CancellationToken cancellation = default)
    {
        if (_client == null)
        {
            string error = "[NetworkManager] 초기화되지 않았습니다. Initialize()를 먼저 호출하세요.";
            Debug.LogError(error);
            if (onFailed != null)
            {
                onFailed.Invoke(error);
            }
            return null;
        }

        return _client.Get(endpoint, onSuccess, onFailed, cancellation);
    }

    /// <summary>
    /// POST 요청을 서버에 전송합니다.
    /// </summary>
    /// <typeparam name="TRequest">요청 본문 데이터 타입</typeparam>
    /// <typeparam name="TResponse">응답 데이터 타입</typeparam>
    /// <param name="endpoint">API 엔드포인트 경로</param>
    /// <param name="body">요청 본문 데이터</param>
    /// <param name="onSuccess">성공 시 호출되는 콜백</param>
    /// <param name="onFailed">실패 시 호출되는 콜백</param>
    /// <returns>코루틴 핸들</returns>
    public Coroutine Post<TRequest, TResponse>(string endpoint, TRequest body, Action<TResponse> onSuccess, Action<string> onFailed)
    {
        if (_client == null)
        {
            string error = "[NetworkManager] 초기화되지 않았습니다. Initialize()를 먼저 호출하세요.";
            Debug.LogError(error);
            if (onFailed != null)
            {
                onFailed.Invoke(error);
            }
            return null;
        }

        return _client.Post<TRequest, TResponse>(endpoint, body, onSuccess, onFailed);
    }
}
