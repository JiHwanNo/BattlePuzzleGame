# 파일 계정을 빈 PostgreSQL DB로 이전하기

[서버 실행](README.md) · [저장 형식](STORAGE.md) · [DB 설치](POSTGRES.md) · [게스트와 계정 연동](AUTH.md)

[AccountMigration.RunAsync](AccountMigration.cs)는 중지한 파일 서버의 한 시점 백업을 사용한다. 기본 실행은 전체 적재와 건수 검증 후 롤백한다. `--apply`를 붙이면 검증을 통과한 전체 계정을 한 트랜잭션으로 확정한다.

## 준비

1. 기존 서버의 쓰기를 중단하고 `Data/player.json`과 `App_Data` 전체를 같은 시점에 백업한다. 이전 명령에는 두 경로의 **상위 폴더**를 절대 경로로 전달한다. 접근을 제한한 읽기 전용 사본을 사용한다. 원본에 이전 명령이 쓸 파일은 없다.
2. [초기 스키마](Sql/001_progress.sql)와 [계정 스키마](Sql/002_accounts.sql)를 순서대로 새 DB에 설치한다. 이전 전용 역할에 테이블 잠금과 조회·적재, 계정 변경 번호 시퀀스 사용 권한을 준다. 대상 DB의 게임 서버도 중지한다.
3. 기존의 `Data/player.json`과 호환되는 게임 규칙을 새 서버에 배포한다. [Apple 연결 해제](PROVIDERS.md)에 필요한 Data Protection 키와 앱 식별 설정, Google·Apple 설정, 사용 중인 리플레이 버킷 설정을 별도로 보존한다.
4. 서버 전용 환경에서 `ProgressStore=Postgres`와 `ConnectionStrings__Progress`를 설정한다. 연결 문자열과 갱신 자격, 암호화 키, 원본 파일을 명령 기록이나 저장소에 남기지 않는다.

이미 진행을 DB에 저장하고 인증 목록만 `App_Data/Postgres/Auth/accounts.json`에 둔 서버는 [DB 전환 안내](POSTGRES.md)를 따른다. 아래 명령은 파일 모드의 `App_Data/Auth`와 파일 진행만 읽는다.

## 검증과 적용

저장소 루트에서 아래 첫 명령을 실행한다. 종료 코드가 0인지 확인한 뒤 출력된 계정·진행·이력·영수증·게시 대기 건수를 백업과 대조한다. 승인한 사본과 빈 대상 DB가 그대로인 상태에서 두 번째 명령을 실행한다.

```powershell
dotnet run --project Server --no-launch-profile -- --import-accounts 'D:\Backups\FileServer'
dotnet run --project Server --no-launch-profile -- --import-accounts 'D:\Backups\FileServer' --apply
```

- 서버와 이전 도구는 같은 DB의 실행 잠금을 공유한다. 계정·진행·이력·영수증·관리 감사 테이블에 한 행이라도 있거나 다른 쓰기 작업이 잠금을 잡고 있으면 중단한다. 데이터 삭제와 덮어쓰기는 수행하지 않는다.
- 검증 실행과 확정 전 실패 시 트랜잭션의 모든 행을 롤백한다. PostgreSQL 시퀀스가 이미 발급한 계정 변경 번호는 건너뛸 수 있다.
- 명령이 중단되거나 커밋 결과를 수신하지 못했다면 재실행 전에 대상 DB의 행 수를 확인한다. 이전한 DB를 비우지 말고 재검증에는 새 DB를 사용한다.

## 범위와 점검

