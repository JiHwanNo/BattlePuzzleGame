# PuzleBattleGame UI/도메인 시스템 참고 문서
## 콘텐츠와 C# 매핑

[전체 작업 지도](../MAP.md) · [문서 목록](../README.md) · [게임 사양서](../../../docs/SPEC.md) · [구현 현황](../../../docs/IMPLEMENTATION.md)

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| 로비 공통 상단 재화·프로필·탭 선택·상점 카드 뽑기·개별 카드 인벤토리·전장 배치 모드 | [로비 프리팹](../../Resources/Prefab/UI/Lobby/LobbyNavigation.prefab) · [LobbyDefenseBoard.cs](../../02_Scripts/Lobby/LobbyDefenseBoard.cs) · [LobbyNavigation.cs](../../02_Scripts/Lobby/LobbyNavigation.cs) · [LobbyUnit.cs](../../02_Scripts/Lobby/LobbyUnit.cs) · [LobbyDefenseView.cs](../../02_Scripts/Lobby/LobbyDefenseView.cs) · [전장](../../Resources/Prefab/UI/Lobby/DefenseWorld.prefab) · [전장 캐릭터 연출](../../02_Scripts/Lobby/LobbyDefenseView.Combat.cs) · [유닛](../../02_Scripts/Lobby/LobbyUnitRig.cs) · [적](../../02_Scripts/Lobby/LobbyRaiderView.cs) · [재충전](../../02_Scripts/Lobby/RechargeView.cs) · [트랩 연출](../../02_Scripts/Battle/BattleHitGraphic.cs) · [바닥 트랩](../../../docs/LOBBY-TRAPS.md) · [전장 이동·확대·축소](../../02_Scripts/Lobby/LobbyDefenseView.Placement.cs) · [전장 스킨과 교체](../../02_Scripts/Lobby/LobbyFieldSkin.cs) · [전장 배경](../../02_Scripts/Lobby/LobbyMeadowImage.cs) · [목록](../../02_Scripts/Lobby/LobbyNavigation.Inventory.cs) | `BindArtwork`, `LayoutResourceBar`, `RefreshResources`, `RefreshProfile`, `OnClickTab`, `ShowSelectedTab`, `UpdateMotionIndicator`, `LobbyDefenseView.Initialize`, `LobbyUnitRig.Load`, `LobbyRaiderView`, `RechargeView`, `PreloadField`, `BindFieldArt`, `LobbyFieldSkin.Preload`, `LobbyFieldSkin.Change`, `ApplyFieldSkin`, `LobbyMeadowImage.SetSkin`, `FitBattlefield`, `SetBoardFrame`, `BindBattle`, `FitBattle`, `RefreshBattle`, `LobbyRaiderView.Move`, `PrepareRows`, `FitOverview`, `SetCamera`, `OnDrag`, `OnScroll`, `ZoomAt`, `LobbyMeadowImage.SetField`, `LobbyMeadowImage.OnPopulateMesh`, `PointerCell`, `TraceApproaches`, `TrapPower`, `TrapDamage`, `TriggerTrap`, `TrapTint`, `AnimateTraps`, `BattleHitGraphic.ShowTrap`, `AnimateCombat`, `LobbyUnit.TryInitialize`, `FillTags`, `DrawCard`, `RefreshCatalog`, `ShowCatalogTrait`, `ConfirmHealing`, `PlaceCard`, `StartNextAttempt`, `BeginPlacement`, `SelectCard`, `TryRestoreLayout` |
| 인벤토리 카드·아이템 탭, 회복약과 공용·카드별 모래 수량, 태그 검색·정렬과 배치 목록, 회복 상태, 상세·치료 확인창의 빨간 체력 게이지, 카드 수와 모래 말풍선, 선택 가능 여부와 돋보기의 고유 특성·등급별 별·전신 초상·능력치 펼침과 돋보기 공격·범위 시연 | [LobbyNavigation.Inventory.cs](../../02_Scripts/Lobby/LobbyNavigation.Inventory.cs) · [InventorySortMenu.cs](../../02_Scripts/Lobby/InventorySortMenu.cs) · [InventorySortRow.cs](../../02_Scripts/Lobby/InventorySortRow.cs) · [LobbyCardPortrait.cs](../../02_Scripts/Lobby/LobbyCardPortrait.cs) · [카드](../../02_Scripts/Lobby/InventoryCardView.cs) · [칩](../../02_Scripts/Lobby/InventoryTagView.cs) · [상세](../../02_Scripts/Lobby/LobbyNavigation.CardDetail.cs) · [고유 특성](../../02_Scripts/PuzzleCore/Module/UnitTraits.cs) | `RefreshInventoryList`, `OpenSortMenu`, `CloseSortMenu`, `OnScroll`, `BindRows`, `OnClickSort`, `SelectInventorySort`, `ReverseSort`, `ShowFirstInventoryRow`, `CompareInventoryCards`, `NewestInventoryRow`, `OpenInventoryCards`, `OpenInventoryItems`, `SelectInventoryPanel`, `RefreshPotions`, `SelectPotion`, `UpdatePotionSelection`, `ShowPotionTip`, `ShowSandTip`, `ShowCardSandTip`, `ShowGoldenSandTip`, `DetailSandAmount`, `OnClickInspect`, `OnClickPlace`, `OnClickTag`, `CreateSlot`, `CreateChip`, `FilterOwnedCards`, `MatchesInventoryTags`, `SelectionRestriction`, `SelectTag`, `BindCombatDetails`, `LayoutPlacementArea`, `RefreshBottomBar`, `ShowSiegeConfirmation`, `RefreshPlacementCards`, `InspectCard`, `UnitTrait`, `ShowUnitTrait`, `OnClickTrait`, `RefreshStatus`, `RefreshVisibleStatus`, `DisplayHealth`, `RefreshHealthDetail`, `AnimateHealth`, `UpdateRecovery`, `OpenTreatment`, `CancelTreatment`, `ConfirmTreatment`, `ApplyDetailZoom`, `ToggleDetailStat`, `OpenAttackPreview`, `BindDetailState`, `PlayAttack` |
| 인벤토리의 분해·강화·합성 선택, 배치 경고, 확정과 결과 | [인벤토리](../../Resources/Prefab/UI/Lobby/InventoryPage.prefab) · [분해·강화](../../Resources/Prefab/UI/Lobby/Growth.prefab) · [합성](../../Resources/Prefab/UI/Lobby/Fusion.prefab) · [상세](../../02_Scripts/Lobby/LobbyNavigation.CardDetail.cs) · [성장·합성](../../02_Scripts/Lobby/LobbyNavigation.Growth.cs) · [비용과 거래](../../02_Scripts/Lobby/LobbyDefenseBoard.cs) · [저장](../../02_Scripts/Lobby/LobbyDefenseView.cs) | `PlacedMaterials`, `AwaitPlacementWarning`, `DetachMaterial`, `ShowGrowthResult`, `SetGrowthResultVisible`, `OpenSalvage`, `OpenUpgrade`, `OpenFusion`, `BeginSelection`, `PickGrowthCard`, `CancelSelection`, `EndSelection`, `RefreshGrowthPreview`, `RefreshUpgradePreview`, `ConfirmGrowth`, `RefreshFusionPreview`, `PreviewFusion`, `ConfirmFusion`, `UsesAttack`, `SalvageRestriction`, `QuoteUpgrade`, `TrySalvage`, `TryUpgrade`, `TryFuse`, `SalvageCard`, `UpgradeCard`, `FuseCards` |
| 팝업/탭 스택·뒤로 가기·전체 닫기 | [DomainManager.cs](../../02_Scripts/Manager/DomainManager.cs) | `OpenPopup`, `OpenTab`, `Back`, `CloseAll` |
| 팝업/탭 공통 계약 | [IDomainNode.cs](../../02_Scripts/Manager/IDomainNode.cs) | `IDomainNode` |
| 팝업 생성·파괴·씬별 등록 | [PopupController.cs](../../02_Scripts/Manager/PopupController.cs) | `CreatePopup`, `CancelPendingPopups`, `DestroyPopup` |
| 팝업 열기/닫기 생명주기·애니메이션 | [PopupBase.cs](../../02_Scripts/Manager/PopupBase.cs) | `Open`, `Close`, `OpenRoutine`, `CloseRoutine` |
| 팝업 버튼 처리용 기반 클래스 | [PopupHandler.cs](../../02_Scripts/Manager/PopupHandler.cs) | `ClosePopup`, `BackPopup` |
| 탭 검색·활성화·비활성화 | [TabController.cs](../../02_Scripts/Manager/TabController.cs) | `ActivateTab`, `DeactivateTab` |
| 탭 생명주기·애니메이션 확장 | [TabBase.cs](../../02_Scripts/Manager/TabBase.cs) | `Activate`, `Deactivate`, `ActivateAnimation`, `DeactivateAnimation` |
| [재화 아이콘과 수량, 공용 말풍선](../00_Guide/PREFAB_STRUCTURE.md#6-공용-재화-말풍선) | [UIResourceTooltip.cs](../../02_Scripts/UI/UIResourceTooltip.cs) · [말풍선](../../Resources/Prefab/UI/Module/UIResourceTooltip.prefab) · [UIResourceAmount.cs](../../02_Scripts/UI/UIResourceAmount.cs) · [수량 프리팹](../../Resources/Prefab/UI/Module/UIResourceAmount.prefab) · [재화 연결](../../02_Scripts/Lobby/LobbyNavigation.cs) · [보상 배치](../../02_Scripts/Lobby/LobbyNavigation.IdleReward.cs) | `BindResource`, `ArrangeRewards`, `Bind`, `SetBalance`, `SetReward`, `ShowDescription`, `Show`, `ShowText`, `Bounds`, `Measure`, `Place`, `LateUpdate`, `Hide`, `HideWithin` |
| 공용 버튼 입력·젤리 패널·상태 배지 | [공용 패널](../../Resources/Prefab/UI/Backplate.prefab) · [UIButton.cs](../../02_Scripts/UI/UIButton.cs) | `UIButton.OnClickEvent`, `LagoonUI.Surface`, `LagoonUI.Backplate` |
| 화면별 안전 영역·가장자리와 동적 배치 | [UILayout.cs](../../02_Scripts/UI/UILayout.cs) · [CanvasEdgeAnchor.cs](../../02_Scripts/UI/CanvasEdgeAnchor.cs) | `Viewport`, `TryUpdate`, `SetAnchors`, `SetFrame`, `FitBottom`, `SetEdge`, `Apply` |
| 씬·프리팹 필수 참조 검사 | [UIPrefabValidation.cs](../../02_Scripts/UI/UIPrefabValidation.cs) | `Run`, `CheckFieldSkins`, `CheckButtons`, `CheckDetailStars`, `CheckInventoryTabs`, `CheckTreatmentNavigation`, `CheckInventoryActions`, `CheckResourceBalance`, `CheckResourceTooltip` · Tools → UI → 씬과 프리팹 참조 검사 |
| 보드 위 시계·피벗·점수와 최상단 내 전장 | [경기 정보 줄](../../Resources/Prefab/UI/BattleHud.prefab) · [그래픽 연결](../../02_Scripts/Battle/BattleHudView.cs) · [BattleHudLayout.cs](../../02_Scripts/Battle/BattleHudLayout.cs) · [BattleSummonFieldView.cs](../../02_Scripts/Battle/BattleSummonFieldView.cs) | `BattleHudView.Bind`, `RefreshSurfaceDensity`, `RefreshLayout`, `PlayScorePulse`, `RefreshEffects`, `FitField`, `BindRaiders`, `AnimateRaiders` |
| [일시정지와 도움말](../../../docs/INGAME-BATTLE.md#일시정지와-도움말) | [PopupPause.cs](../../02_Scripts/UI/Popup/PopupPause.cs) · [프리팹](../../Resources/Prefab/UI/Popup/PopupPause.prefab) · [패널·강조선·재개 아이콘](../../02_Scripts/UI/Popup/PausePanelGraphic.cs) | `Bind`, `BindExamples`, `BindTopics`, `OpenPause`, `ShowPage`, `PreviousPage`, `NextPage`, `OpenDetails`, `CloseDetails`, `Resume`, `AskLeave`, `CancelLeave`, `Leave`, `PausePanelGraphic.OnPopulateMesh` |
| 배틀 매칭·상대 프로필·결과 막대 | [PopupBattle.cs](../../02_Scripts/UI/Popup/PopupBattle.cs) · [매칭 팝업](../../Resources/Prefab/UI/Popup/PopupBattle.prefab) · [결과 프리팹](../../Resources/Prefab/UI/Popup/BattleResult.prefab) · [BattleResultView.cs](../../02_Scripts/UI/Popup/BattleResultView.cs) · [BattleScoreBars.cs](../../02_Scripts/UI/Popup/BattleScoreBars.cs) · [BattleVictoryBurst.cs](../../02_Scripts/UI/Popup/BattleVictoryBurst.cs) | `Start`, `InitializeView`, `Highlight`, `Reveal`, `ShowFailure`, `OnClickClose`, `BattleResultView.Show`, `Animate`, `BattleResultView.Reveal`, `BattleScoreBars.SetValues`, `BattleVictoryBurst.Play`, `OnPopulateMesh` |
| 스테이지 준비·슬롯 연출·게임 진입 | [PopupReady.cs](../../02_Scripts/UI/Popup/PopupReady.cs) | `OnClickStart`, `SpinAndStart`, `OnClickClose` |
| 로비 튜토리얼·대전 진입 | [메인 조작부](../../02_Scripts/Lobby/LobbyMainControls.cs) · [LobbyMain.cs](../../02_Scripts/Lobby/LobbyMain.cs) | `OnClickPlay`, `PrepareBattle`, `TryRestoreBattleSpec` |
| 준비 팝업 라이프·서버 충전 시각 | [PlayerLives.cs](../../02_Scripts/Lobby/PlayerLives.cs) | `GetRemaining`, `Remaining` |
| Shared 공용 팝업 등록 | [SharedPopupController.cs](../../02_Scripts/Manager/SharedPopupController.cs) | `ControllerName` |
| 로비 팝업 등록·로비 직접 실행 시 매니저 대기 | [LobbyPopupController.cs](../../02_Scripts/Lobby/LobbyPopupController.cs) | `ControllerName`, `RegisterWhenReady` |
| 게임 팝업 등록 | [GamePopupController.cs](../../02_Scripts/PuzzleCore/Controller/GamePopupController.cs) | `ControllerName` |
| 로비 탭 컴포넌트 (TabBase 상속) | [LobbyTabController.cs](../../02_Scripts/Lobby/LobbyTabController.cs) | `LobbyTabController` |
| 대전 전용 피벗 충전·활성 게이지 | [PivotGaugeView.cs](../../02_Scripts/Battle/Pivot/PivotGaugeView.cs) | `PivotGaugeView`, `Refresh`, `Dispose` |

내 퍼즐판 바로 위에 시계와 남은 시간, 피벗, 점수를 한 줄로 모은다. 시간과 점수는 글꼴 본래 굵기를 유지하고 숫자 사이를 띄운다. 점수는 확대할 때도 금색 테두리 안에 여백을 둔다. 피벗은 글자 없이 별과 막대만 두며 충전 중에는 민트색, 발동 중에는 금색 막대의 길이로 잔량을 나타낸다. 피벗 발동 중에는 보드 테두리(링크는 육각 셀 외곽선), 두 게이지와 점수의 금빛이 같은 박자로 밝아졌다 옅어진다. 피벗이 끝나면 기본 색으로 돌아간다. 튜토리얼에서는 첫 매칭 전까지만 경기 정보 줄 위에 조작법을 표시한다. 안내가 사라져도 보드는 안전 영역 하단에 그대로 둔다.

상대 기록의 선택·호환 조건과 재생 실패 시 판정은 [인게임 사양서](../../../docs/INGAME-BATTLE.md#현재-승패와-기록)를 따른다. 서버가 추첨한 모드에 개인 기록이 없으면 연습 상대(CPU)를 표시한다. 양쪽에 같은 규칙·맵을 적용하고 내 보드는 새 시드로, 상대는 기록된 시드로 시작한다. 배틀에서는 작은 상대 퍼즐 바로 아래에 점수 또는 재생 오류만 한 줄로 표시한다.

## 도메인 시스템 개요

URL 방식 경로로 UI 상태를 추적 (예: `/Lobby/Shop/ItemDetail`).

```
DomainManager (SharedScene 싱글톤)
├─ 팝업: 스택 방식 (생성/파괴)
│   PopupController → PopupBase (프리팹) → PopupHandler (로직)
└─ 탭: 전환 방식 (활성/비활성)
    TabController → TabBase (UI)
```

## DomainManager API
### 열기
| 메서드 | 동작 |
|--------|------|
| `OpenPopup(name, callback?)`, `OpenPopup(name, callback, singleInstance)` | 기본 호출은 요청마다 팝업을 연다. `singleInstance`가 참이면 같은 이름의 팝업이 열려 있거나 일반 호출을 포함해 생성 중일 때 건너뛴다. 생성 실패 후에는 다시 열 수 있다. |
| `OpenTab(name, callback?)` | 이전 탭 위의 팝업 모두 닫기 → 이전 탭 비활성화 → 새 탭 활성화 |

### 닫기
| 메서드 | 동작 |
|--------|------|
| `Close(name)` | 해당 도메인 + 그 위의 모든 도메인 닫기 |
| `Back()` | 최상위 도메인 하나 닫기 |
| `CloseAll()` | 전체 도메인 닫기 (씬 전환 시 Main에서 호출) |

### 조회
| 메서드 | 반환 |
|--------|------|
| `Peek()` | 최상위 IDomainNode |
| `IsOpen(name)` | bool |
| `GetDomain<T>(name)` | 타입 캐스팅된 도메인 인스턴스 |
| `CurrentPath` | URL 문자열 (예: "/Lobby/Shop") |

### 컨트롤러 등록
- `Register(PopupController)` / `Unregister(PopupController)`
- `Register(TabController)` / `Unregister(TabController)`
- OnEnable/OnDisable에서 자동 호출됨

## 팝업 생명주기

```
DomainManager.OpenPopup("ItemDetail")
  → _activePopupController.CreatePopup("ItemDetail")
    → AssetManager.LoadGameObjectFromResourcesAsync("Prefab/UI/Popup/ItemDetail")  ← Resources 경로 패턴
      → 인스턴스 생성 → 루트의 PopupBase 확인 (누락 시 생성 실패)
        → _domainStack에 추가
          → PopupBase.Open()
            → dim 페이드인 + content 스케일 (0→1, OutBack, 0.3초)
              → OnOpened 이벤트
```

```
PopupHandler.ClosePopup() 또는 DomainManager.Close(name)
  → PopupBase.Close()
    → content 스케일 (1→0, InBack) + dim 페이드아웃
      → OnClosed 이벤트
        → PopupController.DestroyPopup() → GameObject 파괴
```

### PopupBase 주요 멤버
| 멤버 | 용도 |
|------|------|
| `PopupName` / `DomainName` | 식별 이름 |
| `IsAnimating` | 애니메이션 중 여부 (true일 때 조작 차단) |
| `_dimBackground` (Image) | 딤 배경 (alpha 0→0.5) |
| `_contentPanel` (RectTransform) | 콘텐츠 패널 (스케일 애니메이션) |
| `_animationDuration` | 기본 0.3초 |
| `Open()` / `Close(callback?)` | 열기/닫기 애니메이션 |
| `RequestClose()` | `DomainManager.Close(PopupName)` 호출 |
| `RequestBack()` | `DomainManager.Back()` 호출 |

## 팝업 핸들러 (PopupHandler)

팝업별 로직을 구현하는 추상 클래스. PopupBase와 같은 GameObject에 부착.

```csharp
// 예: PopupReady.cs
public class PopupReady : PopupHandler
{
    [UnityEngine.Scripting.Preserve] public void OnClickStart() { /* 게임 데이터 준비 → GameScene 이동 */ }
    [UnityEngine.Scripting.Preserve] public void OnClickClose() { ClosePopup(); }
}
```

- `ClosePopup()`: `DomainManager.Close(PopupName)` (IsAnimating 중이면 차단)
- `BackPopup()`: `DomainManager.Back()` (IsAnimating 중이면 차단)
- 메서드는 `UIButton`의 `SendMessage`로 호출됨

## 탭 생명주기

```
DomainManager.OpenTab("ShopTab")
  → 이전 탭 위의 팝업 전부 Close
    → 이전 탭 Deactivate
      → _activeTabController.ActivateTab("ShopTab")
        → _tabRoot 하위에서 TabBase 검색 (비활성 포함)
          → TabBase.Activate()
            → OnActivateStart() → ActivateAnimation() → OnActivateComplete()
              → OnActivated 이벤트
```

### TabBase 주요 멤버
| 멤버 | 용도 |
|------|------|
| `TabName` / `DomainName` | 식별 이름 (기본값: GameObject.name) |
| `IsAnimating` | 애니메이션 중 여부 |
| `Activate()` | 활성화 (SetActive(true) + 애니메이션) |
| `Deactivate(callback?)` | 비활성화 (애니메이션 → SetActive(false)) |

### 오버라이드 포인트 (protected virtual)
```csharp
OnActivateStart()       // 활성화 시작 전
ActivateAnimation()     // IEnumerator - 커스텀 애니메이션
OnActivateComplete()    // 활성화 완료 후
OnDeactivateStart()     // 비활성화 시작 전
DeactivateAnimation()   // IEnumerator - 커스텀 애니메이션
OnDeactivateComplete()  // 비활성화 완료 후
```

## UIButton (입력 연결)
모든 버튼은 Inspector에서 `UIButton.OnClickEvent`를 한 번 연결한다. `[Preserve] public void` 수신자는 인자가 없거나 문자열 하나를 받는다. 재사용 슬롯은 `OnClickInspect`, `OnClickPlace`, `OnClickTag`에서 현재 데이터를 읽는다. 생성 후 대상이 정해지는 맵 도구 팔레트는 `SetCallback`을 쓴다.

| 필드 | 용도 |
|------|------|
| `_root` (MonoBehaviour) | 메시지를 받을 대상 (PopupHandler, TabBase 등) |
| `_unityButton` (Button) | Unity Button 컴포넌트 |
| `_callbackName` (string) | 호출할 메서드 이름 |
| `_callbackValue` (string) | 선택적 문자열 인자 |

**동작**: `Button.onClick` → `UIButton.OnClickEvent()` → `_root.SendMessage(_callbackName, _callbackValue?)`

## 씬별 컨트롤러

| 컨트롤러 | ControllerName | 위치 |
|----------|---------------|------|
| SharedPopupController | `"Shared"` | SharedScene (공용 팝업: 네트워크 에러 등) |
| LobbyPopupController | `"Lobby"` | LobbyScene |
| GamePopupController | `"Game"` | GameScene |
| LobbyTabController | — | Lobby 폴더 (TabBase 상속) |

## 팝업 추가 방법 (체크리스트)

1. `Assets/Resources/Prefab/UI/Popup/`에 프리팹을 만들고 같은 객체에 PopupBase와 PopupHandler 서브클래스를 붙인다. 핸들러의 `_popup`과 PopupBase의 `_dimBackground`, `_contentPanel`을 연결한다.
2. UIButton의 `_root`와 `_callbackName`에 핸들러와 메서드명을 지정한다. `DomainManager.Instance.OpenPopup("팝업이름")`으로 연다.

## 사이드 스테이지 팝업

제안된 모드별 목록 화면과 팝업 구성은 [사이드 스테이지 UI](UI_SIDE_STAGE.md)에 정리했다.

## 탭 추가 방법 (체크리스트)

1. TabController의 `_tabRoot` 아래 객체에 TabBase 서브클래스를 붙이고 `TabName`을 지정하거나 객체 이름을 사용한다.
2. 필요하면 `ActivateAnimation()`과 `DeactivateAnimation()`을 오버라이드하고 `DomainManager.Instance.OpenTab("탭이름")`으로 연다.

## 준비 팝업의 플레이 진입

릴의 세 칸 구성과 생성 프롬프트는 [슬롯 스타일](../../../docs/ART-STYLE.md#준비-팝업-슬롯)에, 배경 이미지와 글자색은 [준비 팝업 패널](../../../docs/ART-STYLE.md#준비-팝업-패널)에 정리했다.

- 로비 탭·프로필·재화·배치 조작은 [로비 사양서](../../../docs/LOBBY-DEFENSE.md)를, 인벤토리·배치 목록·상세 화면의 카드 정보는 [카드 사양서](../../../docs/LOBBY-CARDS.md#화면에-표시할-정보)를 따른다. [로비 씬](../../01_Scenes/LobbyScene.unity)의 MainTab과 [LobbyNavigation](../../Resources/Prefab/UI/Lobby/LobbyNavigation.prefab)에서 편집한다. [LobbyMain](../../02_Scripts/Lobby/LobbyMain.cs)이 준비 후 원화와 문구를 적용한다. 클릭은 프리팹에 저장하고 검색과 스크롤은 `Bind`에서 연결한다. [카드 상세](../../Resources/Prefab/UI/Lobby/CardDetail.prefab)의 별은 네 칸에 따로 연결한다. 아이템 탭과 카드 상세에서 `RefreshResources`가 황금 모래를 갱신한다. 일반 모래는 상세의 `BindDetailState`와 성장 창에서만 표시한다. `RefreshPotions`가 아이템 2열과 체력바 팝업을 갱신한다. 특성은 돋보기 화면에 직접 표시한다. 합성 계승 조합은 `ShowFusionPreview`에서 한 번 계산하고 전투 저장 대기 중에는 `RefreshCardAvailability`에서 확정 입력을 잠근다. 두 화면은 설명만 표시하는 말풍선을 공유한다. `LayoutResourceBar`가 정한 영역 안에서 상세는 `_detailSandTipArea`로 명판을 피한다. `SelectInventoryPanel`은 말풍선을 닫고 카드 검색·정렬 상태를 유지한 채 두 목록의 표시를 전환한다. [인벤토리 페이지](../../Resources/Prefab/UI/Lobby/InventoryPage.prefab)는 [태그 칩](../../Resources/Prefab/UI/Lobby/TagChip.prefab)과 별도로 [정렬 메뉴](../../../docs/LOBBY-TABS.md#인벤토리)를 둔다. `InventorySortMenu.Bind`의 기준별 문구·아이콘 영역·비교 키 목록에 항목을 추가하면 스크롤 범위가 늘어난다. `BindRows`는 보이는 [정렬 행](../../Resources/Prefab/UI/Lobby/InventorySortRow.prefab)과 경계에 걸친 한 행만 재사용한다. `FilterOwnedCards`는 표시 목록만 정렬하며 스크롤 중에는 순서를 재계산하지 않는다. [배치 카드](../../Resources/Prefab/UI/Lobby/PlacementCard.prefab)는 [인벤토리 카드](../../Resources/Prefab/UI/Lobby/InventoryCard.prefab)의 Variant이며 목록마다 보이는 슬롯을 재사용한다.
- 상단 바의 `RefreshResources`는 서버가 확인한 라이프와 골드를 갱신한다. `RefreshProfile`은 [계정 확인](../../../docs/GAME-FLOW.md#서버-계정-확인) 뒤 최초 표시와 `ProfileChanged` 알림에서 닉네임·리그 등급과 무료·유료 잼 합계를 표시한다. 로비를 닫을 때 구독을 해제한다. `PlayerLives`는 서버 시각과 완충 시각으로 잔여 시간을 표시한다.
- 참여하기는 `LobbyMain.OnClickPlay`로 `PopupBattle`을 한 번만 연다. 응답 목록이 비어 있으면 튜토리얼을 표시하고, 상대가 있으면 복원한 기록에 맞춰 프로필과 모드를 공개한다. 복원 실패 시 입장을 중단한다. 닫으면 입장을 취소한다. [배치 방패](../../Resources/Prefab/UI/Lobby/PlacementButton.prefab)는 화면 오른쪽에 맞추고 [스테이지 정보](../../Resources/Prefab/UI/Lobby/StageHeader.prefab)는 전장 캔버스에 연결한다. 스테이지에서 `PopupReady`를 열면 `RefreshLives`가 START 활성 여부를 갱신하고 `SpinAndStart`가 모드를 추첨한다. [첫 판과 대전 진입](../../../docs/INGAME-BATTLE.md#한-판의-진행)
- `GameScene`은 [전장](../../Resources/Prefab/UI/BattleField.prefab), [상대 퍼즐](../../Resources/Prefab/UI/BattleReplay.prefab), 점수와 대결 결과창을 참조한다. 결과창은 매칭 프로필과 승자 표시, 좌우 점수 막대, 재도전·복귀 버튼을 묶는다. 전장에는 로비의 `DefenseWorld`를 중첩해 [선택한 스킨](../../../docs/LOBBY-DEFENSE.md#전장-배경-스킨)을 적용하고 배틀 전용 무리 수와 상대 미리보기를 표시한다. `로비로` 버튼은 `LobbyScene`을 연다. [대전 HUD와 결과 표시](../../../docs/INGAME-VIEW-AND-BATTLE.md#스테이지와-90초-대전)
