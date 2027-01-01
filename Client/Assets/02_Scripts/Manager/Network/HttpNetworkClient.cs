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
        _coroutineRunner.StartCoroutine(Request(endpoint, null, onSuccess, onFailed, cancellation));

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
    public Coroutine Post<TRequest, TResponse>(string endpoint, TRequest body, Action<TResponse> onSuccess, Action<string> onFailed) => _coroutineRunner.StartCoroutine(Request(endpoint, Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)), onSuccess, onFailed));

    /// <summary><paramref name="endpoint"/>로 같은 <paramref name="body"/>를 보내며 세션 만료 시 한 번만 다시 시도한다.
    /// <paramref name="cancellation"/> 또는 계정 전환 전까지만 <paramref name="onSuccess"/>와 <paramref name="onFailed"/>를 전달한다.</summary>
    private IEnumerator Request<TResponse>(string endpoint, byte[] body, Action<TResponse> onSuccess,
        Action<string> onFailed, CancellationToken cancellation = default)
    {
        int generation = GameSession.Generation;
        string path = endpoint.TrimStart('/');
        string url = BuildUrl(path);
        bool user = path.StartsWith("user/", StringComparison.Ordinal);
        bool auth = path.StartsWith("auth/", StringComparison.Ordinal);
        bool bearer = GameSession.Enabled && (user || (auth && path != "auth/guest" && path != "auth/refresh"));
        bool useTestUid = user && !string.IsNullOrEmpty(_testUid);
        if (cancellation.IsCancellationRequested || GameSession.Switching)
        {
            yield break;
        }
        if ((auth || bearer) && !GameSession.IsSecure(url))
        {
            Reject("인증에는 HTTPS 또는 로컬 서버 주소가 필요합니다.", onFailed);
            yield break;
        }
        if (useTestUid && (!new Uri(url).IsLoopback || !IsValidTestUid(_testUid)))
        {
            Reject("Test UID에는 영문·숫자·하이픈·밑줄 1~64자를 입력하고 로컬 서버 주소를 사용하세요.", onFailed);
            yield break;
        }
        // 승인 여부를 모르는 취소 재조회는 세션 갱신 도중 원래 접근 토큰으로 한 번만 보낸다.
        string original = path == "auth/cancel" ? GameSession.UnconfirmedBearer : null;
        string rejected = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (bearer && original == null)
            {
                yield return GameSession.EnsureAccess(rejected);
            }
            if (cancellation.IsCancellationRequested || generation != GameSession.Generation)
            {
                yield break;
            }
            string token = bearer ? original ?? GameSession.AccessToken : null;
            if (bearer && string.IsNullOrEmpty(token))
            {
                Reject("서버 로그인 또는 계정 복구에 실패했습니다.", onFailed);
                yield break;
            }
            using (UnityWebRequest request = CreateRequest(url, body))
            {
                yield return Send(request, useTestUid, token, auth, cancellation);
                if (cancellation.IsCancellationRequested || generation != GameSession.Generation)
                {
                    yield break;
                }
                if (bearer && original == null && request.responseCode == 401 && attempt == 0)
                {
                    rejected = token;
                    continue;
                }
                HandleResponse(request, onSuccess, onFailed);
                yield break;
            }
        }
    }

    /// <summary><paramref name="url"/>에 보낼 새 요청을 만든다. <paramref name="body"/>가 없으면 GET이다.</summary>
    private static UnityWebRequest CreateRequest(string url, byte[] body)
    {
        if (body == null)
        {
            return UnityWebRequest.Get(url);
        }
        return new UnityWebRequest(url, "POST")
        {
            uploadHandler = new UploadHandlerRaw(body),
            downloadHandler = new DownloadHandlerBuffer()
        };
    }

    /// <summary>계정 정보 없이 <paramref name="error"/>를 기록하고 <paramref name="onFailed"/>에 알린다.</summary>
    private static void Reject(string error, Action<string> onFailed)
    {
        Debug.LogError(error);
        if (onFailed != null)
        {
            onFailed(error);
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

    /// <summary><paramref name="request"/>에 <paramref name="useTestUid"/> 또는 <paramref name="token"/>을 적용해 보낸다.
    /// <paramref name="auth"/> 및 계정 정보의 전달 경로를 고정하고 <paramref name="cancellation"/>으로 중단한다.</summary>
    private IEnumerator Send(UnityWebRequest request, bool useTestUid, string token, bool auth, CancellationToken cancellation)
    {
        UnityWebRequestAsyncOperation operation;
        try
        {
            request.timeout = 10;
            request.SetRequestHeader("Content-Type", "application/json");
            if (useTestUid || auth || token != null)
            {
                request.redirectLimit = 0;
            }
            if (useTestUid)
            {
                request.SetRequestHeader("X-Dev-UID", _testUid);
            }
            else if (token != null)
            {
                request.SetRequestHeader("Authorization", "Bearer " + token);
            }
            operation = request.SendWebRequest();
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            // 시작 실패도 HandleResponse에서 요청 실패로 전달한다.
            yield break;
        }
        using (CancellationTokenRegistration registration = cancellation.CanBeCanceled ? cancellation.Register(request.Abort) : default)
        {
            yield return operation;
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
            string errorMessage = $"HTTP {request.responseCode} [HttpNetworkClient] 요청 실패 ({request.uri.AbsolutePath})";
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
