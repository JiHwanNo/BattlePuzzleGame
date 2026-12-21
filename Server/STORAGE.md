# 서버 저장 필드 사전

[서버 구현 현황](README.md) · [HTTPS JSON 요청과 응답](JSON-API.md) · [진행과 정산](PROGRESS.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [승패와 기록 사양](../Client/docs/INGAME-BATTLE.md#현재-승패와-기록)

현재 로컬 서버는 테스트 계정 하나를 JSON 파일로 관리한다. SQL 테이블, 기본 키 제약, 외래 키, 인덱스는 없다. 아래 표의 경로는 실제 저장 키를 기준으로 하며 `[]`는 배열의 원소를 뜻한다. 형식은 C# 기준이며 열거형은 JSON 숫자로 저장한다.

## 서비스 데이터베이스

서비스 데이터베이스는 **Supabase PostgreSQL**, [리플레이](#리플레이) 원본 저장소는 **Amazon S3**로 정했다. 현재 [AccountStore](AccountStore.cs)는 로컬 파일을 읽고 쓰며 두 서비스와의 연동은 아직 구현하지 않았다.

- **연동 설계안** — Unity가 [HTTPS로 JSON](JSON-API.md)을 보내면 ASP.NET Core 서버가 경기를 검증한다. 승인된 리플레이 JSON 원본은 S3에 보관하고, PostgreSQL에는 경기 ID·기록 ID·최종 점수·S3 객체 키를 저장해 원본을 찾을 수 있게 한다.
- **이전 시 유지할 동작** — 계정별로 변경 번호를 확인하고, 한 행동의 잔액·진행도·이력을 한 트랜잭션에 반영한다. 같은 요청을 재시도해도 재화를 한 번만 지급하거나 차감한다.
- **미정** — 테이블별 컬럼과 키, Supabase Auth 사용 여부, S3 객체 키 규칙과 원본 보관 기간.

## 파일과 조회 경로

| 위치 | 보관 단위 | 읽는 곳 |
|---|---|---|
| `Data/player.json` | 초기 프로필 한 개 | [LocalProfileStore.ReadAsync](LocalProfileStore.cs) |
| `App_Data/progress.json` | 계정 상태와 최근 이력 | [AccountStore.Handle](AccountStore.cs) · `GET /user/snapshot` |
| `App_Data/History/{HistoryId}-{번호}.json` | 오래된 이력 256건씩, 번호는 0부터 시작 | [HistoryArchive.ReadAsync](HistoryArchive.cs) |
| `Board.Cards[]`, `Board.CardPoints[]` | 카드 한 장, 종류별 재료 한 건 | `GET /user/cards` → `inventory` |
| `Board`, `Board.Monsters[]` | 방어 진행도 한 개, 전장에 남은 적 한 기씩 | `GET /user/progress` → `defense` |
| `Records[]` | 퍼즐별 최근 완주 기록 한 건씩 | `GET /user/replays` → `records` |
| `Events[]`, `Events[].IdleRewards[]` | 누적 행동과 그때 지급한 보상 | `GET /user/history` → `events` |

경로는 서버 콘텐츠 루트 기준이다. 저장소 루트에서 `dotnet run --project Server`로 실행하면 `Server/` 아래다. 조회만으로 진행도 파일이 생기지 않는다. 첫 `open`이 승인되면 생성되며 Git에서 제외된다.

[AccountStore.Commit](AccountStore.cs)은 한 계정의 변경 요청만 순차 처리한다. 조회는 열린 시점의 파일을 끝까지 읽는다. 한 저장 폴더는 서버 한 개가 사용한다.

[HistoryArchive.ArchiveAsync](HistoryArchive.cs)는 기존 단일 파일을 포함해 변경 승인 시 256건 단위로 오래된 이력을 먼저 쓴다. `progress.json.next`를 `progress.json`으로 교체해야 새 묶음이 확정된다. 저장 도중 중단되면 이전 진행 파일이 가리키지 않는 묶음은 무시한다. **백업·복원할 때는 서버를 멈추고 App_Data 전체를 함께 옮긴다.** 분리한 이력을 모르는 구형 서버로 이 파일을 다시 저장하지 않는다.

연속된 로비 `tick` 요청은 [AccountStore.TakeTickState](AccountStore.cs)에서 직전 저장에 성공한 계정을 한 번만 재사용한다. UID·변경 번호·파일 크기·수정 시각이 맞아야 하며, 다른 행동이나 판정 거부·저장 실패가 끼면 다음 요청은 파일을 다시 읽는다. 조회는 저장된 파일을 읽고 승인된 전투 진행은 매번 저장한다.

## 초기 계정과 현재 잔액

[PlayerProfile](LocalProfileStore.cs)은 매 요청에서 읽고, [Account.Identity](Account.cs)는 진행도와 합쳐 `GET /user/identity` 응답을 만든다.

| 초기 파일 키 | 형식 | 진행도 생성 뒤 사용 방식 |
|---|---|---|
| `uid` | string | 저장된 `Uid`와 일치해야 한다 |
| `nickname` | string | 매번 이 파일에서 표시 이름을 읽는다 |
| `freeGold`, `paidGold` | int | 생성 시 기존 기기 골드와 합산해 `Board.Gold`에 저장하고 유료분은 `PaidGold`에도 기록 |
| `freeDia`, `paidDia` | int | 생성 시 `FreeDia`, `PaidDia`에 각각 복사 |

이후 초기 파일의 재화 수치를 바꿔도 기존 잔액은 유지된다. 예를 들어 총 골드 105에 유료 골드 5라면 응답의 `freeGold`는 100이다.

## 계정

[Account](Account.cs) 최상위 필드다. 시각은 Unix UTC 초이며 기간과 논리 틱은 별도로 표시한다.

| 필드 | 형식 | 용도 |
|---|---|---|
| `Uid` | string | 테스트 계정 식별자 |
| `Revision` | long | 승인한 행동마다 증가하는 변경 번호. 파일 생성 전 응답은 0 |
| `Pack` | [CardPack](CardPack.cs) 또는 null | 총 팩 수, 지급 목록, 미공개 후보 `Hidden`, 직전 공개 후보와 선택 위치. `Hidden`은 저장에만 포함하며 결과 확인 후 묶음을 비운다. 재접속과 팩 요청에서 TryRestore가 수량·선택 위치·후보 ID를 검사하며 복원에 실패하면 저장본을 변경하지 않는다. |
| `LastFirst`, `LastSecond` | int | 팩·회복·성장 요청의 인자를 비교한다. 강화의 모래 보충과 분해·합성의 배치 확인은 별도 `LastOption`(bool)으로 저장한다. 자동 개봉 이력의 `DrawnUnitKeys`에는 해당 요청으로 획득한 카드 ID를 순서대로 남긴다. |
| `LastRequest`, `LastKind` | string | 가장 최근에 승인한 요청 ID와 행동 이름 |
| `LastSeen`, `AwaySince`, `TickAt` | long | 마지막 행동, 비활성 시작(0이면 미설정), 방어 진행 시간 검사 기준 |
| `FullAt` | long | 라이프 완충 시각. 현재 잔량과 다음 충전 시각은 [PlayerLives](../Client/Assets/02_Scripts/Lobby/PlayerLives.cs)로 계산 |
| `Motion` | bool | 로비 탭 효과 사용 여부 |
| `Seed` | int | 로비 카드 뽑기와 합성에 쓰는 난수 시드 |
| `PaidGold`, `FreeDia`, `PaidDia` | int | 유료 골드, 무료 다이아, 유료 다이아 잔액 |
| `Board` | Progress | 보유 카드, 총 골드, 방어 진행과 정산 대기분 |
| `Records` | string[] | 완주 리플레이를 각각 JSON 문자열로 저장 |
| `InRound`, `CanRetry` | bool | 경기 진행 여부, 직전 완주 후 무료 재도전 가능 여부 |
| `Opponent` | string? | 입장 때 선택한 상대 리플레이 원문. 단독 경기는 null. 재도전까지 유지 |
| `RoundStart` | long | 입장 또는 재도전 승인 시각 |
| `RoundPausedSeconds` | long | 경기 중 복귀할 때마다 합산한 정지 시간. 다음 입장·재도전·로비 복귀 때 초기화 |
| `RoundRule` | string? | 완주 시 확정한 규칙 주소. 같은 상대와 재도전할 때 유지 |
| `Rewards`, `PuzzleGold` | Grant[], int | 마지막 행동에서 지급한 방치형 보상 목록과 퍼즐 완주 골드 |
| `HistoryId`, `HistoryPages` | Guid, int | 이력 파일 집합의 ID와 확정된 묶음 수 |
| `Events` | List&lt;History&gt; | 아직 분리하지 않은 최근 행동·정산·점수 이력. 저장 후 최대 255건 |

## 방어 진행도

[LobbyDefenseBoard.Progress](../Client/Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs)의 `Board` 필드다. 조회 응답에서 `Gold`는 계정으로, 카드와 재료는 인벤토리로 분리된다. 이관 전용 필드와 정산 대기 틱·잔여 초는 서버에 남긴다.

| 필드 | 형식 | 용도 |
|---|---|---|
| `Version` | int | 보드 저장 형식 버전. 1은 100×10, 2는 20×10, 3부터 열·행 수를 저장한다. |
| `BoardWidth`, `BoardHeight` | int | 저장 당시 열·행 수. [전장 설정](../Client/docs/LOBBY-DEFENSE.md#3-보드와-배치-규칙)이 달라지면 좌표를 한 번 변환한다. |
| `Gold` | int | 무료·유료 골드 합계 |
| `Cards`, `CardPoints` | List&lt;LobbyCard&gt;, List&lt;CardPointBalance&gt; | 보유 카드와 카드 종류별 일반 별의 모래 |
| `AllCardPoint` | int | 공용 황금 별의 모래 |
| `Potions`, `Potions30`, `Potions50`, `Potions100`, `RecoveryVersion`, `AwardedPotions` | int | +10(기존 잔액)·+30·+50·+100 회복약 개수, 최초 지급 이관 여부(1이면 완료), 이번 첫 클리어로 받은 수량 |
| `Sprouts` | List&lt;int&gt; | 현재 도전에서 새싹이 남은 셀 |
| `Stage`, `HighestClearedStage` | int | 현재 스테이지와 최고 클리어 단계 |
| `Started`, `HasWaveProgress` | bool | 방어 시작 여부와 웨이브 진행 형식 사용 여부 |
| `Result` | StageResult | 0 진행, 1 돌파, 2 시간 초과, 3 클리어 |
| `Seconds`, `StageTime`, `LastSpawnTime` | int | 방어 누적 초, 현재 시도 경과 초, 마지막 일반 적 소환 시점의 경과 초 |
| `Spawned`, `Escaped`, `AwardedGold` | int | 소환 수, 돌파 수, 최초 클리어로 받은 골드 |
| `Monsters` | List&lt;Monster&gt; | 현재 적과 유령의 상태 |
| `HasAwayBaseline`, `AccountedAwaySeconds` | bool, long | 기존 기기의 비활성 집계 기준과 이미 반영한 초 |
| `IdleTime`, `IdleSpawned`, `IdleLastSpawnTime` | int | 도전 종료 뒤 자동 방어의 경과 초·누적 소환 수·최근 소환 초. 남은 적은 `Monsters`에 저장하고 새 도전이나 반복 시작 시 초기화 |
| `IdleRemainder`, `IdleWaves`, `IdleWaveSeconds` | int | 이월 초, 미수령 웨이브 수, 최고 단계의 웨이브당 평균 초 |
| `PendingPuzzleFrames` | long | 정산 전 완주 틱. [ReturnReward](../Client/Assets/02_Scripts/PuzzleCore/Module/ReturnReward.cs)가 300틱당 1골드로 계산 |

### 카드와 성장 재료

`Board.Cards[]`의 [LobbyCard](../Client/Assets/02_Scripts/Lobby/LobbyUnit.cs)는 한 장당 한 원소다. 같은 종류를 여러 장 보유할 수 있다. 낱장 고유 ID가 없어 카드 행동은 해당 변경 번호의 배열 인덱스를 사용한다.

| 필드 | 형식 | 용도 |
|---|---|---|
| `UnitKey`, `Kind` | string, int | [카드 카탈로그](../Client/Assets/04_Resources/GameData/LobbyUnitCatalog.xml)의 종류 ID와 이전 번호 |
| `Attack`, `Defense`, `Health` | int | 뽑기 보너스. 이 세 값으로 별을 산출 |
| `AttackGrowth`, `DefenseGrowth`, `HealthGrowth` | int | 강화 증가량. 기본값과 뽑기 보너스에 더해 전투 수치 산출 |
| `Cell` | int | 미배치 -1, 배치 시 0부터 시작하는 행 번호 × 저장된 열 수 + 0부터 시작하는 열 번호 |
| `RecoveryEndUtc`, `RecoveryMaxHealth` | long, int | 서버 기준 회복 종료 유닉스 초(0이면 대기 없음), 시작 시 최대 체력 |
| `Skill` | TraitState | 장별 사격 시각, 최근 표적, 연속 공격, 지원과 비축 상태 |
| `RemainingHealth`, `ReadyAt` | int | 남은 체력, 트랩을 다시 쓸 수 있는 방어 누적 초 |

`Board.CardPoints[]`는 종류별 `UnitKey`(string)와 `Amount`(int)를 보관한다. 예전 키의 변환은 [공용 보상 번호](PROGRESS.md#공용-보상-번호)를 따른다.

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
| `ScoutHealth`, `ScoutStepFrames`, `hasDefenseResult` | int, int, bool | 정찰병 체력, 이동 틱 간격, 전장 결과 유무 |
| `playerFieldSummons`, `opponentFieldSummons` | 객체 | 전장별 `entries[]`에 소환 틱 `frame`과 수량 `count` 기록 |
| `playerFieldResult`, `opponentFieldResult` | 객체 | `Spawned`, `Defeated`, `Survivors`와 64비트 `Checksum` |

같은 퍼즐의 다음 완주가 승인되면 해당 기록을 교체한다. [접속 시 호환성 검사](GameRules.cs)에서 현행 맵으로 재현되지 않는 기록도 제외된다. 이전 경기의 점수가 남아 있어도 전체 입력을 다시 볼 수 있다는 보장은 없다.

## 행동과 경기 이력

[History와 Grant](Account.cs)는 최근 `Events[]`와 분리한 이력 파일에서 같은 구조를 쓴다. [ProgressActions.Apply](ProgressActions.cs)는 단순 접속 갱신과 주요 상태 변화가 없는 전투 초를 생략하므로 이력의 변경 번호는 건너뛸 수 있다. 완주 시 [ContainsRecordAsync](HistoryArchive.cs)가 분리된 묶음의 기록 ID를 메모리에 색인한다. 서버 재시작 후 첫 완주에는 기존 묶음을 모두 읽는다.

| 이력 필드 | 형식 | 의미 |
|---|---|---|
| `Revision`, `Utc`, `Kind` | long, long, string | 승인 후 변경 번호, 서버 시각, 행동 이름 |
| `Stage`, `First`, `Second`, `UnitKey` | int, int, int, string? | 스테이지, 행동 인자 두 개, 관련 카드 종류 |
| `Gold`, `GoldChange`, `PaidGold`, `FreeDia`, `PaidDia`, `Lives` | int | 행동 후 총 골드, 증감량, 유료 골드, 무료·유료 다이아와 라이프 |
| `IdleRewards`, `PuzzleGold` | Grant[], int | 방치형 보상과 완주로 지급한 골드 |
| `RecordId`, `Score`, `OpponentScore` | string?, int?, int? | 완주 기록 ID와 감점 후 양쪽 점수. 상대가 없으면 상대 점수는 null |

`Grant`는 `Currency`(보상 번호), `Amount`(실제 증가량), 해당 시 `UnitKey`(카드 종류)를 담는다. 이력에는 승패, 상대 입력 원문, 시즌 등급을 따로 저장하지 않는다.
