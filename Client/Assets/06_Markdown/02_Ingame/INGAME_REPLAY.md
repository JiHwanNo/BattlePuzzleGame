# 대전 기록 제출과 재생

[현재 승패와 기록](../../../docs/INGAME-BATTLE.md#현재-승패와-기록) · [기록 필드와 버전](../../../docs/DATA.md#replaydata-json-구조)

## 기록 흐름

1. [PuzzleGameController](../../02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)가 내 보드에 새 시드를 지정한다. 위치와 손 떼기 입력은 고정 틱과 공통 순번으로 기록한다.
2. 90초 완주 시 `SaveReplay`가 시드, 입력, 규칙, 스테이지, 피벗 설정과 전장 결과를 모아 [ServerProgress](../../02_Scripts/Manager/UserData/ServerProgress.cs)의 `finish` 요청으로 보낸다.
3. [서버 검증](../../../docs/SERVER.md#대전-기록-검증)이 성공하면 해당 모드의 최신 완주 기록을 교체한다. [ReplayStorage](../../02_Scripts/PuzzleCore/Module/ReplayStorage.cs)는 응답의 최신 기록을 읽고 첫 이관 때 구형 파일을 찾는다.

## 재생 흐름

[ReplayController.Initialize](../../02_Scripts/PuzzleCore/Controller/ReplayController.cs)는 준비된 사양을 사용하거나 규칙과 스테이지를 복원한다. 상대는 기록 당시 시드와 입력 순서를 따른다. 재도전해도 상대 기록은 유지되고 내 시드는 바뀐다. [재생과 호환성](../../../docs/INGAME-VIEW-AND-BATTLE.md#리플레이-시스템)

## ReplayController 배치

메인 보드와 상대 보드는 별도의 모델과 뷰를 쓴다. 대전의 우상단 미리보기는 [BattleReplayPreview](../../02_Scripts/Battle/BattleReplayPreview.cs)의 `Attach`, `UpdateSafeArea`, `ShowBoard`에서 확인한다.
