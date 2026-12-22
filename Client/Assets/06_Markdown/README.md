# Unity 기술 자료

[게임 사양서](../../docs/SPEC.md) · [구현 현황](../../docs/IMPLEMENTATION.md) · [작업 지도](MAP.md) · [전체 문서 목록](../../docs/README.md)

공통 규칙과 C# 매핑은 `Client/docs`에서 관리한다. 이 폴더에서는 에디터에서 확인할 대상과 씬 배선, 작업 절차를 찾는다. 문서의 상대 경로는 현재 파일을 기준으로 한다.

## 문서 목록

| 작업 | Unity에서 확인할 내용 | 공통 기준 |
|---|---|---|
| 리뷰 | [변경 대상별 점검](00_Guide/CONVENTIONS.md) · [프리팹 구조와 버튼 배선](00_Guide/PREFAB_STRUCTURE.md) | [개발 규칙](../../docs/DEVELOPMENT.md) · [리뷰 체크리스트](../../docs/CONVENTIONS.md) |
| 아키텍처 | [코드 추적](01_Architecture/ARCHITECTURE.md) · [씬 진입과 데이터 전달](01_Architecture/ARCHITECTURE_FLOW.md) | [설계 문서](../../docs/ARCHITECTURE.md) |
| 퍼즐 | [한 판 추적](02_Ingame/INGAME.md) · [기믹과 파괴 연쇄](02_Ingame/INGAME_GIMMICK.md) · [기록과 재생](02_Ingame/INGAME_REPLAY.md) | [판정](../../docs/INGAME.md) · [뷰와 배틀](../../docs/INGAME-VIEW-AND-BATTLE.md) |
| 데이터 | [주입 순서](03_Data/DATA.md) · [스키마](03_Data/DATA_SCHEMA.md) · [저장소](03_Data/DATA_STAGE.md) | [데이터](../../docs/DATA.md) · [규칙과 스테이지](../../docs/RULES-AND-STAGES.md) |
| 맵 편집 | [사용법](03_Data/STAGE_MAP_TOOL.md) · [구조](03_Data/STAGE_MAP_TOOL_ARCH.md) · [씬 연결](03_Data/STAGE_MAP_TOOL_SCENE_SETUP.md) | [퍼즐 스테이지](../../docs/RULES-AND-STAGES.md#stage-json-구조) |
| UI | [화면별 점검](04_UI/UI.md) · [사이드 스테이지 기획안](04_UI/UI_SIDE_STAGE.md) | [UI 생명주기와 매핑](../../docs/UI.md) |
| 씬 | [실행과 진입점](05_Scene/SCENE.md) | [씬과 매니저](../../docs/SCENE.md) |
| 서버 | [요청 추적](06_Server/SERVER.md) · [공유 DLL 필드](06_Server/SERVER_DTO.md) | [클라이언트 연동](../../docs/SERVER.md) · [서버 구현](../../../Server/README.md) |
| 캐릭터 | [Blender 연결과 미리보기](../../docs/BLENDER-CHARACTERS.md) | [스타일과 원본](../../docs/ART-STYLE.md) |

[최근 변경 이력](../../docs/CHANGELOG.md) · [Unity 과거 작업 기록](CHANGELOG.md) · [작업 규칙](../../../AI/AGENTS.md) · [팀 역할](../../../AI/Agents/AGENT_TEAM.md)
