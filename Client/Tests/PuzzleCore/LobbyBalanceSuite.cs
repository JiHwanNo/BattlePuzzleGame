using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

/// <summary>여러 Markdown 표를 한 번에 검증하고 선택한 실험과 필수 로비 배치의 기준을 확인한다.</summary>
internal static partial class LobbyBalance
{
    /// <summary>성공 수가 같아도 보유 장수와 실패 원인이 달라지면 보고할 추가 기준이다.</summary>
    private sealed record Counts(int Cards, int Breaches, int Timeouts);

    /// <summary><paramref name="path"/>의 파일 또는 폴더에서 <paramref name="rules"/>를 적용해 표를 읽는다.
    /// <paramref name="sources"/>에 실제로 읽은 파일의 해시를 남긴다.</summary>
    private static List<TestCase> ReadSuite(string path, LobbyStageRules rules, List<string> sources)
    {
        string[] files = Directory.Exists(path) ? Directory.GetFiles(path, "*.md") : [path];
        Array.Sort(files, StringComparer.Ordinal);
        List<TestCase> cases = [];
        Dictionary<string, string> origins = new Dictionary<string, string>();
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            using FileStream stream = File.OpenRead(file);
            string hash = Convert.ToHexString(SHA256.HashData(stream));
            sources.Add($"- 조건표 `{name}` SHA-256 `{hash}`");
            stream.Position = 0;
            using StreamReader reader = new StreamReader(stream);
            List<string> lines = [];
            while (reader.ReadLine() is string line)
            {
                lines.Add(line);
            }
            try
            {
                foreach (TestCase item in ReadCases(lines.ToArray(), rules))
                {
                    if (origins.TryGetValue(item.RowId, out string previous) && previous != name)
                    {
                        throw new InvalidDataException($"ID 중복 {item.RowId} ({previous})");
                    }
                    origins[item.RowId] = name;
                    cases.Add(item);
                }
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{name} {error.Message}", error);
            }
        }
        if (cases.Count == 0)
        {
            throw new InvalidDataException($"조건표가 없습니다. {path}");
        }
        return cases;
    }

    /// <summary><paramref name="cases"/>에서 <paramref name="filter"/>의 각 그룹·원본 ID·단계별 ID를 확인하고 겹치는 실험은 한 번만 실행한다.</summary>
    private static List<TestCase> SelectCases(List<TestCase> cases, string filter)
    {
        if (filter == "all")
        {
            return cases;
        }
        HashSet<string> selected = new HashSet<string>();
        foreach (string key in filter.Split(',', StringSplitOptions.TrimEntries))
        {
            bool found = false;
            foreach (TestCase item in cases)
            {
                if (item.Id == key || item.Id.StartsWith(key + "-", StringComparison.Ordinal))
                {
                    found = true;
                    selected.Add(item.Id);
                }
            }
            if (!found)
            {
                throw new InvalidDataException($"일치하는 케이스가 없습니다. {key}");
            }
        }
        return cases.FindAll(item => selected.Contains(item.Id));
    }

    /// <summary>로비 리뷰 전용 <paramref name="cases"/>에서 필수 3단계×3배치의 실험 조건과 기준 누락을 찾는다.</summary>
    private static bool CheckRoutes(List<TestCase> cases)
    {
        bool valid = true;
        foreach (int stage in new int[] { 5, 10, 20 })
        {
            for (int layout = 1; layout <= 3; layout++)
            {
                string id = $"route-{stage}x{layout}";
                TestCase item = cases.Find(row => row.Id == id);
                if (item == null || !item.Expected.HasValue || item.Puzzles != 0 || item.ExtraGold != 0 ||
                    item.Scenario.Stage != stage || item.Scenario.Layout != layout - 1 || item.Scenario.Seed != 1 ||
                    item.Scenario.Samples != Samples || item.Scenario.Deck.Length != 0)
                {
                    Console.WriteLine($"배치 기준 누락 또는 조건 변경 {id}");
                    valid = false;
                }
            }
        }
        return valid;
    }

    /// <summary><paramref name="line"/>행 <paramref name="fields"/>의 추가 기준을 <paramref name="expected"/>와 <paramref name="samples"/>에 맞춰 읽는다.</summary>
    private static Counts ReadCounts(string[] fields, int? expected, int samples, int line)
    {
        if (fields[11] == "-" && fields[12] == "-" && fields[13] == "-")
        {
            return null;
        }
        if (!expected.HasValue)
        {
            throw new InvalidDataException($"{line + 1}행의 추가 기준에는 기준 성공 수가 필요합니다.");
        }
        return new Counts(Number(fields[11], 0, int.MaxValue, line), Number(fields[12], 0, samples * 3, line),
            Number(fields[13], 0, samples * 3, line));
    }

    /// <summary><paramref name="expected"/>와 <paramref name="result"/>가 다른 지표만 기준과 실측 순서로 표시한다.</summary>
    private static string CompareCounts(Counts expected, SampleResult result)
    {
        if (expected == null)
        {
            return "";
        }
        string changes = "";
        if (expected.Cards != result.Cards)
        {
            changes += $" · 보유 {expected.Cards}→{result.Cards}";
        }
        if (expected.Breaches != result.Breaches)
        {
            changes += $" · 돌파 {expected.Breaches}→{result.Breaches}";
        }
        if (expected.Timeouts != result.Timeouts)
        {
            changes += $" · 시간 초과 {expected.Timeouts}→{result.Timeouts}";
        }
        return changes;
    }
}
