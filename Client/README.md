# PuzleBattleGame

로비에서 유닛과 트랩으로 방어선을 만들고, 그 배치를 90초 퍼즐 대전에 가져가는 Unity 게임입니다. 첫 판은 탭 매치로 기록을 남깁니다. 이후 로컬 서버가 3매치·링크·탭 매치를 순환하며 호환되는 개인 기록이나 연습 상대를 제공합니다.

[게임 사양서](docs/SPEC.md)에서 전체 플레이 흐름을 읽고 로비·인게임·카드·아이템 및 재화의 상세 규칙으로 이동할 수 있습니다. 현재 반영 상태와 코드는 [구현 현황](docs/IMPLEMENTATION.md)에 정리합니다.

## 실행 흐름

1. [로컬 서버를 먼저 확인](../Server/README.md#플레이-테스트)하고 `GET /user/identity`가 성공하면 지정된 Unity 에디터로 `Client`를 열고 `TitleScene`에서 Play를 누릅니다. 에디터 버전은 [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt), URP·Addressables·Input System 버전은 [manifest.json](Packages/manifest.json)에 있습니다.
2. 타이틀이 표시될 때 `Main`이 공통 매니저와 카메라가 있는 `SharedScene`을 추가로 로드합니다. 로딩 중 [계정 확인](docs/GAME-FLOW.md#서버-계정-확인)에 성공해야 로비로 이동합니다. 연결을 복구하면 **다시 시도**를 누릅니다.
3. 로비 메인에서 **참여하기**를 눌러 퍼즐 대전에 들어갑니다. 종료 후 결과 화면에서 다시 도전하거나 로비로 돌아갑니다. 세부 규칙은 [한 판의 진행](docs/INGAME-BATTLE.md#한-판의-진행)을 참고하세요.

[기획 검토 목록](docs/TODO.md) · [플레이 테스트](docs/PLAYTEST.md) · [Unity 기술 자료](Assets/06_Markdown/README.md) · [전체 문서 목록](docs/README.md)

[모바일 빌드 가이드](docs/MOBILE-BUILD.md)에서 푸시 시 C# 컴파일 검사와 수동 Android·iOS 빌드 방법을 확인할 수 있습니다.

## 코드 읽기

| 궁금한 점 | 시작할 곳 |
|---|---|
| 어떤 보드와 블럭이 생성되는가? | [Rule JSON](Assets/05_Table/Rule)과 [Stage JSON](Assets/05_Table/Stage)을 [StageInjection](Assets/02_Scripts/StageMapTool/StageInjection.cs)이 읽어 `GameSpec`으로 조립합니다. |
| 한 번의 입력이 화면에 어떻게 반영되는가? | [PuzzleGameController](Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)가 입력을 수집하고 고정 틱마다 보드를 진행합니다. [PuzzleBoardView](Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs)가 보드의 액션 큐를 읽어 이동·생성·파괴를 그립니다. |
| 대전 상대와 점수는 어떻게 결정되는가? | [로컬 매칭](../Server/LocalBattleMatches.cs)이 상대를 정하면 [LobbyMain](Assets/02_Scripts/Lobby/LobbyMain.cs)이 규칙과 배치를 준비하고 [ReplayController](Assets/02_Scripts/PuzzleCore/Controller/ReplayController.cs)가 기록된 시드와 입력으로 상대 보드를 재생합니다. |

기능별 파일과 주요 메서드는 [작업별 코드 지도](docs/MAP.md#작업별-빠른-경로), 구현 범위와 설계 방향은 [아키텍처](docs/ARCHITECTURE.md)에서 확인할 수 있습니다.
