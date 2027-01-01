# 게스트 로그인과 계정 복구

[서버 실행과 설정](README.md) · [게임 접속 흐름](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [옵션](../Client/docs/LOBBY-TABS.md#옵션) · [제공자 설정](PROVIDERS.md) · [진행 요청](JSON-API.md)

## 로컬에서 확인하기

1. 저장소 루트에서 `dotnet run --project Server --launch-profile Local`을 실행한다. 이전 서버가 실행 중이면 새 버전으로 다시 시작한다.
2. Unity [ServiceSettings.asset](../Client/Assets/04_Resources/ServiceSettings.asset)에서 Environment를 Dev로 두고 Test UID를 비운 뒤 **Dev Guest Login**을 켠다. Dev 서버 주소는 `http://localhost:7777`이다.
3. TitleScene에서 시작한다. 앱이 세션을 발급받고 서버가 정한 `g.`로 시작하는 UID로 접속한다. 카드 한 장을 배치해 저장한 뒤 재생을 중지하고 다시 시작한다. 같은 닉네임과 배치가 복원되어야 한다.
4. 옵션에서 Google 또는 Apple을 누른다. [서버 설정](PROVIDERS.md)이 없는 서비스는 사용할 수 없다고 표시한다. 연동하기는 현재 진행을 유지한다. 불러오기는 그 제공자에 연결된 게임 계정으로 전환한다.
5. 이미 연동한 다른 테스트 계정으로 복구한 뒤 이전 기기의 다음 요청이 거절되는지 확인한다. 로그아웃·탈퇴는 전용 테스트 계정으로만 확인한다.

| Unity 설정 | 서버가 선택하는 계정 |
|---|---|
| Dev, Test UID 입력 | 지정한 개발 계정이 우선한다. 게스트 저장 자격을 읽거나 지우지 않는다. |
| Dev, 빈 UID, Dev Guest Login 끔 | 기존 기본 계정. 기본값은 `local-001`이다. |
| Dev, 빈 UID, Dev Guest Login 켬 | 서버별로 기기에서 복구하거나 처음에 게스트를 생성한다. |
| Alpha·Live | Test UID를 무시하고 세션을 사용한다. 원격 인증 요청은 HTTPS가 필요하다. |

로컬 실행 프로필에서만 `EnableDevUid`와 `EnableLocalAccount`를 켠다. 프로필 없이 실행하면 두 옵션은 기본적으로 꺼지고 모든 `/user/*` 호출에 세션이 필요하다. 게스트 UID에는 개발용 헤더가 허용하지 않는 점이 포함된다. 외부 공개 전에는 [배포 준비](DEPLOYMENT.md#외부-테스트-전-준비)를 확인한다.

## 계정과 세션 규칙

- 최초 접속에서만 게스트를 만든다. 기기 자격이 있으면 먼저 갱신한다. 네트워크 실패·서버 장애·기기 저장소 오류 때 임의로 계정을 교체하지 않는다. 게스트도 최초 `open`에 서버 기본값만 사용한다.
- 게임 계정 하나에 Google 하나, Apple 하나를 연결할 수 있다. 같은 제공자 계정을 다른 게임 UID에 중복 연결하거나 기존 연결을 덮어쓰지 않는다. 이메일이 같아도 자동 병합하지 않는다.
- **새 기기의 복구 성공을 우선한다.** 복구가 확정되면 기존 기기의 접근·갱신 자격이 모두 무효가 된다. 이전 기기는 다음 서버 요청에서 종료를 확인하고 새 게스트로 시작한다. 두 계정의 저장 중인 요청이 끝나기 전에는 교체를 보류한다.
- 다른 계정을 불러오기 전에 지금 사용하던 게스트를 유지하려면 먼저 연동한다. **미연동 게스트에서 다른 계정 복구를 확인하고 성공하면 원래 게스트는 삭제된다.** 원래 계정이 연동된 경우에는 로그아웃되며 다시 복구할 수 있다.
- 접근 토큰은 15분간 유효하며 서버 재시작 때 만료된다. 갱신 토큰은 같은 기기에서 재사용하며 별도 시간 만료가 없다. 로그아웃·계정 복구·탈퇴로 폐기한다. 미연동 게스트가 기기 자격을 잃으면 외부 계정으로 복구할 수 없다.
- 미연동 게스트와 현재 사용할 수 있는 연동 제공자가 없는 계정은 로그아웃할 수 없다. 탈퇴는 게스트도 가능하다. 확인 후 승인되면 되돌릴 수 없다. 로그아웃과 탈퇴 후에는 타이틀에서 새 게스트로 시작한다.

## HTTP 계약

JSON 필드는 camelCase다. 게임 요청은 `Authorization: Bearer <accessToken>`을 사용한다. 개발 헤더를 섞지 않는다. `uid`는 선택 권한이 없으며 행동 본문과 세션이 일치해야 한다. 모든 인증 응답은 캐시하지 않는다.

| 메서드와 경로 | 요청 | 결과 |
|---|---|---|
| POST `/auth/guest` | 빈 객체 | 새 `LoginSession` |
| POST `/auth/refresh` | `refreshToken` | 같은 UID의 새 접근 토큰과 기존 갱신 토큰 |
| POST `/auth/start` | Bearer, `provider`는 `google` 또는 `apple`, `link`는 연동이면 true, 복구면 false. 생략·null은 400 | 시스템 브라우저에 열 `url`과 앱에만 보관할 `pollToken` |
| GET `/auth/callback/google` | 브라우저의 쿼리 | 일회용 상태를 확인하고 코드를 검증한 뒤 게임 복귀 안내 |
| POST `/auth/callback/apple` | 브라우저의 폼 | 위와 같은 검증과 안내 |
| POST `/auth/poll` | Bearer와 `pollToken` | `status`와 성공 시 `session`. 시작한 기기의 최종 조회에서만 변경 확정 |
| POST `/auth/cancel` | Bearer와 `pollToken` | 진행 중인 시도를 취소한다. 이미 확정된 결과는 되돌리지 않는다. |
| POST `/auth/logout`, `/auth/delete` | Bearer와 빈 객체 | 승인 시 `{"ok":true}`. 계정 요청 처리 중이거나 미연동 로그아웃은 409, 연동 제공자가 모두 비활성인 경우 로그아웃은 503 |

두 콜백은 [GameText.Get](GameText.cs)으로 서버 빌드에 포함된 [게임 문구 표](../Client/docs/LOCALIZATION.md#문구-표)의 `account.return_to_game`을 읽어 한국어와 영어로 복귀 방법을 함께 안내한다.

`LoginSession`은 `uid`, `accessToken`, `refreshToken`, `googleLinked`, `appleLinked`, `googleAvailable`, `appleAvailable`을 보낸다. 같은 계정에 연결한 응답에서 빈 `refreshToken`은 기기의 기존 갱신 토큰을 유지하라는 뜻이다.

브라우저 요청은 5분 동안 유효하다. 같은 계정에서 다시 시작하면 진행 중인 이전 시도를 폐기한다. 확정된 응답은 확정 시점부터 5분간 원래 접근 토큰과 `pollToken`으로 재조회할 수 있다. 발급된 세션이 교체되거나 서버가 재시작하면 재조회할 수 없다. 취소 요청도 같은 토큰으로 재전송하면 취소 결과를 다시 받는다. 응답이 없으면 두 번 재시도하고 이후에는 결과 미확인으로 안내한다. 앱을 유지한 상태에서 다음 인증 요청이 오면 원래 접근 토큰으로 결과를 먼저 조회한다. `pending`은 대기, `ok`는 성공, `conflict`는 중복 연동, `not_linked`는 복구할 계정 없음, `cancelled`·`timeout`·`unavailable`은 취소·시간 초과·검증 실패다. 콜백 재사용은 400, 인증 실패는 401, 제공자 미설정은 시작 시 503이다.

## 저장과 탈퇴 처리

[GameSessions](GameSessions.cs)는 UID, 갱신 토큰 다이제스트, 제공자별 주체 ID, 보호된 Apple 철회 자격, 게시 버킷과 삭제 상태를 관리한다. 접근 토큰과 브라우저 인증 대기는 재시작하면 사라진다.

- [세션 색인](SessionIndex.cs)은 해시로 자격을 조회한다. 재발급·교체·탈퇴 시 이전 토큰을 즉시 제거한다. 만료 시각은 매 요청에서 확인하며 탈퇴 정리 주기에도 기한이 지난 항목을 제거한다.
- [게임 요청](AccountRouter.cs)과 인증 변경은 대상 UID에서만 순서를 조율한다. 복구는 원래 계정과 복구 대상을 함께 예약하며, 같은 외부 계정의 연동은 제공자와 주체 ID별로 한 번에 하나씩 처리한다. 처리 중인 게임 요청이 있으면 탈퇴·관리자 삭제는 409, 복구 조회는 `pending`이다.
- 파일 모드의 인증 목록은 하나의 파일이므로 교체를 순차 처리한다. 인증 변경에 실패하면 이전 메모리 정보와 색인을 유지한다. 첫 `open` 진행도 저장 후 생성 이력 기록만 실패하면 503이다. 같은 요청 ID와 내용을 다시 보내면 생성 이력을 복구하고 저장한 영수증을 반환한다.

- [DB 모드](POSTGRES.md)는 `puzzle_game.accounts`를 사용한다. DB마다 서버 한 개만 실행한다. [관리자 도구](../AdminTool/README.md)에서 삭제를 승인하면 세션을 차단하고 진행 상태와 이력·영수증을 정리한다. 외부 작업이 남으면 삭제 대기 상태를 유지한다.
- 파일 모드는 `App_Data/Auth/accounts.json`을 임시 파일로 쓴 뒤 교체한다. Windows에서 파일이 잠기면 최대 310ms 동안 재시도하고, 교체 실패 시 기존 자격을 유지하고 503을 반환한다. 저장 루트에 초기화 표식 `auth.initialized`, `Auth` 폴더 또는 게스트 진행 폴더가 남아 있는데 인증 목록이 없으면 기동을 중단한다. 인증 목록에 기존 게스트 진행 폴더의 UID가 빠졌거나 미연동 게스트의 갱신 정보가 손상된 경우에도 중단한다. 이때 같은 시점의 백업에서 목록과 진행 데이터를 복원한다. [게임 진행 파일](STORAGE.md#파일과-조회-경로)은 인증 목록과 함께 백업한다. [AccountRouter](AccountRouter.cs)는 최초 open 후 진행 파일 생성 이력을 인증 목록에 남긴다. 기존 파일 저장 계정도 진행 파일을 처음 확인할 때 기록한다. 이후 진행 폴더가 사라지면 해당 계정의 요청에 503을 반환하고 초기화를 막는다. Apple 철회에는 별도로 ASP.NET Core Data Protection 키도 필요하다.

[DeviceSessionStore](../Client/Assets/02_Scripts/Manager/UserData/DeviceSessionStore.cs)는 서버 주소별로 Windows 자격 증명 관리자, [Android Keystore](../Client/Assets/Plugins/Android/DeviceSecrets.java), [iOS Keychain](../Client/Assets/Plugins/iOS/DeviceSecrets.mm)을 사용한다. Windows에서 한 사용자의 같은 서버 자격은 첫 인증부터 실행 창 하나만 사용한다. 다른 창에서는 기존 창을 닫은 후 재시도한다. 서버 변경·인증 해제·플레이 종료 시 실행 잠금을 해제한다. 같은 사용자의 서버별 잠금 파일로 비교와 저장을 직렬화한다. 복구를 시작한 창이 결과를 확인할 때까지 다른 창에서 자격을 지우거나 교체할 수 없다. 최초 발급·갱신·복구·종료 응답은 요청 당시의 자격과 현재 값이 같을 때만 반영한다. 지원하지 않는 에디터에서는 평문에 저장하지 않고 인증을 중단한다.

[AccountRemoval](AccountRemoval.cs)은 승인 직후 세션을 막은 계정의 진행 데이터와 연동 정보를 정리한다. 약 10초마다 남은 삭제를 다시 시도한다. Apple 연결 해제와 S3의 세 모드 최신 원본 삭제가 끝날 때까지 필요한 자료를 유지한다. 게시한 버킷과 다시 연결해야 해당 버킷의 작업이 완료된다. 보호 키가 손실된 경우 [Apple 수동 해제](PROVIDERS.md#검증과-탈퇴)를 안내한다. 이전 객체 버전·백업·다른 참가자의 저장본은 별도 보관·삭제 정책이 필요하다. Apple 철회가 일시적으로 실패하면 재시도 중에 다른 UID로 같은 Apple 계정을 연결할 수 없다.

## 자동 검사

- [DB 인증 검사](Tests/AuthFlow/DatabaseTests.cs)는 [일회용 PostgreSQL](POSTGRES.md#검사)을 지정한 경우에만 실행한다. 한 UID의 잠금을 유지한 채 다른 UID의 요청 승인, 탈퇴 후 대기 요청 거절, 외부 계정 동시 연동과 기기 교체를 확인한다.
- [프로필 검사](Tests/test_profile.py)는 잘못된 개발 UID와 첫 저장 이력 기록 실패 후의 재시작을 확인한다.
- `py -3 -B Server/Tests/test_local.py -k test_guest`로 발급·복귀·인증 강제·타 계정 요청 차단·탈퇴·게시 버킷 재연결을 검사한다.
- `dotnet run --project Server/Tests/AuthFlow -c Release`로 모의 서명과 잘못된 응답 거부, 실제 HTTP 콜백 처리, 취소·중복 연동·기기 전환·만료·로그아웃과 연동 여부 누락·만료 직전 승인 재조회·인증 목록 유실을 검사한다.
- `dotnet run --project Client/Tests/UserData -c Release`로 클라이언트의 재접속과 응답 처리, 세션 만료, 다른 실행 창의 자격 보존과 취소 재시도를 검사한다. 외부 계정과 실기기 검사는 [별도 절차](PROVIDERS.md#실제-계정-확인-순서)를 따른다.
