# 씬 진입과 게임 데이터 전달

씬 전환과 데이터 주입의 호출 경로를 설명한다. 플레이 규칙은 [사양서](../../../docs/SPEC.md), 기능별 연결 여부는 [구현 현황](../../../docs/IMPLEMENTATION.md)에서 확인한다.

## 로비에서 퍼즐 라운드로

| 단계 | 호출 경로와 데이터 |
|---|---|
| 앱 시작 | `TitleScene`에서 시작한다. `Main.AutoCreate()`가 공용 `SharedScene`을 추가 로드하고, `TitleMain.Start()`의 연출이 끝나면 `Main.MoveScene`이 `LoadingScene`을 거쳐 `LobbyScene`으로 이동한다. |
| 로비 플레이 버튼 | `LobbyMain.OnClickPlay()`가 `PrepareBattle(null)`을 호출한다. 퍼즐별 최신 완주 기록에서 호환되는 상대를 찾아 `StageInjection.SetPreparedBattle`로 규칙·맵과 기록을 전달한다. 상대가 없으면 기본 규칙으로 첫 기록을 준비한다. 입장을 예약하고 게임 씬을 연다. 필수 보드와 스프라이트가 준비된 뒤 입장 라이프를 차감하고 3초 카운트를 시작한다. |
| 준비 팝업 | 룰렛 연출 후 `PopupReady.SpinAndStart()`가 `PrepareSelectedGame()`을 호출한다. 이때 선택된 모드로 규칙 주소를 정한다. 대전은 `LobbyMain.PrepareBattle(ruleAddress)`, 스테이지는 `StageInjection.MakeGameSpec(ruleAddress, "Stage")`를 호출한다. |
| 게임 씬 | `PuzzleGameController.Start`가 주입된 `GameSpec`에 새 시드를 부여해 내 보드를 초기화하고 뷰를 그린다. 상대 기록이 있으면 `ReplayController`가 해당 기록의 시드와 입력을 같은 논리 틱에 재생한다. |
| 종료 | 90초 배틀을 완주하면 `PuzzleGameController`가 해당 퍼즐의 최신 기록을 교체하고 결과를 표시한다. `OnClickRetry`는 같은 규칙·맵·상대를 유지하며 내 보드는 새 시드로 시작한다. `OnClickLobby`는 로비로 돌아간다. |

씬 전환과 비동기 대전 결과 집계는 각각 [씬 관리](../../../docs/SCENE.md)와 [배틀 리그 사양](../../../docs/INGAME-BATTLE.md#배틀-리그)을 따른다.

## 번호 기반 퍼즐 스테이지 로드

모드·번호로 스테이지를 지정하는 호출자를 위해 `StageInjection.MakeGameSpec(ruleAddress, puzzleType, stageId)`가 별도로 제공된다. `StageStorage.TryLoadStageJson`은 `persistentDataPath`에 저장된 파일을 먼저 읽고, 없으면 같은 키의 번들 `Resources` 데이터를 읽는다. 서버에서 파일을 받는 단계는 이 로더의 호출 경로에 없다.

사이드 스테이지 선택 화면과 전용 씬은 기획 후보다. 로비 방어 스테이지는 별도의 전장 데이터로 진행한다. [퍼즐 스테이지 데이터](../../../docs/RULES-AND-STAGES.md) · [사이드 퍼즐 해금과 재화에 관한 초기안](../../../docs/LOBBY-DEFENSE.md#사이드-퍼즐-해금과-재화에-관한-초기안)
