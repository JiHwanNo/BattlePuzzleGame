using System;
using System.Collections.Generic;
using System.IO;
using Board = LobbyDefenseBoard;

/// <summary>로비의 단계별 측정과 고정 배치 결과를 리뷰용 Markdown 표와 대조한다.</summary>
internal static partial class DefenseRouteRegression
{
    /// <summary><paramref name="rules"/>의 고정 배치를 단계별 <paramref name="rows"/>에 더하고
    /// <paramref name="baseline"/>에서 첫 칸의 이름으로 기준 행을 찾는다.</summary>
    internal static void ReviewLayouts(LobbyStageRules rules, List<string> rows, string baseline)
    {
        rows.Add($"| 시작 카드 | {string.Join(" | ", CheckStarterTraps(rules))} |");
        rows.Add($"| 속성 트랩 | {string.Join(" | ", CheckElementTactics(rules))} |");
        rows.Add(MeasureBarrier(rules, "우회", 1, false));
        rows.Add(MeasureBarrier(rules, "중앙 개방", 5, false));
        rows.Add(MeasureBarrier(rules, "완전 봉쇄", 0, false));
        rows.Add(MeasureBarrier(rules, "재봉쇄", 0, true));

        string[] lines = File.ReadAllLines(baseline);
        int changes = 0;
        foreach (string row in rows)
        {
            string key = row.Split('|')[1].Trim();
            string expected = null;
            foreach (string line in lines)
            {
                string[] cells = line.Split('|');
                if (cells.Length < 3 || cells[0].Trim().Length != 0 || cells[1].Trim() != key)
                {
                    continue;
                }
                if (expected != null)
                {
                    throw new InvalidDataException($"기준 행 중복 {key}");
                }
                expected = line;
            }
            if (expected == null || expected.Replace(" ", "") != row.Replace(" ", ""))
            {
                Console.WriteLine(expected == null ? $"기준 누락 {key}" : $"기준 {expected}");
                Console.WriteLine($"측정 {row}");
                changes++;
            }
        }
        Console.WriteLine($"로비 배치 기준 {rows.Count}행 중 차이 {changes}행");
        if (changes > 0)
        {
            Environment.ExitCode = 2;
        }
    }

    /// <summary><paramref name="rules"/>에서 10열의 <paramref name="gap"/>행을 비우거나 0이면 모두 막는다.
    /// <paramref name="refill"/>일 때만 예비 장을 쓰고 <paramref name="label"/>별 30판의 합계를 낸다.</summary>
    private static string MeasureBarrier(LobbyStageRules rules, string label, int gap, bool refill)
    {
        int clears = 0;
        decimal gold = 0;
        int destroyed = 0;
        int replacements = 0;
        for (int stage = 1; stage <= 10; stage++)
        {
            foreach ((int left, int right) in new[] { (6, 6), (2, 2), (2, 6) })
            {
                Board board = new Board(rules, 11, null);
                board.Save.Stage = stage;
                Barrier(board, 10, gap);
                if (gap != 0)
                {
                    Place(board, 16, 10, Wall);
                }
                Place(board, 8, left, Rabbit);
                Place(board, 12, right, Rabbit);
                Require((board.RouteLength < 0) == (gap == 0), $"경로 불일치 {label} {stage}단계");
                LobbyCard[] spares = new LobbyCard[3];
                for (int i = 0; i < spares.Length; i++)
                {
                    spares[i] = new LobbyCard { UnitKey = Wall };
                    spares[i].Recover();
                    board.Save.Cards.Add(spares[i]);
                }
                ulong initialGold = board.Gold;
                int used = 0;
                while (!board.Finished && board.RemainingTime > 0)
                {
                    board.Tick();
                    Require(board.RouteLength < 0 || board.Save.BlockadeStartSecond == 0, "개통 후 봉쇄 피해 가중 유지");
                    if (refill && !board.Finished && used < spares.Length && board.RouteLength >= 0 &&
                        TryCloseGap(board, spares[used]))
                    {
                        used++;
                    }
                }
                Require(board.Finished, $"종료 누락 {label} {stage}단계");
                if (board.Cleared)
                {
                    clears++;
                }
                gold += (decimal)board.Gold - initialGold;
                replacements += used;
                // 전투 중 회수하지 않으므로 배치한 장수에서 남은 장수를 빼면 파괴 수다.
                destroyed += 12 + used - board.Save.Cards.FindAll(card => card.Cell >= 0).Count;
            }
        }
        return $"| {label} | {clears} | {gold} | {destroyed} | {replacements} |";
    }

    /// <summary><paramref name="board"/>에서 적과 다음 이동 칸을 피하고 통로를 끊을 수 있는 10열 첫 빈칸에 <paramref name="spare"/>를 놓는다.</summary>
    private static bool TryCloseGap(Board board, LobbyCard spare)
    {
        for (int row = 0; row < board.Height; row++)
        {
            int cell = row * board.Width + 9;
            if (board.Preview(cell, Board.Piece.Wall) == -1 && board.PlaceCard(cell, spare))
            {
                return true;
            }
        }
        return false;
    }
}
