# PostgreSQL 계정·진행 저장과 재전송 검사

[서버 실행](README.md) · [파일 저장](STORAGE.md) · [인증](AUTH.md) · [배포 후보와 비용](DEPLOYMENT.md#월-운영비)

[ProgressStorage](ProgressStorage.cs)가 시작 시 저장 방식을 선택한다. PostgreSQL 17.12에서 로컬로 확인했다. Supabase 가입 또는 AWS 리소스 생성 없이 실행할 수 있다.

## 별도 DB에서 실행

1. [Windows 개발 DB](LOCAL-DB.md)를 설치하거나 별도 PostgreSQL을 준비한다. 빈 DB에 [진행 SQL](Sql/001_progress.sql), [계정 SQL](Sql/002_accounts.sql)을 순서대로 한 번씩 적용한다.
2. 서버 역할에 `puzzle_game` 스키마 사용, 계정·진행·이력·영수증 조회 및 변경, 감사 이력 조회·삽입, 시퀀스 사용 권한을 준다. Unity에 접속 정보를 배포하거나 외부 공개 API에 이 스키마를 노출하지 않는다.
3. 별도 PowerShell 창에서 아래 예시로 실행한다. 예시는 로컬 인증용 PostgreSQL 암호 파일이 준비된 경우다. 실제 비밀번호는 소스·실행 프로필·명령 기록에 남기지 않는다. 원격 DB는 인증서와 호스트를 검증하는 TLS 설정을 사용한다.

```powershell
$env:ProgressStore = 'Postgres'
$env:ConnectionStrings__Progress = 'Host=127.0.0.1;Port=5432;Database=puzzle_test;Username=puzzle_test'
dotnet run --project Server --launch-profile Local -- --LocalPort 7778
```

4. 별도 포트의 API에서 테스트 계정을 생성한다. 기존 7777 서버와 인증 저장소를 공유하지 않는다. 이 창을 닫고 연결 문자열·저장 모드를 지정하지 않은 환경에서 시작하면 원래 파일 모드다.

**기존 게임 계정은 자동으로 이전하지 않는다.** 파일 저장 서버는 [계정 이전 절차](MIGRATION.md)를 따른다. 개발 계정 확인과 삭제는 [관리자 도구](../AdminTool/README.md)를 사용한다. DB 모드에서 인증과 진행은 같은 DB에 보관한다. Apple 철회용 Data Protection 키도 별도로 백업한다.

### 진행만 DB에 있던 서버

기존 001 서버는 쓰기를 멈추고 DB와 `Data/player.json`, `App_Data/Postgres/Auth/accounts.json`을 함께 백업한다. DB에 002만 적용한다. 연결 설정 후 스키마 소유자로 두 파일의 공통 상위 폴더를 지정한다.

```powershell
dotnet run --project Server --no-launch-profile -- --import-db-auth 'D:\Backups\OldServer'
dotnet run --project Server --no-launch-profile -- --import-db-auth 'D:\Backups\OldServer' --apply
```

첫 명령에서 인증·개발 계정 수를 대조한 뒤 두 번째 명령을 실행한다. [이전 도구](LegacyDatabaseAuth.cs)는 기존 진행을 유지하면서 계정 행을 생성하고 외래 키를 검증한다. 인증 파일이 없거나 게스트 진행과 맞지 않으면 백업을 먼저 확인한다. 적용과 대조를 마친 뒤 실행 경로에 있던 구형 인증 파일을 비공개 백업 위치로 옮긴다. 비어 있지 않은 구형 인증 파일이 남아 있으면 기동을 중단한다.

[DB 인증](DatabaseAccounts.cs)은 세션 잠금으로 같은 DB에 게임 서버를 하나만 허용한다. 연결을 유지하는 직접 접속 또는 세션 풀을 쓴다. 접근 토큰과 브라우저 로그인 대기는 재시작 시 사라진다. 세션 발급·접근 승인 전에는 잠금을 유지한 전용 연결을 확인하고, 연결을 잃으면 요청을 차단하고 종료한다.

- 전용 연결은 서버 소유권 확인에 사용한다. 동시에 들어온 요청은 진행 중인 확인을 공유한다. 계정 변경과 관리자 삭제는 풀에서 빌린 별도 연결로 실행하고 승인 직전에 소유권을 확인한다. 커밋 결과가 불확실하면 기존 자격을 계속 사용하지 않고 종료한다.
- 기동 시 이전 서버의 미확정 인증 쓰기가 끝나도록 계정 테이블의 `SHARE` 잠금을 한 번 얻고 해제한다. 이후 진행 유무를 대조하고 삭제 대기 계정만 복원한다. 갱신·연동 시에는 [고유 인덱스](Sql/002_accounts.sql)로 대상 행을 찾는다. 연결 풀에는 전용 연결 외에도 진행도와 인증 변경 요청을 처리할 여유가 필요하다.

## 저장과 충돌

| 테이블 | 내용 |
|---|---|
| `puzzle_game.accounts` | UID, 닉네임, 개발 계정 여부, 갱신 토큰 다이제스트, Google·Apple 연결, 보호된 Apple 자격, 탈퇴 상태, 버킷, 진행 유무와 계정 변경 번호. |
| `puzzle_game.admin_audit` | 관리자 삭제 시각·작업자·대상 해시 일부·사유. 계정 삭제 후에도 남는다. |
| `puzzle_game.progress` | UID별 변경 번호, 사용자·인벤토리·전장 스냅샷과 게시 대기 목록. 골드 총액, 유료 골드, 무료·유료 다이아는 JSON에서 계산한 `numeric(20,0)` 열로 범위를 검사한다. |
| `puzzle_game.receipts` | UID와 요청 UUID별 승인 번호, 명령 식별값과 최초 응답. 같은 계정의 승인 번호도 유일하다. |
| `puzzle_game.history` | 이력을 남기는 행동만 저장한다. 계정별 변경 번호순으로 조회하고 같은 경기 기록 ID의 중복 정산을 막는다. |

- [PostgresProgress](PostgresProgress.cs)는 읽은 변경 번호가 그대로인 경우에만 변경한다. 진행·이력·영수증·게시 대기를 한 트랜잭션에서 확정한다. 탈퇴 시 진행 행 삭제를 따라 이력과 영수증도 삭제한다. S3 업로드 성공 후 해당 게시 대기만 제거한다.
- [AccountStore](AccountStore.cs)는 이전에 승인한 요청 ID를 먼저 확인한다. 같은 명령은 승인 당시 결과와 현재 `latestRevision`을 받는다. 다른 입력이면 409다. 경합으로 저장하지 못한 경우에도 해당 ID로 승인된 결과를 다시 찾는다. [응답 처리](JSON-API.md#실패와-재시도)를 참고한다.
- 시작 시 연결과 스키마 확인에 실패하면 기동을 중단한다. 동작 중 DB 오류는 503이며 파일 저장으로 전환하지 않는다.
- 정기 조회 `GET /user/session`은 [PostgresProgress.ReadSession](PostgresProgress.cs)에서 변경 번호와 방치 보상 계산에 필요한 값만 복원한다. 같은 SQL에서 삭제 여부와 진행 행·필수 저장 영역을 확인한다. [보유 카드](AccountParts.cs)는 한 장 이상이어야 하고 전투 상태·성장 재료 배열은 비어 있어도 된다. 전체 스냅샷과 게시 대기 목록을 서버로 전송하지 않는다. 최초 저장 전에는 409, 진행 유무가 맞지 않거나 필수 영역이 누락되면 503을 반환한다.
- 대량 사용 전에 세션 조회의 DB 부하, 전투 저장량, 영수증 증가량과 보관 기간을 측정한다. 실제 배포에서는 부하와 계정 복구 검증이 필요하다.

## 검사

[재전송 검사](Tests/test_receipts.py)는 기본 상태에서 파일 모드를 사용한다. 아래 검사는 **폐기할 수 있는 별도 DB**에 임의 UID로 데이터를 쓴다. 운영 연결 문자열을 사용하지 않는다.

```powershell
$env:PUZZLE_TEST_CONFIGURATION = 'Release'
$env:PUZZLE_TEST_POSTGRES = 'Host=127.0.0.1;Port=5432;Database=puzzle_test;Username=puzzle_test'
py -3 -B Server/Tests/test_receipts.py
py -3 -B Server/Tests/test_postgres.py
py -3 -B Server/Tests/test_profile.py
dotnet run --project Server/Tests/AuthFlow -c Release
Remove-Item Env:PUZZLE_TEST_POSTGRES
py -3 -B Server/Tests/test_receipts.py
py -3 -B Server/Tests/test_local.py
```

[저장소 비교](Tests/test_postgres.py)는 같은 카드로 시작해 배치, 설정, 팩 구매, 재시작과 이력 조회를 비교한다. 최초 저장 전후의 정기 조회, 카드 210장 보유 시 웨이브·변경 번호 일치, 게스트 복구와 탈퇴도 검사한다. [기본 HTTP 검사](Tests/test_local.py)는 상위 프로세스의 진행 DB 설정을 제거하고 임시 파일을 사용한다.
