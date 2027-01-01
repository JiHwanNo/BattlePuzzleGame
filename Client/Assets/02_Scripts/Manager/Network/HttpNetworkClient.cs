using System;
using System.Collections;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// UnityWebRequest 기반 HTTP 클라이언트.
/// REST API 서버와 JSON 형식으로 통신합니다.
/// </summary>
public class HttpNetworkClient
{
    /// <summary> 코루틴 실행을 위한 MonoBehaviour 참조 </summary>
    private readonly MonoBehaviour _coroutineRunner;

    /// <summary> 서버 base URL (예: http://localhost:7777) </summary>
    private readonly string _baseUrl;
    private readonly string _testUid;

    /// <summary><paramref name="coroutineRunner"/>에서 <paramref name="baseUrl"/>로 요청한다.
    /// 선택한 <paramref name="testUid"/>는 로컬 계정 API에서만 사용한다.</summary>
    public HttpNetworkClient(MonoBehaviour coroutineRunner, string baseUrl, string testUid = "")
    {
        _coroutineRunner = coroutineRunner;
        _baseUrl = baseUrl.TrimEnd('/');
        _testUid = testUid;
    }

    /// <summary>
    /// GET 요청을 전송하고 응답을 역직렬화하여 콜백으로 반환합니다.
    /// </summary>
    /// <typeparam name="TResponse">응답 데이터 타입</typeparam>
    /// <param name="endpoint">API 엔드포인트 경로</param>
    /// <param name="onSuccess">성공 시 호출되는 콜백</param>
    /// <param name="onFailed">실패 시 호출되는 콜백</param>
    /// <returns>코루틴 핸들</returns>
    /// <param name="cancellation">화면을 닫을 때 조회를 중단하는 토큰</param>
    public Coroutine Get<TResponse>(string endpoint, Action<TResponse> onSuccess, Action<string> onFailed, CancellationToken cancellation = default) =>
        _coroutineRunner.StartCoroutine(CoGet(endpoint, onSuccess, onFailed, cancellation));

    /// <summary>
    /// POST 요청을 전송하고 응답을 역직렬화하여 콜백으로 반환합니다.
    /// </summary>
    /// <typeparam name="TRequest">요청 본문 데이터 타입</typeparam>
    /// <typeparam name="TResponse">응답 데이터 타입</typeparam>
    /// <param name="endpoint">API 엔드포인트 경로</param>
    /// <param name="body">요청 본문 데이터</param>
    /// <param name="onSuccess">성공 시 호출되는 콜백</param>
    /// <param name="onFailed">실패 시 호출되는 콜백</param>
    /// <returns>코루틴 핸들</returns>
    public Coroutine Post<TRequest, TResponse>(string endpoint, TRequest body, Action<TResponse> onSuccess, Action<string> onFailed) => _coroutineRunner.StartCoroutine(CoPost(endpoint, body, onSuccess, onFailed));

