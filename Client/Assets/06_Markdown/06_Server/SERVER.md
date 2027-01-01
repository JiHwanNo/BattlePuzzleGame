# Unity 계정 연동

[서버 실행과 상태 확인](../../../../Server/README.md#플레이-테스트) · [클라이언트 매핑](../../../docs/SERVER.md#콘텐츠와-c-매핑) · [서버 요청 형식](../../../../Server/JSON-API.md)

## 응답을 추적하는 순서

1. [네트워크 초기화](../../../docs/SERVER.md#네트워크-초기화-순서)와 [연결 환경](../../../docs/SERVER.md#환경)을 확인한다. [인증 모드](../../../../Server/AUTH.md#로컬에서-확인하기)에서는 게스트 발급 또는 자격 갱신을 먼저 확인한다.
2. [IdentityLayer](../../../docs/SERVER.md#identitylayer)에서 UID와 서버의 변경 번호를 확인한다. 프로필 조회와 카드·진행도 동기화는 별도 요청이다.
3. [API별 호출부](../../../docs/SERVER.md#api-엔드포인트-목록)와 [진행 요청](../../../../Server/PROGRESS.md)을 대조한다. 저장된 값은 [필드 사전](../../../../Server/STORAGE.md)에서 확인한다.
4. 배틀은 [기록 검증](../../../docs/SERVER.md#대전-기록-검증)에서 제출한 입력과 상대 기록, 최종 점수를 확인한다.

[공유 DLL의 DTO](SERVER_DTO.md) · [새 API 연결 절차](../../../docs/SERVER-API-GUIDE.md) · [로컬 서버 지원 경로](../../../../Server/README.md#서버-동작)
