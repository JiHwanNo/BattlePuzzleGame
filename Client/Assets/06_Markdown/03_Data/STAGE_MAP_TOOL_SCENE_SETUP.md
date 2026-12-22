# 스테이지 맵 툴 — Unity 에디터 수기 배선 가이드

[맵 툴](STAGE_MAP_TOOL.md)의 기존 연결과 추가 작업을 구분한다. 그리드와 인스펙터는 현재 씬을 복구하거나 참조를 교체할 때 이 순서로 확인한다.

- 대상 씬: `Assets/01_Scenes/ToolScene.unity` (에디터 전용, `SceneEnum` 미등록)
- 관련 아키텍처: `STAGE_MAP_TOOL_ARCH.md`
- 진행 메모: `STAGE_MAP_TOOL.md`

---

## 1단계. 그리드 뷰 배선 (✅ 완료 — `Assets/01_Scenes/ToolPrefab/MapCell.prefab`)

> 완료 결과: 셀 프리팹 `MapCell`(Image+Button+`StageMapCellView`+`Label`(`+`,44pt)+`Selection`(노랑 하이라이트)), `Canvas/CellRoot`+`BoardBackground`(어두운 판), `StageMapToolRoot/BoardView`(`StageMapBoardView`, `_cellPrefab`/`_cellRoot`/`_cellSize=64`/`_cellSpacing=6`), 컨트롤러 `_boardView` 연결. 아래는 절차 기록.

### 1-1. 셀 프리팹 제작
1. `StageMapCellView` 한 칸을 표현할 프리팹을 만든다. 권장 크기 **64×64**, 앵커/피벗 **좌하단 (0, 0)**.
2. 자식 구성:
   - `Image` (배경 틴트용)
   - `Button` (클릭 수신)
   - (선택) `TMP_Text` (블럭ID/좌표 라벨)
3. 프리팹 루트에 `StageMapCellView` 컴포넌트 부착 후 인스펙터 연결:

| 필드 | 연결 대상 |
|------|-----------|
| `_background` | 배경 `Image` |
| `_button` | `Button` |
| `_label` | `TMP_Text` (없으면 비워도 됨) |

### 1-2. 셀 루트 배치
- 보드 영역에 빈 `RectTransform`(예: `CellRoot`)을 추가한다.
- 앵커/피벗 **좌하단**. 셀들은 이 오브젝트 자식으로 좌하단 원점 기준 배치된다.

### 1-3. 보드 뷰 부착
- 빈 오브젝트에 `StageMapBoardView` 컴포넌트 부착 후 연결:

| 필드 | 연결 대상 |
|------|-----------|
| `_cellPrefab` | 1-1에서 만든 셀 프리팹 |
| `_cellRoot` | 1-2의 `CellRoot` |
| `_cellSize` | 셀 픽셀 크기(기본 64) |

### 1-4. 컨트롤러 연결
- `StageMapToolController`의 `_boardView`(BOARD COMPONENT 헤더)에 1-3 보드 뷰를 연결한다.

### 1단계 검증 (완료)
> 플레이 시 **9×9 빈 격자**(전부 `+`)가 그려지고, `+` 클릭 시 그 칸이 셀(Normal=흰색)로 생성되며, 생성된 셀 클릭 시 노랑 하이라이트가 표시되면 OK.
> 퍼즐타입 `Link` 선택 시 보드가 헥사(짝수 열 반 칸 아래)로 배치되면 헥사 경로 확인.
> (검증은 부트스트랩이 SharedScene으로 전환되므로 `execute_code`로 보드 빌드를 직접 실행해 확인함.)

---

## 2단계. 인스펙터 패널 배선

[ToolScene](../../01_Scenes/ToolScene.unity)의 [StageMapToolController](../../02_Scripts/StageMapTool/Runtime/StageMapToolController.cs)를 선택한다. 아래 참조는 현재 씬에 연결돼 있다. 씬을 복구하거나 프리팹을 교체한 경우 확인한다.

| 참조 | 동작 |
|---|---|
| `_puzzleTypeButtonGroup`, `_editModeButtonGroup` | `OnClickPuzzleType`과 `OnClickEditMode`로 모드와 편집 대상을 선택한다. |
| `_cellEditPanel`, `_blockEditPanel`, `_tileEditPanel` | 선택한 셀과 편집 모드에 따라 패널을 표시한다. 타일의 `panel_id` 편집은 후속 작업이다. |
| `_cellTypeButtonGroup` | `OnClickCellType`으로 Normal·Lock·Generator를 바꾼다. `OnClickDeleteCell`은 셀을 지워 빈칸으로 돌린다. |
| `_blockButtonPrefab`, `_blockPaletteContent` | `BuildBlockPalette`가 규칙의 블럭별 버튼을 만들고 `OnClickBlock`에 ID를 전달한다. |

## 3단계. 저장과 테스트 플레이

- **현재 연결**　`_stageIdLabel`과 `_statusText`에 파일 번호와 상태를 표시한다. `OnClickSave`, `OnClickLoad`, `OnClickTestPlay` 콜백이 씬에 있다.
- **추가 연결 필요**　`OnClickStageIdPrev`와 `OnClickStageIdNext`는 컨트롤러에 선언돼 있지만 현재 씬과 프리팹에 해당 버튼 연결이 없다.
- **생성기 제한**　생성 목록을 직접 편집하는 UI가 없다. `generator_block_ids`가 비어 있는 생성기는 검증에서 거부된다.

### 확인 순서

1. 빈 격자에 셀을 만들고 블럭을 바꾼다. 삭제하면 다시 `+`가 보인다.
2. 저장 후 불러와 외곽 빈칸이 제거되고 내부 빈칸이 유지되는지 확인한다. 링크 모드는 열의 홀짝에 따른 이웃 관계도 비교한다.
3. 다시 한 칸을 바꾸고 저장하지 않은 채 테스트한다. 게임 화면에 편집 중인 배치가 나타나고 기존 저장 파일은 유지돼야 한다. [호출 경로](STAGE_MAP_TOOL_ARCH.md#6-저장과-테스트-플레이)
