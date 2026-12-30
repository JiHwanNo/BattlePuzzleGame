# PuzleBattleGame 인게임 퍼즐 참고 문서

배틀의 진행과 승패는 [인게임 사양서](INGAME-BATTLE.md), 규칙·좌표·입력 기록과 서버 저장은 [데이터 문서](DATA.md)를 참고한다.

## 콘텐츠와 C# 매핑

[전체 작업 지도](MAP.md) · [문서 목록](README.md)

파일 링크는 이 문서 기준 상대 경로이며, 마지막 열의 이름을 파일 안에서 검색하면 구현 위치를 찾을 수 있습니다.

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| 매 판 시드 생성, 입력·게임 루프·HUD·결과와 대전 완주 기록 | [PuzzleGameController.cs](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) | `Start`, `PrepareRound`, `WaitForRoundStart`, `TryPause`, `SetBoardsPaused`, `HasReleasedPointer`, `ResumePlay`, `CanDismissLoadingScreen`, `Update`, `UpdatePointer`, `SelectBlock`, `EndPointer`, `FixedUpdate`, `ConfirmRoundResult`, `SaveReplay`, `ShowBattleResult`, `BuildHudSurfaces`, `UpdatePlayHint`, `UpdateScoreUI`, `UpdateTimerUI`, `ShowRoundResult`, `HandleResultRetry`, `OnClickRetry`, `OnClickLobby`, `ReturnToLobby` |
| 보드 공통 계약 | [IPuzzleBoard.cs](../Assets/02_Scripts/PuzzleCore/Module/Board/IPuzzleBoard.cs) | `IPuzzleBoard`, `SwapActions`, `BoardViewAction.SwapSorted`, `BoardViewAction.FetchSorted`, `score`, `expanded`, `spawnIndex` |
| 초기 보충·생성기별 출발점과 순번·연쇄별 득점·피벗·기록 호환·마지막 틱·연쇄 복구 회귀 검사 | [BoardRegression.cs](../Tests/PuzzleCore/BoardRegression.cs) | 저장소 루트에서 .NET 10으로 `dotnet run --project Client/Tests/PuzzleCore` 실행 |
| 3매치 스왑·매칭·동시 파괴 연출 순서·낙하·셔플 | [ThreeMatchPuzzleBoard.cs](../Assets/02_Scripts/PuzzleCore/Module/Board/ThreeMatchPuzzleBoard.cs) | `ProcessSwapInput`, `FindMatches`, `HasPossibleMoves`, `TryFindSwap`, `WouldMatch`, `ProcessMatching`, `AddView`, `ProcessFallingAndFilling`, `FillFromGenerator`, `CheckAndShuffleIfNoMoves`, `HasUnresolvableCascade`, `MatchTargetsExpanding` |
| 드래그 링크 성립 기준·연결·해제·낙하·매칭 대상 확장 | [LinkPuzzleBoard.cs](../Assets/02_Scripts/PuzzleCore/Module/Board/LinkPuzzleBoard.cs) | `MinimumLinkLength`, `Input`, `InputEnd`(큐 등록), `FixedUpdate`, `UpdateState`, `ProcessFallingAndFilling`, `FillFromGenerator`, `HasEmptyCell`, `EnsurePlayableLink`, `TryFindLink`, `MatchTargetsExpanding` |
| 탭 매치 연결 블럭 탐색·파괴 | [TapMatchPuzzleBoard.cs](../Assets/02_Scripts/PuzzleCore/Module/Board/TapMatchPuzzleBoard.cs) | `Input`, `InputEnd`(큐 등록), `FixedUpdate`, `UpdateState`, `GetConnectedBlocks`, `TryFindTap`, `FillFromGenerator`, `CheckAndShuffleIfNoMoves`, `MatchTargetsExpanding` |
| 블럭 상태·입력 플래그·기믹 발화 | [Block.cs](../Assets/02_Scripts/PuzzleCore/Module/Block/Block.cs) | `Block`, `ParseInputType`, `GetInputType`, `HasGimmicks`, `FireDestroyed` |
| 블럭 생성·기믹 부착 | [PuzzleBlockFactory.cs](../Assets/02_Scripts/PuzzleCore/Module/Block/PuzzleBlockFactory.cs) | `PuzzleBlockFactory.Create` |
| 기믹 계약·호스트·기본 클래스 | [IGimmick.cs](../Assets/02_Scripts/PuzzleCore/Module/Gimmick/IGimmick.cs) | `IGimmick`, `IGimmickHost`, `GimmickBase` |
| 폭탄 범위·연쇄 파괴 | [BombGimmick.cs](../Assets/02_Scripts/PuzzleCore/Module/Gimmick/BombGimmick.cs) | `Radius`, `OnDestroyed` |
| 기믹 종류별 생성 | [GimmickFactory.cs](../Assets/02_Scripts/PuzzleCore/Module/Gimmick/GimmickFactory.cs) | `Create` |
| 공통 파괴·목표 갱신·뷰 액션 등록 | [GimmickUtil.cs](../Assets/02_Scripts/PuzzleCore/Module/Gimmick/GimmickUtil.cs) | `DestroyBlock` |
| 셀 상태와 블럭 보관 | [PuzzleCell.cs](../Assets/02_Scripts/PuzzleCore/Module/PuzzleCell.cs) | `PuzzleCell` |
| 바닥 패널 기본 타입 | [PuzzlePanel.cs](../Assets/02_Scripts/PuzzleCore/Module/PuzzlePanel.cs) | `PuzzlePanel`, `NormalPanel` |
| 점수·콤보·피버·시간 제한·목표 판정·누적 파괴/조작 성공 수 | [ObjectiveManager.cs](../Assets/02_Scripts/PuzzleCore/Module/ObjectiveManager.cs) | `IsResolvingOpening`, `OnMatchEvent`, `OnBlockDestroyed`, `BlockScore`, `UpdateTimer`, `ShouldFinish`, `TryFinishWithoutMoves`, `HasNoMoves`, `IsAllObjectivesCleared`, `GetCollectedCount`, `TotalDestroyedBlocks`, `TotalPlayerMatches`, `IsValidTimeLimit`, `GetTimeLimitFrames`, `RemainingSeconds` |
| 내 보드 젤리 팝과 득점·콤보·피버·피벗 | [JellyPopView.cs](../Assets/02_Scripts/Battle/JellyPopView.cs) · [JellyPopView.Mesh.cs](../Assets/02_Scripts/Battle/JellyPopView.Mesh.cs) · [PuzzleBoardView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs) · [프리팹](../Assets/Resources/Prefab/UI/JellyPop.prefab) | `Bind`, `Pop`, `EndGroup`, `Tick`, `BuildPivotOutline`, `DrawHexBorder`, `HexStrip`, `PauseSound`, `OnPopulateMesh` |
| 블록과 보드 스킨 | [PuzzleSkins.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleSkins.cs) · [목록](../Assets/04_Resources/PuzzleSkins.asset) · [재질 셰이더](../Assets/02_Scripts/PuzzleCore/View/PuzzleFinish.shader) | `Selected`, `Select`, `Style` |
| 보드 배치·좌표 변환·뷰 액션 순서·링크 성립 표시·파괴 파편·폭탄 충격파 | [PuzzleBoardView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs) | `DrawBoard`, `GetBlockLayer`, `AddBlockMask`, `ClearBlockMasks`, `RefreshSkins`, `SetPresentationPaused`, `FreezePresentation`, `MarkStateChanged`, `WaitForBoardArt`, `PreparationError`, `Shape`, `GetLocalPos`, `ExecuteBatchMovement`, `UpdateLineRenderer`, `CacheLinkPathIfChanged`, `AnimateLinkTip`, `PlayLinkRing`, `PlayMatchFragments`, `PlayBombWaves` |
| 블럭 스프라이트·3매치 파괴 전 원색 유지·클릭/이동/낙하/파괴 연출 | [PuzzleBlockView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBlockView.cs) | `UpdateVisual`, `CompleteMovement`, `MarkChanged`, `UpdateStateVisual`, `PlayMovement`, `OnMovementCompleted`, `OnDestroyCompleted`, `PlayDestroyAnimation` |
| 사각·육각 보드 타일과 셀 상태 표시 | [PuzzleCellView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleCellView.cs) | `Initialize`, `UpdateVisual` |
| 입력 충돌체와 블럭 뷰 연결 | [PuzzleBlockCollider.cs](../Assets/02_Scripts/PuzzleCore/PuzzleBlockCollider.cs) · [PuzzleBlockView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBlockView.cs) | `PuzzleBlockCollider`, `BlockView`, `PuzzleBlockView.PlayClickAnimation` |
| 입력 충돌체 없이 배경 타일 표시 | [PuzzleCellView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleCellView.cs) · [셀 프리팹](../Assets/Resources/Prefab/Puzzle/CellPrefab.prefab) | `PuzzleCellView.Initialize`, `UpdateVisual` |
| 리플레이 입력 재생과 전장 맨 앞의 컬러 상대 퍼즐 | [ReplayRunner.cs](../Assets/02_Scripts/PuzzleCore/Module/ReplayRunner.cs) · [상대 퍼즐](../Assets/Resources/Prefab/UI/BattleReplay.prefab) · [ReplayController.cs](../Assets/02_Scripts/PuzzleCore/Controller/ReplayController.cs) · [BattleReplayPreview.cs](../Assets/02_Scripts/Battle/BattleReplayPreview.cs) | `ReplayRunner.BuildSpec`, `TryCreate`, `Advance`, `Initialize`, `OnFrameAdvanced`, `FreezeRoundPreview`, `Freeze`, `HideRoundPreview`, `HasValidResult`, `AttachBattlePreview`, `AlignToTopRight`, `UpdateStatusPosition`, `ShowBoard`, `Attach` |
| 시드 기반 난수 | [PuzzleRandom.cs](../Assets/02_Scripts/PuzzleCore/Module/PuzzleRandom.cs) | `Next`, `NextDouble`, `SetSeed`, `CurrentVersion` |
| 대전 피벗 충전·활성·연속 매칭 회복과 소비 감속 | [PivotMode.cs](../Assets/02_Scripts/Battle/Pivot/PivotMode.cs) | `AdvanceTick`, `Stop`, `GaugeUnits`, `GaugePoints`, `GaugePercent`, `GaugeRatio`, `IsActive`, `ComboCount`, `CurrentDrainPercent` |
| 피벗 발동 기준·소모 총점·콤보 회복 설정 | [PivotSettings.cs](../Assets/02_Scripts/Battle/Pivot/PivotSettings.cs) | `Capacity`, `DrainCapacity`, `ActiveCapacity`, `RefillPercentPerRapidCombo`, `RefillLimitPercentOfDrain`, `IsValid`, `CopyValidated`, `HasSameRules` |
| 보드 통계·모드별 효과와 독립 피벗 모듈 연결 | [BattlePivotSession.cs](../Assets/02_Scripts/Battle/Pivot/BattlePivotSession.cs) | `BattlePivotSession`, `AdvanceAfterBoardTick`, `FieldActive`, `Dispose` |
| 매칭·콤보·낙하 연쇄 소환, 55초 차단, 카드 피벗, 정찰병 이동·지속 봉쇄 피해와 출구 순환 | [BattleSimulation.cs](../Assets/02_Scripts/Battle/BattleSimulation.cs) · [BattleDefenseReplay.cs](../Assets/02_Scripts/Battle/BattleDefenseReplay.cs) · [BattleSummonField.cs](../Assets/02_Scripts/Battle/BattleSummonField.cs) · [ObjectiveManager.cs](../Assets/02_Scripts/PuzzleCore/Module/ObjectiveManager.cs) | `BattleSimulation.Advance`, `Verify`, `BattleSummonCounter.Take`, `BattleDefenseReplay.Advance`, `Run`, `BattleDefenseRules`, `WriteTo`, `ForReplay`, `FireShots`, `StrikeBlocker`, `BlockadePenalty.Damage`, `Contacts`, `HasHitSource`, `AdvanceGhosts`, `Ghosts`, `DestroyedUnits`, `UnitHealth`, `BuildRoute`, `BattleSummonField.Advance`, `Result`, `CellCounts`, `TotalPlayerMatches`, `TotalComboMatches`, `TotalCascadeMatches` |
| 정찰병 체력, [고유 특성](LOBBY-CARDS.md#특성-발동과-수치), 공격 셀 안의 표적 선택, [트랩 6종](LOBBY-TRAPS.md)의 발동·재충전과 처치, 종료 시 생존 감점과 승패 | [BattleSummonField.cs](../Assets/02_Scripts/Battle/BattleSummonField.cs) · [UnitTraits.cs](../Assets/02_Scripts/PuzzleCore/Module/UnitTraits.cs) · [BattleScore.cs](../Assets/02_Scripts/PuzzleCore/Module/BattleScore.cs) · [PuzzleGameController.cs](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) | `Monster`, `MoveMonsters`, `ITraitField`, `TraitShot`, `TraitState`, `TraitMarks`, `TraitRules.Enter`, `TraitRules.Support`, `TraitRules.Hit`, `FindTarget`, `FireShots`, `TrapRules.Select`, `TriggerTrap`, `TrapVersion`, `TrapClock`, `RechargeSecondsLeft`, `TrackHits`, `ApplyHit`, `TotalSpawned`, `DefeatedCount`, `SurvivorCount`, `BattleScore.FinalScore`, `BattleScore.CompareTo`, `ShowBattleResult` |
| 로비 미리보기와 배틀의 최단 경로·봉쇄 접근과 로비 봉쇄 시각 초기화 | [DefenseGridPath](../Assets/02_Scripts/Battle/BattleSummonField.cs) · [LobbyDefenseBoard.cs](../Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs) | `FillDistances`, `Next`, `StepTowardExit`, `RebuildRoute`, `BlockadeStartSecond` |
| 최상단 전장·배치·정찰병·등불유령의 걷기와 봉쇄 공격·투사체 | [전장](../Assets/Resources/Prefab/UI/BattleField.prefab) · [BattleSummonFieldView.cs](../Assets/02_Scripts/Battle/BattleSummonFieldView.cs) · [공용 전장](../Assets/Resources/Prefab/UI/Lobby/DefenseWorld.prefab) · [구형 경로 그래픽(현재 미사용)](../Assets/02_Scripts/Battle/BattleRouteGraphic.cs) · [로비 보드](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [공용 몬스터](../Assets/02_Scripts/Lobby/LobbyRaiderView.cs) · [정찰병](../Assets/02_Scripts/Battle/BattleRaiderView.cs) · [착탄](../Assets/02_Scripts/Battle/BattleHitGraphic.cs) · [로비 전투 연출](../Assets/02_Scripts/Lobby/LobbyDefenseView.Combat.cs) · [전장 배율](../Assets/02_Scripts/Lobby/LobbyDefenseView.Placement.cs) | `Initialize`, `FitField`, `BindBattle`, `FitBattle`, `FitOverview`, `RefreshBattle`, `CollectBattleCells`, `RefreshTrapTimers`, `RefreshUnitIcons`, `GetAttackPose`, `ShowBattleGhosts`, `RefreshGround`, `RegisterRaiderHit`, `AnimateRaiders`, `BattleRaiderView`, `BattleHitGraphic`, `RenderProjectile`, `BeginEffect`, `ShowBubble`, `DrawBubble` |
| 세 모드 피벗의 이웃 한 겹 추가 파괴 | [LinkPivotEffect.cs](../Assets/02_Scripts/Battle/Pivot/LinkPivotEffect.cs) | `LinkPivotEffect`, `ExpandTargets`, `ExpandSquareTargets`, `ExpandNeighbors` |
| 보드 맞춤·시간과 피벗 게이지·점수·활성 테두리 | [BattleHudView.cs](../Assets/02_Scripts/Battle/BattleHudView.cs) · [BattleHudLayout.cs](../Assets/02_Scripts/Battle/BattleHudLayout.cs) · [PivotGaugeView.cs](../Assets/02_Scripts/Battle/Pivot/PivotGaugeView.cs) · [PuzzleBoardView.cs](../Assets/02_Scripts/PuzzleCore/View/PuzzleBoardView.cs) | `BattleHudView.Bind`, `RefreshSurfaceDensity`, `RefreshLayout`, `LayoutClock`, `PlayScorePulse`, `RefreshEffects`, `FitBattleBoard`, `PlayActivationPulse`, `SetPivotBorderVisible`, `PivotPulse` |
| 개인 기록 측정·배경·조작 시범 | [BattleHudLayout.cs](../Assets/02_Scripts/Battle/BattleHudLayout.cs) · [LobbyMeadowImage.cs](../Assets/02_Scripts/Lobby/LobbyMeadowImage.cs) · [TutorialDemoView.cs](../Assets/02_Scripts/Battle/TutorialDemoView.cs) · [BattleHud.prefab](../Assets/Resources/Prefab/UI/BattleHud.prefab) · [PuzzleGameController.cs](../Assets/02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) | `Preload`, `Show`, `Tick`, `Fit`, `OnPopulateMesh`, `Hide`, `LobbyMeadowImage.SetForest` · [시범 동작](INGAME-BATTLE.md#한-판의-진행) |

## 게임 루프

### Controller (PuzzleGameController)
- `ConfirmRoundResult`는 [서버 계정 재확인](GAME-FLOW.md#서버-계정-확인)이 끝난 뒤에만 정산 시간·리플레이를 저장하고 결과를 표시한다.
- `UpdatePointer()`: 마우스/터치 입력 → `SelectBlock()` → `Physics2D.OverlapPoint` → `PuzzleBlockCollider.BlockView` → 내 보드와 입력 허용 여부 확인 → `board.Input(gridPos)`. `Block.StateChanged`에 연결된 뷰만 다음 갱신에서 상태를 반영하고 비활성화 때 구독을 해제한다.
- 카운트다운이나 초기 연출 중 누른 손은 뗄 때까지 무시하고 해제도 기록하지 않는다. 한 프레임 안에 눌렀다 떼면 좌표를 먼저 보낸다. 좌표를 보낸 조작만 `InputEnd()`를 한 번 등록하며, 계정 확인이나 일시정지 중 손을 떼면 재개 후 첫 논리 틱에 한 번 처리한다. 팝업을 열 때는 진행 중인 경로를 끝내지 않는다.
- 배틀은 `DefenseWorld`의 로비 진행과 입력을 끄고 `BindBattle`로 경기 배치와 논리 틱을 연결한다. `FixedUpdate()`: `BattleSimulation.Advance()`만 호출한다. 엔진이 내 보드 → 상대 재생 → 내 전장 → 상대 전장 순서로 한 틱을 진행하고, 컨트롤러와 뷰는 그 결과를 읽어 그린다. 전장은 상대 보드의 소환 수와 자기 보드의 피벗 상태를 받으므로, [서버 검증](SERVER.md#대전-기록-검증)과 방어 리플레이는 시작 배치와 판정 규칙, 소환·피벗 기록으로 전장을 재생한다. [봉쇄](INGAME-BATTLE.md#방어선-연동안)가 풀리면 `BuildRoute`가 즉시 거리표를 갱신한다. 같은 전장 틱과 점유·전투 버전에서는 표시 계산을 건너뛴다. 배틀은 배치 연결과 유닛 파괴 때만 점유 칸을 모은다. 트랩 발동이나 피벗 가속을 반영한 다음 초 경계에만 충전 표시를 재계산한다. 로비는 배치가 바뀌면 점유 칸 목록을 다시 만들고 트랩 충전 중과 완료 시 바닥을 갱신한다. `RefreshBattle`은 파괴된 유닛과 그 칸의 흙을 지우고, 같은 칸의 유령은 정찰병 뒤에 한 기만 띄운다. 파괴 후 남은 화상·점액은 투사체 없이 피격만 표시한다.
- `boardView.IsAnimating` 동안에는 포인터 아래 블럭을 새로 선택하지 않는다. 포인터 해제는 별도로 감지해 `InputEnd()`를 전달한다.

### Board 상태 머신 (FixedUpdate 내부 UpdateState)
```
Waiting: 유저 입력 수신 대기
  ↓ 고정 틱에서 입력 큐 소비 → 스왑 시도
Matching: FindMatches() → 3+ 연속 블럭 탐색 → 파괴 → AddView(Destroy)
  ↓
Falling: 빈 칸으로 블럭 낙하 + Generator 위에서 원래 크기로 낙하하고 보드 영역 안만 표시 → AddView(Fall, CreateAndFall)
  ↓ 다시 Matching으로 (연쇄 반응)
Waiting: 매칭 없으면 복귀, HasPossibleMoves() 실패 시 자동 셔플
  ↓ 목표 달성 또는 시간 종료
Finish
```

링크 보드는 초기 배치와 낙하·보충 직후에 가능한 경로를 검사한다. 같은 색 세 칸을 연결할 수 없으면 링크 가능한 인접 세 칸을 골라 양 끝을 중심 색으로 맞춘다. 이때 점수와 파괴 수는 증가하지 않는다.

## IPuzzleBoard 인터페이스

| 메서드 | 용도 |
|--------|------|
| `Initialize(GameSpec)` | 보드 초기화 (셀/블럭 생성) |
| `Input(GridPos)` | 유저 입력 큐에 추가 |
| `InputEnd()` | 입력 종료를 큐에 등록. 반환값은 등록 성공 여부 |
| `FixedUpdate()` | 입력 큐 소비 + 타이머/상태 머신 판정 + 논리 프레임 전진 |
| `Pause(bool)` | 보드별 빈 구현. [일시정지](INGAME-BATTLE.md#일시정지와-도움말)는 컨트롤러에서 입력과 `BattleSimulation.Advance`를 멈춘다. 두 보드는 화면 갱신과 액션 처리를 쉬고 보드별 트윈 ID로 블럭과 효과를 정지·재개한다. |
| `AddView(BoardViewAction)` | 뷰 액션 기록 |
| `SwapActions(ref buffer)` / `FetchActions()` | 정렬된 뷰 액션을 재사용 버퍼와 교환하거나 호출자가 보관할 목록으로 반환한다. |
| `GetRecordedInputs()` | 리플레이용 입력 기록 반환 |
| `GetRecordedInputEnds()` | 리플레이용 입력 종료 기록 반환 |

**프로퍼티**: `State`, `Random`, `Objective`, `Cells`, `Width`, `Height`

**구현체**: ThreeMatchPuzzleBoard, LinkPuzzleBoard, TapMatchPuzzleBoard

## 블럭 아키텍처 (기믹 컴포지션)

서브클래스 상속(BaseBlock/NormalBlock/BombBlock)을 폐기하고, **단일 `Block` 클래스 + 기믹 부착(컴포지션)** 구조로 전환되었다.
블럭 자체는 데이터만 보유하고, 특수 행동(폭발 등)은 부착된 기믹(`IGimmick`)이 담당한다.

### 단일 블럭 클래스
```
Block : IGimmickHost — State: Idle, Selected, Moving, Matched, Falling, None
  ├─ _inputType : InputType   ← 데이터 inputType(문자열 목록)을 플래그로 파싱·캐싱
  └─ Gimmicks : List<IGimmick> ← 부착된 기믹 목록 (행동 담당)
```
- 조작 가능 여부(스왑/링크/터치)는 **데이터(`inputType`)로 판정**한다. 더 이상 서브클래스가 `return true`로 하드코딩하지 않는다.
- `PuzzleBlockFactory`는 보드별로 `BlockData.inputType`을 한 번 해석해 플래그를 재사용한다. `Block.GetInputType()`은 해당 값을 반환하며 기믹 목록은 필요할 때만 만든다.

### 능력 게이팅 (보드 책임)
보드가 입력을 처리하기 전에 블럭의 `GetInputType()` 플래그를 검사해 행위를 허용/차단한다.
| 모드/행위 | 게이팅 위치 | 검사 |
|-----------|------------|------|
| 스왑 (ThreeMatch) | `ThreeMatchPuzzleBoard` | `GetInputType().HasFlag(InputType.Swap)` |
| 링크 (Link) | `LinkPuzzleBoard` | `GetInputType().HasFlag(InputType.Link)` |
| 터치 (TapMatch) | `TapMatchPuzzleBoard` | `GetInputType().HasFlag(InputType.Touch)` |

### 기믹 시스템 (`Module/Gimmick/`)
| 타입 | 역할 |
|------|------|
| `IGimmick` | 기믹 계약. `OnAttach(owner)`, `OnDestroyed(board, myPos)`, `OnTouched(board, myPos)`, `OnSwapped(board, myPos, targetPos)` 훅 정의 |
| `IGimmickHost` | 기믹을 부착받는 호스트 계약. `List<IGimmick> Gimmicks`, `AddGimmick(gimmick)` (현재 구현체는 `Block`) |
| `GimmickBase` | 모든 훅에 빈 기본 구현 제공(추상). 구체 기믹은 필요한 훅만 `override` |
| `BombGimmick` | 파괴 시 **원형(유클리드 거리) 반경** 내 블럭을 연쇄 파괴. 생성자 `radius`(최소 1) |
| `GimmickFactory` | `GimmickType`(enum) → 기믹 인스턴스 생성. `Bomb` → `BombGimmick(2)`(반경 2) |
| `GimmickUtil` | 파괴 공통 헬퍼(`internal static`). 목표 갱신 + `Destroy` 뷰 등록 + 연쇄 기믹 발화를 한 곳에 모음 |

### 파괴/연쇄 흐름
```
보드가 블럭 파괴 결정
  → destroyed.FireDestroyed(board, pos)        ← Block이 부착된 모든 기믹의 OnDestroyed 발화
    → BombGimmick.OnDestroyed(board, myPos)     ← 원형 반경 순회
      → GimmickUtil.DestroyBlock(board, target) ← 대상 파괴 (빈 칸/막힘·잠금 셀이면 종료)
        → cell.Block = null (먼저 비워 중복·무한 연쇄 차단)
        → board.AddView(Destroy)               ← 연출 프레임/order는 AddView가 스탬프
        → destroyed.FireDestroyed(...)          ← 연쇄 (폭탄이 폭탄을 터뜨림)
```
- 보드의 파괴 경로(ThreeMatch/Link/TapMatch 모두)는 블럭 제거 시 `destroyed.FireDestroyed(this, pos)`를 호출한다.
- **연출 책임 분리**: 기믹/`Block`은 `frame`/`orderIndex`(연출 데이터)를 다루지 않는다. 보드의 `AddView`가 frame을 스탬프하고 order를 부여한다.
- `IGimmick`은 `OnTouched`/`OnSwapped` 훅도 정의하지만, 현재 보드는 입력을 `inputType`으로 게이팅하며 **파괴 경로(`OnDestroyed`)만 발화**한다. 터치/스왑 훅은 향후 확장용으로 예약되어 있다.

### 새 블럭(기믹) 추가 절차
이 절차는 개별 스테이지용이다. [대결용 규칙과 맵](INGAME-BATTLE.md#퍼즐-조작과-득점)에는 특수 블럭을 추가하지 않는다. 특정 행동이 필요 없는 일반 색 블럭은 **JSON에 BlockData만 추가**하면 된다(코드 변경 불필요). 새 행동(기믹)이 필요한 경우:
1. `Module/Gimmick/`에 `GimmickBase` 상속 기믹 클래스 작성, 필요한 훅(`OnDestroyed` 등)만 `override`.
2. `PuzzleDefine.cs`의 `GimmickType` enum에 값 추가.
3. `GimmickFactory.Create()`에 `GimmickType → 기믹 인스턴스` 생성 분기 추가(파라미터는 여기서 주입).
4. Rule JSON `blocks[]`의 BlockData에 `gimmickIds`(문자열 목록, 예: `["Bomb"]`)와 필요한 `inputType` 추가 → 상세: `DATA.md`.
- `inputType`(조작 방법)과 `gimmickIds`(행동)는 **서로 독립적인 데이터**다.

## 입력 안전성과 초기화

- `PuzzleGameController.SelectBlock()`는 `PuzzleBlockView.BoardView`가 플레이어 보드인 경우만 입력을 받습니다. 리플레이의 `PuzzleBoardView.InputEnabled`는 꺼 두며, 뷰를 직접 클릭해도 모델에 사용자 입력을 전달하지 않습니다.
- 3매치는 `Close`/`Lock` 셀을 선택 및 스왑 대상에서 제외한다. 새 판은 세 모드 모두 처음 그리기 전에 낙하와 생성기로 빈칸을 채우고 초기 이동 연출은 만들지 않는다. 수치 규칙 버전 3 미만의 리플레이는 첫 틱에 빈칸을 보충한다. 생성기가 없는 구간은 빈칸을 허용한다. 3매치 판정은 카운트다운이 끝난 뒤 첫 틱에 시작한다.
- [스테이지 반복 연쇄](INGAME-BATTLE.md#퍼즐-조작과-득점)를 끊는 셔플이 실패하면 `HasUnresolvableCascade`를 설정한다. 컨트롤러는 완주 시간을 기록하기 전에 오류를 안내한다.
- 매칭이 없는 3매치 보드에서 가능한 교환을 찾을 때는 두 칸을 지나는 가로·세로만 검사한다. 3매치와 탭 매치는 셔플 100회 실패 시 원본을 복원하고 성공 시에만 연출한다. 무제한 스테이지에서 셔플이나 링크 보정에 실패하고 목표가 남으면 `HasNoMoves`로 종료한다.
- 탭 매치의 셔플 성공 시 같은 논리 틱의 연출 순서는 **파괴 → 낙하/생성 낙하 → 셔플 생성**입니다. 순서 인덱스는 셔플 등록 후 초기화합니다.
- 이동 가능 여부 검사도 실제 입력 규칙을 따릅니다. 3매치는 교환 양쪽에 `Swap`, 탭 매치는 시작 블럭에 `Touch`가 있어야 합니다. 탭의 같은 색 연결 대상은 `Touch`가 없어도 실제 파괴 판정과 동일하게 인정합니다.
- 세 보드의 낙하 처리에서 누락된 셀 좌표는 낙하 경계로 취급합니다. 맵은 모든 셀을 작성하는 것이 원칙이며, 누락 데이터에서도 블럭 참조를 덮어쓰지 않도록 방어합니다.
- `PuzzleBlockView.UpdateVisual()`은 요청 세대를 비교하여 이전 이미지 완료 콜백을 무시합니다. `OnDisable()`에서도 세대를 증가시켜 풀 반환 전 요청을 무효화하며, 새 이미지 대기 중에는 이전 스프라이트를 표시하지 않습니다. `UpdateStateVisual()`은 블록 상태가 바뀔 때만 색을 지정하고 풀에서 다시 초기화할 때는 첫 색을 다시 적용합니다. 이동·낙하가 끝나면 스프라이트와 충돌체를 재사용합니다.

## 입력 처리 방식

### 3매치 (ThreeMatch)
- `ProcessSwapInput()`은 교환 판정 전에 선택 좌표와 선택 표시를 함께 해제합니다. `Swap` 권한 부족 등으로 거절되어도 이전 선택 표시가 남지 않습니다.
- `ProcessFallingAndFilling()` → `FillFromGenerator()`는 아래에서 위로 생성기를 찾으며, 각 생성기 자신의 목록으로 아래 구간부터 자신의 셀까지 빈칸을 채웁니다. `Close`/`Lock`/누락 셀과 이전 생성기가 공급 구간을 나눕니다. 생성기 없는 구간과 생성기 위쪽은 채우지 않습니다.
- 단일 최상단 생성기의 생성 순서(열 순서, 아래→위)는 유지합니다. 생성 연출은 해당 생성기 바로 위에서 시작합니다.

1. **탭-탭**: 첫 블럭 선택 → 인접 블럭 선택 → 스왑
2. **드래그**: 홀드 후 드래그 → 첫-마지막 인접 블럭 스왑

### 링크 (Link)
- 링크는 초기 보충 후 가능한 경로를 확인하고 입력 대기 상태로 시작한다.
- `ProcessFallingAndFilling()` → `FillFromGenerator()`는 3매치와 동일하게 각 생성기 자신의 목록으로 아래 공급 구간을 채웁니다. `Close`/`Lock`/누락 셀과 이전 생성기가 구간을 나눕니다.
- `PuzzleBoardView.CacheLinkPathIfChanged()`는 전체 경로의 좌표 복사본을 비교합니다. 길이와 끝점이 같아도 중간 경로가 바뀌면 선과 마커를 갱신하며, 보드를 다시 그릴 때 캐시를 비웁니다.
- 드래그로 같은 종류 블럭 연결 → 릴리즈 시 경로상 블럭 파괴
- `LineRenderer`로 경로 시각화
- 매칭을 확정한 뒤 같은 고정 틱에 종료 입력이 다시 들어와도 확정된 링크 경로는 유지한다.

### 탭 매치 (TapMatch)
- 탭 매치는 초기 보충 후 `Falling`으로 시작한다. 첫 고정 틱에서 보충을 반복하지 않고 `CheckAndShuffleIfNoMoves()`를 거쳐 입력 대기로 이동한다.
- `ProcessInputEnd()`는 첫 입력 셀의 선택 상태를 먼저 해제합니다. `Touch` 권한 부족이나 셀 상태 변경으로 거절되어도 선택 표시가 남지 않습니다.
- `ProcessFallingAndFilling()` → `FillFromGenerator()`는 각 생성기의 목록으로 아래 공급 구간을 채웁니다. `Close`/`Lock`/누락 셀과 이전 생성기가 경계이며, 생성기 없는 구간은 보충하지 않습니다. 성공한 셔플은 보충 이후 순서로 화면에 반영합니다.
- 블럭 터치/릴리즈를 큐에 저장하고 고정 틱에서 파괴 판정.
- `Close`(막힌 구역)와 `Lock`(로직상 잠긴 셀)은 탭 선택과 연결 탐색에서 제외한다. 같은 색이어도 이 셀을 통과해 연결하지 않는다.

## 점수 및 콤보 (ObjectiveManager)

- 콤보는 **유저 조작으로 성공한 매칭 횟수**다. 3매치는 성공한 교환의 첫 매칭만, 링크는 3개 이상 연결 확정만, 탭 매치는 2개 이상 그룹 파괴 성공만 한 번씩 센다.
- `IsResolvingOpening`은 3매치의 첫 입력 대기 전까지 참이다. 초기 연쇄와 스테이지 폭탄의 초기 파괴는 수집·파괴 수만 올린다. 이후 유저 교환에 따른 연쇄와 추가 파괴는 점수·피벗에 반영하되 별도 콤보나 유지 시간은 주지 않는다.
- `TotalPlayerMatches`는 피버 중에도 유저 성공 횟수를 기록한다. 피벗은 이 누적값과 `TotalDestroyedBlocks`를 분리해서 전달받는다.
- 새 점수는 배율을 1/5 단위 정수로 표현하고 `long` 중간값에서 곱셈·절삭한다. 점수·수집·파괴·유저 성공 누적값은 `int.MaxValue`에서 포화하며 음수 기본 점수는 거부한다. 버전 0은 실수 배율·절삭을 복원한다. 수치 규칙 버전 2부터 배틀은 세 모드 모두 2,999번 틱에 성립한 매칭까지 반영하고 종료한다.
- 이전 리플레이(`comboRuleVersion: 0`)의 3매치만 `GameSpec.UseLegacyAutomaticCombos`로 당시 자동 연쇄 포함 규칙을 재현한다.

| 항목 | 값 |
|------|-----|
| 기본 점수 | 블럭당 10점 |
| 콤보 배율 | 1.0 + (combo - 1) × 0.2, 최대 3.0x |
| 피버 조건 | 7콤보 이상 |
| 피버 효과 | 7초간 (350프레임) 2.0x 추가 배율 |
| 콤보 유지 | 3초 (150프레임) 이내 재매칭 |

**목표 종류**: `Score` (점수 달성), `CollectBlock` (특정 블럭 수집).
- 알 수 없는 목표 종류도 미달성으로 판정한다. 현재 플레이용 Rule에는 지원하는 목표만 사용한다.

[뷰 동기화와 리플레이·대전](INGAME-VIEW-AND-BATTLE.md)에서 상세 내용을 확인한다.
