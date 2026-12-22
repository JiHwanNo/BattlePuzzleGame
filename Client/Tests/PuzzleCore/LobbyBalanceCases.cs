using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>Markdown에서 선택한 카드와 스테이지 조건을 실제 로비 전투로 측정한다.</summary>
internal static partial class LobbyBalance
{
    /// <summary>배치가 -1이면 최대 세 배치를 시도한다. 덱이 비어 있으면 실제 뽑기를 그대로 쓴다.</summary>
    private sealed record Scenario(int Stage, int Seed, int Samples, int Gold, int Layout, string[] Deck);

    /// <summary>성공한 시드 수와 실패한 배치별 원인, 첫 성공의 웨이브당 시간 중앙값이다.</summary>
    private sealed record SampleResult(int Cards, int Wins, int Breaches, int Timeouts, string Median);

    /// <summary>기준이 없는 행은 측정만 하고, 기준이 있는 행은 성공 시드 수를 비교한다.</summary>
    private sealed record TestCase(string Id, Scenario Scenario, int Puzzles, int ExtraGold, int? Expected, string Question);

    /// <summary><paramref name="file"/>의 케이스를 모두 검증한 뒤 <paramref name="filter"/>에 맞는 그룹 또는 단일 ID를 측정한다.</summary>
    internal static void RunCases(string file, string filter)
    {
        LobbyStageRules rules = LoadRules();
        List<TestCase> cases = ReadCases(file, rules);
        string[] data = GameDataVersion.Names.Select(name => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name + ".xml"))).ToArray();
        Console.WriteLine("# 로비 밸런스 측정 결과\n");
        Console.WriteLine($"게임 데이터 `{GameDataVersion.Compute(data)}`\n");
        Console.WriteLine("성공률은 시드 기준이다. 돌파와 시간 초과는 재배치를 포함한 실패 시도 수다. 시간은 성공 시드의 웨이브당 중앙값이다.\n");
        Console.WriteLine("| ID | 확인할 점 | 단계 | 시드 | 퍼즐 | 추가 골드 | 총 골드 | 배치 | 추가 카드 | 보유 | 성공 | 성공률 | 돌파 | 시간 초과 | 초 | 기준 | 차이 |");
        Console.WriteLine("|---|---|---:|---|---:|---:|---:|---|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        int total = 0;
        int compared = 0;
        int changes = 0;
        foreach (TestCase item in cases)
        {
            if (filter != "all" && item.Id != filter && !item.Id.StartsWith(filter + "-", StringComparison.Ordinal))
            {
                continue;
            }
            Scenario s = item.Scenario;
            SampleResult result = Simulate(rules, s);
            total++;
            string difference = "관찰";
            if (item.Expected.HasValue)
            {
                compared++;
                int delta = result.Wins - item.Expected.Value;
                difference = delta.ToString("+0;-0;0", CultureInfo.InvariantCulture);
                if (delta != 0)
                {
                    changes++;
                }
            }
            string layout = s.Layout < 0 ? "best" : (s.Layout + 1).ToString();
            string deck = s.Deck.Length == 0 ? "draw" : string.Join(", ", s.Deck);
            string rate = FormattableString.Invariant($"{100.0 * result.Wins / s.Samples:0.##}%");
            Console.WriteLine($"| {item.Id} | {item.Question} | {s.Stage} | {s.Seed}~{s.Seed + s.Samples - 1} | " +
                $"{item.Puzzles} | {item.ExtraGold} | {s.Gold} | {layout} | {deck} | " +
                $"{result.Cards} | {result.Wins}/{s.Samples} | {rate} | {result.Breaches} | {result.Timeouts} | {result.Median} | {item.Expected} | {difference} |");
        }
        if (total == 0)
        {
            throw new InvalidDataException($"일치하는 케이스가 없습니다. {filter}");
        }
        Console.WriteLine($"\n실행 {total}건 · 기준 비교 {compared}건 · 차이 {changes}건 · 관찰 {total - compared}건");
        Environment.ExitCode = changes == 0 ? 0 : 2;
    }

    /// <summary><paramref name="file"/>에서 지정된 표만 읽고 <paramref name="rules"/>의 단계별 수입으로 예산을 계산한다.</summary>
    private static List<TestCase> ReadCases(string file, LobbyStageRules rules)
    {
        string[] lines = File.ReadAllLines(file);
        int start = Array.IndexOf(lines, "<!-- balance-cases -->");
        int end = Array.IndexOf(lines, "<!-- /balance-cases -->");
        if (start < 0 || end < start + 4 || Array.LastIndexOf(lines, lines[start]) != start || Array.LastIndexOf(lines, lines[end]) != end ||
            lines[start + 1] != "| ID | 단계 | 시드 | 표본 | 퍼즐 | 추가 골드 | 배치 | 추가 카드 | 기준 성공 | 확인할 점 |" ||
            !Regex.IsMatch(lines[start + 2], @"^\|(\s*:?-{3,}:?\s*\|){10}$"))
        {
            throw new InvalidDataException("케이스 표의 시작·끝 표시와 열 이름을 확인하세요.");
        }
        List<TestCase> cases = [];
        HashSet<string> ids = new HashSet<string>();
        for (int line = start + 3; line < end; line++)
        {
            string[] fields = lines[line].Trim().Split('|', StringSplitOptions.TrimEntries);
            if (fields.Length != 12 || fields[0] != "" || fields[11] != "" || fields[10] == "" ||
                !Regex.IsMatch(fields[1], "^[a-z]+-[a-z0-9]+$") || !ids.Add(fields[1]))
            {
                throw new InvalidDataException($"{line + 1}행의 열 개수, ID 중복 및 형식을 확인하세요.");
            }
            int stage = Number(fields[2], 1, 100, line);
            int seed = Number(fields[3], 1, int.MaxValue - 10000, line);
            int samples = Number(fields[4], 1, 10000, line);
            int puzzles = Number(fields[5], 0, 100, line);
            int extraGold = Number(fields[6], 0, 1000000, line);
            int layout = fields[7] == "best" ? -1 : Number(fields[7], 1, 3, line) - 1;
            string[] deck = fields[8] == "draw" ? [] : fields[8].Split(',', StringSplitOptions.TrimEntries);
            int? expected = fields[9] == "-" ? null : Number(fields[9], 0, samples, line);
            foreach (string key in deck)
            {
                if (key == "" || !LobbyUnit.TryGetById(key, out _))
                {
                    throw new InvalidDataException($"{line + 1}행에 등록되지 않은 카드가 있습니다. {key}");
                }
            }
            int gold = extraGold;
            for (int previous = 1; previous < stage; previous++)
            {
                gold = checked(gold + rules.GetEnemyCount(previous) * rules.KillGold + rules.GetStage(previous).FirstClearGold +
                    puzzles * SpendingCosts.Current.FirstRoundGold);
            }
            if (stage == 1 && (layout != -1 || gold != 0 || puzzles != 0 || deck.Length != 0))
            {
                throw new InvalidDataException($"{line + 1}행의 1단계는 시작 카드 세 장의 고정 배치만 지원합니다.");
            }
            Scenario scenario = new Scenario(stage, seed, samples, gold, layout, deck);
            cases.Add(new TestCase(fields[1], scenario, puzzles, extraGold, expected, fields[10]));
        }
        return cases;
    }

    /// <summary><paramref name="line"/>의 <paramref name="value"/>를 <paramref name="min"/> 이상 <paramref name="max"/> 이하 정수로 읽는다.</summary>
    private static int Number(string value, int min, int max, int line)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int result) || result < min || result > max)
        {
            throw new InvalidDataException($"{line + 1}행에서 {min}~{max} 정수가 필요합니다. {value}");
        }
        return result;
    }
}
