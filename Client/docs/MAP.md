# 작업 지도

기획 검토는 [플레이 장면별 질문과 검증 기준](TODO.md)에서 시작한다.

[게임 사양서](SPEC.md)에서 전체 흐름과 담당 사양을 읽고 [구현 현황](IMPLEMENTATION.md)을 대조한다. [문서 목록](README.md#문서-목록) · [Unity 기술 자료](../Assets/06_Markdown/MAP.md)

## 디버깅/최적화 시 필독

[개발 주의사항](DEVELOPMENT.md#주의사항-known-pitfalls)에서 해당 주제의 규칙을 확인한다. 블럭 소실은 [뷰 액션 처리 순서](INGAME-VIEW-AND-BATTLE.md#executebatchmovement-처리-순서-규칙), 데이터 타입은 [데이터 문서](DATA.md)도 확인한다.

## 작업별 빠른 경로

기능 이름으로 찾은 뒤 **시작 파일 → 상세 문서의 콘텐츠와 C# 매핑 → 주요 메서드** 순서로 따라가세요. 기능명 또는 심볼로 [탐색 도구](../../AI/Codex/README.md)를 실행하면 관련 행과 위치를 모아 볼 수 있습니다.

| 찾는 기능·수정할 내용 | 먼저 볼 C# 파일 | 관련 코드 전체 표 |
|---|---|---|
| 화면 문구의 로컬 키·언어 전환·언어 폰트 내려받기 | [문구 표](../Assets/04_Resources/Localization.xml) · [LocalizationManager.cs](../Assets/02_Scripts/Manager/LocalizationManager.cs) | [LOCALIZATION.md](LOCALIZATION.md#콘텐츠와-c-매핑) |
| 로비 방치형 디펜스·카드 배치·전장 확대 | [LobbyMain.cs](../Assets/02_Scripts/Lobby/LobbyMain.cs) · [전장 조작](../Assets/02_Scripts/Lobby/LobbyDefenseView.Placement.cs) | [UI.md](UI.md#콘텐츠와-c-매핑) · [바닥 트랩](LOBBY-TRAPS.md) |
| 로비 전장 배경 스킨 추가·교체 | [기본 스킨](../Assets/04_Resources/LobbyFieldBrook.asset) · [LobbyFieldSkin.cs](../Assets/02_Scripts/Lobby/LobbyFieldSkin.cs) | [스킨 추가 절차](ART-STYLE.md#전장-스킨-추가) · [UI.md](UI.md#콘텐츠와-c-매핑) |
| [상점](LOBBY-TABS.md#상점)·상품 구매·팩 개봉 | [ShopPage.cs](../Assets/02_Scripts/Lobby/ShopPage.cs) · [ProgressActions.cs](../../Server/ProgressActions.cs) · [ForestPackView.cs](../Assets/02_Scripts/Lobby/ForestPackView.cs) · [CardPack.cs](../../Server/CardPack.cs) | [UI.md](UI.md#콘텐츠와-c-매핑) · [서버 요청](../../Server/JSON-API.md) |
| 재화 말풍선·화살표 위치 | [공용 프리팹](../Assets/Resources/Prefab/UI/Module/UIResourceTooltip.prefab) · [UIResourceTooltip.cs](../Assets/02_Scripts/UI/UIResourceTooltip.cs) | [연결 방법](../Assets/06_Markdown/00_Guide/PREFAB_STRUCTURE.md#6-공용-재화-말풍선) · [UI.md](UI.md#콘텐츠와-c-매핑) |
| 로비 하단 메뉴·페이지 슬라이드·인벤토리 카드·아이템·[스킨](../Assets/02_Scripts/Lobby/InventorySkins.cs) 탭·[소리 옵션](../Assets/02_Scripts/Lobby/AudioOptions.cs)·태그 검색·정렬·카드 상세·분해·강화·합성 | [탭](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) · [인벤토리](../Assets/02_Scripts/Lobby/LobbyNavigation.Inventory.cs) · [정렬 메뉴](../Assets/02_Scripts/Lobby/InventorySortMenu.cs) · [상세](../Assets/02_Scripts/Lobby/LobbyNavigation.CardDetail.cs) · [성장](../Assets/02_Scripts/Lobby/LobbyNavigation.Growth.cs) · [프리팹](../Assets/Resources/Prefab/UI/Lobby/LobbyNavigation.prefab) | [UI.md](UI.md#콘텐츠와-c-매핑) |
| 카드 뽑기·합성·강화와 퍼즐 입장 비용 | [SpendingCosts.cs](../Assets/02_Scripts/Manager/SpendingCosts.cs) · [비용 XML](../Assets/04_Resources/GameData/SpendingCosts.xml) | [DATA.md](DATA.md#콘텐츠와-c-매핑) |
| 대전 종료 점수·생존 정찰병 감점 수치 | [점수 규칙 XML](../Assets/04_Resources/GameData/BattleScoreRules.xml) · [GameDataManager.cs](../Assets/02_Scripts/Manager/GameDataManager.cs) | [DATA.md](DATA.md#콘텐츠와-c-매핑) |
| 로비 전장 크기·적·스테이지 편성 수치 | [스테이지 규칙 XML](../Assets/04_Resources/GameData/LobbyStageRules.xml) | [DATA.md](DATA.md#콘텐츠와-c-매핑) |
| 로비 테스트 배치·단계별 밸런스 리뷰 | [단계별 측정](../Tests/PuzzleCore/LobbyBalance.cs) · [기준표 대조](../Tests/PuzzleCore/LobbyBalanceReview.cs) · [조건표 실행](../Tests/PuzzleCore/LobbyBalanceCases.cs) · [필수 기준 검증](../Tests/PuzzleCore/LobbyBalanceSuite.cs) | [배치도와 실행 방법](LOBBY-TEST.md) · [코드 매핑](LOBBY-TEST.md#콘텐츠와-c-매핑) · [밸런스 테스트 스킬](../../AI/Skills/balance-test/SKILL.md) |
| 카드 ID·종류별 능력치·시작 지급·등급·회복·보유 카드 복원 | [카드 XML](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml) · [LobbyUnit.cs](../Assets/02_Scripts/Lobby/LobbyUnit.cs) | [현재 수치](BALANCE.md#유닛) · [초기 후보](LOBBY-CARD-CANDIDATES.md) · [DATA.md](DATA.md#콘텐츠와-c-매핑) |
| 세 모드 튜토리얼·리그 자동 참여·배치전·시즌 정산 | [연습 시작](../Assets/02_Scripts/UI/Popup/PopupTutorial.cs) · [조작 시범](../Assets/02_Scripts/Battle/TutorialDemoView.cs) · [리그 탭](../Assets/02_Scripts/Lobby/LeaguePage.cs) · [서버 집계](../../Server/BattleLeague.cs) | [리그 진행·매칭](LEAGUE-SEASON.md) · [대진별 점수와 강등](LEAGUE-RATING.md) · [챔피언 월드 순위](LEAGUE.md#챔피언-진입과-월드-순위) · [시즌 보상표](ITEMS-AND-CURRENCIES.md#35등급-다이아-보상표) · [로컬 테스트 규칙과 시안](LEAGUE.md) · [서버 코드 지도](../../Server/README.md#서버-코드-지도) |
| 배틀 매칭·프로필·퍼즐 모드 공개 | [LobbyMain.cs](../Assets/02_Scripts/Lobby/LobbyMain.cs) · [PopupBattle.cs](../Assets/02_Scripts/UI/Popup/PopupBattle.cs) · [서버 매칭](../../Server/AccountStore.cs) · [S3 리플레이](../../Server/S3ReplayStore.cs) | [S3 설정](../../Server/README.md#s3-리플레이) · [UI.md](UI.md#준비-팝업의-플레이-진입) |
| 스테이지 준비 팝업·슬롯·라이프 | [PopupReady.cs](../Assets/02_Scripts/UI/Popup/PopupReady.cs) | [UI.md](UI.md#콘텐츠와-c-매핑) |
| [보유 재화·콘텐츠 보상](../../Server/PROGRESS.md#공용-보상-번호), 카드·배치 동기화와 방치형 보상 | [ServerProgress.cs](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) | [자리 비움과 복귀](LOBBY-DEFENSE.md#5-자리-비움과-복귀) |
| 로비 대전 진입·확정한 방어선 복사 | [LobbyMain.cs](../Assets/02_Scripts/Lobby/LobbyMain.cs) | [UI.md](UI.md#준비-팝업의-플레이-진입) |
| 퍼즐 매칭으로 정찰병 소환·이동·출구 순환, 사격·트랩·처치·[고유 특성](../Assets/02_Scripts/PuzzleCore/Module/UnitTraits.cs) | [BattleSummonField.cs](../Assets/02_Scripts/Battle/BattleSummonField.cs) | [방어 전투](INGAME-BATTLE.md#방어선-연동안) · [코드 매핑](INGAME.md#콘텐츠와-c-매핑) |
| 배틀 화면 배치·퍼즐 입력·시간 게이지·일시정지·종료 | [PopupPause.cs](../Assets/02_Scripts/UI/Popup/PopupPause.cs) · [BattleHudLayout.cs](../Assets/02_Scripts/Battle/BattleHudLayout.cs) · [PuzzleGameController.cs](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) | [인게임 코드 매핑](INGAME.md#콘텐츠와-c-매핑) |
| 로비 참여하기와 배치 방패 | [LobbyMainControls.cs](../Assets/02_Scripts/Lobby/LobbyMainControls.cs) · [LobbyMain.cs](../Assets/02_Scripts/Lobby/LobbyMain.cs) · [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) | [UI.md](UI.md#콘텐츠와-c-매핑) |
| 3매치·스왑·자동 셔플 | [ThreeMatchPuzzleBoard.cs](../Assets/02_Scripts/PuzzleCore/Module/Board/ThreeMatchPuzzleBoard.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 링크 연결 | [LinkPuzzleBoard.cs](../Assets/02_Scripts/PuzzleCore/Module/Board/LinkPuzzleBoard.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 탭 매치·연결 블럭 탐색 | [TapMatchPuzzleBoard.cs](../Assets/02_Scripts/PuzzleCore/Module/Board/TapMatchPuzzleBoard.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 새 블럭·기믹 추가 | [PuzzleBlockFactory.cs](../Assets/02_Scripts/PuzzleCore/Module/Block/PuzzleBlockFactory.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 폭탄 범위·연쇄 파괴 | [BombGimmick.cs](../Assets/02_Scripts/PuzzleCore/Module/Gimmick/BombGimmick.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 점수·콤보·피버·목표 | [ObjectiveManager.cs](../Assets/02_Scripts/PuzzleCore/Module/ObjectiveManager.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 대전 피벗 충전·유지·빠른 콤보 감속 | [PivotMode.cs](../Assets/02_Scripts/Battle/Pivot/PivotMode.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 링크·3매치·탭 매치 피벗의 주변 한 겹 파괴 | [LinkPivotEffect.cs](../Assets/02_Scripts/Battle/Pivot/LinkPivotEffect.cs) | [INGAME-VIEW-AND-BATTLE.md](INGAME-VIEW-AND-BATTLE.md#링크-피벗-육각형-이웃-한-겹) |
| 피벗 게이지·충전·소비 수치 JSON 수정 | [PivotSettings.cs](../Assets/02_Scripts/Battle/Pivot/PivotSettings.cs) | [RULES-AND-STAGES.md](RULES-AND-STAGES.md#피벗-게임-데이터) |
| 낙하 중 블럭 소실·뷰 액션 순서 | [PuzzleBoardView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 블럭 애니메이션 | [PuzzleBlockView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBlockView.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 보드 좌표·링크 선·배치 | [PuzzleBoardView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs) | [INGAME.md](INGAME.md#콘텐츠와-c-매핑) |
| 퍼즐 모드별 최신 대전 기록 저장·조회와 이전 | [ReplayStorage.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayStorage.cs) | [DATA.md](DATA.md#콘텐츠와-c-매핑) |
| 리플레이 재생·전장 우측 최상단의 상대 퍼즐 미리보기 | [ReplayController.cs](../Assets/02_Scripts/PuzzleCore/Controller/ReplayController.cs) · [BattleReplayPreview.cs](../Assets/02_Scripts/Battle/BattleReplayPreview.cs) | [인게임 코드 매핑](INGAME.md#콘텐츠와-c-매핑) |
| 스테이지 맵 편집·테스트 플레이 | [StageMapToolController.cs](../Assets/02_Scripts/StageMapTool/Runtime/StageMapToolController.cs) | [DATA.md](DATA.md#콘텐츠와-c-매핑) · [맵 툴 가이드](../Assets/06_Markdown/03_Data/STAGE_MAP_TOOL.md) |
| 새 스테이지·Rule JSON 로드 | [StageInjection.cs](../Assets/02_Scripts/StageMapTool/StageInjection.cs) | [DATA.md](DATA.md#콘텐츠와-c-매핑) |
| JSON 필드·enum·입력 타입 추가 | [PuzzleDefine.cs](../Assets/02_Scripts/PuzzleCore/Module/PuzzleDefine.cs) | [DATA.md](DATA.md#콘텐츠와-c-매핑) |
| 팝업·탭·뒤로 가기 | [DomainManager.cs](../Assets/02_Scripts/Manager/DomainManager.cs) | [UI.md](UI.md#콘텐츠와-c-매핑) |
| 안전 영역과 동적 배치 | [UILayout.cs](../Assets/02_Scripts/UI/UILayout.cs) · [CanvasEdgeAnchor.cs](../Assets/02_Scripts/UI/CanvasEdgeAnchor.cs) | [개발 규칙](DEVELOPMENT.md#ui-배치와-연결) |
| UI 버튼 콜백 | [UIButton.cs](../Assets/02_Scripts/UI/UIButton.cs) | [UI.md](UI.md#콘텐츠와-c-매핑) |
| Blender 연결·캐릭터 파일 검사·프레임 미리보기 | [BlenderBridge.cs](../Assets/02_Scripts/Editor/BlenderBridge.cs) · [BlenderPreview.cs](../Assets/02_Scripts/Editor/BlenderPreview.cs) | [연동과 작업 계획](BLENDER-CHARACTERS.md#콘텐츠와-c-매핑) |
| Android·iOS C# 컴파일 검사(CI)와 앱 빌드(CD) | [MobileBuild.cs](../Tools/Build/MobileBuild.cs) · [실행 도구](../Tools/Build/mobile.py) | [모바일 빌드](MOBILE-BUILD.md#콘텐츠와-c-매핑) |
| Addressables 그룹 단독 빌드·설치 팩 카탈로그 조회 | [MobileBuild.cs](../Tools/Build/MobileBuild.cs) · [AssetManager.cs](../Assets/02_Scripts/Manager/AssetManager.cs) | [독립 콘텐츠 팩](MOBILE-BUILD.md#독립-콘텐츠-팩) |
| 새 씬·씬 전환·상주 초기화 | [Main.cs](../Assets/02_Scripts/Manager/Main.cs) | [SCENE.md](SCENE.md#콘텐츠와-c-매핑) |
| 타이틀 텍스트 연출·빌드 환경 확인·로딩 진입 | [TitleMain.cs](../Assets/02_Scripts/Title/TitleMain.cs) · [Main.cs](../Assets/02_Scripts/Manager/Main.cs) | [씬별 초기화 흐름](SCENE.md#titlescene) |
| 로딩 배경 선택·화면 비율·진행 게이지와 단계 안내 | [LoadingScreen.cs](../Assets/02_Scripts/Title/LoadingScreen.cs) · [Main.cs](../Assets/02_Scripts/Manager/Main.cs) | [로딩 사양](GAME-FLOW.md#로딩) |
| 에셋 로드·씬 전환 후 리소스 소실 | [AssetManager.cs](../Assets/02_Scripts/Manager/AssetManager.cs) | [SCENE.md](SCENE.md#콘텐츠와-c-매핑) |
| 풀 생성·반환 | [PoolManager.cs](../Assets/02_Scripts/Manager/PoolManager.cs) | [SCENE.md](SCENE.md#콘텐츠와-c-매핑) |
| 서버 API·클라이언트 네트워크 | [로컬 서버](../../Server/README.md#서버-동작) · [NetworkManager.cs](../Assets/02_Scripts/Manager/NetworkManager.cs) | [SERVER.md](SERVER.md#콘텐츠와-c-매핑) · [서버 개발 계획](../../Server/ROADMAP.md) |
| 어드민툴·개발 DB·계정 삭제 | [관리자 실행](../../admin.cmd) · [자동 로그인](../../AdminTool/AdminLaunch.cs) · [관리 API](../../AdminTool/AdminHost.cs) · [계정 조회](../../AdminTool/AdminAccounts.cs) · [행동 이력·영수증](../../AdminTool/AdminHistory.cs) · [DB 인증](../../Server/DatabaseAccounts.cs) | [실행 방법](../../AdminTool/README.md) · [어드민툴 작업 계획](../../AdminTool/ROADMAP.md) · [DB 설치](../../Server/LOCAL-DB.md) · [계정 이전](../../Server/MIGRATION.md) |
| Dev 테스트 UID·계정별 저장과 매칭 | [ServiceSettings.asset](../Assets/04_Resources/ServiceSettings.asset) · [AccountRouter.cs](../../Server/AccountRouter.cs) | [계정 전환 방법](../../Server/README.md#unity에서-테스트-계정-바꾸기) · [저장 위치](../../Server/STORAGE.md#파일과-조회-경로) |
| 게스트 자동 로그인·Google·Apple 연동·계정 관리 | [GameSession.cs](../Assets/02_Scripts/Manager/UserData/GameSession.cs) · [AccountOptions.cs](../Assets/02_Scripts/Lobby/AccountOptions.cs) · [GameSessions.cs](../../Server/GameSessions.cs) | [인증 흐름](../../Server/AUTH.md) · [제공자 설정](../../Server/PROVIDERS.md) · [서버 코드 지도](../../Server/README.md#서버-코드-지도) |
| 서버 배포·운영비·동시 접속 시험 | [서버 진입점](../../Server/Program.cs) · [접속 환경](../Assets/02_Scripts/Manager/ServiceSettings.cs) | [초기 배포 설계](../../Server/DEPLOYMENT.md) |
| 서버 JSON 필드·요청과 응답 | [AccountStore.cs](../../Server/AccountStore.cs) · [Account.cs](../../Server/Account.cs) | [HTTPS JSON 예시](../../Server/JSON-API.md) · [저장 필드 사전](../../Server/STORAGE.md) |
| 대전 판정 엔진·서버의 기록 재계산과 치트 검출 | [BattleSimulation.cs](../Assets/02_Scripts/Battle/BattleSimulation.cs) | [기록 검증](SERVER.md#대전-기록-검증) · [코드 매핑](INGAME.md#콘텐츠와-c-매핑) |
| 서버 계정 확인·정기 접속 확인·유저 정보·재시도 | [UserDataManager.cs](../Assets/02_Scripts/Manager/UserDataManager.cs) · [Main.cs](../Assets/02_Scripts/Manager/Main.cs) · [IdentityLayer.cs](../Assets/02_Scripts/Manager/UserData/IdentityLayer.cs) | [SERVER.md](SERVER.md#콘텐츠와-c-매핑) |

---

## 확장 포인트 체크리스트

### 새 퍼즐 모드 추가
1. `IPuzzleBoard` 구현 클래스 작성 (`PuzzleCore/Module/Board/`)
2. `PuzzleType` enum 값 추가 (`PuzzleDefine.cs`)
3. [PuzzleGameController](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)와 [ReplayController](../Assets/02_Scripts/PuzzleCore/Controller/ReplayController.cs)의 `puzzleType` 분기에 같은 보드 타입을 등록한다. 둘 중 한쪽이 빠지면 해당 경로에서 기본 3매치 보드가 생성된다.
4. Rule JSON을 Addressables에 등록하고 준비 팝업의 무작위 선택 대상이면 `PopupReady.RulePaths`와 표시 이름·릴 이미지의 칸 순서를 맞춘다. [규칙 추가 방법](RULES-AND-STAGES.md#새-규칙-추가-방법)

### 새 블럭/기믹 추가 (기믹 컴포지션)
- 일반 색 블럭: Rule JSON `blocks[]`에 BlockData 추가만으로 동작 (코드 변경 불필요)
- 새 행동(기믹)이 필요한 경우:
  1. `GimmickBase` 상속 기믹 클래스 작성 (`PuzzleCore/Module/Gimmick/`)
  2. `PuzzleDefine.cs`의 `GimmickType` enum 값 추가
  3. `GimmickFactory.Create()`에 `GimmickType → 기믹` 생성 분기 추가
  4. Rule JSON BlockData에 `gimmickIds`(문자열 목록) + 필요한 `inputType` 추가 → 상세: [INGAME.md](INGAME.md), [DATA.md](DATA.md)

### 새 매니저 추가
1. `02_Scripts/Manager/`에 MonoBehaviour 싱글톤 작성
2. SharedScene 하이어라키에 배치
3. 초기화 순서 의존성 있으면 `Main`에서 순서 보장 → 상세: [SCENE.md](SCENE.md)

### 새 서버 API 추가
1. [서버 구현 범위](../../Server/README.md)와 [공유 DTO 준비 절차](SERVER-API-GUIDE.md)를 확인한다.
2. `UserData/`에 Layer 클래스 작성 (Endpoint + Request)
3. `UserDataManager`에 Layer 등록 → 상세: [SERVER.md](SERVER.md)

---

## 소스 경로와 문서 관리 기준

- 실제 프로젝트 경로는 저장소의 `Client/Assets/02_Scripts/`에서 시작합니다. `IPuzzleBoard.cs`는 `PuzzleCore/Module/Board/`, `PopupReady.cs`는 `UI/Popup/` 아래에 있습니다.
- `Assets/02_Scripts/`의 C# 파일별 역할은 위에서 연결한 INGAME/DATA/UI/SCENE/SERVER의 코드 표와 [편집기 도구](BLENDER-CHARACTERS.md#콘텐츠와-c-매핑)에서 찾습니다. 파일명을 알고 있으면 해당 문서들에서 파일명으로 검색하세요.
- 하나의 파일에 여러 타입이 있을 수 있습니다. 예: `GameSpec.cs`에 `StageData`/`CellData`, `IGimmick.cs`에 `IGimmickHost`/`GimmickBase`가 함께 정의됩니다.
- 플레이 규칙과 예정 콘텐츠는 [게임 사양서](SPEC.md), 현재 구현 위치는 각 영역의 코드 표, 과거 변경은 [변경 이력](CHANGELOG.md)에서 확인합니다.
- 매 작업 완료 전 문서 영향을 점검합니다. 파일 추가·삭제·이동·이름 변경, 주요 타입/메서드 또는 책임·동작·데이터 구조 변경 시 담당 영역의 코드 표와 관련 본문을 같은 작업에서 갱신합니다. 작업 시작 파일이 달라지면 이 문서의 빠른 경로도 갱신합니다.
- 완료 기준과 보고 방식은 [AGENTS.md의 문서와 코드 동기화 지침](../../AI/AGENTS.md#문서와-코드-동기화-매-작업-필수)을 따릅니다. 문서 영향이 없으면 불필요한 수정 대신 그 사유를 보고합니다.
- 코드 링크는 문서 기준 상대 경로를 사용하고 줄 번호 대신 메서드/타입 이름을 기록합니다. 수정 후 링크 대상 파일과 해당 심볼의 존재를 확인합니다.
