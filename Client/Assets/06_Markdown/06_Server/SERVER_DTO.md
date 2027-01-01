# PuzleBattleGame 공유 DTO 상세

공유 DLL(`PuzleBattleShared.dll`, 네임스페이스 `PuzleBattleShared.Models`)의 구형 로그인·연동 DTO다. 현재 로그인·연동은 [게스트 인증 계약](../../../../Server/AUTH.md#http-계약)을 따른다. `UserData`·`RewardData`·`RewardType`의 필드는 [공유 DLL 표](../../../docs/SERVER.md#공유-dll-puzlebattleshareddll), `JsonUtility`용 public 필드 규칙은 [JsonUtility 호환](../../../docs/SERVER.md#jsonutility-호환)에 있다.

## AuthProvider (enum)

| 값 | 이름 | 설명 |
|----|------|------|
| 0 | None | 없음 |
| 1 | Guest | 게스트 로그인 |
| 2 | Google | 구글 로그인 |
| 3 | Apple | 애플 로그인 |
| 4 | Facebook | 페이스북 로그인 |

## AuthLoginRequest (class)

| 필드 | 타입 | 설명 |
|------|------|------|
| `provider` | AuthProvider | 로그인 제공자 |
| `providerUserId` | string | provider별 고유 유저 ID |
| `uid` | string | 기존 게스트 유저에 연동할 때 사용 |
| `nickname` | string | 신규 유저 기본 닉네임 |
| `email` | string | 소셜 이메일 |

## AuthLoginResponse (class)

| 필드 | 타입 | 설명 |
|------|------|------|
| `user` | UserData | 로그인된 유저 데이터 |
| `accessToken` | string | 서버 토큰 자리. 현재는 빈 문자열 |
| `isNewUser` | bool | 신규 생성 여부 |
| `isLinked` | bool | 계정 연결 여부 |
| `provider` | AuthProvider | 로그인 제공자 |
