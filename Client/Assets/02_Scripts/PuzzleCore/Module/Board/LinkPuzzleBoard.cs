using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>
    /// 같은 색상의 블럭을 3개 이상 선으로 연결하여 매치하는 퍼즐의 보드 모델입니다.
    /// (Hexagon 및 Quadrangle 모두 지원 가능하도록 설계됨)
    /// </summary>
    public class LinkPuzzleBoard : IPuzzleBoard
    {
        /// <summary> 손을 놓았을 때 매치로 인정하는 최소 연결 개수입니다. </summary>
        public const int MinimumLinkLength = 3;

        public BoardState State { get; private set; } = BoardState.Waiting;
        public PuzzleRandom Random { get; private set; }
        public ObjectiveManager Objective { get; private set; }
        public Dictionary<GridPos, PuzzleCell> Cells { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        public Action<string> OnLog { get; set; }

        /// <summary> 매칭 확정 후 파괴 전에 원래 경로를 기준으로 추가 대상을 등록하는 확장 지점입니다. </summary>
        public event Action<BoardShape, IReadOnlyList<GridPos>, List<GridPos>> MatchTargetsExpanding;

        /// <summary> 원래 연결 경로와 외부 효과가 추가한 파괴 대상을 순서대로 보관합니다. </summary>
        private readonly List<GridPos> _matchTargets = new List<GridPos>();

        private PuzzleBlockFactory _blockFactory;
        
        /// <summary> 현재 유저가 드래그하여 연결 중인 블럭들의 좌표 리스트 </summary>
        private List<GridPos> _linkPath = new List<GridPos>();
        
        private List<BoardViewAction> _views = new List<BoardViewAction>();
        private List<InputRecord> _recordedInputs = new List<InputRecord>();
        private List<InputEndRecord> _recordedInputEnds = new List<InputEndRecord>();
        private ulong _frameCount;
        /// <summary> 좌표 입력과 종료 입력을 수신 순서대로 보관합니다. null은 입력 종료입니다. </summary>
        private readonly Queue<GridPos?> _pendingInputs = new Queue<GridPos?>();
        /// <summary> 좌표 입력과 종료 입력에 공통으로 부여하는 기록 순서입니다. </summary>
        private ulong _inputSequence;
        internal GameSpec gameSpec;
        private uint _currentOrderIndex = 0;

        /// <summary> 외부 로깅 콜백에 메시지를 전달합니다. </summary>
        /// <param name="message">전달할 로그 메시지</param>
        private void Log(string message)
        {
            if (OnLog != null)
            {
                OnLog.Invoke(message);
            }
        }

        /// <summary> 게임 사양에 따라 보드와 입력 기록, 난수 및 목표 상태를 초기화합니다. </summary>
        /// <param name="spec">보드 초기화에 사용할 게임 사양</param>
        public void Initialize(GameSpec spec)
        {
            if (spec == null || spec.stageData == null || !spec.stageData.HasValidCoordinates())
            {
                throw new ArgumentException("보드 크기와 셀 좌표가 유효한 스테이지가 필요합니다.", nameof(spec));
            }
            _blockFactory = new PuzzleBlockFactory();
            _linkPath = new List<GridPos>();
            _matchTargets.Clear();
            MatchTargetsExpanding = null;
            Cells = new Dictionary<GridPos, PuzzleCell>();
            _views = new List<BoardViewAction>();
            _recordedInputs = new List<InputRecord>();
            _recordedInputEnds = new List<InputEndRecord>();
            _frameCount = 0;
            _pendingInputs.Clear();
            _inputSequence = 0;
            _currentOrderIndex = 0;
            gameSpec = spec;
            Random = new PuzzleRandom(spec.randomSeed, spec.UseLegacyRandom);
            Objective = new ObjectiveManager(gameSpec.rule.objectives, gameSpec.rule.timeLimit, spec.mode, spec.UseRecordedBattleDuration, spec.UseLegacyNumericRules);

            if (gameSpec != null && gameSpec.stageData != null)
            {
                Width = gameSpec.stageData.stage_width;
                Height = gameSpec.stageData.stage_height;
                foreach (CellData cellData in gameSpec.stageData.cells)
                {
                    GridPos pos = new GridPos(cellData.x, cellData.y);
                    PuzzleCell cell = new PuzzleCell(pos)
                    {
                        CellType = (CellType)cellData.cell_type
                    };

                    if (cell.CellType == CellType.Generator && cellData.generator_block_ids != null)
                    {
                        cell.generatorBlockIds.AddRange(cellData.generator_block_ids);
                    }

                    if (!string.IsNullOrEmpty(cellData.block_id))
                    {
                        BlockData bData = gameSpec.GetBlock(cellData.block_id);
                        if (bData != null)
                        {
                            cell.Block = _blockFactory.Create(bData);
                        }
                    }
                    Cells[pos] = cell;
                }
            }

            if (HasEmptyCell())
            {
                if (spec.UseLegacyOpening)
                {
                    State = BoardState.Falling;
                    return;
                }
                ProcessFallingAndFilling(initial: true);
            }
            State = BoardState.Waiting;
            EnsurePlayableLink(false);
        }

        /// <summary> 좌표 입력을 다음 고정 틱의 처리 대기열에 추가합니다. </summary>
        /// <param name="input">입력한 셀 좌표</param>
        public void Input(GridPos input)
        {
            if (State != BoardState.Finish)
            {
                _pendingInputs.Enqueue(input);
            }
        }

        /// <summary> 입력 종료를 다음 고정 틱의 처리 대기열에 추가합니다. </summary>
        /// <returns>종료 이벤트가 대기열에 등록되었는지 여부입니다. 매칭 결과가 아닙니다.</returns>
        public bool InputEnd()
        {
            if (State == BoardState.Finish)
            {
                return false;
            }
            _pendingInputs.Enqueue(null);
            return true;
        }

        /// <summary> 고정 틱에서 좌표 입력을 판정합니다. </summary>
        /// <param name="input">입력한 셀 좌표</param>
        private void ProcessInput(GridPos input)
        {
            if (State != BoardState.Waiting)
            {
                return;
            }

            PuzzleCell targetCell = GetCell(input);
            if (targetCell == null || targetCell.Block == null)
            {
                return;
            }
            if (targetCell.CellType != CellType.Normal && targetCell.CellType != CellType.Generator)
            {
                return;
            }

            _recordedInputs.Add(new InputRecord(_frameCount, input, _inputSequence++));

            // 1. 첫 번째 선택
            if (_linkPath.Count == 0)
            {
                if (targetCell.Block.GetInputType().HasFlag(InputType.Link))
                {
                    _linkPath.Add(input);
                    targetCell.Block.SetState(BlockState.Selected);
                }
                return;
            }

            // 2. 이미 경로에 존재하는 블럭인지 확인
            if (_linkPath.Contains(input))
            {
                // 되돌리기(Backtracking): 직전 노드로 마우스를 되돌렸을 경우
                if (_linkPath.Count > 1 && _linkPath[_linkPath.Count - 2] == input)
                {
                    GridPos lastPos = _linkPath[_linkPath.Count - 1];
                    PuzzleCell lastCell = GetCell(lastPos);
                    if (lastCell != null && lastCell.Block != null)
                    {
                        lastCell.Block.SetState(BlockState.Idle);
                    }
                    _linkPath.RemoveAt(_linkPath.Count - 1);
                }
                return;
            }

            // 3. 새 노드 연결 시도
            GridPos currentPos = _linkPath[_linkPath.Count - 1];
            PuzzleCell currentCell = GetCell(currentPos);
            if (currentCell == null || currentCell.Block == null)
            {
                Log($"[LinkPuzzleBoard] 링크 경로의 마지막 셀({currentPos.X},{currentPos.Y})에 블럭이 없습니다.");
                return;
            }

            // 색상(ID) 동일 여부 체크
            if (currentCell.Block.GetBlockId() != targetCell.Block.GetBlockId())
            {
                return;
            }

            // 인접 여부 체크 (육각형 or 사각형)
            if (!AreNeighbors(currentPos, input))
            {
                return;
            }

            // 블럭 능력 체크 (링크 가능 여부는 데이터 inputType로 판정)
            if (targetCell.Block.GetInputType().HasFlag(InputType.Link))
            {
                _linkPath.Add(input);
                targetCell.Block.SetState(BlockState.Selected);
            }
        }

        /// <summary> 고정 틱에서 입력 종료와 매칭 여부를 판정합니다. </summary>
        private bool ProcessInputEnd()
        {
            _recordedInputEnds.Add(new InputEndRecord(_frameCount, _inputSequence++));

            // 이미 확정된 매칭 경로는 같은 틱에 추가로 들어온 종료 입력으로 취소하지 않습니다.
            if (State != BoardState.Waiting)
            {
                return false;
            }

            if (_linkPath.Count == 0)
            {
                return false;
            }

            if (_linkPath.Count >= MinimumLinkLength)
            {
                // 3개 이상 연결 시 파괴 페이즈로 전환
                State = BoardState.Matching;
                return true;
            }
            else
            {
                // 연결 실패 시 초기화
                ClearPath();
                return false;
            }
        }

        /// <summary> 링크 경로의 선택 표시를 해제하고 경로를 비웁니다. </summary>
        private void ClearPath()
        {
            foreach (GridPos pos in _linkPath)
            {
                PuzzleCell cell = GetCell(pos);
                if (cell != null && cell.Block != null)
                {
                    cell.Block.SetState(BlockState.Idle);
                }
            }
            _linkPath.Clear();
        }

        /// <summary> 고정 틱에서 셀과 보드 상태를 갱신합니다. </summary>
        private void UpdateState()
        {
            foreach (PuzzleCell cell in Cells.Values)
            {
                cell.Update(this);
            }

            if (Objective != null && Objective.ShouldFinish())
            {
                bool finalStageTick = gameSpec.mode == GameMode.Stage && Objective.IsTimeOver() && !gameSpec.UseLegacyFinalTickScoring;
                if (State == BoardState.Matching && (gameSpec.ScoresFinalBattleTick || finalStageTick))
                {
                    ProcessMatching();
                }
                State = BoardState.Finish;
                return;
            }

            switch (State)
            {
                case BoardState.Waiting:
                    // 입력 대기 중에는 보드 상태를 변경하지 않음 (Input 로직에서 _linkPath가 갱신됨)
                    break;

                case BoardState.Matching:
                    if (ProcessMatching())
                    {
                        State = BoardState.Falling;
                    }
                    else
                    {
                        State = BoardState.Waiting;
                        _currentOrderIndex = 0;
                        ClearPath();
                    }
                    break;

                case BoardState.Falling:
                    ProcessFallingAndFilling();
                    EnsurePlayableLink(true);
                    State = Objective.HasNoMoves ? BoardState.Finish : BoardState.Waiting;
                    _currentOrderIndex = 0;
                    break;

                case BoardState.Filling:
                    State = BoardState.Waiting;
                    break;
            }
        }

        /// <summary> 입력 판정, 상태 전환, 타이머 갱신을 한 논리 틱에서 처리합니다. </summary>
        public void FixedUpdate()
        {
            if (State == BoardState.Finish)
            {
                _pendingInputs.Clear();
                return;
            }

            // 첫 틱은 0번이며, 입력을 기록한 틱의 상태 전환을 마친 뒤 프레임을 증가시킵니다.
            while (_pendingInputs.Count > 0)
            {
                GridPos? input = _pendingInputs.Dequeue();
                if (input.HasValue)
                {
                    ProcessInput(input.Value);
                }
                else
                {
                    ProcessInputEnd();
                }
            }
            if (Objective != null)
            {
                Objective.UpdateTimer(State == BoardState.Waiting);
            }
            UpdateState();
            _frameCount++;
        }

        /// <summary> 매칭된 블럭을 파괴하고 점수와 기믹 및 연출 액션을 갱신합니다. </summary>
        private bool ProcessMatching()
        {
            if (_linkPath == null || _linkPath.Count < MinimumLinkLength)
            {
                return false;
            }

            // 확장 대상은 연결 경로와 분리하여 이웃에서 다시 범위가 퍼지는 것을 방지합니다.
            _matchTargets.Clear();
            _matchTargets.AddRange(_linkPath);
            if (MatchTargetsExpanding != null)
            {
                MatchTargetsExpanding.Invoke(gameSpec.rule.boardShape, _linkPath, _matchTargets);
            }

            if (Objective != null)
            {
                Objective.OnMatchEvent();
            }
            uint burstOrder = _currentOrderIndex++;

            foreach (GridPos pos in _matchTargets)
            {
                PuzzleCell cell = GetCell(pos);
                if (cell != null && cell.Block != null)
                {
                    Block destroyed = cell.Block;
                    destroyed.SetState(BlockState.Matched);
                    ObjectiveManager.BlockScore score = Objective.OnBlockDestroyed(destroyed.GetBlockId());
                    cell.Block = null;

                    AddView(new BoardViewAction
                    {
                        type = ViewType.Destroy,
                        score = score,
                        expanded = _matchTargets.Count > _linkPath.Count,
                        blockData = destroyed,
                        frame = (uint)_frameCount,
                        position = pos
                    }, burstOrder);

                    // 파괴된 블럭에 부착된 기믹 발화 (폭탄 등)
                    destroyed.FireDestroyed(this, pos);
                }
            }

            _matchTargets.Clear();
            _linkPath.Clear();
            return true;
        }

        /// <summary><paramref name="a"/>와 <paramref name="b"/>가 현재 보드에서 연결 가능한 이웃인지 확인합니다.</summary>
        private bool AreNeighbors(GridPos a, GridPos b) => gameSpec.rule.boardShape == BoardShape.Hexagon
            ? GridPos.IsAdjacentHexagon(a, b) : GridPos.IsAdjacentSquare(a, b);

        /// <summary><paramref name="pos"/>에 링크 가능한 블럭이 있는 셀을 찾습니다.</summary>
        private PuzzleCell GetLinkCell(GridPos pos)
        {
            PuzzleCell cell = GetCell(pos);
            if (cell == null || cell.Block == null || (cell.CellType != CellType.Normal && cell.CellType != CellType.Generator))
            {
                return null;
            }
            return (cell.Block.GetInputType() & InputType.Link) != 0 ? cell : null;
        }

        /// <summary>가능한 링크가 없으면 이웃 두 칸을 중심 색으로 맞추고 <paramref name="notifyView"/>에 따라 변경을 표시합니다.</summary>
        private void EnsurePlayableLink(bool notifyView)
        {
            if (gameSpec.UseLegacyLinkLayout)
            {
                return;
            }

            if (TryFindLink(true, out _, out _, out _))
            {
                return;
            }
            if (!TryFindLink(false, out PuzzleCell center, out PuzzleCell first, out PuzzleCell second))
            {
                Objective.TryFinishWithoutMoves();
                Log("링크 가능한 세 칸이 인접한 구간이 없습니다.");
                return;
            }

            BlockData color = gameSpec.GetBlock(center.Block.GetBlockId());
            uint order = _currentOrderIndex++;
            RestoreLinkColor(first, color, order, notifyView);
            RestoreLinkColor(second, color, order, notifyView);
        }

        /// <summary><paramref name="center"/> 양쪽의 <paramref name="first"/>와 <paramref name="second"/>를 찾습니다.
        /// <paramref name="sameColor"/>가 참이면 현재 입력으로 연결할 수 있는 같은 색만 검사합니다.</summary>
        internal bool TryFindLink(bool sameColor, out PuzzleCell center, out PuzzleCell first, out PuzzleCell second)
        {
            center = null;
            first = null;
            second = null;
            // 복구 위치는 셀 저장 순서에 관계없이 기존처럼 행, 열 순서상 첫 경로를 선택합니다.
            foreach (CellData cell in gameSpec.stageData.cells)
            {
                if (center != null && (cell.y > center.Position.Y || (cell.y == center.Position.Y && cell.x >= center.Position.X)))
                {
                    continue;
                }
                PuzzleCell candidate = GetLinkCell(new GridPos(cell.x, cell.y));
                if (candidate == null || !TryFindNeighbors(candidate, sameColor, out PuzzleCell left, out PuzzleCell right))
                {
                    continue;
                }
                center = candidate;
                first = left;
                second = right;
                if (sameColor)
                {
                    return true;
                }
            }
            return center != null;
        }

        /// <summary><paramref name="center"/>의 링크 가능한 이웃 두 칸을 <paramref name="first"/>와 <paramref name="second"/>에 담습니다.
        /// <paramref name="sameColor"/>는 중심과 색이 같아야 하는지 지정합니다.</summary>
        private bool TryFindNeighbors(PuzzleCell center, bool sameColor, out PuzzleCell first, out PuzzleCell second)
        {
            first = null;
            second = null;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    GridPos pos = new GridPos(center.Position.X + dx, center.Position.Y + dy);
                    if (!AreNeighbors(center.Position, pos))
                    {
                        continue;
                    }
                    PuzzleCell neighbor = GetLinkCell(pos);
                    if (neighbor == null || (sameColor && neighbor.Block.GetBlockId() != center.Block.GetBlockId()))
                    {
                        continue;
                    }
                    if (first != null)
                    {
                        second = neighbor;
                        return true;
                    }
                    first = neighbor;
                }
            }
            return false;
        }

        /// <summary><paramref name="cell"/>을 <paramref name="color"/>로 교체하고 <paramref name="notifyView"/>가 참이면 <paramref name="order"/>에 표시합니다.</summary>
        private void RestoreLinkColor(PuzzleCell cell, BlockData color, uint order, bool notifyView)
        {
            if (cell.Block.GetBlockId() == color.blockId)
            {
                return;
            }
            cell.Block = _blockFactory.Create(color);
            if (notifyView)
            {
                AddView(new BoardViewAction { type = ViewType.Create, position = cell.Position, blockData = cell.Block }, order);
            }
        }

        /// <summary>블럭을 내리고 생성기로 빈칸을 채운다. <paramref name="initial"/>이면 처음 그릴 배치만 만들고 연출은 생략한다.</summary>
        private bool ProcessFallingAndFilling(bool initial = false)
        {
            bool anyChanged = false;
            uint? fallOrder = initial ? null : _currentOrderIndex++;

            for (int x = 0; x < Width; x++)
            {
                // Write Index 방식의 수직 낙하
                int writeY = 0;
                for (int y = 0; y < Height; y++)
                {
                    PuzzleCell cell = GetCell(new GridPos(x, y));
                    if (cell == null)
                    {
                        // 누락된 셀은 낙하 경계로 취급하여 그 위 블럭이 기존 블럭을 덮어쓰지 않게 합니다.
                        writeY = y + 1;
                        continue;
                    }

                    if (cell.CellType == CellType.Close || cell.CellType == CellType.Lock)
                    {
                        writeY = y + 1;
                        continue;
                    }

                    if (cell.Block != null)
                    {
                        if (writeY != y)
                        {
                            PuzzleCell targetCell = GetCell(new GridPos(x, writeY));
                            if (targetCell != null)
                            {
                                Block movingBlock = cell.Block;
                                cell.Block = null;
                                targetCell.Block = movingBlock;
                                if (fallOrder.HasValue)
                                {
                                    targetCell.Block.SetState(BlockState.Falling);

                                    AddView(new BoardViewAction
                                    {
                                        type = ViewType.Fall,
                                        frame = (uint)_frameCount,
                                        position = new GridPos(x, y),
                                        targetPosition = new GridPos(x, writeY)
                                    }, fallOrder);
                                }
                                anyChanged = true;
                            }
                        }
                        writeY++;
                    }
                }

                // 아래에서 위로 생성기를 만나면 해당 생성기까지의 구간만 채웁니다.
                // 막힘/잠금/누락 셀과 이전 생성기는 다음 생성기의 공급 구간을 분리합니다.
                int fillStartY = 0;
                for (int y = 0; y < Height; y++)
                {
                    PuzzleCell cell = GetCell(new GridPos(x, y));
                    if (cell == null || cell.CellType == CellType.Close || cell.CellType == CellType.Lock)
                    {
                        fillStartY = y + 1;
                        continue;
                    }

                    if (cell.CellType == CellType.Generator)
                    {
                        if (FillFromGenerator(x, fillStartY, y, cell, fallOrder))
                        {
                            anyChanged = true;
                        }
                        fillStartY = y + 1;
                    }
                }
            }

            if (!anyChanged && fallOrder.HasValue)
            {
                _currentOrderIndex--;
            }
            return anyChanged;
        }

        /// <summary><paramref name="generator"/>로 <paramref name="x"/>열의 <paramref name="startY"/>부터 <paramref name="generatorY"/>까지 채운다.
        /// <paramref name="fallOrder"/>가 있으면 같은 순서로 생성 낙하를 등록한다. 하나라도 생성하면 참을 반환한다.</summary>
        private bool FillFromGenerator(int x, int startY, int generatorY, PuzzleCell generator, uint? fallOrder)
        {
            bool changed = false;
            int spawnSequence = 0;
            for (int y = startY; y <= generatorY; y++)
            {
                PuzzleCell cell = GetCell(new GridPos(x, y));
                if (cell == null || cell.Block != null ||
                    (cell.CellType != CellType.Normal && cell.CellType != CellType.Generator))
                {
                    continue;
                }

                cell.Block = generator.GenerateBlock(gameSpec, Random, _blockFactory);
                if (cell.Block == null)
                {
                    continue;
                }

                changed = true;
                if (!fallOrder.HasValue)
                {
                    continue;
                }
                cell.Block.SetState(BlockState.Falling);
                AddView(new BoardViewAction
                {
                    type = ViewType.CreateAndFall,
                    position = new GridPos(x, generatorY),
                    spawnIndex = spawnSequence,
                    targetPosition = new GridPos(x, y),
                    blockData = cell.Block
                }, fallOrder);
                spawnSequence++;
            }
            return changed;
        }

        /// <summary> 낙하 또는 생성이 필요한 조작 가능 셀의 빈칸을 확인합니다. </summary>
        /// <returns>일반 셀 또는 생성기 셀에 빈칸이 있으면 참</returns>
        private bool HasEmptyCell()
        {
            foreach (PuzzleCell cell in Cells.Values)
            {
                if ((cell.CellType == CellType.Normal || cell.CellType == CellType.Generator) && cell.Block == null)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary> 일시정지 요청을 받습니다. 현재 구현에서는 보드 상태를 변경하지 않습니다. </summary>
        /// <param name="pause">일시정지 요청 여부</param>
        public void Pause(bool pause)
        {
        }

        /// <summary> 기록한 좌표 입력 목록의 복사본을 반환합니다. </summary>
        public List<InputRecord> GetRecordedInputs() => new List<InputRecord>(_recordedInputs);
        /// <summary> 기록한 입력 종료 목록의 복사본을 반환합니다. </summary>
        public List<InputEndRecord> GetRecordedInputEnds() => new List<InputEndRecord>(_recordedInputEnds);

        /// <summary>등록된 연출을 틱과 실행 순서로 정렬해 반환한다.</summary>
        public IReadOnlyList<BoardViewAction> FetchActions() => BoardViewAction.FetchSorted(ref _views);

        /// <inheritdoc/>
        public void SwapActions(ref List<BoardViewAction> buffer) => BoardViewAction.SwapSorted(ref _views, ref buffer);

        /// <summary> 연출 액션에 현재 프레임과 처리 순서를 부여해 등록합니다. </summary>
        /// <param name="view">등록할 연출 액션</param>
        /// <param name="customOrder">직접 지정할 연출 순서이며 생략하면 내부 순서를 사용</param>
        public void AddView(BoardViewAction view, uint? customOrder = null)
        {
            // 연출 프레임/순서는 큐 소유자(보드)가 스탬프한다. (Model의 연출 데이터 책임 분리)
            view.frame = (uint)_frameCount;
            if (customOrder.HasValue)
            {
                view.orderIndex = customOrder.Value;
            }
            else
            {
                view.orderIndex = _currentOrderIndex++;
            }
            _views.Add(view);
        }

        /// <summary> 지정한 좌표의 셀을 반환합니다. </summary>
        /// <param name="pos">조회할 그리드 좌표</param>
        public PuzzleCell GetCell(GridPos pos)
        {
            if (Cells.TryGetValue(pos, out PuzzleCell cell))
            {
                return cell;
            }
            return null;
        }
        
        /// <summary>
        /// 뷰(View)에서 LineRenderer를 그리기 위해 현재 연결된 경로를 반환합니다.
        /// 원본 리스트의 읽기 전용 참조를 반환하여 매 프레임 새 리스트 할당을 방지합니다.
        /// 반환된 리스트를 외부에서 수정하지 않아야 합니다.
        /// </summary>
        public IReadOnlyList<GridPos> GetCurrentLinkPath() => _linkPath;
    }
}
