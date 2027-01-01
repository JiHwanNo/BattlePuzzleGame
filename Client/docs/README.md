# 프로젝트 문서

기획을 이어갈 때는 [기획 검토 목록](TODO.md)에서 우선순위와 남은 결정을 확인하고 [시작 자금별 실험](PLAYTEST.md#2026-12-30-시작-자금과-완주-보상-비교)과 담당 사양을 함께 본다.

## 1. 사양서

[게임 사양서](SPEC.md)에서 게임의 목표와 전체 플레이 흐름을 읽는다. 앱 실행과 화면 전환은 [게임 플로우 사양서](GAME-FLOW.md), 각 기능의 규칙은 [영역별 사양서](SPEC.md#영역별-사양서)에서 확인한다.

## 2. 구현 현황

[구현 현황](IMPLEMENTATION.md)은 게임 플로우·로비·인게임·카드별로 구현·부분 구현·기획 상태와 현재 코드 위치를 기록한다. 기능을 수정할 때는 [코드 지도](MAP.md), 화면의 실제 아이콘과 원화는 [스타일 가이드](ART-STYLE.md), 이전 변경 근거는 [변경 이력](CHANGELOG.md)에서 확인한다.

실행 방법은 [프로젝트 README](../README.md), 작업 규칙은 [AGENTS.md](../../AI/AGENTS.md)와 [코드 리뷰 체크리스트](CONVENTIONS.md)에 있다.

[작업별 개발 규칙](DEVELOPMENT.md) · [Codex 탐색 도구](../../AI/Codex/README.md) · [터미널 진단](../../AI/Codex/README.md#4-터미널에서-문제-진단과-개선-확인)

[계정 관리](../../AdminTool/README.md) · [저장소 구성](../../README.md) · [AI 작업 문서](../../AI/README.md) · [서버 코드 지도](../../Server/README.md#서버-코드-지도)

## 문서 목록

| 문서 | 내용 | 언제 읽을까? |
|------|------|-------------|
| [../../AI/AGENTS.md](../../AI/AGENTS.md) | Codex 공통 원칙, 작업 순서, 상세 규칙 진입점 | 항상 (기본 규칙) |
| [DEVELOPMENT.md](DEVELOPMENT.md) | C# 코딩 규칙, 주제별 주의사항, 이미지 시안 절차 | 개발·이미지 작업 시 |
| [모바일 빌드](MOBILE-BUILD.md) | GitHub Actions에서 C# 컴파일 검사와 Android·iOS 앱 또는 독립 콘텐츠 팩 빌드 | 로컬 실행·러너 준비·결과 다운로드 시 |
| [../../AI/CLAUDE.md](../../AI/CLAUDE.md) | Claude Code 호환용 기존 가이드 | Claude Code 사용 시 |
| [ARCHITECTURE.md](ARCHITECTURE.md) | MVC, 데이터 흐름, 리플레이, 게임 흐름, 폴더 구조 | 아키텍처 이해 시 |
| [게임 사양서](SPEC.md) | 게임 목표, 전체 플레이 흐름과 영역별 사양 목차 | 게임 규칙을 찾거나 수정할 때 |
| [게임 플로우 사양서](GAME-FLOW.md) | 스플래시·로딩·로비·인게임의 준비 작업, 화면 전환과 복귀 조건 | 앱 시작·다운로드·게임 진입을 설계할 때 |
| [언어와 폰트](LOCALIZATION.md) | 문구 표와 로컬 키, 표시 언어 결정, 언어 폰트 팩의 배포와 설치 | 화면 문구를 추가하거나 언어·폰트를 다룰 때 |
| [구현 현황](IMPLEMENTATION.md) | 각 영역의 구현 여부와 확인할 코드 | 사양의 현재 반영 범위를 확인할 때 |
| [기획 검토 목록](TODO.md) | 플레이 장면별 질문, 비교 조건과 담당 사양 | 다음에 정할 규칙을 찾을 때 |
| [플레이 테스트 메모](PLAYTEST.md) | 시작 자금별 난이도 실험, 봉쇄 비교, 에디터 피드백과 확인 기준 | 테스트 피드백을 반영하고 재확인할 때 |
| [Unity 기술 자료](../Assets/06_Markdown/README.md) | 씬 배선·맵 편집·리플레이·프리팹 확인 경로 | 에디터에서 연결 상태를 대조할 때 |
| [Blender 캐릭터 제작](BLENDER-CHARACTERS.md) | 캐릭터 파일 검사·미리보기와 8방향 동작 제작 계획 | 전장 캐릭터를 제작할 때 |
| [로비 사양서](LOBBY-DEFENSE.md) | [일반·유료 상점](LOBBY-TABS.md#상점), 전장 배치, 자동 방어·보상·스테이지 진행 | 로비 플레이 설계 시 |
| [로비 검증 기준](LOBBY-VERIFICATION.md) | 로비 단계별 통과 기준, 첫 전투 검증 시나리오, 남은 결정 | 로비 규칙을 검증할 때 |
| [로비 테스트 배치와 리뷰 기준](LOBBY-TEST.md) | 고정 배치도, 봉쇄·재배치, 1~20단계 기준표, [30단계까지 확장 실험](../../AI/Skills/balance-test/references/EXTENDED.md)과 [밸런스 테스트 스킬](../../AI/Skills/balance-test/SKILL.md) | 로비 밸런스 변경 전후를 리뷰할 때 |
| [로비 탭 사양서](LOBBY-TABS.md) | 하단 다섯 탭의 역할, 상단 바·[시즌 대전 이력](LOBBY-TABS.md#시즌-대전-이력)·탭 전환·배치 모드 공통 규칙, 소셜·클랜 탭과 옵션 아이콘 | 탭 화면과 탭 사이 흐름 설계 시 |
| [인게임 사양서](INGAME-BATTLE.md) | 퍼즐 한 판의 진행·득점·승패, 리플레이 상대, 방어선 연동안 | 인게임 배틀 설계 시 |
| [배틀 리그와 시즌 정산](LEAGUE.md) | [시즌 운영 기획안](LEAGUE-SEASON.md), [상대 등급 보정과 강등 보호](LEAGUE-RATING.md), [점수 비교](../../Design/BattleLeague/season-pace.html), [챔피언과 월드 순위](LEAGUE.md#챔피언-진입과-월드-순위), [판정 예시](LEAGUE.md#판정-예시), [테스트 규칙](LEAGUE.md#로컬-테스트-규칙), 시즌 전환·승급·내역 확인 흐름과 미정 사항 | 리그 설계를 이어갈 때 |
| [카드 사양서](LOBBY-CARDS.md) · [초기 유닛 후보](LOBBY-CARD-CANDIDATES.md) · [바닥 트랩](LOBBY-TRAPS.md) | 카드 팩 선택과 등급별 공개 연출, 별의 모래 강화, 합성 | 상점 개봉과 카드 수집·성장 설계 시 |
| [밸런스 기준서](BALANCE.md) | 유닛·스테이지·재화·대전 수치의 기준과 검증 | 수치 조정 시 |
| [아이템·재화 사양서](ITEMS-AND-CURRENCIES.md) | 재화의 획득·소비, 일반·황금 모래와 [35등급 다이아 보상표](ITEMS-AND-CURRENCIES.md#35등급-다이아-보상표) | 성장 경제와 등급별 보상 설계 시 |
| [CONVENTIONS.md](CONVENTIONS.md) | 코드 리뷰 체크리스트, 위반 예시, 수정 가이드 | 코드 리뷰 및 [호출 시점 커밋 검증](../../AI/Skills/review-commit/SKILL.md) 시 |
| [INGAME.md](INGAME.md) | 게임 루프, 보드 상태, 블럭, 매칭, 뷰 동기화, 애니메이션, 리플레이 | 인게임 퍼즐 작업 시 |
| [DATA.md](DATA.md) | JSON 구조, GameSpec, Rule/Stage/Replay 데이터, 추가 방법 | 데이터/설정 작업 시 |
| [UI.md](UI.md) | 씬과 프리팹 연결, 참조 검사, 도메인 시스템, 팝업/탭 생명주기, UIButton, [재화 말풍선](../Assets/06_Markdown/00_Guide/PREFAB_STRUCTURE.md#6-공용-재화-말풍선), 추가 방법 | UI 작업 시 |
| [ART-STYLE.md](ART-STYLE.md) | [전장 스킨 추가](ART-STYLE.md#전장-스킨-추가), 화면별 색·글자, 버튼·게이지·팝업 원본, 로비 유닛·퍼즐 블록의 기준 원화와 임포트 규격 | UI를 구성하거나 게임 이미지를 만들 때 |
| [SCENE.md](SCENE.md) | 씬 전환, SharedScene, 매니저, AssetManager, PoolManager | 인프라 작업 시 |
| [서버 실행과 플레이 테스트](../../Server/README.md#플레이-테스트) · [클라이언트 연동](SERVER.md) | [Dev 테스트 UID 전환](../../Server/README.md#unity에서-테스트-계정-바꾸기), 계정 확인·재시도, 공유 DLL, API 연동 | 다른 계정으로 테스트하거나 서버 API를 작업할 때 |
| [게스트 로그인과 계정 전환](../../Server/AUTH.md) · [제공자 설정](../../Server/PROVIDERS.md) | 게스트 자격 복원, Google·Apple 연동, 중복 접속 제한·로그아웃·탈퇴 | 계정 관리 기능을 변경하거나 실제 기기에서 검증할 때 |
| [서버 개발 계획](../../Server/ROADMAP.md) | 현재 게임 행동과 서버 처리 범위, 다중 계정·DB·대전·월드 리그 구현 순서와 완료 조건 | 기능별 서버 작업을 정할 때 |
| [어드민툴 작업 계획](../../AdminTool/ROADMAP.md) · [더블클릭으로 관리자 접속](../../AdminTool/README.md#더블클릭으로-관리자-접속) | 로컬 계정 관리와 조회 전용 실행, 재화·카드·대전 문의별 확인 항목, 조회 API와 단계별 검증 기준 | 어드민툴을 실행하거나 운영 범위를 정할 때 |
| [초기 서버 배포와 운영 비용](../../Server/DEPLOYMENT.md) | ECS와 EC2 한 대로 운영하는 구성, 비용 추정과 동시 접속 시험 | 외부 테스트·출시 준비 시 |
| [HTTPS JSON 요청과 응답](../../Server/JSON-API.md) · [저장 필드 사전](../../Server/STORAGE.md) | 행동별 인자, 응답 예시와 파일별 필드·자료형 | 통신과 저장 데이터 대조 시 |
| [SERVER-API-GUIDE.md](SERVER-API-GUIDE.md) | 공유 DTO·데이터 레이어·POST 요청 추가 절차 | 새 서버 API를 붙일 때 |
| [RULES-AND-STAGES.md](RULES-AND-STAGES.md) | 규칙·스테이지 JSON과 피벗 설정 | 게임 데이터 추가 시 |
| [INGAME-VIEW-AND-BATTLE.md](INGAME-VIEW-AND-BATTLE.md) | 뷰 동기화·리플레이·대전 | 연출과 대전 처리 확인 시 |
| [CHANGELOG.md](CHANGELOG.md) | 전체 변경 이력 | 이전 작업 맥락 파악 시 |
