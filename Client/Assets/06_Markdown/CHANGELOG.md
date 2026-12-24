# PuzleBattleGame 변경 이력 (Changelog)

[프로젝트 변경 이력](../../docs/CHANGELOG.md)에 없는 2026-04 ~ 06의 Unity 작업 기록이다. 2026-11 이후 변경, 2026-04-13 안전성 수정과 그 이전 요약은 프로젝트 변경 이력에만 둔다. 현재 구조는 [기술 문서 목록](README.md)에서 확인한다.

---

## 2026-06-26 ~ 06-30 — 기믹 3종·폭탄 전용 장애물 규약 추가와 효과 동사 재설계 (현재 코드에 없음)

- 06-26에 라인·무지개 폭탄과 과자 장애물 기믹을 추가했고, 06-30에 기믹 클래스를 `damagedBy`·`effects` 데이터와 `Module/Effect/`의 효과 동사로 바꿨다.
- 두 변경 모두 현재 코드에 남아 있지 않다. 지금은 `GimmickType.Bomb`과 `GimmickFactory`·`GimmickBase`·`BombGimmick`·`GimmickUtil`만 있다. 현재 구조는 [블럭 기믹 확장 지침](02_Ingame/INGAME_GIMMICK.md), 06-30 구현은 커밋 `dc538f6`, 06-26 상세는 `0520366`의 이 파일에서 확인한다.

---

## 2026-06-18 — Resources 폴더 구조 타입별 정리 (Prefab/Texture/Animation)

### 폴더 구조
- `Assets/Resources/`를 에셋 타입별로 정리: `Prefab/`, `Texture/`, `Animation/`(+기존 `Font/`, `Stage/`).
- 모든 프리팹을 `Resources/Prefab/`로 통일하고 `Assets/03_Prefab/` 폴더 제거(`CellMaker`, `Button` 포함, GUID 보존 이동).
- **非Addressable 텍스처**(UI `button_Image`/`panel_Image` 스프라이트, `Tool/DarkPlus`)를 `04_Resources/` → `Resources/Texture/`로 이동. 모두 GUID 참조라 코드 변경 없음.
- Addressable 텍스처(Block_100-*, hexagonCell, squareCell)는 `04_Resources/Ingame/`에 유지.

> 규칙: Addressable 미등록 + 빌드 포함 텍스처는 `Resources/Texture/`, Addressable 소스는 `04_Resources/`.

---

## 2026-06-18 — 프리팹 로드 방식 Addressables → Resources 전환

### AssetManager
- 프리팹 전용 Resources API 추가: `LoadResource<T>`, `LoadGameObjectFromResources`, `LoadGameObjectFromResourcesAsync`(`Resources.LoadAsync` 기반), `_resourcePacket` 캐시.
- 데이터 에셋(스프라이트·TextAsset)은 기존 Addressables 경로 유지. 기존 `LoadGameObject(Async)`(Addressable)는 범용 유틸로 보존(현재 미사용).

### 에셋 이동
- `CellPrefab`/`BlockPrefab`/`PopupReady` 프리팹을 `Assets/Resources/Prefab/` 하위로 이동(GUID 보존), 해당 Addressable 그룹 엔트리 제거(중복 등록 방지).

### 호출부
- `PuzzleBoardView`: 셀/블럭 프리팹을 `LoadResource<GameObject>`로 로드(`Prefab/Puzzle/...`).
- `PopupController`: 팝업을 `LoadGameObjectFromResourcesAsync`로 로드(`Prefab/UI/Popup/{팝업이름}`).

---

## 2026-04-30 — UI 버튼 및 맵툴 재작업 기반

### UI
- **UIButton**: 클릭 시 DOTween 스케일 피드백 추가.
- **UIButton**: 버튼 이미지 스프라이트 교체용 `SetSprite(Sprite)` 추가.
- **UIButtonGroup**: 인스펙터 캐싱된 버튼 배열에 normal/selected 스프라이트 적용.

### StageMapTool
- **StageMapToolController**: 퍼즐 타입 선택을 `StageMapToolState`와 연결.
- 마지막 퍼즐 타입은 새 맵 데이터가 없을 때만 `PlayerPrefs`에서 복원.
- **StageMapToolController**: 셀/블럭/타일 편집 모드 선택과 하위 패널 전환 추가.
- 기존 Runtime 뷰/입력/패널 스크립트와 `ToolScene` 제거, `Core` 모듈은 유지.
- 다음 작업 메모는 `STAGE_MAP_TOOL.md`에 정리.
