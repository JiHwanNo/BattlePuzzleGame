using System;
using System.Collections.Generic;
using Puzzle.Core;

/// <summary>Unity 없이 실제 보드 모델에서 시간 경계, 자동 연쇄 복구와 연출 목록의 소유권을 검증한다.</summary>
internal static class BoardRegression
{
    /// <summary>세 모드의 현재 규칙과 구형 배틀 판정을 확인하고 잘못된 결과는 예외로 알린다.</summary>
    private static void Main()
    {
        foreach (PuzzleType type in new[] { PuzzleType.ThreeMatch, PuzzleType.Link, PuzzleType.TapMatch })
        {
            CheckFinalTick(type, GameMode.Stage, false);
            CheckFinalTick(type, GameMode.Battle, false);
            CheckFinalTick(type, GameMode.Battle, true);
        }
        ThreeMatchPuzzleBoard board = new ThreeMatchPuzzleBoard();
        CheckCascade(board, 1, GameMode.Stage);
        CheckCascade(board, 2, GameMode.Stage);
        CheckCascade(board, 1, GameMode.Battle);
        Console.WriteLine("세 모드의 마지막 틱, 연출 목록, 반복 연쇄와 재초기화 검증 통과");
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

    /// <summary><paramref name="type"/> 보드에 <paramref name="mode"/>의 마지막 틱 입력을 주고 <paramref name="legacy"/> 여부에 맞는 점수를 검사한다.</summary>
    private static void CheckFinalTick(PuzzleType type, GameMode mode, bool legacy)
    {
        IPuzzleBoard board = type switch
        {
            PuzzleType.ThreeMatch => new ThreeMatchPuzzleBoard(),
            PuzzleType.Link => new LinkPuzzleBoard(),
            _ => new TapMatchPuzzleBoard()
        };
        GameSpec spec = type == PuzzleType.ThreeMatch
            ? CreateSpec(type, false, "AAB", "BBA")
            : CreateSpec(type, false, "AAA", "AAA");
        spec.mode = mode;
        spec.rule.timeLimit = 60;
        spec.UseLegacyFinalTickScoring = legacy;
        board.Initialize(spec);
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
            if (board.State != BoardState.Falling || board.Objective.CurrentScore <= score)
            {
                throw new InvalidOperationException("배틀에서 33번째 연쇄 누락");
            }
            return;
        }
        BoardState expected = height == 1 ? BoardState.Finish : BoardState.Waiting;
        if (board.State != expected || board.HasUnresolvableCascade != (height == 1) || board.Objective.CurrentScore != score)
        {
            throw new InvalidOperationException($"반복 연쇄 처리 오류 ({height}행)");
        }
    }
}
