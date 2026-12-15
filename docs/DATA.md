# PuzleBattleGame 데이터/설정 참고 문서

이 문서는 카드·소비 비용 XML, 퍼즐 규칙 JSON과 저장 호환성을 다룬다. 플레이 규칙은 [게임 사양서](SPEC.md), 구현 경로는 [구현 현황](IMPLEMENTATION.md)을 참고한다.

## 콘텐츠와 C# 매핑

[전체 작업 지도](MAP.md) · [문서 목록](README.md)

파일 링크는 이 문서 기준 상대 경로이며, 마지막 열의 이름을 파일 안에서 검색하면 구현 위치를 찾을 수 있습니다.

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| [소비 비용표](../Assets/04_Resources/SpendingCosts.xml)와 세션 적용 | [SpendingCosts.cs](../Assets/02_Scripts/Manager/SpendingCosts.cs) · [입장 라이프](../Assets/02_Scripts/Lobby/PlayerLives.cs) | `SpendingCosts.TryParse`, `Apply`, `PlayerLives.TrySpend` |
| [카드 종류·기본 능력치·성장 규칙](../Assets/04_Resources/LobbyUnitCatalog.xml), 보유 카드 복원과 전투 반영 | [LobbyUnit.cs](../Assets/02_Scripts/Lobby/LobbyUnit.cs) · [LobbyDefenseBoard.cs](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) | `Catalog`, `Starters`, `TryGetById`, `ResolveUnit`, `LobbyCard.TotalAttack`, `TryRestoreLayout`, `CaptureDefense` |
| 스테이지 저장 경로와 JSON 조회 | [StageStorage.cs](../Assets/02_Scripts/StageMapTool/StageStorage.cs) | `TryLoadStageJson`, `GetResourceKey`, `GetDownloadedPath` |
| [스테이지 맵 툴](../Assets/06_Markdown/03_Data/STAGE_MAP_TOOL.md) 편집·저장·로드 | [StageMapToolController.cs](../Assets/02_Scripts/StageMapTool/Runtime/StageMapToolController.cs) | `OnClickEditMode`, `OnClickSave`, `OnClickLoad` |
| 맵 편집 상태와 셀 브러시 | [StageMapToolState.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapToolState.cs) · [StageMapCellBrush.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapCellBrush.cs) | `SetBrush`, `PaintCell`, `CopyFrom` |
| 보드 구성·셀 선택·표시 갱신 | [StageMapBoardView.cs](../Assets/02_Scripts/StageMapTool/Runtime/StageMapBoardView.cs) · [StageMapCellView.cs](../Assets/02_Scripts/StageMapTool/Runtime/StageMapCellView.cs) | `Build`, `RefreshCell`, `Bind`, `OnCellClicked` |
| 맵 JSON 저장소와 규칙 블럭 목록 | [StageMapJsonRepository.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapJsonRepository.cs) · [StageMapRuleProvider.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapRuleProvider.cs) | `LoadOrCreate`, `SaveToResources`, `LoadBlocks` |
| 맵 정규화와 저장 검증·오류 수집 | [StageMapNormalizer.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapNormalizer.cs) · [StageMapValidator.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapValidator.cs) · [StageMapValidationResult.cs](../Assets/02_Scripts/StageMapTool/Core/StageMapValidationResult.cs) | `TryNormalize`, `Validate`, `AddError`, `AddWarning` |
| Rule/Stage 로드·사양 병합·대전 상대 전달 | [StageInjection.cs](../Assets/02_Scripts/StageMapTool/StageInjection.cs) | `MakeGameSpec`, `MakeGameSpecFromData`, `TryBuildRuleSpec`, `TryResolveStage`, `SetPreparedBattle`, `TryRequestPaidEntry`, `TryConfirmBattleEntry`, `GetGameSpec`, `SetReplayData` |
| 게임 사양·스테이지·셀 데이터 정의 | [GameSpec.cs](../Assets/02_Scripts/PuzzleCore/Module/GameSpec.cs) | `GameSpec`, `GameSpec.mode`, `GameSpec.pivotSettings`, `UseLegacyAutomaticCombos`, `UseRecordedBattleDuration`, `UseLegacyNumericRules`, `UseLegacyFinalTickScoring`, `ScoresFinalBattleTick`, `UseLegacyLinkLayout`, `BattleFrameCount`, `StageData`, `HasValidCoordinates`, `CellData`, `GetBlock` |
| 규칙·블럭·목표 데이터, enum, 좌표, 입력 기록 | [PuzzleDefine.cs](../Assets/02_Scripts/PuzzleCore/Module/PuzzleDefine.cs) | `GameRuleContainer`, `RuleData`, `BlockData`, `ObjectiveData`, `GridPos`, `InputRecord`, `InputEndRecord` |
| 리플레이 저장 형식과 방어선 호환 | [ReplayData.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayData.cs) | `ReplayData`, `BattleDefenseSnapshot`, `PlacedCard`, `GetAttackIntervalFrames`, `IsCompleteBattleRecord`, `HasCompatibleBattleRules`, `EffectiveScoutHealth`, `puzzleType`, `RecordedPuzzleType`, `pivotSettings`, `comboRuleVersion`, `numericRuleVersion` |
| Rule JSON 및 리플레이에 보관하는 피벗 충전·소모·회복 규칙 | [PivotSettings.cs](../Assets/02_Scripts/Battle/Pivot/PivotSettings.cs) | `Capacity`, `DrainCapacity`, `RefillPercentPerRapidCombo`, `IsValid`, `CopyValidated`, `HasSameRules` |
| 퍼즐별 최신 완주 기록 저장·조회와 구형 파일 이전 | [ReplayStorage.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayStorage.cs) | `Save`, `Load`, `TryLoadLatest`, `MigrateLegacyRecords`, `GetReplayDirectoryPath` |
| 로비 기록 목록과 당시 상대 전장의 재생 | [LobbyNavigation.Replays.cs](../Assets/02_Scripts/Lobby/LobbyNavigation.Replays.cs) · [BattleSummonField.cs](../Assets/02_Scripts/Battle/BattleSummonField.cs) | `OpenBattleHistory`, `BuildHistoryRows`, `HasReplayField`, `PlayHistoryRow`, `ReplayOpponent`, `StopHistoryPlayback` |
| 대전 상대 보드의 원색 영상 합성과 UI 마스킹 | [BattleReplayPreview.cs](../Assets/02_Scripts/Battle/BattleReplayPreview.cs) · [BattleReplayInk.shader](../Assets/04_Resources/Ingame/BattleReplayInk.shader) | `ShowBoard`, Addressables 주소 `BattleReplayInk` |

