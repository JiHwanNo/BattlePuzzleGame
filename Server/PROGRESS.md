# 로컬 계정과 진행도

[테스트 서버 실행과 API](README.md) · [게임 흐름](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [방치형 보상](../Client/docs/LOBBY-DEFENSE.md#5-자리-비움과-복귀)

## 저장 범위

[저장 필드 사전](STORAGE.md)에서 파일별 키와 자료형을, [HTTPS JSON 요청과 응답](JSON-API.md)에서 클라이언트가 사용하는 필드 이름과 예시를 확인한다.

한 서버에서 [여러 테스트 계정](README.md#unity에서-테스트-계정-바꾸기)을 사용한다. [AccountRouter](AccountRouter.cs)는 계정별로 잠금, 방어 저장본, 매칭 제안과 이력 인덱스를 관리한다. 요청 대기와 S3 조회 중에도 같은 처리기를 유지한다. 10분 이상 사용하지 않은 처리기는 이후 요청에서 정리한다. 정리 후 진행도는 저장 파일에서 다시 읽고, 계정별 모드 추첨 순서는 서버 재시작까지 유지한다.

[AccountStore](AccountStore.cs)는 [유저·카드 보유·디펜스 정보](AccountParts.cs)를 나눠 변경된 영역만 저장한다. [AccountFiles](AccountFiles.cs)가 [UID별 저장 폴더](STORAGE.md#파일과-조회-경로)의 `progress.json`에서 세 영역과 이력의 확정본을 함께 지정한다. 저장 폴더는 버전 관리에서 제외한다. 같은 작업 디렉터리에서 서버를 두 개 실행하지 않는다.

| 조회 경로 | 내용 |
|---|---|
| `/user/session` | 저장 없이 UID·변경 번호·게임 데이터 버전·서버 시각·미수령 웨이브를 확인 |
| `/user/identity` | UID, 닉네임, 무료·유료 골드와 다이아, 라이프, 다음 충전·완충·서버 UTC 초 |
| `/user/snapshot` | 기본 응답은 카드·진행도·기록을 포함한다. 로비는 `?replays=0`으로 카드와 진행도만 같은 변경 번호로 조회한다. |
| `/user/cards` | 보유 카드의 종류, 뽑기 보너스, 강화 수치, 배치 칸과 전투 상태, 일반·황금 별의 모래 |
| `/user/progress` | 스테이지, 웨이브 진행에 필요한 소환·시간·적 정보, 최고 클리어 단계, 탭 효과 설정 |
| `/user/replays` | 개인의 퍼즐별 최근 60초 완주 기록을 최신순으로 최대 세 건. `?match=1`은 [매칭 전용 응답](JSON-API.md#리플레이와-이력) |
| `/user/history` | 행동, 관련 카드와 대상 값, 시간, 잔액·골드 증감, 라이프, 지급 내역과 경기 점수. 단순 접속 확인과 변화 없는 전투 초는 제외 |

## 앱 강제 종료 후 복구

[Unity](../Client/Assets/02_Scripts/Manager/UserData/ServerProgress.cs)는 행동을 보내기 전에 [기기 저장소](../Client/Assets/02_Scripts/Manager/UserData/PendingActionStore.cs)에 한 건을 남긴다. [서버 영수증](ProgressStorage.cs)은 재시작 후에도 같은 UID와 요청 ID로 최초 승인 결과를 반환한다.

1. 서버 기본 주소·UID·접속 방식(기본, Test UID, 로그인)을 구분하고 기본·Test UID는 파일 서버와 개발 DB도 분리한다. 이 조합으로 `Application.persistentDataPath/PendingActions` 아래에 전용 파일을 정한다. 인증 헤더와 토큰은 넣지 않는다. 요청 ID·변경 번호·게임 데이터 버전·완주 기록 등 최초 입력을 임시 파일에 기록한 뒤 교체한다. 파일 확정에 실패하면 전송하지 않는다.
2. 재실행 시 세션과 UID를 확인하고, 해당 계정의 요청을 같은 ID와 입력으로 재전송한다. 단, 경기 재개가 불가능한 `enter`와 `retry`는 기록을 지우고 재전송하지 않는다. 이미 승인된 비용은 계정 조회에 반영되며 미전송 입장에는 라이프를 쓰지 않는다. 이전 `open`을 포함한 나머지 요청은 승인 결과를 확인한 후 최신 변경 번호와 현재 게임 데이터로 새 `open`을 보내 시즌과 버전을 다시 확인한다. 특히 `finish`보다 먼저 새 `open`을 보내면 진행 중 경기가 정리되므로 순서를 바꾸지 않는다.
3. 재전송 대상은 UID·요청 ID·변경 번호가 맞는 승인 응답이나 명시적인 거절(400·409·412·413·422)에만 해당 기록을 지운다. 연결 끊김·서버 장애·응답 해석 실패 시 보존한다. 손상된 파일은 덮어쓰지 않고 접속을 보류한다. 저장 공간과 파일 접근 권한을 확인하고, 정리 전에는 원본을 별도 보관하고 서버의 승인 이력을 대조한다.
4. 재실행 시 과거 구매 연출과 보상을 다시 적용하지 않고 서버에서 현재 팩·잔액·전장 상태를 받는다. [테스트 서버 검사](Tests/test_receipts.py)는 파일·PostgreSQL 모두에서 완주 응답 유실 후 한 번만 정산하는지 확인한다. [Unity 재실행 검사](Tests/test_unity_recovery.py)는 두 실행 사이의 팩 구매 복구와 다른 UID의 격리를 확인한다.

### Unity 재실행 검사

원본과 같은 버전의 별도 Unity 프로젝트 사본을 준비한다. 에디터에서 사본을 한 번 열어 초기 임포트를 마치고 닫는다. 저장소 루트에서 아래 경로를 환경에 맞게 지정한다. 검사 코드는 사본의 `Assets` 바로 아래에만 복사한다.

```powershell
dotnet run --project Client/Tests/UserData -c Release
$env:PUZZLE_TEST_UNITY_PROJECT = 'D:\Tests\BattlePuzzleGame\Client'
$env:PUZZLE_TEST_UNITY_EDITOR = 'C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe'
Copy-Item -LiteralPath .\Client\Tests\Editor\PendingActionPlayRegression.cs -Destination (Join-Path $env:PUZZLE_TEST_UNITY_PROJECT 'Assets\PendingActionPlayRegression.cs')
py -3 -B Server/Tests/test_unity_recovery.py
```

검사는 임시 서버와 루프백 프록시에서 개발 UID별 요청 순서와 본문을 대조한다. 구매 응답 유실과 전송 전 중단을 각각 복구해 구매 이력이 한 건인지 확인한다. 미전송 입장·재도전은 라이프 차감 없이 취소하고 이전 접속은 같은 요청을 확인한 뒤 새로 접속해야 한다. 실행 로그는 사본의 상위 폴더에 저장된다.

## 첫 연결과 재시도

[게스트 로그인](AUTH.md)에서는 세션이 결정한 UID로 진행한다. 계정 복구는 기존 진행을 유지하며 게임 계정끼리 병합하지 않는다. 게스트와 연동 계정 모두 기기 이관을 허용하지 않는다.

- [개발용 헤더](JSON-API.md#통신-규칙)를 보내면 첫 `open`은 서버 기본 카드와 초기 잔액으로 시작한다. 클라이언트는 구형 기기 저장본을 전송하지 않고 서버도 이관 자료를 거절한다. 아래 기기 이관은 헤더를 생략한 기본 계정에만 적용한다.

- 최초 조회에는 `revision=0`을 돌려준다. Unity가 `open`을 보낼 때만 기존 카드·배치·스테이지·골드, 라이프 충전 시각, 탭 설정과 이전 완주 기록을 받는다. 기기 원본은 그대로 보존한다. 기기 저장 버전 2·3은 [ImportCardLimit](../Client/Assets/02_Scripts/Manager/LobbyStageRules.cs)으로 당시 크기와 현재 보유 비율을 적용한다. 구역 정보가 없으면 현재 출현 열 수와 단일 출구로 계산한다. 현재 한도와 이관 한도 중 큰 쪽까지 보존하고 추가 구매에는 현재 한도만 적용한다. 서버는 현재 맵으로 재현되는 기록만 대전 후보로 남긴다. 빈 지문이나 기존 Unity 지문은 재검증 후 공용 지문으로 바꾼다. 같은 서버에서 직전 검증본과 모든 기록이 같으면 재생을 생략한다. 기존 골드는 무료 골드에 더한다. 초기 이관 자료는 기기를 신뢰하는 테스트용이므로 정식 계정에는 별도 이전 검증이 필요하다.
- [행동 승인](AccountStore.cs)은 UID와 요청 ID별로 [영수증](ProgressStorage.cs)을 확인한다. 이미 승인한 명령은 저장된 결과와 현재 변경 번호를 반환한다. 같은 ID로 명령을 바꾸거나 미승인 요청의 변경 번호가 오래되면 409, 불가능한 행동은 422다. [과거 응답 처리](JSON-API.md#실패와-재시도)를 따른다.
- Unity는 약 30초마다 `GET /user/session`으로 [정기 확인](../Client/docs/GAME-FLOW.md#서버-계정-확인)을 한다. 진행 저장과 씬 이동이 우선이다. 로비에서 미확정 전투가 30초 쌓이거나 도전이 끝나거나 카드가 파괴되면 `heartbeat`로 정산한다. 시즌 종료도 로비에서 별도 확정한다.
- `heartbeat`에 `allowUnchanged=true`가 있고 전투 시간이 0이면 [TryCheckSession](ProgressActions.cs)이 이관과 시즌 전환 필요 여부를 확인한다. 변경이 없으면 파일·변경 번호·직전 거래의 재전송 정보를 보존하고 현재 시각과 빈 지급 목록으로 답한다. 재조회와 스냅샷의 미수령 웨이브는 조회 시각 기준이다. 수령 기준 시각은 유지한다.
- [서버 행동 처리](ProgressActions.cs)는 기존 계정도 `open`·`lobby`에서 전장을 만들기 전에 클라이언트와 같은 `TryRestoreLayout`을 실행한다. 스폰 구역에 있던 카드는 미배치로 저장한다. 복원에 실패하면 원본을 유지한다.
- [Unity](../Client/Assets/02_Scripts/Manager/UserData/ServerProgress.cs)는 카드와 진행도, 기록의 변경 번호가 일치할 때만 로비를 구성한다. 카드 행동은 서버의 난수 시드와 공용 규칙으로 먼저 표시하고 서버 확인 전에는 다음 행동을 막는다.

## 재화 차감

[퍼즐 스킨](../Client/docs/LOBBY-TABS.md#인벤토리)은 `ProgressActions`가 [공용 상품표](../Client/Assets/02_Scripts/PuzzleCore/Module/SkinCatalog.cs)로 미보유 가격을 계산하고 구매 동의와 확인 금액, 잔액을 검사한다. 차감과 구매·장착을 같은 변경 번호로 저장하며 동일 요청 재전송은 구매 당시 영수증으로 응답한다.

- [재화 사양](../Client/docs/ITEMS-AND-CURRENCIES.md#무엇을-얻고-어디에-쓰는가)에 따라 [CurrencyBalance.TrySpend](../Client/Assets/02_Scripts/PuzzleCore/Module/AssetType.cs)가 무료분부터 차감한다. 잔액과 비용은 `ulong`이다. 음수는 입력에서 거절하고 무료분을 넘는 비용만 유료분과 비교한다. 총액이 부족하면 두 잔액을 유지한다.
- [ProgressActions.Apply](ProgressActions.cs)는 상점·뽑기·합성에서 보드가 차감한 골드만큼 유료 잔액을 정산한다. 무료 골드는 보드 총액에서 유료 잔액을 뺀 값이다.
- [Account.TrySpendDia](Account.cs)는 같은 규칙으로 다이아를 차감한다. [상점 구매](JSON-API.md)는 지정된 상품 가격만 사용하며 골드 부족 시 다이아를 자동으로 사용하지 않는다.

## 공용 보상 번호

[RewardType](../Client/Assets/02_Scripts/PuzzleCore/Module/RewardType.cs)은 콘텐츠에서 얻는 보상 종류다. [AssetType](../Client/Assets/02_Scripts/PuzzleCore/Module/AssetType.cs)은 유저가 보유한 재화 종류다. Unity와 서버는 같은 소스를 사용한다. 지급 응답과 이력에는 보상 번호 `currency`와 실제 지급량 `amount`를 남긴다. 0은 미지정이다.

| 보상 번호 | RewardType | 보상표 키 | 적립할 AssetType |
|---|---|---|---|
| 1 | FreeGold | freeGold | FreeGold |
| 2 | PaidGold | paidGold | PaidGold |
| 3 | FreeDia | freeDia | FreeDia |
| 4 | PaidDia | paidDia | PaidDia |
| 5 | Lives | lives | Life |
| 6 | AllCardPoint | all_CardPoint | AllCardPoint |
| 7 | CardPoint | cardPoint/카드ID | CardPoint |

- [숲의 회복약](../Client/docs/ITEMS-AND-CURRENCIES.md#무엇을-얻고-어디에-쓰는가)은 +10·+30·+50·+100별로 저장한다. 기존 잔액은 +10이다. 파괴·회수한 카드의 체력을 보존하고 미배치 부상 카드는 재배치에서 제외한다. `TryHeal`은 부상 카드 한 장에만 선택한 종류 한 개를 차감해 최대 체력까지 고정량을 더한다. 약 부족과 완치 상태는 거절한다. `MigrateRecovery`는 구형 저장에서만 승인 시각까지의 자연 회복을 한 번 적용한다.
- 공용 포인트는 카드 조회의 `inventory.AllCardPoint`와 행동 응답의 `allCardPoint`로 전달한다. 카드 종류별 포인트는 `inventory.CardPoints`에 저장한다. 보상에는 카드 종류 ID인 `unitKey`를 함께 보낸다. 같은 종류의 카드는 잔액을 공유한다.
- 기존 공용 잔액 `GoldenSand`·`CardPoint`와 카드별 목록 `Sand`는 읽을 때 변환한다. 이력의 `goldenSand`와 대상 없는 옛 `cardPoint`는 6번, `sand/카드ID`는 7번이다. 새 지급표에는 개별 포인트의 대상이 필수다.
- 콘텐츠에서 산출한 보상을 `ToAssetType()`으로 변환한 뒤 [Account.Credit](Account.cs)에 전달한다. 퍼즐 완주와 방치형 보상은 이 경로를 사용한다. 스테이지 처치·최초 클리어와 카드 분해는 [보드 잔액](../Client/Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs)에 적립한다.

## 진행과 정산

- [CardPack.Apply](CardPack.cs)는 전장 재구성 없이 구매·수동 선택·남은 팩 자동 선택·결과 확인을 처리한다. [RecordAction](ProgressActions.cs)은 일반 행동과 팩의 유료 골드 정산·진행 번호·이력 저장을 공통으로 처리한다. [보유 한도](../Client/docs/LOBBY-CARDS.md#상점-카드-팩-개봉)는 결제 전 수량 전체로 검사한다. 한 장 뽑기는 결제한 팩에서 받을 장수를 남겨 둔다. 미공개 후보는 서버에서 확정하고 지급한 장만 인벤토리에 추가한다. [팩 요청과 응답](JSON-API.md)
- `draw`, `fuse`, `salvage`, `upgrade`, `place`, `recall`, `heal`, `move`, `next`, `motion`은 서버의 [공용 모델](Engine/PuzzleGame.Engine.csproj)과 비용표를 사용한다. 공용 코드·XML·퍼즐 규칙 변경 후 서버를 다시 빌드하고 실행한다.
- `enter`에서 서버가 계정의 `InTutorial`을 기준으로 [EntryLives](../Client/Assets/02_Scripts/Manager/SpendingCosts.cs)를 계산한다. 개인 연습은 라이프와 충전 시각을 유지한다. 배치전부터는 [TrySpendLives](Account.cs)가 초과분부터 차감한다. 자연 충전 한도 아래로 내려갈 때 충전을 시작하고 이미 충전 중이면 남은 시간을 유지한다. 튜토리얼은 마지막으로 제시한 모드만 허용하며 상대 해시를 거절한다. 배치전은 로컬에서도 마지막 상대의 해시만 5분간 허용한다. 선조회한 대전은 `offerId`와 마지막 제안의 해시가 모두 필요하다. 선조회 번호를 쓰지 않는 로컬 정규전에서 상대 해시가 있으면 [FindOpponent](LocalBattleMatches.cs)가 개인 기록과 해당 기록이 없는 모드의 연습 상대 중 일치하는 원문을 보관한다. 알 수 없는 해시는 거절하고 비어 있으면 단독 경기로 시작한다. [S3 실행](README.md#s3-리플레이)은 대전에서 서버가 마지막으로 제시한 상대의 해시만 5분간 허용한다. 입장한 상대는 원본이 바뀌어도 재도전까지 유지한다. 내 퍼즐 시드는 클라이언트가 정한다.
- `finish`에서 [완주 검증](GameRules.cs)을 통과하면 퍼즐별 최신 기록을 교체하고 감점 후 점수를 이력에 남긴다. 이미 승인한 기록 ID는 최신 기록에서 빠져도 이력으로 확인해 거부한다. 서버가 재계산한 승패로 [공식전](../Client/docs/LEAGUE.md#로컬-테스트-규칙)만 시즌에 합산한다. 완주 후 `retry`는 같은 상대·규칙으로 무료다. 분기가 바뀌어도 입장 시 저장한 `TutorialRound`로 재도전까지 검증과 업로드 여부를 결정한다. 결과 화면에서는 카드·배치 변경 및 새 입장을 거부한다. `lobby`는 완주 보상을 정산하고 재도전 권한을 끝낸다.
- 서버는 입장·재도전부터 `pause`와 `resume` 사이의 시간을 모두 빼고 60초가 지나야 완주를 승인한다. 정지 시간 차감에는 방치 보상의 8시간 상한을 적용하지 않는다. 새 완주 기록은 [공용 지문](../Client/Assets/02_Scripts/Manager/GameDataVersion.cs)이 필수다. 서버와 Unity를 함께 갱신한다. 입력 유무와 관계없이 검증을 통과한 판마다 [완주 골드](../Client/docs/LOBBY-DEFENSE.md#5-자리-비움과-복귀)를 확정해 저장한다. 다음 `lobby` 또는 `open`에서 지급하며 `resume`으로는 지급하지 않는다. [행동 응답](JSON-API.md)의 `pendingPuzzleGold`는 지급 후 0이 되며 지급액은 `puzzleGold`에 담는다.
- [서버 처리기](ProgressActions.cs)는 `defenseSeconds`를 서버 시각과 대조하고 승인한 배치에서 [자동 방어](../Client/docs/LOBBY-DEFENSE.md#5-자리-비움과-복귀)까지 먼저 재현한다. 초과·비활성·경기 중 전투 시간은 거절한다. 뒤따른 행동이 거절되면 전투도 저장하지 않는다.
- 첫 클리어까지 전멸을 확인한 웨이브는 저장한다. 이후 `IdleBalance`는 서버의 `IdleSince`부터 접속·비접속 시간을 합쳐 웨이브당 평균 초(`IdleWaveSeconds`)로 나누고 이월분과 `idleMaxHours`·`idleMaxWaves`를 반영한다. 기기의 방치 시간·웨이브·평균 초는 이관하지 않는다.
- `PreviewIdle`은 잔액 사본으로 예상 지급량을 구한다. `ClaimIdle`은 수령 시점에 [로비 스테이지 규칙 XML](../Client/Assets/04_Resources/GameData/LobbyStageRules.xml)의 최고 클리어 단계별 `idleWaves`마다 `idleReward`를 지급하고 남은 초와 웨이브를 이월한다. `LimitPayouts`는 보상 전부가 들어가는 횟수만 허용한다. 받지 못한 회차의 웨이브는 남기고 한 회도 지급할 수 없으면 거절한다. 조회·재접속·재전송으로 수령 기준을 옮기지 않는다.
- 한 단계에 `idleReward="freeGold:10 paidGold:1 freeDia:2 paidDia:1 lives:1 all_CardPoint:3 cardPoint/Rabbit:2"`처럼 여러 재화를 공백으로 연결할 수 있다. 같은 보상과 카드 ID 조합은 한 번만 지정한다. [Credit](Account.cs)은 자연 충전 한도를 넘은 라이프도 지급한다. 각 재화의 실제 증가량만 응답과 이력에 남긴다. 현재 게임 설정은 황금 별의 모래만 지급한다.
- 모든 행동 요청의 `data`는 판정 버전과 클라이언트가 읽은 [게임 데이터 XML](../Client/Assets/04_Resources/GameData)의 버전 값이다. 직전 승인 요청의 동일 재전송에는 버전 검사 전에 영수증을 반환한다. 새 요청의 값이 서버와 다르면 계정을 바꾸지 않고 HTTP 412를 반환한다. 서버 값은 `/health`의 `dataVersion`으로 확인한다.

테스트 계정은 인증이나 기기별 격리가 없다. 로컬 검증은 규칙 재계산과 중복 지급 방지 범위이며, 실제 사용자 인증·공식 매칭·여러 서버의 동시 갱신은 지원하지 않는다.

## 카드와 대전 기록 전달 확인

2026-12-16에 임시 Unity 프로젝트에서 [클라이언트 통신 코드](../Client/Assets/02_Scripts/Manager/Network/HttpNetworkClient.cs)와 로컬 HTTP 서버를 연결했다. 원본 씬의 화면 조작은 제외했다. 자동 입력으로 각 판을 4,500틱 진행했고 탭 두 번째 판은 실제 입장 후 90초 이상 기다렸다. 나머지 판은 임시 계정의 입장 시각을 앞당겼다.

| 확인 항목 | 결과 |
|---|---|
| 카드 한 장 뽑기와 배치 | [뽑기](../Client/Assets/02_Scripts/Lobby/LobbyDefenseView.cs) 후 다시 조회한 카드 종류·보너스·골드가 예측과 일치했다. 서버 재시작 뒤에도 배치가 유지됐다. |
| 탭·링크·3매치 | [완주 전송](../Client/Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) 후 [다음 경기 준비](../Client/Assets/02_Scripts/Lobby/LobbyMain.cs)에서 같은 계정의 첫 기록을 상대 삼아 재생했다. 양쪽 전장 소환과 서버의 양측 점수 기록을 확인했다. |
| 다른 계정의 기록 | 별도 서버의 테스트 계정이 가진 리플레이 해시로 입장을 요청하면 HTTP 422가 반환됐다. 라이프와 변경 번호는 유지됐다. |
| 상대 기록 ID 불일치 | 당시에는 ID가 달라도 승인됐다. 현재는 [상대 검증](../Client/Assets/02_Scripts/Battle/BattleSimulation.cs)이 ID와 해시·방어선을 대조한다. 단독 경기와 ID가 없는 구형 상대는 빈 ID만 허용한다. |

[S3 매칭](S3ReplayStore.cs)은 서버가 승인한 `finish`의 모드별 최신 기록만 업로드한다. 이관 기록과 튜토리얼은 올리지 않는다. 정산과 게시 대기 정보를 같은 [파일](AccountFiles.cs) 또는 [DB 트랜잭션](PostgresProgress.cs)에 먼저 저장한다. 저장에 실패하면 PUT을 보내지 않는다. 최초 완주 게시에는 7초 제한을 적용한다. 실패 시 정산은 유지하고 `finish`에 503을 반환한다.

[게시 재시도](AccountStore.cs)는 직전 요청을 같은 ID로 재전송하거나 `open`으로 재접속할 때 같은 버킷의 미게시 기록에만 적용한다. 한 요청에서 모든 모드의 PUT이 2초를 나눠 쓴다. 제한 시간이 지나거나 연결이 끊기면 재시도를 중단하고 미완료 건은 다음 접속을 위해 보존한다. S3 장애가 지속돼도 재접속 결과 또는 기존 승인 영수증을 반환한다. 게시 완료 표시 전에 중단되면 같은 키에 같은 내용을 다시 쓸 수 있다. [지연 검사](Tests/test_local.py)의 `test_s3_reconnect_upload_budget`에서 두 모드의 시간 제한과 서버 재시작 후 복구를 확인한다.

매칭 목록과 다운로드는 진행 저장 잠금 밖에서 처리한다. 계정별 처리기가 모드마다 다음 목록 위치를 보관한다. 무효화된 조회는 위치를 갱신하지 않는다. 이어 읽은 마지막 쪽까지 본인 외 후보 키가 없으면 첫 쪽으로 한 번 돌아간다. 요청당 128개 키씩 최대 3쪽, 다운로드는 최대 10건으로 제한한다. 서버는 목록을 매번 확인하고 키와 ETag가 같은 검증 완료 기록만 최대 2분간 재사용한다. 캐시는 추산 크기 8 MiB로 제한한다. ETag가 없거나 목록과 본문이 다르면 캐시에 넣지 않는다. 내부 탐색 시간이 끝나면 검증을 마친 후보를 사용하되 호출자가 취소하면 중단한다. 잠금을 다시 얻은 뒤 UID·요청 순서·시즌 만료를 확인한다. 새 요청이나 로비 재진입으로 무효가 된 조회는 409를 반환한다.

[모드 추첨 순서](LocalBattleMatches.cs)는 계정마다 따로 유지하고 CPU 기록은 공유한다. [개인 리플레이 검증본](GameRules.cs)은 UID와 기록이 모두 일치할 때 재사용한다. 이 캐시는 추산 8 MiB 한도이며 10분간 사용하지 않으면 만료된다.

[두 계정 HTTP 검사](Tests/test_local.py)는 [모의 S3](Tests/replay_bucket.py)에서 모드별 덮어쓰기, 본인 제외, 권한 오류, 상대 변경 및 입장 후 서버 재시작을 검사한다. `test_dev_uid` 검사에서는 한 서버에서 다른 계정의 매칭 제안 사용을 거절하고, 한쪽의 게시 지연이나 로비 복귀가 다른 계정을 막지 않는지 확인한다.

## 시즌 성적과 보상

[진행 처리](ProgressActions.cs)는 서버 시각으로 시즌을 갱신한다. 계정에서 시즌을 열 때 `Rules`를 저장하고 다음 분기 첫 행동에서 그 표로 등급·보상과 이월할 초과 점수를 계산한다. 새 시즌 시작점에는 새 표를 적용한다. [세부 등급](../Client/docs/LEAGUE.md#로컬-테스트-규칙)은 `Rules.Divisions`의 순서를 따르고 `TierAt`으로 정산할 티어를 찾는다. 이전 표에 `Divisions`만 빠져 있으면 III·II·I를 유지한다. 규칙이 없는 구형 저장은 이관 시점의 표를 사용한다. 같은 시즌에 처음 접속하는 계정 간에도 조건을 맞추려면 새 표는 분기 경계에 배포한다. 배치 완료 후 `enter`에서 다른 계정의 S3 기록 또는 로컬 모드의 개인 기록을 선택하면 공식전으로 표시한다. 기존 단독 경기, 연습 상대, `retry`는 제외한다. `finish`에서 상대 점수까지 확인한 공식전은 [시즌 기록](BattleLeague.cs)에 한 번 반영한다.

- [참여하기](../Client/docs/LEAGUE.md#튜토리얼과-배치전)는 로비 선조회 후 `enter`에서 참여를 확정한다. 별도 `leagueJoin` 요청도 지원한다. [Participate](BattleLeague.cs)가 신규 계정의 무료 연습을 시작한다. [Verify](GameRules.cs)가 상대·방어선 없는 해당 모드의 입력과 점수를 검증하면 [FinishTutorial](BattleLeague.cs)이 첫 점수만 순서대로 보관한다. 대전 기록은 교체하지 않는다. 세 모드 완주 후 다음 참여에서 가입한다. 재요청으로 진행도를 지우지 않는다.
- 배치전은 모드별 기본 CPU 점수 대비 튜토리얼 점수 비율을 50~150%로 제한한다. 구형 단독 탭 매치만 있으면 그 비율을 쓰고 자료가 없으면 75%로 시작한다. 전 시즌 성적이 있으면 이월 등급 기준(75%부터 세부 단계당 5%p)을 두 배 가중해 평균을 낸다. 튜토리얼 점수가 없으면 이월 기준만 쓴다. 배치 승패 차이마다 15%p를 조정하고 50~150%로 제한한다.
- [S3](S3ReplayStore.cs)는 같은 모드의 호환 후보 최대 5건에서 배치전은 목표 퍼즐 점수, 공식전은 업로드 당시 `LeaguePoints`와 현재 내 리그 점수의 차이가 가장 작은 기록을 고른다. 점수 없는 후보는 공식전에서 후순위다. 로컬이나 후보가 없는 경우 [CPU](LocalBattleMatches.cs)의 세 입력 간격(0.5·1·2초) 중 목표에 가장 가까운 검증본을 쓴다. 공식전 선조회에서 개인·원격 후보가 없으면 `ForLeague`가 등급별 기준(75%부터 세부 단계당 5%p, 최대 150%)으로 연습 상대를 고른다. 배치 중에는 CPU도 한 판으로 인정한다.

`leagueClaim`은 마감 시즌 번호로 미수령 내역을 찾는다. 마감 시 확정한 무료 다이아만 지급한다. 구형 미수령분에서도 골드와 모래를 제외한다. 무료·유료 다이아 합계에 전액을 더할 수 있을 때만 수령 상태와 잔액을 함께 저장한다. [요청과 응답](JSON-API.md#행동-요청과-결과) · [계정 필드](STORAGE.md#계정)

## 다음 서버 작업

[회귀 검사](../Client/Tests/PuzzleCore/DefenseRegression.cs)에서 상대 ID 변경·누락과 구형 상대를, [HTTP 검사](Tests/test_local.py)에서 단독 경기와 재도전·정산을 확인한다.

1. **인증 실기 검증과 경기 이력** — [제공자 설정](PROVIDERS.md)을 마치고 실제 기기에서 계정 복구와 이전 기기 차단을 검증한다. PostgreSQL에 경기별 참가자, 기록 ID와 점수를 저장하는 절차는 [대전 단계](ROADMAP.md#4-대전-입장과-리플레이)에서 진행한다.
2. **매칭 인덱스** — 유저가 늘면 서버의 S3 목록 조회를 계정별 최신 기록 인덱스로 대체한다.
3. **두 계정 통합 검증** — A의 완주 기록을 S3에서 불러와 B의 Unity 화면에서 A의 카드 배치와 퍼즐 입력이 재생되는지 확인한다. B의 완주 후 양측 점수와 상대 기록 ID를 서버 이력과 대조한다.

카드 뽑기 확장은 클라이언트 작업에 맞추고 동시 접속 부하 테스트는 위 흐름을 구현한 뒤 진행한다.
