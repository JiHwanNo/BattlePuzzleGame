# PuzleBattleGame 데이터/설정 참고 문서

게임 규칙은 [게임 사양서](../../../docs/SPEC.md)에서, 데이터 정의와 저장 위치는 [데이터 구현 문서](../../../docs/DATA.md)에서 찾는다. 아래는 Unity 프로젝트에서 사용하는 로드 경로다.

## 데이터 흐름

- 첫 로비를 열기 전에 [대전 점수](../../04_Resources/GameData/BattleScoreRules.xml), [로비 전장](../../04_Resources/GameData/LobbyStageRules.xml), [카드 XML](../../04_Resources/GameData/LobbyUnitCatalog.xml)과 [소비 비용 XML](../../04_Resources/GameData/SpendingCosts.xml)을 읽는다. 고정 ID와 종류별 기본 능력치·역할·전투 시간·시작 지급·성장 규칙은 게임 데이터로 관리한다. 보유 장의 뽑기·강화 점수와 잔액은 유저 저장에서 복원한다. [필드와 저장 호환](../../../docs/DATA.md#데이터-흐름)
- [StageInjection](../../02_Scripts/StageMapTool/StageInjection.cs)의 `MakeGameSpec(ruleAddress, stageAddress, mode)`는 규칙과 스테이지 주소를 받아 `GameSpec`을 구성한다. `mode`의 기본값은 Stage이며 대전은 Battle을 지정한다.
- `MakeGameSpec(ruleAddress, puzzleType, stageId)`는 모드와 번호로 `StageStorage`에 스테이지를 요청한다. `MakeGameSpecFromData`는 맵 툴에서 정규화한 편집 데이터를 메모리로 주입한다.
- 성공한 `GameSpec`은 `GetGameSpec()`로 인게임 컨트롤러에 전달한다. 로드 또는 검증 실패 시 반환값과 오류 로그를 확인한다.

## 구조와 절차 찾기

| 찾는 내용 | 문서 |
|---|---|
| `GameSpec`·`ReplayData` 필드, struct와 class 구분 | [GameSpec 구조](../../../docs/DATA.md#gamespec-구조) · [ReplayData JSON 구조](../../../docs/DATA.md#replaydata-json-구조) · [타입별 표](../../../docs/DATA.md#데이터-타입-주의-struct-vs-class) · [기록과 재생 경로](../02_Ingame/INGAME_REPLAY.md) |
| Rule JSON과 `puzzleType`·`inputType`·`gimmickIds` 값 | [Rule JSON 구조](../../../docs/RULES-AND-STAGES.md#rule-json-구조) · [퍼즐 타입](../../../docs/RULES-AND-STAGES.md#puzzletype-값) · [조작 플래그](../../../docs/RULES-AND-STAGES.md#inputtype-값-문자열-목록--inputtype-플래그) · [기믹 연결 방식](../02_Ingame/INGAME_GIMMICK.md) |
| Stage JSON과 `cell_type` 값 | [Stage JSON 구조](../../../docs/RULES-AND-STAGES.md#stage-json-구조) · [셀 타입](../../../docs/RULES-AND-STAGES.md#cell_type-값) |
| 규칙·스테이지·블럭 추가 | [규칙](../../../docs/RULES-AND-STAGES.md#새-규칙-추가-방법) · [스테이지](../../../docs/RULES-AND-STAGES.md#새-스테이지-추가-방법) · [블럭](../../../docs/RULES-AND-STAGES.md#새-블럭-추가-방법) |
| 번호별 스테이지 저장과 맵 툴 | [StageStorage와 편집기 검증 규칙](DATA_STAGE.md) · [맵 툴 작업 메모](STAGE_MAP_TOOL.md) |

대전의 기본 스테이지 주소는 `Stage`다. 맵 툴과 모드별 스테이지는 `Assets/Resources/Stage/{모드}/Stage_{번호:000}.json` 경로를 사용하며 `stage_id`와 파일 번호를 일치시킨다.
