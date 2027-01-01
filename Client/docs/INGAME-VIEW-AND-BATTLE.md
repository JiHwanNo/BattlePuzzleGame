# 뷰 동기화와 리플레이·대전

플레이어가 경험하는 한 판의 진행과 승패는 [인게임 사양서](INGAME-BATTLE.md)에서 다룬다. 아래는 보드 연출·리플레이·피벗의 구현 참고 자료다.

## 뷰 동기화 (PuzzleBoardView)

### 액션 처리 흐름
```
board.SwapActions(ref _frameActions)
  → List<BoardViewAction> (frame + orderIndex 순서, List.Sort 불안정 정렬)
  → 이전 버퍼를 비우고 대기 중인 액션이 있으면 _views와 교환
    → GroupActionsByFrameAndOrder() 수동 그룹화 (같은 frame+order는 동시 실행)
      → ProcessActionQueue 코루틴
        → ExecuteBatchMovement (Move, Fall, CreateAndFall)
          → _batchActions/_batchViews 병렬 리스트로 매핑 (Dictionary 할당 방지)
        → ExecuteSingleAction (Destroy, Create)
```

### ExecuteBatchMovement 처리 순서 규칙
- **반드시 Move/Fall을 먼저 처리한 뒤 CreateAndFall을 처리**해야 한다.
- Fall과 CreateAndFall은 같은 `orderIndex`(fallOrder)로 추가되므로 불안정 정렬 시 순서가 뒤바뀔 수 있음.
- CreateAndFall은 `targetPosition`에 기존 뷰가 있으면 `HandleImmediateDestroy`로 파괴하는데, Fall이 먼저 실행되어 해당 위치의 뷰를 제거하지 않으면 이동 예정 블럭이 파괴되어 미씽 발생.
- 이동과 생성 낙하를 순서대로 수집하고 그룹별로 완료 콜백을 공유한다. 각 블럭 뷰는 이동·파괴 완료 콜백을 재사용한다.

### BoardViewAction 구조
| 필드 | 용도 |
|------|------|
| `frame` | 논리 프레임 번호 |
| `orderIndex` | 시각 순서 (같은 frame 내 정렬) |
| `type` | ViewType: Destroy, Create, Move, Fall, CreateAndFall, Land |
| `position`, `spawnIndex` | 원본 좌표. `CreateAndFall`은 생성기 칸과 해당 생성기에서 아래부터 채우는 순번(0부터)을 기록한다. |
| `targetPosition` | 이동 대상 좌표 |
| `blockData` | 생성 또는 파괴한 블럭. 파괴 시 부착된 폭탄의 반경을 읽는다. |
| `score`, `expanded` | 파괴 시점의 칸별 득점·유저 매칭 수·콤보·피버 상태와 이웃 확장 여부. 재생 순서와 무관하게 같은 그룹의 득점을 합친다. |

### 애니메이션 시간
| 종류 | 시간 | Ease |
|------|------|------|
| 클릭 | 스케일 1.1x, 0.038초, 2회 yoyo | — |
| 이동 (Move) | 0.075초 | OutBack |
| 낙하 (Fall, CreateAndFall) | 0.075초. 새 블럭은 생성기보다 `spawnIndex + 1`칸 위에서 원래 크기로 출발한다. | OutQuad |
| 파괴 (Destroy) | 스케일→0, 0.075초 | InBack |
| 생성 (Create) | 스케일 0→1, 0.075초 | OutBack |
| 액션 간 대기 | 0.019초 | — |

### 매치 파편과 링크 성립 표시

