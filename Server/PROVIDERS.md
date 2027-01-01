# Google·Apple 브라우저 로그인 설정

[서버 실행](README.md) · [계정 처리](GameSessions.cs) · [제공자 연동](ProviderLogin.cs)

## 서버 설정

활성화할 제공자의 세 값을 서버 프로세스의 환경 변수나 비밀 저장소에서 주입하고 서버를 다시 시작한다. [ProviderLogin.IsConfigured](ProviderLogin.cs)는 필수 값이나 반환 주소가 잘못된 제공자를 비활성화한다. 실제 자격 증명의 유효성은 로그인 시 제공자가 확인한다.

| 환경 변수 | 값 |
|---|---|
| `Auth__Google__ClientId` | Google 웹 애플리케이션 클라이언트 ID |
| `Auth__Google__ClientSecret` | 같은 클라이언트의 비밀번호 |
| `Auth__Google__RedirectUri` | 같은 PC의 개발 예시 `http://localhost:7777/auth/callback/google` |
| `Auth__Apple__ClientId` | Apple Services ID |
| `Auth__Apple__ClientSecret` | 해당 Services ID용으로 서명한 유효한 client secret JWT |
| `Auth__Apple__RedirectUri` | 소유한 HTTPS 도메인에 등록한 반환 주소. 경로는 `/auth/callback/apple` |

제공자 콘솔에는 환경 변수와 **완전히 같은 반환 주소**를 등록한다. 주소에 쿼리·프래그먼트·끝 슬래시를 붙이지 않는다. [서버](Program.cs)는 로컬 루프백에서 수신한다. 다른 기기나 Apple로 시험하려면 등록한 도메인의 HTTPS 프록시에서 해당 콜백만 이 서버로 전달한다. 개발용 UID 경로와 서버 전체를 인터넷에 공개하지 않는다.

비밀값·인가 코드·토큰을 Unity 에셋, 소스, 저장소의 실행 프로필, 스크린샷에 넣지 않는다. 프록시와 모니터링에서도 요청 쿼리·본문, 인증 헤더, 리디렉션 주소 기록을 제외한다.

## Google

