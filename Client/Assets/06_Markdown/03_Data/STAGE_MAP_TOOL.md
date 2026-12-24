# 스테이지 맵 툴 작업 메모

[ToolScene](../../01_Scenes/ToolScene.unity)에서 번호별 퍼즐 스테이지를 편집한다. [구조와 데이터 흐름](STAGE_MAP_TOOL_ARCH.md) · [버튼과 참조](STAGE_MAP_TOOL_SCENE_SETUP.md) · [검증 규칙](DATA_STAGE.md)

## 편집 모델 (선택 + 인스펙터)

1. 맵을 불러오지 않으면 **모든 칸이 빈 `+`** 상태로 시작한다(최대 9×9).
2. `+` 칸을 클릭하면 그 자리에 **셀이 생성**된다(기본 `Normal`).
3. 생성된 셀을 클릭하면 **선택(하이라이트)** 되고, 그 셀을 편집하는 **인스펙터 버튼**(블럭/판넬/셀 상태변화/삭제)이 노출된다. *(Phase 2)*
4. 셀 삭제 시 다시 `+` 빈 칸으로 돌아간다.

### 확정 설계 결정
- **빈 칸 `+` ≡ `CellType.Close`**. 편집 중에는 `StageData.cells`에서 부재(존재=셀)로 다룬다. 로드 시 `Close`/부재는 다시 `+`로 환원.
- **저장 시 "내용 기준 정규화(trim)"** — 실제 찍은 셀들의 **바운딩 박스로 잘라내고 좌표를 (0,0)부터 재매핑**, `stage_width/height`를 내용 크기로 설정, 박스 내부의 빈 칸은 `Close`로 채운다. → 인게임 `PuzzleBoardView`가 `stage_width×stage_height`를 중앙 정렬하므로 **기획자가 격자 어디에 찍든 인게임 출력은 항상 화면 중앙**에 온다(빈 테두리로 인한 쏠림 방지).
- **보드 모양**: `PuzzleType.Link`이면 **헥사(Even-Q Flat-Top)**, 그 외는 **사각**. 헥사는 짝수 열을 반 칸 아래로 배치(인게임 `PuzzleBoardView`와 동일 규칙).
- 기본/최대 신규 맵 크기 **9×9**(유지).
- **툴 격자 중앙정렬**: `StageMapBoardView.GetCellPosition`이 격자를 셀 부모(`CellContainer`) 원점 기준으로 중앙 배치하고 `_fitTarget`(`BoardBackground`) 영역에 맞춰 크기를 조절한다. [씬 배선](STAGE_MAP_TOOL_SCENE_SETUP.md#1단계-그리드-뷰-배선)

---

## 편집과 실행

[StageMapToolController](../../02_Scripts/StageMapTool/Runtime/StageMapToolController.cs)의 `OnClickLoad`는 현재 슬롯을 불러온다. `OnClickSave`와 `OnClickTestPlay`는 정규화한 복사본을 [StageMapValidator](../../02_Scripts/StageMapTool/Core/StageMapValidator.cs)에 전달한다. 오류가 있으면 저장과 실행을 중단하고 상태 라벨과 콘솔에 원인을 표시한다.

| 작업 | 동작과 주의점 |
|---|---|
| 시작·모드 변경 | 빈 격자를 만든다. 저장한 맵을 이어서 편집하려면 불러오기를 누른다. |
| 셀 편집 | 셀 상태를 Normal·Lock·Generator로 바꾸거나 삭제한다. 생성 목록이 빈 Generator는 저장과 테스트에 실패한다. |
| 블럭 편집 | 현재 규칙에 들어 있는 블럭을 선택한다. 팔레트는 `Block_{blockId}` 스프라이트를 사용한다. |
| 저장·불러오기 | 저장은 [Resources의 번호별 경로](DATA_STAGE.md#스테이지-저장소-stagestorage)에 쓴다. 같은 키의 다운로드 파일이 있으면 불러올 때 그 파일이 우선한다. |
| 테스트 플레이 | 검증된 편집 데이터를 메모리로 전달한다. 파일을 저장하지 않아도 게임 씬에서 확인할 수 있다. |

버튼 콜백의 인덱스와 규칙 주소는 [컨트롤러 배선](DATA_STAGE.md#스테이지-맵-툴-stagemaptool), 참조는 [인스펙터 패널 배선](STAGE_MAP_TOOL_SCENE_SETUP.md#2단계-인스펙터-패널-배선)에 있다. 남은 작업은 [스테이지 번호 버튼 연결](STAGE_MAP_TOOL_SCENE_SETUP.md#3단계-저장과-테스트-플레이), 생성 목록과 타일 ID 편집이다.

## 알려진 사항

`StageMapToolState.SetCellType`은 생성기를 일반·잠금으로 바꿀 때 `generator_block_ids`를 비운다. 남기면 일반 셀이 인게임에서 블럭을 생성한다.

**클린업 후보**
- **헥사 오프셋 중복**: `IsHexLayout()`(PuzzleType==Link 하드코딩) + `BoardView.GetCellPosition` Even-Q 수식이 인게임 `PuzzleBoardView`와 복제됨. 인게임 규칙 변경 시 툴 프리뷰가 조용히 어긋날 수 있음 → 공용화 검토.
- **`"Block_"+id` 매직 프리픽스**가 `StageMapCellView`/`StageMapToolController`/`PuzzleBlockView`/`PuzzleBoardView`에 중복 → 공용 상수/헬퍼로 단일화 검토.
- **데드코드**: `StageMapToolState.PaintCell` 등 브러시 적용 경로는 편집 모델 전환 잔재(호출처 없음). 정리 시 `Brush` 플러밍과 함께 검토.

## 격자와 블럭 표시

- 셀 프리팹 `MapCell`: 64×64, 앵커/피벗 좌하단. `CellImage`(배경 `Image` + `Button` + `UIButton`) + `Label`(TMP, `+` 표시, 44pt Bold) + `SelectionImage`(노랑 반투명 하이라이트, 기본 비활성) + `BlockIcon`(블럭 스프라이트, inset 6px, 비율유지, 기본 비활성). [계층 예시](../00_Guide/PREFAB_STRUCTURE.md#5-예시--mapcell)
- **블럭 표시**: 셀에 `block_id`가 있으면 ID 텍스트 대신 **블럭 스프라이트**를 띄운다. 로드는 `AssetManager.Instance.LoadAsset<Sprite>("Block_{block_id}")`(Addressable, 동기). 로드 실패 시 ID 텍스트로 폴백. (블럭 ID 형식 `100-N`: 1빨강/2파랑/3노랑/4초록/5보라)
- 빈 칸 배경 불투명 타일색 + 밝은 `+` 라벨 / 생성 셀은 타입 틴트 + (블럭 있으면) 스프라이트.
- 셀 색: `Normal`=흰색, `Lock`=파랑, `Generator`=녹색, `Close`(빈칸)=어두운 타일.
