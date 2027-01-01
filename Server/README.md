# PuzzleGame 로컬 서버

[프로젝트](../README.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [클라이언트 규격](../Client/docs/SERVER.md)

## 구현 현황과 문서

[서버 개발 계획과 구현 범위](ROADMAP.md) · [로컬 HTTP 규격](JSON-API.md) · [진행·보상·중복 요청](PROGRESS.md) · [저장 필드](STORAGE.md)

[게스트 로그인과 기기 전환](AUTH.md) · [Google·Apple 설정](PROVIDERS.md) · [인증 API](AUTH.md#http-계약)

신규 계정은 [세 모드 튜토리얼과 배치전](../Client/docs/LEAGUE.md#튜토리얼과-배치전)을 진행한다. 정규 리그에서 로컬 모드는 개인 기록, [S3 모드](#s3-리플레이)는 다른 계정의 최신 기록과 겨룬다. 호환 상대가 없는 모드는 CPU를 쓴다. 서버가 퍼즐과 방어를 재계산해 [공식전 성적](../Client/docs/LEAGUE.md)을 저장한다. 경기별 다시 보기는 미구현이다.

[관리자 도구](../AdminTool/README.md)와 개발 DB를 함께 쓰려면 [로컬 DB 설치](LOCAL-DB.md) 후 저장소 루트에서 `.\AdminTool\Start.ps1`을 실행한다. [기존 계정 이전](MIGRATION.md)은 한 번만 수행한다. DB 설정 없이 직접 실행하면 계정별 파일 저장이다. [DB 검사](POSTGRES.md)는 별도 DB를 쓴다. [글로벌 출시안](DEPLOYMENT.md)은 배포 전 검토 사항이다.

## Unity에서 테스트 계정 바꾸기

1. [관리자 도구](../AdminTool/README.md)로 실행 중인 게임 서버를 사용한다. 파일 모드는 저장소 루트에서 `dotnet run --project Server --launch-profile Local`로 실행한다. 같은 포트에는 서버를 한 번만 띄운다.
2. Unity Project 창에서 [Assets/04_Resources/ServiceSettings.asset](../Client/Assets/04_Resources/ServiceSettings.asset)을 선택한다. Inspector에서 **Environment**를 **Dev**, **Test UID**를 `10001`로 지정한다. Dev의 Server Base Url은 `http://localhost:7777`을 쓴다.
3. [계정 응답](#플레이-테스트)을 확인하고 TitleScene을 재생한다. 로비에서 카드 한 장을 배치하고 저장이 끝나면 재생을 중지한다.
4. **Test UID**를 `10002`로 바꾸고 다시 재생한다. 처음 쓰는 UID라면 신규 계정으로 시작한다. 같은 방법으로 `10001`로 돌아가 앞서 배치한 카드를 확인한다. 서버는 계속 켜 둔다.

Test UID를 비우고 Dev Guest Login을 끄면 [기본 계정](Data/player.json)의 기존 저장본을 사용한다. 기본 UID인 `local-001`을 직접 입력해도 같은 저장본을 읽는다. 처음 만든 계정은 초기 재화와 시작 카드가 같을 수 있다. 닉네임과 UID, 저장 후 달라진 배치나 잔액으로 구분한다. 계정을 바꿀 때 `player.json`은 수정하지 않는다.

[Dev 계정 헤더](JSON-API.md#통신-규칙)는 로컬 테스트 전용이다. [Auto·Local·S3 실행 프로필](Properties/launchSettings.json)은 `EnableDevUid=true`와 `EnableLocalAccount=true`를 설정한다. 프로필 없이 실행하면 기본적으로 꺼진다. Alpha·Live에서는 Test UID를 무시한다. Dev에서 게스트 자동 로그인을 시험하려면 [게스트 모드](AUTH.md#로컬에서-확인하기)를 켠다.

## 서버 코드 지도

| 작업 | 소스 | 확인할 선언 |
|---|---|---|
| 로컬 서버 시작·UID별 프로필과 저장 폴더 | [Program](Program.cs) · [LocalProfileStore](LocalProfileStore.cs) | `Main`, `Health`, `PlayerProfile`, `IsValidDevUid`, `IAccountProfiles`, `AccountLocation`, `ReadAsync` |
| 개발용 헤더 검사·계정별 요청 처리와 잠금 | [AccountRouter](AccountRouter.cs) · [AccountStore](AccountStore.cs) | `Handle`, `TryCheckProgressFile`, `Acquire`, `Commit`, `TakeDefenseState` |
| 게스트 발급·세션 갱신·로그아웃 | [GameSessions](GameSessions.cs) | `Guest`, `Refresh`, `EnterAsync`, `EnterDevelopmentAsync`, `Complete`, `End`, `SessionAccount`, `LoginSession` |
| 인증 변경 예약·접근 토큰 만료 | [GameSessions의 계정 색인](SessionIndex.cs) | `ReserveAsync`, `ReserveFlow`, `Lookup`, `ExpireTokens`, `ApplyCommitted` |
| 제공자 로그인 시작·콜백·결과 | [SocialLogin](SocialLogin.cs) · [ProviderLogin](ProviderLogin.cs) | `Map`, `Start`, `CallbackAsync`, `Poll`, `PollReserved`, `IProviderLogin`, `ProviderIdentity`, `IsConfigured`, `ExchangeAsync`, `RevokeAppleAsync` |
| 탈퇴와 원격 원본 정리 | [GameSessions](GameSessions.cs) · [AccountRemoval](AccountRemoval.cs) · [S3ReplayStore](S3ReplayStore.cs) | `ExecuteAsync`, `TrackPublication`, `RemoveAsync` |
| 잔액·등급·팩 상태 | [Account](Account.cs) · [CardPack](CardPack.cs) | `Credit`, `Rank`, `CardPack`, `TryRestore` |
| 계정 파일 저장·복원 | [AccountFiles](AccountFiles.cs) · [분리 저장 형식](AccountParts.cs) | `LoadAsync`, `SaveAsync`, `MarkPublishedAsync`, `UserData`, `InventoryData`, `DefenseData`, `CardState` |
| 저장 모드·과거 영수증 | [ProgressStorage](ProgressStorage.cs) · [AccountStore](AccountStore.cs) | `IProgressSession`, `ActionReceipt`, `Fingerprint`, `Validate`, `Replay`, `FindReceiptAsync` |
| PostgreSQL 저장과 동시 변경 | [PostgresProgress](PostgresProgress.cs) · [ProgressStorage](ProgressStorage.cs) · [초기 SQL](Sql/001_progress.sql) | `LoadAsync`, `ReadSession`, `SaveAsync`, `ProgressConflictException`, `ReadHistoryAsync`, `MarkPublishedAsync`, `RemoveAsync` |
| DB 인증·관리자 삭제 | [DatabaseAccounts](DatabaseAccounts.cs) · [계정 SQL](Sql/002_accounts.sql) | `LoadPending`, `Find`, `VerifyOwnerAsync`, `Insert`, `Commit`, `DeleteByAdmin` |
| [관리자 계정 요약](../AdminTool/README.md#계정-요약)·감사 이력 | [AdminHost](../AdminTool/AdminHost.cs) · [AdminAccounts](../AdminTool/AdminAccounts.cs) | `DispatchAsync`, `ListAsync`, `SummaryAsync`, `ReadProgress`, `HistoryAsync` |
| [관리자 행동 이력·영수증](../AdminTool/README.md#행동-이력과-영수증) | [AdminHistory](../AdminTool/AdminHistory.cs) · [조회 화면](../AdminTool/Web/history.js) | `ReadAsync`, `ReadItem` · UID별 변경 번호와 요청 ID 조회 |
| [어드민 자동 로그인](../AdminTool/README.md#더블클릭으로-관리자-접속) | [admin.cmd](../admin.cmd) · [AdminLaunch](../AdminTool/AdminLaunch.cs) · [AdminPreview](../AdminTool/AdminPreview.cs) | `ExecuteAsync`, `Redeem`, `Authorized`, `Revoke` · 기본 관리 7780과 `--admin-preview` 조회 전용 7781의 일회용 코드 분리 |
| 로그인 페이지·기본 이름 문구 | [GameText](GameText.cs) | `Load`, `Get` |
| 파일 계정·기존 DB 인증 이전 | [AccountMigration](AccountMigration.cs) · [LegacyDatabaseAuth](LegacyDatabaseAuth.cs) | `RunAsync` |
| 계정별 모드 추첨·CPU 기록 생성·검증본 재사용 | [LocalBattleMatches](LocalBattleMatches.cs) · [GameRules](GameRules.cs) | `Rotation`, `Next`, `Draw`, `DrawPlacement`, `CreatePractice`, `PlayMove`, `FindOpponent`, `CompatibleRecords` |
| S3 인증·최신 기록 저장·다른 계정 매칭 | [S3ReplayStore](S3ReplayStore.cs) · [AccountStore](AccountStore.cs) | `S3ReplayStore`, `FindUsbCredentials`, `ReadCredentials`, `ReplayMatch`, `ReplayPublication`, `PreparePublication`, `CanPublish`, `PublishPendingAsync`, `UploadAsync`, `DrawAsync`, `DownloadAsync`, `MatchAsync` |
| 조회·진행·완주 재계산 | [AccountStore](AccountStore.cs) · [ProgressActions](ProgressActions.cs) · [GameRules](GameRules.cs) | `Read`, `TryCheckSession`, `LimitPayouts`, `Apply`, `Matches`, `Build`, `Verify`, `SupportsReplayVersion` |
| 중복 경기와 과거 행동 조회 | [HistoryArchive](HistoryArchive.cs) | `HasBattleAsync`, `IndexRecordsAsync` |
| 시즌 전환·점수·보상 | [BattleLeague](BattleLeague.cs) · [등급표](Data/league.json) | `At`, `Participate`, `Join`, `FinishTutorial`, `TargetPercent`, `Play`, `Claim`, `LeagueRules` |

## S3 리플레이

1. Windows 이동식 디스크 루트의 `BattlePuzzleGame_Key\AWS\credentials`를 사용한다. 확장자 없는 이 파일의 `[default]` 아래에 IAM CSV의 두 값을 각각 넣는다. 임시 키는 `aws_session_token`도 추가한다. 키 파일은 평문이므로 암호화한 USB에 보관하고 원본 CSV와 함께 프로젝트·Unity·Git에 넣지 않는다.
2. 루트에서 `dotnet run --project Server`를 실행하고 시작 로그의 `리플레이 모드`를 확인한다. [기본 Auto 설정](Properties/launchSettings.json)은 드라이브 문자와 무관하게 위 AWS 폴더가 있으면 서울 리전 `neverland-s3`를, 없으면 로컬 매칭을 사용한다. 폴더가 여러 개이거나 키 파일 또는 필수 값이 없으면 시작을 중단한다. 모드는 시작할 때 정하며 키는 메모리에 남는다. USB를 연결하거나 분리한 뒤 모드를 바꾸려면 재시작한다.
3. 첫 배치전 완주 후 S3 콘솔에서 해당 모드의 `replays/v1/{모드}/`를 확인한다. Auto 또는 S3 모드의 서버 한 개에서 [Test UID를 바꿔](#unity에서-테스트-계정-바꾸기) 다른 계정의 기록과 대전할 수 있다. 같은 저장 폴더를 여러 서버가 동시에 쓰지 않는다.

```ini
[default]
aws_access_key_id =
aws_secret_access_key =
```

- `--launch-profile Local`은 USB가 연결돼도 로컬로 실행한다. `--launch-profile S3`는 USB가 없으면 시작을 중단한다. 이동식으로 인식되지 않는 디스크는 명령 끝에 `-- --ReplayS3:CredentialsFile=E:\BattlePuzzleGame_Key\AWS\credentials`를 붙여 파일을 직접 지정할 수 있다.
- [AWS 배포](DEPLOYMENT.md)에서는 게시된 서버를 실행하고 `ReplayS3__Bucket`, `ReplayS3__Region`을 설정한다. `ReplayS3__UsbMode`와 `ReplayS3__CredentialsFile`을 생략하면 AWS SDK가 서버 역할 등으로 인증한다. 개발 PC에서 이 경로를 시험할 때는 `--no-launch-profile`을 쓴다. 버킷이 없으면 로컬로 실행한다.

서버에 필요한 권한은 다음과 같다.

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Action": "s3:ListBucket",
      "Resource": "arn:aws:s3:::neverland-s3",
      "Condition": { "StringLike": { "s3:prefix": "replays/v1/*" } }
    },
    {
      "Effect": "Allow",
      "Action": ["s3:GetObject", "s3:PutObject", "s3:DeleteObject"],
      "Resource": "arn:aws:s3:::neverland-s3/replays/v1/*"
    }
  ]
}
```

[저장 형식](STORAGE.md#서비스-데이터베이스) · [입장과 재시도](PROGRESS.md#카드와-대전-기록-전달-확인) · [모의 버킷](Tests/replay_bucket.py)

## 플레이 테스트

1. Unity 플레이·녹화 전에 기본 계정은 `curl.exe -fsS http://localhost:7777/user/identity`, 지정 계정은 `curl.exe -fsS -H "X-Dev-UID: 10001" http://localhost:7777/user/identity`로 확인한다. 예시 번호는 Inspector 값으로 바꾼다. HTTP 200과 올바른 UID가 오면 실행 중인 서버를 재사용한다.
2. 서버가 꺼져 있으면 .NET 10 SDK로 저장소 루트에서 `dotnet run --project Server`를 실행한다. 다른 프로세스가 포트를 사용하면 임의로 종료하지 않는다.
3. 다른 터미널에서 1번을 다시 확인하고 Unity에서 `Client`의 `TitleScene`을 재생한다. 테스트 중 서버를 유지한다. 이미 대기 화면이면 **다시 시도**를 누른다.
4. 직접 시작한 서버는 실행 터미널에서 Ctrl+C로 종료한다. 연결 실패 검사는 별도 인스턴스에서 진행한다. 문서 검사와 모의 응답 테스트는 서버 없이 실행할 수 있다.

## 서버 동작

| 요청 | 구현과 결과 |
| --- | --- |
| `POST /auth/guest` | [게스트 발급](SocialLogin.cs) · [세션](GameSessions.cs) |
| `POST /auth/refresh` | [접근 토큰 갱신](SocialLogin.cs) · [세션](GameSessions.cs) |
| `POST /auth/start` | [연동·복구 시작](SocialLogin.cs) |
| `GET /auth/callback/google` | [Google 콜백](SocialLogin.cs) |
| `POST /auth/callback/apple` | [Apple 콜백](SocialLogin.cs) |
| `POST /auth/poll` | [인증 결과 조회](SocialLogin.cs) |
| `POST /auth/cancel` | [인증 취소](SocialLogin.cs) |
| `POST /auth/logout` | [로그아웃](SocialLogin.cs) · [세션 종료](GameSessions.cs) |
| `POST /auth/delete` | [탈퇴](SocialLogin.cs) · [계정 삭제](AccountRemoval.cs) |
| `GET /health` | [Program.Health](Program.cs)가 프로세스 응답 여부를 반환한다. |
| `GET /user/session` | [진행 저장과 분리한 정기 조회](AccountStore.cs) |
| `GET /user/identity` | [계정](Program.cs) · [초기값](LocalProfileStore.cs) · [잔액과 라이프](Account.cs) |
| `GET /user/snapshot` | [카드·진행도·리플레이 통합 조회](AccountStore.cs) |
| `GET /user/snapshot?replays=0` | [로비 통합 조회](AccountStore.cs)에서 리플레이 원문 생략 |
| `GET /user/cards` | [카드·성장·배치](AccountStore.cs) |
| `GET /user/progress` | [스테이지·웨이브·탭 설정](AccountStore.cs) |
| `GET /user/replays` | [퍼즐별 완주 기록](AccountStore.cs) · [일반 대전 상대 조회](JSON-API.md#리플레이와-이력) |
| `GET /user/replays?match=1` | [매칭 응답](AccountStore.cs) · [모드별 상대 선택](LocalBattleMatches.cs) |
| `GET /user/replays?match=1&preview=1` | [로비 선조회와 입장 제안](AccountStore.cs) |
| `GET /user/history` | [행동·보상·경기 이력과 범위 조회](HistoryArchive.cs) |
| `POST /user/actions` | [진행 요청](ProgressActions.cs) · [경기 검증](GameRules.cs) |

[서버 프로젝트](PuzzleGame.Server.csproj)는 루프백에서 여러 테스트 계정을 처리한다. [처리 순서와 저장 방식](PROGRESS.md) · [초기 계정](Data/player.json) · [방치형 보상 데이터](../Client/Assets/04_Resources/GameData/LobbyStageRules.xml). 개발 PC에서 Google 연동을 확인했다. [모바일 인증과 서버 배포](ROADMAP.md#다음-작업-체크리스트)는 후속 작업이다.

[API 추가 안내](../Client/docs/SERVER-API-GUIDE.md) · [모의 응답 검사](../Client/Tests/UserData/ProfileRegression.cs)

[HTTP 회귀 검사](Tests/test_local.py)는 `py -3 -B Server/Tests/test_local.py`로 실행한다. 다중 계정만 검사할 때는 `-k test_dev_uid`를 붙인다. 환경 변수 `TEST_MATCH_IDLE=1`을 설정하면 `test_dev_uid_previews`에서 두 번째 추첨 후 661초를 기다려 유휴 정리까지 검사한다. 임시 데이터와 별도 포트, 모의 S3를 사용한다.

[기본 UID 및 첫 저장 검사](Tests/test_profile.py)는 `py -3 -B Server/Tests/test_profile.py`로 실행한다. [임시 PostgreSQL 검사](POSTGRES.md#검사)에서 DB와 파일의 UID 제한, 탈퇴 대기 중 다른 계정의 접속도 비교한다.

[인증 회귀 검사](AUTH.md#자동-검사)는 `dotnet run --project Server/Tests/AuthFlow -c Release`로 실행한다. 외부 로그인 등록값은 필요하지 않다.

[과거 요청](Tests/test_receipts.py)과 [저장소 비교](Tests/test_postgres.py)는 [별도 DB 검사 순서](POSTGRES.md#검사)에 따라 실행한다.
