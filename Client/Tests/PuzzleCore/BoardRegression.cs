using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Battle.Pivot;
using Puzzle.Core;

/// <summary>Unity 없이 실제 보드 모델에서 시간 경계, 자동 연쇄 복구와 연출 목록의 소유권을 검증한다.</summary>
internal static class BoardRegression
{
    /// <summary>세 모드 판정을 확인한다. <paramref name="args"/>로 로비 밸런스 측정이나 서버 검사용 대전 기록 생성을 선택한다.</summary>
    private static void Main(string[] args)
    {
        if (args.Length > 0 && (args[0] == "--balance-cases" || args[0] == "--balance-routes"))
        {
            bool routes = args[0] == "--balance-routes";
            if (args.Length < 2 || args.Length > 3 || (routes && args.Length != 2))
            {
                Console.Error.WriteLine("--balance-cases MD경로 [그룹또는ID,...] 또는 --balance-routes 기준문서");
                Environment.ExitCode = 1;
                return;
            }
            try
            {
                LobbyBalance.RunCases(args[1], args.Length == 3 ? args[2] : "all", routes);
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(error.Message);
                Environment.ExitCode = 1;
            }
            return;
        }
        if (args.Length > 0 && args[0] == "--balance-review")
        {
            if (args.Length > 2)
            {
                throw new ArgumentException("--balance-review 뒤에는 기준 문서 경로 하나만 지정합니다.");
            }
            LobbyBalance.Run(args.Length == 2 ? args[1] : Path.Combine("Client", "docs", "LOBBY-TEST.md"));
            return;
        }
        if (args.Length == 1 && args[0] == "--balance")
        {
            LobbyBalance.Run();
            return;
        }
        if (args.Length == 1 && args[0] == "--league-match")
        {
            WriteLeagueMatch();
            return;
        }
        foreach (PuzzleType type in new[] { PuzzleType.ThreeMatch, PuzzleType.Link, PuzzleType.TapMatch })
        {
            CheckBattleBlocks(type);
            CheckInitialFill(type);
            CheckSpawnOrigins(type);
            CheckNoMoves(type);
            CheckActionBuffers(type);
            CheckFinalTick(type, GameMode.Stage, false);
            CheckFinalTick(type, GameMode.Battle, false);
            CheckFinalTick(type, GameMode.Battle, true);
        }
        Console.WriteLine("대전 세 모드의 기본 블럭과 특수 블럭 차단 검증 통과");
        CheckLocalSwaps();
        CheckBlockFactory();
        CheckDelayedScores();
        CheckOpeningRewards(false);
        CheckOpeningRewards(true);
        CheckReplayCompatibility();
        CheckBattleScore();
        ThreeMatchPuzzleBoard board = new ThreeMatchPuzzleBoard();
        CheckCascade(board, 1, GameMode.Stage);
        CheckCascade(board, 2, GameMode.Stage);
        CheckCascade(board, 1, GameMode.Battle);
        Console.WriteLine("무제한 스테이지 복구 실패, 교환 탐색, 블럭 생성과 연출 버퍼 검증 통과");
        DefenseRegression.Run();
        DefenseRouteRegression.Run();
        CardRegression.Run();
        LocalizationRegression.Run();
        Console.WriteLine("문구 표의 언어·폰트 팩 규칙과 잘못된 표 거부 검증 통과");
        Console.WriteLine("방어 판정의 실시간·재계산 일치와 기록 변조 검출 검증 통과");
        Console.WriteLine("초기 배치·연쇄·피벗·리플레이 호환, 마지막 틱, 연출 목록과 재초기화 검증 통과");
    }