    /// <summary>
    /// GET 요청 코루틴. UnityWebRequest로 서버에 요청을 보내고 JSON 응답을 파싱합니다.
    /// </summary>
    /// <typeparam name="TResponse">응답 데이터 타입</typeparam>
    /// <param name="endpoint">API 엔드포인트 경로</param>
    /// <param name="onSuccess">성공 콜백</param>
    /// <param name="onFailed">실패 콜백</param>
    /// <param name="cancellation">취소된 조회의 콜백을 생략하는 토큰</param>
    private IEnumerator CoGet<TResponse>(string endpoint, Action<TResponse> onSuccess, Action<string> onFailed, CancellationToken cancellation)
    {
        string url = BuildUrl(endpoint);

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            yield return Send(request, endpoint, onSuccess, onFailed, cancellation);
        }
    }

    /// <summary>
    /// POST 요청 코루틴. 요청 본문을 JSON으로 직렬화하여 서버에 전송합니다.
    /// </summary>
    /// <typeparam name="TRequest">요청 본문 데이터 타입</typeparam>
    /// <typeparam name="TResponse">응답 데이터 타입</typeparam>
    /// <param name="endpoint">API 엔드포인트 경로</param>
    /// <param name="body">요청 본문</param>
    /// <param name="onSuccess">성공 콜백</param>
    /// <param name="onFailed">실패 콜백</param>
    private IEnumerator CoPost<TRequest, TResponse>(string endpoint, TRequest body, Action<TResponse> onSuccess, Action<string> onFailed)
    {
        string url = BuildUrl(endpoint);
        string jsonBody = JsonUtility.ToJson(body);
        byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);

        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            yield return Send(request, endpoint, onSuccess, onFailed);
        }
    }

    /// <summary>개발용 계정의 <paramref name="uid"/>가 헤더에 넣을 수 있는 서버 허용 형식인지 검사한다.</summary>
    private static bool IsValidTestUid(string uid)
    {
        if (uid.Length is < 1 or > 64)
        {
            return false;
        }
        foreach (char c in uid)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary><paramref name="endpoint"/>로 보낸 <paramref name="request"/>의 결과를 <paramref name="onSuccess"/> 또는 <paramref name="onFailed"/>로 전달한다.
    /// <paramref name="cancellation"/>이 취소되면 전송만 중단한다.</summary>
    private IEnumerator Send<TResponse>(UnityWebRequest request, string endpoint, Action<TResponse> onSuccess, Action<string> onFailed, CancellationToken cancellation = default)
    {
        if (cancellation.IsCancellationRequested)
        {
            yield break;
        }
        bool useTestUid = !string.IsNullOrEmpty(_testUid) && endpoint.TrimStart('/').StartsWith("user/", StringComparison.Ordinal);
        if (useTestUid && (!request.uri.IsLoopback || !IsValidTestUid(_testUid)))
        {
            if (onFailed != null)
            {
                onFailed("Test UID에는 영문·숫자·하이픈·밑줄 1~64자를 입력하고 로컬 서버 주소를 사용하세요.");
            }
            yield break;
        }
        UnityWebRequestAsyncOperation operation;
        try
        {
            request.timeout = 10;
            request.SetRequestHeader("Content-Type", "application/json");
            if (useTestUid)
            {
                request.redirectLimit = 0;
                request.SetRequestHeader("X-Dev-UID", _testUid);
            }
            operation = request.SendWebRequest();
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            if (onFailed != null)
            {
                onFailed("서버 요청을 시작하지 못했습니다. 접속 주소와 통신 설정을 확인해 주세요.");
            }
            yield break;
        }
        using (CancellationTokenRegistration registration = cancellation.CanBeCanceled ? cancellation.Register(request.Abort) : default)
        {
            yield return operation;
        }
        if (!cancellation.IsCancellationRequested)
        {
            HandleResponse(request, onSuccess, onFailed);
        }
    }

    /// <summary>
    /// 서버 응답을 처리합니다. 성공 시 JSON 역직렬화, 실패 시 에러 콜백 호출.
    /// </summary>
    /// <typeparam name="TResponse">응답 데이터 타입</typeparam>
    /// <param name="request">완료된 UnityWebRequest</param>
    /// <param name="onSuccess">성공 콜백</param>
    /// <param name="onFailed">실패 콜백</param>
    private void HandleResponse<TResponse>(UnityWebRequest request, Action<TResponse> onSuccess, Action<string> onFailed)
    {
        if (request.result != UnityWebRequest.Result.Success)
        {
            string errorMessage = $"HTTP {request.responseCode} [HttpNetworkClient] 요청 실패: {request.url} / {request.error}";
            Debug.LogError(errorMessage);
            if (onFailed != null)
            {
                onFailed.Invoke(errorMessage);
            }
            return;
        }

        TResponse responseData;
        try
        {
            responseData = JsonUtility.FromJson<TResponse>(request.downloadHandler.text);
        }
        catch (ArgumentException)
        {
            const string errorMessage = "[HttpNetworkClient] 서버 응답을 읽을 수 없습니다.";
            Debug.LogError(errorMessage);
            if (onFailed != null)
            {
                onFailed(errorMessage);
            }
            return;
        }
        if (onSuccess != null)
        {
            onSuccess(responseData);
        }
    }

    /// <summary>
    /// base URL과 endpoint를 결합하여 전체 URL을 생성합니다.
    /// </summary>
    /// <param name="endpoint">API 엔드포인트 경로</param>
    /// <returns>전체 URL 문자열</returns>
    private string BuildUrl(string endpoint)
    {
        string trimmedEndpoint = endpoint.TrimStart('/');
        return $"{_baseUrl}/{trimmedEndpoint}";
    }
}
