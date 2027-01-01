# 로컬 계정 관리

[어드민툴 작업 계획](ROADMAP.md) · [서버](../Server/README.md) · [Windows DB 설치](../Server/LOCAL-DB.md) · [기존 계정 복사](../Server/MIGRATION.md) · [인증과 탈퇴](../Server/AUTH.md)

## 실행

저장소 루트에서 일반 사용자 PowerShell을 사용한다. [설치와 스키마 적용](../Server/LOCAL-DB.md#새-db에-스키마-적용)을 마친 로컬 `puzzle_dev`에 연결한다. 기존 서버가 실행 중이면 같은 포트에서 중복 실행하지 않는다.

1. 게임과 관리 서버가 꺼져 있으면 첫 창에서 `.\AdminTool\Start.ps1`을 실행한다. 게임은 `http://localhost:7777`, 관리 화면은 [http://127.0.0.1:7780/](http://127.0.0.1:7780/)이다. 게임 API와 관리 화면은 같은 프로세스에서 실행한다. Ctrl+C로 함께 종료한다.
2. 다른 창에서 `.\AdminTool\Start.ps1 CopyKey`를 실행한다. 관리 화면에 붙여넣고 **연결하기**를 누른 뒤 `Set-Clipboard -Value ''`로 클립보드를 비운다. 브라우저는 키를 메모리에만 유지한다.
3. 상단 환경이 **Local · puzzle_dev**인지 확인한다. UID 또는 닉네임으로 검색하고, 계정을 선택해 연동 서비스·잔액·진행 변경 번호를 확인한다. 작업을 마치면 **연결 종료**를 누른다.

[실행 스크립트](Start.ps1)는 로컬 매칭과 개발 UID를 켜고, 처음 실행할 때 관리자 키를 생성한다. Windows 사용자별 DPAPI로 보호한 키는 `%LOCALAPPDATA%\BattlePuzzleGame\Postgres\admin.dpapi`에 있다. 키를 교체할 때는 서버 종료 후 이 파일만 별도 보관하고 다시 시작한다. 키와 DB 접속 정보는 Git·Unity·채팅에 남기지 않는다.

Google 로그인까지 사용할 때는 처음에 `.\AdminTool\Start.ps1 -GoogleJson 'C:\개인폴더\client_secret.json'`을 실행한다. [승인된 URI](../Server/PROVIDERS.md)는 `http://localhost:7777/auth/callback/google`이다. 스크립트는 JSON 경로를 같은 개인 폴더의 `google-path.txt`에 기억한다. 파일을 옮기면 새 경로를 지정한다.

**파일 모드와 DB 모드는 독립적이다.** 기존 파일은 직접 이전할 때만 복사된다. 같은 UID로 파일 모드 서버를 다시 실행하면 과거 상태가 보일 수 있다. 개발 DB를 계속 사용하려면 위 스크립트로 시작한다.

## 계정 요약

계정 관리에서 UID 또는 닉네임을 검색한 뒤 목록에서 계정을 고른다. 좁은 화면에서는 선택한 계정으로 이동하며 **목록으로**를 누르면 선택한 행으로 돌아간다. 같은 닉네임이 있으면 상세 상단에서 전체 UID를 확인하고 복사한다.

- **보유 재화**는 골드·다이아의 합계와 무료·유료 잔액, 라이프와 다음 자연 충전 시각을 표시한다. 라이프의 분모는 자연 충전 한도다. 보상으로 받은 초과분까지 보유량에 포함한다.
- **미정산 골드**는 아직 잔액에 포함되지 않은 완주 보상 중 현재 한도 내 지급 가능한 금액이다. [로비 복귀](../Server/PROGRESS.md#진행과-정산) 후 새로고침해서 잔액을 대조한다.
- **마지막 저장 행동**에는 가장 최근 저장된 행동의 이름, 코드와 한국 시각을 표시한다. 진행 저장 전과 삭제 대기는 잔액을 표시하지 않는다. 모든 값은 조회 시점 기준이다. 새로고침하면 같은 페이지에 남아 있는 선택 계정을 다시 조회한다.

## 삭제와 초기화

- **계정 삭제**는 게스트와 연동 계정에 적용한다. 대상 UID 전체와 사유 2~120자를 입력하고 검토 후 확정한다. 사유에 개인정보나 인증 정보를 적지 않는다. 처리 중인 요청이 있거나 조회 후 버전이 변경되면 새로고침하고 다시 확인한다.
- 승인 시 기존 세션과 갱신을 차단하고 DB 진행·이력·영수증을 삭제한다. 앱에서 되돌릴 수 없다. Apple 연결 해제나 S3 정리가 필요하면 **삭제 대기**로 남는다. 해당 설정과 보호 키를 갖춘 서버에서 처리를 재시도한다. Google·Apple 서비스 자체의 사용자 계정은 유지된다.
- **개발 계정 초기화**는 진행 데이터를 지운다. 기본 계정과 Test UID는 다음 게임 접속 때 같은 UID로 새로 시작할 수 있다.
- **감사 이력**은 최근 50건의 처리 시각, 작업자, 대상 UID 해시 앞 12자리와 사유를 표시한다. 원본 파일과 백업은 별도로 관리한다.

## 코드와 검사

[AdminHost](AdminHost.cs)가 루프백 관리 포트에서 [화면](Web/index.html)과 관리자 API를 제공한다. [AdminAccounts](AdminAccounts.cs)는 `GET /admin/accounts`, `GET /admin/audit`를 처리한다. `POST /admin/delete`는 게임 서버의 [세션](../Server/GameSessions.cs)과 [계정 트랜잭션](../Server/DatabaseAccounts.cs)을 사용한다. API는 관리자 Bearer 키가 필요하다. 서버의 기본 실행 프로필에서는 관리 포트가 열리지 않는다. 이 로컬 도구는 외부에 공개하지 않는다.

검색 화면은 `GET /admin/accounts?compact=1`로 UID·닉네임·삭제 대기·요청 처리 여부만 받는다. 기존 목록 API는 이 옵션을 생략하면 종전 응답을 유지한다.

계정 선택 시 [SummaryAsync](AdminAccounts.cs)가 `GET /admin/accounts/{uid}`에서 정확한 UID의 한 행을 읽는다. 응답에는 계정 정보, 변경 번호, `serverUtc`와 `progress`가 있다. 미저장·삭제 대기는 `progress: null`이다. 재화 수량은 십진 문자열이다. [관리 화면](Web/admin.js)은 선택을 바꾸면 이전 조회를 취소하고 응답 UID를 대조한다.

[관리자 회귀 검사](Tests/test_admin.py)는 **테스트 DB 전용**이다. 임시 계정으로 권한, 요약 조회, 잔액 상한과 라이프 충전, 삭제 후 재접속 차단, 감사 이력과 초기화 경합을 확인한다.

```powershell
.\Server\Tools\LocalPostgres.ps1 Connect -Database Test
$env:PUZZLE_TEST_POSTGRES = $env:ConnectionStrings__Progress
$env:PUZZLE_TEST_CONFIGURATION = 'Release'
py -3 -B AdminTool/Tests/test_admin.py
```
