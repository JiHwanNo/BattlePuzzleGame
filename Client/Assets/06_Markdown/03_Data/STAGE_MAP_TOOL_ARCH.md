# 스테이지 맵 툴 아키텍처

[ToolScene](../../01_Scenes/ToolScene.unity)에서 [편집 상태와 저장소](DATA_STAGE.md)를 거쳐 [스테이지를 실행](STAGE_MAP_TOOL.md)하는 흐름을 정리한다.

---

## 1. 목적과 범위

- 모드별 스테이지 JSON(`Resources/Stage/{모드}/Stage_NNN.json`)을 시각적으로 편집·검증·저장하는 **에디터 전용 도구**.
- 런타임 게임 빌드에 포함되지 않는다. `ToolScene`은 `SceneEnum`에 등록하지 않는다.
- 인게임 보드/뷰와 **로직을 공유하지 않는다**. 편집 전용 경량 그리드 뷰를 별도로 둔다(게임 로직 결합 회피).

### 편집 모델 (선택 + 인스펙터)
- 맵 미로드 시 **모든 칸이 빈 `+`**(최대 9×9). `+` 클릭 → 셀 생성(`Normal`). 생성된 셀 클릭 → 선택(하이라이트) → **인스펙터로 편집**(블럭/판넬/셀 상태변화/삭제→`+`).
- 빈 칸은 편집할 때 `+`로 표시한다. 저장할 때는 배치한 셀의 범위로 맵을 자르고 그 안의 빈 칸을 `CellType.Close`로 채운다. 육각 맵의 가로 이동량은 짝수로 맞춰 열의 이웃 관계를 보존한다. [StageMapNormalizer](../../02_Scripts/StageMapTool/Core/StageMapNormalizer.cs)
- **보드 모양**: `PuzzleType.Link`면 헥사(Even-Q Flat-Top), 그 외 사각. 짝수 열 반 칸 아래(인게임 `PuzzleBoardView` 규칙).

---

## 2. 레이어 구조

```
ToolScene (에디터 전용 씬)
└─ StageMapToolController : MonoBehaviour          [Runtime]  UI 입력 → 상태/뷰 오케스트레이션
   ├─ StageMapBoardView : MonoBehaviour            [Runtime]  StageData를 그리드로 렌더, 셀 클릭 발화
   │   └─ StageMapCellView : MonoBehaviour         [Runtime]  단일 셀 시각(타입/블럭/패널) + 클릭(x,y)
   ├─ StageMapToolState                            [Core]     편집 상태 모델 (PuzzleType/StageId/Rule/StageData/Brush)
   ├─ StageMapCellBrush                            [Core]     칠할 값 (cellType/blockId/panelId/generatorIds)
   ├─ StageMapJsonRepository                       [Core]     StageData JSON Load/Save (UnityEditor 의존)
   ├─ StageMapNormalizer                           [Core]     저장 직전 내용 기준 정규화(trim)
   ├─ StageMapValidator → StageMapValidationResult [Core]     저장 전 정합성 검증
   └─ StageMapRuleProvider                         [Core]     RuleAddress로 현재 규칙 BlockData 목록 로드
```

| 레이어 | 책임 | 비고 |
|--------|------|------|
| Scene | UI 하이어라키, 패널/버튼 배치 | `Assets/01_Scenes/ToolScene.unity` |
| Runtime (MonoBehaviour) | 입력 수신, 뷰 렌더, 상태/IO 호출 조율 | Controller + 신규 View 2종 |
| Core | 편집 상태·브러시·JSON IO·검증·규칙 로드 | 순수 C# 우선, IO/Provider는 Unity 의존 허용 |

**Core 순수성 규약**: 에디터 전용 도구이므로 인게임 Model의 `UnityEngine` 금지 규칙은 적용하지 않는다. 단 `StageMapToolState`/`StageMapValidator`/`StageMapCellBrush`는 테스트 가능성을 위해 `UnityEngine` 의존 없이 유지하고, Unity 의존(파일 IO·Addressable·`AssetDatabase`)은 `StageMapJsonRepository`/`StageMapRuleProvider`에 격리한다.

---

## 3. 데이터 흐름

