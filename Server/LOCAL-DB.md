# Windows 개발 PC의 로컬 PostgreSQL

[서버 실행](README.md) · [진행 저장과 회귀 검사](POSTGRES.md) · [설치 및 실행 도구](Tools/LocalPostgres.ps1)

저장소 루트에서 **일반 사용자 PowerShell**로 실행한다. 이 도구는 현재 사용자의 `%LOCALAPPDATA%\BattlePuzzleGame\Postgres`만 사용한다. 다른 PostgreSQL 설치, Windows 서비스, 시스템 PATH, 기존 게임 계정은 변경하지 않는다.

## 처음 설치할 때

Windows x64에서 `curl.exe`, `tar.exe`를 사용한다. [PostgreSQL 배포 안내](https://www.postgresql.org/download/windows/)의 [EDB 바이너리](https://www.enterprisedb.com/download-postgresql-binaries) 중 17.12를 받아 [공식 SHA-256](https://get.enterprisedb.com/postgresql/postgresql-17.12-4-windows-x64-binaries.zip.sha256)을 대조하고 실행 파일·라이브러리·공유 파일만 푼다. 같은 ZIP을 미리 받았다면 `Setup -Archive 'C:\경로\파일.zip'`으로도 검증 후 설치할 수 있다.

```powershell
& .\Server\Tools\LocalPostgres.ps1 Setup
& .\Server\Tools\LocalPostgres.ps1 Status
```

처음 한 번 빈 포트를 선택해 저장한다. 재부팅 후에도 포트와 DB 파일이 유지된다. 설치한 뒤 `Setup`을 다시 실행하면 기존 서버를 시작하거나 실행 상태를 확인한다. 설치 완료 표식이 없는 기존 폴더는 덮어쓰지 않는다.

| `-Database` | DB와 로그인 역할 | 용도 |
|---|---|---|
| `Dev` (기본값) | `puzzle_dev` | Unity 로컬 개발 |
| `Test` | `puzzle_test` | 자동 테스트와 백업 복구 검증 |
| `Migration` | `puzzle_migration` | 이전 절차 검증 |

세 역할은 각각 자기 DB만 소유하며 슈퍼유저·DB 생성·역할 생성 권한이 없다. 서버는 `127.0.0.1`에서만 SCRAM 인증을 받는다. 무작위 암호를 담은 `*.pgpass` 파일은 현재 Windows 사용자만 접근할 수 있다. 암호 파일이나 클러스터 폴더를 프로젝트에 복사하거나 공유하지 않는다.

### 새 DB에 스키마 적용

`Setup`은 빈 DB 세 개를 만든다. [진행·이력](Sql/001_progress.sql)과 [계정](Sql/002_accounts.sql) 스키마를 **새 DB에만 순서대로 한 번** 적용한다. 이미 초기화한 DB에서는 이 단계를 건너뛴다.

```powershell
foreach ($target in 'Dev', 'Test', 'Migration') {
    & .\Server\Tools\LocalPostgres.ps1 Sql -Database $target -File Server/Sql/001_progress.sql
    & .\Server\Tools\LocalPostgres.ps1 Sql -Database $target -File Server/Sql/002_accounts.sql
}
```

## 평소에는

새 PowerShell 창에서 `Connect`를 실행하면 DB를 시작하고 현재 창과 그 자식 프로세스에만 `ProgressStore`와 `ConnectionStrings__Progress`를 설정한다. 연결 문자열은 암호 파일의 위치를 참조한다. 기존 API의 포트가 사용 중이면 별도 포트를 선택한다.

```powershell
& .\Server\Tools\LocalPostgres.ps1 Connect -Database Dev
& .\Server\Tools\LocalPostgres.ps1 Sql -Database Dev -Query 'SELECT current_database(), current_user, inet_server_port();'
dotnet run --project Server --launch-profile Local
```

게임과 [관리자 도구](../AdminTool/README.md)를 함께 사용하려면 위 `dotnet run` 대신 `.\AdminTool\Start.ps1`을 실행한다. 기존 파일 계정은 [사본 이전 절차](MIGRATION.md)로 복사한다. Unity의 Dev 서버 주소를 게임 API 포트에 맞춘다. PostgreSQL 포트는 로컬 서버에서만 쓴다. 파일 모드의 기존 계정을 자동으로 이전하지 않는다. 기존 설정을 유지하는 다른 창에서 서버를 시작하면 이 창의 연결 설정을 상속하지 않는다.

### 중지와 재시작

저장 중인 게임과 API를 먼저 종료한다. 세 DB가 같은 클러스터를 쓰므로 중지할 때 모든 테스트 연결도 끝난다. PC를 다시 켠 뒤 `Start`, `Connect`, `Sql` 중 하나로 사용을 재개한다.

```powershell
& .\Server\Tools\LocalPostgres.ps1 Stop
& .\Server\Tools\LocalPostgres.ps1 Start
& .\Server\Tools\LocalPostgres.ps1 Status
```

시작하지 못하면 설치 경로의 `postgres.log`와 `battle-puzzle.port`를 확인한다. 다른 프로세스가 해당 포트를 사용하는 경우 임의로 종료하지 않는다.

## 테스트와 백업 복구 검증

테스트 전용 창에서 [DB 회귀 검사](POSTGRES.md#검사)를 실행한다. 임의 UID로 테스트 데이터가 생성된다.

```powershell
& .\Server\Tools\LocalPostgres.ps1 Connect -Database Test
$env:PUZZLE_TEST_POSTGRES = $env:ConnectionStrings__Progress
py -3 -B Server/Tests/test_postgres.py
py -3 -B Server/Tests/test_receipts.py
py -3 -B AdminTool/Tests/test_admin.py
```

테스트와 다른 쓰기를 마친 후 검증한다. 백업 전후에 쓰기가 발생하면 행 비교 결과가 다를 수 있다.

```powershell
& .\Server\Tools\LocalPostgres.ps1 VerifyBackup -Database Test
```

1. `puzzle_test`를 읽어 `pg_dump -Fc`로 임시 백업을 만든다.
2. 새 `puzzle_test_restore` DB에 `pg_restore`를 실행한다. 같은 이름의 DB가 이미 있으면 중단하고 기존 DB를 그대로 둔다.
3. `puzzle_game`의 테이블별 행 수와 모든 열을 포함한 행별 SHA-256의 정렬된 집계값을 비교한다. 원문과 암호는 출력하지 않는다. 필수 테이블 5개와 계정 버전·감사 이력 번호 시퀀스 두 개의 현재 값 및 호출 여부도 대조한다.
4. 이번 호출에서 만든 복원 DB, 덤프, 임시 암호 파일을 정리한다. 원본에는 쓰지 않는다. 이 명령은 `Dev`와 `Migration`을 거부한다.

이 검사는 게임 테이블의 복원 여부를 확인한다. 보관용 백업을 남기지 않으며 S3 리플레이, 외부 인증 설정, 보호 키의 복구는 별도로 확인해야 한다.