    /// <summary>표준 입력의 내 기록과 상대 기록을 실제 클라이언트 전투로 재생해 서버 제출용 기록을 만든다.</summary>
    private static void WriteLeagueMatch()
    {
        JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
        ReplayData[] records = JsonSerializer.Deserialize<ReplayData[]>(Console.In.ReadToEnd(), options);
        ReplayData mine = records[0];
        ReplayData opponent = records[1];
        using ReplayRunner player = OpenReplay(mine, options);
        using ReplayRunner rival = OpenReplay(opponent, options);
        string xml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "BattleScoreRules.xml"));
        if (!BattleScoreRules.TryParse(xml, out BattleScoreRules scoring, out string error))
        {
            throw new InvalidDataException(error);
        }
        BattleSimulation battle = new BattleSimulation(player, rival, mine.playerDefense, opponent.playerDefense, scoring.Defense);
        for (int frame = 0; frame < GameSpec.BattleFrameCount; frame++)
        {
            battle.Advance();
        }
        mine.opponentRecordId = opponent.recordId;
        mine.opponentInputHash = opponent.ComputeInputHash();
        mine.opponentDefense = opponent.playerDefense;
        mine.playerFieldSummons = battle.PlayerFieldSummons;
        mine.opponentFieldSummons = battle.OpponentFieldSummons;
        mine.playerFieldResult = battle.PlayerField.Result;
        mine.opponentFieldResult = battle.OpponentField.Result;
        mine.hasDefenseResult = true;
        Console.WriteLine(JsonSerializer.Serialize(mine, options));
    }

    /// <summary>테스트 데이터의 <paramref name="record"/>에 맞는 규칙과 맵을 <paramref name="options"/>로 읽어 재생한다.</summary>
    private static ReplayRunner OpenReplay(ReplayData record, JsonSerializerOptions options)
    {
        string rule = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, record.ruleAddress + ".json"));
        GameRuleContainer data = JsonSerializer.Deserialize<GameRuleContainer>(rule, options);
        string map = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Stage.json"));
        StageData stage = JsonSerializer.Deserialize<StageData>(map, options);
        GameSpec spec = ReplayRunner.BuildSpec(record, data.rule, data.blocks, stage);
        spec.RuleFingerprint = record.ruleFingerprint;
        spec.pivotSettings = data.pivotSettings.CopyValidated();
        ReplayRunner runner = ReplayRunner.TryCreate(record, spec, out string error);
        if (runner == null)
        {
            throw new InvalidDataException(error);
        }
        return runner;
    }

    /// <summary>실제 <paramref name="type"/> 규칙과 대전 맵을 로드하고 특수 블럭 유입 경로를 검사한다.</summary>
    private static void CheckBattleBlocks(PuzzleType type)
    {
        JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true };
        string file = type == PuzzleType.Link ? "LinkMatchRule.json" : type + "Rule.json";
        GameRuleContainer data = JsonSerializer.Deserialize<GameRuleContainer>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file)), options);
        GameSpec spec = new GameSpec
        {
            mode = GameMode.Battle,
            rule = data.rule,
            blocks = data.blocks,
            stageData = JsonSerializer.Deserialize<StageData>(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Stage.json")), options)
        };
        if (spec.rule.puzzleType != type || spec.blocks.Count != 5 || !spec.HasOnlyBasicBattleBlocks())
        {
            throw new Exception($"{type} 대전용 기본 블럭 규칙 오류");
        }
        IPuzzleBoard board = CreateBoard(type);
        board.Initialize(spec);
        foreach (CellData cell in spec.stageData.cells)
        {
            Block block = board.GetCell(new GridPos(cell.x, cell.y)).Block;
            if (block == null || block.HasGimmicks || spec.GetBlock(block.GetBlockId()) == null)
            {
                throw new Exception($"{type} 대전 초기 보드에 기본 블럭 외의 데이터가 있습니다.");
            }
        }

        BlockData first = spec.blocks[0];
        first.gimmickIds = new List<string> { "Bomb" };
        bool accepted = spec.HasOnlyBasicBattleBlocks();
        first.gimmickIds = null;
        spec.blocks.Add(new BlockData { blockId = "200-1", destroyType = first.destroyType, life = 1 });
        accepted |= spec.HasOnlyBasicBattleBlocks();
        spec.blocks.RemoveAt(spec.blocks.Count - 1);
        CellData generator = spec.stageData.cells.Find(cell => cell.generator_block_ids != null && cell.generator_block_ids.Count > 0);
        generator.generator_block_ids.Add("200-1");
        accepted |= spec.HasOnlyBasicBattleBlocks();
        generator.generator_block_ids.Remove("200-1");
        generator.block_id = "200-1";
        if (accepted || spec.HasOnlyBasicBattleBlocks())
        {
            throw new Exception($"{type} 대전에 특수 블럭이 허용되었습니다.");
        }
    }

    /// <summary><paramref name="type"/>의 <paramref name="rows"/>행을 아래부터 채운다. <paramref name="generate"/>가 참이면 각 칸은 같은 색만 다시 생성한다.</summary>
    private static GameSpec CreateSpec(PuzzleType type, bool generate, params string[] rows)
    {
        GameSpec spec = new GameSpec
        {
            randomSeed = 42,
            rule = new RuleData
            {
                puzzleType = type,
                boardShape = type == PuzzleType.Link ? BoardShape.Hexagon : BoardShape.Quadrangle
            },
            stageData = new StageData { stage_width = 3, stage_height = rows.Length, cells = new List<CellData>() },
            blocks = new List<BlockData>()
        };
        foreach (string id in new[] { "A", "B" })
        {
            spec.blocks.Add(new BlockData { blockId = id, inputType = new List<string> { "Swap", "Touch", "Link" } });
        }
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                string id = rows[y][x].ToString();
                spec.stageData.cells.Add(new CellData
                {
                    x = x,
                    y = y,
                    block_id = id,
                    cell_type = (int)(generate ? CellType.Generator : CellType.Normal),
                    generator_block_ids = generate ? new List<string> { id } : null
                });
            }
        }
        return spec;
    }

    /// <summary><paramref name="type"/>에 맞는 빈 보드를 만든다.</summary>
    private static IPuzzleBoard CreateBoard(PuzzleType type)
    {
        return type switch
        {
            PuzzleType.ThreeMatch => new ThreeMatchPuzzleBoard(),
            PuzzleType.Link => new LinkPuzzleBoard(),
            _ => new TapMatchPuzzleBoard()
        };
    }

    /// <summary><paramref name="type"/>에서 한 열에 생성기가 둘일 때 각 낙하 액션이 담당 생성기 좌표와 아래부터의 순번을 기록하는지 확인한다.</summary>
    private static void CheckSpawnOrigins(PuzzleType type)
    {
        GameSpec spec = CreateSpec(type, true, "ABA", "BAB", "BAB", "ABA");
        spec.UseLegacyOpening = true;
        foreach (CellData cell in spec.stageData.cells)
        {
            cell.block_id = "Unknown";
            cell.cell_type = (int)(cell.y % 2 == 1 ? CellType.Generator : CellType.Normal);
        }
        IPuzzleBoard board = CreateBoard(type);
        board.Initialize(spec);
        board.FixedUpdate();
        HashSet<GridPos> filled = new HashSet<GridPos>();
        foreach (BoardViewAction action in board.FetchActions())
        {
            if (action.type != ViewType.CreateAndFall)
            {
                continue;
            }
            GridPos target = action.targetPosition;
            int generatorY = target.Y < 2 ? 1 : 3;
            if (action.position.X != target.X || action.position.Y != generatorY ||
                action.spawnIndex != target.Y % 2 || !filled.Add(target))
            {
                throw new InvalidOperationException($"{type} 생성 낙하 경로 오류 ({action.position.X}, {action.position.Y}) → ({target.X}, {target.Y})");
            }
        }
        if (filled.Count != spec.stageData.cells.Count)
        {
            throw new InvalidOperationException($"{type} 생성 낙하 누락 {spec.stageData.cells.Count - filled.Count}개");
        }
    }

    /// <summary><paramref name="type"/> 보드의 미등록 블럭을 보충하고 구형 첫 틱과 같은 배치가 나오는지 확인한다.</summary>
    private static void CheckInitialFill(PuzzleType type)
    {
        GameSpec spec = CreateSpec(type, true, "AAA", "BBB");
        spec.stageData.cells[1].block_id = "Unknown";
        IPuzzleBoard board = CreateBoard(type);
        board.Initialize(spec);
        if (board.FetchActions().Count != 0 || board.Objective.TotalDestroyedBlocks != 0)
        {
            throw new InvalidOperationException($"{type} 초기화 중 연출 또는 제거 발생");
        }
        GameSpec legacy = CreateSpec(type, true, "AAA", "BBB");
        legacy.stageData.cells[1].block_id = "Unknown";
        legacy.UseLegacyOpening = true;
        IPuzzleBoard old = CreateBoard(type);
        old.Initialize(legacy);
        if (old.GetCell(new GridPos(1, 0)).Block != null)
        {
            throw new InvalidOperationException($"{type} 구형 빈칸 보충 시점 오류");
        }
        old.FixedUpdate();
        foreach (CellData cell in spec.stageData.cells)
        {
            GridPos pos = new GridPos(cell.x, cell.y);
            Block block = board.GetCell(pos).Block;
            if (block == null || block.State != BlockState.Idle || block.GetBlockId() != old.GetCell(pos).Block.GetBlockId())
            {
                throw new InvalidOperationException($"{type} 초기 배치 불일치");
            }
        }
    }

    /// <summary><paramref name="type"/>에 입력할 수 없는 배치가 무제한 스테이지에서만 즉시 종료되는지 확인한다.</summary>
    private static void CheckNoMoves(PuzzleType type)
    {
        IPuzzleBoard board = CreateBoard(type);
        GameSpec spec = CreateSpec(type, false, "ABA");
        spec.stageData.cells[1].cell_type = (int)CellType.Lock;
        spec.rule.objectives = new List<ObjectiveData> { new ObjectiveData { type = ObjectiveType.Score, count = 10 } };
        board.Initialize(spec);
        board.FixedUpdate();
        if (board.State != BoardState.Finish || !board.Objective.HasNoMoves || board.Objective.CurrentScore != 0 ||
            board.FetchActions().Count != 0)
        {
            throw new InvalidOperationException($"{type} 무제한 스테이지 복구 실패 처리 오류");
        }
        spec.rule.timeLimit = 1;
        board.Initialize(spec);
        board.FixedUpdate();
        if (board.State != BoardState.Waiting || board.Objective.HasNoMoves)
        {
            throw new InvalidOperationException($"{type} 제한 시간 스테이지 조기 중단");
        }
        spec.mode = GameMode.Battle;
        board.Initialize(spec);
        for (int tick = 1; tick < GameSpec.BattleFrameCount; tick++)
        {
            board.FixedUpdate();
        }
        if (board.State != BoardState.Waiting || board.Objective.HasNoMoves)
        {
            throw new InvalidOperationException($"{type} 대전 조기 중단");
        }
        board.FixedUpdate();
        if (board.State != BoardState.Finish)
        {
            throw new InvalidOperationException($"{type} 대전 종료 틱 오류");
        }
    }

    /// <summary><paramref name="type"/>의 연출 버퍼를 교환해도 보관 중인 목록과 액션 값이 변하지 않는지 확인한다.</summary>
    private static void CheckActionBuffers(PuzzleType type)
    {
        IPuzzleBoard board = CreateBoard(type);
        board.Initialize(CreateSpec(type, false, "AAB", "BBA"));
        BoardViewAction action = new BoardViewAction { type = ViewType.Move };
        board.AddView(action, 1);
        IReadOnlyList<BoardViewAction> snapshot = board.FetchActions();
        List<BoardViewAction> buffer = new List<BoardViewAction>();
        List<BoardViewAction> first = buffer;
        board.AddView(action, 2);
        board.AddView(action, 0);
        board.SwapActions(ref buffer);
        if (buffer.Count != 2 || buffer[0].orderIndex != 0 || buffer[1].orderIndex != 2)
        {
            throw new InvalidOperationException($"{type} 액션 값 또는 정렬 오류");
        }
        board.AddView(action, 3);
        board.SwapActions(ref buffer);
        if (!ReferenceEquals(first, buffer) || buffer.Count != 1 || buffer[0].orderIndex != 3 ||
            snapshot.Count != 1 || snapshot[0].orderIndex != 1)
        {
            throw new InvalidOperationException($"{type} 연출 버퍼 소유권 오류");
        }
        board.SwapActions(ref buffer);
        if (buffer.Count != 0)
        {
            throw new InvalidOperationException($"{type} 이전 연출 재사용 오류");
        }
    }

    /// <summary>3×3의 두 색 배치에서 실제 교환으로 완성되는 모든 행·열을 두 칸 주변 검사와 대조한다.</summary>
    private static void CheckLocalSwaps()
    {
        ThreeMatchPuzzleBoard board = new ThreeMatchPuzzleBoard();
        GameSpec spec = CreateSpec(PuzzleType.ThreeMatch, false, "ABA", "BAB", "ABA");
        board.Initialize(spec);
        Block[] blocks = new Block[9];
        GridPos[] positions = new GridPos[9];
        for (int mask = 0; mask < 512; mask++)
        {
            for (int i = 0; i < 9; i++)
            {
                positions[i] = new GridPos(i % 3, i / 3);
                blocks[i] = new Block(spec.blocks[(mask >> i) & 1]);
                board.GetCell(positions[i]).Block = blocks[i];
            }
            if (HasFullLine(blocks))
            {
                continue;
            }
            bool expected = false;
            for (int i = 0; i < 9 && !expected; i++)
            {
                for (int j = i + 1; j < 9 && !expected; j++)
                {
                    if (GridPos.IsAdjacentSquare(positions[i], positions[j]))
                    {
                        (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
                        expected = HasFullLine(blocks);
                        (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
                    }
                }
            }
            if (board.HasPossibleMoves() != expected)
            {
                throw new InvalidOperationException($"교환 탐색 불일치 {mask}");
            }
            for (int i = 0; i < 9; i++)
            {
                if (board.GetCell(positions[i]).Block != blocks[i])
                {
                    throw new InvalidOperationException($"교환 탐색 후 배치 변경 {mask}");
                }
            }
        }
    }

    /// <summary><paramref name="blocks"/>의 세 행과 세 열을 전부 검사한다.</summary>
    private static bool HasFullLine(Block[] blocks)
    {
        for (int i = 0; i < 3; i++)
        {
            int row = i * 3;
            string horizontal = blocks[row].GetBlockId();
            string vertical = blocks[i].GetBlockId();
            if ((horizontal == blocks[row + 1].GetBlockId() && horizontal == blocks[row + 2].GetBlockId()) ||
                (vertical == blocks[i + 3].GetBlockId() && vertical == blocks[i + 6].GetBlockId()))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>같은 ID인 다른 정의의 조작 권한과 같은 정의의 기믹 인스턴스가 섞이지 않는지 확인한다.</summary>
    private static void CheckBlockFactory()
    {
        PuzzleBlockFactory factory = new PuzzleBlockFactory();
        BlockData normal = new BlockData { blockId = "A", inputType = new List<string> { "touch" } };
        BlockData bomb = new BlockData { blockId = "A", inputType = new List<string> { "Swap", "Link" },
            gimmickIds = new List<string> { "Bomb" } };
        Block first = factory.Create(bomb);
        Block second = factory.Create(bomb);
        Block plain = factory.Create(normal);
        if (plain.HasGimmicks || plain.GetInputType() != InputType.Touch ||
            second.GetInputType() != (InputType.Swap | InputType.Link) ||
            !first.HasGimmicks || !second.HasGimmicks || first.Gimmicks[0] == second.Gimmicks[0])
        {
            throw new InvalidOperationException("블럭별 기믹 또는 조작 플래그 분리 오류");
        }
    }

    /// <summary><paramref name="legacy"/>에 맞춰 첫 자동 파괴와 그 뒤 직접 교환의 점수·피벗을 구분한다.</summary>
    private static void CheckOpeningRewards(bool legacy)
    {
        GameSpec spec = CreateSpec(PuzzleType.ThreeMatch, false, "AAB", "BBA", "AAA");
        spec.mode = GameMode.Battle;
        spec.UseLegacyOpening = legacy;
        ThreeMatchPuzzleBoard board = new ThreeMatchPuzzleBoard();
        board.Initialize(spec);
        PivotSettings settings = new PivotSettings();
        using BattlePivotSession pivot = new BattlePivotSession(board, spec.mode, settings);
        for (int i = 0; i < 3; i++)
        {
            board.FixedUpdate();
            pivot.AdvanceAfterBoardTick();
        }
        int counted = legacy ? 3 : 0;
        if (board.State != BoardState.Waiting || board.Objective.TotalDestroyedBlocks != 3 ||
            board.Objective.CurrentScore != counted * 10 || board.Objective.ComboCount != 0 ||
            pivot.Mode.GaugeUnits != counted * settings.ChargePerBlockUnits || board.FetchActions().Count != 3)
        {
            throw new InvalidOperationException($"초기 제거와 보상 오류 (구형={legacy})");
        }
        board.Input(new GridPos(2, 0));
        board.Input(new GridPos(2, 1));
        board.InputEnd();
        board.FixedUpdate();
        pivot.AdvanceAfterBoardTick();
        if (board.Objective.CurrentScore != (counted + 6) * 10 || board.Objective.TotalPlayerMatches != 1 ||
            pivot.Mode.GaugeUnits != (counted + 6) * settings.ChargePerBlockUnits)
        {
            throw new InvalidOperationException($"첫 직접 교환의 보상 오류 (구형={legacy})");
        }
    }

    /// <summary>교환과 낙하 연쇄를 한꺼번에 꺼내도 두 파괴 그룹의 득점과 콤보가 따로 남는지 확인한다.</summary>
    private static void CheckDelayedScores()
    {
        GameSpec spec = CreateSpec(PuzzleType.ThreeMatch, true, "AAB", "BBA");
        spec.mode = GameMode.Battle;
        foreach (CellData cell in spec.stageData.cells)
        {
            cell.generator_block_ids[0] = "A";
        }
        ThreeMatchPuzzleBoard board = new ThreeMatchPuzzleBoard();
        board.Initialize(spec);
        board.FixedUpdate();
        board.Input(new GridPos(2, 0));
        board.Input(new GridPos(2, 1));
        board.InputEnd();
        for (int tick = 0; tick < 3; tick++)
        {
            board.FixedUpdate();
        }
        Dictionary<uint, int> gains = new Dictionary<uint, int>();
        foreach (BoardViewAction action in board.FetchActions())
        {
            if (action.type != ViewType.Destroy)
            {
                continue;
            }
            if (action.score.PlayerMatches != 1 || action.score.Combo != 1 || action.score.Fever || action.expanded)
            {
                throw new InvalidOperationException("연쇄가 첫 조작의 콤보를 바꿨습니다.");
            }
            gains.TryGetValue(action.frame, out int total);
            gains[action.frame] = total + action.score.Gain;
        }
        if (gains.Count != 2 || gains.ContainsValue(0) || board.Objective.CurrentScore != 120)
        {
            throw new InvalidOperationException($"연쇄 득점 누락. 파괴 그룹 {gains.Count}, 합계 {board.Objective.CurrentScore}");
        }
        foreach (int gain in gains.Values)
        {
            if (gain != 60)
            {
                throw new InvalidOperationException($"연쇄 득점이 다른 파괴 그룹에 합산됐습니다. {gain}");
            }
        }
        Console.WriteLine("3매치 교환·낙하 연쇄의 지연 재생 득점 검증 통과");
    }

    /// <summary>생존 정찰병 감점, 0점 하한과 동점 시 생존 수·퍼즐 점수 순의 판정을 확인한다.</summary>
    private static void CheckBattleScore()
    {
        int penalty = 300;
        BattleScore clean = new BattleScore(3000, 0, penalty);
        BattleScore leaky = new BattleScore(5000, 10, penalty);
        BattleScore floored = new BattleScore(600, 3, penalty);
        BattleScore overrun = new BattleScore(100, int.MaxValue, penalty);
        if (clean.FinalScore != 3000 || leaky.FinalScore != 2000 || leaky.Penalty != 3000 || clean.CompareTo(leaky) <= 0 ||
            floored.FinalScore != 0 || overrun.FinalScore != 0 || overrun.Penalty != int.MaxValue)
        {
            throw new InvalidOperationException("생존 감점 또는 최종 점수 하한 오류");
        }
        // 최종 점수가 같으면 적게 남긴 쪽, 생존 수도 같으면 퍼즐 점수가 높은 쪽이 이긴다.
        BattleScore fewer = new BattleScore(200, 1, penalty);
        BattleScore higher = new BattleScore(500, 3, penalty);
        if (fewer.CompareTo(floored) <= 0 || floored.CompareTo(fewer) >= 0 || floored.CompareTo(higher) <= 0 ||
            floored.CompareTo(new BattleScore(600, 3, penalty)) != 0)
        {
            throw new InvalidOperationException("동점 판정 순서 오류");
        }
    }

    /// <summary>현재 대전의 종료 시점과 득점 규칙을 검사하고 구형 90초 기록은 재생용으로만 인정한다.</summary>
    private static void CheckReplayCompatibility()
    {
        if (GameSpec.BattleDurationSeconds != 60 || GameSpec.BattleFrameCount != 3000 || BattleDefenseRules.StopFrame != 2750)
        {
            throw new InvalidOperationException("대전 60초 종료 또는 소환 55초 중단 시점 오류");
        }
        ReplayData replay = new ReplayData
        {
            mode = GameMode.Battle, formatVersion = ReplayData.CurrentFormatVersion,
            numericRuleVersion = 2, comboRuleVersion = ReplayData.CurrentComboRuleVersion,
            timeLimit = GameSpec.BattleDurationSeconds, frameCount = GameSpec.BattleFrameCount,
            inputs = new List<InputRecord>(), inputEnds = new List<InputEndRecord>(),
            stageAddress = "Stage", ruleAddress = "ThreeMatchRule", restoresBlockedLinks = true,
            pivotSettings = new PivotSettings()
        };
        if (!replay.IsCompleteBattleRecord() || replay.HasCompatibleBattleRules(replay.pivotSettings, PuzzleType.ThreeMatch) ||
            !replay.HasCompatibleBattleRules(replay.pivotSettings, PuzzleType.Link) ||
            !replay.HasCompatibleBattleRules(replay.pivotSettings, PuzzleType.TapMatch))
        {
            throw new InvalidOperationException("이전 득점 규칙의 대전 호환 오류");
        }
        replay.numericRuleVersion = ReplayData.CurrentNumericRuleVersion;
        if (!replay.HasCompatibleBattleRules(replay.pivotSettings, PuzzleType.ThreeMatch))
        {
            throw new InvalidOperationException("현재 3매치 기록의 대전 호환 오류");
        }
        replay.timeLimit = 90;
        if (replay.IsCompleteBattleRecord())
        {
            throw new InvalidOperationException("제한 시간과 틱 수가 다른 기록을 허용함");
        }
        replay.frameCount = 4500;
        if (!replay.IsCompleteBattleRecord() || replay.HasCompatibleBattleRules(replay.pivotSettings, PuzzleType.ThreeMatch))
        {
            throw new InvalidOperationException("구형 90초 기록의 완주 또는 상대 판정 오류");
        }
    }

    /// <summary><paramref name="type"/> 보드에 <paramref name="mode"/>의 마지막 틱 입력을 주고 <paramref name="legacy"/> 여부에 맞는 점수를 검사한다.</summary>
    private static void CheckFinalTick(PuzzleType type, GameMode mode, bool legacy)
    {
        IPuzzleBoard board = CreateBoard(type);
        GameSpec spec = type == PuzzleType.ThreeMatch
            ? CreateSpec(type, false, "AAB", "BBA")
            : CreateSpec(type, false, "AAA", "AAA");
        spec.mode = mode;
        spec.rule.timeLimit = 60;
        spec.UseLegacyFinalTickScoring = legacy;
        board.Initialize(spec);
        using BattlePivotSession pivot = new BattlePivotSession(board, mode, new PivotSettings { Capacity = 1 });
        pivot.Mode.AdvanceTick(10);
        int ticks = mode == GameMode.Stage ? 60 * GameSpec.LogicFramesPerSecond : GameSpec.BattleFrameCount;
        for (int i = 1; i < ticks; i++)
        {
            board.FixedUpdate();
        }
        if (board.State != BoardState.Waiting || board.Objective.CurrentScore != 0)
        {
            throw new InvalidOperationException($"{type} 마지막 입력 전 상태 오류");
        }
        if (type == PuzzleType.ThreeMatch)
        {
            board.Input(new GridPos(2, 0));
            board.Input(new GridPos(2, 1));
        }
        else
        {
            board.Input(new GridPos(0, 0));
            board.Input(new GridPos(1, 0));
            board.Input(new GridPos(2, 0));
        }
        board.InputEnd();
        board.FixedUpdate();
        pivot.AdvanceAfterBoardTick();
        if (pivot.FieldActive != (mode == GameMode.Battle) || !pivot.Mode.IsStopped)
        {
            throw new InvalidOperationException("마지막 틱의 피벗 판정과 세션 종료 순서 오류");
        }
        int expected = type == PuzzleType.Link ? 30 : 60;
        if (legacy && type != PuzzleType.TapMatch)
        {
            expected = 0;
        }
        if (board.State != BoardState.Finish || board.Objective.CurrentScore != expected)
        {
            throw new InvalidOperationException($"{mode} {type} 구형={legacy} 마지막 틱 점수 오류");
        }
        IReadOnlyList<BoardViewAction> actions = board.FetchActions();
        int displayed = 0;
        foreach (BoardViewAction action in actions)
        {
            displayed += action.score.Gain;
        }
        if (displayed != expected)
        {
            throw new InvalidOperationException($"{type} 마지막 틱의 연출과 판정 점수가 다릅니다.");
        }
        IReadOnlyList<BoardViewAction> empty = board.FetchActions();
        if (empty.Count != 0 || !ReferenceEquals(empty, board.FetchActions()) || (expected > 0 && actions.Count == 0))
        {
            throw new InvalidOperationException($"{type} 연출 목록 분리 또는 빈 목록 재사용 실패");
        }
    }

    /// <summary><paramref name="board"/>를 <paramref name="height"/>행으로 초기화해 <paramref name="mode"/>에 따른 32회 연쇄 경계를 검사한다.</summary>
    private static void CheckCascade(ThreeMatchPuzzleBoard board, int height, GameMode mode)
    {
        string[] rows = height == 1 ? new[] { "AAA" } : new[] { "AAA", "BBB" };
        GameSpec spec = CreateSpec(PuzzleType.ThreeMatch, true, rows);
        spec.mode = mode;
        board.Initialize(spec);
        for (int match = 1; match <= 32; match++)
        {
            board.FixedUpdate();
            if (board.State != BoardState.Falling || board.HasUnresolvableCascade)
            {
                throw new InvalidOperationException($"{mode} {match}번째 연쇄 조기 중단");
            }
            board.FixedUpdate();
        }
        int score = board.Objective.CurrentScore;
        board.FixedUpdate();
        if (mode == GameMode.Battle)
        {
            if (board.State != BoardState.Falling || board.Objective.TotalDestroyedBlocks != 33 * 3 * height ||
                board.Objective.CurrentScore != 0)
            {
                throw new InvalidOperationException("배틀에서 33번째 연쇄 누락");
            }
            return;
        }
        BoardState expected = height == 1 ? BoardState.Finish : BoardState.Waiting;
        if (board.State != expected || board.HasUnresolvableCascade != (height == 1) || score != 0 || board.Objective.CurrentScore != 0)
        {
            throw new InvalidOperationException($"반복 연쇄 처리 오류 ({height}행)");
        }
    }
}
