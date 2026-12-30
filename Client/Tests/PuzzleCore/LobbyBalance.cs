using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Board = LobbyDefenseBoard;

/// <summary>같은 시드와 골드 예산으로 로비의 실제 뽑기·배치·전투를 반복해 단계별 난이도를 비교한다.</summary>
internal static partial class LobbyBalance
{
    private const int Samples = 200;

    /// <summary>실행 폴더에서 카드·스테이지·비용 규칙을 함께 준비한다.</summary>
    private static LobbyStageRules LoadRules()
    {
        string dir = AppContext.BaseDirectory;
        if (!LobbyUnit.TryInitialize(File.ReadAllText(Path.Combine(dir, "LobbyUnitCatalog.xml")), out string error) ||
            !LobbyStageRules.TryParse(File.ReadAllText(Path.Combine(dir, "LobbyStageRules.xml")), out LobbyStageRules rules, out error) ||
            !SpendingCosts.TryParse(File.ReadAllText(Path.Combine(dir, "SpendingCosts.xml")), out SpendingCosts costs, out error))
        {
            throw new InvalidDataException(error);
        }
        costs.Apply();
        return rules;
    }

    /// <summary>두 가지 수입 조건을 측정하고 <paramref name="baseline"/>이 있으면 고정 배치와 함께 문서 기준값을 대조한다.</summary>
    internal static void Run(string baseline = null)
    {
        LobbyStageRules rules = LoadRules();
        SpendingCosts costs = SpendingCosts.Current;
        List<string> rows = new List<string>();
        ulong gold = 0;
        Console.WriteLine($"시드 1~{Samples}, 각 단계 독립 실행, 웨이브 시간은 성공 시드의 중앙값");
        Console.WriteLine("단계 정찰병 병사 호위병 | 방어만(보유/성공/웨이브초) | 퍼즐 병행(보유/성공/웨이브초)");
        for (int stage = 1; stage <= 20; stage++)
        {
            string defense = Measure(rules, stage, gold);
            string puzzle = Measure(rules, stage, gold + (ulong)(stage - 1) * costs.FirstRoundGold);
            Console.WriteLine($"{stage,2} {rules.GetHealth(Board.EnemyKind.Scout, stage),4} " +
                $"{rules.GetHealth(Board.EnemyKind.Soldier, stage),4} {rules.GetHealth(Board.EnemyKind.Guard, stage),4} | {defense} | {puzzle}");
            rows.Add($"| {stage}단계 | {defense.Replace(" ", "")} | {puzzle.Replace(" ", "")} |");
            gold += (ulong)rules.GetEnemyCount(stage) * rules.KillGold + rules.GetStage(stage).FirstClearGold;
        }
        if (baseline != null)
        {
            DefenseRouteRegression.ReviewLayouts(rules, rows, baseline);
        }
    }

    /// <summary><paramref name="rules"/>의 <paramref name="stage"/> 단계를 <paramref name="gold"/> 골드로 독립 실행한다.
    /// 같은 카드로 세 배치 중 한 번이라도 성공한 시드와 첫 성공 때의 웨이브당 시간 중앙값을 센다.</summary>
    private static string Measure(LobbyStageRules rules, int stage, ulong gold)
    {
        SampleResult result = Simulate(rules, new Scenario(stage, 1, Samples, gold, -1, []));
        return $"{result.Cards,3}/{result.Wins,3}/{result.Median,4}";
    }

