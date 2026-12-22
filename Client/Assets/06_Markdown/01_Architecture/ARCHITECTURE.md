# Unity 아키텍처 안내

[설계 원칙과 폴더 구조](../../../docs/ARCHITECTURE.md) · [코드 지도](../../../docs/MAP.md) · [씬 진입과 데이터 전달](ARCHITECTURE_FLOW.md)

## 씬에서 코드 추적하기

| 관찰한 현상 | 먼저 확인할 경계 |
|---|---|
| 다른 모드나 맵이 열림 | [게임 데이터 주입](../../../docs/ARCHITECTURE.md#6-데이터-경계)에서 로비가 준비한 규칙·스테이지와 게임 씬이 받은 `GameSpec`을 비교한다. |
| 입력과 화면이 달라짐 | [고정 틱](../../../docs/ARCHITECTURE.md#3-런타임-루프)에서 판정한 입력을 [뷰 액션 큐](../../../docs/ARCHITECTURE.md#4-model-view-계약)까지 따라간다. |
| 같은 기록의 결과가 다름 | [결정론](../../../docs/ARCHITECTURE.md#5-결정론-보장)과 [리플레이](../02_Ingame/INGAME_REPLAY.md)에서 시드, 순번, 규칙 버전과 양쪽 배치를 확인한다. |
| 씬 이동 후 리소스가 남음 | [에셋 관리](../../../docs/SCENE.md#assetmanager-상세)와 [오브젝트 풀](../../../docs/SCENE.md#poolmanager-상세)의 소유자와 해제 시점을 확인한다. |

블럭과 기믹을 추가할 때는 [스테이지 전용 확장 절차](../02_Ingame/INGAME_GIMMICK.md)를 따른다. 대결 세 모드에는 기본 블럭만 사용한다.
