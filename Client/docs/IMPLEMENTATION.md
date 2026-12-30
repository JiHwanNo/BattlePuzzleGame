# 구현 현황

[프로젝트 문서](README.md) / 구현 현황 · [대응하는 게임 사양서](SPEC.md)

아래 상태는 현재 클라이언트 작업본의 실행 경로를 기준으로 한다. **구현**은 해당 동작이 게임 코드에 연결된 경우, **부분 구현**은 항목 중 일부만 연결된 경우, **기획**은 사양이나 제안이 있는 단계다.

## 게임 플로우

타이틀 첫 프레임, 폴더블 해상도별 원화 표시, 로비·퍼즐 전환의 검증 결과는 [타이틀에서 첫 로비까지](CHANGELOG.md#2026-12-05--타이틀에서-첫-로비까지)에 기록했다.

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 타이틀·로딩·로비 전환 | 구현 | [Main](../Assets/02_Scripts/Manager/Main.cs)이 로딩 원화·진행률·재시도를 관리한다. 첫 로비는 카탈로그·XML 4종 → 계정 → 공용 원화 순으로 준비한다. [로딩](GAME-FLOW.md#로딩) |
| 서버 계정 확인과 진행 조건 | 로컬 연동 구현 | [계정 확인](GAME-FLOW.md#서버-계정-확인) 실패 시 전환과 완주 처리를 멈춘다. [ServerProgress](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs)가 진행도를 복원하고 [서버](../../Server/AccountParts.cs)는 변경 영역과 이력을 저장한다. [정기 조회](../../Server/AccountStore.cs)는 진행 요청과 독립적으로 처리한다. [다음 연습](../Assets/02_Scripts/Manager/Main.cs)은 해당 로비 이동에만 전달한다. |
| 실행 환경과 로비 진입 준비 | 부분 구현 | 플랫폼·버전·빌드 종류와 환경별 서버·CDN 주소를 읽는다. 주소·일정의 원격 수신과 운영 제한은 미연동이다. [환경 설정](MOBILE-BUILD.md) |
| 서비스 서버 배포 | 설계 | 현재 단일 계정·루프백·파일 저장이다. [ECS 배포](../../Server/DEPLOYMENT.md)와 부하 시험은 미실시다. |
| 모바일 CI/CD | 구현 | [CI](../../.github/workflows/mobile-ci.yml)는 Android·iOS 컴파일을 검사한다. 수동 [CD](../../.github/workflows/mobile.yml)는 APK 또는 Xcode 프로젝트·미서명 앱을 보관한다. Windows 로컬 APK는 [USB 키스토어 서명](MOBILE-BUILD.md#android-usb-서명)을 선택할 수 있다. |
| 독립 콘텐츠 팩 | 구현 | [그룹별 빌드](MOBILE-BUILD.md#독립-콘텐츠-팩)를 지원한다. CDN 환경은 GameData·언어 폰트를 자동 설치하고 카탈로그에서 거부된 필수 폰트 팩을 다시 받는다. `dev`는 설치 팩을 읽지 않는다. 기타 그룹 자동 설치와 서비스 배포는 후속이다. |

## 로비

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 공용 UI 입력과 배치 | 구현 | 클릭은 [UIButton](../Assets/02_Scripts/UI/UIButton.cs)으로 전달한다. [공용 배치 함수](../Assets/02_Scripts/UI/UILayout.cs)는 화면마다 안전 영역 변화를 감지한다. [로비 전장](../Assets/Resources/Prefab/UI/Lobby/DefenseWorld.prefab), [대전 전장](../Assets/Resources/Prefab/UI/BattleField.prefab), [상대 퍼즐](../Assets/Resources/Prefab/UI/BattleReplay.prefab)은 직렬화한 참조를 사용한다. [연결 검사](../Assets/02_Scripts/UI/UIPrefabValidation.cs) |
| 로비 탭·재화·프로필 | 부분 구현 | [탭별 원화](SCENE.md#assetmanager-상세)는 상점과 리그를 열 때 요청한다. 분해·강화·합성 완료는 서버 응답 후 표시한다. [로비 씬](../Assets/01_Scenes/LobbyScene.unity)의 [페이지·탭 프리팹](../Assets/Resources/Prefab/UI/Lobby/LobbyNavigation.prefab)에 상점·인벤토리·메인·리그·옵션, 라이프·골드·다이아 표시와 닉네임 프로필이 연결돼 있다. [신규 계정](../../Server/Data/player.json)의 골드·다이아와 [시작 회복약](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml)은 0개다. 골드와 다이아는 각각 공용 아이콘과 합계로 표시한다. [무료 우선 차감](../../Server/PROGRESS.md#재화-차감)은 뽑기·합성 및 골드·다이아 상품 구매에 적용했다. 서버 승인과 전투 변경으로 재화·카드를 갱신하며 상점은 한국 자정에 일일 상태를 재확인한다. 현재 4·5번 탭은 리그·옵션이다. 4번 소셜, 5번 클랜으로 바꾸고 옵션을 상단 아이콘으로 옮기는 것은 기획 단계다. 프로필은 서버 등급이 비어 있으면 미배치로 표시한다. [탭 사양](LOBBY-TABS.md) · [LobbyNavigation](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) |
| 시즌 대전 이력 | 기획 | 프로필 아래 [이력에서 상대별 플레이를 보는 기능](LOBBY-TABS.md#시즌-대전-이력)은 시즌 연동 후 제공한다. 현재 로비에서 개인 기록을 골라 재생하는 화면은 없다. [로비 화면 구성](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) |
| [전장 배경 스킨](LOBBY-DEFENSE.md#전장-배경-스킨) | 교체 구현 | [기본 묶음](../Assets/04_Resources/LobbyFieldBrook.asset)을 기준으로 [LobbyFieldSkin.Change](../Assets/02_Scripts/Lobby/LobbyFieldSkin.cs)가 요청한 ID의 원화·격자·발판·여백을 검증한다. [공용 전장](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs)은 로비에서 즉시 교체하고 배틀에 진입할 때 같은 ID를 읽는다. 같은 계정의 진행도 재동기화에는 선택을 유지하고 [계정 전환과 로그아웃](../Assets/02_Scripts/Manager/UserDataManager.cs) 때 기본 스킨으로 돌아간다. 판매·보유권·영구 저장은 미구현이다. |
| 방어 전투와 배치 | 구현 | [메인 조작부](../Assets/02_Scripts/Lobby/LobbyMainControls.cs)는 전장 아래에 [참여하기와 배치 방패](ART-STYLE.md#버튼과-닫기-아이콘)를 표시한다. 메인 전장은 스테이지 표시와 두 버튼 사이에 전체 행을 맞추고 좌우로 탐색한다. 배치 진입 시 보던 열을 유지하고 설정된 행 수에 맞게 확대한다. 첫 적의 이동 경로는 선으로 잇는다. 축소 시 첫 행 캐릭터와 하단 울타리 높이를 고려해 위아래로 이동할 수 있는 범위를 정한다. 조작 버튼은 고정하고 전장에 가려지지 않는 영역에 스킨 색을 적용한 숲을 그린다. 전체 보기 상태로 회전하면 화면에 맞춰 배율을 다시 계산한다. 방패를 누르면 하단 탭이 미배치 카드 목록으로 바뀐다. [전장 조작](../Assets/02_Scripts/Lobby/LobbyDefenseView.Placement.cs)은 일반 로비와 배치 모드에서 독립적인 시점을 유지한다. 두 화면에서 드래그와 확대·축소를 지원하고 탭 배치는 배치 모드에서만 받는다. [크기 설정](LOBBY-DEFENSE.md#3-보드와-배치-규칙)에 맞춰 배치·전투·저장 좌표를 복원한다. [배경 표시](../Assets/02_Scripts/Lobby/LobbyMeadowImage.cs)는 선택한 스킨의 울타리와 양쪽 지형을 이어 붙인다. 기본 스킨은 빈칸에 잔디, 배치한 칸에 흙을 표시한다. [전장 규칙](../Assets/02_Scripts/Manager/LobbyStageRules.cs)의 `SpawnColumns`·`ExitColumns`로 출현·도착 구역을 정하고 [방어선 기록](../Assets/02_Scripts/PuzzleCore/Module/ReplayData.cs)에 두 값을 보존한다. 유닛과 트랩은 가운데 영역에만 배치한다. 스테이지의 모든 출현점에서 길을 표시하고, 첫 적에 대한 예상 공격 횟수 또는 트랩 통과 경로 수를 안내한다. 첫 사수 배치 시 공격 가능한 경로 칸 수와 사거리가 닿는 스폰 칸 수를 표시하고, 첫 경로와 스폰 구역이 모두 사거리 밖인 자리는 같은 칸을 다시 누르면 확정한다. 완료하면 탭이 돌아온다. 배치한 유닛은 이동하는 적을 공격한다. [적 체력 바](../Assets/02_Scripts/Lobby/LobbyRaiderView.cs)는 로비와 배틀에서 막대 높이와 남은 폭에 맞춰 9분할 테두리의 배율을 조정한다. 스테이지 처치 보상·다음 스테이지 판정·저장 복구 경로가 있다. [방어 보드](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [전장 표시](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [계정별 방어 세션](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs)의 `Defense`는 씬 이동 중 유지하며 계정 초기화와 저장 데이터 교체 시 비운다. |
| 라이프와 퍼즐 진입 | 구현 | 로비가 서버의 다음 판을 미리 검증해 메모리에 보관한다. 취소 시 재사용하고 무효·만료 임박 시 다음 참여에서 한 번 다시 준비한다. [준비 팝업](../Assets/02_Scripts/UI/Popup/PopupBattle.cs)은 개인 연습에서 모드와 조작법을 보여 준다. 대전에서 매칭 목록이 비었거나 상대 기록을 복원하지 못하면 입장을 막는다. 안내가 끝나면 `LobbyMain.EnterBattle`이 [입장 직전 방어선](../Assets/02_Scripts/Lobby/LobbyMain.cs)을 복사해 안내 중 받은 피해와 파괴를 반영한다. 호환 기록이 없는 모드도 연습 상대와 플레이할 수 있다. 취소·연결 실패 시 입장하지 않는다. [서버](../../Server/Account.cs)는 라이프 완충 시각과 초과 보상량을 유저 정보에 저장하고 초과분부터 차감한다. [로비 상단 바](../Assets/02_Scripts/Lobby/LobbyNavigation.cs)는 자연 충전 중에만 [하트 아래 분홍색 배지](../Assets/Resources/Prefab/UI/Lobby/ResourceBar.prefab)에 다음 1개 충전까지 남은 시간을 초 단위로 표시한다. 배지가 사라지면 잔량을 다른 재화와 같은 높이로 내린다. [EntryLives](../Assets/02_Scripts/Manager/SpendingCosts.cs)로 개인 연습은 0개, 배치전부터는 보드·스프라이트 준비 뒤 한 개를 차감한다. [서버](../../Server/ProgressActions.cs)는 계정의 연습 진행도로 비용을 정한다. 3·2·1이 끝나면 경기 시간이 흐르고, 내 보드의 초기 연출이 끝난 뒤부터 새 입력을 받는다. 결과 화면에서 재도전할 때는 추가 차감 없이 게임 씬을 다시 연다. [PlayerLives](../Assets/02_Scripts/Lobby/PlayerLives.cs) · [LobbyMain](../Assets/02_Scripts/Lobby/LobbyMain.cs) · [경기 재도전](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) |
| 웨이브·실패·최초 클리어 | 구현 | `StartNextAttempt`는 배치한 트랩을 충전하고 `Tick`은 도전 경과 시간으로 유령을 소환한다. 도전 첫 초부터 사거리 안의 적을 공격한다. 도전 종료 후에도 일반 적을 반복 소환한다. 서버는 다음 행동과 별도 전투 저장의 `defenseSeconds`로 전투를 재현한다. [재접속](../../Server/AccountStore.cs) 시 자동 방어의 적과 소환 시각을 복원한다. 첫 클리어까지는 완료한 웨이브를 시간 초과 판정 전에 한 번 적립한다. 일반 적의 첫 돌파나 제한 시간 초과로 실패해도 처치 골드는 남는다. 마지막 웨이브 방어 시 최초 보상을 한 번 지급하고 버튼으로 다음 단계에 진입한다. 구 저장본은 진행·골드를 복원하고, 현재 단계에 이미 돌파 기록이 있으면 실패로 표시한다. [방어 보드](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [스테이지 표시](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) 적 능력치·단계별 성장·편성·처치 골드는 [로비 스테이지 규칙 XML](../Assets/04_Resources/GameData/LobbyStageRules.xml)을 [LobbyStageRules](../Assets/02_Scripts/Manager/LobbyStageRules.cs)가 검증해 `GameDataManager`로 전달한다. `GetHealth`와 `GetTimeLimit`은 [반복 단계 보정](BALANCE.md#후반-반복-편성)을 해당 번호에만 적용한다. [밸런스 기준서](BALANCE.md#로비-스테이지) `GetEnemyKind`와 `SpawnMonster`가 [해적단 5개 부대](BALANCE.md#해적단-편성과-기술)를 편성한다. `SupportPirates`와 `PirateStep`이 기술을 처리하고 [회귀 검사](../Tests/PuzzleCore/PirateRegression.cs)에서 첫 60단계와 재접속을 확인한다. |
| 봉쇄·치료 | 구현 | 카드 배치·이동으로 새로 통로를 끊으면 확인창에서 배치하거나 취소한다. 봉쇄된 적과 유령은 주변 유닛을 공격한다. [등불유령](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs)은 로비와 배틀에서 걷기로 경로를 안내하고 봉쇄 타격 때만 공격한다. 피격 시 체력 변경을 알리고 파괴·회수 후 [물약 전용 치료](LOBBY-DEFENSE.md#카드-체력과-치료)와 [회복약 사용](../../Server/ProgressActions.cs), [목록의 회복 상태](../Assets/02_Scripts/Lobby/InventoryCardView.cs), [상세·치료 확인창의 게이지와 회복 애니메이션](../Assets/02_Scripts/Lobby/LobbyNavigation.CardDetail.cs), 고정량 4종의 사용 전후 수량, 부상 태그와 재배치 제한을 적용했다. 로비와 배틀에서 완전 봉쇄 후 첫 타격부터 피해가 단계적으로 증가하고 길이 열리면 초기화된다. [봉쇄의 대가](LOBBY-DEFENSE.md#봉쇄의-대가) |
| 퍼즐 완주·방치형 보상 | 구현 | [서버](../../Server/ProgressActions.cs)가 첫 완주와 재도전의 [설정 금액](../Assets/04_Resources/GameData/SpendingCosts.xml)을 따로 적용한다. 복귀 시 완주 골드를 [보유 재화](../../Server/PROGRESS.md#공용-보상-번호)에 한 번 적립한다. `IdleSince`를 받아 수령 기준을 표시 상태에 반영한다. 첫 클리어 이후 `IdleBalance`는 접속·비접속 시간을 합산한다. `PreviewIdle`은 예상액만 보여 주고 `ClaimIdle`이 수령 시각에 다시 계산해 지급한다. 전장 아래 알림은 방치형 보상에만 표시한다. [보상 팝업](../Assets/02_Scripts/Lobby/LobbyNavigation.IdleReward.cs)은 보상과 진행 상태가 바뀔 때 갱신하고 통신 상태에 따라 수령 버튼을 제어한다. 팝업과 수령 알림의 [수량 버튼](../Assets/02_Scripts/UI/UIResourceAmount.cs)을 누르면 설명만 열린다. [별 모래더미](ART-STYLE.md#카드-포인트)로 카드별·공용 잔액을 구분한다. [복귀 사양](LOBBY-DEFENSE.md#5-자리-비움과-복귀) |
| 사이드 스테이지 해금 보상 | 기획 | 사이드 퍼즐의 해금 조건과 별의 지급·사용 방식은 미정이다. [해금과 재화 초기안](LOBBY-DEFENSE.md#사이드-퍼즐-해금과-재화에-관한-초기안) |

## 인게임

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| [젤리 팝과 스킨](INGAME-BATTLE.md#퍼즐-조작과-득점) | 구현 | [JellyPopView](../Assets/02_Scripts/Battle/JellyPopView.cs)가 세 모드의 연쇄별 득점과 피버·피벗을 표시한다. 링크의 [테두리](../Assets/02_Scripts/Battle/JellyPopView.Mesh.cs)는 육각 칸 외곽을 따라 그린다. 옵션과 일시정지는 같은 스킨 목록을 쓰며 블럭·바닥은 따로 저장한다. |
| [퍼즐 일시정지와 도움말](INGAME-BATTLE.md#일시정지와-도움말) | 구현 | [일시정지 창](../Assets/02_Scripts/UI/Popup/PopupPause.cs)은 버튼이 활성화된 뒤에만 정지를 요청한다. [경기 컨트롤러](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs)가 입력·틱·양쪽 연출을 멈춘다. 창 조작은 기록하지 않는다. 중도 종료 시 앞서 확정한 기록과 보상을 유지한다. |
| 퍼즐과 대전 시간 | 구현 | [세 보드](INGAME.md#콘텐츠와-c-매핑)는 대전에서 기본 블럭만 쓰고 마지막 틱까지 득점한다. 초기 빈칸은 카운트 전, 구형 링크·탭 상대는 첫 틱에 채운다. [입력·재배치](INGAME-BATTLE.md#퍼즐-조작과-득점) |
| 배틀 표시 | 구현 | [HUD](../Assets/02_Scripts/Battle/BattleHudLayout.cs)는 보드 위에 시계·시간·피벗·점수를 표시한다. 세 모드와 상대 미리보기는 [보드 마스크](../Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs)로 블럭의 경계 밖 부분을 자른다. 새 블럭은 원래 크기로 내려온다. 개인 연습은 선택한 [전장 스킨](../Assets/02_Scripts/Lobby/LobbyFieldSkin.cs)에서 숲만 그린 뒤 [큰 동작 시범](../Assets/02_Scripts/Battle/TutorialDemoView.cs)을 표시한다. 숲은 퍼즐 뒤까지 이어지고, 방어 전장과 상대 퍼즐은 배치전부터 나타난다. 배율이나 계정 확인 상태가 바뀌어도 마지막 판정 틱의 잔량을 유지한다. 득점 시 0.25초 동안 최대 12% 확대하고 피벗 활성 중 테두리와 게이지의 밝기 주기를 맞춘다. |
| 득점·피버·피벗 | 구현 | 3매치 초기 연쇄는 집계에서 뺀다. 보드별 300점에 [피벗](INGAME-VIEW-AND-BATTLE.md#대전-전용-피벗-모드)이 발동하며 연속 매칭 시 소모를 줄이고 일부 회복한다. |
| 리플레이 상대·승패 | 로컬·S3 구현 | 결과창이 열릴 때 두 보드 연출과 상대 카메라를 멈춘다. 신규 계정은 상대·전장 없이 혼자 세 모드의 점수를 기록한다. [결과창](../Assets/02_Scripts/UI/Popup/BattleResultView.cs)의 `ShowTutorial`은 양쪽 프로필·승패·감점 없이 내 점수와 보상을 표시한다. [S3 모드](../../Server/README.md#s3-리플레이)는 [검증된 최신 기록](../../Server/S3ReplayStore.cs)을 계정·퍼즐별로 교체한다. 다른 UID의 기록은 목록의 키와 ETag가 같으면 서버 캐시에서 재사용한다. [기본 실행](../../Server/Properties/launchSettings.json)은 시작 시 키 USB를 찾으면 S3를 사용하고, 없으면 [로컬 개인 기록](../../Server/LocalBattleMatches.cs)을 쓴다. 호환 상대가 없는 모드는 CPU와 대전한다. [서버](../../Server/GameRules.cs)가 상대·시간·지문과 점수를 검증한다. `PuzzleGameController.HandleResultRetry`가 다음 튜토리얼 진행과 같은 상대에게 새 시드로 재도전하는 경로를 구분한다. [결과창](INGAME-BATTLE.md#현재-승패와-기록) |
| 배틀 방어선 | 구현 | [판정 엔진](../Assets/02_Scripts/Battle/BattleSimulation.cs)이 두 보드·전장을 같은 틱으로 진행하고 재검증한다. 전장 배율은 우상단 상대 퍼즐 높이를 제외한 영역에서 한 번 계산한다. [전장 표시](../Assets/02_Scripts/Lobby/LobbyDefenseView.Combat.cs)는 점유 칸을 재사용하고 트랩 발동과 남은 초 변경에 맞춰 갱신한다. [방어선](INGAME-BATTLE.md#방어선-연동안)은 로비 입력과 스테이지 갱신을 끄고 봉쇄 해제 후 경로를 갱신한다. 85초에 소환을 멈추고 90초에 생존 정찰병당 30점을 뺀다. 각 보드의 [피벗](LOBBY-CARDS.md#배틀-피벗-효과)이 마지막 틱까지 자기 전장에 적용되며 역할별 유형·효과율은 게임 데이터에서 읽어 완주 기록에 저장한다. |
| 배틀 리그·시즌 정산 | 로컬·S3 구현 | [세 모드 튜토리얼](LEAGUE.md#튜토리얼과-배치전) 완료 후 다음 참여에서 자동 가입한다. 배치 완료 후 예상액을 표시하며 공식전 1판 이상을 마치면 [테스트 보상표](ITEMS-AND-CURRENCIES.md#현행-시즌-보상표)로 최종 등급을 정산한다. 서버가 배치전 5판과 공식전을 구분한다. [시즌별 세부 등급 목록](../../Server/Data/league.json)을 방패·진행률·보상표와 정산에 함께 적용한다. 새 시즌은 티어당 5단계, 종전 3단계 시즌은 마감까지 기존 표를 쓴다. 시즌이 바뀌어도 입장 때 정한 튜토리얼 여부를 재도전까지 유지한다. [로비 리그 탭](../Assets/02_Scripts/Lobby/LeaguePage.cs)에서 내 성적·보상표·시즌 기록을 열고 최종 결과·수령·배치를 확인한다. [로컬 서버](../../Server/BattleLeague.cs)가 공식전 점수·분기 마감·재배치와 중복 수령을 처리한다. [결과창](../Assets/02_Scripts/UI/Popup/BattleResultView.cs)에서 이번 판 골드가 로비 지급 예정액에 더해지는 연출, 무료 재도전 조건, 리그 집계 여부와 점수 증감, 승급 전후 등급을 확인한다. 현재 챔피언도 점수로만 판정한다. [월드 순위 집계·챔피언 판정과 35등급별 다이아 연동](LEAGUE.md#서버와-화면-연동-후속-작업), 개별 경기 다시 보기는 후속 작업이다. [테스트 규칙과 초기 시안](LEAGUE.md) |

## 카드

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 카드 개별 능력치·별 | 구현 | [카드](../Assets/02_Scripts/Lobby/LobbyUnit.cs)는 저장한 ID로 기본값을 찾고 보너스 합으로 은별 1~3성·금별 4성을 표시한다. [공격 간격](LOBBY-CARDS.md#뽑기-보너스와-별-등급)에 따라 뽑기 공격력만 보정하며 상세·전투·배틀 배치에 같은 합계를 쓴다. |
| 유닛·시설 분류와 카드별 전투 | 부분 구현 | 로비·배틀이 [특성 19종](LOBBY-CARDS.md#특성-발동과-수치)과 공격 셀·간격·대상 선정을 공유한다. 방벽은 길만 막고 [트랩 6종](LOBBY-TRAPS.md)은 밟으면 발동한다. 근접 반사는 0%다. 로비는 초당 마지막 공격만 연출하고 `RecordContact`는 봉쇄 피격을 우선한다. [출시 후보](LOBBY-CARD-CANDIDATES.md)는 미확정이다. |
| [일반·유료 상점](LOBBY-TABS.md#상점) | 부분 구현 | [ShopPage](../Assets/02_Scripts/Lobby/ShopPage.cs)가 두 탭과 할인·구매 확인을 표시하고 [Purchase](../../Server/ProgressActions.cs)가 무료 수령·일일 한도와 골드·다이아 구매를 검증한다. 광고와 인앱결제는 전시·안내까지 구현했다. |
| 인벤토리·카드 상세 | 구현 | [인벤토리](LOBBY-TABS.md#인벤토리)는 낱장별 합산값을 표시한다. 저장 중에는 성장 버튼의 문구를 유지하고 입력만 막는다. [태그·정렬](../Assets/02_Scripts/Lobby/LobbyNavigation.Inventory.cs) 상태를 탭 간 유지한다. [상세](../Assets/02_Scripts/Lobby/LobbyNavigation.CardDetail.cs)에서 모래 잔액·특성·시연·치료를 확인한다. |
| 상점 1·5·10팩 개봉 | 구현 | 보유 한도와 빈칸 검사 후 [서버](../../Server/CardPack.cs)가 일괄 결제한다. [팩 개봉](LOBBY-CARDS.md#상점-카드-팩-개봉)은 다섯 장 중 한 장 선택, 자동 선택·등급 연출과 재접속을 지원한다. |
| 분해·모래 강화 | 구현 | [성장](../Assets/02_Scripts/Lobby/LobbyNavigation.Growth.cs)은 마지막 장 분해와 방벽 공격력 강화를 막는다. 배치 재료는 재확인하고 황금 모래는 점별로 선택한다. [비용·상한](LOBBY-CARDS.md#별의-모래와-능력치-강화) |
| 합성 | 구현 | 같은 종류 두 장의 능력치·예상 등급·강화 손실·배치·비용을 [비교](../Assets/Resources/Prefab/UI/Lobby/Fusion.prefab)한다. 확정 시 능력치별로 추첨하고 결과 한 장과 골드를 저장한다. [합성 규칙](LOBBY-CARDS.md#합성으로-능력치-섞기) |

## 제작 도구

| 기능 | 상태 | 코드에서 확인할 수 있는 범위 |
|---|---|---|
| 로비 배치와 밸런스 리뷰 | 구현 | [단계별 측정](../Tests/PuzzleCore/LobbyBalance.cs)과 [고정 배치·봉쇄 검사](../Tests/PuzzleCore/LobbyBalanceReview.cs)를 `--balance-review`로 실행해 [Markdown 기준표](LOBBY-TEST.md)에서 달라진 행을 출력한다. [조건별 검사](../Tests/PuzzleCore/LobbyBalanceCases.cs)는 `--balance-cases`로 [시드·카드·배치 조건표](../../AI/Skills/balance-test/references/CASES.md)를 읽고 성공률과 실패 원인을 기록한다. [폴더와 단계 범위 검사](../Tests/PuzzleCore/LobbyBalanceSuite.cs)는 [확장 조건](../../AI/Skills/balance-test/references/RANGES.md)의 보유·돌파·시간 초과를 비교하고 `--balance-routes`로 필수 배치 기준의 누락을 확인한다. |
| 스테이지 맵 편집기 | 부분 구현 | [ToolScene](../Assets/01_Scenes/ToolScene.unity)에서 셀·블럭 편집, 저장·불러오기, 저장 전 테스트 플레이를 연결했다. 생성 목록·타일 ID 편집과 [번호 이동 버튼 연결](../Assets/06_Markdown/03_Data/STAGE_MAP_TOOL_SCENE_SETUP.md#3단계-저장과-테스트-플레이)이 남아 있다. [컨트롤러](../Assets/02_Scripts/StageMapTool/Runtime/StageMapToolController.cs) |
| 전장 캐릭터 Blender 연동 | 부분 구현 | [Unity 메뉴](../Assets/02_Scripts/Editor/BlenderBridge.cs)에서 [Blender Python](../Tools/Blender/character_bridge.py)으로 파일을 검사하고 [한 프레임을 크기별로 표시](../Assets/02_Scripts/Editor/BlenderPreview.cs)한다. [그림책 방울펭귄과 남색 실크햇](BLENDER-CHARACTERS.md#방울펭귄-게임-시트-재출력)을 8방향 32칸으로 적용했다. 로비와 배틀에서 처치 시에도 공격 자세로 [물방울](../Assets/02_Scripts/Battle/BattleHitGraphic.cs)을 쏜다. 웃는 점프는 [상세 초상 입력](../Assets/02_Scripts/Lobby/LobbyNavigation.CardDetail.cs)과 [장시간 대기](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs)에 연결했다. 대결 플레이 및 기기별 검증은 남아 있다. [해적단 19종](BLENDER-CHARACTERS.md#꼬마-해적단-모델과-시트-재출력)의 8방향 4자세 시트를 적용했다. 대전은 정찰병과 등불유령 외형만 공유한다. |

## 구현 참고 문서

| 확인할 내용 | 문서 |
|---|---|
| 코드 구조와 실행 진입점 | [작업별 코드 지도](MAP.md#작업별-빠른-경로) · [아키텍처](ARCHITECTURE.md) · [씬과 리소스](SCENE.md) |
| 보드·연출·저장 | [인게임 모델](INGAME.md) · [뷰와 리플레이](INGAME-VIEW-AND-BATTLE.md) · [데이터 구조](DATA.md) · [규칙·스테이지 JSON](RULES-AND-STAGES.md) |
| 화면·스타일·서버 | [UI](UI.md) · [스타일 가이드와 PNG 원본](ART-STYLE.md) · [서버 연동](SERVER.md) |
| 개발 도구와 기록 | [Unity 프로젝트 기술 문서](../Assets/06_Markdown/README.md) · [변경 이력](CHANGELOG.md) |
