# PuzleBattleGame 서버 통신 참고 문서

클라이언트의 HTTP 요청과 공유 DTO를 설명한다. 계정 파일·매칭·시즌 집계의 소스 위치는 [서버 코드 지도](../../Server/README.md#서버-코드-지도)을 참고한다.

## 콘텐츠와 C# 매핑

[전체 작업 지도](MAP.md) · [문서 목록](README.md) · [게임 사양서](SPEC.md) · [구현 현황](IMPLEMENTATION.md)

파일 링크는 이 문서 기준 상대 경로이며, 마지막 열의 이름을 파일 안에서 검색하면 구현 위치를 찾을 수 있습니다.

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| 서버 URL·Dev 계정 선택·HTTP 초기화·GET/POST 진입점 | [ServiceSettings.cs](../Assets/02_Scripts/Manager/ServiceSettings.cs) · [NetworkManager.cs](../Assets/02_Scripts/Manager/NetworkManager.cs) | `UsesGuestLogin`, `TestUid`, `Initialize`, `Get`, `Post` |
| UnityWebRequest·JSON 직렬화·응답/오류 처리 | [HttpNetworkClient.cs](../Assets/02_Scripts/Manager/Network/HttpNetworkClient.cs) | `Request`, `CreateRequest`, `Send`, `HandleResponse`, `BuildUrl` |
| 게스트 자동 로그인·계정 연동·기기 자격 | [GameSession.cs](../Assets/02_Scripts/Manager/UserData/GameSession.cs) · [DeviceSessionStore.cs](../Assets/02_Scripts/Manager/UserData/DeviceSessionStore.cs) | `Configure`, `EnsureAccess`, `Social`, `CancelSocial`, `Logout`, `DeleteAccount`, `Read`, `Acquire`, `AcquireSession`, `TryReplace` |
| 유저 정보·진행 | [UserDataManager.cs](../Assets/02_Scripts/Manager/UserDataManager.cs) | `Profile`, `ProfileChanged`, `VerifyIdentity`, `VerifyProgress`, `LoadIdentity`, `ApplyAccount`, `ClearAll` |
| 구형 DLL 로그인·계정 연결 및 이전 응답 무효화 | [AuthLayer.cs](../Assets/02_Scripts/Manager/UserData/AuthLayer.cs) | `Login`, `Link`, `Send`, `Clear` |
| 유저 정보 조회·정기 접속 확인·영수증 변경 번호 대조 | [IdentityLayer.cs](../Assets/02_Scripts/Manager/UserData/IdentityLayer.cs) | `SessionCheck`, `Status`, `Cancel`, `UserIdentity`, `LocalStore`, `IsOutdated`, `ProfileForReceipt`, `UserProfile`, `TotalDia`, `TotalGold`, `Lives`, `NextLifeAtUtc`, `Request`, `IsLoading`, `IsVerified`, `SetData`, `SetProfile`, `SetLoginData` |
| 카드·배치, [회복약 잔액과 치료 승인](../../Server/JSON-API.md), 진행도, 리플레이와 보상 동기화 | [ServerProgress.cs](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) · [PendingActionStore.cs](../Assets/02_Scripts/Manager/UserData/PendingActionStore.cs) | `Connect`, `Snapshot`, `LoadSnapshot`, `Send`, `Dispatch`, `RestorePending`, `UpdatePending`, `Read`, `Save`, `Resolve`, `ApplyReceipt`, `ExtraLives`, `RoundGold`, `PendingPuzzleGold`, `RetryGold`, `IsRetry`, `GetBalance`, `VerifyAwards`, `Approved`, `AvailabilityChanged`, `IdleSince`, `IdlePreview`, `IdleClaims`, `ShopResetUtc`, `CheckSession`, `CancelSessionCheck`, `ReceiveSession`, `SavingDefense`, `RemainingDefenseSeconds`, `Clear` |
| 로딩과 플레이 중 계정 확인·재시도 | [Main.cs](../Assets/02_Scripts/Manager/Main.cs) | `RestartAccount`, `RequireAccount`, `VerifyDirectEntry`, `CheckWithLoadingScreen`, `ReloadLobby`, `WaitForLobbyRetry`, `Update` |
| 리그 성적·등급 이름·정산 내역 | [LeagueData.cs](../Assets/02_Scripts/Manager/UserData/LeagueData.cs) · [ServerProgress.cs](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) | `LeagueData`, `Rules.divisions`, `MaxLevel`, `TierIndex`, `DivisionName`, `Level`, `Rank`, `InTutorial`, `Placing`, `ProgressLabel`, `LocalRank`, `LeagueRules`, `LeagueChange`, `LeagueEndsAtUtc` |
| 서버와 공유하는 대전 판정·기록 재계산 | [BattleSimulation.cs](../Assets/02_Scripts/Battle/BattleSimulation.cs) · [ReplayRunner.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayRunner.cs) · [ReplayData.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayData.cs) | `Verify`, `BattleVerdict`, `Advance`, `BuildSpec`, `TryCreate`, `ComputeInputHash`, `BattleDefenseResult` |

현재 [인증 API](../../Server/AUTH.md#http-계약)는 `GameSession`에서 호출한다. [기존 DLL](../Assets/Plugins/PuzleBattleShared.dll)과 `AuthLayer`는 이전 형식 호환용이다.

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
네임스페이스: `PuzleBattleShared.Models`

### UserData (class)
기존 로그인·연동용 형식이다. 현재 계정 조회는 `UserIdentity`를 사용한다.

| 필드 | 타입 | 설명 |
|------|------|------|
| `uid` | string | 유저 고유 ID |
| `nickname` | string | 닉네임 |
| `freeCoin` | int | 무료 골드 |
| `paidCoin` | int | 유료 골드 |
| `freeDia` | int | 무료 다이아 |
| `paidDia` | int | 유료 다이아 |

### RewardData (class)
보상 데이터.

| 필드 | 타입 | 설명 |
|------|------|------|
| `rewardType` | RewardType | 보상 종류 (열거형) |
| `count` | int | 보상 수량 |
| `subType01` | string | 보조 타입 1 |
| `subType02` | string | 보조 타입 2 |

### RewardType (enum)

기존 DLL의 보상 번호다. 기존 로그인 DLL의 코인·다이아 필드는 음수를 거절하고 [프로필](../Assets/02_Scripts/Manager/UserData/IdentityLayer.cs)에서 `ulong`으로 변환한다. 현재 진행 API는 [콘텐츠 보상과 보유 재화](../../Server/PROGRESS.md#공용-보상-번호)를 구분한다.

| 값 | 이름 | 설명 |
|----|------|------|
| 0 | None | 없음 |
| 1 | FreeCoin | 무료 골드 |
| 2 | PaidCoin | 유료 골드 |
| 3 | FreeDia | 무료 다이아 |
| 4 | PaidDia | 유료 다이아 |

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
| `Initialize(baseUrl?)`, `Initialize(baseUrl, testUid, login)` | HTTP 클라이언트 생성 (기본 `localhost:7777`). 직접 실행 시 Test UID를 비워도 설정한 서버 주소를 유지한다. |
| `Get<TResponse>(endpoint, onSuccess, onFailed, cancellation = default)` | 선택적으로 취소 토큰을 전달한다. 로비가 파괴되면 진행 중인 조회를 중단하고 콜백을 생략한다. |
| `Post<TRequest, TResponse>(endpoint, body, onSuccess, onFailed)` | POST 요청 |
| `BaseUrl` | 현재 서버 URL |
| `IsInitialized` | 클라이언트 생성 여부 |

### HttpNetworkClient 내부 동작
- [Test UID](../../Server/README.md#unity에서-테스트-계정-바꾸기)가 있으면 `Send`가 로컬 `/user/*` 요청에만 [개발용 헤더](../../Server/JSON-API.md#통신-규칙)를 붙인다. `IsValidTestUid` 검사 실패나 원격 주소는 전송 전에 거절하고 리디렉션을 막는다. 첫 응답부터 `IdentityLayer`가 UID 일치를 검사한다.
- `UnityWebRequest` + 코루틴 기반 비동기 통신
- 요청: `JsonUtility.ToJson(body)` → UTF-8 바이트 → `UploadHandlerRaw`
- 응답: `JsonUtility.FromJson<TResponse>(responseJson)` → 콜백 전달
- 에러: HTTP 실패 또는 JSON 파싱 실패 시 `onFailed(errorMessage)` 호출

## 유저 데이터 레이어

[서버 계정 확인 사양](GAME-FLOW.md#서버-계정-확인) · [로비 재화](ITEMS-AND-CURRENCIES.md#무엇을-얻고-어디에-쓰는가)

### UserDataManager API

| 멤버 | 동작 |
|---|---|
| `Profile`, `ProfileChanged` | 마지막 정상 응답을 읽기 전용 `UserProfile`로 제공한다. 로비는 최초 표시와 변경 알림에서 닉네임과 `TotalDia`를 갱신한다. |
| `VerifyIdentity()` | 진행에 필요한 새 조회가 끝날 때까지 기다린다. 성공 여부는 `Identity.IsVerified`로 확인한다. |
| `LoadIdentity(onComplete, onFailed, forceRefresh)` | 일반 조회는 확인된 정보만 재사용한다. 강제 갱신은 캐시를 건너뛰고 이미 진행 중인 조회에는 합류한다. |
| `Login`, `LinkAuthAccount` | 구형 DLL용이다. 현재 서버에서는 `GameSession`을 사용한다. |
| `ClearAll()` | 진행 중인 요청을 무효화하고 로그인 정보와 현재 프로필을 비운다. |

### IdentityLayer

- `UserProfile`은 계정·닉네임·등급·재화·라이프와 충전 시각, 서버 시각·변경 번호를 보관한다. `ServerProgress.ExtraLives`는 [자연 충전 한도](ITEMS-AND-CURRENCIES.md#무엇을-얻고-어디에-쓰는가) 초과분이다. `ApplyReceipt`는 전투 시간이 0이고 `allowUnchanged`를 요청한 `heartbeat`만 동일 번호를 허용한다.
- [앱 재실행](../../Server/PROGRESS.md#앱-강제-종료-후-복구) 시 서버·UID·접속 방식·로컬 저장소별로 대기 요청을 확인한다. `enter`와 `retry`는 취소하고 나머지는 새 `open`보다 먼저 처리한다. 플레이 중 재전송 응답의 `latestRevision` 또는 같은 UID의 최신 조회 번호가 승인 당시 `user.revision`보다 크면 [ApplyReceipt](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs)가 요청을 대기 목록에서 지운다. 과거 잔액·보상·연출을 적용하지 않고 `NeedsReload`로 [로비를 다시 읽는다](../Assets/02_Scripts/Manager/Main.cs). 구형 서버가 `latestRevision`을 생략하면 최신 조회 번호만 비교한다. 같은 UID와 변경 번호에서는 더 최근에 조회한 프로필의 서버 시각과 라이프를 유지한다.
- `SessionCheck`는 전용 취소 토큰으로 [정기 조회](GAME-FLOW.md#서버-계정-확인)한다. UID·진행 번호·데이터 버전이 맞으면 서버 시각을 갱신한다. 미저장 전투가 없고 웨이브 수가 바뀌면 보상 표시도 갱신한다. 저장·전환·계정 초기화로 취소한 응답은 무시한다.
- `IdentityLayer.Request`는 동시 조회를 합친다. 실패 시 `IsVerified`를 해제하고 실패 콜백을 호출한다.
- 로그인과 로그아웃으로 계정이 바뀌면 이전 조회 응답을 무시하고 전장 스킨을 초기화한다. `AuthLayer`는 가장 최근 요청의 유효한 응답만 적용한다.

[계정 회귀 검사](../Tests/UserData/ProfileRegression.cs)는 루트에서 `dotnet run --project Client/Tests/UserData`로 실행한다. [직접 실행 검사](../Tests/Editor/DirectEntryRegression.cs)는 임시 프로젝트의 Assets에 복사하고 Unity의 `-batchmode -quit -executeMethod DirectEntryRegression.Run`으로 실행한다.

## API 엔드포인트 목록

[로컬 서버](../../Server/README.md#서버-동작)는 루프백 HTTP를 사용한다. [원격 인증](../../Server/AUTH.md#http-계약)은 HTTPS가 필요하다. [전송 형식](../../Server/JSON-API.md) · [저장 필드](../../Server/STORAGE.md)

세션 조회 서버를 먼저 배포한다. 통합 조회 미지원 시 카드·진행도를 나눠 읽는다. 상대 프로필이 없으면 현재 계정의 이름과 등급을 표시한다. `/health`·`/user/history`는 운영 확인용이다.

| 메서드 | 경로 | 요청 DTO | 응답 DTO | Unity 호출부 |
|---|---|---|---|---|
| GET | `user/identity` | — | `UserIdentity` | `IdentityLayer.Request()` |
| GET | `user/session` | — | `SessionCheck.Status` | [`SessionCheck.Request()`](../Assets/02_Scripts/Manager/UserData/IdentityLayer.cs) |
| GET | `user/snapshot?replays=0` | — | `Snapshot` | `ServerProgress.LoadSnapshot()` |
| GET | `user/cards` | — | `Snapshot.inventory` | `ServerProgress.LoadSnapshot()` |
| GET | `user/progress` | — | `Snapshot.defense`, `motion` | `ServerProgress.LoadSnapshot()` |
| GET | `user/replays?match=1&preview=1` | — | `LobbyMain.MatchResponse` | `LobbyMain.PrepareMatchOnce()` |
| POST | `user/actions` | `Command` | `Receipt` | `ServerProgress.Dispatch()` |
| POST | `auth/guest` | `Empty` | `Session` | `GameSession.EnsureAccess()` |
| POST | `auth/refresh` | `Refresh` | `Session` | `GameSession.EnsureAccess()` |
| POST | `auth/start` | `Start` | `Result` | `GameSession.Browse()` |
| POST | `auth/poll` | `Poll` | `Result` | `GameSession.WaitForSocial()` |
| POST | `auth/cancel` | `Poll` | `Result` | `GameSession.WaitForSocial()` |
| POST | `auth/logout` | `Empty` | `Result` | `GameSession.Logout()` |
| POST | `auth/delete` | `Empty` | `Result` | `GameSession.DeleteAccount()` |

## 대전 기록 검증

로컬 서버의 [완주 검증](../../Server/GameRules.cs)은 `finish`로 받은 기록을 검사한다. [계정 처리](../../Server/PROGRESS.md)에서 입장·재도전과 정산을 확인한다. `ServerProgress`는 입장 또는 재도전부터 완주까지의 `pendingPuzzleGold` 증가분을 이번 판 적립액으로 표시한다. 복귀 시 서버가 완주 골드를 반영한 잔액을 동기화한다. `VerifyAwards`는 방치형 지급 내역을 검증한 뒤 임시 목록을 비운다. 구버전 서버는 `pendingPuzzleGold`를 보내지 않아 적립액이 0으로 보이므로 서버를 먼저 배포한다.

서버는 제출된 시드와 입력으로 완주 기록을 다시 계산해 점수와 전장 결과를 대조한다. 입장 시 내 퍼즐 시드를 서버가 발급하거나 검증하지는 않는다. 판정 코드는 Unity에 의존하지 않으므로 [테스트 프로젝트](../Tests/PuzzleCore/PuzzleCore.csproj)처럼 `PuzzleCore/Module`, `Battle/Pivot`과 [BattleSummonField.cs](../Assets/02_Scripts/Battle/BattleSummonField.cs), [BattleSimulation.cs](../Assets/02_Scripts/Battle/BattleSimulation.cs), [BattleDefenseReplay.cs](../Assets/02_Scripts/Battle/BattleDefenseReplay.cs)를 그대로 빌드해 쓴다. 클라이언트도 같은 엔진으로 경기를 진행하므로 판정을 한 곳에서만 고친다.

1. [입장 처리](../../Server/ProgressActions.cs)는 선조회 번호와 상대 입력 해시로 서버에 보관한 이 계정의 제안을 확인한다. 선조회한 튜토리얼은 상대 해시 없이 무료로 입장하고, 배치전부터는 라이프와 제시된 상대 해시가 필요하다. 완주 검증은 입장 때 보관한 상대를 사용한다. 각 기록의 Rule·Stage를 서버 데이터에서 읽어 `ReplayRunner.BuildSpec`으로 사양을 만들고, Rule의 피벗 설정을 `pivotSettings`에 넣고 서버 원문으로 `RuleFingerprint`를 계산한다.
2. 튜토리얼은 양쪽 방어선과 상대를 거부하고 서버가 정한 모드의 퍼즐 점수만 검증한다. 대전은 `requiresPlayerDefense`를 true로 넘긴다. `BattleSimulation.Verify`는 먼저 두 퍼즐 기록만 0번 틱부터 재생해 전장마다 상대의 소환과 자기 피벗 전환을 기록하고, 이어 `BattleDefenseReplay`로 방어선과 소환·피벗 기록으로 각 전장을 따로 재생한 뒤 `BattleVerdict`를 돌려준다. 방어는 퍼즐 결과를 받기만 하고 퍼즐에 영향을 주지 않는다. `hasDefenseResult`가 true이고 검증을 마친 소환·피벗 기록은 신뢰할 수 있으므로, 이후 방어만 다시 계산하거나 보여 줄 때는 `BattleDefenseReplay.Run`만 쓴다. `Valid`가 아니면 해당 경기를 승패·보상 집계에서 제외한다.

| 판정 | 거부 사유 |
|---|---|
| `InvalidRecord` | 60초 완주 기록이 아니거나 방어선·사양을 재생할 수 없거나, 기록의 퍼즐 종류가 서버 Rule과 다르다. |
| `UnsupportedRules` | 제출 기록의 방어·득점·콤보·난수열 버전이 최신이 아니거나, 정찰병 수치와 역할별 피벗 유형·효과율(`Verify`에 넘긴 `BattleDefenseRules`)·피벗 설정·[규칙·맵 지문](../Assets/02_Scripts/Manager/GameDataVersion.cs)이 서버 게임 데이터와 다르다. 구형 버전은 이미 저장된 상대 기록에만 허용한다. |
| `ReplayMismatch` | 입력을 재생한 종료 틱이나 퍼즐 점수가 기록과 다르다. |
| `OpponentMismatch` | 상대 기록의 ID·내용 해시·방어선이 실제 상대와 다르거나 단독 경기에 상대 ID가 있다. ID가 없는 구형 상대는 빈 ID만 허용한다. |
| `DefenseMismatch` | 방어선이 있어야 하는 기록(첫 기록 포함)에 방어선이 없거나, 전투가 없는 기록에 소환 기록이 있거나, 소환 기록 도입 전에 저장한 방어 대전 기록이거나, 퍼즐에서 다시 계산한 소환·피벗 기록 또는 재계산한 전장별 소환·처치·생존 수·진행 검증값이 기록과 다르다. |
| `OpponentReplayFailed` | 제출 기록은 재현됐지만 상대 기록이 서버 사양에서 재현되지 않았다. 부정이 아닌 무효 경기로 처리한다. |

서버는 `Verify`가 돌려주는 생존 수로 [최종 점수](INGAME-BATTLE.md#피벗과-점수)를 계산해 이력에 저장한다. [서버](../../Server/GameRules.cs)와 [클라이언트](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)는 [BattleScore](../Assets/02_Scripts/PuzzleCore/Module/BattleScore.cs)로 승패를 비교한다. [시즌 집계](LEAGUE.md#로컬-테스트-규칙)는 공식전만 반영한다. 방어선 버전 8부터 원거리 여부를 저장한다. 방어선 스냅샷 버전 7부터 기록에 저장한 출현·도착 구역 너비를 적용한다. 버전 6은 양쪽 각 세 열, 버전 5 이하는 단일 출구로 재생한다. 엔진은 받은 방어선의 [특성](LOBBY-CARDS.md#특성-발동과-수치)(스냅샷 버전 5부터), 능력치와 공격 셀(스냅샷 버전 3의 모양·도달 칸 수, 버전 2 이하는 사거리 마름모)을 그대로 쓰므로, 제출된 `playerDefense`가 유저의 보유 카드와 배치에서 나올 수 있는 값인지는 서버가 계정 데이터로 따로 확인한다. 정찰병 수치는 [대전 점수 규칙 XML](../Assets/04_Resources/GameData/BattleScoreRules.xml)에서 바꾸고 서버 데이터도 함께 배포한다. 판정 코드를 바꿀 때는 `BattleDefenseRules.CurrentVersion`을 올리고 지난 버전의 판정을 보존한다. 난수는 [PuzzleRandom](../Assets/02_Scripts/PuzzleCore/Module/PuzzleRandom.cs)의 정수 난수열이라 서버 런타임과 무관하게 같고, 테스트의 기준값으로 이식본을 확인할 수 있다.

**복귀 보상.** 지급 항목은 [공용 재화 번호](../../Server/PROGRESS.md#공용-보상-번호)와 실제 수량을 담는다. [ReturnReward](../Assets/02_Scripts/PuzzleCore/Module/ReturnReward.cs)가 [서버 기준 경과 시간](LOBBY-DEFENSE.md#5-자리-비움과-복귀)을 웨이브와 이월 초로 나눈다. 새 판은 [완주 때 확정한 골드](LOBBY-DEFENSE.md#5-자리-비움과-복귀)를 합산한다. [서버 처리기](../../Server/ProgressActions.cs)가 [로비 스테이지 규칙](../Assets/04_Resources/GameData/LobbyStageRules.xml)에서 최고 클리어 단계의 웨이브당 지급량을 읽어 적용하고 이월값과 이력을 저장한다. 클라이언트는 받은 방치형 보상을 `LobbyStageRules.IsValidIdleGrant`로 자기 게임 데이터와 다시 대조한다. 팝업의 `idle`은 `idlePreview`로 예상 지급량을 조회한다. `claim`은 수령 시각으로 다시 계산한 재화를 적립하고 `rewards`로 알린다. 쌓인 웨이브 수는 모든 응답의 `idleWaves`로 맞춘다.

**게임 데이터 이중 확인.** 서버와 클라이언트는 같은 [게임 데이터 XML](../Assets/04_Resources/GameData)을 각자 읽는다. 클라이언트는 모든 행동 요청에 [데이터 버전](../Assets/02_Scripts/Manager/GameDataVersion.cs)을 싣고, 서버는 승인 요청의 재전송 여부를 먼저 검사한다. 재전송이면 기존 영수증을 반환하고, 새 요청이면 버전이 다를 때 HTTP 412로 거절한다. 판정과 보상은 항상 서버 데이터로 계산한다. 버전·보상 불일치 시 재시작을 안내한다. 플레이 중 오류 화면은 [게임 데이터 동기화](DATA.md#데이터-흐름)를 시도한다. 씬 전환 중 `RequireAccount` 재시도는 계정을 다시 확인하며 새 팩 설치를 보장하지 않는다. 같은 XML을 읽어도 `RepeatOverride`를 지원하지 않는 앱은 판정 버전이 다르므로 앱 업데이트가 필요하다.

---

## 새 API 연동 추가 방법

공유 DTO 추가, 새 데이터 레이어 작성, POST 요청 절차는 [새 서버 API 연동 가이드](SERVER-API-GUIDE.md)에 정리한다.

---

## 주의사항

### JsonUtility 호환
- 이 프로젝트의 통신 DTO는 `JsonUtility`가 읽고 쓸 수 있도록 프로퍼티 대신 public 필드를 사용한다.
- `JsonUtility`는 대소문자를 포함해 필드 이름을 그대로 사용한다. [응답 예시](../../Server/JSON-API.md#카드와-진행도)처럼 최상위 필드는 주로 camelCase이고 `inventory`와 `defense` 내부 필드는 PascalCase다.
- 리플레이는 공용 모델의 원래 필드명과 대소문자를 유지한다.

### 네트워크 초기화 순서

`Main.Apply`가 [서비스 설정](../Assets/04_Resources/ServiceSettings.asset)의 주소와 인증 모드를 넘긴다. 직접 시작은 `SharedScene`의 `NetworkManager`가 같은 에셋을 참조한다. 게스트는 [세션 복구](../../Server/AUTH.md)부터 진행하고 401은 한 번만 갱신한다. 인증 계정과 지정 UID는 `ServerProgress.Send`에서 기기 이관을 생략한다.

### 공유 DLL 갱신 절차
1. 서버 프로젝트에서 `PuzleBattleShared` 빌드
2. 빌드된 `PuzleBattleShared.dll`을 `Assets/Plugins/`에 덮어쓰기
3. Unity 에디터 리프레시 (`Ctrl+R` 또는 자동 감지)
4. 클라이언트 코드에서 새 타입 참조 가능
