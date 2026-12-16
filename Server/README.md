# PuzzleGame 로컬 서버

[프로젝트](../README.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [클라이언트 규격](../Client/docs/SERVER.md)

## 플레이 테스트

1. Unity 플레이·녹화 전에 `curl -fsS http://localhost:7777/user/identity`로 계정 응답을 확인한다. HTTP 200과 올바른 UID가 오면 실행 중인 서버를 재사용한다.
2. 서버가 꺼져 있으면 .NET 10 SDK로 저장소 루트에서 `dotnet run --project Server`를 실행한다. 다른 프로세스가 포트를 사용하면 임의로 종료하지 않는다.
3. 다른 터미널에서 1번을 다시 확인하고 Unity에서 `Client`의 `TitleScene`을 재생한다. 테스트 중 서버를 유지한다. 이미 대기 화면이면 **다시 시도**를 누른다.
4. 직접 시작한 서버는 실행 터미널에서 Ctrl+C로 종료한다. 연결 실패 검사는 별도 인스턴스에서 진행한다. 문서 검사와 모의 응답 테스트는 서버 없이 실행할 수 있다.

## 서버 동작

| 요청 | 구현과 결과 |
| --- | --- |
| `GET /health` | [Program.Health](Program.cs)가 프로세스 응답 여부를 반환한다. |
| `GET /user/identity` | [Program.Identity](Program.cs)가 [LocalProfileStore.ReadAsync](LocalProfileStore.cs)로 [테스트 계정](Data/player.json)을 읽는다. 누락·파싱 오류·잘못된 계정은 503으로 처리한다. |

[서버 프로젝트](PuzzleGame.Server.csproj)는 로컬 루프백에서만 수신한다. 모든 접속이 같은 테스트 계정을 쓴다. 닉네임과 잔액을 바꾸면 다음 조회부터 반영된다. 진행 중 UID를 바꾸면 클라이언트가 거부한다.

로그인·계정 연동, 진행도 업로드, 경기 결과 검증 및 AWS 배포는 미구현이다. 공유 DTO 소스는 없으며 Unity는 [기존 DLL](../Client/Assets/Plugins/PuzleBattleShared.dll)을 쓴다.

[API 추가 안내](../Client/docs/SERVER-API-GUIDE.md) · [모의 응답 검사](../Client/Tests/UserData/ProfileRegression.cs)

[HTTP 회귀 검사](Tests/test_local.py)는 `python3 -B Server/Tests/test_local.py`로 실행한다. 임시 데이터와 별도 포트를 사용한다.