    /// <summary><paramref name="rules"/>에서 <paramref name="scenario"/>의 시드마다 같은 덱으로 배치를 시험하고 첫 성공에서 멈춘다.</summary>
    private static SampleResult Simulate(LobbyStageRules rules, Scenario scenario)
    {
        int wins = 0;
        int count = 0;
        int breaches = 0;
        int timeouts = 0;
        int[] seconds = new int[scenario.Samples];
        int first = Math.Max(0, scenario.Layout);
        int last = scenario.Layout < 0 && scenario.Stage > 1 ? 2 : first;
        for (int offset = 0; offset < scenario.Samples; offset++)
        {
            for (int layout = first; layout <= last; layout++)
            {
                Board board = new Board(rules, scenario.Seed + offset, null);
                board.Save.Stage = scenario.Stage;
                board.Save.Gold = scenario.Gold;
                int drawn = 0;
                while (board.Gold >= SpendingCosts.Current.CardDrawGold && board.FreeCardSlots > 0)
                {
                    LobbyCard card = board.Draw();
                    if (card == null)
                    {
                        throw new InvalidOperationException("구매 가능한 카드 뽑기 실패");
                    }
                    if (scenario.Deck.Length > 0)
                    {
                        // 실제 뽑기의 보너스와 난수 소비 순서는 유지하고 종류만 대조군에 맞춘다.
                        card.UnitKey = scenario.Deck[drawn % scenario.Deck.Length];
                        if (!card.ResolveUnit())
                        {
                            throw new InvalidDataException(card.UnitKey);
                        }
                        // 종류를 교체한 실험 카드도 실제 신규 뽑기처럼 해당 종류의 최대 체력으로 시작한다.
                        card.Recover();
                    }
                    drawn++;
                }
                count = board.Cards.Count;
                Arrange(board, layout);
                while (!board.Finished && board.RemainingTime > 0)
                {
                    board.Tick();
                }
                if (board.Cleared)
                {
                    seconds[wins++] = board.IdleWaveSeconds;
                    break;
                }
                if (board.Save.Result == Board.StageResult.Breached)
                {
                    breaches++;
                }
                else if (board.Save.Result == Board.StageResult.TimedOut)
                {
                    timeouts++;
                }
                else
                {
                    throw new InvalidOperationException("종료 판정 누락");
                }
            }
        }
        string median = "-";
        if (wins > 0)
        {
            Array.Sort(seconds, 0, wins);
            double middle = (seconds[(wins - 1) / 2] + seconds[wins / 2]) / 2.0;
            median = FormattableString.Invariant($"{middle:0.#}");
        }
        return new SampleResult(count, wins, breaches, timeouts, median);
    }

    /// <summary><paramref name="board"/>의 20×10 기본 전장에서 <paramref name="layout"/>에 따라 첫 통로를 바꾸고 이후 위아래로 우회시킨다.</summary>
    private static void Arrange(Board board, int layout)
    {
        if (board.Width != 20 || board.Height != 10 || board.SpawnColumnCount != 3 || board.ExitColumnCount != 3)
        {
            throw new InvalidDataException("기본 전장 전용 배치입니다.");
        }
        if (board.Stage == 1)
        {
            Place(board, board.Cards.Single(card => card.UnitKey == "Prefab/LobbyTurtle"), 89);
            Place(board, board.Cards.Single(card => card.UnitKey == "Rabbit"), 69);
            Place(board, board.Cards.Single(card => card.UnitKey == "Trap"), 129);
            return;
        }
        int[] rows = layout switch
        {
            0 => [4, 3, 5, 6, 2, 7, 1, 8, 0],
            1 => [5, 3, 6, 2, 7, 1, 8, 0, 9],
            _ => [4, 5, 3, 6, 2, 7, 1, 8, 9]
        };
        int index = 0;
        foreach (LobbyCard card in board.Cards.Where(card => card.Unit.Role != Board.Piece.Trap))
        {
            int wall = index / 9;
            if (wall >= 7)
            {
                break;
            }
            int column = 4 + wall * 2;
            int row = rows[index % 9];
            if (wall > 0)
            {
                bool gapBelow = (wall % 2 == 0) == (layout == 0);
                row = gapBelow ? index % 9 : 9 - index % 9;
            }
            Place(board, card, column + board.Width * row);
            index++;
        }
        int[] visits = new int[board.Width * board.Height];
        board.TraceApproaches(false, visits, -1, null);
        foreach (LobbyCard trap in board.Cards.Where(card => card.Unit.Role == Board.Piece.Trap))
        {
            int best = -1;
            for (int cell = 0; cell < visits.Length; cell++)
            {
                if (visits[cell] > 0 && !board.IsSpawnCell(cell) && !board.HasUnit(cell) &&
                    (best < 0 || visits[cell] > visits[best]))
                {
                    best = cell;
                }
            }
            if (best < 0)
            {
                break;
            }
            Place(board, trap, best);
        }
    }

    /// <summary><paramref name="board"/>에서 <paramref name="card"/>를 <paramref name="cell"/>에 놓고 통로를 확인한다.</summary>
    private static void Place(Board board, LobbyCard card, int cell)
    {
        if (!board.PlaceCard(cell, card) || board.RouteLength < 0)
        {
            throw new InvalidOperationException($"배치 확인 필요 {card.UnitKey} {cell}");
        }
    }
}
