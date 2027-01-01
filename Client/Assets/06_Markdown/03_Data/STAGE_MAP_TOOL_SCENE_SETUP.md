# 스테이지 맵 툴 — Unity 에디터 수기 배선 가이드

[맵 툴](STAGE_MAP_TOOL.md)의 기존 연결과 추가 작업을 구분한다. 그리드와 인스펙터는 현재 씬을 복구하거나 참조를 교체할 때 이 순서로 확인한다.

대상 씬은 [ToolScene](../../01_Scenes/ToolScene.unity)(에디터 전용, 플레이어 빌드 목록에서 제외)이다. [구조와 데이터 흐름](STAGE_MAP_TOOL_ARCH.md)

퍼즐 종류·편집 모드·셀 종류의 [UIButtonGroup](../../02_Scripts/UI/UIButtonGroup.cs)은 `_normalSprite`에 공용 크림색, `_selectedSprite`에 공용 노란색을 연결한다. 불러오기는 크림색, 저장과 테스트 시작은 노란색, 셀 삭제는 흰 글자의 빨간색이다. [공용 버튼](../../../docs/ART-STYLE.md#버튼과-닫기-아이콘)의 이미지는 `Sliced`로 두고 `Pixels Per Unit Multiplier`를 `1.8`로 설정한다. 게임 시작 시 폰트를 준비하는 과정을 거치지 않으므로 에디터 전용 씬의 한글 버튼은 [한글 폰트](../../04_Resources/Font/font_Ko.asset)와 해당 기본 머티리얼을 직접 연결한다.

---

## 1단계. 그리드 뷰 배선

현재 씬에 연결돼 있다. 씬을 복구하거나 프리팹을 교체할 때 확인한다.

| 대상 | 연결 |
|---|---|
| [MapCell 프리팹](../../01_Scenes/ToolPrefab/MapCell.prefab) | 64×64, 앵커/피벗 좌하단. 루트 `StageMapCellView`의 `_background`(`CellImage`), `_label`, `_selectionOutline`(`SelectionImage`), `_blockIcon`을 연결한다. 클릭은 `CellImage`의 `UIButton`이 `OnCellClicked`로 전달한다. [계층](../00_Guide/PREFAB_STRUCTURE.md#5-예시--mapcell) |
| `Canvas/CellRoot` | 자식 `BoardBackground`(어두운 판)와 `CellContainer`(셀의 부모)를 형제로 둔다. 맞춤 스케일은 `CellContainer`에만 적용된다. |
| `StageMapToolRoot/BoardView` | `StageMapBoardView`의 `_cellPrefab`, `_cellRoot`(`CellContainer`), `_fitTarget`(`BoardBackground`), `_fitPadding`(0.92), `_cellSize`(64), `_cellSpacing`(6) |
| `StageMapToolController` | `_boardView`에 위 보드 뷰 |

**확인**　플레이하면 9×9 빈 격자(전부 `+`)가 그려진다. `+`를 누르면 Normal(흰색) 셀이 생기고, 생성된 셀을 누르면 노랑 하이라이트가 표시된다. `Link`를 고르면 짝수 열이 반 칸 아래로 내려간 헥사 배치가 된다.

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
