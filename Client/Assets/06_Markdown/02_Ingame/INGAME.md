# PuzleBattleGame 인게임 퍼즐 참고 문서

보드, 블럭, 매칭, 게임 루프, 뷰 동기화 작업 시 참고.
배틀의 진행과 승패는 [인게임 사양서](../../../docs/INGAME-BATTLE.md), 데이터 구조는 [데이터 문서](../03_Data/DATA.md)를 참고한다.

## 콘텐츠와 C# 매핑

[전체 작업 지도](../MAP.md) · [문서 목록](../README.md)

파일 링크는 이 문서 기준 상대 경로이며, 마지막 열의 이름을 파일 안에서 검색하면 구현 위치를 찾을 수 있습니다.

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| 입력, 게임 루프, HUD 배지와 종료 결과 카드 | [PuzzleGameController.cs](../../02_Scripts/PuzzleCore/Controller/PuzzleGameController.cs) | `PrepareRound`, `WaitForRoundStart`, `TryPause`, `SetBoardsPaused`, `HasReleasedPointer`, `ResumePlay`, `CanDismissLoadingScreen`, `Update`, `UpdatePointer`, `SelectBlock`, `EndPointer`, `FixedUpdate`, `ConfirmRoundResult`, `SaveReplay`, `ShowBattleResult`, `BuildHudSurfaces`, `UpdatePlayHint`, `UpdateScoreUI`, `UpdateTimerUI`, `ShowRoundResult`, `OnClickRetry`, `OnClickLobby` |
| 보드 공통 계약 | [IPuzzleBoard.cs](../../02_Scripts/PuzzleCore/Module/Board/IPuzzleBoard.cs) | `IPuzzleBoard`, `SwapActions`, `BoardViewAction.SwapSorted`, `BoardViewAction.FetchSorted` |
| 3매치 스왑·매칭·낙하·셔플 | [ThreeMatchPuzzleBoard.cs](../../02_Scripts/PuzzleCore/Module/Board/ThreeMatchPuzzleBoard.cs) | `ProcessSwapInput`, `FindMatches`, `HasPossibleMoves`, `WouldMatch`, `ProcessFallingAndFilling`, `FillFromGenerator`, `CheckAndShuffleIfNoMoves`, `MatchTargetsExpanding` |
| 드래그 링크 성립 기준·연결·해제·낙하·매칭 대상 확장 | [LinkPuzzleBoard.cs](../../02_Scripts/PuzzleCore/Module/Board/LinkPuzzleBoard.cs) | `MinimumLinkLength`, `Input`, `InputEnd`(큐 등록), `FixedUpdate`, `UpdateState`, `ProcessFallingAndFilling`, `FillFromGenerator`, `HasEmptyCell`, `MatchTargetsExpanding` |
| 탭 매치 연결 블럭 탐색·파괴 | [TapMatchPuzzleBoard.cs](../../02_Scripts/PuzzleCore/Module/Board/TapMatchPuzzleBoard.cs) | `Input`, `InputEnd`(큐 등록), `FixedUpdate`, `UpdateState`, `GetConnectedBlocks`, `FillFromGenerator`, `CheckAndShuffleIfNoMoves`, `MatchTargetsExpanding` |
| 블럭 상태·입력 플래그·기믹 발화 | [Block.cs](../../02_Scripts/PuzzleCore/Module/Block/Block.cs) | `Block`, `ParseInputType`, `GetInputType`, `HasGimmicks`, `FireDestroyed` |
| 블럭 생성·기믹 부착 | [PuzzleBlockFactory.cs](../../02_Scripts/PuzzleCore/Module/Block/PuzzleBlockFactory.cs) | `PuzzleBlockFactory.Create` |
| 기믹 계약·호스트·기본 클래스 | [IGimmick.cs](../../02_Scripts/PuzzleCore/Module/Gimmick/IGimmick.cs) | `IGimmick`, `IGimmickHost`, `GimmickBase` |
| 폭탄 범위·연쇄 파괴 | [BombGimmick.cs](../../02_Scripts/PuzzleCore/Module/Gimmick/BombGimmick.cs) | `Radius`, `OnDestroyed` |
| 기믹 종류별 생성 | [GimmickFactory.cs](../../02_Scripts/PuzzleCore/Module/Gimmick/GimmickFactory.cs) | `Create` |
| 공통 파괴·목표 갱신·뷰 액션 등록 | [GimmickUtil.cs](../../02_Scripts/PuzzleCore/Module/Gimmick/GimmickUtil.cs) | `DestroyBlock` |
| 셀 상태와 블럭 보관 | [PuzzleCell.cs](../../02_Scripts/PuzzleCore/Module/PuzzleCell.cs) | `PuzzleCell` |
| 바닥 패널 기본 타입 | [PuzzlePanel.cs](../../02_Scripts/PuzzleCore/Module/PuzzlePanel.cs) | `PuzzlePanel`, `NormalPanel` |
| 점수·콤보·피버·시간 제한·목표 판정·누적 파괴/조작 성공 수 | [ObjectiveManager.cs](../../02_Scripts/PuzzleCore/Module/ObjectiveManager.cs) | `IsResolvingOpening`, `OnMatchEvent`, `OnBlockDestroyed`, `UpdateTimer`, `ShouldFinish`, `TryFinishWithoutMoves`, `HasNoMoves`, `IsAllObjectivesCleared`, `GetCollectedCount`, `TotalDestroyedBlocks`, `TotalPlayerMatches`, `IsValidTimeLimit`, `GetTimeLimitFrames`, `RemainingSeconds` |
| 보드 배치·좌표 변환·뷰 액션 순서·링크 성립 표시·파괴 파편·폭탄 충격파 | [PuzzleBoardView.cs](../../02_Scripts/PuzzleCore/View/PuzzleBoardView.cs) | `DrawBoard`, `SetPresentationPaused`, `FitBattleBoard`, `WaitForBoardArt`, `PreparationError`, `Shape`, `GetLocalPos`, `ExecuteBatchMovement`, `UpdateLineRenderer`, `CacheLinkPathIfChanged`, `AnimateLinkTip`, `PlayLinkRing`, `PlayMatchFragments`, `PlayBombWaves` |
| 블럭 스프라이트·3매치 파괴 전 원색 유지·클릭/이동/낙하/파괴 연출 | [PuzzleBlockView.cs](../../02_Scripts/PuzzleCore/View/PuzzleBlockView.cs) | `UpdateVisual`, `CompleteMovement`, `UpdateStateVisual`, `PlayMovement`, `OnMovementCompleted`, `OnDestroyCompleted`, `PlayDestroyAnimation` |
| 사각·육각 보드 타일과 셀 상태 표시 | [PuzzleCellView.cs](../../02_Scripts/PuzzleCore/View/PuzzleCellView.cs) | `Initialize`, `UpdateVisual` |
| 입력 충돌체와 블럭 뷰 연결 | [PuzzleBlockCollider.cs](../../02_Scripts/PuzzleCore/PuzzleBlockCollider.cs) | `PuzzleBlockCollider` |
| 입력 충돌체와 셀 뷰 연결 | [PuzzleCellCollider.cs](../../02_Scripts/PuzzleCore/PuzzleCellCollider.cs) | `PuzzleCellCollider` |
| [로비·대전 공용 유닛 특성](../../../docs/LOBBY-CARDS.md#특성-발동과-수치) | [UnitTraits.cs](../../02_Scripts/PuzzleCore/Module/UnitTraits.cs) · [BattleSummonField.cs](../../02_Scripts/Battle/BattleSummonField.cs) · [LobbyDefenseBoard.cs](../../02_Scripts/Lobby/LobbyDefenseBoard.cs) | `UnitTrait`, `ITraitField`, `TraitRules`, `TraitState`, `TraitShot`, `TraitMarks` |
| 최상단 전장·배치·정찰병·투사체 | [전장](../../Resources/Prefab/UI/BattleField.prefab) · [BattleSummonFieldView.cs](../../02_Scripts/Battle/BattleSummonFieldView.cs) · [공용 전장](../../Resources/Prefab/UI/Lobby/DefenseWorld.prefab) · [로비 보드](../../02_Scripts/Lobby/LobbyDefenseView.cs) · [공용 몬스터](../../02_Scripts/Lobby/LobbyRaiderView.cs) · [정찰병](../../02_Scripts/Battle/BattleRaiderView.cs) · [착탄](../../02_Scripts/Battle/BattleHitGraphic.cs) · [로비 전투 연출](../../02_Scripts/Lobby/LobbyDefenseView.Combat.cs) · [전장 배율](../../02_Scripts/Lobby/LobbyDefenseView.Placement.cs) | `Initialize`, `FitField`, `BindBattle`, `FitBattle`, `FitOverview`, `RefreshBattle`, `RefreshUnitIcons`, `RefreshGround`, `AnimateRaiders`, `BattleRaiderView`, `BattleHitGraphic`, `RenderProjectile` |
| 리플레이 보드 생성·프레임 입력 재생·축소 배치 | [상대 퍼즐](../../Resources/Prefab/UI/BattleReplay.prefab) · [BattleReplayPreview.cs](../../02_Scripts/Battle/BattleReplayPreview.cs) · [ReplayController.cs](../../02_Scripts/PuzzleCore/Controller/ReplayController.cs) | `Initialize`, `OnFrameAdvanced`, `HideRoundPreview`, `HasValidResult`, `HasCompatibleBattleRules`, `UpdateStatusPosition`, `AlignToTopRight` |
| 시드 기반 난수 | [PuzzleRandom.cs](../../02_Scripts/PuzzleCore/Module/PuzzleRandom.cs) | `Next`, `NextDouble`, `SetSeed`, `CurrentVersion` |
| 대전 피벗 충전·활성·연속 매칭 회복과 소비 감속 | [PivotMode.cs](../../02_Scripts/Battle/Pivot/PivotMode.cs) | `AdvanceTick`, `Stop`, `GaugeUnits`, `GaugePoints`, `GaugePercent`, `GaugeRatio`, `IsActive`, `ComboCount`, `CurrentDrainPercent` |
| 피벗 발동 기준·소모 총점·콤보 회복 설정 | [PivotSettings.cs](../../02_Scripts/Battle/Pivot/PivotSettings.cs) | `Capacity`, `DrainCapacity`, `ActiveCapacity`, `RefillPercentPerRapidCombo`, `IsValid`, `CopyValidated`, `HasSameRules` |
| 보드 통계·모드별 효과와 독립 피벗 모듈 연결 | [BattlePivotSession.cs](../../02_Scripts/Battle/Pivot/BattlePivotSession.cs) | `BattlePivotSession`, `AdvanceAfterBoardTick`, `Dispose` |
| 세 모드 피벗의 이웃 한 겹 추가 파괴 | [LinkPivotEffect.cs](../../02_Scripts/Battle/Pivot/LinkPivotEffect.cs) | `LinkPivotEffect`, `ExpandTargets`, `ExpandSquareTargets`, `ExpandNeighbors` |
| 플레이어 피벗 게이지·발동 강조·활성 중 보드 테두리 | [BattleHudView.cs](../../02_Scripts/Battle/BattleHudView.cs) · [PivotGaugeView.cs](../../02_Scripts/Battle/Pivot/PivotGaugeView.cs), [PuzzleBoardView.cs](../../02_Scripts/PuzzleCore/View/PuzzleBoardView.cs) | `BattleHudView.Bind`, `RefreshSurfaceDensity`, `Refresh`, `PlayActivationPulse`, `SetPivotBorderVisible`, `PivotPulse`, `Dispose` |

규칙/좌표/입력 기록 타입과 리플레이 파일 저장은 [DATA.md](../../../docs/DATA.md)의 코드 표를 함께 확인하세요.

## 게임 루프

### Controller (PuzzleGameController)
- `ConfirmRoundResult`는 [서버 계정 재확인](../../../docs/GAME-FLOW.md#서버-계정-확인)이 끝난 뒤에만 정산 시간·리플레이를 저장하고 결과를 표시한다.
- `Update()`: 마우스/터치 입력 → `Physics2D.OverlapPoint` → `PuzzleBlockCollider` → `board.Input(gridPos)`
- 카운트다운이나 초기 연출 중 누른 손은 뗄 때까지 무시하고 해제도 기록하지 않는다. 이후 새로 누른 손을 떼면 `board.InputEnd()`를 호출한다.
- 배틀은 `DefenseWorld`의 로비 진행과 입력을 끄고 `BindBattle`로 경기 배치와 논리 틱을 연결한다.
- `FixedUpdate()`: `BattleSimulation.Advance()`가 내 보드, 상대 재생, 양쪽 전장을 동일한 공통 틱에서 진행하고 컨트롤러는 결과만 읽는다
- `boardView.IsAnimating` 동안에는 포인터 아래 블럭을 새로 선택하지 않는다. 한 프레임 안에 눌렀다 떼면 좌표를 먼저 보낸다. 좌표를 보낸 조작만 `InputEnd()`를 한 번 등록하며, 계정 확인이나 일시정지 중 손을 떼면 재개 후 첫 논리 틱에 한 번 처리한다. 팝업을 열 때는 진행 중인 경로를 끝내지 않는다.

### Board 상태 머신 (FixedUpdate 내부 UpdateState)
```
Waiting: 유저 입력 수신 대기
  ↓ 고정 틱에서 입력 큐 소비 → 스왑 시도
Matching: FindMatches() → 3+ 연속 블럭 탐색 → 파괴 → AddView(Destroy)
  ↓
Falling: 빈 칸으로 블럭 낙하 + Generator 셀에서 새 블럭 생성 → AddView(Fall, CreateAndFall)
  ↓ 다시 Matching으로 (연쇄 반응)
Waiting: 매칭 없으면 복귀, HasPossibleMoves() 실패 시 자동 셔플
  ↓ 목표 달성 또는 시간 종료
Finish
```

## IPuzzleBoard 인터페이스

| 메서드 | 용도 |
|--------|------|
| `Initialize(GameSpec)` | 보드 초기화 (셀/블럭 생성) |
| `Input(GridPos)` | 유저 입력 큐에 추가 |
| `InputEnd()` | 입력 종료를 큐에 등록. 반환값은 등록 성공 여부 |
| `FixedUpdate()` | 입력 큐 소비 + 타이머/상태 머신 판정 + 논리 프레임 전진 |
| `Pause(bool)` | 보드별 빈 구현. [일시정지](../../../docs/INGAME-BATTLE.md#일시정지와-도움말)는 컨트롤러에서 입력과 `BattleSimulation.Advance`를 멈춘다. 두 보드는 화면 갱신과 액션 처리를 쉬고 보드별 트윈 ID로 블럭과 효과를 정지·재개한다. |
| `AddView(BoardViewAction)` | 뷰 액션 기록 |
| `SwapActions(ref buffer)` / `FetchActions()` | 정렬된 뷰 액션을 재사용 버퍼와 교환하거나 호출자가 보관할 목록으로 반환한다. |
| `GetRecordedInputs()` | 리플레이용 입력 기록 반환 |
| `GetRecordedInputEnds()` | 리플레이용 입력 종료 기록 반환 |

**프로퍼티**: `State`, `Random`, `Objective`, `Cells`, `Width`, `Height`

**구현체**: ThreeMatchPuzzleBoard, LinkPuzzleBoard, TapMatchPuzzleBoard

## 블럭 아키텍처 (기믹 컴포지션)

`PuzzleBlockFactory`는 `BlockData`별로 조작 플래그를 한 번 해석해 재사용하고 `gimmickIds`에 지정한 기믹을 부착한다. `Block`은 필요한 경우에만 기믹 목록을 만든다. 보드가 블럭을 파괴하면 `FireDestroyed`가 부착된 기믹의 `OnDestroyed`를 호출한다.

기믹 생성, 폭탄 연쇄와 새 행동 등록 절차는 [블럭 기믹 확장 지침](INGAME_GIMMICK.md)을 따른다.

## 입력 안전성과 초기화

- `PuzzleGameController.GetGridPosFromCollider()`는 `PuzzleBlockView.BoardView`가 플레이어 보드인 경우만 입력을 받습니다. 리플레이의 `PuzzleBoardView.InputEnabled`는 꺼 두며, 뷰를 직접 클릭해도 모델에 사용자 입력을 전달하지 않습니다.
- 3매치는 `Close`/`Lock` 셀을 선택 및 스왑 대상에서 제외한다. 새 판은 세 모드 모두 처음 그리기 전에 낙하와 생성기로 빈칸을 채우고 초기 이동 연출은 만들지 않는다. 수치 규칙 버전 3 미만의 리플레이는 첫 틱에 빈칸을 보충한다. 생성기가 없는 구간은 빈칸을 허용한다. 3매치 판정은 카운트다운이 끝난 뒤 첫 틱에 시작한다.
- 매칭이 없는 3매치 보드에서 가능한 교환을 찾을 때는 두 칸을 지나는 가로·세로만 검사한다. 3매치와 탭 매치는 셔플 100회 실패 시 원본을 복원하고 성공 시에만 연출한다. 무제한 스테이지에서 셔플이나 링크 보정에 실패하고 목표가 남으면 `HasNoMoves`로 종료한다.
- 탭 매치의 셔플 성공 시 같은 논리 틱의 연출 순서는 **파괴 → 낙하/생성 낙하 → 셔플 생성**입니다. 순서 인덱스는 셔플 등록 후 초기화합니다.
- 이동 가능 여부 검사도 실제 입력 규칙을 따릅니다. 3매치는 교환 양쪽에 `Swap`, 탭 매치는 시작 블럭에 `Touch`가 있어야 합니다. 탭의 같은 색 연결 대상은 `Touch`가 없어도 실제 파괴 판정과 동일하게 인정합니다.
- 세 보드의 낙하 처리에서 누락된 셀 좌표는 낙하 경계로 취급합니다. 맵은 모든 셀을 작성하는 것이 원칙이며, 누락 데이터에서도 블럭 참조를 덮어쓰지 않도록 방어합니다.
- `PuzzleBlockView.UpdateVisual()`은 요청 세대를 비교하여 이전 이미지 완료 콜백을 무시합니다. `OnDisable()`에서도 세대를 증가시켜 풀 반환 전 요청을 무효화하며, 새 이미지 대기 중에는 이전 스프라이트를 표시하지 않습니다. 같은 블록이 이동·낙하를 마치면 좌표와 선택·매칭 색만 갱신해 현재 스프라이트와 충돌체를 재사용합니다.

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
- `IsResolvingOpening`은 3매치의 첫 입력 대기 전까지 참이다. 초기 연쇄와 폭탄 파괴는 수집·파괴 수만 올린다. 이후 유저 교환에 따른 연쇄와 추가 파괴는 점수·피벗에 반영하되 별도 콤보나 유지 시간은 주지 않는다.
- `TotalPlayerMatches`는 피버 중에도 유저 성공 횟수를 기록한다. 피벗은 이 누적값과 `TotalDestroyedBlocks`를 분리해서 전달받는다.
- 새 점수는 배율을 1/5 단위 정수로 표현하고 `long` 중간값에서 곱셈·절삭한다. 점수·수집·파괴·유저 성공 누적값은 `int.MaxValue`에서 포화하며 음수 기본 점수는 거부한다. 버전 0은 실수 배율·절삭을 복원한다. 수치 규칙 버전 2부터 배틀은 세 모드 모두 4,499번 틱에 성립한 매칭까지 반영하고 종료한다.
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

개별 스테이지는 청록색 조작 안내, 민트색 시간, 레몬색 점수 배지를 쓴다. 배틀은 보드 위에 시계·피벗·점수를 모으고 첫 기록 튜토리얼은 보드를 안전 영역 하단에 둔다. 대결에서는 종료한 전장과 보드 위에 [점수 막대](../../Resources/Prefab/UI/Popup/BattleResult.prefab)와 재도전·복귀 버튼을 표시한다. 첫 기록과 스테이지에는 민트색 결과 카드를 쓴다. [뷰 동기화와 리플레이·대전](../../../docs/INGAME-VIEW-AND-BATTLE.md#스테이지와-90초-대전)
