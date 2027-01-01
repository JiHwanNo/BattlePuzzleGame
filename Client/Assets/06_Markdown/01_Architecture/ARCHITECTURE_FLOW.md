# 씬 진입과 게임 데이터 전달

씬 전환과 데이터 주입의 호출 경로를 설명한다. 플레이 규칙은 [사양서](../../../docs/SPEC.md), 기능별 연결 여부는 [구현 현황](../../../docs/IMPLEMENTATION.md)에서 확인한다.

## 로비에서 퍼즐 라운드로

| 단계 | 호출 경로와 데이터 |
|---|---|
| 앱 시작 | `TitleScene`에서 시작한다. `Main.AutoCreate()`가 공용 `SharedScene`을 추가 로드하고, `TitleMain.Start()`의 연출이 끝나면 `Main.MoveScene`이 `LoadingScene`을 거쳐 `LobbyScene`으로 이동한다. |
| 로비 참여하기 | `LobbyMain.PrepareMatch`가 [서버](../../../../Server/AccountStore.cs)의 `GET /user/replays?match=1&preview=1` 응답에서 `LobbyMain.PrepareBattle`로 상대를 미리 복원한다. `PopupTutorial`의 시작 입력 또는 `PopupBattle`의 모드 공개 후 `LobbyMain.EnterBattle`이 제안을 재검증하고 사양과 제안 번호를 `StageInjection.SetPreparedBattle`에 넘긴다. [개인 연습](../../../docs/LEAGUE.md#튜토리얼과-배치전)은 상대·방어선 없이 무료로 진행한다. 배치전부터 보드 준비 후 새로 입장할 때 라이프를 차감한다. |
| 스테이지 준비 | `PopupReady.SpinAndStart`의 슬롯 연출이 끝나면 `PrepareSelectedGame`이 선택한 규칙으로 `StageInjection.MakeGameSpec`을 호출한다. |
| 게임 씬 | `PuzzleGameController.Start`가 주입된 `GameSpec`에 새 시드를 부여해 내 보드를 초기화하고 뷰를 그린다. 상대 기록이 있으면 `ReplayController`가 해당 기록의 시드와 입력을 같은 논리 틱에 재생한다. |
| 종료 | 60초 완주 후 `PuzzleGameController.SaveReplay`가 `finish`를 전송한다. [서버 검증](../../../docs/SERVER.md#대전-기록-검증) 후 개인 연습은 첫 완주 점수만 연습 성적에 반영한다. 대전은 모드별 기록을 교체하고 공식전은 [시즌 성적](../../../docs/LEAGUE.md#로컬-테스트-규칙)에 반영한다. `OnClickRetry`는 같은 규칙·맵·상대를 유지하며 내 보드는 새 시드로 시작한다. `OnClickLobby`는 로비로 돌아간다. |

씬 전환과 비동기 대전 결과 집계는 각각 [씬 관리](../../../docs/SCENE.md)와 [배틀 리그 사양](../../../docs/INGAME-BATTLE.md#배틀-리그)을 따른다.

## 번호 기반 퍼즐 스테이지 로드

모드·번호로 스테이지를 지정하는 호출자를 위해 `StageInjection.MakeGameSpec(ruleAddress, puzzleType, stageId)`가 별도로 제공된다. `StageStorage.TryLoadStageJson`은 `persistentDataPath`에 저장된 파일을 먼저 읽고, 없으면 같은 키의 번들 `Resources` 데이터를 읽는다. 서버에서 파일을 받는 단계는 이 로더의 호출 경로에 없다.

사이드 스테이지 선택 화면과 전용 씬은 기획 후보다. 로비 방어 스테이지는 별도의 전장 데이터로 진행한다. [퍼즐 스테이지 데이터](../../../docs/RULES-AND-STAGES.md) · [사이드 퍼즐 해금과 재화에 관한 초기안](../../../docs/LOBBY-DEFENSE.md#사이드-퍼즐-해금과-재화에-관한-초기안)
