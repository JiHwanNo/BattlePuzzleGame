# 구현 현황

[프로젝트 문서](README.md) / 구현 현황 · [대응하는 게임 사양서](SPEC.md)

아래 상태는 현재 클라이언트 작업본의 실행 경로를 기준으로 한다. **구현**은 해당 동작이 게임 코드에 연결된 경우, **부분 구현**은 항목 중 일부만 연결된 경우, **기획**은 사양이나 제안이 있는 단계다.

## 게임 플로우

타이틀 첫 프레임, 폴더블 해상도별 원화 표시, 로비·퍼즐 전환의 검증 결과는 [타이틀에서 첫 로비까지](CHANGELOG.md#2026-12-05--타이틀에서-첫-로비까지)에 기록했다.

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 타이틀·로딩·로비 전환 | 구현 | 타이틀 로고가 나타난 뒤 모든 씬 전환이 같은 로딩에서 번호 원화 한 장을 무작위로 표시하고 종료 시 언로드한다. 하단 게이지 아래에 작업을 표시하고 첫 로비에서는 카탈로그와 카드·비용 XML을 확인한다. 로비와 대전의 공통 원화는 화면 구성 전에 비동기로 준비한다. 읽기 실패 시 [내장 버튼](../Assets/Resources/Prefab/UI/StartupRetry.prefab)으로 같은 화면에서 다시 시도한다. 로비를 떠날 때는 사용하지 않는 프리팹과 원화를 회수한다. [TitleMain](../Assets/02_Scripts/Title/TitleMain.cs) · [LoadingScreen](../Assets/02_Scripts/Title/LoadingScreen.cs) · [Main](../Assets/02_Scripts/Manager/Main.cs) |
| 서버 계정 확인과 진행 조건 | 로컬 연동 구현 | [로컬 서버](../../Server/Program.cs)는 [계정](../../Server/LocalProfileStore.cs) 하나를 쓴다. [씬 전환과 재확인](../Assets/02_Scripts/Manager/Main.cs)은 [계정 확인 사양](GAME-FLOW.md#서버-계정-확인)에 따라 실패 시 진행을 막고 재시도를 표시한다. [유저 매니저](../Assets/02_Scripts/Manager/UserDataManager.cs)는 [프로필](../Assets/02_Scripts/Manager/UserData/IdentityLayer.cs) 변경을 로비에 알린다. [완주 처리](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)도 확인 후 진행한다. [서버 동기화](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs)로 카드·배치·진행도·기록을 한 번에 받고 [행동과 보상 이력](../../Server/PROGRESS.md)을 저장한다. |
| 실행 환경과 로비 진입 준비 | 부분 구현 | 공용 씬이 실행 플랫폼·앱 버전·빌드 종류를 보관한다. 서버·CDN 주소와 일정 수신, 콘텐츠 다운로드·운영 제한 확인은 후속 작업이다. [게임 플로우 사양서](GAME-FLOW.md) · [서버 연동](SERVER.md) · [씬과 리소스](SCENE.md) |
| 서비스 서버 배포 | 설계 | [초기 운영 계획](../../Server/DEPLOYMENT.md)은 ECS와 EC2 한 대를 사용한다. 현재 [서버](../../Server/Program.cs)는 루프백에서 실행하고 [계정 저장소](../../Server/AccountStore.cs)는 로컬 파일을 쓴다. 클라우드 배포와 동시 접속 부하 시험은 미실시다. |
| 모바일 CI/CD | 구현 | [Mobile CI](../../.github/workflows/mobile-ci.yml)는 관련 변경을 푸시하면 [MobileBuild.Compile](../Tools/Build/MobileBuild.cs)로 Android와 iOS의 C# 컴파일을 검사한다. [Mobile CD](../../.github/workflows/mobile.yml)는 수동 실행 시 [빌드 도구](../Tools/Build/mobile.py)로 Android APK 또는 iOS Xcode 프로젝트와 미서명 앱을 만들고 결과를 보관한다. [실행 방법과 서명 범위](MOBILE-BUILD.md) |
| 독립 콘텐츠 팩 | 구현 | [MobileBuild.Pack](../Tools/Build/MobileBuild.cs)이 기존 그룹 하나를 독립 빌드한다. [AssetManager](../Assets/02_Scripts/Manager/AssetManager.cs)가 설치된 팩의 카탈로그를 첫 로비에서 읽는다. 기본 그룹 구성은 유지하며 서버 배포·자동 설치는 후속 작업이다. [팩 빌드와 설치 경로](MOBILE-BUILD.md#독립-콘텐츠-팩) |

## 로비

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 공용 UI 입력과 배치 | 구현 | 클릭은 [UIButton](../Assets/02_Scripts/UI/UIButton.cs)으로 전달한다. [공용 배치 함수](../Assets/02_Scripts/UI/UILayout.cs)는 화면마다 안전 영역 변화를 감지한다. [로비 전장](../Assets/Resources/Prefab/UI/Lobby/DefenseWorld.prefab), [대전 전장](../Assets/Resources/Prefab/UI/BattleField.prefab), [상대 퍼즐](../Assets/Resources/Prefab/UI/BattleReplay.prefab)은 직렬화한 참조를 사용한다. [연결 검사](../Assets/02_Scripts/UI/UIPrefabValidation.cs) |
| 로비 탭·재화·프로필 | 부분 구현 | [로비 씬](../Assets/01_Scenes/LobbyScene.unity)의 [페이지·탭 프리팹](../Assets/Resources/Prefab/UI/Lobby/LobbyNavigation.prefab)에 상점·인벤토리·메인·옵션, 라이프·골드·다이아(UI 표기 ‘잼’) 표시와 닉네임 프로필이 연결돼 있다. 골드와 다이아는 각각 공용 아이콘과 합계로 표시한다. [무료 우선 차감](../../Server/PROGRESS.md#재화-차감)은 골드 뽑기·합성에 적용했고 다이아는 서버 차감 함수만 구현했다. 현재 4·5번 탭은 미확정(예비 화면)·옵션이다. 4번 소셜, 5번 클랜으로 바꾸고 옵션을 상단 아이콘으로 옮기는 것은 기획 단계다. 프로필은 서버 등급이 비어 있으면 미배치로 표시한다. [탭 사양](LOBBY-TABS.md) · [LobbyNavigation](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) |
| 시즌 대전 이력 | 기획 | 프로필 아래 [이력에서 상대별 플레이를 보는 기능](LOBBY-TABS.md#시즌-대전-이력)은 시즌 연동 후 제공한다. 현재 로비에서 개인 기록을 골라 재생하는 화면은 없다. [로비 화면 구성](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) |
| 방어 전투와 배치 | 구현 | [메인 조작부](../Assets/02_Scripts/Lobby/LobbyMainControls.cs)는 전장 아래에 [참여하기와 배치 방패](ART-STYLE.md#버튼과-닫기-아이콘)를 표시한다. 방패로 배치를 열면 하단 탭이 전체 너비 카드 스크롤로 바뀌고 전장은 정사각형 셀 10행이 보이도록 확대된다. 전장을 좌우로 밀어 20열을 탐색하고 탭으로 배치할 수 있다. 배치와 일반 전투가 공유하는 [버들 울타리 배경](../Assets/04_Resources/Images/LobbyWillowMeadow.png)은 전장 위아래를 감싸고 좌우를 열어 둔다. 가로로 넓은 화면에서는 전장 바깥 여백만 늘어나 흙길과 잔디가 같은 열에 표시된다. 몬스터는 왼쪽 흙길 1~3열의 30칸에서 출현하고 유닛과 트랩은 잔디가 시작되는 4열부터 배치한다. 첫 사수 배치 시 공격 가능한 경로 칸 수와 사거리가 닿는 스폰 칸 수를 표시하고, 첫 경로와 스폰 구역이 모두 사거리 밖인 자리는 같은 칸을 다시 누르면 확정한다. 완료하면 탭이 돌아온다. 배치한 유닛은 이동하는 적을 공격한다. 스테이지 처치 보상·다음 스테이지 판정·저장 복구 경로가 있다. [방어 보드](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [전장 표시와 저장](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) |
| 라이프와 퍼즐 진입 | 구현 | [매칭 팝업](../Assets/02_Scripts/UI/Popup/PopupBattle.cs)이 서버 응답에서 복원한 상대와 모드를 보여준다. 로컬 서버는 같은 계정의 기록을 사용한다. 취소·연결 실패 시 입장하지 않는다. 라이프 회복 시각을 저장하고 로비에서 시작한 판은 게임 씬의 보드·스프라이트가 준비된 뒤 한 개를 차감한다. 3·2·1이 끝나면 경기 시간이 흐르고, 내 보드의 초기 연출이 끝난 뒤부터 새 입력을 받는다. 결과 화면에서 재도전할 때는 추가 차감 없이 게임 씬을 다시 연다. [PlayerLives](../Assets/02_Scripts/Lobby/PlayerLives.cs) · [LobbyMain](../Assets/02_Scripts/Lobby/LobbyMain.cs) · [경기 재도전](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) |
| 웨이브·실패·최초 클리어 | 구현 | 도전 첫 초부터 사거리 안의 적을 공격한다. 완료한 웨이브는 시간 초과 판정 전에 한 번 적립한다. 일반 적의 첫 돌파나 제한 시간 초과로 실패해도 처치 골드는 남는다. 마지막 웨이브 방어 시 최초 보상을 한 번 지급하고 버튼으로 다음 단계에 진입한다. 구 저장본은 진행·골드를 복원하고, 현재 단계에 이미 돌파 기록이 있으면 실패로 표시한다. [방어 보드](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [스테이지 표시](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) 적 능력치·단계별 성장·편성·처치 골드는 [로비 스테이지 규칙 XML](../Assets/04_Resources/GameData/LobbyStageRules.xml)을 [LobbyStageRules](../Assets/02_Scripts/Manager/LobbyStageRules.cs)가 검증해 `GameDataManager`로 전달한다. [밸런스 기준서](BALANCE.md#로비-스테이지) |
| 봉쇄·치료 | 부분 구현 | 카드 배치·이동으로 새로 통로를 끊으면 확인창에서 배치하거나 취소한다. 봉쇄된 적과 유령은 주변 유닛을 공격한다. 봉쇄 피해 가중, 파괴·회수 카드의 체력 회복 조건과 치료 아이템은 후속 작업이다. [봉쇄의 대가](LOBBY-DEFENSE.md#봉쇄의-대가) |
| 퍼즐 완주·방치형 보상 | 구현 | [서버](../../Server/ProgressActions.cs)가 보상을 [보유 재화](../../Server/PROGRESS.md#공용-보상-번호)로 변환해 한 번 적립한다. [보상 팝업](../Assets/02_Scripts/Lobby/LobbyNavigation.IdleReward.cs)은 표시 내용이 달라질 때 문구를 갱신하고 통신 상태에 따라 수령 버튼을 제어한다. [별 모래더미](ART-STYLE.md#카드-포인트)로 카드별·공용 잔액을 구분한다. [복귀 사양](LOBBY-DEFENSE.md#5-자리-비움과-복귀) |
| 사이드 스테이지 해금 보상 | 기획 | 사이드 퍼즐의 해금 조건과 별의 지급·사용 방식은 미정이다. [해금과 재화 초기안](LOBBY-DEFENSE.md#사이드-퍼즐-해금과-재화에-관한-초기안) |

## 인게임

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 첫 기록 튜토리얼 배치와 배경 | 구현 | [경기 화면](../Assets/02_Scripts/Battle/BattleHudLayout.cs)은 안전 영역 하단에 보드를 맞추고 그 위에 경기 정보와 조작 안내를 표시한다. [게임 컨트롤러](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)가 상대 기록이 없는 배틀에서만 원화를 미리 불러온다. [배경](../Assets/02_Scripts/Battle/TutorialBackdrop.cs)은 진입 시 원화를 축소해 부드럽게 표시하고 안전 영역과 안내 위치에 맞춰 음영을 조절한다. |
| 퍼즐과 대전 시간 | 구현 | [한 판을 시작할 때](GAME-FLOW.md#인게임과-결과) 세 모드 모두 내 보드의 초기 빈칸을 카운트 전에 보충한다. 구형 링크·탭 매치 상대 미리보기는 기록 당시처럼 첫 틱에 보충한다. 세 모드 모두 개별 스테이지와 90초 배틀에서 마지막 틱의 매칭까지 득점한다. 짧은 입력과 계정 확인 중 해제를 한 번씩 처리한다. 3매치 반복 연쇄와 무제한 스테이지에서 다음 수가 없을 때의 종료는 [재배치 규칙](INGAME-BATTLE.md#퍼즐-조작과-득점)을 따른다. [보드별 C# 매핑](INGAME.md#콘텐츠와-c-매핑) · [GameSpec](../Assets/02_Scripts/PuzzleCore/Module/GameSpec.cs) |
| 배틀 표시 | 구현 | [경기 정보](../Assets/02_Scripts/Battle/BattleHudLayout.cs)는 [배틀 프리팹](../Assets/Resources/Prefab/UI/BattleHud.prefab)을 [연결](../Assets/02_Scripts/Battle/BattleHudView.cs)하고 보드 윗변에 시계와 시간 막대, 피벗, 점수 숫자를 한 줄로 배치한다. 시계와 시간 막대, 금빛 테두리는 캔버스 기준 픽셀 수에 맞춰 모서리 비율을 유지한다. 득점 시 숫자가 테두리 안에서 0.25초 동안 최대 12% 커졌다 돌아온다. [피벗](../Assets/02_Scripts/Battle/Pivot/PivotGaugeView.cs)은 별과 막대로만 나타내고 발동 시 한 번 확대한다. 캔버스 배율과 계정 확인 상태가 바뀌어도 마지막 판정 틱의 잔량을 표시한다. 활성 중에는 [보드 테두리](../Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs)의 밝기 주기에 두 게이지와 점수의 금빛을 맞춘다. |
| 득점·피버·피벗 | 구현 | 3매치 초기 연쇄는 점수·콤보·피벗에서 제외한다. 배틀에서는 보드마다 300점 충전 시 피벗이 발동한다. 활성 중 빠른 연속 매칭으로 게이지의 15%p를 회복한다. [ObjectiveManager](../Assets/02_Scripts/PuzzleCore/Module/ObjectiveManager.cs) · [피벗 구현](INGAME-VIEW-AND-BATTLE.md#대전-전용-피벗-모드) |
| 리플레이 상대·승패 | 로컬 구현 | 클라이언트가 같은 테스트 계정의 퍼즐별 최신 기록 중 호환되는 상대를 골라 기록된 시드로 재생한다. 상대가 없으면 첫 기록에 도전한다. 내 보드는 재도전을 포함해 매번 새 시드로 시작한다. 4,499번 틱까지 득점하고 90초 완주 시 해당 퍼즐 기록 한 개를 교체한다. 첫 연결에서만 이전 기록을 읽고 [서버](../../Server/GameRules.cs)가 정지 시간을 제외한 경과 시간과 상대 ID·규칙 지문을 확인하고 신규 기록을 재계산해 [이력](../../Server/STORAGE.md#행동과-경기-이력)에 최종 점수를 남긴다. 승패와 동점 판정은 클라이언트에서 처리한다. [기록 저장](../Assets/02_Scripts/PuzzleCore/Module/ReplayStorage.cs) · [LobbyMain](../Assets/02_Scripts/Lobby/LobbyMain.cs) · [경기 종료 처리](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) · [상대 재생](../Assets/02_Scripts/PuzzleCore/Controller/ReplayController.cs) |
| 배틀 방어선 | 부분 구현 | 진입 시 양쪽 배치·카드 능력치를 복원하고 트랩은 충전된 상태로 시작하며, 통로가 막혀 있어도 보드 준비를 마친 뒤 입장 라이프를 차감한다. 매칭·콤보·낙하 연쇄로 소환된 정찰병에게 공격 셀 안의 카드와 트랩이 피해를 준다. 생존한 정찰병은 남은 체력으로 출구에서 입구로 순환한다. 배틀 화면에 [로비 전장](../Assets/Resources/Prefab/UI/Lobby/DefenseWorld.prefab)을 중첩하고 [공용 연출](../Assets/02_Scripts/Lobby/LobbyDefenseView.Combat.cs)로 지형·카드·트랩·정찰병을 표시한다. 배틀에서는 로비 입력과 스테이지 갱신을 끈다. 우상단의 어두운 프레임에 상대의 컬러 퍼즐과 점수를 맨 앞에 표시한다. 가장자리 카드까지 잔디 안에서 방어하며, 로비와 같은 화살·마법탄의 비행과 정찰병의 피격·체력·처치를 보여준다. 85초부터 신규 소환을 멈추고 90초까지 방어와 퍼즐 득점을 계속한다. 90초 종료 시 [BattleScore](../Assets/02_Scripts/PuzzleCore/Module/BattleScore.cs)가 [게임 데이터](../Assets/04_Resources/GameData/BattleScoreRules.xml)의 생존 정찰병 한 마리당 감점(30점)을 빼 최종 점수와 승패를 정하고 결과 화면에 내역을 표시한다. 두 보드와 양쪽 전장은 Unity 없이 도는 [판정 엔진](../Assets/02_Scripts/Battle/BattleSimulation.cs)이 한 틱 순서로 진행하고, 완주 기록에 남긴 전투 결과를 같은 엔진의 `Verify`가 재계산해 대조한다. [완주 기록 제출](../../Server/JSON-API.md#리플레이와-이력)은 연결돼 있다. 봉쇄 유닛 파괴와 카드별 피벗은 후속 작업이다. [전장 모델](../Assets/02_Scripts/Battle/BattleSummonField.cs) · [방어선 사양](INGAME-BATTLE.md#방어선-연동안) |
| 배틀 리그·시즌 정산 | 기획 | 현재는 로컬 한 판의 승패를 표시한다. 3개월 시즌 집계·등급별 정산·이전 성적 기반 재배치는 후속 기능이다. 카드 전용 의상은 시즌 보상 확장 후보다. [리그 규칙](INGAME-BATTLE.md#배틀-리그) · [등급 정산](ITEMS-AND-CURRENCIES.md#시즌-등급-정산) |

## 카드

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 카드 개별 능력치·별 | 구현 | XML의 종류 목록에서 팩 후보를 뽑는다. 저장한 카드 ID로 최신 기본 능력치를 찾고 세 보너스의 합으로 은별 1~3성과 금별 4성을 표시하며 전투는 배치한 장의 합산 능력치를 읽는다. 현재는 보너스 점수를 그대로 더하며, 캐릭터별 반영 비율은 기획 단계다. [카드 모델](../Assets/02_Scripts/Lobby/LobbyUnit.cs) · [뽑기와 전투](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) |
| 유닛·시설 분류와 카드별 전투 | 부분 구현 | 유닛 19종이 로비와 배틀에서 [카드 XML](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml)의 공격 셀 모양(마름모·직사각형·십자, 2×2 좌상·좌하 포함)과 틱 단위 공격 간격으로 열린 길의 적을 기본 공격한다. 배치 미리보기·도감·카드 상세도 같은 셀을 표시한다. 호박아르마딜로는 공격 없이 길만 막고 마비 트랩은 밟을 때 발동한다. 근접 유닛의 반사 피해는 현재 0%다. 로비는 1초 단위로 진행해 짧은 간격의 여러 공격 중 마지막만 연출한다. 카드별 고유 특성, 근접 전용 타격 연출, 출시 명단 확정은 후속 작업이다. [후보별 공격 셀과 특성](LOBBY-CARDS.md#유닛-카드-후보-20종과-시설-카드) · [공격 범위 모델](../Assets/02_Scripts/PuzzleCore/Module/AttackArea.cs) · [카드 정의](../Assets/02_Scripts/Lobby/LobbyUnit.cs) · [로비 전투 판정](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) 능력치는 한 장의 값어치가 비슷하도록 다시 잡았다. [밸런스 기준서](BALANCE.md#유닛) |
| 상점 도감·인벤토리·카드 상세 | 구현 | 상점 도감은 배치한 장을 포함한 보유 수량과 기본 능력치, 공격 격자·방향·간격 또는 트랩 재충전 시간을 표시한다. 서버 응답 대기 중에는 카드 거래·배치 확정을 막고 동기화 상태를 표시한다. 0장이면 회색 실루엣과 ‘미보유’를 표시한다. 보유·배치 목록에서는 낱장의 합산 능력치와 별을 확인한다. 인벤토리는 태그로 거른 장수를 표시한다. 검색창 옆 [정렬 메뉴](../Assets/02_Scripts/Lobby/InventorySortMenu.cs)에서 획득순·등급·공격력·방어력·체력 기준으로 표시 목록만 양방향 정렬한다. 기준이 다섯 개를 넘으면 목록만 세로로 스크롤된다. 팩을 열면 해당 정렬에서 마지막으로 받은 장을 찾아 보여준다. 황금 별의 모래 잔액을 누르면 현지화한 이름과 강화 용도를 말풍선에 표시한다. 잔액을 다시 눌러도 유지하고 다른 곳을 누르면 닫는다. 상세에는 배치된 카드에만 회수 버튼이 보인다. 큰 전신 초상 아래 세 능력치 행을 눌러 기본값·뽑기·강화·남은 성장량과 합계를 확인한다. 돋보기를 열면 같은 캐릭터의 공격 또는 트랩 발동 동작과 해당 장의 범위·조건을 함께 보여주며 태그로 목록을 좁힐 수 있다. [탭 사양](LOBBY-TABS.md#인벤토리) · [상점](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) · [목록](../Assets/02_Scripts/Lobby/LobbyNavigation.Inventory.cs) · [카드 상세](../Assets/02_Scripts/Lobby/LobbyNavigation.CardDetail.cs) · [성장·합성](../Assets/02_Scripts/Lobby/LobbyNavigation.Growth.cs) |
| 상점 1·5·10팩 개봉 | 구현 | [서버](../../Server/CardPack.cs)에서 일괄 결제하고 다섯 장 중 한 장을 선택하면 나머지 네 장도 공개한다. [개봉 화면](../Assets/02_Scripts/Lobby/ForestPackView.cs)은 ‘햇살 한 잎’ 배경에서 선택한 한 장을 확대한다. [개봉 연출](../Assets/02_Scripts/Lobby/ForestPackView.Motion.cs)은 남은 팩 자동 선택, 결과 모음, 3성 반짝이·4성 강조와 재접속을 지원한다. [상점 개봉 사양](LOBBY-CARDS.md#상점-카드-팩-개봉) |
| 분해·모래 강화 | 부분 구현 | 카드 상세에서 진입점을 제거했다. [인벤토리 탭의 분해·강화 버튼](LOBBY-TABS.md#인벤토리)은 후속 구현이다. 미배치 카드를 분해해 종류별 모래를 얻으며 마지막 한 장은 보존한다. 공격과 반사 피해가 없는 방벽의 공격력 강화는 클라이언트와 서버가 함께 차단한다. 사용 가능한 능력치는 등급별 상한까지 올릴 수 있고 황금 모래 보충은 직접 선택한다. 보유 카드·강화량·잔액을 함께 저장한다. [수치와 예외](LOBBY-CARDS.md#별의-모래와-능력치-강화) · [모래 거래](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [저장](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) |
| 합성 | 부분 구현 | 합성 버튼은 [인벤토리 탭](LOBBY-TABS.md#인벤토리)에 추가할 예정이다. 기존 합성 로직은 미배치 상태인 같은 종류 두 장의 능력치·가능 등급·강화 손실·골드 비용을 미리 본다. 확정하면 능력치별로 재료를 추첨해 결과 한 장과 골드 잔액을 저장한다. [합성 사양](LOBBY-CARDS.md#합성으로-능력치-섞기) · [거래](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [소비 비용표](../Assets/04_Resources/GameData/SpendingCosts.xml) |

## 구현 참고 문서

| 확인할 내용 | 문서 |
|---|---|
| 코드 구조와 실행 진입점 | [작업별 코드 지도](MAP.md#작업별-빠른-경로) · [아키텍처](ARCHITECTURE.md) · [씬과 리소스](SCENE.md) |
| 보드·연출·저장 | [인게임 모델](INGAME.md) · [뷰와 리플레이](INGAME-VIEW-AND-BATTLE.md) · [데이터 구조](DATA.md) · [규칙·스테이지 JSON](RULES-AND-STAGES.md) |
| 화면·스타일·서버 | [UI](UI.md) · [스타일 가이드와 PNG 원본](ART-STYLE.md) · [서버 연동](SERVER.md) |
| 개발 도구와 기록 | [Unity 프로젝트 기술 문서](../Assets/06_Markdown/README.md) · [변경 이력](CHANGELOG.md) |
