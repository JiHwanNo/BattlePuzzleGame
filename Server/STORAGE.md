# 서버 저장 필드 사전

[서버 구현 현황](README.md) · [HTTPS JSON 요청과 응답](JSON-API.md) · [진행과 정산](PROGRESS.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [승패와 기록 사양](../Client/docs/INGAME-BATTLE.md#현재-승패와-기록)

기본 모드는 UID별 JSON 파일이다. [PostgreSQL 모드](POSTGRES.md)에서도 카드·배치·유저 상태의 저장 모델은 공유한다. 아래 표는 파일 기준이며 `[]`는 배열의 원소다. 형식은 C# 기준이며 열거형은 JSON 숫자로 저장한다.

## 서비스 데이터베이스

[게임 진행과 정산](AccountStore.cs)은 선택한 저장소에 확정한다. [S3 실행](README.md#s3-리플레이)에서는 정산을 확정한 뒤 [검증된 리플레이](S3ReplayStore.cs)를 `replays/v1/{ThreeMatch|Link|TapMatch}/{UID의 SHA-256 소문자 64자리}.json`에 저장한다. 각 객체는 `DataVersion`, `Nickname`, `LeagueRank`, `LeaguePoints`, `Replay`를 담는다. [버전 검사](GameRules.cs)의 `SupportsReplayVersion`은 현재 XML 네 개가 모두 일치하면 로비 판정 4의 기록도 허용한다. 대전 입력과 점수는 그대로 재검증한다. 같은 모드의 다음 완주가 이 키를 덮어쓴다. 개인 조회용 최신 세 건과 입장한 상대 사본은 계정 진행에도 남는다.

버킷이 [버전 관리](https://docs.aws.amazon.com/AmazonS3/latest/userguide/Versioning.html)를 사용하면 이전 버전이 보관된다. 게임은 최신 버전만 읽으며 버킷의 버전 관리와 수명 주기 설정을 변경하지 않는다.

- [DB 모드](PostgresProgress.cs)는 진행과 잔액, 행동 이력, 영수증, 게시 대기를 한 트랜잭션으로 확정한다. 경기별 원본 보관은 별도 과제다.
- 로그인 연결·갱신·탈퇴 대기는 [파일 모드의 인증 목록](AUTH.md#저장과-탈퇴-처리) 또는 DB의 `accounts`에 저장한다. [관리자 삭제](../AdminTool/README.md) 이력은 DB의 `admin_audit`에 남는다.
- [파일 계정 이전](MIGRATION.md)은 서버를 멈추고 검증한 사본으로 수행한다. [백업 복원 검사](LOCAL-DB.md#테스트와-백업-복구-검증)는 테스트 DB에서 실행한다.

## 파일과 조회 경로

개발 기본 모드에서 [Test UID](README.md#unity에서-테스트-계정-바꾸기)가 비었거나 기본 UID와 같으면 아래 표의 경로를 그대로 쓴다. 다른 UID는 표의 `App_Data/`를 `App_Data/Accounts/{UID의 ASCII 바이트를 대문자 16진수로 변환한 값}/`으로 바꾼다. 예를 들어 `10001`의 확정 파일은 `App_Data/Accounts/3130303031/progress.json`이다. 대소문자를 구분하지 않는 파일 시스템에서도 `Test`와 `test`가 분리된다.

[인증 계정과 탈퇴 대기](AUTH.md#저장과-탈퇴-처리)는 `App_Data/Auth/accounts.json`으로 관리한다. 게스트와 연동 계정의 게임 파일은 서버 발급 UID를 위와 같은 방법으로 변환한 폴더에 저장한다.

| 위치 | 보관 단위 | 읽는 곳 |
|---|---|---|
| `Data/player.json` | 기본 프로필과 신규 계정의 초기 잔액 | [LocalProfileStore.ReadAsync](LocalProfileStore.cs) |
| `App_Data/progress.json` | 변경 번호, 재전송 정보와 영역별 확정본 | [AccountFiles.LoadAsync](AccountFiles.cs) · [AccountStore.Handle](AccountStore.cs) |
| `App_Data/Receipts/{앞 두 자리}/{요청 ID}.json` | 이전 승인 응답과 명령 식별값. 최신 한 건은 `progress.json`의 `Receipt`에 포함 | [AccountFiles.FindReceiptAsync](AccountFiles.cs) |
| `App_Data/user.{번호}.json` | 재화, 라이프, 설정, 상점 영업일·일일 수령 비트, 대전과 리플레이 | [UserData](AccountParts.cs) · `GET /user/identity`, `GET /user/replays` |
| `App_Data/inventory.{번호}.json` | 낱장 번호와 성장 수치, 재료·회복약, 팩과 난수 시드 | [InventoryData](AccountParts.cs) · `GET /user/cards` |
| `App_Data/defense.{번호}.json` | 전장 진행 `Board`와 장별 전투·회복 상태 `States` | [DefenseData](AccountParts.cs) · `GET /user/progress` |
| `App_Data/recent.{번호}.json` | 최근 이력 배열 | `GET /user/history` |
| `App_Data/History/{HistoryId}-{번호}.json` | 오래된 이력 256건씩, 번호는 0부터 시작 | [HistoryArchive.ReadAsync](HistoryArchive.cs) |

경로는 서버 콘텐츠 루트 기준이다. 저장소 루트에서 `dotnet run --project Server`로 실행하면 `Server/` 아래다. 조회만으로 진행도 파일이 생기지 않는다. 첫 `open`이 승인되면 생성되며 Git에서 제외된다.

[AccountRouter](AccountRouter.cs)는 같은 폴더를 쓰는 요청을 한 [AccountStore](AccountStore.cs)로 보낸다. 계정별 잠금으로 조회와 변경을 순차 처리하며 다른 계정은 독립적으로 진행한다. 한 저장 폴더는 서버 한 개가 사용한다. 카드 조회에는 전투 상태를, 전장 조회에는 유저의 탭 설정을 합친다. 통합 조회는 같은 확정본의 세 영역을 합친다.

[AccountFiles.SaveAsync](AccountFiles.cs)는 내용이 바뀐 영역만 0·1 중 현재 쓰지 않는 번호에 쓴다. 마지막에 `progress.json`을 교체해 승인된 변경 번호와 영역별 번호(`Slot`)·SHA-256(`Digest`)을 함께 확정한다. 내용 불일치, 누락 파일이나 잘못된 카드 연결은 503으로 거부한다. 첫 저장 중에는 확정 파일에 `Creating=true`를 남겨 실패 후 재시도를 허용한다. 분리 파일만 남고 확정 파일이 없으면 신규 생성도 막는다. 이전 통합 파일은 조회 시 유지하고 첫 변경 성공 시 `progress.json.legacy`로 보존한다. 이전 영수증은 다음 저장 때 보관 폴더로 복사한다. 미승인 요청은 이 폴더에 쓰지 않는다. 백업에는 `Receipts`도 포함한다.

[InventoryData.Matches](AccountParts.cs)는 보유량·강화·재료·장별 번호를 대조해 일반 전투에서 인벤토리 직렬화를 건너뛴다. 배치·이동은 전장, 공격력 강화는 인벤토리, 배치 카드 분해는 두 영역을 갱신한다. 잔액이 바뀌면 유저 파일도 함께 갱신한다. 최근 이력과 공통 승인 정보는 게임 데이터와 별도로 관리한다.

[HistoryArchive.ArchiveAsync](HistoryArchive.cs)는 기존 단일 파일을 포함해 변경 승인 시 256건 단위로 오래된 이력을 먼저 쓴다. `progress.json.next`를 `progress.json`으로 교체해야 새 묶음이 확정된다. 저장 도중 중단되면 이전 진행 파일이 가리키지 않는 묶음은 무시한다. **백업·복원할 때는 서버를 멈추고 App_Data 전체를 함께 옮긴다.** 분리한 이력을 모르는 구형 서버로 이 파일을 다시 저장하지 않는다.

로비 전투 시간이 포함된 연속 요청은 [AccountStore.TakeDefenseState](AccountStore.cs)에서 직전 저장에 성공한 계정을 한 번만 재사용한다. UID·변경 번호·모든 확정 파일의 크기·수정 시각이 맞아야 하며, 다른 행동이나 판정 거부·저장 실패가 끼면 다음 요청은 파일을 다시 읽는다. 조회는 저장된 파일을 읽고 승인된 전투 진행은 매번 저장한다.

## 초기 계정과 현재 잔액

[LocalProfileStore](LocalProfileStore.cs)는 매 요청에서 기본 프로필을 읽고, [Account.Identity](Account.cs)는 선택한 프로필과 진행도를 합쳐 `GET /user/identity` 응답을 만든다. 별도 개발 UID는 `테스터-{UID}`, 인증 계정은 `게스트-{발급 번호 앞 8자리}`로 표시하고 초기 리그 등급은 비운다. 초기 재화만 공유하고 기기 저장본을 가져오지 않는다. 아래 표는 기본 계정 기준이다.

| 초기 파일 키 | 형식 | 진행도 생성 뒤 사용 방식 |
|---|---|---|
| `uid` | string | 저장된 `Uid`와 일치해야 한다 |
| `nickname` | string | 매번 이 파일에서 표시 이름을 읽는다 |
| `freeGold`, `paidGold` | ulong | 생성 시 기존 기기 골드와 합산해 유저 파일의 `Gold`에 저장하고 유료분은 `PaidGold`에도 기록 |
| `freeDia`, `paidDia` | ulong | 생성 시 `FreeDia`, `PaidDia`에 각각 복사 |

이후 초기 파일의 재화 수치를 바꿔도 기존 잔액은 유지된다. 예를 들어 총 골드 105에 유료 골드 5라면 응답의 `freeGold`는 100이다.

## 계정

[UserData](AccountParts.cs)는 `PendingPuzzleGold`(완주 시 확정한 미지급 골드, 정수), `League`(현재 시즌 `Current`, 그 시즌에 고정한 등급·보상·이월 규칙 `Rules`(단계 순서 `Divisions` 포함)와 정산 배열 `History`), `Ranked`(진행 중인 배치전·공식전 집계 여부), `Change`(결과용 등급 변동)를 저장한다. [시즌 전환](BattleLeague.cs) 때 종료 성적·등급·최고 등급과 보상표를 정산에 보존하고 수령 시 `Claimed`를 갱신한다.

`League.TutorialScores`는 탭 매치·3매치·링크 순서로 누적한 첫 완주 퍼즐 점수다. `Current`의 `Joined`는 해당 분기 참여 여부, `PlacementGames`와 `PlacementBalance`는 완료 횟수와 승수에서 패수를 뺀 값이다. `TutorialScore`는 구형 단독 탭 매치 점수다. 다섯 번째 배치전 종료 시 `Initial`과 `Peak`를 확정하고 이후 공식전만 `Games`에 저장한다.

[Account](Account.cs)의 공용 모델을 아래처럼 나눠 보관한다. `progress.json`에는 형식 번호 `Format=1`, `User`·`Inventory`·`Defense`·`Recent` 참조와 UID, 변경 번호, 최근 요청 정보, `LastSeen`·`TickAt`·`IdleSince`·`LastDefenseSeconds`, 직전 보상과 이력 묶음 번호가 들어간다. `Pack`·`Seed`는 인벤토리, 그 외 설정과 대전 정보는 유저 영역에 둔다. 시각은 Unix UTC 초이며 기간과 논리 틱은 별도로 표시한다.

| 필드 | 형식 | 용도 |
|---|---|---|
| `Uid` | string | 테스트 계정 식별자 |
| `Revision` | long | 저장을 확정할 때 증가하는 변경 번호. 파일 생성 전 응답은 0이며 [변경 없는 접속 확인](PROGRESS.md#첫-연결과-재시도)에서는 유지 |
| `Pack` | [CardPack](CardPack.cs) 또는 null | 총 팩 수, 지급 목록, 미공개 후보 `Hidden`, 직전 공개 후보와 선택 위치. `Hidden`은 저장에만 포함하며 결과 확인 후 묶음을 비운다. 재접속과 팩 요청에서 TryRestore가 수량·선택 위치·후보 ID를 검사하며 복원에 실패하면 저장본을 변경하지 않는다. |
| `LastFirst`, `LastSecond` | int | 팩·회복·성장 요청의 인자를 비교한다. 강화의 모래 보충과 분해·합성의 배치 확인은 별도 `LastOption`(bool)으로 저장한다. 자동 개봉 이력의 `DrawnUnitKeys`에는 해당 요청으로 획득한 카드 ID를 순서대로 남긴다. |
| `LastRequest`, `LastKind` | string | 가장 최근에 승인한 요청 ID와 행동 이름 |
| `LastSeen`, `AwaySince`, `TickAt` | long | 마지막 저장 행동, 비활성 시작(0이면 미설정), 방어 진행 시간 검사 기준 |
| `IdleSince` | long | 첫 클리어 또는 마지막 방치형 수령 승인 시각. 구형 서버 저장은 비활성 시작 또는 마지막 행동 시각에서 이어간다. |
| `LastDefenseSeconds` | int | 마지막 승인 요청에 포함된 로비 전투 초. 재전송 검사에 사용 |
| `FullAt` | long | 라이프 완충 시각. 초과분과 합친 잔량과 다음 충전 시각은 [PlayerLives](../Client/Assets/02_Scripts/Lobby/PlayerLives.cs)로 계산 |
| `ExtraLives` | ulong | 자연 충전 한도를 넘긴 라이프 보상 수량. 누락된 이전 저장본은 0으로 읽는다. |
| `Motion` | bool | 로비 탭 효과 사용 여부 |
| `OwnedSkins`, `BlockSkin`, `BoardSkin` | int | 보유 비트(블록 0~2, 보드 3~5)와 각 분류의 장착 번호. 이전 저장은 0으로 읽고 각 분류의 기본 상품을 항상 허용한다. |
| `LastSkinPrice` | ulong | 스킨 구매 또는 장착 시 승인한 금액이다. 직전 요청이 스킨이면 재전송한 금액도 대조한다. |
| `Seed` | int | 로비 카드 뽑기와 합성에 쓰는 난수 시드 |
| `PaidGold`, `FreeDia`, `PaidDia` | ulong | 유료 골드, 무료 다이아, 유료 다이아 잔액 |
| `Gold` | ulong | 유저 파일의 무료·유료 골드 합계 |
| `Records` | string[] | 개인 완주 리플레이를 각각 JSON 문자열로 저장. 연습 상대는 제외 |
| `HasCompletedBattle` | bool | 서버 완주 또는 호환 기록 이관 시 유지. 기존 계정은 `open`에서 최근 이력과 [보관 이력](HistoryArchive.cs)으로도 복원 |
| `InRound`, `CanRetry` | bool | 경기 진행 여부, 직전 완주 후 무료 재도전 가능 여부 |
| `Opponent` | string? | 입장 때 선택한 다른 계정·개인·연습 상대의 리플레이 원문. 단독 경기는 null. 재도전까지 유지 |
| `TutorialRound` | bool | 입장 때 확정한 튜토리얼 여부. 재도전까지 유지 |
| `RoundStart` | long | 입장 또는 재도전 승인 시각 |
| `RoundPausedSeconds` | long | 경기 중 복귀할 때마다 합산한 정지 시간. 다음 입장·재도전·로비 복귀 때 초기화 |
| `RoundRule` | string? | 완주 시 확정한 규칙 주소. 같은 상대와 재도전할 때 유지 |
| `Rewards`, `PuzzleGold` | Grant[], ulong | 마지막 행동에서 지급한 방치형 보상 목록과 퍼즐 완주 골드 |
| `PendingPuzzleGold` | ulong | 아직 지급하지 않은 퍼즐 완주 골드 |
| `PendingReplays` | ReplayPublication[]? | 모드별 최신 미게시 기록의 ID와 버킷, 버전, 완주 당시 닉네임·등급·점수. 누락되면 빈 목록으로 처리 |
| `HistoryId`, `HistoryPages` | Guid, int | 이력 파일 집합의 ID와 확정된 묶음 수 |
| `recent` 파일의 배열 | List&lt;History&gt; | 아직 분리하지 않은 최근 행동·정산·점수 이력. 저장 후 최대 255건 |

## 방어 진행도

전장 파일의 `Board`는 [LobbyDefenseBoard.Progress](../Client/Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs)에서 유저의 골드와 인벤토리 필드를 제외한 값이다. 이관 전용 필드와 정산 대기 틱·잔여 초는 서버에 남긴다.

| 필드 | 형식 | 용도 |
|---|---|---|
| `Version` | int | 보드 저장 형식 버전. 1은 100×10, 2는 20×10, 3부터 열·행 수를 저장한다. |
| `BoardWidth`, `BoardHeight`, `SpawnColumns`, `ExitColumns` | int | 저장 당시 열·행 수와 출현·도착 열 수. [전장 설정](../Client/docs/LOBBY-DEFENSE.md#3-보드와-배치-규칙)이 달라지면 좌표를 변환하고 전용 구역에 걸린 카드를 회수한다. |
| `AwardedPotions` | ulong | 이번 첫 클리어로 받은 회복약 수량 |
| `Sprouts` | List&lt;int&gt; | 현재 도전에서 새싹이 남은 셀 |
| `Stage`, `HighestClearedStage` | int | 현재 스테이지와 최고 클리어 단계 |
| `Started`, `HasWaveProgress` | bool | 방어 시작 여부와 웨이브 진행 형식 사용 여부 |
| `Result` | StageResult | 0 진행, 1 돌파, 2 시간 초과, 3 클리어 |
| `Seconds`, `StageTime`, `LastSpawnTime`, `BlockadeStartSecond` | int | 방어 누적 초, 현재 시도 경과 초, 마지막 일반 적 소환 시각, 완전 봉쇄 후 첫 타격 시각(도전 경과 초, 0이면 가중 없음) |
| `Spawned`, `Escaped`, `AwardedGold` | int, int, ulong | 소환 수, 돌파 수, 최초 클리어로 받은 골드 |
| `Monsters` | List&lt;Monster&gt; | 현재 적과 유령의 상태 |
| `HasAwayBaseline`, `AccountedAwaySeconds` | bool, long | 기존 기기의 비활성 집계 기준과 이미 반영한 초 |
| `IdleTime`, `IdleSpawned`, `IdleLastSpawnTime` | int | 도전 종료 뒤 자동 방어의 경과 초·누적 소환 수·최근 소환 초. 남은 적은 `Monsters`에 저장하고 새 도전이나 반복 시작 시 초기화 |
| `IdleRemainder`, `IdleWaves`, `IdleWaveSeconds` | int | 이월 초, 첫 클리어까지의 전멸 또는 수령 후 남은 웨이브 수, 최고 단계의 웨이브당 평균 초 |
| `PendingPuzzleFrames` | long | 구형 저장의 미정산 완주 틱. [ReturnReward](../Client/Assets/02_Scripts/PuzzleCore/Module/ReturnReward.cs)가 300틱당 1골드로 계산 |

### 카드와 성장 재료

인벤토리의 `Cards[]`는 한 장마다 고유한 `Id`(Guid), 종류와 보너스·강화량을 저장한다. 전장의 `States[]`는 같은 `Id`와 아래 표의 `Cell`부터 나오는 항목을 저장한다. 상태를 생략한 장은 미배치·완전 회복으로 복원한다. [LobbyCard](../Client/Assets/02_Scripts/Lobby/LobbyUnit.cs)와 공개 API는 기존대로 합친 정보를 쓰며 카드 행동은 해당 변경 번호의 배열 인덱스를 사용한다.

인벤토리의 `AllCardPoint`는 공용 황금 별의 모래다. `Potions`·`Potions30`·`Potions50`·`Potions100`은 +10·+30·+50·+100 회복약 개수, `RecoveryVersion`은 0이 최초 지급 전, 1이 자동 회복, 2가 회복약 전용이다. 잔액은 `ulong`이고 `RecoveryVersion`은 `int`다.

| 필드 | 형식 | 용도 |
|---|---|---|
| `UnitKey`, `Kind` | string, int | [카드 카탈로그](../Client/Assets/04_Resources/GameData/LobbyUnitCatalog.xml)의 종류 ID와 이전 번호 |
| `Attack`, `Defense`, `Health` | int | 뽑기 보너스. 이 세 값으로 별을 산출 |
| `AttackGrowth`, `DefenseGrowth`, `HealthGrowth` | int | 강화 증가량. [간격 보정](../Client/docs/LOBBY-CARDS.md#뽑기-보너스와-별-등급) 전 뽑기 점수를 저장하고 보정 후 강화량을 더한다 |
| `Cell` | int | 미배치 -1, 배치 시 0부터 시작하는 행 번호 × 저장된 열 수 + 0부터 시작하는 열 번호 |
| `RecoveryEndUtc`, `RecoveryMaxHealth` | long, int | 구형 자동 회복의 종료 시각과 기준 최대 체력. 버전 2 전환 후에는 모두 0이며 부상은 `RemainingHealth`로 보존한다. |
| `Skill` | TraitState | 장별 사격 시각, 최근 표적, 연속 공격, 지원과 비축 상태. [로비 전투](../Client/Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs)의 `AdvanceMonsters`는 웨이브 첫 사격 직전에 `LastTarget`만 지운다. 같은 웨이브의 증원은 제외한다. |
| `RemainingHealth`, `ReadyAt` | int | 남은 체력, 트랩을 다시 쓸 수 있는 방어 누적 초 |

인벤토리의 `CardPoints[]`는 종류별 `UnitKey`(string)와 `Amount`(ulong)를 보관한다. 예전 키의 변환은 [공용 보상 번호](PROGRESS.md#공용-보상-번호)를 따른다.

### 전장에 남은 적

`Board.Monsters[]`의 필드다. `Ghost`, `AwaitingSpawnAttack`은 bool이고 나머지는 정수다.

| 필드 | 용도 |
|---|---|
| `Kind`, `Ghost` | 정찰병 0·병사 1·경비병 2와 유령 여부 |
| `Cell`, `PreviousCell`, `FacingCell` | 현재 셀, 직전 셀, 바라보는 셀 |
| `Health`, `MaxHealth`, `Stun` | 현재·최대 체력과 마비 잔여 초 |
| `SpawnSecond`, `AwaitingSpawnAttack`, `StrikeSecond` | 소환 시각, 첫 공격 대기, 공격 시각. 방어 누적 초 기준 |
| `Marks` | [특성](../Client/docs/LOBBY-CARDS.md#특성-발동과-수치)에 따른 화상, 방울, 점액, 달 표식 |
| `HitSecond`, `HealthBeforeHit` | 피격 시점과 직전 체력. Unity의 NonSerialized 표시가 있지만 서버의 필드 직렬화 결과에 포함됨 |

## 리플레이

`Records[]`의 각 원소와 입장 때 선택한 `Opponent`는 [ReplayData](../Client/Assets/02_Scripts/PuzzleCore/Module/ReplayData.cs) 형태의 JSON 문자열이다. 영상 파일은 없다. 내부 키는 대소문자가 섞여 있다.

- 새 완주 기록은 [GameRules.Verify](GameRules.cs)로 검증하고 `finish` 이력에 점수와 승인 시각을 남긴다.
- [최초 접속](ProgressActions.cs) 때 받은 `legacyRecords`는 [GameRules.CompatibleRecords](GameRules.cs)로 재생 호환성을 확인한다. 이관만으로는 해당 경기의 `finish` 이력이 생기지 않는다.

| 내부 키 | 형식 | 의미 |
|---|---|---|
| `recordId`, `recordedAt` | string | 클라이언트가 만든 기록 ID와 기록 시각 문자열. 구형 기록은 ID가 없을 수 있다. 신규 완주의 승인 시각은 이력의 `Utc` |
| `mode`, `puzzleType`, `timeLimit`, `frameCount` | enum, enum, float, ulong | 대전 모드, 퍼즐 종류, 제한 초, 종료 틱 |
| `finalScore` | int | **감점 전 퍼즐 점수**. 이력의 `Score`와 구분 |
| `ruleAddress`, `stageAddress`, `ruleFingerprint`, `stageJson` | string | 규칙·맵 주소, 규칙과 맵의 공용 SHA-256 지문, 서버가 적용한 맵 JSON 문자열 |
| `formatVersion`, `numericRuleVersion`, `comboRuleVersion`, `randomVersion`, `defenseRuleVersion` | int | 저장·득점·콤보·난수·방어 규칙 버전 |
| `randomSeed`, `restoresBlockedLinks`, `pivotSettings` | int, bool, 객체 | 내 보드 시드, 링크 복구 규칙과 피벗 설정 |
| `inputs`, `inputEnds` | 배열 | 틱 `frame`과 순번 `sequence`. 좌표 입력에는 `position.X`, `position.Y` 추가 |
| `opponentRecordId`, `opponentInputHash` | string | 입장 때 정한 상대 ID·입력 해시. 방어선과 함께 대조하며 단독 경기에는 둘 다 비워 둔다. |
| `playerDefense`, `opponentDefense` | 객체 | 양측 방어선의 지형·배치·전투 능력치 사본 |
| `ScoutAttack`, `GhostAttack`, `GhostSeconds`, `RangedDamagePercent` | int | 방어 규칙 3부터 기록한 봉쇄 공격력, 유령 합류 간격과 원거리 유닛 피해율. 방어선 스냅샷 8부터 카드에 `IsRanged`를 기록한다. |
| `ScoutHealth`, `ScoutStepFrames`, `hasDefenseResult` | int, int, bool | 정찰병 체력, 이동 틱 간격, 전장 결과 유무 |
| `Penalty` | BlockadePenalty | 방어 규칙 5부터 저장하는 타격당 피해 증가 주기 `BonusSeconds`와 상한 `MaxBonusDamage` |
| `CardPivot` | CardPivotRules | 방어 규칙 4부터 기록한 Archer·Wall·Trap별 Effect(유형 번호)와 Percent(효과율) |
| `playerFieldSummons`, `opponentFieldSummons` | 객체 | 전장별 `entries[]`에 소환 틱 `frame`과 수량 `count`, `pivotFrames[]`에 방어하는 쪽의 피벗 시작·종료 틱 기록 |
| `playerFieldResult`, `opponentFieldResult` | 객체 | `Spawned`, `Defeated`, `Survivors`와 64비트 `Checksum` |

같은 퍼즐의 다음 완주가 승인되면 해당 기록을 교체한다. [접속 시 호환성 검사](GameRules.cs)에서 현행 맵으로 재현되지 않는 기록도 제외된다. 이전 경기의 점수가 남아 있어도 전체 입력을 다시 볼 수 있다는 보장은 없다.

## 행동과 경기 이력

[History와 Grant](Account.cs)는 최근 이력 배열과 분리한 이력 파일에서 같은 구조를 쓴다. [ProgressActions.Apply](ProgressActions.cs)는 단순 접속 갱신과 주요 상태 변화가 없는 전투 초를 생략하므로 이력의 변경 번호는 건너뛸 수 있다. 완주 시 [ContainsRecordAsync](HistoryArchive.cs)가 분리된 묶음의 기록 ID를 메모리에 색인한다. 서버 재시작 후 첫 완주에는 기존 묶음을 모두 읽는다.

| 이력 필드 | 형식 | 의미 |
|---|---|---|
| `Revision`, `Utc`, `Kind` | long, long, string | 승인 후 변경 번호, 서버 시각, 행동 이름 |
| `Stage`, `First`, `Second`, `UnitKey` | int, int, int, string? | 스테이지, 행동 인자 두 개, 관련 카드 종류 |
| `Gold`, `GoldChange`, `PaidGold`, `FreeDia`, `PaidDia`, `Lives` | ulong, 증감량만 decimal | 행동 후 총 골드, 증감량, 유료 골드, 무료·유료 다이아와 라이프 |
| `IdleRewards`, `PuzzleGold` | Grant[], ulong | 방치형 보상과 완주로 지급한 골드 |
| `RecordId`, `Score`, `OpponentScore` | string?, int?, int? | 완주 기록 ID와 감점 후 양쪽 점수. 상대가 없으면 상대 점수는 null |

`Grant`는 `Currency`(보상 번호), `Amount`(ulong, 실제 증가량), 해당 시 `UnitKey`(카드 종류)를 담는다. 공식전의 등급 변동은 `League`, 시즌 보상 수령 내역은 `SeasonReward`에 티어와 무료 다이아 수량으로 남긴다. [LeagueReceipt](Account.cs)는 구형 거래에서 이미 지급한 골드와 모래도 보존한다. 상대 입력 원문은 이력에 보관하지 않는다.
