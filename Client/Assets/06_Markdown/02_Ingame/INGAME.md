# Unity 퍼즐과 전장

[인게임 사양](../../../docs/INGAME-BATTLE.md) · [전체 C# 매핑](../../../docs/INGAME.md#콘텐츠와-c-매핑) · [데이터](../03_Data/DATA.md)

## 한 판 추적하기

1. [씬 진입](../01_Architecture/ARCHITECTURE_FLOW.md)에서 모드, 규칙 주소, 스테이지와 상대 기록이 준비됐는지 확인한다.
2. [게임 루프](../../../docs/INGAME.md#게임-루프)에서 카운트다운과 초기 연출 종료 후 첫 입력이 들어오는 틱을 찾는다. [모드별 입력 처리](../../../docs/INGAME.md#입력-처리-방식)에서 손을 뗀 시점도 대조한다.
3. [판정과 연출](../../../docs/INGAME-VIEW-AND-BATTLE.md#뷰-동기화-puzzleboardview)에서 매칭·낙하·새 블럭 생성 순서를 확인한다. 블럭 소실은 [이동 처리 순서](../../../docs/INGAME-VIEW-AND-BATTLE.md#executebatchmovement-처리-순서-규칙)를 먼저 본다.
4. [배틀 방어선](../../../docs/INGAME-BATTLE.md#방어선-연동안)에서는 양쪽의 소환·처치·생존 수와 종료 틱을 대조한다. [승패 판정](../../../docs/INGAME-BATTLE.md#현재-승패와-기록)과 [기록 제출·재생](INGAME_REPLAY.md)을 함께 확인한다.

[스테이지 기믹과 파괴 연쇄](INGAME_GIMMICK.md) · [배틀 전용 피벗](../../../docs/INGAME-VIEW-AND-BATTLE.md#대전-전용-피벗-모드)
