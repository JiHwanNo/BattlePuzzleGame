# PuzzleGame 로컬 서버

[프로젝트](../README.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [클라이언트 규격](../Client/docs/SERVER.md)

## 구현 현황과 문서

| 확인할 내용 | 문서와 구현 범위 |
|---|---|
| HTTPS로 어떤 JSON을 주고받는가 | [요청과 응답 예시](JSON-API.md)에서 경로별 필드·행동 인자·오류를 확인한다. 현재 실행 환경은 로컬 HTTP다. |
| 게임 서버는 어디에 배포할 예정인가 | [초기 배포 설계](DEPLOYMENT.md)에 따라 서울 리전에서 ECS와 EC2 한 대로 시작한다. [월 운영비](DEPLOYMENT.md#월-운영비)와 [동시 접속 부하 검증](DEPLOYMENT.md#동시-접속-부하-검증)을 함께 관리한다. |
| 데이터가 어디에 저장되는가 | [저장 필드 사전](STORAGE.md)에서 초기 계정, 진행도, 카드, 리플레이와 행동 이력의 JSON 경로·자료형을 확인한다. |
| 서비스에서는 어디에 저장하는가 | [저장 계획](STORAGE.md#서비스-데이터베이스)에 따라 데이터베이스는 Supabase PostgreSQL을, 리플레이 원본 보관에는 Amazon S3를 사용한다. 현재 로컬 서버는 JSON 파일을 사용한다. |
| 진행과 보상은 어떻게 반영되는가 | [계정과 진행도](PROGRESS.md)에 첫 이관, 중복 요청, 재화 차감, 방치형 보상과 완주 정산을 정리했다. |
| 대전은 어디까지 검증하는가 | [로컬 매칭](LocalBattleMatches.cs)은 세 모드를 섞고 개인 기록이 없는 모드는 연습 상대로 채운다. [서버](GameRules.cs)가 퍼즐과 양쪽 방어를 재계산해 점수를 남긴다. [클라이언트](../Client/Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)가 승패를 표시한다. 공식전 승패와 [시즌 성적](../Client/docs/LEAGUE.md#로컬-테스트-규칙)을 계산한다. 다른 사용자와의 매칭과 경기별 다시 보기는 후속 작업이다. |

## 서버 코드 지도

| 작업 | 소스 | 확인할 선언 |
|---|---|---|
| 로컬 서버 시작·기본 프로필 | [Program](Program.cs) · [LocalProfileStore](LocalProfileStore.cs) | `Main`, `Health`, `PlayerProfile`, `LocalProfileStore` |
| 잔액·등급·팩 상태 | [Account](Account.cs) · [CardPack](CardPack.cs) | `Credit`, `Rank`, `CardPack`, `TryRestore` |
| 계정 파일 저장·복원 | [AccountFiles](AccountFiles.cs) · [분리 저장 형식](AccountParts.cs) | `LoadAsync`, `SaveAsync`, `UserData`, `InventoryData`, `DefenseData`, `CardState` |
| 상대 선정·CPU 기록 생성 | [LocalBattleMatches](LocalBattleMatches.cs) | `Draw`, `CreatePractice`, `PlayMove`, `FindOpponent` |
| 조회·진행·완주 재계산 | [AccountStore](AccountStore.cs) · [ProgressActions](ProgressActions.cs) · [GameRules](GameRules.cs) | `Read`, `Apply`, `Matches`, `Build`, `Verify` |
| 중복 경기와 과거 행동 조회 | [HistoryArchive](HistoryArchive.cs) | `HasBattleAsync`, `IndexRecordsAsync` |
| 시즌 전환·점수·보상 | [BattleLeague](BattleLeague.cs) · [등급표](Data/league.json) | `At`, `Play`, `Claim`, `LeagueRules` |

## 플레이 테스트

1. Unity 플레이·녹화 전에 `curl -fsS http://localhost:7777/user/identity`로 계정 응답을 확인한다. HTTP 200과 올바른 UID가 오면 실행 중인 서버를 재사용한다.
2. 서버가 꺼져 있으면 .NET 10 SDK로 저장소 루트에서 `dotnet run --project Server`를 실행한다. 다른 프로세스가 포트를 사용하면 임의로 종료하지 않는다.
3. 다른 터미널에서 1번을 다시 확인하고 Unity에서 `Client`의 `TitleScene`을 재생한다. 테스트 중 서버를 유지한다. 이미 대기 화면이면 **다시 시도**를 누른다.
4. 직접 시작한 서버는 실행 터미널에서 Ctrl+C로 종료한다. 연결 실패 검사는 별도 인스턴스에서 진행한다. 문서 검사와 모의 응답 테스트는 서버 없이 실행할 수 있다.

## 서버 동작

| 요청 | 구현과 결과 |
| --- | --- |
| `GET /health` | [Program.Health](Program.cs)가 프로세스 응답 여부를 반환한다. |
| `GET /user/identity` | [계정](Program.cs) · [초기값](LocalProfileStore.cs) · [잔액과 라이프](Account.cs) |
| `GET /user/snapshot` | [카드·진행도·리플레이 통합 조회](AccountStore.cs) |
| `GET /user/snapshot?replays=0` | [로비 통합 조회](AccountStore.cs)에서 리플레이 원문 생략 |
| `GET /user/cards` | [카드·성장·배치](AccountStore.cs) |
| `GET /user/progress` | [스테이지·웨이브·탭 설정](AccountStore.cs) |
| `GET /user/replays` | [퍼즐별 완주 기록](AccountStore.cs) · [일반 대전 상대 조회](JSON-API.md#리플레이와-이력) |
| `GET /user/replays?match=1` | [매칭 응답](AccountStore.cs) · [모드별 상대 선택](LocalBattleMatches.cs) |
| `GET /user/history` | [행동·보상·경기 이력과 범위 조회](HistoryArchive.cs) |
| `POST /user/actions` | [진행 요청](ProgressActions.cs) · [경기 검증](GameRules.cs) |

[서버 프로젝트](PuzzleGame.Server.csproj)는 루프백에서 테스트 계정 하나를 사용한다. [처리 순서와 저장 방식](PROGRESS.md) · [초기 계정](Data/player.json) · [방치형 보상 데이터](../Client/Assets/04_Resources/GameData/LobbyStageRules.xml). 로그인·계정 연결과 서버 배포는 후속 작업이다.

[API 추가 안내](../Client/docs/SERVER-API-GUIDE.md) · [모의 응답 검사](../Client/Tests/UserData/ProfileRegression.cs)

[HTTP 회귀 검사](Tests/test_local.py)는 `python3 -B Server/Tests/test_local.py`로 실행한다. 임시 데이터와 별도 포트를 사용한다.
