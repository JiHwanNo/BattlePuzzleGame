using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>
    /// 터치 매치(Tap to Blast) 방식의 보드 로직입니다.
    /// 스와이프 없이 터치 시 인접한 같은 색 블럭을 모두 찾아 2개 이상일 때 파괴합니다.
    /// </summary>
    public class TapMatchPuzzleBoard : IPuzzleBoard
    {
        public BoardState State { get; private set; } = BoardState.Waiting;
        public PuzzleRandom Random { get; private set; }
        public ObjectiveManager Objective { get; private set; }
        public Dictionary<GridPos, PuzzleCell> Cells { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        /// <summary> 매칭 파괴 전에 원래 대상과 추가 파괴 대상을 전달하는 확장 지점입니다. </summary>
        public event Action<BoardShape, IReadOnlyList<GridPos>, List<GridPos>> MatchTargetsExpanding;
        /// <summary> 확장 중 변경하지 않는 원래 매칭 대상입니다. </summary>
        private readonly List<GridPos> _originalMatchTargets = new List<GridPos>();
        /// <summary> 원래 매칭과 추가 효과를 합친 파괴 대상입니다. </summary>
        private readonly List<GridPos> _expandedMatchTargets = new List<GridPos>();
        private PuzzleBlockFactory _blockFactory;
        private Queue<GridPos> _inputQueue = new Queue<GridPos>();
        /// <summary> 마지막으로 큐에 추가된 입력 좌표 (Queue.Last() O(n) 방지) </summary>
        private GridPos? _lastEnqueuedInput = null;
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

        /// <summary> GetConnectedBlocks() 재사용 HashSet (매 호출마다 할당 방지) </summary>
        private HashSet<GridPos> _connectedBuffer = new HashSet<GridPos>();

        /// <summary> GetConnectedBlocks() 재사용 Queue (매 호출마다 할당 방지) </summary>
        private Queue<GridPos> _floodFillQueue = new Queue<GridPos>();

        /// <summary> GetConnectedBlocks() 인접 방향 배열 (매 호출마다 할당 방지) </summary>
        private static readonly GridPos[] _adjacentDirs = { GridPos.Up, GridPos.Down, GridPos.Left, GridPos.Right };

        /// <summary> 게임 사양에 따라 보드와 입력 기록, 난수 및 목표 상태를 초기화합니다. </summary>
        /// <param name="spec">보드 초기화에 사용할 게임 사양</param>
        public void Initialize(GameSpec spec)
        {
            if (spec == null || spec.stageData == null || !spec.stageData.HasValidCoordinates())
            {
                throw new ArgumentException("보드 크기와 셀 좌표가 유효한 스테이지가 필요합니다.", nameof(spec));
            }
            MatchTargetsExpanding = null;
            _originalMatchTargets.Clear();
            _expandedMatchTargets.Clear();
            _blockFactory = new PuzzleBlockFactory();
            _inputQueue = new Queue<GridPos>();
            _lastEnqueuedInput = null;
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

            // 보충된 배치를 먼저 그리되 가능한 수 검사와 셔플은 카운트다운 뒤 첫 틱에 처리한다.
            if (!spec.UseLegacyOpening)
            {
                ProcessFallingAndFilling(initial: true);
            }
            State = BoardState.Falling;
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

            // 막힘/잠금 셀은 선택과 연결의 시작점으로 사용할 수 없습니다.
            if (GetBlockIdAt(input) == null)
            {
                return;
            }

            if (_lastEnqueuedInput.HasValue && _lastEnqueuedInput.Value == input)
            {
                return;
            }

            _inputQueue.Enqueue(input);
            _lastEnqueuedInput = input;
            _recordedInputs.Add(new InputRecord(_frameCount, input, _inputSequence++));
            
            PuzzleCell cell = GetCell(input);
            if (cell != null && cell.Block != null)
            {
                // 클릭 피드백
                cell.Block.SetState(BlockState.Selected);
            }
        }

        /// <summary> 고정 틱에서 입력 종료와 매칭 여부를 판정합니다. </summary>
        private bool ProcessInputEnd()
        {
            _recordedInputEnds.Add(new InputEndRecord(_frameCount, _inputSequence++));

            if (State != BoardState.Waiting || _inputQueue.Count == 0)
            {
                foreach (GridPos pos in _inputQueue)
                {
                    PuzzleCell c = GetCell(pos);
                    if (c != null && c.Block != null)
                    {
                        c.Block.SetState(BlockState.Idle);
                    }
                }
                _inputQueue.Clear();
                _lastEnqueuedInput = null;
                return false;
            }

            GridPos targetPos = _inputQueue.Dequeue();

            foreach (GridPos pos in _inputQueue)
            {
                PuzzleCell c = GetCell(pos);
                if (c != null && c.Block != null)
                {
                    c.Block.SetState(BlockState.Idle);
                }
            }
            _inputQueue.Clear();
            _lastEnqueuedInput = null; // 탭 매치는 첫 클릭 위치만 사용

            PuzzleCell cell = GetCell(targetPos);
            // 조작 권한 또는 셀 상태 검사에서 거절되어도 첫 입력의 선택 표시를 해제합니다.
            if (cell != null && cell.Block != null)
            {
                cell.Block.SetState(BlockState.Idle);
            }
            if (GetBlockIdAt(targetPos) == null)
            {
                return false;
            }

            // 터치 가능 여부는 블럭 데이터(inputType)로 판정한다.
            if (!cell.Block.GetInputType().HasFlag(InputType.Touch))
            {
                return false;
            }

            string targetId = cell.Block.GetBlockId();
            HashSet<GridPos> matched = GetConnectedBlocks(targetPos, targetId);

            // 툰 블라스트 룰: 2개 이상일 때만 파괴 가능
            if (matched.Count >= 2)
            {
                if (Objective != null)
                {
                    Objective.OnMatchEvent(); // 콤보 증가 및 갱신
                }

                uint burstOrder = _currentOrderIndex++;
                _expandedMatchTargets.Clear();
                foreach (GridPos matchedPos in matched)
                {
                    _expandedMatchTargets.Add(matchedPos);
                }
                if (MatchTargetsExpanding != null)
                {
                    // 새 효과가 연결된 경우만 좌표 순서를 고정하여 기존 기록의 파괴 순서를 유지합니다.
                    _originalMatchTargets.Clear();
                    for (int y = 0; y < Height; y++)
                    {
                        for (int x = 0; x < Width; x++)
                        {
                            GridPos candidate = new GridPos(x, y);
                            if (matched.Contains(candidate))
                            {
                                _originalMatchTargets.Add(candidate);
                            }
                        }
                    }
                    _expandedMatchTargets.Clear();
                    _expandedMatchTargets.AddRange(_originalMatchTargets);
                    MatchTargetsExpanding.Invoke(gameSpec.rule.boardShape, _originalMatchTargets, _expandedMatchTargets);
                }
                for (int targetIndex = 0; targetIndex < _expandedMatchTargets.Count; targetIndex++)
                {
                    GridPos pos = _expandedMatchTargets[targetIndex];
                    PuzzleCell mCell = GetCell(pos);
                    if (mCell != null && mCell.Block != null)
                    {
                        Block destroyed = mCell.Block;
                        destroyed.SetState(BlockState.Matched);
                        ObjectiveManager.BlockScore score = Objective.OnBlockDestroyed(destroyed.GetBlockId());
                        mCell.Block = null;

                        AddView(new BoardViewAction
                        {
                            type = ViewType.Destroy,
                            score = score,
                            expanded = _expandedMatchTargets.Count > matched.Count,
                            blockData = destroyed,
                            frame = (uint)_frameCount,
                            position = pos
                        }, burstOrder);

                        // 파괴된 블럭에 부착된 기믹 발화 (폭탄 등)
                        destroyed.FireDestroyed(this, pos);
                    }
                }

                State = BoardState.Falling;
                return true;
            }
            else
            {
                // 블럭 1개만 클릭했을 때는 파괴되지 않음
                return false;
            }
        }

        /// <summary>
        /// Flood Fill 알고리즘을 사용하여 인접한 동일 블럭들을 모두 찾습니다.
        /// 사전 할당된 컬렉션을 재사용하여 GC 할당을 방지합니다.
        /// </summary>
        /// <param name="start">연결 탐색을 시작할 좌표</param>
        /// <param name="targetId">연결할 블럭의 식별자</param>
        private HashSet<GridPos> GetConnectedBlocks(GridPos start, string targetId)
        {
            _connectedBuffer.Clear();
            _floodFillQueue.Clear();

            _floodFillQueue.Enqueue(start);
            _connectedBuffer.Add(start);

            while (_floodFillQueue.Count > 0)
            {
                GridPos curr = _floodFillQueue.Dequeue();

                for (int i = 0; i < _adjacentDirs.Length; i++)
                {
                    GridPos next = curr + _adjacentDirs[i];
                    if (!_connectedBuffer.Contains(next))
                    {
                        // 막힘/잠금 셀을 연결 경로에서 제외하여 그 너머로도 탐색하지 않습니다.
                        if (GetBlockIdAt(next) == targetId)
                        {
                            _connectedBuffer.Add(next);
                            _floodFillQueue.Enqueue(next);
                        }
                    }
                }
            }

            return _connectedBuffer;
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
                State = BoardState.Finish;
                return;
            }

            switch (State)
            {
                case BoardState.Waiting:
                    break;

                case BoardState.Falling:
                    if (_frameCount != 0 || gameSpec.UseLegacyOpening)
                    {
                        ProcessFallingAndFilling();
                    }
                    
                    // 탭 매치에서는 연쇄 폭발(Cascade) 없이 바로 대기 상태로 돌아감
                    State = BoardState.Waiting;

                    foreach (PuzzleCell cell in Cells.Values)
                    {
                        if (cell.Block != null)
                        {
                            cell.Block.SetState(BlockState.Idle);
                        }
                    }

                    // 같은 논리 틱의 파괴·낙하보다 셔플이 뒤에 실행되도록 순서를 유지합니다.
                    if (!CheckAndShuffleIfNoMoves() && Objective.TryFinishWithoutMoves())
                    {
                        State = BoardState.Finish;
                    }
                    _currentOrderIndex = 0;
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

        /// <summary>블럭을 내리고 생성기로 빈칸을 채운다. <paramref name="initial"/>이면 처음 그릴 배치만 만들고 연출은 생략한다.</summary>
        private void ProcessFallingAndFilling(bool initial = false)
        {
            bool anyChanged = false;
            uint? fallOrder = initial ? null : _currentOrderIndex++;

            for (int x = 0; x < Width; x++)
            {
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

        /// <summary> 조작 가능한 셀에 있는 블럭의 식별자를 반환합니다. </summary>
        /// <param name="pos">대상 격자 좌표</param>
        private string GetBlockIdAt(GridPos pos)
        {
            PuzzleCell cell = GetCell(pos);
            bool isMatchable = (cell != null && cell.Block != null) && (cell.CellType == CellType.Normal || cell.CellType == CellType.Generator);
            return isMatchable ? cell.Block.GetBlockId() : null;
        }

        /// <summary> 현재 입력 규칙으로 매칭 가능한 조작이 있는지 확인합니다. </summary>
        private bool HasPossibleMoves() => TryFindTap(out _);

        /// <summary>같은 색 이웃이 있어 탭으로 터뜨릴 수 있는 첫 <paramref name="position"/>을 찾는다.</summary>
        internal bool TryFindTap(out GridPos position)
        {
            position = default;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    string id = GetBlockIdAt(new GridPos(x, y));
                    if (id == null || !GetCell(new GridPos(x, y)).Block.GetInputType().HasFlag(InputType.Touch))
                    {
                        continue;
                    }

                    // 실제 탭 판정처럼 시작 블럭만 Touch가 필요하며 연결 대상은 색상으로 판정합니다.
                    // 조작 가능한 블럭이 쌍의 오른쪽/위쪽에 있을 수도 있으므로 네 방향을 확인합니다.
                    for (int i = 0; i < _adjacentDirs.Length; i++)
                    {
                        if (id == GetBlockIdAt(new GridPos(x, y) + _adjacentDirs[i]))
                        {
                            position = new GridPos(x, y);
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary> 가능한 조작이 없으면 재배치를 시도하고 실패 시 기존 배치를 복원합니다. </summary>
        private bool CheckAndShuffleIfNoMoves()
        {
            if (HasPossibleMoves())
            {
                return true;
            }

            List<Block> blocks = new List<Block>();
            List<GridPos> positions = new List<GridPos>();

            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    PuzzleCell cell = GetCell(new GridPos(x, y));
                    if ((cell != null && cell.Block != null) && (cell.CellType == CellType.Normal || cell.CellType == CellType.Generator))
                    {
                        blocks.Add(cell.Block);
                        positions.Add(new GridPos(x, y));
                    }
                }
            }

            if (blocks.Count == 0)
            {
                return false;
            }

            // 실패 시 원래 블럭 참조와 배치를 그대로 복원하여 뷰와 일치시킵니다.
            List<Block> originalBlocks = new List<Block>(blocks);
            int maxAttempts = 100;
            bool success = false;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                for (int i = blocks.Count - 1; i > 0; i--)
                {
                    int j = Random.Next(0, i + 1);
                    Block temp = blocks[i];
                    blocks[i] = blocks[j];
                    blocks[j] = temp;
                }

                for (int i = 0; i < positions.Count; i++)
                {
                    GetCell(positions[i]).Block = blocks[i];
                }

                if (HasPossibleMoves())
                {
                    success = true;
                    break;
                }
            }

            if (!success)
            {
                for (int i = 0; i < positions.Count; i++)
                {
                    GetCell(positions[i]).Block = originalBlocks[i];
                }
                return false;
            }

            uint shuffleOrder = _currentOrderIndex++;
            foreach (GridPos pos in positions)
            {
                PuzzleCell cell = GetCell(pos);
                AddView(new BoardViewAction
                {
                    type = ViewType.Create,
                    position = pos,
                    blockData = cell.Block
                }, shuffleOrder);
            }
            return true;
        }
    }
}
