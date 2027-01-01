# PuzleBattleGame UI/도메인 시스템 참고 문서
[전체 작업 지도](MAP.md) · [문서 목록](README.md) · [게임 사양서](SPEC.md) · [구현 현황](IMPLEMENTATION.md)
## 콘텐츠와 C# 매핑
| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| 카드 뽑기 구매 확인·선택·자동 개봉·보상 표시 | [개봉 화면](../Assets/Resources/Prefab/UI/Lobby/ForestPack.prefab) · [카드](../Assets/Resources/Prefab/UI/Lobby/ForestPackCard.prefab) · [ForestPackView.cs](../Assets/02_Scripts/Lobby/ForestPackView.cs) · [ForestPackView.Motion.cs](../Assets/02_Scripts/Lobby/ForestPackView.Motion.cs) · [ForestPackCard.cs](../Assets/02_Scripts/Lobby/ForestPackCard.cs) · [ForestPackEffect.cs](../Assets/02_Scripts/Lobby/ForestPackEffect.cs) · [ServerProgress.cs](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) · [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [LobbyDefenseBoard.cs](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) | `Open`, `Resume`, `RefreshShop`, `LobbyDefenseBoard.FreeCardSlots`, `LobbyDefenseBoard.CardInventoryLimit`, `Buy`, `ConfirmPurchase`, `CancelPurchase`, `Pick`, `Skip`, `Deal`, `Reveal`, `Turn`, `Spotlight`, `Results`, `ForestPackEffect.Shine`, `ForestPackCard.Show`, `PackState`, `ServerProgress.ApplyReceipt`, `LobbyDefenseBoard.ReceivePackCards` |
| 로비 상단 재화·프로필, 일반·유료 상점과 구매 확인, 개별 인벤토리 태그 생성·전장 배치 모드 | [ShopPage.cs](../Assets/02_Scripts/Lobby/ShopPage.cs) · [상점 프리팹](../Assets/Resources/Prefab/UI/Lobby/ShopPage.prefab) · [로비 프리팹](../Assets/Resources/Prefab/UI/Lobby/LobbyNavigation.prefab) · [LobbyNavigation.cs](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) · [ForestPackView.cs](../Assets/02_Scripts/Lobby/ForestPackView.cs) · [LobbyNavigation.Inventory.cs](../Assets/02_Scripts/Lobby/LobbyNavigation.Inventory.cs) · [배치 패널](../Assets/Resources/Prefab/UI/Lobby/PlacementPanel.prefab) · [배경 그라데이션](../Assets/02_Scripts/UI/Popup/PausePanelGraphic.cs) · [LobbyUnit.cs](../Assets/02_Scripts/Lobby/LobbyUnit.cs) · [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) | `BindArtwork`, `RefreshProfile`, `RefreshLobbyData`, `CountLives`, `RefreshStock`, `LobbyUnit.TryInitialize`, `FillTags`, `DrawCard`, `PreloadPack`, `OpenPack`, `PrepareBanners`, `PrepareLeague`, `LobbyNavigation.Transition`, `RefreshCardAvailability`, `RefreshCatalog`, `ShopPage.Bind`, `Click`, `RefreshDaily`, `ScheduleReset`, `RefreshState`, `Submit`, `AreaLabel`, `LobbyCard.Grade`, `SelectCard`, `LayoutPlacementArea`, `RefreshBottomBar`, `PausePanelGraphic.OnPopulateMesh` |
| 인벤토리 태그 검색·필터와 선택 제한 | [목록](../Assets/02_Scripts/Lobby/LobbyNavigation.Inventory.cs) · [태그 생성](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) | `FilterOwnedCards`, `SelectTag`, `FillTags`, `SelectionRestriction` |
| 인벤토리 카드·아이템·스킨 탭, 회복약과 공용·카드별 모래 수량, 태그 검색·정렬과 배치 목록, 회복 상태, 상세·치료 확인창의 빨간 체력 게이지, 카드 수와 모래 말풍선, 선택 가능 여부와 돋보기의 고유 특성·등급별 별·전신 초상·공격 보너스 보정 내역과 돋보기 공격·범위 시연 | [LobbyNavigation.Inventory.cs](../Assets/02_Scripts/Lobby/LobbyNavigation.Inventory.cs) · [InventorySortMenu.cs](../Assets/02_Scripts/Lobby/InventorySortMenu.cs) · [InventorySortRow.cs](../Assets/02_Scripts/Lobby/InventorySortRow.cs) · [LobbyCardPortrait.cs](../Assets/02_Scripts/Lobby/LobbyCardPortrait.cs) · [카드](../Assets/02_Scripts/Lobby/InventoryCardView.cs) · [칩](../Assets/02_Scripts/Lobby/InventoryTagView.cs) · [상세](../Assets/02_Scripts/Lobby/LobbyNavigation.CardDetail.cs) · [고유 특성](../Assets/02_Scripts/PuzzleCore/Module/UnitTraits.cs) | `RefreshInventoryList`, `OpenSortMenu`, `CloseSortMenu`, `OnScroll`, `BindRows`, `OnClickSort`, `SelectInventorySort`, `ReverseSort`, `ShowFirstInventoryRow`, `CompareInventoryCards`, `NewestInventoryRow`, `OpenInventoryCards`, `OpenInventoryItems`, `SelectInventoryPanel`, `RefreshPotions`, `SelectPotion`, `UpdatePotionSelection`, `ShowPotionTip`, `ShowSandTip`, `ShowCardSandTip`, `ShowGoldenSandTip`, `DetailSandAmount`, `OnClickInspect`, `OnClickPlace`, `OnClickTag`, `CreateSlot`, `CreateChip`, `MatchesInventoryTags`, `BindCombatDetails`, `BindRangeGrid`, `LayoutPlacementArea`, `RefreshBottomBar`, `ShowSiegeConfirmation`, `RefreshPlacementCards`, `InspectCard`, `UnitTrait`, `ShowUnitTrait`, `OnClickTrait`, `RefreshStatus`, `DisplayHealth`, `RefreshHealthDetail`, `AnimateHealth`, `RefreshCardHealth`, `OpenTreatment`, `CancelTreatment`, `ConfirmTreatment`, `ApplyDetailZoom`, `ToggleDetailStat`, `BindDetailStat`, `OpenAttackPreview`, `BindDetailState`, `PlayDetailAction`, `PlaySpecial`, `PlayPreviewAttack`, `PlayAttack` |
| 인벤토리의 분해·강화·합성 선택, 배치 경고, 확정과 결과 | [인벤토리](../Assets/Resources/Prefab/UI/Lobby/InventoryPage.prefab) · [분해·강화](../Assets/Resources/Prefab/UI/Lobby/Growth.prefab) · [합성](../Assets/Resources/Prefab/UI/Lobby/Fusion.prefab) · [상세](../Assets/02_Scripts/Lobby/LobbyNavigation.CardDetail.cs) · [성장·합성](../Assets/02_Scripts/Lobby/LobbyNavigation.Growth.cs) · [합성 미리보기](../Assets/02_Scripts/Lobby/LobbyUnit.cs) · [비용과 거래](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [저장](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) | `PlacedMaterials`, `AwaitPlacementWarning`, `DetachMaterial`, `ShowGrowthResult`, `SetGrowthResultVisible`, `SetGrowthHeader`, `SetFusionResultVisible`, `OpenSalvage`, `OpenUpgrade`, `OpenFusion`, `BeginSelection`, `PickGrowthCard`, `CancelSelection`, `EndSelection`, `RefreshGrowthPreview`, `RefreshUpgradePreview`, `ConfirmGrowth`, `WaitForGrowth`, `CompleteGrowth`, `ShowFusionResult`, `RefreshFusionPreview`, `PreviewFusion`, `ConfirmFusion`, `UsesAttack`, `SalvageRestriction`, `QuoteUpgrade`, `TrySalvage`, `TryUpgrade`, `TryFuse`, `SalvageCard`, `UpgradeCard`, `FuseCards` |
| 팝업/탭 스택·뒤로 가기·전체 닫기 | [DomainManager.cs](../Assets/02_Scripts/Manager/DomainManager.cs) | `OpenPopup`, `OpenTab`, `Back`, `CloseAll` |
| 팝업/탭 공통 계약 | [IDomainNode.cs](../Assets/02_Scripts/Manager/IDomainNode.cs) | `IDomainNode` |
| 팝업 생성·파괴·씬별 등록 | [PopupController.cs](../Assets/02_Scripts/Manager/PopupController.cs) | `CreatePopup`, `CancelPendingPopups`, `DestroyPopup` |
| 팝업 열기/닫기 생명주기·애니메이션 | [PopupBase.cs](../Assets/02_Scripts/Manager/PopupBase.cs) | `Open`, `Close`, `OpenRoutine`, `CloseRoutine`, `PopupMotion.Open`, `PopupMotion.Play`, `PopupMotion.Expand`, `PopupMotion.Scale`, `PopupMotion.Fit` |
| 팝업 버튼 처리용 기반 클래스 | [PopupHandler.cs](../Assets/02_Scripts/Manager/PopupHandler.cs) | `ClosePopup`, `BackPopup` |
| 탭 검색·활성화·비활성화 | [TabController.cs](../Assets/02_Scripts/Manager/TabController.cs) | `ActivateTab`, `DeactivateTab` |
| 탭 생명주기·애니메이션 확장 | [TabBase.cs](../Assets/02_Scripts/Manager/TabBase.cs) | `Activate`, `Deactivate`, `ActivateAnimation`, `DeactivateAnimation` |
| 버튼 그룹 선택과 해제 | [UIButtonGroup.cs](../Assets/02_Scripts/UI/UIButtonGroup.cs) | `Select`, `ClearSelection`, `RefreshButtons` |
| 화면별 안전 영역·가장자리와 동적 배치 | [UILayout.cs](../Assets/02_Scripts/UI/UILayout.cs) · [CanvasEdgeAnchor.cs](../Assets/02_Scripts/UI/CanvasEdgeAnchor.cs) | `Viewport`, `TryUpdate`, `SetAnchors`, `SetFrame`, `FitBottom`, `SetEdge`, `Apply` |
| [재화 아이콘과 수량, 공용 말풍선](../Assets/06_Markdown/00_Guide/PREFAB_STRUCTURE.md#6-공용-재화-말풍선) | [UIResourceTooltip.cs](../Assets/02_Scripts/UI/UIResourceTooltip.cs) · [말풍선](../Assets/Resources/Prefab/UI/Module/UIResourceTooltip.prefab) · [UIResourceAmount.cs](../Assets/02_Scripts/UI/UIResourceAmount.cs) · [수량 프리팹](../Assets/Resources/Prefab/UI/Module/UIResourceAmount.prefab) · [재화 연결](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) · [보상 배치](../Assets/02_Scripts/Lobby/LobbyNavigation.IdleReward.cs) | `BindResource`, `ArrangeRewards`, `Bind`, `SetBalance`, `SetReward`, `SetInlineReward`, `ShowDescription`, `Show`, `ShowText`, `Bounds`, `Measure`, `Place`, `LateUpdate`, `Hide`, `HideWithin` |
| 공용 버튼 입력·기본 패널·선택 탭·상태 배지 | [공용 패널](../Assets/Resources/Prefab/UI/Backplate.prefab) · [UIButton.cs](../Assets/02_Scripts/UI/UIButton.cs) | `UIButton.OnPointerDown`, `OnPointerUp`, `OnPointerExit`, `OnPointerEnter`, `OnClickEvent`, `LagoonUI.PrepareSurface`, `LagoonUI.SetTab`, `LagoonUI.SetDismiss`, `LagoonUI.Surface`, `LagoonUI.Backplate` |
| 씬·프리팹 필수 참조 검사 | [UIPrefabValidation.cs](../Assets/02_Scripts/UI/UIPrefabValidation.cs) | `Run`, `CheckFieldSkins`, `CheckPuzzleSkins`, `CheckButtons`, `CheckDetailStars`, `CheckInventoryTabs`, `CheckTreatmentNavigation`, `CheckInventoryActions`, `CheckResourceBalance`, `CheckResourceTooltip` · Tools → UI → 씬과 프리팹 참조 검사 |
| [리그 탭](LEAGUE.md#로컬-테스트-규칙)·[골든 리그 화면](ART-STYLE.md#화면별-ui-기준)·시즌 정산·배치 | [LeaguePage.cs](../Assets/02_Scripts/Lobby/LeaguePage.cs) · [탭 프리팹](../Assets/Resources/Prefab/UI/Lobby/PendingPage.prefab) | `Awake`, `Navigate`, `Current`, `ShowUnplaced`, `SetPopupScale`, `FitPopup`, `CanReceiveDiamonds`, `RefreshEntry`, `LeagueBadge.SetPoints`, `LeagueBadge.Progress`, `RewardTable`, `History`, `Settlement`, `Collect`, `Placement`, `BindArt` |
| 로비 하단 탭·페이지 배색·공통 상단 자산 바 | [로비 프리팹](../Assets/Resources/Prefab/UI/Lobby/LobbyNavigation.prefab) · [LobbyNavigation.cs](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) | `OnClickTab`, `ShowSelectedTab`, `UpdateMotionIndicator`, `BindArtwork`, `BindAtlas`, `LayoutResourceBar`, `RefreshResources`, `RefreshLives` |
| 튜토리얼 안내·조작 시범·시계·피벗·점수, 내 전장·상대 퍼즐 | [PopupTutorial.cs](../Assets/02_Scripts/UI/Popup/PopupTutorial.cs) · [전용 팝업](../Assets/Resources/Prefab/UI/Popup/PopupTutorial.prefab) · [시범](../Assets/02_Scripts/Battle/TutorialDemoView.cs) · [경기 정보 줄](../Assets/Resources/Prefab/UI/BattleHud.prefab) · [그래픽 연결](../Assets/02_Scripts/Battle/BattleHudView.cs) · [BattleHudLayout.cs](../Assets/02_Scripts/Battle/BattleHudLayout.cs) · [PuzzleGameController.cs](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) · [BattleSummonFieldView.cs](../Assets/02_Scripts/Battle/BattleSummonFieldView.cs) | `TutorialDemoView.Show`, `Tick`, `Fit`, `Hide`, `RefreshLayout`, `BattleHudView.Bind`, `RefreshSurfaceDensity`, `SetTime`, `PlayScorePulse`, `RefreshEffects`, `BuildHudSurfaces`, `FitField`, `BindRaiders`, `AnimateRaiders`, `ShowRoundResult` |
| [인벤토리](LOBBY-TABS.md#인벤토리)의 스킨 및 [옵션](../Assets/Resources/Prefab/UI/Lobby/OptionsPage.prefab) | [InventorySkins.cs](../Assets/02_Scripts/Lobby/InventorySkins.cs) · [SkinCatalog.cs](../Assets/02_Scripts/PuzzleCore/Module/SkinCatalog.cs) · [AccountOptions.cs](../Assets/02_Scripts/Lobby/AccountOptions.cs) · [AudioOptions.cs](../Assets/02_Scripts/Lobby/AudioOptions.cs) | `ChooseCategory`, `PreviewSkin`, `Quote`, `ApplySkin`, `BuySkin`, `OpenAccount`, `FirstChoice`, `SecondChoice`, `CloseAccount`, `ToggleAudio`, `ChangeVolume` |
| 일시정지의 보유 스킨 조합 미리보기 | [PuzzleSkinPicker.cs](../Assets/02_Scripts/UI/PuzzleSkinPicker.cs) · [공용 프리팹](../Assets/Resources/Prefab/UI/PuzzleSkinPicker.prefab) | `SetShape`, `OnEnable`, `CycleSkin`, `Refresh`, `LoadExample` (타일 공유, 실패 시 다시 열면 재요청) |
| [일시정지와 도움말](INGAME-BATTLE.md#일시정지와-도움말) | [PopupPause.cs](../Assets/02_Scripts/UI/Popup/PopupPause.cs) · [프리팹](../Assets/Resources/Prefab/UI/Popup/PopupPause.prefab) · [패널·강조선](../Assets/02_Scripts/UI/Popup/PausePanelGraphic.cs) · [PuzzleGameController.cs](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) | `PopupPause.Initialize`, `PuzzleGameController.TryPause`, `Bind`, `BindExamples`, `BindTopics`, `ContainsTrigger`, `OpenPause`, `OpenFromMenu`, `ReturnToMenu`, `OpenGuide`, `CloseGuide`, `ShowPage`, `PreviousPage`, `NextPage`, `OpenDetails`, `CloseDetails`, `OpenSkins`, `CloseSkins`, `Resume`, `AskLeave`, `CancelLeave`, `Leave`, `PausePanelGraphic.OnPopulateMesh` |
| 배틀 매칭·상대 프로필·결과 막대 | [PopupBattle.cs](../Assets/02_Scripts/UI/Popup/PopupBattle.cs) · [매칭 팝업](../Assets/Resources/Prefab/UI/Popup/PopupBattle.prefab) · [결과 프리팹](../Assets/Resources/Prefab/UI/Popup/BattleResult.prefab) · [BattleResultView.cs](../Assets/02_Scripts/UI/Popup/BattleResultView.cs) · [BattleScoreBars.cs](../Assets/02_Scripts/UI/Popup/BattleScoreBars.cs) · [BattleVictoryBurst.cs](../Assets/02_Scripts/UI/Popup/BattleVictoryBurst.cs) | `PopupBattle.Present`, `PlayMatch`, `Awake`, `InitializeView`, `MatchTitle`, `Highlight`, `Reveal`, `ShowFailure`, `OnClickClose`, `BattleProfileView.Show`, `BattleResultView.Initialize`, `BindProfiles`, `BattleResultView.Show`, `Animate`, `BattleResultView.Reveal`, `ShowSettlement`, `CountGold`, `AnimateCoins`, `ShowLeague`, `BattleScoreBars.SetValues`, `BattleVictoryBurst.Play`, `OnPopulateMesh` |
| 스테이지 준비·슬롯 연출·게임 진입 | [PopupReady.cs](../Assets/02_Scripts/UI/Popup/PopupReady.cs) | `OnClickStart`, `SpinAndStart`, `OnClickClose` |
| 로비 참여하기·배치 방패·대전 진입 | [메인 조작부](../Assets/02_Scripts/Lobby/LobbyMainControls.cs) · [LobbyMain.cs](../Assets/02_Scripts/Lobby/LobbyMain.cs) · [LobbyNavigation.cs](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) · [PopupBattle.cs](../Assets/02_Scripts/UI/Popup/PopupBattle.cs) · [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) | `LobbyMainControls.Bind`, `FieldScale`, `StartStage`, `RefreshLeagueTime`, `PreloadArt`, `PrepareMatchOnce`, `PrepareMatch`, `JoinPending`, `CanOpenMatch`, `CanStartPresentation`, `OnClickPlay`, `MatchResponse`, `PresentMatch`, `EnterBattle`, `PrepareBattle`, `TryAttachPlayerDefense`, `TryRestoreBattleSpec` |
| 전장 크기 설정·상하좌우 이동·확대·축소·설정에 따른 출현·도착 구역·첫 공격 유닛의 공격 셀 안내·배치·이동 시 봉쇄 확인·등불유령의 길 안내와 타격·정령 트랩의 발판과 연쇄 번개·셀 배치·저장 이전·스테이지 방어 | [LobbyDefenseBoard.cs](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [전장](../Assets/Resources/Prefab/UI/Lobby/DefenseWorld.prefab) · [전장 캐릭터 연출](../Assets/02_Scripts/Lobby/LobbyDefenseView.Combat.cs) · [유닛](../Assets/02_Scripts/Lobby/LobbyUnitRig.cs) · [적](../Assets/02_Scripts/Lobby/LobbyRaiderView.cs) · [재충전](../Assets/02_Scripts/Lobby/RechargeView.cs) · [정령 표시](../Assets/02_Scripts/Lobby/LobbyDefenseView.Traps.cs) · [트랩 연출](../Assets/02_Scripts/Battle/BattleHitGraphic.cs) · [바닥 트랩](LOBBY-TRAPS.md) · [전장 이동·확대·축소](../Assets/02_Scripts/Lobby/LobbyDefenseView.Placement.cs) · [전장 스킨과 교체](../Assets/02_Scripts/Lobby/LobbyFieldSkin.cs) · [전장 배경](../Assets/02_Scripts/Lobby/LobbyMeadowImage.cs) · [ServerProgress.cs](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) | `ServerProgress.TryOpenDefense`, `ServerProgress.Defense`, `LobbyDefenseView.Initialize`, `LobbyUnitRig.Load`, `LobbyRaiderView`, `RechargeView`, `PreloadField`, `BindFieldArt`, `LobbyFieldSkin.Preload`, `LobbyFieldSkin.Change`, `ApplyFieldSkin`, `LobbyMeadowImage.SetSkin`, `FitBattlefield`, `FitLobbyField`, `CameraState`, `EntryScale`, `GetLobbyVerticalLimits`, `LimitScale`, `DrawRoute`, `SetBoardFrame`, `BindBattle`, `FitBattle`, `RefreshBattle`, `LobbyRaiderView.Initialize`, `FitHealthSurface`, `SetHealth`, `LobbyRaiderView.SetAppearance`, `Face`, `WalkingDirection`, `Move`, `PrepareRows`, `FitOverview`, `SetCamera`, `OnDrag`, `OnScroll`, `ZoomAt`, `LobbyMeadowImage.Layout`, `LobbyMeadowImage.SetField`, `LobbyMeadowImage.DrawSurround`, `LobbyMeadowImage.DrawForest`, `LobbyMeadowImage.OnPopulateMesh`, `PointerCell`, `IsSpawnCell`, `IsExitCell`, `GetSpawnCell`, `GetSpawnCoverage`, `DrawSpawnCells`, `PreviewCutsRoute`, `ResolveSiegePlacement`, `PreviewCard`, `GetPlacementHint`, `TraceApproaches`, `TrapPower`, `TrapDamage`, `TriggerTrap`, `TrapTint`, `BindSpiritArt`, `BindLightning`, `WalkDuration`, `RefreshSpirits`, `AnimateSpirits`, `AnimateLightning`, `BattleHitGraphic.ShowArc`, `AnimateTraps`, `BattleHitGraphic.ShowTrap`, `BattleHitGraphic.ShowBubble`, `TakeFlash`, `AnimateShot`, `AnimateUnits`, `AnimateIdlePenguins`, `AnimateCombat`, `TryRestoreLayout`, `BeginPlacement`, `PlaceCard`, `MoveUnit`, `StartNextAttempt`, `ShowGhosts`, `ShowUnit`, `GetAttackPose`, `RecordContact`, `CaptureDefense`, `NotifyHealthChanged`, `CombatChanged`, `HealthVersion`, `DeployedVersion`, `Chill`, `TargetId`, `CompletedWaves` |
| 방치형 보상 팝업, 보상 상태가 바뀔 때만 수량과 진행 상황 갱신 | [ReturnReward.cs](../Assets/02_Scripts/PuzzleCore/Module/ReturnReward.cs) · [LobbyDefenseBoard.cs](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [LobbyNavigation.cs](../Assets/02_Scripts/Lobby/LobbyNavigation.cs) · [방치형 보상 아이콘과 수령 팝업](../Assets/02_Scripts/Lobby/LobbyNavigation.IdleReward.cs) · [승인 응답](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) · [서버 계산](../../Server/ProgressActions.cs) | `IdleBalance`, `PreviewIdle`, `ClaimIdle`, `IdlePreview`, `PrepareIdleArtwork`, `DisplayIdleRewards`, `SetIdleClaimAvailable`, `CreatePointSprites`, `BindPointIcon`, `Credit`, `CreditCardPoint`, `OpenIdleReward`, `RefreshIdleReward`, `ClaimIdleReward` |
| 웨이브 첫 사격 전 표적 초기화·스테이지 제한 시간·돌파 실패·최초 보상과 재도전 표시 | [메인 조작부](../Assets/02_Scripts/Lobby/LobbyMainControls.cs) · [LobbyDefenseBoard.cs](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) · [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [LobbyStageRules.cs](../Assets/02_Scripts/Manager/LobbyStageRules.cs) | `SpawnMonster`, `SupportPirates`, `PirateStep`, `IsBoss`, `GetStage`, `StageResult`, `AttackCount`, `TickIdleCombat`, `ResetIdleCombat`, `AdvanceMonsters`, `AwaitingSpawnAttack`, `AttackWithCards`, `ResetRoundSkills`, `ResolveWave`, `FinishAttempt`, `RestoreLegacyAttempt`, `RefreshStageControls` |
| 로비 상단 바·준비 팝업 라이프 잔량·초과분과 충전 시간 | [PlayerLives.cs](../Assets/02_Scripts/Lobby/PlayerLives.cs) · [ServerProgress.cs](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) | `ServerProgress.RemainingLives`, `PlayerLives.Remaining` |
| Shared 공용 팝업 등록 | [SharedPopupController.cs](../Assets/02_Scripts/Manager/SharedPopupController.cs) | `ControllerName` |
| 로비 팝업 등록·로비 직접 실행 시 매니저 대기 | [LobbyPopupController.cs](../Assets/02_Scripts/Lobby/LobbyPopupController.cs) | `ControllerName`, `RegisterWhenReady` |
| 게임 팝업 등록 | [GamePopupController.cs](../Assets/02_Scripts/PuzzleCore/Controller/GamePopupController.cs) | `ControllerName` |
| 로비 탭 컴포넌트 (TabBase 상속) | [LobbyTabController.cs](../Assets/02_Scripts/Lobby/LobbyTabController.cs) | `LobbyTabController` |
| 대전 전용 피벗 게이지·발동 강조 | [PivotGaugeView.cs](../Assets/02_Scripts/Battle/Pivot/PivotGaugeView.cs) | `PivotGaugeView`, `Refresh`, `PlayActivationPulse`, `Dispose` |

내 퍼즐판 바로 위에 시계와 남은 시간, 피벗, 점수를 한 줄로 모은다. 시간과 점수는 글꼴 본래 굵기를 유지하고 숫자 사이를 띄운다. 점수는 확대할 때도 금색 테두리 안에 여백을 둔다. 피벗은 글자 없이 별과 막대만 두며 충전 중에는 민트색, 발동 중에는 금색 막대의 길이로 잔량을 나타낸다. 피벗 발동 중에는 보드 테두리(링크는 육각 셀 외곽선), 두 게이지와 점수의 금빛이 같은 박자로 밝아졌다 옅어진다. 피벗이 끝나면 기본 색으로 돌아간다.
상대 기록의 선택·호환 조건과 재생 실패 시 판정은 [인게임 사양서](INGAME-BATTLE.md#현재-승패와-기록)를 따른다. 로컬 서버가 연습 상대를 보내면 상대 이름에 CPU를 표시한다. 양쪽은 같은 맵을 쓰고 내 보드는 새 시드로, 상대는 기록된 시드로 시작한다. 양쪽에 확정된 배치가 봉쇄 상태여도 바로 진입한다. 배틀에서는 작은 상대 퍼즐 바로 아래에 점수 또는 재생 오류만 한 줄로 표시한다.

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
    → AssetManager.LoadGameObjectFromResourcesAsync → Prefab/UI/Popup/ItemDetail
      → 인스턴스 생성 → 루트의 PopupBase 확인 (누락 시 생성 실패)
        → _domainStack에 추가
          → PopupBase.Open()
            → 딤 페이드인 + PopupMotion.Expand (72% → 100%, 기본 0.3초)
              → OnOpened 이벤트
```

```
PopupHandler.ClosePopup() 또는 DomainManager.Close(name)
  → PopupBase.Close()
    → 본문 축소 (100% → 0%) + 딤 페이드아웃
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
| `_animationDuration` | 기본 0.3초. 모션을 끄면 즉시 전환한다. |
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
| `_unityButton` / `_buttonImage` | 같은 오브젝트의 Button / 입력을 받는 Image |
| `_callbackName` / `_callbackValue` | 호출할 메서드 이름 / 선택적 문자열 인자 |

버튼을 누르면 입력 영역을 유지하면서 즉시 90%로 줄어든다. 손을 떼거나 포인터가 벗어나면 게임 시간과 무관하게 0.12초 동안 원래 크기로 돌아온다. 밖에서 떼면 취소하고, 화면이 닫히면 즉시 복원한다. 일시정지 버튼의 원래 경계 안에서 시작한 드래그는 퍼즐에 전달하지 않는다. 클릭이 성립하면 `Button.onClick` → `UIButton.OnClickEvent()` → `_root.SendMessage(_callbackName, _callbackValue?)` 순으로 바로 실행한다.

## 씬별 컨트롤러

| 컨트롤러 | ControllerName | 위치 |
|----------|---------------|------|
| SharedPopupController | `"Shared"` | SharedScene (공용 팝업: 네트워크 에러 등) |
| LobbyPopupController | `"Lobby"` | LobbyScene |
| GamePopupController | `"Game"` | GameScene |
| LobbyTabController | — | Lobby 폴더 (TabBase 상속) |

## 팝업 추가 방법 (체크리스트)
1. 직접 켜는 팝업은 `PopupMotion.Open`에 배경 루트와 본문을 전달한다. 리그처럼 진행 시간을 직접 관리하면 `PopupMotion.Scale`을 안전 영역 배율에 곱한다.
2. 스택에 쌓는 팝업은 `Assets/Resources/Prefab/UI/Popup/`에 프리팹을 만들고 같은 객체에 PopupBase와 PopupHandler 서브클래스를 붙인다. 핸들러의 `_popup`과 PopupBase의 `_dimBackground`, `_contentPanel`을 연결한다.
3. UIButton의 `_root`와 `_callbackName`에 핸들러와 메서드명을 지정한다. `DomainManager.Instance.OpenPopup("팝업이름")`으로 연다.

## 탭 추가 방법 (체크리스트)

1. TabController의 `_tabRoot` 아래 객체에 TabBase 서브클래스를 붙이고 `TabName`을 지정하거나 객체 이름을 사용한다.
2. 필요하면 `ActivateAnimation()`과 `DeactivateAnimation()`을 오버라이드하고 `DomainManager.Instance.OpenTab("탭이름")`으로 연다.

## 준비 팝업의 플레이 진입
릴의 세 칸 구성과 생성 프롬프트는 [슬롯 스타일](ART-STYLE.md#준비-팝업-슬롯)에, 배경 이미지와 글자색은 [준비 팝업 패널](ART-STYLE.md#준비-팝업-패널)에 정리했다.

- 분해·강화·합성은 서버 저장 중에 미리보기와 이전 잔액을 유지하고, 승인되면 결과를 연다. 거절되면 공용 로비 복구 절차를 따른다. 모션을 끈 인벤토리 슬롯은 정지 초상을 사용한다. 로비 탭은 [로비 탭 사양서](LOBBY-TABS.md)를, 프로필·재화·배치 조작은 [로비 사양서](LOBBY-DEFENSE.md)를, 인벤토리·배치 목록·상세 화면의 카드 정보는 [카드 사양서](LOBBY-CARDS.md#화면에-표시할-정보)를 따른다. [회복약과 고유 특성](LOBBY-TABS.md#인벤토리)은 카드 상세에 연결하며 [서버 승인](../Assets/02_Scripts/Manager/UserData/ServerProgress.cs) 후 `ServerProgress.ApplyReceipt`가 전투 세션에 카드 체력을 반영하고 `NotifyHealthChanged`로 화면에 알린다. [로비 씬](../Assets/01_Scenes/LobbyScene.unity)의 MainTab과 [LobbyNavigation](../Assets/Resources/Prefab/UI/Lobby/LobbyNavigation.prefab)에서 편집한다. [LobbyMain](../Assets/02_Scripts/Lobby/LobbyMain.cs)이 준비 후 원화와 문구를 적용한다. `BindAtlas`가 로비 탭과 제목에 [공용 아이콘](../Assets/Resources/Texture/UI/Lobby/CreamIcons.png)을 연결한다. `PrepareSurface`는 원화가 연결된 패널을 유지하고 `SetTab`은 상점·인벤토리에서 선택한 탭의 받침과 글자 색을 바꾼다. 클릭은 프리팹에 저장하고 검색과 스크롤은 `Bind`에서 연결한다. [카드 상세](../Assets/Resources/Prefab/UI/Lobby/CardDetail.prefab)의 별은 네 칸에 따로 연결한다. 아이템 탭과 카드 상세에서 `RefreshResources`가 황금 모래를 갱신한다. 일반 모래는 상세의 `BindDetailState`와 성장 창에서만 표시한다. `RefreshPotions`가 아이템 2열과 체력바 팝업을 갱신한다. 특성은 돋보기 화면에 직접 표시한다. 합성 계승 조합은 `ShowFusionPreview`에서 한 번 계산하고 전투 저장 대기 중에는 `RefreshCardAvailability`에서 확정 입력을 잠근다. 두 화면은 설명만 표시하는 말풍선을 공유한다. `LayoutResourceBar`가 정한 영역 안에서 상세는 `_detailSandTipArea`로 명판을 피한다. `SelectInventoryPanel`은 말풍선을 닫고 카드 검색·정렬 상태를 유지한 채 카드·아이템·스킨 중 한 화면을 표시한다. [인벤토리 페이지](../Assets/Resources/Prefab/UI/Lobby/InventoryPage.prefab)는 [태그 칩](../Assets/Resources/Prefab/UI/Lobby/TagChip.prefab)과 별도로 [정렬 메뉴](LOBBY-TABS.md#인벤토리)를 둔다. `InventorySortMenu.Bind`의 기준별 문구·아이콘 영역·비교 키 목록에 항목을 추가하면 스크롤 범위가 늘어난다. `BindRows`는 보이는 [정렬 행](../Assets/Resources/Prefab/UI/Lobby/InventorySortRow.prefab)과 경계에 걸친 한 행만 재사용한다. `FilterOwnedCards`는 표시 목록만 정렬하며 스크롤 중에는 순서를 재계산하지 않는다. [배치 카드](../Assets/Resources/Prefab/UI/Lobby/PlacementCard.prefab)는 [인벤토리 카드](../Assets/Resources/Prefab/UI/Lobby/InventoryCard.prefab)의 Variant이며 목록마다 보이는 슬롯을 재사용한다.
- `RefreshLobbyData`는 서버 승인과 전투 변경 알림을 모아 `RefreshResources`에서 골드·모래·회복약을 갱신한다. 라이프 충전 중에만 `CountLives`가 초마다 표시를 갱신한다. `RefreshProfile`은 [계정 확인](GAME-FLOW.md#서버-계정-확인) 뒤 최초 표시와 `ProfileChanged` 알림에서 닉네임·리그 등급과 무료·유료 다이아 합계를 표시한다. 로비를 닫을 때 구독을 해제한다. `RefreshLives`는 `PlayerLives`가 서버 시각과 완충 시각, 초과 보유량으로 계산한 잔량과 남은 시간을 각각 바뀔 때만 갱신한다. [상단 바](../Assets/Resources/Prefab/UI/Lobby/ResourceBar.prefab)의 `LifeTimerBadge` 표시 상태가 바뀔 때만 `LifeAmount`의 세로 앵커를 골드 잔량 기준으로 조정한다.
- `LobbyMain.OnClickPlay`는 개인 연습에 `PopupTutorial`, 대전에 `PopupBattle`을 한 번만 연다. 연습은 `OnClickStart`가 시작 입력 한 번만 받아 입장을 요청한다. `OnClickClose`로 취소할 수 있고, 만료된 경우 닫고 다시 참여하라고 안내한다. `PresentMatch`는 화면에 표시할 정보와 검증·입장 요청을 전달한다. `EnterBattle`에서 제안의 계정과 유효 기간을 다시 확인한다. 로비에서 [현재 단계](LEAGUE.md#튜토리얼과-배치전)의 다음 판을 미리 요청하고 검증한다. 유효한 제안은 취소해도 보관한다. 방어 저장 중에는 `JoinAfterSave` 또는 진행 중인 선조회가 참여 요청 하나만 유지한다. 완료 후 입장 조건을 다시 확인하고 탭 이동·앱 비활성화 시 취소한다. 조회 실패 시 다음 참여에서 다시 요청한다. 튜토리얼은 라이프 잔량과 관계없이 무료 입장 문구와 모드·조작법을 공개하고 양쪽 프로필, VS, 방어선 복사와 상대 미리보기를 생략한다. 대전만 빈 매칭 목록을 오류로 처리한다. 호환 상대가 있으면 모드 순환 후 양쪽 프로필과 확정 모드를 표시하고, 상대를 복원하지 못하면 입장을 중단한다. 팝업이 끝나고 계정을 확인한 뒤 씬 이동 직전에 방어선을 복사한다. 닫으면 입장을 취소한다. [배치 방패](../Assets/Resources/Prefab/UI/Lobby/PlacementButton.prefab)는 화면 오른쪽에 맞추고 [스테이지 정보](../Assets/Resources/Prefab/UI/Lobby/StageHeader.prefab)는 전장 캔버스에 연결한다. 스테이지에서 `PopupReady`를 열면 `RefreshLives`가 START 활성 여부를 갱신하고 `SpinAndStart`가 모드를 추첨한다. [첫 판과 대전 진입](INGAME-BATTLE.md#한-판의-진행)
- `GameScene`은 [전장](../Assets/Resources/Prefab/UI/BattleField.prefab), [상대 퍼즐](../Assets/Resources/Prefab/UI/BattleReplay.prefab), 점수와 대결 결과창을 참조한다. 결과창은 매칭 프로필과 승자 표시, 좌우 점수 막대, 리그 반영 여부, 완주 보상과 무료 재도전·복귀 버튼을 묶는다. 전장에는 로비의 `DefenseWorld`를 중첩해 [선택한 스킨](LOBBY-DEFENSE.md#전장-배경-스킨)을 적용하고 배틀 전용 무리 수와 상대 미리보기를 표시한다. `로비로` 버튼은 `LobbyScene`을 연다. [대전 HUD와 결과 표시](INGAME-VIEW-AND-BATTLE.md#스테이지와-60초-대전)
