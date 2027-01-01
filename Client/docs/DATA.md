# PuzleBattleGame 데이터/설정 참고 문서

이 문서는 카드·소비 비용 XML, 퍼즐 규칙 JSON과 저장 호환성을 다룬다. 플레이 규칙은 [게임 사양서](SPEC.md), 구현 경로는 [구현 현황](IMPLEMENTATION.md)을 참고한다.

## 콘텐츠와 C# 매핑

[전체 작업 지도](MAP.md) · [문서 목록](README.md)

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| [대전 점수 규칙](../Assets/04_Resources/GameData/BattleScoreRules.xml)의 검증과 세션 적용 | [BattleScoreRules.cs](../Assets/02_Scripts/Manager/BattleScoreRules.cs) · [카드 피벗 규칙](../Assets/02_Scripts/Battle/BattleSummonField.cs) · [GameDataManager.cs](../Assets/02_Scripts/Manager/GameDataManager.cs) · [Main.cs](../Assets/02_Scripts/Manager/Main.cs) | `BattleScoreRules.TryParse`, `ReadPivot`, `CardPivotRules`, `BlockadePenalty`, `BlockadePenalty.Damage`, `SurvivorPenalty`, `Defense`, `GameDataManager.Apply`, `GameDataManager.BattleScoreRules`, `EnsureLobbyData` |
| [소비 비용표](../Assets/04_Resources/GameData/SpendingCosts.xml)와 세션 적용 | [SpendingCosts.cs](../Assets/02_Scripts/Manager/SpendingCosts.cs) · [입장 라이프](../Assets/02_Scripts/Lobby/PlayerLives.cs) | `SpendingCosts.TryParse`, `EntryLives`, `ShopOffer`, `ShopDay`, `NextShopReset`, `LifeReferenceGold`, `FirstRoundGold`, `RetryGold`, `Apply`, `PlayerLives.Remaining` |
| [보유 재화와 콘텐츠 보상](../../Server/PROGRESS.md#공용-보상-번호) | [AssetType.cs](../Assets/02_Scripts/PuzzleCore/Module/AssetType.cs) · [RewardType.cs](../Assets/02_Scripts/PuzzleCore/Module/RewardType.cs) | `AssetType`, `CurrencyBalance.TrySpend`, `RewardType`, `RewardAsset.ToAssetType`, `RewardKey.Parse` |
| [로비 스테이지 규칙](../Assets/04_Resources/GameData/LobbyStageRules.xml)의 검증과 세션 적용, 방치형 보상 재확인, 서버와 대조할 데이터 버전 | [LobbyStageRules.cs](../Assets/02_Scripts/Manager/LobbyStageRules.cs) · [GameDataManager.cs](../Assets/02_Scripts/Manager/GameDataManager.cs) · [GameDataVersion.cs](../Assets/02_Scripts/Manager/GameDataVersion.cs) · [ServiceSettings.cs](../Assets/02_Scripts/Manager/ServiceSettings.cs) | `LobbyStageRules.TryParse`, `BoardWidth`, `BoardHeight`, `SpawnColumns`, `ExitColumns`, `MaxPlacedCards`, `CardInventoryLimit`, `ImportCardLimit`, `VisibleRows`, `GetStage`, `ReadCrews`, `GetEnemyKind`, `GetHealth`, `GetAttack`, `GetTimeLimit`, `IsValidIdleGrant`, `ReadIdleRewards`, `GameDataManager.LobbyStageRules`, `GameDataVersion.Compute`, `GameDataVersion.PreviousReplayVersion`, `GameDataVersion.BattleFingerprint`, `ServiceSettings.CdnBaseUrl`, `ServerBaseUrl` |
| [카드 종류·기본 능력치·성장 규칙](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml), 보유 카드 복원과 전투 반영 | [LobbyUnit.cs](../Assets/02_Scripts/Lobby/LobbyUnit.cs) · [LobbyDefenseBoard.cs](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) | `Catalog`, `Starters`, `TryGetById`, `ResolveUnit`, `LobbyUnit.Trait`, `LobbyCard.NeedsTreatment`, `MigrateRecovery`, `TryHeal`, `LobbyUnit.Area`, `AttackIntervalFrames`, `LobbyUnit.ScaleAttackBonus`, `LobbyCard.AttackBonus`, `LobbyCard.TotalAttack`, `TryRestoreLayout`, `CaptureDefense`, `InArea`, `AttackCount` · [AttackArea.cs](../Assets/02_Scripts/PuzzleCore/Module/AttackArea.cs) `AttackShape`, `Contains`, `IsValid` |
| 스테이지 저장 경로와 JSON 조회 | [StageStorage.cs](../Assets/02_Scripts/StageMapTool/StageStorage.cs) | `TryLoadStageJson`, `GetResourceKey`, `GetDownloadedPath` |
| [스테이지 맵 툴](../Assets/06_Markdown/03_Data/STAGE_MAP_TOOL.md) 편집·저장·로드 | [StageMapToolController.cs](../Assets/02_Scripts/StageMapTool/Runtime/StageMapToolController.cs) | `OnClickEditMode`, `OnClickSave`, `OnClickLoad`, `OnClickTestPlay`, `TryNormalizeAndValidate` |
| 맵 편집 상태와 셀 브러시 | [StageMapToolState.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapToolState.cs) · [StageMapCellBrush.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapCellBrush.cs) | `SetBrush`, `PaintCell`, `CopyFrom` |
| 좌표 색인과 셀 재사용·링크 짝수 열 반 칸을 포함한 격자 중앙 정렬 | [StageMapBoardView.cs](../Assets/02_Scripts/StageMapTool/Runtime/StageMapBoardView.cs) · [StageMapCellView.cs](../Assets/02_Scripts/StageMapTool/Runtime/StageMapCellView.cs) | `Build`, `Clear`, `ApplyFit`, `GetCellPosition`, `RefreshCell`, `Bind`, `OnCellClicked` |
| 맵 JSON 저장소와 규칙 블럭 목록 | [StageMapJsonRepository.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapJsonRepository.cs) · [StageMapRuleProvider.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapRuleProvider.cs) | `LoadOrCreate`, `SaveToResources`, `LoadBlocks` |
| 맵 정규화와 저장 검증·오류 수집 | [StageMapNormalizer.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapNormalizer.cs) · [StageMapValidator.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapValidator.cs) · [StageMapValidationResult.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapValidationResult.cs) | `TryNormalize`, `Validate`, `AddError`, `AddWarning` |
| Rule/Stage 로드·사양 병합·대전 상대 전달 | [StageInjection.cs](../Assets/02_Scripts/StageMapTool/StageInjection.cs) | `MakeGameSpec`, `MakeGameSpecFromData`, `TryBuildRuleSpec`, `TryResolveStage`, `ResetForAccount`, `SetPreparedBattle`, `OpponentName`, `OpponentRank`, `TryRequestEntry`, `TryConfirmBattleEntry`, `GetGameSpec`, `SetReplayData` |
| 게임 사양·스테이지·셀 데이터와 대전 기본 블럭 검증 | [GameSpec.cs](../Assets/02_Scripts/PuzzleCore/Module/GameSpec.cs) | `GameSpec`, `GameSpec.mode`, `GameSpec.pivotSettings`, `UseLegacyAutomaticCombos`, `UseRecordedBattleDuration`, `UseLegacyNumericRules`, `UseLegacyFinalTickScoring`, `ScoresFinalBattleTick`, `UseLegacyLinkLayout`, `BattleFrameCount`, `StageData`, `HasValidCoordinates`, `CellData`, `GetBlock`, `HasOnlyBasicBattleBlocks` |
| 규칙·블럭·목표 데이터, enum, 좌표, 입력 기록 | [PuzzleDefine.cs](../Assets/02_Scripts/PuzzleCore/Module/PuzzleDefine.cs) | `GameRuleContainer`, `RuleData`, `BlockData`, `ObjectiveData`, `GridPos`, `InputRecord`, `InputEndRecord` |
| 리플레이 저장 형식과 방어선 호환 | [ReplayData.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayData.cs) | `ReplayData`, `BattleDefenseSnapshot`, `SupportsSize`, `PlacedCard`, `GetAttackIntervalFrames`, `GetAttackArea`, `IsCompleteBattleRecord`, `HasCompatibleBattleRules`, `ComputeInputHash`, `BattleDefenseResult`, `HasSameContent`, `puzzleType`, `RecordedPuzzleType`, `pivotSettings`, `comboRuleVersion`, `numericRuleVersion` |
| Rule JSON 및 리플레이에 보관하는 피벗 충전·소모·회복 규칙 | [PivotSettings.cs](../Assets/02_Scripts/Battle/Pivot/PivotSettings.cs) | `Capacity`, `DrainCapacity`, `RefillPercentPerRapidCombo`, `IsValid`, `CopyValidated`, `HasSameRules` |
| 퍼즐별 최신 완주 기록 저장·조회와 구형 파일 이전 | [ReplayStorage.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayStorage.cs) | `TryReadLegacy`, `TryLoadLatest` |
| 대전 상대 보드의 원색 영상 합성과 UI 마스킹 | [BattleReplayPreview.cs](../Assets/02_Scripts/Battle/BattleReplayPreview.cs) · [BattleReplayInk.shader](../Assets/04_Resources/Ingame/BattleReplayInk.shader) | `ShowBoard`, `Freeze`, Addressables 주소 `BattleReplayInk` |

## 데이터 흐름

[서비스 설정](../Assets/04_Resources/ServiceSettings.asset)의 서버·CDN 주소를 `Main.Apply`에 전달한다. `dev`는 앱 내장 데이터를 쓴다. 모바일 `dev_cdn`·`alpha`·`live`는 로딩 화면을 표시한 뒤 카탈로그를 열기 전에 [SyncGameData](../Assets/02_Scripts/Manager/Main.cs)로 CDN의 [GameData 팩](MOBILE-BUILD.md#독립-콘텐츠-팩)을 받는다. 실패하면 기존 설치본이나 내장 데이터를 사용한다. 서버 API는 XML을 배포하지 않고 [데이터 버전](../Assets/02_Scripts/Manager/GameDataVersion.cs)을 대조한다.
- 첫 로비에서 `EnsureLobbyData`가 Addressables 카탈로그를 갱신한다. `AssetManager`는 주소·타입이 일치하는 설치 팩을 우선한다. [XML 4종](../Assets/04_Resources/GameData)을 모두 검증해야 계정을 연다. 이미 읽은 팩의 새 버전은 다음 시작에 적용한다.
- XML 오류에서 **다시 시도**는 카탈로그와 표를 다시 읽는다. 같은 버전을 강제로 다시 받는 [필수 폰트 복구](LOCALIZATION.md#폰트-팩-배포와-설치)와 달리, [설치기](../Assets/02_Scripts/Manager/ContentPackDownloader.cs)는 파일 구성과 `catalog.hash` 값이 맞으면 기존 팩을 재사용한다. 같은 오류가 반복되면 설치본과 CDN의 실제 XML·번들 및 [서버 버전](SERVER.md#대전-기록-검증)을 대조한다.

[소비 비용표](../Assets/04_Resources/GameData/SpendingCosts.xml)는 [상점](LOBBY-TABS.md#상점) 상품별 결제 수단·판매가·할인 전 가격·지급 수량, 카드 뽑기·합성의 골드, 능력치 1회 강화의 모래, 입장 라이프 수와 [라이프 가치 기준](ITEMS-AND-CURRENCIES.md#다음에-정할-경제-수치), [퍼즐 완주 보상](LOBBY-DEFENSE.md#5-자리-비움과-복귀)을 담는다. 카드 팩은 [SpendingCosts.TryGetDrawCost](../Assets/02_Scripts/Manager/SpendingCosts.cs)가 1·5·10팩에 단가를 곱한다. 무료 선물을 제외한 비용과 기준가는 양의 정수이고 입장 비용은 최대 라이프 이하다. `EntryLives`는 [개인 연습](LEAGUE.md#입장-종류별-결과)에만 비용 0을 반환한다. 완주 보상은 각각 0 이상의 정수이며 0이면 해당 보상만 꺼진다. 유저의 실제 잔액은 거래와 함께 유저 데이터에 기록한다. [재화 사양](ITEMS-AND-CURRENCIES.md)

[대전 점수 규칙](../Assets/04_Resources/GameData/BattleScoreRules.xml)은 `Score`의 `survivorPenalty`(0 이상의 정수)에 생존 정찰병 한 마리당 감점을, `Scout`의 `health`와 `stepFrames`(각 1 이상의 정수)에 정찰병 체력과 한 칸 이동 틱을 담는다. `Blockade`는 봉쇄 시 정찰병·유령의 공격력, 유령 합류 간격과 원거리 유닛의 피해율을 정한다. 로비와 대전의 `Blockade`에 [봉쇄 추가 피해](LOBBY-DEFENSE.md#봉쇄의-대가)의 주기 `bonusSeconds`와 상한 `maxBonusDamage`를 각각 양의 정수로 지정한다. `CardPivot`은 [카드 피벗](LOBBY-CARDS.md#배틀-피벗-효과)을 `Archer`·`Wall`·`Trap`에 하나씩 지정한다. `effect`는 원거리·근접에 `AttackSpeed`(1) 또는 `DamageReduction`(2), 트랩에 `RechargeSpeed`(3)를 쓴다. `AttackPower`(4)는 세 역할 모두 가능하다. 괄호는 기록에 쓰는 번호다. `percent`는 0부터 100까지의 정수로, 0이면 해당 역할만 끈다. 첫 로비 로딩에서 비용표와 함께 검증해 `GameDataManager`에 적용하고, 대전은 시작할 때 이 값을 읽는다. 기획 수치는 코드 상수 대신 이런 데이터 파일에 두고 `GameDataManager`로 읽는다. [점수 규칙](INGAME-BATTLE.md#피벗과-점수) [로비 스테이지 규칙](../Assets/04_Resources/GameData/LobbyStageRules.xml)은 [전장 크기, 출현·도착 열 수, 카드 보유 비율과 처음 보이는 행 수](LOBBY-DEFENSE.md#3-보드와-배치-규칙), 적 종류별 체력·공격력, 단계별 성장률, 봉쇄·유령·처치 골드, 단계별 편성과 방치형 보상(`idleWaves`·`idleReward`)을 담고 같은 로딩에서 검증한다. [밸런스 기준서](BALANCE.md#로비-스테이지)

`Stages` 아래에 `RepeatOverride`를 추가하면 지정한 반복 단계에만 보정을 적용한다. `stage`는 직접 편성한 마지막 단계보다 큰 고유 번호다. `healthPercent`(1~10,000)는 편성의 체력 보정률을 대체하고 `timeLimit`(1~36,000초)은 적 수 증가분을 포함한 최종 시간이다. 같은 편성의 다른 회차와 미지정 단계는 기존 계산을 유지한다.

[카드 XML](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml)의 `Cards`에 각 종류의 고정 ID, 표시명의 [로컬 키](LOCALIZATION.md#문구-표), 역할, 초상·프리팹, 기본 공격력·방어력·체력, 공격 셀(`attackShape`와 네 방향 `reach*` 칸 수)과 역할별 시간을 지정한다. 공격 주기 `attackIntervalTicks`는 50틱이 1초이고 0이면 공격하지 않으며, [바닥 트랩](LOBBY-TRAPS.md)은 `effect`로 종류를 정한다. 마비는 `stunSeconds`, 얼음의 걸음 수와 물·진흙의 지속 초는 `effectValue`, 재충전은 `rechargeSeconds`를 읽는다. `Starters`는 신규 유저에게 지급할 카드 ID 목록이다. `Draw`는 뽑기 보너스 최댓값과 공격 보정의 기준 틱 `attackReferenceTicks`(양의 정수), `Grades`는 보너스 합계의 등급 경계, `Growth`는 분해 보상·강화 상한과 [회복 규칙](LOBBY-DEFENSE.md#카드-체력과-치료)의 구형 이관용 `recoverySeconds`·`initialPotions`·`clearPotions`·`potionStageInterval`을 담는다. `ClearPotionPower`가 첫 클리어 보상의 회복량을 지정한 스테이지 간격마다 10·30·50·100 순으로 올린다. 공격 유닛의 `trait`는 [UnitTrait](../Assets/02_Scripts/PuzzleCore/Module/UnitTraits.cs) 이름이다. 기존 `grade.gold3`의 금별 3개 표기는 [GradeRule](../Assets/02_Scripts/Lobby/LobbyUnit.cs)에서 금별 4개로 읽는다. 기존 보너스와 등급 경계는 유지한다. 진행 중인 팩은 LobbyCard.RestorePack으로 공개한 장과 선택 위치를 검증하고, 서버는 미공개 후보도 고정 ID로 복원한다.

보유 카드와 전용 모래는 고정 ID를 저장한다. 프리팹을 교체하거나 표시 순서를 바꿔도 ID는 유지한다. ID가 없는 옛 저장은 XML의 `legacyKind`로 복원한다. 새 세션에서 보유 장의 공격 보너스를 현재 기본 간격으로 보정한 뒤 최신 기본값과 강화량을 더하고, 이미 기록한 배틀은 당시 방어선 값을 사용한다. 보유한 종류가 XML에서 빠졌으면 로비 복원을 멈추고 기존 저장을 보존한다. [카드 보너스와 등급](LOBBY-CARDS.md#뽑기-보너스와-별-등급)

`ReplayData.pivotSettings`에는 플레이 시작 시 검증한 피벗 설정 복사본을 저장한다. 재생은 기록된 설정을 사용하고, 해당 필드가 없는 기존 기록은 기본값으로 피벗 게이지를 계산한다. 입력 저장 형식의 `formatVersion`은 유지하고, 콤보 판정 차이는 `comboRuleVersion`, 시간·점수 계산 차이는 `numericRuleVersion`으로 구분한다. 값의 단위와 누락 처리 방식은 [피벗 설정 필드](RULES-AND-STAGES.md#피벗-게임-데이터)를 참고한다.

```
Rule JSON + Stage JSON
  → AssetManager.LoadAsset<TextAsset>(address)
    → JsonUtility.FromJson<T>()
      → StageInjection.MakeGameSpec()
        → GameSpec { StageData, RuleData, List<BlockData>, pivotSettings }
          → PuzzleGameController.Start() 에서 소비
            → board.Initialize(gameSpec)
```

**StageInjection**: 싱글톤. `MakeGameSpec(ruleAddress, stageAddress, mode)`로 JSON 로드 후 `GetGameSpec()`으로 반환한다. `mode` 생략 시 Stage이며, 대전·대전 리플레이 진입은 Battle을 전달한다. 파싱 실패 시 `false` 반환 + `_gameSpec = null`. 대전은 `pivotSettings`가 없거나 유효하지 않아도 같은 방식으로 진입을 중단한다. 스테이지는 대전 전용 설정의 누락·범위 오류를 검사하지 않는다.

### 데이터 타입 주의 (struct vs class)
| 타입 | 종류 | `== null` 가능 | 비고 |
|------|------|:---:|------|
| `GameRuleContainer` | class | O | JSON 파싱 실패 시 null 반환 |
| `RuleData` | **struct** | X | 파싱 실패 시 기본값(zero) — 컨테이너(`GameRuleContainer`) null 체크로 대체 |
| `ObjectiveData` | **struct** | X | |
| `GameSpec` | class | O | |
| `StageData` | class | O | JSON 파싱 실패 시 null 반환 |
| `CellData` | class | O | |
| `BlockData` | class | O | |
| `InputRecord` | **struct** | X | |
| `InputEndRecord` | **struct** | X | |
| `BattleDefenseResult` | **struct** | X | 결과 유무는 `ReplayData.hasDefenseResult`로 구분 |
| `ReplayData` | class | O | |

## GameSpec 구조

```
GameSpec
├─ mode (GameMode: 0=Stage, 1=Battle)
├─ pivotSettings (PivotSettings) — Rule JSON에서 전달한 대전 전용 피벗 규칙
├─ StageData
│   ├─ stage_id        (int) — 스테이지 번호
│   ├─ stage_width     (int) — 보드 가로 크기
│   ├─ stage_height    (int) — 보드 세로 크기
│   └─ List<CellData>
│       ├─ x, y                  (int) — 셀 좌표
│       ├─ block_id              (string) — 초기 블럭 ID (null이면 비어있음)
│       ├─ panel_id              (int) — 바닥 패널 종류
│       ├─ cell_type             (int) — CellType 열거형 값
│       └─ generator_block_ids   (List<string>) — Generator 셀의 생성 블럭 목록
│
├─ RuleData
│   ├─ ruleId          (string) — 규칙 식별자
│   ├─ puzzleType      (int) — 1:ThreeMatch, 2:Link, 3:TapMatch
│   ├─ boardShape      (int) — 1:Quadrangle, 2:Hexagon
│   ├─ timeLimit       (float) — 제한 시간 (초), 0이면 무제한
│   └─ List<ObjectiveData>
│       ├─ type         (int) — 0:Score, 1:CollectBlock
│       ├─ targetId     (string) — 대상 blockId (CollectBlock일 때)
│       └─ count        (int) — 목표 값
│
├─ randomSeed        (int) — 내 보드는 매 판 시작 시 생성한 시드, 재생 보드는 해당 기록의 시드
│
└─ List<BlockData>
    ├─ blockId         (string) — 블럭 식별자 (예: "100-1")
    ├─ inputType       (List<string>) — 조작 방법 문자열 목록 (예: ["Swap","Touch"]) → InputType 플래그로 변환
    ├─ destroyType     (int) — 파괴 방식
    ├─ life            (int) — 내구도
    └─ gimmickIds      (List<string>) — 부착할 기믹 id 목록 (예: ["Bomb"]). 없거나 비어있으면 기믹 없음
```

[규칙과 스테이지 데이터](RULES-AND-STAGES.md)에서 상세 내용을 확인한다.

## ReplayData JSON 구조
서버는 검증을 마친 60초 대전 기록을 퍼즐별로 한 개씩 보관한다. `TryLoadLatest`는 [매칭 응답](../../Server/JSON-API.md#리플레이와-이력)을 서버 순서대로 읽는다. 연습 상대는 개인 기록에 저장하지 않는다.

서버에 진행도가 없을 때만 `TryReadLegacy`가 기존 `replay_*.json`에서 퍼즐별 최신 완주 기록을 읽는다. 에디터에서는 `Assets/05_Table/Replay/`, 빌드는 `Application.persistentDataPath/Replay/`를 사용한다. 원본은 보존한다.

대전 완주 시 `PuzzleGameController.SaveReplay`는 `puzzleType`, `stageJson`, 피벗 설정, 실제 보드의 `_board.Random.Seed`, 입력 순서와 종료 결과를 `ServerProgress.Send("finish")`에 전달한다. 스테이지의 신규 기록 저장은 보류한다. 아래는 기록 형식을 보여주는 필드 발췌다.

```json
{
    "formatVersion": 1,
    "comboRuleVersion": 1,
    "numericRuleVersion": 3,
    "restoresBlockedLinks": true,
    "mode": 1,
    "puzzleType": 2,
    "timeLimit": 60,
    "frameCount": 3000,
    "ScoutStepFrames": 50,
    "ScoutHealth": 40, "ScoutAttack": 3, "GhostAttack": 3,
    "GhostSeconds": 5, "RangedDamagePercent": 200, "defenseRuleVersion": 6, "Penalty": {"BonusSeconds":5,"MaxBonusDamage":2}, "CardPivot": { "Archer": {"Effect":1,"Percent":20}, "Wall": {"Effect":2,"Percent":20}, "Trap": {"Effect":3,"Percent":20} },
    "recordId": "5f0c…", "opponentRecordId": "a91e…", "opponentInputHash": "9b2d…",
    "hasDefenseResult": true,
    "playerFieldResult": { "Spawned": 41, "Defeated": 33, "Survivors": 8, "Checksum": 1180591620717411303 },
    "finalScore": 30,
    "ruleAddress": "LinkMatchRule",
    "stageAddress": "Stage",
    "randomSeed": 2095364872,
    "inputs": [
        { "frame": 67, "sequence": 0, "position": { "X": 3, "Y": 6 } },
        { "frame": 90, "sequence": 1, "position": { "X": 3, "Y": 5 } }
    ],
    "inputEnds": [
        { "frame": 115, "sequence": 2 },
        { "frame": 240, "sequence": 3 }
    ],
    "recordedAt": "2026-04-01T20:37:34+09:00"
}
```

| 필드 | 타입 | 설명 |
|------|------|------|
| `formatVersion` | int | 현재 1. 없으면 이전 형식 0으로 읽음 |
| `restoresBlockedLinks` | bool | 새 링크 기록은 막힌 경로를 복구한다. 필드가 없는 링크 기록은 기존 배치로 재생하며 현재 링크 대전 상대에서 제외한다. |
| `comboRuleVersion` | int | 현재 1은 유저 조작 성공만 콤보로 계산. 없는 기존 기록의 0은 당시 자동 매칭/파괴 포함 규칙을 복원 |
| `mode` | GameMode | Stage(0), Battle(1). 신규 저장은 Battle만 지원 |
| `puzzleType` | PuzzleType | 3매치(1), 링크(2), 탭 매치(3). 이 필드가 없는 구형 기록은 규칙 주소로 퍼즐 종류를 확인 |
| `timeLimit` | float | 기록 당시 제한 시간(초). 유한·음이 아닌 값이며 정수 틱 범위 이내 |
| `numericRuleVersion` | int | 3부터 초기 보충을 앞당기고 첫 자동 연쇄의 점수·피벗을 제외한다. 2부터 세 퍼즐 모두 대전 마지막 틱까지 득점. 1은 시간 오차 보정·정수 점수, 0은 이전 실수 계산. 버전 0·1은 당시의 마지막 틱 판정을 복원 |
| `frameCount` | ulong | 기록에서 실제로 완료한 총 논리 틱 수 |
| `ScoutStepFrames`, `ScoutHealth` | int | 양쪽 정찰병이 한 칸 걷는 논리 틱 수와 시작 체력. 모든 경기가 대전 점수 규칙 XML의 `Scout` 값(현재 50틱, 체력 40)을 `BattleDefenseRules`로 받아 쓰고 그 값을 그대로 남긴다. 서버는 자기 데이터의 값과 같은 기록만 받는다. 구형 기록은 0일 수 있으며 음수인 배틀 기록은 배제한다. |
| `defenseRuleVersion` | int | 소환 공식·틱 내 처리 순서·표적 규칙 등 판정 코드의 버전. 현재 6은 마지막 틱 피벗을 반영하며, 5는 기록된 전장 타임라인으로 재생한다. 봉쇄 가중 주기·상한 `Penalty`, 역할별 유형·효과율 `CardPivot`과 봉쇄 규칙 `ScoutAttack`, `GhostAttack`, `GhostSeconds`, `RangedDamagePercent`를 저장해 `BattleDefenseRules.Matches`로 대조한다. 저장 경기 재생용 `ForReplay`는 버전 4 이하에서 추가 피해 없이, 버전 3에서 카드 피벗 없이, 버전 2에서 봉쇄 공격과 유령도 없이 재생한다. 전투 결과를 남기지 않던 구형 기록은 0이다. |
| `recordId` | string | 저장할 때 발급하는 기록 식별값. 구형 기록에는 없다. |
| `opponentRecordId`, `opponentInputHash` | string | 대전한 상대 기록의 식별값과 `ComputeInputHash` 값. 해시는 상대의 시드·입력·규칙·방어선으로 계산하므로 다른 기록으로 바꿔치기하면 달라진다. 이전 단독 경기 기록은 비어 있다. |
| `hasDefenseResult`, `playerFieldResult`, `opponentFieldResult` | bool, BattleDefenseResult | 양쪽 방어선으로 전투한 경기의 전장별 소환·처치·생존 수와, 모든 소환·이동·피격을 발생 순서대로 접은 `Checksum`. 서버가 재계산한 값과 모두 같아야 한다. `playerFieldSummons`, `opponentFieldSummons`(BattleSummonTimeline)는 전장별로 소환이 있던 틱과 수(`entries`의 `frame`, `count`)와 방어하는 쪽의 피벗이 켜지고 꺼진 틱 목록(`pivotFrames`)을 담는다. 방어 리플레이는 퍼즐 없이 방어선과 이 기록만으로 재생한다. |
| `finalScore` | int | 재생 결과와 비교할 최종 점수. 새 규칙은 int.MaxValue에서 포화 |
| `ruleFingerprint` | string | 규칙·맵 JSON의 BOM과 줄바꿈을 정규화한 [공용 SHA-256 지문](../Assets/02_Scripts/Manager/GameDataVersion.cs). 구형 기록은 서버가 재생에 성공하면 새 지문을 붙인다. |
| `playerDefense`, `opponentDefense` | BattleDefenseSnapshot | 각자의 전장 열·행 수(버전 1·2는 20×10, 버전 3부터 설정 가능), 입·출구, 경로 길이(봉쇄 −1), 배치 카드·능력치·사거리와 트랩 정지·재충전 시간을 저장한다. 버전 8부터 `IsRanged`로 봉쇄 공격의 배율 적용 대상을 구분한다. 버전 7 이하의 배치를 새 상대 전장으로 쓰면 원거리 배율 없이 기본 피해를 적용하고 트랩 외의 카드는 원거리 구분 정보가 없어 Wall 피벗을 적용한다. 버전 7부터 `SpawnZoneColumns`와 `ExitZoneColumns`로 양쪽 전용 구역의 열 수를 저장한다. 버전 6은 양쪽 각 세 열, 버전 5 이하는 단일 출구로 재생한다. 버전 5부터 `Trait`를 배치 비교와 해시에 포함하고 이전 기록은 특성 없이 재생한다. 버전 4부터 `Effect`와 `EffectValue`로 종류와 감속 걸음·젖음 시간을 구분한다. 이전 트랩은 마비로 읽는다. 트랩 잔여 재충전은 구형 기록 복원용이며 새 배치는 0(충전 완료)으로 기록한다. 버전 3은 카드별 공격 셀 모양 `AttackShape`와 `ReachLeft`·`ReachRight`·`ReachUp`·`ReachDown`을 기록하고 `Range`에는 가장 멀리 닿는 칸 수를 남긴다. 버전 2 이하는 `Range` 반경의 마름모로 읽는다. 버전 2부터 카드별 `AttackIntervalFrames`에 공격 주기(0이면 공격 없음)를 기록한다. 버전 1에서는 사거리 2 이상인 기존 원거리 카드의 50틱 주기를 복원한다. 구형 기록에는 상대 배치가 없을 수 있다. |
| `pivotSettings` | PivotSettings | 대전 시작 당시 피벗 설정 복사본. 없는 기존 기록은 기본값 사용 |
| `ruleAddress` | string | 규칙 JSON의 Addressable 에셋 주소 |
| `stageAddress` | string | 원본 스테이지 주소 또는 편집기 스테이지 키 |
| `stageJson` | string | 기록 당시 `StageData` JSON. 재생 시 우선 사용하고, 없는 기록은 `stageAddress`에서 로드 |
| `randomSeed`, `randomVersion` | int | 게임에 사용된 난수 시드와 난수열 버전. 현재 1은 `PuzzleRandom`의 정수 난수열이고, 필드가 없는 구형 기록의 0은 `System.Random` 난수열로 재생한다. |
| `inputs` | List | 유저 입력 기록 (프레임 + 그리드 좌표) |
| `inputEnds` | List | 유저 입력 종료 기록 (프레임) |
| `recordedAt` | string | 기록 일시 (ISO 8601) |

### 리플레이 입력 순서

서버 기록은 현재 대전 상대 선정과 재생 검증에 사용한다. [시즌 대전 이력](LOBBY-TABS.md#시즌-대전-이력)은 상대별 기록을 대상으로 하며, 퍼즐별 최근 기록을 목록으로 노출하지 않는다.

- 새 `InputRecord`와 `InputEndRecord`는 공통 증가 순서인 `ulong sequence`를 저장한다. 같은 고정 틱 안에서 좌표 입력과 손 떼기 이벤트가 섞여도 원래 순서로 복원한다.
- 기록 프레임은 입력 판정을 실행한 고정 틱이며 0부터 시작한다. 이전 형식의 기록은 읽을 수 있지만 이전 가변 프레임 게임 결과의 완전한 재현은 보장하지 않는다.

### 목표 종류와 셀 속성
- 목표는 `Score`(0), `CollectBlock`(1)을 지원한다. 그 외 목표 값은 달성으로 판정하지 않는다.
- 맵의 비활성 영역은 `CellType.Close`(0), 로직상 잠긴 셀은 `CellType.Lock`(2)이다. 셀 속성과 목표 종류는 별개의 데이터다.

### 대전 기록 호환성

- `ReplayStorage.TryLoadLatest()`는 저장 형식, 모드, 시간, 알려진 계산 버전을 검사한다. `IsCompleteBattleRecord()`는 대전 모드와 종료 틱의 일치, 입력 프레임의 범위·정렬, 스냅샷이 있는 경우 피벗 설정의 유효성을 검사한다. 퍼즐 재생기는 현재 60초/3,000틱과 구형 90초/4,500틱을 모두 읽는다. 새 대전과 상대 선정은 60초 완주 기록 중 규칙이 호환되는 것만 허용한다.
- `ReplayRunner.BuildSpec()`은 기록의 판정 버전으로 `UseLegacyAutomaticCombos`, `UseLegacyNumericRules`, `UseLegacyFinalTickScoring`, `UseLegacyOpening`, `UseLegacyLinkLayout`을 설정한다. 현재 저장 형식의 재생은 `UseRecordedBattleDuration`으로 기록 당시 제한 시간을 복원한다.
- `HasCompatibleBattleRules`는 현재 대전 시간·콤보 규칙·피벗 설정과 일치하는 완주 기록에서 수치 버전 3과 득점 규칙이 같은 기록을 허용한다. 3매치는 버전 3, 링크는 2·3, 탭 매치는 1~3이 대상이다. 이전 3매치 기록은 재생 시 초기 자동 득점과 충전을 복원한다. 링크 대전은 막힌 보드 복구 플래그도 검사한다. 이 조건을 쓰는 상대 선택과 승패 판정은 [인게임 사양](INGAME-BATTLE.md#현재-승패와-기록)을 따른다.
- 대전은 선택한 기록의 스테이지를 공유한다. 내 보드는 재도전을 포함해 매 판 새 시드로, 상대 보드는 기록에 저장된 시드로 시작한다. 맵 사본이 없는 구형 기록은 주소의 현행 맵을 두 보드에 함께 쓴다. 규칙 해시가 없는 구형 기록은 당시 콘텐츠와의 일치를 보장할 수 없다. `ReplayController`는 재생한 종료 틱과 점수를 기록값과 대조한다.
