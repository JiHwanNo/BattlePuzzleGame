# 게임 UI와 퍼즐 아트 스타일

퍼즐 조각 원본은 [Block](../Assets/04_Resources/Ingame/Block), 보드 타일·게이지·팝업 등 다른 게임 이미지는 [Images](../Assets/04_Resources/Images)에 둔다.

## 게임 아이콘 PNG 색인

색인은 현재 게임에서 쓰는 원본 PNG를 화면별로 모은 그림이다. 아틀라스는 게임에서 자르는 칸을 기준으로 나눴고, 재화 바는 같은 행의 캡슐과 메달을 겹쳤다. 작업용 원본 20장은 압축을 풀면 프로젝트와 같은 `Assets/04_Resources/` 경로에서 찾을 수 있다. [원본 PNG 20장 ZIP](art/GameIconOriginals.zip)

ZIP과 색인은 문서 정리 당시의 스냅샷이다. 새 원화를 제작할 때는 아래 표에서 연결한 프로젝트 PNG를 사용한다.

| 로비·카드 | 퍼즐·전투 UI |
|---|---|
| [![로비 하단 다섯 탭, 카드·배치, 재화, 습격대와 투사체](art/LobbyIconIndex.png)](art/LobbyIconIndex.png) | [![블럭 여섯 종과 타일, 준비 팝업과 피벗 게이지](art/BattleIconIndex.png)](art/BattleIconIndex.png) |

