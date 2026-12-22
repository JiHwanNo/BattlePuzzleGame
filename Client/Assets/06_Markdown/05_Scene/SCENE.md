# Unity 씬 실행과 진입점

[씬과 매니저 전체 매핑](../../../docs/SCENE.md#콘텐츠와-c-매핑) · [씬 진입과 데이터 전달](../01_Architecture/ARCHITECTURE_FLOW.md)

## 실행 전 확인

[계정 서버를 확인](../../../../Server/README.md#플레이-테스트)하고 [TitleScene](../../01_Scenes/TitleScene.unity)에서 시작한다. 다른 씬에서 바로 시작할 때는 [직접 실행 조건](../../../docs/SCENE.md#에디터에서-시작할-씬)을 확인한다.

| 확인할 시점 | 담당 문서 |
|---|---|
| 공용 카메라와 매니저 초기화 | [SharedScene](../../../docs/SCENE.md#sharedscene-영구-상주) · [매니저 역할](../../../docs/SCENE.md#매니저-시스템) |
| 계정 재확인·로딩·재시도 | [씬 전환](../../../docs/SCENE.md#씬-전환-mainmovescene) · [게임 플로우](../../../docs/GAME-FLOW.md) |
| 로비 복귀와 게임 씬 재진입 | [씬별 초기화](../../../docs/SCENE.md#씬별-초기화-흐름) · [에셋 주소와 프리팹 경로](../../../docs/SCENE.md#데이터-주소와-프리팹의-resources-경로) |
| 맵 편집 | [ToolScene 배선](../03_Data/STAGE_MAP_TOOL_SCENE_SETUP.md) · [저장과 검증](../03_Data/DATA_STAGE.md) |
