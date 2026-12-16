# 새 서버 API 연동 가이드

[서버 통신 참고 문서](SERVER.md)의 네트워크 레이어에 새 API를 붙이는 절차다. 공유 DTO, 데이터 레이어, POST 요청 순으로 설명한다.

[로컬 서버](../../Server/README.md)는 유저·카드·진행도·대전 기록 조회와 행동 처리를 제공한다. 아래 공유 DLL 빌드 절차에는 별도의 공유 DTO 소스가 필요하다.

## 추가 절차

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