[개발 UID 검사](LocalProfileStore.cs)는 기본 프로필·개발 계정 폴더·[구형 DB 인증 이전](LegacyDatabaseAuth.cs)에 [같은 형식](JSON-API.md#통신-규칙)을 적용한다. 점이나 공백 등이 포함된 개발 UID가 있으면 이전을 중단한다. 저장본과 영수증에도 UID가 있으므로 프로필만 바꾸거나 UID를 자동 치환하지 않는다. 게스트 UID는 별도로 인증 목록과 대조한다.

| 원본 | 확인하는 내용 |
|---|---|
| `Data/player.json`, 기본 계정과 `App_Data/Accounts` | 기본 UID와 닉네임, 초기 잔액 범위, 대소문자를 구별하는 개발용 UID와 게스트 폴더를 확인한다. 새 계정의 초기값은 계속 서버 프로필이 제공한다. |
| `App_Data/Auth/accounts.json` | [GameSessions](GameSessions.cs)의 게스트 UID·갱신 자격, 제공자 연동, 보호된 Apple 자격, 탈퇴 상태와 정리 대상 버킷을 옮긴다. 게임 시작 전 게스트도 유지한다. 저장 기록이 있는 게스트의 진행이 사라지면 중단한다. 탈퇴 정리로 이미 삭제된 진행은 예외다. |
| `progress.json` 및 확정 영역 | [AccountFiles](AccountFiles.cs)로 단일 저장본 또는 확정된 영역을 복원한다. 구형 단일 파일은 [전장 복원 규칙](../Client/Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs)에 따라 저장 당시 좌표를 검증한 뒤 현행 전장에 옮긴다. 범위를 벗어나거나 겹친 카드가 있으면 전체 이전을 중단한다. 영역 해시와 잔액 범위, 미완료 팩 및 UID를 확인한다. 확정된 소유 카드의 ID는 전장 상태와 함께 유지한다. 미확정 슬롯과 이전 백업은 옮기지 않는다. |
| `History` 및 최근 이력 | [HistoryArchive](HistoryArchive.cs)로 확정된 256건 단위 페이지와 최근 이력을 순서대로 읽고 변경 번호와 잔액 범위를 확인한다. |
| `Receipts` 및 최신 영수증 | 요청 ID, UID, 승인 번호와 응답을 검증한다. 최신 영수증과 같은 사본은 한 번만 옮긴다. 남아 있는 최초 영수증에서 최신까지 변경 번호 중간의 공백과 중복을 검사한다. |
| 게시 대기 | 대기 중인 기록 ID와 계정의 원본 경기를 대조한다. 이전 명령에서는 S3에 게시하지 않는다. [서버 재시도](AccountStore.cs)에서 기존 버킷으로 게시한다. |

인증 도입 전 백업은 인증 폴더와 초기화 표식, 게스트 진행이 모두 없을 때만 읽는다. 영수증 도입 전의 승인 응답은 새로 만들지 않는다. 개발용 계정 폴더 전체가 사라졌거나 영수증 앞부분이 통째로 빠진 경우 남은 파일만으로 누락을 판별할 수 없다. 이전을 시작하기 전에 원본 파일 목록과 백업의 크기·해시를 대조한다.

## 전환과 복구

- 실제 접속을 열기 전에 새 서버에서 기존 기기의 갱신 자격으로 복귀한다. 이전 서버의 메모리에만 있던 접근 토큰은 만료된다. 대표 계정별 UID·잔액·카드·전장·거래 이력과 기존 요청의 재전송 결과를 확인한다. 탈퇴 대기와 게시 대기는 새 서버가 재개할 수 있다.
- 전환 전에 대상 DB의 별도 백업과 복원도 확인한다. 원본으로 복귀할 때는 새 서버부터 중단한다. 새 쓰기나 외부 게시·탈퇴 처리가 있었다면 이전 백업으로 바로 되돌리지 말고 변경 내역과 외부 상태를 대조한다.
- [이전 회귀 검사](Tests/test_migration.py)는 두 스키마가 설치된 **새 일회용 DB**의 연결 문자열을 `PUZZLE_TEST_MIGRATION`에 지정한 뒤 `py -3 -B Server/Tests/test_migration.py`로 실행한다. 임시 원본과 모의 S3를 사용하며 적용된 DB 행은 남긴다. 반복 검사에는 새 DB가 필요하다.
- [기본 UID와 첫 저장 검사](Tests/test_profile.py)는 `py -3 -B Server/Tests/test_profile.py`로 실행한다. `PUZZLE_TEST_POSTGRES`에 별도 일회용 DB를 지정하면 파일과 DB 양쪽에서 기본 UID와 개발 헤더의 허용 범위를 확인한다.