- 내 보드에서는 `JellyPopView.Pop`이 실제 파괴 칸을 최대 64개 보관하고 `EndGroup`이 각 그룹의 `BlockScore.Gain`을 합산한다. 육각형은 `PuzzleBoardView.BuildPivotOutline`의 꼭짓점과 변별 누적 거리를 저장해 피버 잔량·종료 경고·방울과 피벗 외곽선을 맞춘다. 화면에 효과가 없으면 좌표 변환을 건너뛴다. 정지 시 화면 시간과 소리를 멈추고 경기 종료 시 남은 연출을 끈다. 상대와 일반 재생에는 파편을 칸마다 3개씩, 보드당 최대 24개까지 재사용한다. 어느 효과도 액션 큐를 지연시키지 않는다.
- 3매치에서 같은 틱에 판정한 일반 매치와 그 폭탄 연쇄는 같은 연출 순서를 공유해 동시에 터진다. 스왑 연출이 먼저 끝나며, 낙하 뒤 새 틱에서 성립한 매치는 다음 그룹으로 재생한다.
- 링크가 최소 길이 3개에 도달하면 세 번째 블럭에 원이 한 번 퍼지고 연결선이 굵어진다. 2개로 줄이면 원을 숨기고 기본 굵기로 돌아간다. 모델과 뷰는 같은 성립 기준을 사용한다.
- 드래그 끝점은 지나온 지점보다 크게 표시한다. 새 블럭이 연결되면 흰 끝점과 선이 마지막 구간을 0.07초 동안 함께 이동하고, 끝점은 0.14초 동안 원래 크기로 돌아간다.
- 연결선은 청록색에서 흰 끝점으로 이어지며 매치가 성립하면 금색으로 바뀐다. 되짚으면 남은 경로의 끝점으로 즉시 복귀하고 경로가 비면 선과 마커를 숨긴다.

### 폭탄 충격파

- 폭탄의 파괴 액션이 재생되면 그 좌표에서 주황색 원이 0.24초 동안 기믹의 셀 단위 반경까지 퍼진다. 연쇄 폭탄마다 자기 위치에서 원을 재생하며 다음 파괴와 낙하는 기존 순서로 진행한다.
- 충격파는 보드별로 선 렌더러를 재사용한다. 원본 PNG 없이 플레이어·리플레이 보드의 로컬 좌표에 그린다.

### 뷰 액션 처리 시 주의사항
- 두 반환 방식 모두 `List.Sort()`를 쓰므로 같은 (frame, orderIndex)의 순서는 보장하지 않는다. `SwapActions`로 받은 `BoardViewAction` 구조체는 다음 교환 전에 그룹 목록에 복사한다.
- `FetchActions()`는 비어 있으면 공유 빈 배열을 반환한다. 연출이 있으면 정렬된 목록을 호출자에게 넘기고 이후 액션은 새 목록에 기록한다.
- `ProcessFallingAndFilling()`에서 Fall과 CreateAndFall은 **같은 fallOrder**로 추가됨 → 불안정 정렬 시 순서가 뒤바뀔 수 있음.
- 따라서 `ExecuteBatchMovement`나 `ProcessActionQueue` 등 뷰 액션을 소비하는 코드에서는 **타입별 처리 순서를 명시적으로 분리**해야 함.
- `ExecuteBatchMovement`는 `_batchActions`/`_batchViews` 병렬 리스트를 사용 — Dictionary 열거 GC 할당 방지.
- 새로운 ViewType을 추가할 때도 기존 타입과의 처리 순서 의존성을 반드시 확인할 것.
- `GetBlockLayer`는 사각·육각 칸 중 닫힌 칸과 누락된 칸을 제외해 `SpriteMask`를 만든다. `SortingGroup`으로 보드별 마스크를 분리한다. 중간 생성기의 블럭은 착지까지 생성기 행과 그 아래만 보인다. 보드를 다시 그리거나 파괴할 때 `ClearBlockMasks`로 정리하고 파괴 시 코루틴도 중단한다.