---

## 데이터 흐름

첫 로비 진입 전 `Main.EnsureLobbyData`가 Addressables 카탈로그의 변경을 확인·적용한 뒤 `AssetManager`를 통해 두 XML의 원문을 읽는다. 두 표의 검증이 끝나야 유저 저장을 열 수 있다. 오류 화면에서 재시도하면 카탈로그부터 다시 조회한다. 현재 프로필은 로컬 번들을 사용한다. 앱을 다시 배포하지 않고 값을 바꾸려면 원격 카탈로그와 데이터 번들의 배포 주소를 설정하고 해당 콘텐츠를 게시한다. [로딩 사양](GAME-FLOW.md#로딩)

[소비 비용표](../Assets/04_Resources/SpendingCosts.xml)는 카드 뽑기·합성의 골드, 능력치 1회 강화의 모래, 퍼즐 입장의 라이프 수량을 담는다. 각 항목은 양의 정수이고 입장 비용은 최대 라이프 이하다. 유저의 실제 잔액은 거래와 함께 유저 데이터에 기록한다. [재화 사양](ITEMS-AND-CURRENCIES.md)

[카드 XML](../Assets/04_Resources/LobbyUnitCatalog.xml)의 `Cards`에 각 종류의 고정 ID, 표시명, 역할, 초상·프리팹, 기본 공격력·방어력·체력, 사거리와 역할별 시간을 지정한다. 사수의 공격 주기, 트랩의 마비·재충전은 초 단위다. `Starters`는 신규 유저에게 지급할 카드 ID 목록이다. `Draw`는 능력치별 뽑기 보너스의 최댓값, `Grades`는 보너스 합계의 등급 경계, `Growth`는 등급당 분해 보상과 강화 상한이다.

보유 카드와 전용 모래는 고정 ID를 저장한다. 프리팹을 교체하거나 표시 순서를 바꿔도 ID는 유지한다. ID가 없는 옛 저장은 XML의 `legacyKind`로 복원한다. 새 세션에서 보유 장의 뽑기 보너스·강화량에 최신 기본값을 더하고, 이미 기록한 배틀은 당시 방어선 값을 사용한다. 보유한 종류가 XML에서 빠졌으면 로비 복원을 멈추고 기존 저장을 보존한다. [카드 보너스와 등급](LOBBY-CARDS.md#뽑기-보너스와-별-등급)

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
| `ReplayData` | class | O | |

---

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

---

[규칙과 스테이지 데이터](RULES-AND-STAGES.md)에서 상세 내용을 확인한다.

## ReplayData JSON 구조

90초 대전을 완주하면 해당 퍼즐의 고정 파일 한 개를 교체한다. 파일명은 `replay_ThreeMatch.json`, `replay_Link.json`, `replay_TapMatch.json`이다. 에디터에서는 `Assets/05_Table/Replay/`, 빌드에서는 `Application.persistentDataPath/Replay/`에 저장한다.

세션의 첫 로비에서 `MigrateLegacyRecords`가 기존 날짜별 파일을 여러 프레임에 나누어 읽는다. 퍼즐별로 가장 최근의 90초 완주 기록을 고정 파일로 옮기고, 스테이지·미완주·60초·판독 불가 파일은 원래 위치에 보존한다. 기록 시각이 없으면 파일 수정 시각으로 비교한다. 손상된 고정 파일은 교체 시 `.bak~`로 보관하고, 더 새 버전의 파일은 덮어쓰지 않는다. `TryLoadLatest`는 읽을 수 있는 모드의 완주 기록을 최신순으로 반환한다.

대전 완주 시 `PuzzleGameController.SaveReplay`는 `puzzleType`, `stageJson`, 피벗 설정, 실제 보드의 `_board.Random.Seed`, 입력 순서와 종료 결과를 `ReplayStorage.Save`에 전달한다. 스테이지의 신규 기록 저장은 보류한다. 아래는 기록 형식을 보여주는 필드 발췌다.

```json
{
    "formatVersion": 1,
    "comboRuleVersion": 1,
    "numericRuleVersion": 2,
    "restoresBlockedLinks": true,
    "mode": 1,
    "puzzleType": 2,
    "timeLimit": 90,
    "frameCount": 4500,
    "ScoutStepFrames": 50,
    "ScoutHealth": 12,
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
| `numericRuleVersion` | int | 2는 세 퍼즐 모두 대전 마지막 틱까지 득점. 1은 시간 오차 보정·정수 점수, 0은 이전 실수 계산. 버전 0·1은 당시의 마지막 틱 판정을 복원 |
| `frameCount` | ulong | 기록에서 실제로 완료한 총 논리 틱 수 |
| `ScoutStepFrames` | int | 양쪽 전장의 정찰병이 한 칸 걷는 논리 틱 수. 첫 기록은 GameScene의 `PuzzleGameController._scoutStepFrames`를 저장하고 대전·재도전은 상대 기록의 값을 복원한다. 필드가 없거나 0이면 50틱, 음수인 배틀 기록은 배제한다. |
| `ScoutHealth` | int | 양쪽 정찰병의 시작 체력. 첫 기록은 GameScene의 `_scoutHealth`를 사용한다. 이후 경기와 재도전은 상대 기록의 체력을 쓰며 누락·0이면 12로 시작한다. 로비에서 누락·0인 과거 경기를 관람할 때는 당시의 소환·이동만 복원한다. 음수는 거부한다. |
| `finalScore` | int | 재생 결과와 비교할 최종 점수. 새 규칙은 int.MaxValue에서 포화 |
| `ruleFingerprint` | string | 파싱한 Rule 내용의 해시. 값이 있는 기록은 현재 내용과 일치해야 대전 상대로 선택한다. |
| `playerDefense`, `opponentDefense` | BattleDefenseSnapshot | 각자의 20×10 입·출구, 경로 길이(봉쇄 −1), 배치 카드·능력치·사거리와 트랩 마비·재충전·잔여 시간을 저장한다. 버전 2는 카드별 `AttackIntervalFrames`에 사격 주기(0이면 사격 없음)를 기록한다. 버전 1에서는 사거리 2 이상인 기존 원거리 카드의 50틱 주기를 복원한다. 첫 판과 구형 기록에는 상대 배치가 없을 수 있다. |
| `pivotSettings` | PivotSettings | 대전 시작 당시 피벗 설정 복사본. 없는 기존 기록은 기본값 사용 |
| `ruleAddress` | string | 규칙 JSON의 Addressable 에셋 주소 |
| `stageAddress` | string | 원본 스테이지 주소 또는 편집기 스테이지 키 |
| `stageJson` | string | 기록 당시 `StageData` JSON. 재생 시 우선 사용하고, 없는 기록은 `stageAddress`에서 로드 |
| `randomSeed` | int | 게임에 사용된 난수 시드 |
| `inputs` | List | 유저 입력 기록 (프레임 + 그리드 좌표) |
| `inputEnds` | List | 유저 입력 종료 기록 (프레임) |
| `recordedAt` | string | 기록 일시 (ISO 8601) |

### 리플레이 입력 순서

로비의 [대전 리플레이](LOBBY-TABS.md#메인)는 퍼즐별 최신 90초 완주 기록 중 양쪽 배치가 유효하고 규칙과 맵을 복원할 수 있는 판을 표시한다. 저장된 내 퍼즐 입력·시드를 별도 보드에 적용하고 그 보드의 매칭을 같은 틱에 `opponentDefense`로 보낸다. 상대 배치가 없는 첫 판·구형 기록은 목록에서 제외한다. 관람 결과를 새 경기로 저장하지 않는다.

- 새 `InputRecord`와 `InputEndRecord`는 공통 증가 순서인 `ulong sequence`를 저장한다. 같은 고정 틱 안에서 좌표 입력과 손 떼기 이벤트가 섞여도 원래 순서로 복원한다.
- 기록 프레임은 입력 판정을 실행한 고정 틱이며 0부터 시작한다. 이전 형식의 기록은 읽을 수 있지만 이전 가변 프레임 게임 결과의 완전한 재현은 보장하지 않는다.

### 목표 종류와 셀 속성
- 목표는 `Score`(0), `CollectBlock`(1)을 지원한다. 그 외 목표 값은 달성으로 판정하지 않는다.
- 맵의 비활성 영역은 `CellType.Close`(0), 로직상 잠긴 셀은 `CellType.Lock`(2)이다. 셀 속성과 목표 종류는 별개의 데이터다.

### 대전 기록 호환성

- `ReplayStorage.Load()`는 저장 형식, 모드, 시간, 알려진 계산 버전을 검사한다. `IsCompleteBattleRecord()`는 대전 모드와 종료 틱의 일치, 입력 프레임의 범위·정렬, 스냅샷이 있는 경우 피벗 설정의 유효성을 검사한다. 재생기는 구형 60초/3,000틱과 현재 90초/4,500틱을 모두 읽으며, 로비의 저장·조회·이전은 90초 완주만 대상으로 한다.
- `ReplayController.Initialize()`는 기록의 판정 버전으로 `UseLegacyAutomaticCombos`, `UseLegacyNumericRules`, `UseLegacyFinalTickScoring`, `UseLegacyLinkLayout`을 설정한다. 현재 저장 형식의 재생은 `UseRecordedBattleDuration`으로 기록 당시 제한 시간을 복원한다.
- `HasCompatibleBattleRules`는 현재 대전 시간·콤보 규칙·피벗 설정과 일치하는 완주 기록에서 수치 버전 2 또는 버전 1 탭 매치를 허용한다. 버전 1의 3매치·링크와 버전 0은 관람 조건을 충족하면 당시 규칙으로 재생한다. 링크 대전은 막힌 보드 복구 플래그도 검사한다. 이 조건을 쓰는 상대 선택과 승패 판정은 [인게임 사양](INGAME-BATTLE.md#현재-승패와-기록)을 따른다.
- 대전은 선택한 기록의 스테이지를 공유한다. 내 보드는 재도전을 포함해 매 판 새 시드로, 상대와 관람 보드는 각각의 기록 시드로 시작한다. 맵 사본이 없는 구형 기록은 주소의 현행 맵을 두 보드에 함께 쓴다. 규칙 해시가 없는 구형 기록은 당시 콘텐츠와의 일치를 보장할 수 없다. `ReplayController`는 재생한 종료 틱과 점수를 기록값과 대조한다.
