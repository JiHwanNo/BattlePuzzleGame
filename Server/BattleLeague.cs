using System.Text.Json;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>시즌 마감 시 확정하는 티어 이름과 무료 재화 지급량이다.</summary>
internal sealed record LeagueTier(string Name, int Gold, int Dia, int Sand);

/// <summary>서버에서만 사용하는 리그 점수와 티어별 보상표다.</summary>
internal sealed record LeagueRules(int Start, int Step, int Win, int Loss, int CarryPercent, LeagueTier[] Tiers)
{
    internal static readonly LeagueRules Current = Load();
    private static readonly string[] Divisions = ["III", "II", "I"];

    /// <summary>배포본의 리그 표를 읽고 점수 범위와 지급량을 검사한다.</summary>
    private static LeagueRules Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Rules", "league.json");
        LeagueRules? rules = JsonSerializer.Deserialize<LeagueRules>(File.ReadAllBytes(path));
        if (rules == null || rules.Start < 0 || rules.Step <= 0 || rules.Win <= 0 || rules.Loss <= 0 ||
            rules.CarryPercent is < 0 or > 100 || rules.Tiers is not { Length: > 0 } ||
            rules.Tiers.Any(t => string.IsNullOrWhiteSpace(t.Name) || t.Gold <= 0 || t.Dia < 0 || t.Sand < 0))
        {
            throw new InvalidDataException("리그 점수 또는 보상표 오류");
        }
        return rules;
    }

    /// <summary>점수 <paramref name="points"/>를 최상위 I 단계까지의 순번으로 바꾼다.</summary>
    internal int Level(int points) => Math.Clamp((points - Start) / Step, 0, Tiers.Length * 3 - 1);

    /// <summary>점수 <paramref name="points"/>에 해당하는 프로필용 등급을 구한다.</summary>
    internal string Rank(int points)
    {
        int level = Level(points);
        return Tiers[level / 3].Name + " " + Divisions[level % 3];
    }
}

/// <summary>한 시즌의 배치 점수와 검증을 마친 공식 경기 누계다.</summary>
internal sealed record LeagueSeason(int Id, int Initial, int Points, int Peak, int Games = 0, int Wins = 0,
    int Draws = 0, int Streak = 0, int Best = 0)
{
    /// <summary>한국 시간 기준 분기 번호에 해당하는 다음 분기 첫 시각을 UTC 초로 변환한다.</summary>
    internal long EndUtc => new DateTimeOffset(Id / 10, (Id % 10 - 1) * 3 + 1, 1, 0, 0, 0,
        TimeSpan.FromHours(9)).AddMonths(3).ToUnixTimeSeconds();
}

/// <summary>최종 성적, 당시 등급과 지급표를 동결해 수령 후에도 보존한다.</summary>
internal sealed record LeagueSettlement(LeagueSeason Season, string Rank, string PeakRank, LeagueTier Reward, bool Claimed = false);

/// <summary>공식 대전 한 판의 시즌과 실제 증감, 승급 정보를 보관한다.</summary>
internal sealed record LeagueChange(int Season, int Delta, string Rank, bool Promoted);

/// <summary>계정 저장 시 변경을 감지하도록 이전 시즌과 보상 이력을 불변 값으로 교체한다.</summary>
internal sealed record BattleLeague(LeagueSeason Current, LeagueSettlement[] History)
{
    /// <summary>시즌을 처음 열 때 지급표와 승강 규칙을 함께 저장한다. 구형 계정은 최초 이관 때의 표를 쓴다.</summary>
    public LeagueRules Rules { get; init; } = LeagueRules.Current;

    /// <summary>서버 시각 <paramref name="now"/>의 분기를 열고 <paramref name="previous"/>에서 참여한 마지막 시즌만 정산한다.</summary>
    internal static BattleLeague At(BattleLeague? previous, long now)
    {
        DateTimeOffset local = DateTimeOffset.FromUnixTimeSeconds(now).ToOffset(TimeSpan.FromHours(9));
        int id = local.Year * 10 + (local.Month - 1) / 3 + 1;
        if (previous != null && previous.Current.Id >= id)
        {
            return previous;
        }
        LeagueRules rules = LeagueRules.Current;
        int points = rules.Start;
        LeagueSettlement[] history = [];
        if (previous != null)
        {
            LeagueSeason last = previous.Current;
            history = previous.History;
            points = last.Initial;
            if (last.Games > 0)
            {
                LeagueRules past = previous.Rules;
                LeagueTier reward = past.Tiers[past.Level(last.Points) / 3];
                LeagueSettlement closed = new LeagueSettlement(last, past.Rank(last.Points), past.Rank(last.Peak), reward);
                history = [closed, .. history];
                points = checked(rules.Start + (int)((long)(last.Points - past.Start) * past.CarryPercent / 100));
            }
        }
        return new BattleLeague(new LeagueSeason(id, points, points, points), history);
    }

    /// <summary>검증된 승패 <paramref name="outcome"/>로 현재 성적과 결과창용 <paramref name="change"/>를 계산한다.</summary>
    internal BattleLeague Play(int outcome, out LeagueChange change)
    {
        LeagueRules rules = Rules;
        int delta = outcome == 0 ? 0 : -rules.Loss;
        if (outcome > 0)
        {
            delta = rules.Win;
        }
        int points = Math.Max(rules.Start, checked(Current.Points + delta));
        int streak = outcome > 0 ? Current.Streak + 1 : 0;
        LeagueSeason next = Current with
        {
            Points = points, Peak = Math.Max(Current.Peak, points), Games = Current.Games + 1,
            Wins = Current.Wins + (outcome > 0 ? 1 : 0), Draws = Current.Draws + (outcome == 0 ? 1 : 0),
            Streak = streak, Best = Math.Max(Current.Best, streak)
        };
        change = new LeagueChange(Current.Id, points - Current.Points, rules.Rank(points),
            rules.Level(points) > rules.Level(Current.Points));
        return this with { Current = next };
    }

    /// <summary><paramref name="account"/>의 마감된 <paramref name="season"/> 보상을 <paramref name="now"/>에 전액 적립하고 수령 표시를 함께 저장한다.</summary>
    internal bool Claim(Account account, int season, long now)
    {
        int index = Array.FindIndex(History, item => item.Season.Id == season);
        if (index < 0 || History[index].Claimed)
        {
            return false;
        }
        LeagueTier reward = History[index].Reward;
        // 보유 상한 때문에 일부만 적립될 경우 전체 요청 사본을 폐기한다.
        if (account.Credit(AssetType.FreeGold, reward.Gold, now) != reward.Gold ||
            account.Credit(AssetType.FreeDia, reward.Dia, now) != reward.Dia ||
            account.Credit(AssetType.AllCardPoint, reward.Sand, now) != reward.Sand)
        {
            return false;
        }
        LeagueSettlement[] updated = (LeagueSettlement[])History.Clone();
        updated[index] = updated[index] with { Claimed = true };
        account.League = this with { History = updated };
        return true;
    }
}
