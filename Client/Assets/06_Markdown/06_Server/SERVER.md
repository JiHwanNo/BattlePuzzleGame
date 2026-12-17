# PuzleBattleGame 서버 통신 참고 문서

클라이언트의 HTTP 요청과 공유 DTO를 설명한다. 서버 실행 가능 여부와 소스 위치는 [서버 구현 현황](../../../../Server/README.md)을 참고한다.

## 콘텐츠와 C# 매핑

[전체 작업 지도](../MAP.md) · [문서 목록](../README.md) · [게임 사양서](../../../docs/SPEC.md) · [구현 현황](../../../docs/IMPLEMENTATION.md)

파일 링크는 이 문서 기준 상대 경로이며, 마지막 열의 이름을 파일 안에서 검색하면 구현 위치를 찾을 수 있습니다.

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| 서버 URL·HTTP 초기화·GET/POST 진입점 | [NetworkManager.cs](../../02_Scripts/Manager/NetworkManager.cs) | `Initialize`, `Get`, `Post` |
| UnityWebRequest·JSON 직렬화·응답/오류 처리 | [HttpNetworkClient.cs](../../02_Scripts/Manager/Network/HttpNetworkClient.cs) | `CoGet`, `CoPost`, `Send`, `HandleResponse`, `BuildUrl` |
| 계정 확인·프로필 변경 알림·로그아웃 | [UserDataManager.cs](../../02_Scripts/Manager/UserDataManager.cs) | `Profile`, `ProfileChanged`, `VerifyIdentity`, `LoadIdentity`, `ApplyAccount`, `Login`, `LinkAuthAccount`, `ClearAll` |
| 로그인·계정 연결 및 이전 응답 무효화 | [AuthLayer.cs](../../02_Scripts/Manager/UserData/AuthLayer.cs) | `Login`, `Link`, `Send`, `Clear` |
| 기본 정보 요청 합류와 서버 응답 확인 | [IdentityLayer.cs](../../02_Scripts/Manager/UserData/IdentityLayer.cs) | `UserIdentity`, `UserProfile`, `TotalDia`, `TotalGold`, `Request`, `IsLoading`, `IsVerified`, `SetData`, `Fail`, `Clear` |
| 카드·진행도·리플레이 조회와 행동 요청 | [ServerProgress.cs](../../02_Scripts/Manager/UserData/ServerProgress.cs) | `Connect`, `LoadSnapshot`, `Send`, `Dispatch`, `Complete` |
| 로딩과 플레이 중 계정 확인·재시도 | [Main.cs](../../02_Scripts/Manager/Main.cs) | `RequireAccount`, `VerifyDirectEntry`, `CheckWithLoadingScreen`, `WaitForLobbyRetry`, `Update` |

로그인·계정 연동 DTO는 [PuzleBattleShared.dll](../../Plugins/PuzleBattleShared.dll)을 참조한다. 계정 조회와 진행 API는 위의 `IdentityLayer.cs`와 `ServerProgress.cs`에 정의된 응답 필드를 [로컬 서버](../../../../Server/AccountStore.cs)와 대조한다.

---

## 환경

| 항목 | 값 |
|------|-----|
| 로컬 서버 | ASP.NET Core Web API (.NET 10) |
| 클라이언트 HTTP | `UnityWebRequest` (코루틴 기반) |
| 통신 형식 | REST JSON |
| 기본 base URL | `http://localhost:7777` |
| 공유 DLL | `Assets/Plugins/PuzleBattleShared.dll` |

---

## 공유 DLL (PuzleBattleShared.dll)

서버와 클라이언트가 동일한 DTO를 사용하기 위한 공유 어셈블리.
네임스페이스: `PuzleBattleShared.Models`.

DTO 필드 정의(UserData / RewardData / RewardType / AuthProvider / AuthLoginRequest / AuthLoginResponse)는 [`SERVER_DTO.md`](SERVER_DTO.md) 참고.

---

## 네트워크 레이어 구조

```
NetworkManager (MonoBehaviour 싱글톤, SharedScene)
└─ HttpNetworkClient (순수 C# 클래스)
    ├─ Get<TResponse>(endpoint, onSuccess, onFailed, cancellation)
    └─ Post<TRequest, TResponse>(endpoint, body, onSuccess, onFailed)
```

### NetworkManager API

| 메서드 | 용도 |
|--------|------|
| `Initialize(baseUrl?)` | HTTP 클라이언트 생성 (기본 `localhost:7777`) |
| `Get<TResponse>(endpoint, onSuccess, onFailed, cancellation = default)` | 선택적으로 취소 토큰을 전달한다. 매칭 팝업이 파괴되면 진행 중인 조회를 중단하고 콜백을 생략한다. |
| `Post<TRequest, TResponse>(endpoint, body, onSuccess, onFailed)` | POST 요청 |
| `BaseUrl` | 현재 서버 URL |
| `IsInitialized` | 클라이언트 생성 여부 |

### HttpNetworkClient 내부 동작
- `UnityWebRequest` + 코루틴 기반 비동기 통신
- 요청: `JsonUtility.ToJson(body)` → UTF-8 바이트 → `UploadHandlerRaw`
- 응답: `JsonUtility.FromJson<TResponse>(responseJson)` → 콜백 전달
- 에러: HTTP 실패 또는 JSON 파싱 실패 시 `onFailed(errorMessage)` 호출