1. [Google Cloud 콘솔](https://console.cloud.google.com/)에서 개발용 프로젝트를 선택하거나 새로 만든다. 로컬 테스트에는 Dev 프로젝트 하나면 된다. [Google OAuth 정책](https://developers.google.com/identity/protocols/oauth2/policies)에 따라 Alpha와 Live를 별도 환경으로 배포할 때는 각각 별도의 Google Cloud 프로젝트에 웹 클라이언트를 만든다. 클라이언트 이름의 `-Dev`는 관리용 표시다. Live에는 운영용 반환 주소만 등록한다.
2. [Google Auth Platform → Branding](https://console.cloud.google.com/auth/branding)에서 시작하기를 누르고 앱 이름, 지원 이메일, 연락처를 입력한다. 개인 Gmail로 시험하려면 External을 선택하고 [Audience](https://console.cloud.google.com/auth/audience) → Test users → Add users에서 테스트 계정을 추가한다. [동의 화면 안내](https://developers.google.com/workspace/guides/configure-oauth-consent)
3. [Clients](https://console.cloud.google.com/auth/clients) → Create client → **웹 애플리케이션**을 선택한다. 같은 PC에서 테스트할 때 **승인된 리디렉션 URI**에 `http://localhost:7777/auth/callback/google`을 등록한다. [Google 웹 서버 설정](https://developers.google.com/identity/protocols/oauth2/web-server)
4. 생성 직후 Client ID와 Client Secret이 든 JSON을 다운로드해 저장소 밖에 안전하게 보관한다. 비밀번호 전체는 생성할 때만 확인할 수 있다. [클라이언트 관리](https://support.google.com/cloud/answer/15549257)
5. 저장소 루트의 PowerShell에서 아래 명령을 실행한다. 파일 경로를 물으면 다운로드한 JSON의 전체 경로를 따옴표 없이 입력한다. 서버를 종료한 후에는 이 PowerShell 창을 닫는다.

```powershell
$file = Read-Host 'Google OAuth JSON 경로'
$web = (Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json).web
$uri = 'http://localhost:7777/auth/callback/google'
if (!$web.client_id -or !$web.client_secret -or $web.redirect_uris -cnotcontains $uri) {
    throw '웹 애플리케이션 JSON과 리디렉션 URI를 확인하세요.'
}
$env:Auth__Google__ClientId = $web.client_id
$env:Auth__Google__ClientSecret = $web.client_secret
$env:Auth__Google__RedirectUri = $uri
dotnet run --project Server --launch-profile Local
```

[게스트로 접속](AUTH.md#로컬에서-확인하기)한 뒤 옵션에서 Google 연동을 선택한다. 서버는 `openid email` 범위와 S256 PKCE를 사용한다. 브라우저는 승인 후 `GET /auth/callback/google`로 복귀한다. 계정 연결에는 검증된 `sub`만 쓰고 이메일은 보관하지 않는다. [Google OpenID Connect](https://developers.google.com/identity/openid-connect/openid-connect)

## Apple

현재 로그인 구현은 유지하고 개발자 계정 설정과 실계정 검증은 보류한다. 그동안 `Auth__Apple__*` 환경 변수는 비워 둔다. 게스트 접속과 Google 연동은 독립적으로 사용할 수 있다.

1. Apple은 웹 서비스 인증에 Sign in with Apple을 사용하는 기존 App Store 앱이 필요하다고 안내한다. [서비스 구성과 선행 조건](https://developer.apple.com/documentation/signinwithapple/configuring-your-environment-for-sign-in-with-apple)을 먼저 확인한다.
   - [Identifiers](https://developer.apple.com/account/resources/identifiers/list)에서 앱의 기본 App ID에 Sign in with Apple을 활성화한다. + → Services IDs에서 고유한 Services ID를 만들고 Sign in with Apple → Configure에서 기본 App ID를 연결한다. [웹 로그인 구성](https://developer.apple.com/help/account/capabilities/configure-sign-in-with-apple-for-the-web)
   - Domains and Subdomains에 보유 도메인, Return URLs에 실제 HTTPS 주소를 등록한다. 예시로 `login.example.com`과 `https://login.example.com/auth/callback/apple`을 각각 소유한 주소로 바꾼다. IP 주소나 localhost를 사용할 수 없다.
   - [Keys](https://developer.apple.com/account/resources/authkeys/list) → + → Sign in with Apple → Configure에서 같은 기본 App ID를 선택한다. 등록 후 Key ID를 기록하고 개인 키 파일(.p8)을 한 번만 다운로드할 수 있으므로 저장소 밖에 안전하게 보관한다. Team ID는 [개발자 계정](https://developer.apple.com/account/)의 Membership details에서 확인한다. [개인 키 발급](https://developer.apple.com/help/account/capabilities/create-a-sign-in-with-apple-private-key/)
2. Apple 키로 ES256 client secret을 생성한다. 발급자는 Team ID, 수신자는 `https://appleid.apple.com`, 주체는 Services ID다. 유효기간은 최대 15,777,000초이며 만료 전에 갱신한다. 서버에는 서명한 JWT만 주입하고 개인 키는 별도로 관리한다. [Apple client secret 생성](https://developer.apple.com/documentation/accountorganizationaldatasharing/creating-a-client-secret)
3. 이름과 이메일 없이 코드를 요청한다. `POST /auth/callback/apple`에 `application/x-www-form-urlencoded` 본문이 전달되도록 프록시를 설정한다. [브라우저 응답 형식](https://developer.apple.com/documentation/signinwithapple/incorporating-sign-in-with-apple-into-other-platforms)

## 검증과 탈퇴

- `Start`는 서버의 일회용 상태값과 제공자별 nonce를 사용한다. `ExchangeAsync`는 인가 코드를 서버에서 교환하고, [Microsoft IdentityModel](https://www.nuget.org/packages/Microsoft.IdentityModel.Protocols.OpenIdConnect/)과 각 제공자의 공개 키로 서명·발급자·클라이언트 ID·유효 시간·nonce를 확인한다. 서버가 재시작되거나 제공자 서명 키가 교체되어 진행 중인 인증이 실패하면 처음부터 다시 시작한다. [Apple 토큰 검증](https://developer.apple.com/documentation/signinwithapple/verifying-a-user)
- Apple 갱신 토큰은 별도의 용도로 보호한 암호문만 계정에 저장한다. 운영 환경에서는 [ASP.NET Core Data Protection 키 저장소](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0)를 영속화하고 접근 권한과 저장 시 암호화를 구성한다. 서버 교체 시 키와 앱 식별 구성을 유지하지 않으면 기존 암호문을 복구할 수 없다.
- `RevokeAppleAsync`는 저장한 갱신 토큰을 복원해 [Apple 철회 API](https://developer.apple.com/documentation/signinwithapplerestapi/revoke-tokens)에 제출한다. 일시적 장애는 재시도할 수 있다. 토큰이나 보호 키를 잃어 철회할 수 없어도 탈퇴 요청은 처리하고 [Apple 계정의 수동 연결 해제](https://support.apple.com/en-us/102571)를 안내한다. 출시 전에는 제공자의 연결 해제 알림 처리도 확인한다. [Apple TN3194](https://developer.apple.com/documentation/technotes/tn3194-handling-account-deletions-and-revoking-tokens-for-sign-in-with-apple)

## 실제 계정 확인 순서

먼저 저장소 루트에서 `dotnet run --project Server/Tests/AuthFlow`를 실행한다. [제공자 검사](Tests/AuthFlow/ProviderTests.cs)는 임시 서명 키와 모의 HTTPS 응답으로 코드 교환, ID 토큰의 검증과 거부, Apple 갱신 토큰 보호와 복원 실패를 확인한다. 실제 클라이언트 등록이나 외부 연결은 다음 절차로 확인한다.

1. 전용 테스트 계정으로 연결을 시작하고 브라우저에서 취소한다. 기존 게임 UID와 잔액이 유지되어야 한다.
2. 다시 시작해 승인한 뒤 앱 재실행과 동일 제공자 재로그인에서 처음 연결한 게임 UID로 돌아오는지 확인한다.
3. 다른 제공자의 반환 주소나 이미 처리한 콜백으로 계정이 바뀌지 않는지 확인한다. 로그인 테스트에 사용한 계정만 대상으로 탈퇴와 Apple 연결 해제 결과를 확인한다.