| 그룹 | 원본 PNG |
|---|---|
| 하단 탭·상단 재화 | [다섯 탭](../Assets/Resources/Texture/UI/Lobby/CreamIcons.png) · [라이프·골드·다이아 캡슐과 메달](../Assets/04_Resources/Images/LobbyResourceBar.png) |
| 인벤토리 정렬 | [정렬 버튼 아이콘](../Assets/04_Resources/Images/InventorySort.png) · [획득순 시계](../Assets/04_Resources/Images/InventoryClock.png) · [능력치](../Assets/04_Resources/Images/LobbyCardDetailIcons.png) |
| 숲의 회복약 | [크리스털 4종 모음](art/ForestPotions.png) · [게임 원본](../Assets/Resources/Texture/UI/Lobby/ForestPotions.png) · [카드 치료](LOBBY-DEFENSE.md#카드-체력과-치료) |
| 카드 포인트 | [별 모래더미 원화](../Assets/04_Resources/Images/LobbyCardPoints.png) · [카드 등급·재화 PNG 색인](art/LobbyIconIndex.png) |
| 정령 트랩 | 로비의 [정령 트랩](LOBBY-TRAPS.md)은 3열 2행 원화의 윗줄에 마비·불·얼음, 아랫줄에 번개·물·진흙을 배치한다. [매복](../Assets/04_Resources/Images/LobbyTrapAmbush.png)에서 [준비](../Assets/04_Resources/Images/LobbyTrapReady.png)로 전환한 뒤 [발판](../Assets/04_Resources/Images/LobbyTrapPlate.png)을 남기고 [공격](../Assets/04_Resources/Images/LobbyTrapCast.png)한다. 돌아오면 [수면](../Assets/04_Resources/Images/LobbyTrapRest.png) 자세로 재충전을 기다린다. |
| 카드·전장 | [은별·금별·돋보기·마비 트랩](../Assets/04_Resources/Images/LobbyCardIcons.png) · [상세 뒤로 가기](../Assets/04_Resources/Images/LobbyCardBack.png) · [배치](../Assets/04_Resources/Images/LobbyPlaceIcon.png) · [습격대·투사체](../Assets/04_Resources/Images/LobbyRaiders.png) |
| 보드 블럭 | [빨강](../Assets/04_Resources/Ingame/Block/Block_100-1.png) · [파랑](../Assets/04_Resources/Ingame/Block/Block_100-2.png) · [주황](../Assets/04_Resources/Ingame/Block/Block_100-3.png) · [초록](../Assets/04_Resources/Ingame/Block/Block_100-4.png) · [보라](../Assets/04_Resources/Ingame/Block/Block_100-5.png) · [폭탄](../Assets/04_Resources/Ingame/Block/Block_200-1.png) |
| 보드 타일·피벗 | [사각 타일](../Assets/04_Resources/Images/LagoonSquare.png) · [육각 타일](../Assets/04_Resources/Images/LagoonHex.png) · [별 장식 프레임](../Assets/04_Resources/Images/PivotGaugeFrame.png) · [채움](../Assets/04_Resources/Images/PivotGaugeFill.png) |
| 공용 버튼·준비 팝업 | [기본 버튼](../Assets/04_Resources/Images/Btn_MainButton_Yellow.Png) · [START](../Assets/04_Resources/Images/Btn_MainButton_Sky.Png) · [보조 버튼](../Assets/Resources/Texture/UI/button_Image/Btn_MainButton_Cream.png) · [닫기 버튼](../Assets/Resources/Texture/UI/button_Image/Btn_MainButton_Red.png) · [닫기 아이콘](../Assets/04_Resources/Images/Icon_PictoIcon_Close01.png) · [슬롯 릴](../Assets/04_Resources/Images/ReadyReel.png) |

캐릭터의 자세와 크기를 비교할 때는 [새싹거북 방향·동작 미리보기](art/lobby-units/LobbyTurtle-preview.png), [블럭과 동물 크기 비교](art/lobby-units/Puzzle-unit-scale.png), [전체 유닛 원화](art/lobby-units/LobbyRoster.png)를 사용한다.

## 공용 UI 리소스

버튼·팝업·탭·재화 표시는 역할이 같으면 화면을 넘어 같은 스프라이트와 공용 프리팹을 우선 사용한다. [버튼과 닫기 아이콘](#버튼과-닫기-아이콘), [재화 표시](../Assets/Resources/Prefab/UI/Module/UIResourceAmount.prefab), [준비 패널 원본](#준비-팝업-패널)부터 살핀다. 팝업은 바탕·제목·닫기·확인과 취소의 위치와 동작을 맞춘다. 팝업은 배경을 고정하고 [공용 확대 연출](../Assets/02_Scripts/Manager/PopupBase.cs)로 본문을 72%에서 100%까지 키운다. 모션을 끄면 즉시 표시한다. 같은 역할의 기본·눌림·선택·비활성 표현을 여러 화면에서 함께 비교한다.
카드 초상·상점 배너·리그 휘장·승리 연출처럼 조작이나 가독성, 고유한 연출을 살리기 어려운 영역에는 전용 리소스를 쓰고 시안에서 공용 원본과 구분한다.

## 화면별 UI 기준

타이틀·로비·게임·공용 팝업 Canvas의 기준 해상도는 세로 **800 × 1422**다. Canvas Scaler는 `Scale With Screen Size`이며 너비에 맞춘다. 로딩 캔버스는 너비·높이 매치 값을 0.3으로 두어 가로 화면에서도 하단 안내가 캐릭터를 가리지 않도록 한다. 아래 글자 크기는 해당 씬이나 프리팹의 TMP 설정값이다. 화면별 플레이 규칙의 원문은 [게임 사양서](SPEC.md)에서 확인한다.

| 작업할 화면 | 색과 글자 위계 | 기준 리소스 |
|---|---|---|
| 타이틀·로딩 | 타이틀은 검정에서 짙은 초록색(`#1A5C2D`)으로 밝아지고 중앙의 크림색·연두색 72pt 영문 로고가 넓은 자간에서 제자리로 모인다. 로딩은 장면마다 3072×3072 원화 한 장을 사용한다. 토끼·새싹거북·병아리를 중앙에 모아 긴 화면까지 얼굴이 보이도록 하고, 하단의 어두운 받침에 연두색 게이지와 [영문 안내](GAME-FLOW.md#스플래시)를 겹친다. | [TitleScene](../Assets/01_Scenes/TitleScene.unity) · [LoadingScene](../Assets/01_Scenes/LoadingScene.unity) · [빌드 내장 원화](../Assets/Resources/Texture/Loading) |
| 로비 | 하단 다섯 탭과 페이지 제목은 같은 아이콘 시트를 쓴다. 선택한 탭은 버터 골드 받침과 짙은 갈색 글자로 표시한다. [배치 모드 카드 목록](../Assets/Resources/Prefab/UI/Lobby/PlacementPanel.prefab)은 위쪽 크림색에서 아래쪽 피치색으로 이어진다. 안내와 빈 목록 문구는 짙은 갈색으로 표시하고 안내 아래에 금색 선과 마름모를 둔다. 상점·인벤토리·옵션은 [크림 패널](../Assets/Resources/Texture/UI/Lobby/CreamPanel.png)과 [흰 카드](../Assets/Resources/Texture/UI/Lobby/CreamCard.png)를 9분할해 공유한다. 페이지 배경만 하단 메뉴 뒤로 50만큼 연장해 아래쪽 경계를 수평으로 맞춘다. 옵션 스위치는 켜짐을 초록색, 꺼짐을 회청색으로 구분한다. | [LobbyScene](../Assets/01_Scenes/LobbyScene.unity) · [다섯 탭 아이콘](../Assets/Resources/Texture/UI/Lobby/CreamIcons.png) |
| 방치형 보상 | 금색 테두리의 크림색 패널에 모래시계와 다음 보상 진행도를 나란히 둔다. 닫기는 체리 레드, 수령은 노란색이며 수령할 보상이 없으면 회색으로 표시한다. | [보상 팝업](../Assets/Resources/Prefab/UI/Lobby/IdleRewardPopup.prefab) · [별 모래시계](../Assets/Resources/Texture/UI/Lobby/IdleHourglass.png) · [공용 버튼](#버튼과-닫기-아이콘) |
| 배틀 리그 | 골든 리그는 왕관과 금색 테두리, 크림색 패널, 짙은 갈색 제목(52)을 쓴다. 메인부터 새 시즌까지 모서리가 둥근 직사각형 버튼을 사용한다. 참여하기·보상 수령·새 리그 입장은 노란색, 내 성적·등급별 보상·시즌 기록과 페이지 이동은 바닐라 크림색, 보상 확인·새 시즌 확인은 하늘색으로 표시한다. 닫기 아이콘은 산호색이다. | [리그 프리팹](../Assets/Resources/Prefab/UI/Lobby/PendingPage.prefab) · [휘장과 왕관](../Assets/Resources/Texture/UI/Lobby/LeagueArt.png) · [공용 버튼 표면](../Assets/02_Scripts/UI/UIButton.cs) |
| 준비 팝업 | 버터색 패널 안에서 진청록 제목(52), 안내(29), 민트 라이프 배지(26)를 읽는다. START는 하늘색, 닫기는 산호색이다. | [PopupReady](../Assets/Resources/Prefab/UI/Popup/PopupReady.prefab) · [한글 TMP 폰트](../Assets/04_Resources/Font/font_Ko.asset) |
| 인게임 HUD·결과 | 보드 위에 민트 테두리의 시계와 시간 막대, 별 장식 피벗, 금색 테두리 안에 가운데 정렬한 크림색 점수를 한 줄로 맞춘다. 점수에는 재화 아이콘을 붙이지 않는다. 시간과 점수의 바탕은 [로비 재화 캡슐](../Assets/04_Resources/Images/LobbyResourceBar.png)을 쓴다. [대결 결과창](../Assets/Resources/Prefab/UI/Popup/BattleResult.prefab)은 매칭의 양쪽 프로필과 VS, 짙은 청록 패널을 쓴다. 프로필 위에 승리는 금빛, 패배는 푸른빛 그라데이션으로 크게 표시하고 [짙은 남색 외곽선과 그림자](../Assets/Resources/Font/BattleVerdict.mat)로 글자를 전장과 구분한다. 승리할 때만 제목 뒤에서 금빛 광선과 별빛이 퍼지고 양쪽에서 색종이가 터진다. 내 막대는 청록색, 상대 막대는 주황색이며 승자의 최종 점수는 노란색으로 강조한다. 스테이지 결과 카드는 민트색이다. 재도전은 노랑, 로비 복귀는 하늘색이다. | [GameScene](../Assets/01_Scenes/GameScene.unity) · [피벗 게이지](../Assets/02_Scripts/Battle/Pivot/PivotGaugeView.cs) |
| 로비 디펜스 | 배치 모드의 격자는 빈 셀을 잔디, 배치된 셀을 흙으로 그린다. 일반 전투에서는 격자를 숨기고 같은 칸의 흙 발판에 유닛을 표시한다. 현재 경로는 청록색 `#1DA9B9`, 배치 미리보기는 금색 `#FFDC55`으로 구별한다. 적은 [꼬마 해적단](#꼬마-해적단을-추가할-때)의 정찰병·병사·호위병과 부대별 외형으로 구분하며, 왼쪽 출현 세 열에 녹색 띠, 오른쪽 도착 세 열에 보라색 띠를 깔고 안쪽 경계에 방향 화살표를 둔다. 배치 후보 사수의 사거리가 닿는 스폰 칸은 금색으로 표시한다. | [로비 디펜스 기획](LOBBY-DEFENSE.md) |

로비 아이콘은 [크림 아이콘 시트](../Assets/Resources/Texture/UI/Lobby/CreamIcons.png)의 둥근 모서리와 반사광을 따른다. [하단 탭](../Assets/Resources/Prefab/UI/Lobby/BottomNavigation.prefab)은 선택한 아이콘과 받침을 강조한다. [상단 바](../Assets/Resources/Prefab/UI/Lobby/ResourceBar.prefab) 한 줄에 프로필과 세 재화를 놓고 각 메달 아래에 잔량을 표시한다. 자연 충전 중에는 하트 칸 하단에 분홍색 배지를 걸치고 남은 시간을 크림색 숫자로 표시한다. 배지가 보일 때만 잔량을 골드·다이아보다 기준 해상도에서 2px 올려 하트와 배지 사이의 여백을 맞춘다. [재화 바 아틀라스](../Assets/04_Resources/Images/LobbyResourceBar.png)

### 전장 스킨 추가

[전장 스킨 추가 스킬](../../AI/Skills/add-field-skin/SKILL.md)을 쓰면 5개 이상의 시안을 일반 로비와 양쪽 확대 화면에서 비교하고, 확정한 번호의 원본과 여백 색으로 묶음을 등록할 수 있다.

[전장 배경 스킨](LOBBY-DEFENSE.md#전장-배경-스킨)은 [기본 묶음](../Assets/04_Resources/LobbyFieldBrook.asset)처럼 스킨당 [LobbyFieldSkin](../Assets/02_Scripts/Lobby/LobbyFieldSkin.cs) 에셋 하나로 구성한다. [배치 아이콘](../Assets/04_Resources/Images/LobbyPlaceIcon.png)과 캐릭터, 사거리·경로 색상은 공통으로 둔다.

1. Unity에서 기본 묶음을 복제하거나 `Assets → Create → PuzzleGame → Lobby Field Skin`으로 `Assets/04_Resources` 아래에 만든다. `Id`에는 문자·숫자·밑줄·하이픈으로 구성한 고유한 값을 넣는다. 상품 연결 후에는 ID를 유지한다.
2. `Background`에는 [시냇물 다리](../Assets/04_Resources/Images/LobbyBrookMeadow.png)와 같은 분할 위치의 3∶2 원화, `Terrain`에는 [512×256 지면 아틀라스](../Assets/04_Resources/Images/LobbyTerrain.png)와 같은 4열×2행 텍스처를 연결한다. 왼쪽 두 열은 빈칸, 오른쪽 두 열은 점유 칸이다. 경로와 테두리가 읽히도록 왼쪽 아래의 흰색 표본 영역을 유지한다.
3. `Ground`에는 [전투 발판](../Assets/04_Resources/Images/LobbyBrookGround.png)처럼 정사각형 스프라이트를 연결한다. 프리팹은 그대로 두고 `Upper Tint`와 `Lower Tint`로 위아래 여백의 명암을 맞춘다.
4. 묶음을 Addressables에 `LobbyFieldSkin/<Id>`로 등록한다. 기본 주소는 `LobbyFieldSkin/brook`이다. 원화는 묶음의 참조로 함께 로드하므로 신규 이미지마다 주소를 따로 만들 필요가 없다.
5. `Tools → UI → 씬과 프리팹 참조 검사`를 실행한다. 로비를 플레이하고 스킨 에셋의 인스펙터 메뉴에서 **플레이 중인 로비에 적용**을 눌러 [교체와 배치](LOBBY-VERIFICATION.md#단계별-통과-기준)를 확인한다.

[전장 배경](../Assets/02_Scripts/Lobby/LobbyMeadowImage.cs)은 1536×1024 원화의 왼쪽 위에서 잰 (174, 230)~(1316, 788)을 잔디 영역으로 쓴다. 위아래는 모서리를 보존하고 울타리 기둥 사이를 반복한다. 양쪽은 물길과 돌길을 위아래로 뒤집지 않고 같은 방향으로 반복한다. 꽃과 징검돌의 그림자가 잘리지 않도록 물과 잔디에서 경계를 잇는다. 원화의 위에서 532픽셀에 있는 다리와 성문 중심을 입구·출구 행에 맞춘다. [습격대와 투사체 아틀라스](../Assets/04_Resources/Images/LobbyRaiders.png)는 위쪽에 정찰·병사·호위 세 캐릭터를, 아래쪽에 화살·마법탄·착탄 빛을 둔다. 유닛은 발밑의 행을 기준으로 겹치고 미리보기보다 크게 표시한다.

새 전장 배경 시안은 세로 **800 × 1422**에서 비교한다. [하단 탭](../Assets/Resources/Texture/UI/Lobby/CreamIcons.png)과 [배치 방패](../Assets/04_Resources/Images/LobbyPlaceIcon.png)의 둥근 덩어리와 왼쪽 위 광원을 수관·돌에 반영한다. 지면은 명암 차를 줄여 [토끼 사수와 새싹거북](art/lobby-units/Puzzle-unit-scale.png)이 전장 크기에서도 읽히게 한다. 기본 20×10과 확장 30×15에서 모서리·울타리의 연결과 최대 확대 시 흙 칸과 캐릭터의 정렬을 확인한다.

<details>
<summary>초기 로비 숲·지면·배치 아이콘 제작 프롬프트</summary>

- **숲 배경** — Portrait 9:16 game background illustration, lush blue-green forest clearing for a mobile casual cartoon animal tower defense. Hand-painted 2D storybook game art, rounded oak and fern silhouettes framing the sides, deep teal shaded foreground leaves, layered mint and azure distant trees, shafts of soft morning light in an airy clearing. Near the lower middle a small sunlit grassy clearing for a hero character to stand. Calm low-detail center where gameplay UI will overlay. Edge framing and foliage richness, no busy detail in center. Edge to edge, no text, no lettering, no characters, no board or grid, no icons, no border, no watermark.
- **잔디·흙** — A horizontal 2:1 atlas of exactly TWO equal square top-down ground material textures for a hand-painted casual animal game. The left half is only softly textured grassy turf in fresh medium sage / meadow green with a few very small blade clusters and variation; the right half is only rich light chestnut / warm ochre exposed garden soil with small faint grains and a few tiny speckles. Flat overhead view, subtle painterly shapes, deliberately understated, equal lighting, no shadows from large objects. Each texture fills its exact half edge to edge. Crisp straight vertical split exactly halfway. No frames, no grid, no rims, no characters, no writing or logos, no horizon, no isometric sides.
- **배치 아이콘** — 라군 젤리 원화의 배치 버튼을 정면으로 보이게 한다. 하늘색 둥근 사각형, 크림색 방패, 청록색 더하기 표식 순으로 겹치고 왼쪽 위에 흰 반사광을 둔다. 바깥은 투명하게 내보낸다.
- **시냇물 다리** — 가로 1536 × 1024. 중앙은 밝은 잔디로 비우고 위아래에는 연한 꿀색 울타리와 수풀을 둔다. 왼쪽 시냇물의 나무다리와 오른쪽 파란 지붕의 성문을 같은 높이에 한 번씩 둔다. 광원은 왼쪽 위에서 비춘다. 캐릭터·흙·격자·UI는 별도 레이어에서 표시한다.
- **습격대 세 종류** — A production 2D mobile RPG sprite atlas, horizontal wide layout 3:1, exactly THREE separate isolated full-body enemy creatures in a single row, centered at one-sixth, one-half, five-sixths. On transparent background. Each separated by generous transparent margin; do not overlap. All face screen RIGHT in a side three-quarter walking pose, with face and gear readable. A family of cute chibi mischievous forest raiders with large heads, two short feet and big eyes, clean deep brown outlines: left a russet red fox-like scout with red scarf, pointy nose and sly expression, middle a stocky ochre boar footsoldier with leather cap and round bronze buckler, right a big blue grey badger guard with blue steel helmet and broad shield. Friendly stylized round plush toy-like rendering, soft highlights, limited bold color masses, same scale and shared groundline. Whole figure and ears visible for all 3, no tile, no labels, no text, no scenery, no shadows extending beyond the feet. The characters must be readily distinguishable even at 40 pixels.

</details>

## 로비 디펜스 유닛

로비의 동물은 퍼즐 블록과 같은 **캐주얼 카툰**으로 그린다. 파란 블록의 하늘색을 토끼 사수의 후드에, 초록 블록의 밝은 초록을 새싹거북의 등딱지에 쓴다. 두 색 모두 금빛 장비가 닿는 가장자리에서 또렷하게 구분되어야 한다.

![파란 블록과 초록 블록, 토끼 사수, 새싹거북을 큰 그림과 32픽셀로 나란히 비교](art/lobby-units/Puzzle-unit-scale.png)

| 기준 | 그리는 방법 |
|---|---|
| 형태와 비율 | 토끼는 얼굴이 몸통보다 크고 귀와 콩알 모양 발이 바깥으로 보인다. 거북은 옆으로 넓은 반원형 등딱지와 머리 위 떡잎 두 장으로 알아본다. |
| 색과 빛 | 왼쪽 위에 넓은 타원 반사광 하나, 아래쪽에 진한 같은 계열 색 한 면을 둔다. 얼굴은 작은 갈색 눈, 살구색 볼과 짧은 입으로 표정을 만든다. |
| 역할 표식 | 토끼는 파란 활과 노란 화살촉, 거북은 초록 등딱지와 금빛 잎 하나를 남긴다. 작은 크기에서는 이 표식과 머리 윤곽이 먼저 읽혀야 한다. |
| 확인 크기 | 초상은 90픽셀 안팎, 전장에서는 32~40픽셀로 줄여 따뜻한 흙 바닥에서 두 유닛을 나란히 본다. 걷거나 공격해도 귀·활·떡잎이 이웃 칸에 잘리지 않아야 한다. |

**새 유닛을 그릴 때 쓰는 기준 원화**는 위 비교 그림과 아래의 실제 게임용 방향 시트·거북 초상이다. 새로운 역할을 추가할 때는 이름, 대표색, 역할 표식만 바꾸고 얼굴 비율과 광원은 이 기준을 따른다.

제작 문장 예시 — “파란 퍼즐 블록과 초록 퍼즐 블록 옆에 놓일 작은 동물 유닛. 머리가 큰 둥근 몸, 콩알 같은 발, 살구색 볼. 왼쪽 위에 타원형 흰 반사광 하나, 아래쪽에 한 단계 진한 색. 손에 든 장비는 한눈에 읽히는 덩어리 하나. 한 칸에 들어가는 전신, 투명 배경.” 털 한 올, 가죽 주름, 금속 흠집처럼 실제 재질을 묘사하는 세부는 생략한다.

배치 모드에서는 화면 하단의 가로 카드 목록에서 선택한 카드 가장자리에 금색 테두리와 빛 번짐을 표시한다. 전장 위 스테이지명 옆에는 진행 버튼을, 전장 아래에는 노란 참여하기 버튼과 하늘색 방패를 둔다. [로비 배치와 조작](LOBBY-DEFENSE.md)

- [토끼 사수 방향 시트](../Assets/04_Resources/Images/LobbyArcher8Way.png)는 S · SE · E · NE · N · NW · W · SW 순서로 대기·걷기·사격·특수 포즈를 담는다. 전장에서는 입구를 바라보고, 사격할 때 표적 방향으로 활을 내민다.
- [새싹거북 프리팹](../Assets/Resources/Prefab/LobbyTurtle.prefab)은 [파츠 아틀라스](../Assets/Resources/Texture/LobbyTurtle/LobbyTurtleAtlas.png)의 몸통 5방향·발·움츠린 등딱지를 조합한다. 피격 시 적 쪽으로 몸을 숨겨도 떡잎과 금빛 잎 표식은 보인다. [남동쪽 초상](art/lobby-units/SproutTurtle-portrait.png)

### 꼬마 해적단을 추가할 때

다음 공격 몬스터를 만들기 전에 [선택한 3차 5번 원화](art/pirates/ref/pirates.png)와 [후속 15종 비교표](art/pirates/00-Compare.png)를 먼저 확인한다. 해골 정찰병·안대 병사·키 방패 호위병·민트색 등불유령이 기준이다. [부대별 원화와 프롬프트](art/pirates/index.html)는 로컬 브라우저에서 연다. 원화의 설명은 초기 제안이다. [적용한 모델](art/pirates/Blender-Crew.png)과 [실제 편성·기술](BALANCE.md#해적단-편성과-기술)을 함께 확인한다.

1. [제작 안내](art/pirates/README.txt) 순서대로 원화, 새싹거북, 크기 비교표, 로비 화면을 첨부한다. [세 명용](art/pirates/00-Template.txt) 또는 [한 명용](art/pirates/prompts/Single.txt) 프롬프트에서 마지막 역할·색·장비·자세만 바꾼다.
2. 큰 상아색 해골, 안쪽으로 기운 짙은 눈구멍과 주황색 눈빛, 남색 콩알 몸통, 왼쪽 위 반사광을 유지한다. 실루엣을 바꾸는 장비 하나로 역할을 구분한다. 등불유령의 민트색 꼬리와 금빛 등불은 길 안내 표식으로 남긴다.
3. [시안 선택 절차](DEVELOPMENT.md#이미지-생성과-시안-선택)에 따라 기존 해적·방어 동물·꽃 트랩과 나란히 놓고 전장 32·40px와 초상 90px를 비교한다. 선택된 원화와 생성 문장을 함께 보관하고 [Blender 제작 기준](BLENDER-CHARACTERS.md)을 따른다.

### 카드 포인트

[별 모래더미](../Assets/04_Resources/Images/LobbyCardPoints.png)는 1983×793 PNG의 네 번째 열을 사용한다. 좌하단 기준으로 카드별 파란 별은 (1181, 404), 공용 금빛 왕관 별은 (1181, 22)에서 각각 380×380 영역이다. [강화와 분해](LOBBY-CARDS.md#별의-모래와-능력치-강화) 및 로비 보상 알림은 같은 원화를 사용한다. [인벤토리](LOBBY-TABS.md#인벤토리)의 [크림 골드 말풍선](../Assets/Resources/Texture/UI/Lobby/GoldenSandTip.png)은 금색 이중 테두리 안에 설명만 가운데 정렬한다. [카드 상세](LOBBY-CARDS.md#화면에-표시할-정보)는 체력바 아래에 카드별 파란 별과 공용 금빛 왕관 별을 나란히 배치한다. 아이콘 오른쪽에 이름과 잔액을 둔다. 아이템 탭에는 황금 모래만 표시한다. [공용 말풍선](../Assets/Resources/Prefab/UI/Module/UIResourceTooltip.prefab)은 같은 PNG에서 분리한 배경과 화살표를 사용한다. `TooltipPanelHalf`는 장식이 없는 오른쪽 끝을 좌우 대칭으로 배치하고 Sliced로 테두리를 유지한다. `TooltipArrow`는 배경과 분리해 [버튼 위치](LOBBY-TABS.md#인벤토리)에 맞춰 이동하고 상하로 뒤집는다.

### 숲속 친구들 카드 팩

‘햇살 한 잎’은 [크림색 배경](../Assets/04_Resources/Images/ForestPackGrove.png)의 중앙을 비우고 위쪽에 팩 수와 제목만 표시한다. [공통 뒷면](../Assets/04_Resources/Images/ForestPackBack.png) 다섯 장은 3·2로 펼친다. 선택한 카드는 중앙에서 1.85배, 나머지 네 장은 아래 한 줄에 0.69배로 표시한다. [개봉 프리팹](../Assets/Resources/Prefab/UI/Lobby/ForestPack.prefab)의 다음 팩과 결과 보기는 노란색, 한 번에 열기와 결과 확인은 하늘색이다.

### 인벤토리 보유 카드

[공용 카드 프레임](../Assets/04_Resources/Images/LobbyInventoryCard.png)은 세로 3:4 비율이다. 숲 배경에 캐릭터를 올리고 크림색 명판에 이름과 합산 공격·방어, 보너스 합계를 표시한다. 왼쪽 위에는 별 아이콘과 숫자 등급을 나란히 둔다. 상세는 상단 절반의 숲 배경에 전신을 놓고 이름·등급·배치 상태는 발밑 명판에 둔다. 800×1422 기준으로 초상은 한 변 약 380px에 맞춘다. 돋보기에서도 크기를 유지하고, 공격할 때 발을 내딛을 공간만큼 위로 옮긴다. 날개 시안처럼 공격력과 방어력을 나란히 두고 아래에 긴 분홍 체력바를 둔다. 아이템과 성장 창은 크림색 바탕과 짙은 갈색 제목을 쓴다. 크리스털 회복약은 왼쪽부터 +10·+30·+50·+100을 같은 폭으로 잘라 2열로 표시한다. [능력치·성장 아이콘 원화](../Assets/04_Resources/Images/LobbyCardDetailIcons.png). 표시 항목과 등급 산정은 [카드 사양서](LOBBY-CARDS.md)를 따른다.

인벤토리 제목 옆에 카드·아이템·스킨 탭을 둔다. 스킨 미리보기 아래에는 블록·보드·디펜스 배경과 전체 분류를 둔다. 선택한 탭은 상점과 같은 금색 받침으로 표시한다. 카드 탭의 검색창 왼쪽에는 [카드 포인트 원화](../Assets/04_Resources/Images/LobbyCardPoints.png) 위쪽 다섯 번째 칸의 파란 별 카드와 현재 목록의 카드 수를 표시한다. 오른쪽에는 연한 금색 [정렬 버튼](LOBBY-TABS.md#인벤토리)에 갈색 글자와 방향 표시를 넣는다. 크림색 메뉴의 각 행에는 아이콘과 기준을 배치하고 선택한 행은 연한 금색 배경과 체크로 표시한다. 하단 방향 버튼은 구분선 아래에 둔다. 정렬한 카드는 한 줄에 세 장씩 표시한다. 스크롤하면 보이는 캐릭터가 대기 동작을 반복한다. 768 × 192 [카드 아이콘 원화](../Assets/04_Resources/Images/LobbyCardIcons.png)는 왼쪽부터 은별, 금별, 돋보기, 번개가 박힌 보라색 마비 트랩이다. 등급별 별은 카드 왼쪽 위, 돋보기는 오른쪽 위에 놓는다. 트랩은 [속성별 정령 초상](../Assets/04_Resources/Images/LobbyTrapSpirits.png)을 원색으로 표시한다.

카드 전체를 누르면 그 자리에서 중앙으로 커지고 뒤의 목록이 어두워진다. 확대가 끝나면 특수 동작을 한 번 재생하고 대기로 돌아온다. 방울펭귄은 [상세 초상을 눌렀을 때](LOBBY-CARDS.md#화면에-표시할-정보) 웃으며 뛴다. 오른쪽 위 돋보기는 같은 초상의 고유 특성명·효과와 공격 동작·격자를 함께 보여준다. 배치 칸은 레몬색, 사격 가능한 칸은 청록색이다. 토끼는 시트의 사격 자세, 새싹거북과 다른 동물은 프리팹의 공격 동작, 트랩은 발동 섬광을 재생한다. **다시 재생**은 동작을 처음부터 보여준다. 왼쪽 위의 [뒤로 가기 화살표](../Assets/04_Resources/Images/LobbyCardBack.png)는 미리보기에서 카드 상세로, 상세에서 원래 목록 위치로 돌아간다. 화면 전환 애니메이션을 끄면 팝업이 즉시 열리고 닫힌다.

[카드 앞면 PNG 21장](art/lobby-units/InventoryCardFronts.zip)에는 이름과 원화가 들어 있다. 별 등급과 능력치를 표시할 때는 [카드 사양서의 화면별 표시 항목](LOBBY-CARDS.md#화면에-표시할-정보)을 따른다.

### 신규 캐릭터 프리팹과 방향 시트

![공격 5종, 방어 13종, 길막 확인용 등불유령](art/lobby-units/LobbyRoster.png)

[신규 프리팹](../Assets/Resources/Prefab/LobbyRoster)은 같은 이름의 [RGBA 방향 시트](../Assets/Resources/Texture/LobbyRoster)와 [공유 Animator](../Assets/Resources/Animation/LobbyRoster/Roster.controller)를 사용한다. 한 장은 2048 × 1024, 한 칸은 256 × 256이다. 열은 S · SE · E · NE · N · NW · W · SW, 행은 위에서 대기 · 걷기 · 공격 · 특수 동작이다. 일반 시트의 서쪽 세 방향은 동쪽 원화의 좌우 반전이다. [방울펭귄](../Assets/Resources/Texture/LobbyRoster/PenguinBubble.png)은 [그림책 시안](BLENDER-CHARACTERS.md#방울펭귄-게임-시트-재출력)의 둥근 머리와 곱슬깃을 살린다. 몸통은 파란색, 실크햇은 짙은 남색, 모자 띠는 산호색이다. 물방울은 민트색 중심에서 바깥쪽으로 갈수록 짙은 청록색이 된다.

Unity에서 프리팹을 Canvas 아래에 두고 Animator에서 `Walk_SE`나 `Special_W`를 재생한다. 대기와 걷기는 제자리에서 반복하고, 공격과 특수 동작은 같은 방향 대기로 돌아온다. 관절형 새싹거북과 달리 신규 19종은 시트의 자세, 발쪽 피벗, 이동·회전·크기 키를 조합한다. 방울펭귄은 모든 사격에 `Attack`을 쓰고 `Special`은 대기 중 점프와 상세 초상 입력에 쓴다. 그 외 신규 공격 유닛은 일반 사격에 표적 방향의 `Attack`, 적을 처치한 탄에 같은 방향의 `Special`을 재생한다. 방어 유닛은 피격 때 `Special`로 몸을 움츠리거나 방패를 내세운다. 등불유령은 이동 경로를 보여 주는 `Walk`와 봉쇄 타격 `Attack`만 쓴다. [전체 이름과 로비 전투 역할](LOBBY-DEFENSE.md#배치-캐릭터와-등불유령)

## 버튼과 닫기 아이콘
| 요소 | 새 UI에 적용할 때 |
|---|---|
| 공용 버튼 | 네 변이 곧고 모서리만 살짝 둥근 직사각형이다. 왼쪽 위에 긴 흰 반사광과 작은 점을 두고 아래쪽은 진한 색으로 두께를 표현한다. [구매 확인](../Assets/Resources/Prefab/UI/Lobby/ShopPage.prefab)에서 [닫기](../Assets/Resources/Texture/UI/button_Image/Btn_MainButton_Red.png)는 체리 레드에 흰 글자, 구매 확정은 [노란색](../Assets/04_Resources/Images/Btn_MainButton_Yellow.Png)이며 각각 252 × 83이다. [공용 프리팹](../Assets/Resources/Prefab/UI/Module/Button.prefab)의 기본 라벨은 30pt 고동색(#5B3816)이다. |
| 퍼즐 일시정지 | [일시정지 프리팹](../Assets/Resources/Prefab/UI/Popup/PopupPause.prefab)은 검정 배경(알파 0.9) 위에 [크림 패널](../Assets/Resources/Texture/UI/Lobby/CreamPanel.png)을 표시한다. 메뉴·게임 설명에는 왼쪽 위에 [책을 펼친 토끼](../Assets/Resources/Texture/UI/PauseGuide.png), 오른쪽 위에 [공용 닫기](../Assets/04_Resources/Images/Icon_PictoIcon_Close01.png)를 둔다. 하늘색 계속하기, 노란색 게임 설명·스킨, 빨간색 나가기를 너비 572로 세로 배치하고 글자만 중앙에 둔다. 설명 카드는 상세·이전·다음과 쪽수를 표시한다. 돌아가기는 하늘색이다. |
| 준비 팝업 조작 | [튜토리얼](../Assets/Resources/Prefab/UI/Popup/PopupTutorial.prefab)은 크림색 패널에 책을 펼친 토끼, 말풍선과 조작 시범을 배치한다. 시작하기는 공용 하늘색 버튼과 짙은 청록색 글자를 쓴다. START에는 하늘색 젤리 버튼을 쓰고, 닫기는 산호색 원 안에 흰색 ×를 표시한다. [하늘색 버튼](../Assets/04_Resources/Images/Btn_MainButton_Sky.Png) · [닫기 아이콘](../Assets/04_Resources/Images/Icon_PictoIcon_Close01.png) |

[로비 씬](../Assets/01_Scenes/LobbyScene.unity)은 800 × 1422 기준으로 520 × 175 크림 패널 안에 [참여하기](../Assets/Resources/Texture/UI/button_Image/YellowButton.png)를 500 × 107 크기의 노란 직사각형으로 놓는다. `JoinFace`는 `YellowButton_0`을 9분할로 늘려 네 변을 곧게 유지하고 모서리만 살짝 둥글린다. 문구는 트로피 오른쪽 266 너비 안에서 최대 53pt로 자동 조절한다. 아래 띠에 시계와 리그 일정을 나란히 표시한다. [배치 버튼](../Assets/Resources/Prefab/UI/Lobby/PlacementButton.prefab)은 128 × 167이며 화면 오른쪽에 맞춘다.

선택 창을 취소하고 돌아가는 `닫기`와 성장 화면의 `취소`는 빨간색으로 표시한다. 스킨 분류, 상점 안내·구매 완료, 계정 안내처럼 읽고 마치는 창은 [하늘색 확인](../Assets/04_Resources/Images/Btn_MainButton_Sky.Png)에 진청록 글자(#094963)를 쓴다. 카드 팩·강화·분해·승급 결과도 같은 확인 버튼을 쓴다.

성장 화면은 허니 클래식으로 통일한다. [대상 선택](../Assets/Resources/Prefab/UI/Lobby/InventoryPage.prefab)과 [강화·분해](../Assets/Resources/Prefab/UI/Lobby/Growth.prefab), [합성](../Assets/Resources/Prefab/UI/Lobby/Fusion.prefab) 창에는 꿀색 제목 바와 갈색 글자를 쓴다. 배치 해제 경고에서는 제목 바를 빨간색으로 바꾸고 실행은 노란색으로 유지한다. 선택한 능력치는 노란색, 다시 선택과 목록 복귀는 크림색이다.

목록 이동·상세 복귀·계정 관리와 카드 및 스킨의 보조 동작은 [바닐라 크림](../Assets/Resources/Texture/UI/button_Image/Btn_MainButton_Cream.png)에 고동색 글자를 쓴다. 공용 크림색·빨간색·노란색·하늘색 버튼은 456 × 152 원본을 9분할한다. 반사광과 모서리를 고정하도록 Sprite Editor의 Border는 왼쪽·아래·오른쪽·위 순서로 `112 / 40 / 40 / 72`를 쓴다. 메인 전장의 참여하기는 별도 원본의 `300 / 300 / 300 / 340`을 유지한다.

## 보드 블럭

일반 블럭 다섯 종은 둥근 몸체와 위쪽 반사광을 공유한다. 중앙 문양은 빨강이 별, 파랑과 주황이 가로 홈, 초록이 둥근 사각형, 보라가 초승달이다. 모드 선택 UI에서 보드 조각을 인용할 때도 색과 문양을 한 쌍으로 유지한다.

| 생성할 때 첨부한 기준 그림 | 같은 스타일로 만든 원형 폭탄 |
|---|---|
| ![별 문양이 있는 빨간 젤리 블럭](../Assets/04_Resources/Ingame/Block/Block_100-1.png) | ![금빛 불꽃과 심지가 있는 보라색 폭탄 블럭](../Assets/04_Resources/Ingame/Block/Block_200-1.png) |

새 블럭을 만들 때는 왼쪽 PNG를 참조 이미지로 첨부한다. 한 칸에 놓인 젤리처럼 보이게 하는 요소는 둥근 실루엣, 위쪽의 넓고 밝은 반사광, 아래쪽으로 짙어지는 색이다. 폭탄에서는 이 세 요소를 유지하고, 작은 화면에서도 일반 블럭과 구별되도록 짧은 심지로 외곽선을 바꾸고 중앙에 금색 불꽃 하나를 넣었다.

**폭탄 생성 프롬프트 예시**

> 첨부한 빨간 젤리 블럭과 한 세트로 쓸 원형 폭탄 아이콘을 그려줘. 정사각형 투명 캔버스 가운데 자두색 젤리 구체를 놓고, 왼쪽 위에는 연분홍색 타원형 반사광을 크게 넣어줘. 중앙에는 금색 네 갈래 불꽃 하나, 오른쪽 위에는 짧게 휜 심지와 작은 불빛을 넣어줘. 심지 끝까지 투명 여백 안에 들어오게 하고 바닥 그림자와 글자는 생략해줘. 32픽셀로 줄여도 심지와 중앙 문양이 읽히게 해줘.

최종 PNG는 기존 블럭과 같은 **256 × 256**, 투명 배경, 중앙 피벗으로 맞춘다. Unity에서는 단일 Sprite, Pixels Per Unit `1`로 임포트한다. 보드에 나란히 놓았을 때 일반 블럭과 몸체 크기가 어울리고 심지가 잘리지 않는지 확인한다. 파일명과 Addressables 주소는 블럭 ID를 따르며, 폭탄의 주소는 `Block_200-1`이다. [새 블럭 추가 방법](RULES-AND-STAGES.md#새-블럭-추가-방법)

## 준비 팝업 슬롯

![왼쪽부터 링크, 3매치, 탭 매치 순서로 배치한 슬롯 릴](../Assets/04_Resources/Images/ReadyReel.png)

릴은 **가로 3:1 이미지 한 장**이다. [파란 블럭](../Assets/04_Resources/Ingame/Block/Block_100-2.png), [빨간 별 블럭](../Assets/04_Resources/Ingame/Block/Block_100-1.png), [주황 블럭](../Assets/04_Resources/Ingame/Block/Block_100-3.png)의 둥근 실루엣과 타원형 반사광을 사용한다. 민트·분홍·살구색 카드에 연결, 가로 정렬, 탭 동작을 각각 담는다.

**릴 생성 프롬프트 예시**

> 첨부한 보드 젤리의 색, 가운데 문양, 반사광을 유지해 같은 너비의 정사각형 카드 세 장을 가로로 붙여줘. 왼쪽은 파란 젤리 세 개를 빛나는 선으로 연결하고, 가운데는 빨간 별 젤리 세 개를 한 줄에 놓고, 오른쪽은 손끝이 주황 젤리를 누르는 순간을 그려줘. 밝은 파스텔 바탕에 각 그림이 온전히 들어가도록 하고 글자는 생략해줘.

기존 릴을 교체할 때는 정지 화면에서 한 칸씩 잘라 본다. 각 칸에 상징 하나가 온전히 보이고, 왼쪽부터 **링크 → 3매치 → 탭 매치** 순서가 컨트롤러의 `RulePaths`와 `ModeNames`에 맞아야 한다. 릴은 `PopupReady` 프리팹의 `RawImage`가 참조하는 텍스처다. 가로 반복(Wrap U = Repeat)을 유지해야 마지막 칸에서 첫 칸으로 이어진다. [준비 팝업 동작](UI.md#준비-팝업의-플레이-진입) · [PopupReady.cs](../Assets/02_Scripts/UI/Popup/PopupReady.cs)

## 보드 타일과 피벗 게이지

- [버들 울타리 길 원화](../Assets/04_Resources/Images/TutorialWillowPath.png)는 나중에 사용할 수 있도록 보관하며 현재 빌드에서는 제외한다.
- [사각 타일](../Assets/04_Resources/Images/LagoonSquare.png)과 [육각 타일](../Assets/04_Resources/Images/LagoonHex.png)은 청록색 에나멜에 오목하게 들어간 칸을 정면에서 본 모습이다. 생성 시 가운데를 비우고 왼쪽 위 가장자리만 밝게 잡아 젤리 블럭이 먼저 읽히게 했다.
- [게이지 프레임](../Assets/04_Resources/Images/PivotGaugeFrame.png)은 금색 별이 달린 청록색 캡슐, [채움](../Assets/04_Resources/Images/PivotGaugeFill.png)은 색을 입힐 수 있는 진주색 젤리 막대다. 두 원화 모두 글자와 눈금 없이 투명 배경으로 생성했다. 피벗은 별과 막대만 표시한다. 충전 중에는 민트색으로 채우고 발동 순간 게이지를 살짝 키웠다가 금색으로 잔량을 표시한다. 활성 중에는 시계·피벗·점수 테두리 양 끝의 곡선을 각 캡슐 높이에 맞춘다.


## 준비 팝업 패널

[레몬색 패널 원본](../Assets/04_Resources/Images/ReadyPanelYellow.png)은 중앙이 연한 버터색이고 가장자리가 둥근 젤리 테두리다. 왼쪽 위 반사광을 테두리에 두고 중앙을 비워 제목·릴·라이프가 올라갈 자리를 확보한다. 모서리 바깥은 투명하게 내보낸다. 팝업 프리팹은 단일 Sprite를 흰색 틴트로 표시하고, 진청록 본문과 민트색 라이프 배지, 하늘색 START 버튼을 올린다.