사각·육각 타일은 각 보드의 모양에 따라 `squareCell` 또는 `hexagonCell` 주소로 불러온다. [PuzzleSkins](../Assets/02_Scripts/PuzzleCore/View/PuzzleSkins.cs)는 서버가 승인한 블록·보드 번호를 [상품 키](../Assets/02_Scripts/PuzzleCore/Module/SkinCatalog.cs)로 바꿔 [스킨 목록](../Assets/04_Resources/PuzzleSkins.asset)에서 찾는다. 미보유 상품이나 잘못된 번호는 기본으로 표시한다. `RefreshSkins`는 바뀐 쪽의 공유 재질만 교체하고 새로 빌린 뷰에도 같은 재질을 쓴다. 피벗 게이지의 별 장식 프레임과 채움 이미지는 별도 스프라이트이며 충전 비율만큼 왼쪽부터 표시한다. [원화와 임포트 기준](ART-STYLE.md#보드-타일과-피벗-게이지)

### 좌표 변환 (GetLocalPos)
- 사각형: 보드 중앙 기준 `(X - width/2, Y - height/2) × cellSize`
- 육각형 (Even-Q Flat-Top): 짝수 열은 Y에 `cellSize × 0.5f` 오프셋
- 카메라 orthographicSize를 보드 높이에 맞게 자동 설정

## 핵심 열거형 (PuzzleDefine.cs)

| 열거형 | 값 |
|--------|-----|
| PuzzleType | ThreeMatch, Link, TapMatch |
| BoardShape | Quadrangle, Hexagon |
| CellType | Close, Normal, Lock, Generator |
| InputType | Swap(1), Link(2), Touch(4) — Flags |
| GimmickType | None(0), Bomb(1) — JSON엔 문자열, 내부 처리는 enum |
| BoardState | Waiting, Matching, Falling, Filling, Finish |
| ViewType | Destroy, Create, Move, Land, Fall, CreateAndFall |
| BlockState | Idle, Selected, Moving, Matched, Falling, None |

### GridPos
- `int X, Y` (public 필드, JSON 직렬화 가능) + 정적 방향 (Up, Down, Left, Right, UpLeft, UpRight, DownLeft, DownRight)
- `IsAdjacentSquare(a, b)`: 4방향 인접 판정
- `IsAdjacentHexagon(a, b)`: Even-Q Flat-Top 6방향 인접 판정

### InputRecord / InputEndRecord (PuzzleDefine.cs)
- `InputRecord`: `ulong frame` + `ulong sequence` + `GridPos position` — 유저 클릭/터치 시점 기록
- `InputEndRecord`: `ulong frame` + `ulong sequence` — 유저 포인터 릴리즈 시점 기록
- 모든 보드 구현체에서 입력을 큐에 보관하고 고정 틱에서 처리할 때 기록. `sequence`는 좌표/종료 입력 간 공통 순서

---

## 리플레이 시스템

### 기록 흐름
```
게임 시작 → PuzzleGameController.Start가 플레이어의 새 randomSeed 생성 → Board.Initialize(spec)에 시드 주입
게임 중   → Board가 InputRecord / InputEndRecord 자동 기록
60초 대전 완주 → PuzzleGameController가 Finish 감지
  → board.GetRecordedInputs() + GetRecordedInputEnds()
    → 실제 board.Random.Seed로 ReplayData 조립 → ServerProgress.Send("finish") → 해당 퍼즐의 최신 기록 교체
```

### 재생 흐름 (ReplayRunner)
```
ReplayData 로드 → ReplayRunner.BuildSpec으로 GameSpec 복원 (동일 Rule/Stage + 동일 시드)
  → ReplayRunner.TryCreate가 IPuzzleBoard 생성 + Initialize
    → 메인 컨트롤러의 공통 틱에서 BattleSimulation.Advance가 ReplayRunner.Advance 호출
      → 0번 프레임부터 Input/InputEnd를 frame + sequence 순서로 큐에 주입
      → board.FixedUpdate에서 입력과 상태 머신 판정
        → 프레임 카운터 증가
```

### ReplayController 배치
- 별도 모델/뷰를 사용하지만 논리 틱은 `PuzzleGameController.FixedUpdate()`의 `BattleSimulation`이 함께 진행하고 `ReplayController`는 재생기의 보드를 그리기만 한다. 플레이어가 먼저 끝나면 플레이어 틱 수와 점수를 확정하고, 게임 씬에 머무는 동안 상대 보드만 기록 종료까지 진행한다.
- `BattleField` 안에 로비의 `DefenseWorld`를 중첩한다. 배치와 방향, 트랩 재충전, 정찰병의 이동·피격은 배틀의 논리 틱을 기준으로 로비와 같은 프리팹과 표시 코드를 쓴다. 로비의 전투 갱신과 조작은 꺼 둔다. [배틀 화면](INGAME-BATTLE.md#대전-화면-개편-사양)의 `FitBattle`은 상대 미리보기 높이를 제외한 영역을 `FitOverview`에 전달한다. 로비의 고정 창 크기는 배틀에 적용하지 않는다.
- 배틀의 상대 보드는 전장 우상단의 어두운 프레임에서 원래 블록 색과 연출을 재생한다. 전장 높이에 맞춰 기준 UI 폭 176 이내로 배치하고 캐릭터와 투사체보다 앞에 그린다. 배치가 없는 구형 대전에서도 같은 미리보기를 HUD에 표시한다. 가로 화면에서는 오른쪽에 미리보기를 두고 왼쪽 공간에 내 퍼즐과 피벗을 맞춘다. 일반 리플레이는 기존 배율과 여백을 사용한다.
- `PuzzleBoardView.skipCameraAlign = true`로 카메라 간섭을 막는다. `BattleReplayPreview.ShowBoard`는 블럭 마스크에 필요한 스텐실을 제공하도록 24비트 깊이의 렌더 텍스처를 사용한다.

### 고정 틱 전환과 기존 리플레이
- 매칭·낙하·입력에 따른 블럭 상태 변경은 모두 모델의 `FixedUpdate()`에서 실행한다. `Update()`에서는 입력 수집과 UI/뷰 연출만 실행한다.
- 기존 리플레이에 `sequence`가 없으면 같은 프레임의 좌표 입력을 종료 입력보다 먼저 처리한다. 과거 가변 프레임 판정 결과와의 완전한 일치는 보장하지 않는다.

## 수치 경계와 시간 변환

- `ObjectiveManager.IsValidTimeLimit`는 NaN·Infinity·음수와 정수 틱 범위 초과를 거부한다. 0은 무제한이다. 새 규칙의 최대 입력 float는 42,949,672초이며 2,147,483,600틱으로 정확히 변환된다.
- `GetTimeLimitFrames`는 double로 초×50을 계산한다. 정수 틱과의 차이가 float 입력의 상대 표현 오차 `2^-24` 이내면 해당 정수로 보정하고, 나머지 부분 틱은 올림한다. 따라서 0.3초는 15틱, 0.301초는 16틱이다. 타이머 표시의 올림은 `RemainingSeconds`가 정수 나눗셈으로 계산한다.
- `numericRuleVersion: 0` 기록은 `UseLegacyNumericRules`로 이전 float 곱셈·올림을 복원하므로 0.3초 기록의 16틱 종료도 유지한다. 버전 1부터 정수 점수와 보정된 시간을 사용한다. 버전 3부터 첫 배치의 빈칸 보충을 화면 생성 전에 처리하고 초기 연쇄 보상을 제외한다. 버전 2부터 3매치·링크도 2,999번 틱에 성립한 매칭을 반영한 뒤 종료한다. 0·1의 재생은 당시 마지막 틱 판정을 유지한다.
- 맵은 양수 크기와 범위 안의 셀 좌표만 허용한다. 로드와 보드 초기화에서 `StageData.HasValidCoordinates`로 검사한다. 사각형·육각형 인접 판정은 좌표를 long으로 확장한 뒤 뺄셈·절댓값을 계산한다.

## 스테이지와 60초 대전
- `GameSpec.mode`의 기본값은 `Stage`. 목표 전체 달성 또는 Rule의 제한 시간 종료 시 끝난다.
- `Battle`은 목표 달성으로 끝나지 않으며, 50틱/초 × 60초 = 3,000틱을 정확히 진행한다. 양쪽은 같은 규칙과 맵을 사용한다. 플레이어 보드는 매 판 새 시드로 시작하고 상대 보드는 기록 당시 시드를 복원한다. 배틀 HUD는 내 퍼즐 바로 위에 시계와 시간 게이지, 피벗, 점수를 한 줄로 배치한다. `FitBattleBoard`는 내 보드를 안전 영역 하단에 맞춘다. 가로 화면에서 오른쪽에 조작 시범이나 상대 보드를 표시할 때는 왼쪽 일시정지 버튼의 오른쪽 끝부터 여백을 두고 내 보드와 정보 줄을 배치한다. 상대 보드는 미리보기 상단에 맞춘다.
- `ObjectiveManager`는 시간을 정수 틱으로 관리하고 표시할 때만 초로 변환한다. 콤보/피버도 기존처럼 논리 틱을 사용한다.
- 배틀에서는 우상단 상대 보드 아래에 점수 또는 복원 실패·불일치를 한 줄로 표시한다. 경기 후 [시즌 대전 이력](LOBBY-TABS.md#시즌-대전-이력)은 기획 단계다.
- 개별 스테이지에서는 조작법·목표 진행도와 남은 시간·점수 배지를 표시한다. 배틀 중에는 상시 안내를 숨기고 마지막 5초를 시간 게이지에서 알린다. 시간이 소환 종료 문구로 바뀌면 숫자용 자간을 해제하고 문장 양쪽에 여백을 둔다.
- 대전 종료 시 승리/패배/무승부와 양쪽 점수를 표시한다. 서버가 검증한 60초 완주 기록을 해당 퍼즐의 최신 기록으로 저장한다. 통신이 끊기면 재시도를 기다린다. 재도전은 같은 규칙·맵·상대로 내 보드를 새 시드에서 시작한다.
- 기록의 종료 틱·최종 점수가 재생 결과와 다르면 오류 상태를 표시하고 승패 비교에서 제외한다.
- [일시정지](INGAME-BATTLE.md#일시정지와-도움말) 창은 [PopupPause 프리팹](../Assets/Resources/Prefab/UI/Popup/PopupPause.prefab)의 `Popup` 정렬 레이어(순서 1)에 그린다. 경기 컨트롤러가 `Awake`에서 정지·재개·스킨 갱신·나가기 동작을 연결하고 첫 입력 준비가 끝나면 `Bind`로 버튼을 공개한다. 자체 `GraphicRaycaster`로 버튼과 스크롤 입력을 받는다. `OpenPause`는 메뉴만 표시하고 `OpenGuide`에서 첫 설명을 연다. `ReturnToMenu`는 게임 설명·스킨·나가기 확인을 닫고 정지 상태를 유지한다. `_topics`에서 대상(`Audience`)을 걸러 현재 조작법(`Mode`)을 첫 장으로 옮긴다. 각 장에 예시(`Illustration`)와 [번역 표](../Assets/04_Resources/Localization.xml)의 제목(`TitleKey`), 요약(`BodyKey`), 상세(`DetailKey`)를 연결한다. 상세 창만 번역 길이에 맞춰 세로로 스크롤한다. 방어선 요약과 상세의 `{0}`은 현재 정찰병 한 마리의 감점이다.
- `PuzzleGameController.ShowBattleResult`는 대결의 두 `BattleScore`를 [BattleResultView](../Assets/02_Scripts/UI/Popup/BattleResultView.cs)에 전달한다. 결과창은 전장 위에 표시하도록 `Popup` 정렬 레이어(순서 2)와 전용 `GraphicRaycaster`를 쓴다. 프로필은 매칭 때 받은 이름·등급을 쓰고, [막대](../Assets/02_Scripts/UI/Popup/BattleScoreBars.cs)는 각 행의 큰 값이 절반 너비를 채우며 두 값이 모두 0이면 비운다. [공개 순서](INGAME-BATTLE.md#현재-승패와-기록)는 화면 애니메이션 설정을 따른다. `ShowSettlement`가 완주 승인 후 무료 재도전 조건과 리그 반영 여부를 표시한다. `CountGold`는 서버 확정값을 기준으로 이번 판·누적 골드의 표시 숫자만 변경한다. 대결은 `AnimateCoins`로 양쪽 숫자 사이에 동전을 이동시킨다. 스테이지와 오류는 `ShowRoundResult`가 HUD를 숨기고 민트색 결과 카드를 띄운다.

## 대전 전용 피벗 모드

- 기존 피버와 피벗은 별도의 상태로 동작한다. 콤보 증가는 유저 조작 성공 기준이며 피벗 자체의 추가 점수 배율은 없다. 피벗의 추가 파괴는 기존 블럭 점수 규칙으로 점수를 얻는다.
- `Battle/Pivot/PivotMode`와 `PivotSettings`는 Unity 및 `Puzzle.Core`를 참조하지 않는 순수 C# 모듈이다. 0.01점 단위 정수 게이지와 초당 50 논리 틱으로 동작하며 소수점은 표시할 때만 사용한다.
- `ObjectiveManager.TotalDestroyedBlocks`는 모드에 관계없이 실제 파괴 수를 기록한다. 일반 매칭과 피벗의 추가 파괴가 모두 포함되며, 단순 이동·생성·셔플은 포함하지 않는다.
- 연결 계층 `BattlePivotSession`은 대전 보드 초기화 직후 생성하고, 보드의 `FixedUpdate()` 직후 `AdvanceAfterBoardTick()`을 한 번 호출한다. 누적 파괴 수와 유저 매칭 성공 횟수의 증가분을 전달하며 액션 큐는 소비하지 않는다. 초기 연쇄 중에는 누적 파괴 수 기준만 갱신해 첫 조작에 충전량이 넘어가지 않는다. 세 보드에 별도 효과의 매칭 대상 확장 함수를 구독한다. `FieldActive`는 종료 정리 전에 해당 틱의 전장 적용 여부를 보관한다. `BattleSummonFieldView`는 `TrackHits`로 등록한 큐에서 화면 갱신 사이의 주 공격과 추가 명중을 순서대로 꺼낸다.
- `GameMode.Battle`에서만 충전/발동하며 스테이지에서는 세션을 만들거나 피벗 설정을 검증하지 않는다. 플레이어와 상대 리플레이는 세션을 따로 보유한다. 게임 또는 재생 종료 시 `Stop()`으로 게이지와 활성 상태를 정리한다.

| 설정 | 현재 Rule JSON 값 | 의미 |
|---|---|---|
| `Capacity` | 300 | 발동에 필요한 충전 점수 |
| `DrainCapacity` | 1,000 | 발동 후 소모할 총점. 필드가 없는 기존 기록은 당시의 `Capacity` 사용 |
| `ChargePerBlockUnits` | 400 | 블럭당 4점 충전 |
| `ChargeComboStep` | 10 | 충전 보너스가 증가하는 콤보 간격 |
| `ChargeBonusPerStepUnits` | 40 | 10콤보마다 블럭당 0.4점 추가 |
| `DrainPerSecond` | 200 | 발동 후 입력이 없으면 5초 유지 |
| `DrainReductionPercentPerCombo` | 10 | 빠른 연속 유저 매칭 성공마다 줄이는 기본 소비 속도의 백분율 |
| `MinimumDrainPercent` | 70 | 콤보 감속 시 최소 초당 140점 소비 |
| `RefillPercentPerRapidCombo` · `RefillLimitPercentOfDrain` | 3 · 50 | 빠른 연속 매칭에 최대 3%p, 직전 소모량의 50% 이하까지 회복 |
| `ComboWindowTicks` | 50 | 유저 매칭 성공을 빠른 콤보로 인정하는 최대 간격, 기본 1초 |
| `LinkNeighborClear` | 링크 JSON만 true | 링크 피벗 중 육각형 이웃 한 겹 추가 파괴. 다른 모드와 기존 기록은 false |
| `SquareNeighborClear` | 3매치·탭 JSON만 true | 원래 매칭의 상하좌우 한 겹 추가 파괴. 기존 기록은 false |

- 충전 중에는 게이지가 감소하지 않는다. 최대치 도달 시 발동하며 초과 충전은 버린다. 발동 틱에는 소비하지 않고 다음 틱부터 소비한다.
- 피벗 콤보는 기존 피버 콤보와 독립적이다. 충전 중부터 직전 유저 매칭 성공과 50틱 이내인 성공을 연속 콤보로 세며, 현재 성공을 포함해 10콤보가 되는 순간부터 충전 보너스를 적용한다. 자동 매칭과 추가 파괴는 콤보를 늘리거나 시간을 갱신하지 않지만, 충전 중에는 당시 콤보 배율로 파괴량만큼 충전한다.
- 연속 성공마다 초당 소비량이 200 → 180 → 160 → 140점으로 줄어든다. 같은 틱의 소비까지 합친 뒤 발동 또는 직전 성공 이후 소모량에 회복 상한을 한 번만 적용한다. 자동 연쇄와 추가 파괴만으로는 회복·감속이 발생하지 않는다. 소모량 기준 상한이 없는 구형 기록은 당시 회복 방식과 식별자를 유지한다.
- 50틱 동안 유저 매칭 성공이 없고 다음 틱으로 넘어가면 피벗 콤보는 0으로, 소비 속도는 기본값으로 복귀한다. 게이지 소진 후에는 다시 충전할 수 있으며, 소진 틱의 파괴를 재충전에 중복 사용하지 않는다. 정수 단위 미만 소비량은 다음 틱으로 이월한다.
- 수치는 `Assets/05_Table/Rule/`의 세 Rule JSON 최상위 `pivotSettings`에서 모드별로 조정한다. `AssetManager`로 읽은 `GameRuleContainer` → `StageInjection` → `GameSpec.pivotSettings` → 컨트롤러로 전달한다. Inspector 설정은 사용하지 않는다.
- 대전 준비 시 설정이 없거나 범위를 벗어나면 로그를 남기고 씬 진입 전에 중단한다. 스테이지는 이 설정의 누락·범위 오류 때문에 중단하지 않는다. 구체적인 JSON 예시는 [RULES-AND-STAGES.md](RULES-AND-STAGES.md#피벗-게임-데이터)를 참고한다.
- 실행에는 검증된 복사본을 사용하고 `ReplayData.pivotSettings`에 저장하여 재생에서도 당시 설정을 사용한다. 필드가 없는 기존 기록은 기본값을 사용한다. 잘못된 피벗 설정을 포함한 대전 기록은 로드/상대 선택 단계에서 제외한다. 기존 기록의 점수 규칙은 콤보 버전으로 복원한다.
- 플레이어와 상대 리플레이의 `GaugePercent`는 충전 중에는 발동 기준(300점), 활성 중에는 해당 기록의 소모 총점(현재 1,000점)을 기준으로 계산한 정수 백분율이다. `PivotGaugeView`는 `GaugeRatio`로 막대를 채우고 캔버스 배율이 바뀌면 별과 테두리의 배율도 갱신한다. 계정 확인이 시작된 프레임에도 마지막 고정 틱의 잔량을 반영한다. 충전 중에는 민트색을 쓰고, 발동할 때 별 장식 게이지가 한 번 커졌다가 돌아온다. 활성 중에는 `PuzzleBoardView.PivotPulse`를 시간 막대와 피벗 잔량, 점수 표시에 공유한다. 활성 종료 시 기본 색을 복원하고 경기 종료 시 게이지를 숨긴다.

### 링크 피벗: 육각형 이웃 한 겹

- `LinkMatchRule.json`의 `pivotSettings.LinkNeighborClear`가 true이고, 매칭을 처리하는 틱 시작 시 피벗이 활성 상태일 때만 적용한다. 게이지를 채워 처음 발동시킨 매칭에는 소급 적용하지 않는다.
- 유효한 원래 연결 경로의 각 칸에 대해 `GridPos.IsAdjacentHexagon`과 동일한 6방향 이웃을 색상·입력 플래그와 무관하게 추가한다. 보드 밖·누락·빈 셀·Close/Lock 셀은 제외한다. 일반/생성기 셀의 블럭만 대상이다.
- 추가 대상에서는 다시 이웃을 찾지 않는다. 원래 경로와 이웃 중복은 제거하고 경로 순서 → 고정 좌표 오프셋 순서로 수집한다. 해시 집합은 중복 검사에만 사용한다.
- `LinkPivotEffect`는 대상 수집만 담당한다. 링크 보드가 원래 경로와 추가 대상을 같은 파괴 연출 순서로 처리하며 점수와 수집을 기존 경로로 적용한다.
- 링크가 짧아 매칭에 실패했거나, 피벗 비활성/스테이지/사각형 보드이면 추가 효과가 없다. 3매치·탭 매치는 아래의 사각형 이웃 효과를 적용한다.
- `Dispose()`는 매칭 확장 구독을 해제하고 피벗을 정지한다. 게임 종료, 상대 재초기화, 컨트롤러 제거 시 호출한다.
- 새 기록은 `LinkNeighborClear`와 `comboRuleVersion: 1`을 저장한다. 해당 효과 필드가 없는 기존 기록은 이웃 파괴 없이 재생하고, 콤보 버전이 없는 기록은 당시 자동 매칭/파괴 기준 콤보로 재생한다.
- 대전 상대는 [득점 규칙이 호환](DATA.md)되고 콤보 규칙과 피벗 설정이 같은 완주 기록만 선택한다. 이전 기록도 [대결 기본 블럭 규칙](INGAME-BATTLE.md#퍼즐-조작과-득점)을 위반하면 재생할 수 없다. 로컬 서버의 첫 판과 연습 상대 선택은 [배틀 매칭 규칙](INGAME-BATTLE.md#현재-승패와-기록)을 따른다.

### 60초 대전 충전 밸런스와 사각형 피벗

- 대전에서 체감하는 충전·유지 사례는 [인게임 사양서의 득점과 피벗](INGAME-BATTLE.md#퍼즐-조작과-득점)에 있다.
- `SquareNeighborClear`는 3매치·탭 매치 JSON에서 true, 링크 및 기존 기록에서는 false다. `ThreeMatchPuzzleBoard.MatchTargetsExpanding`과 `TapMatchPuzzleBoard.MatchTargetsExpanding`에 `LinkPivotEffect.ExpandSquareTargets`를 연결한다.
- 3매치는 확정 매칭(자동 연쇄 포함), 탭 매치는 유효한 2개 이상 연결 덩어리의 상하좌우 한 겹을 색상과 무관하게 추가 파괴한다. 대각선, 빈칸, 누락 셀, Close/Lock은 제외한다. 추가 대상에서 다시 확장하지 않는다.
- 새 효과가 구독된 보드는 원래 매칭을 Y→X 순으로 수집하고 고정 오프셋 순으로 이웃을 추가한다. 효과가 없는 기존 기록은 기존 파괴 순서를 유지한다. 추가 파괴는 점수·수집에 반영하지만 유저 매칭 횟수를 늘리지 않는다.
- `PivotSettings` 클래스 초기값은 구형 리플레이 복원을 위해 유지한다. 새 플레이 밸런스는 Rule JSON이 기준이다. 두 효과 플래그 모두 스냅샷 복사와 호환성 비교에 포함한다.
- 이전 90초 퍼즐 기록은 `UseRecordedBattleDuration`으로 원래 4,500틱 동안 재생한다. 새 플레이는 60초이며 90초 기록은 상대 선택과 승패 비교에서 제외한다.
