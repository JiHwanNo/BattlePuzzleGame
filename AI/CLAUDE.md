# PuzleBattleGame - Claude Code 가이드

공통 규칙 원본은 아래 import로 함께 로드되는 [AGENTS.md](AGENTS.md)다. 따로 다시 읽지 않는다. 두 문서의 링크는 `AI/` 기준, Unity 경로는 `Client/` 기준이다.

@AGENTS.md

## Claude Code 보충

AGENTS.md 요약에 없어 놓치기 쉬운 규칙만 적는다. 원문과 나머지 규칙은 [개발 규칙](../Client/docs/DEVELOPMENT.md)에 있다.

- `??`·`?.` 대신 명시적 null 검사와 `if`를 쓴다. 람다 본문은 3줄 이하, 넘으면 메서드나 지역 함수로 분리한다.
- `PuzzleCore/Module/` 하위(Model)는 `UnityEngine`을 참조하지 않는다. 로그는 `Action<string> OnLog`로 내보내고, 랜덤은 `PuzzleRandom`, 시간은 논리 프레임만 쓴다.
- `RuleData`·`GridPos` 등 JSON struct는 `== null` 비교가 컴파일되지 않는다. 파싱 실패는 class 컨테이너의 null로 감지한다.
- `List.Sort()`는 불안정 정렬이다. 삽입 순서에 의존하면 처리 순서를 나누거나 타이브레이커를 둔다.

## 작업별로 읽을 절

| 작업 | 읽을 곳 |
|---|---|
| 구현 파일 찾기 | [빠른 경로](../Client/docs/MAP.md#작업별-빠른-경로) · [문서 목록](../Client/docs/README.md) |
| C# 작성·수정 | [코딩 규칙](../Client/docs/DEVELOPMENT.md#코딩-규칙) |
| 데이터·정렬·기믹·뷰 액션·최적화·풀 | [주의사항](../Client/docs/DEVELOPMENT.md#주의사항-known-pitfalls)의 해당 절 |
| Model·리플레이 | [결정론 보장](../Client/docs/ARCHITECTURE.md#5-결정론-보장) |
| 블럭·기믹 추가 | [확장 체크리스트](../Client/docs/MAP.md#새-블럭기믹-추가-기믹-컴포지션) · [기믹 확장 지침](../Client/Assets/06_Markdown/02_Ingame/INGAME_GIMMICK.md) |
| UI·프리팹·버튼 | [UI 배치와 연결](../Client/docs/DEVELOPMENT.md#ui-배치와-연결) · [프리팹 구조](../Client/Assets/06_Markdown/00_Guide/PREFAB_STRUCTURE.md) |
| 서버 API·DTO | [API 표](../Client/docs/SERVER.md#api-엔드포인트-목록) · [Unity 네트워크](../Client/Assets/06_Markdown/06_Server/SERVER.md) |
| 커밋 전 리뷰 | [리뷰 체크리스트](../Client/docs/CONVENTIONS.md) |