---

## 유저 데이터 레이어

[서버 계정 확인 사양](../../../docs/GAME-FLOW.md#서버-계정-확인) · [로비 재화](../../../docs/ITEMS-AND-CURRENCIES.md#무엇을-얻고-어디에-쓰는가)

### UserDataManager API

| 멤버 | 동작 |
|---|---|
| `Profile`, `ProfileChanged` | 마지막 정상 응답을 읽기 전용 `UserProfile`로 제공한다. 로비는 최초 표시와 변경 알림에서 닉네임과 `TotalDia`를 갱신한다. |
| `VerifyIdentity()` | 진행에 필요한 새 조회가 끝날 때까지 기다린다. 성공 여부는 `Identity.IsVerified`로 확인한다. |
| `LoadIdentity(onComplete, onFailed, forceRefresh)` | 일반 조회는 확인된 정보만 재사용한다. 강제 갱신은 캐시를 건너뛰고 이미 진행 중인 조회에는 합류한다. |
| `Login`, `LinkAuthAccount` | 계정 변경이 확인되면 같은 프로필에 반영한다. |
| `ClearAll()` | 진행 중인 요청을 무효화하고 로그인 정보와 현재 프로필을 비운다. |

### IdentityLayer

- `UserProfile`은 서버의 유저 ID·닉네임·재화·라이프·시각·변경 번호를 복사한다. 골드와 다이아 합계는 각각 64비트로 계산한다.
- `Request`는 동시 조회를 묶는다. 실패하면 `IsVerified`를 해제하고 실패 콜백을 호출한다. 마지막 프로필이 남아 있어도 진행 조건을 만족하지 않는다.
- 로그인과 로그아웃으로 계정이 바뀌면 이전 조회 응답을 무시하고 전장 스킨을 초기화한다. `AuthLayer`는 가장 최근 요청의 유효한 응답만 적용한다.

## API 엔드포인트 목록

[로컬 서버](../../../../Server/README.md#서버-동작)는 상태·계정·카드·진행도·리플레이·이력 조회와 행동 요청을 제공한다. 로그인·계정 연결은 클라이언트 호출 규격이다. [경로별 DTO와 호출부](../../../docs/SERVER.md#api-엔드포인트-목록) · [HTTPS JSON 요청과 응답](../../../../Server/JSON-API.md) · [저장 필드 사전](../../../../Server/STORAGE.md)

---

## 새 API 연동 추가 방법

### 1. 공유 DTO 추가 (서버 ↔ 클라이언트 공용)
1. 서버 프로젝트의 `PuzleBattleShared` 프로젝트에 모델 클래스 추가
2. 네임스페이스: `PuzleBattleShared.Models`
3. 빌드 후 `PuzleBattleShared.dll`을 `Assets/Plugins/`에 복사
4. **주의**: `JsonUtility` 호환을 위해 **public 필드** 사용 (프로퍼티 X)

### 2. 새 데이터 레이어 추가
1. `02_Scripts/Manager/UserData/`에 레이어 클래스 작성
```csharp
public class NewLayer
{
    private const string ENDPOINT = "api/endpoint";
    public ResponseDto Data { get; private set; }
    public bool IsLoaded { get; private set; }

    public void Request(Action onComplete, Action<string> onFailed)
    {
        NetworkManager.Instance.Get<ResponseDto>(
            ENDPOINT,
            (data) => { Data = data; IsLoaded = true; onComplete?.Invoke(); },
            (error) => { onFailed?.Invoke(error); }
        );
    }

    public void Clear() { Data = default; IsLoaded = false; }
}
```
2. `UserDataManager`에 레이어 프로퍼티를 선언하면서 생성하고 `ClearAll()`에서 계정 상태 초기화

### 3. POST 요청이 필요한 경우
```csharp
NetworkManager.Instance.Post<RequestDto, ResponseDto>(
    "api/endpoint",
    requestBody,
    (response) => { /* 성공 */ },
    (error) => { /* 실패 */ }
);
```

---

## 주의사항

### JsonUtility 호환
- 이 프로젝트의 통신 DTO는 `JsonUtility`가 읽고 쓸 수 있도록 프로퍼티 대신 public 필드를 사용한다.
- `JsonUtility`는 대소문자를 포함해 필드 이름을 그대로 사용한다. [응답 예시](../../../../Server/JSON-API.md#카드와-진행도)처럼 최상위 필드는 주로 camelCase이고 `inventory`와 `defense` 내부 필드는 PascalCase다.

### 네트워크 초기화 순서

`SharedScene`의 `UserDataManager`가 두 레이어를 생성하고 첫 요청에서 네트워크를 초기화한다. `Main.RequireAccount`가 서버 응답을 확인하고 실패 시 같은 화면에서 재시도를 기다린다. [플레이 중단과 복귀](../../../docs/GAME-FLOW.md#서버-계정-확인)

### 공유 DLL 갱신 절차
1. 서버 프로젝트에서 `PuzleBattleShared` 빌드
2. 빌드된 `PuzleBattleShared.dll`을 `Assets/Plugins/`에 덮어쓰기
3. Unity 에디터 리프레시 (`Ctrl+R` 또는 자동 감지)
4. 클라이언트 코드에서 새 타입 참조 가능
