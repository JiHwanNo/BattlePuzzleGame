# AI 작업 문서

- [Codex 작업 규칙](AGENTS.md) · [Claude Code 가이드](CLAUDE.md)
- [팀 구성과 역할](Agents/AGENT_TEAM.md) · [아키텍처](Agents/AGENT_ARCHITECT.md) · [코딩](Agents/AGENT_CODING.md) · [리뷰](Agents/AGENT_REVIEW.md) · [컨벤션](Agents/AGENT_CONVENTION.md) · [이미지 프롬프트](Agents/AGENT_IMAGE_PROMPT.md)
- [시안 비교](Skills/present-design-options/SKILL.md) · [전장 스킨 추가](Skills/add-field-skin/SKILL.md) · [게임 UI 스크린샷](Skills/game-screenshots/SKILL.md) · [녹화 검증](Skills/record-verification/SKILL.md) · [커밋 검증](Skills/review-commit/SKILL.md) · [8방향 캐릭터](Skills/unity-8way-character/SKILL.md) · [밸런스 테스트](Skills/balance-test/SKILL.md)
- [Codex 탐색 및 검사 도구](Codex/README.md) · [클라이언트 작업 지도](../Client/docs/MAP.md)
- [플레이·녹화 전 서버 확인](../Server/README.md#플레이-테스트) · [클라이언트 API](../Client/docs/SERVER.md#api-엔드포인트-목록) · [계정 확인 조건](../Client/docs/GAME-FLOW.md#서버-계정-확인)

작업 규칙은 `AI/AGENTS.md`와 `AI/CLAUDE.md`에서 관리한다. 저장소 최상위의 같은 이름은 원본으로 연결되는 상대 심볼릭 링크다. 두 문서의 상대 링크는 `AI/` 기준이다. 프로젝트 스킬은 `AI/Skills`에서 관리하며 `.agents/skills`가 이 폴더를 가리킨다.

Windows에서 `git config --get core.symlinks`가 `false`이면 링크가 경로 한 줄만 담은 파일로 체크아웃될 수 있다. 이 경우 [작업 규칙 원본](AGENTS.md), [Claude 가이드 원본](CLAUDE.md)과 [프로젝트 스킬](Skills)을 직접 연다. 문서 검사와 링크 자체를 확인하는 회귀 검사의 범위는 [검사 안내](Codex/README.md#문서-검사-범위)에서 확인한다.