```
[로드]   퍼즐타입/StageId 선택
  → StageMapRuleProvider.LoadBlocks(ruleAddress)        → List<BlockData> (블럭 팔레트·검증 공용)
  → StageMapJsonRepository.LoadOrCreate(type, id) → StageData
  → state.SetStage(stageData) → boardView.Build(stageData, hexLayout)

[편집]   빈 칸(+) 클릭 → state.CreateCell(x,y) (Normal 생성)
  → 생성된 셀 클릭 → boardView.Select(x,y) → 인스펙터 노출
  → 인스펙터 값 변경(state.SetCellType / state.SetBlockId) / 삭제(state.RemoveCell) → boardView.RefreshCell(x,y)

[저장]   저장 버튼
  → normalizer.TryNormalize(stageData) → normalized (내용 bbox로 trim, 내부 빈칸 Close)
  → validator.Validate(normalized, stageId, ruleBlocks) → result
  → result.IsValid() ? repository.SaveToResources(type, id, normalized) : 오류 표시(콘솔+상태 라벨)
```

핵심 불변식: **뷰는 상태를 그리기만 하고, 편집은 항상 `State`(`CreateCell`/`SetCellType`/`SetBlockId`/`RemoveCell`)를 거친다.** 뷰가 `CellData`를 직접 수정하지 않는다.
정규화는 **원본 편집 데이터를 변경하지 않고 새 데이터를 반환**하므로, 저장 후에도 기획자는 원래 찍은 좌표 그대로 계속 편집한다.

---

## 4. 전용 그리드 뷰

- `StageMapBoardView`
  - `Build(StageData, hexLayout)`: 기존 셀 뷰 제거 후 `stage_width × stage_height` **전체 격자(빈 칸 포함)**를 `StageMapCellView`로 생성·배치.
  - `RefreshCell(x, y)`: 한 셀만 선택 상태 반영해 다시 그림.
  - `Select(x,y)`/`ClearSelection()`: 선택 셀 하이라이트 관리(이전 선택 해제).
  - `event Action<int,int> OnCellClicked`: 셀 클릭을 Controller로 전달.
  - 좌표는 인게임 `GetLocalPos`를 쓰지 않고 툴 자체 규칙(좌하단 원점, `_cellSize`+`_cellSpacing` 스텝). 헥사면 짝수 열 반 칸 아래.
- `StageMapCellView` — **3-state**
  - `+`(빈 칸, `cell==null` 또는 `Close`): 어두운 타일 + 밝은 `+` 라벨(클릭 affordance).
  - 생성됨: 셀 타입(Normal/Lock/Generator) 틴트 + 블럭ID 라벨.
  - 선택: `_selectionOutline` 하이라이트 ON.
  - `Bind(x,y,cell,onClicked)` / `Refresh(cell,selected)`. 클릭 시 자신의 `(x,y)`로 발화.
- Controller가 `OnCellClicked` 구독 → 빈 칸이면 `state.CreateCell` → `RefreshCell`, 그 후 `boardView.Select`.

---

## 5. 규칙과 팔레트

- `StageMapRuleProvider.LoadBlocks(ruleAddress)` → 현재 규칙의 `List<BlockData>` 반환.
- 사용처: ① 블럭 편집 팔레트(선택 가능한 blockId 목록) ② `StageMapValidator`의 `ruleBlocks` 인자.
- [StageMapRuleProvider](../../02_Scripts/StageMapTool/Core/StageMapRuleProvider.cs)가 `AssetManager.Instance.LoadAsset<TextAsset>(ruleAddress)`로 읽는다. 블럭 팔레트와 저장·테스트 검증이 같은 규칙을 사용한다.

## 6. 저장과 테스트 플레이

[컨트롤러](../../02_Scripts/StageMapTool/Runtime/StageMapToolController.cs)의 `TryNormalizeAndValidate`는 저장과 실행에서 공통으로 호출된다. 오류가 있으면 두 동작 모두 멈추고 경고는 콘솔에 남긴다.

| 버튼 | 검증 후 동작 |
|---|---|
| 저장 | `OnClickSave`가 `SaveToResources`로 선택한 모드와 파일 번호에 정규화된 JSON을 쓴다. |
| 테스트 플레이 | `OnClickTestPlay`가 저장하지 않은 데이터도 `MakeGameSpecFromData`로 주입한다. 상대 기록을 비우고 `GameScene`으로 이동한다. |
| 불러오기 | `OnClickLoad`가 현재 모드와 번호로 로드한다. 선택을 해제하고 스테이지 번호를 현재 슬롯에 맞춘 뒤 보드를 다시 만든다. |

[씬 연결 상태](STAGE_MAP_TOOL_SCENE_SETUP.md) · [편집 절차](STAGE_MAP_TOOL.md)

## 7. 확장 지점

- 새 셀 타입: `CellType` enum + 셀 상태 버튼 + `StageMapCellView` 시각 + `Validator` 규칙.
- 새 검증 규칙: `StageMapValidator`에 `AddError`/`AddWarning` 추가(경고는 저장 비차단).
- 저장 대상 추가: `StageMapJsonRepository`에 경로 메서드 추가(현재 Resources/다운로드 2종).
