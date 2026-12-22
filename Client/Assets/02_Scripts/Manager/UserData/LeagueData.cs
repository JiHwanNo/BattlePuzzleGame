using System;

/// <summary>서버가 확정한 현재 시즌 성적과 마감 내역을 받는다.</summary>
[Serializable]
internal sealed class LeagueData
{
#pragma warning disable CS0649
    /// <summary>서버 티어 이름과 무료 골드·다이아·황금 별의 모래 수량이다.</summary>
    [Serializable]
    internal sealed class Tier
    {
        public string name;
        public int gold;
        public int dia;
        public int sand;
    }

    /// <summary>등급 표시와 다음 단계 안내에 필요한 서버 기준표다.</summary>
    [Serializable]
    internal sealed class Rules
    {
        public int start;
        public int step;
        public int win;
        public int loss;
        public Tier[] tiers;

        /// <summary>현재 점수 <paramref name="points"/>가 속하는 세부 단계 번호다.</summary>
        internal int Level(int points) => Math.Min(tiers.Length * 3 - 1, Math.Max(0, points - start) / step);

        /// <summary>현재 점수 <paramref name="points"/>의 등급을 화면 언어로 변환한다.</summary>
        internal string Rank(int points)
        {
            int level = Level(points);
            string division = (level % 3) switch { 0 => " III", 1 => " II", _ => " I" };
            return LocalRank(tiers[level / 3].name) + division;
        }
    }

    /// <summary>검증된 공식전의 배치·현재·최고 점수와 누적 성적이다.</summary>
    [Serializable]
    internal sealed class Season
    {
        public int id;
        public int initial;
        public int points;
        public int peak;
        public int games;
        public bool joined;
        public bool placed;
        public int placementGames;
        public int placementTarget;
        public int wins;
        public int draws;
        public int best;
    }

    /// <summary>마감 당시 저장한 등급과 실제 수령 가능 보상이다.</summary>
    [Serializable]
    internal sealed class Settlement
    {
        public Season season;
        public string rank;
        public string peakRank;
        public Tier reward;
        public bool claimed;
    }

    /// <summary>방금 끝난 공식전의 점수 변동과 승급 여부다.</summary>
    [Serializable]
    internal sealed class Change
    {
        public int season;
        public int delta;
        public string rank;
        public bool promoted;
        public int placementGames;
    }

    public Season current;
    public int tutorialGames;
    public Puzzle.Core.PuzzleType tutorialMode;
    public Settlement[] history;
#pragma warning restore CS0649

    internal bool InTutorial => !current.joined && tutorialGames >= 0 && tutorialGames < 3;
    internal bool Placing => current.joined && !current.placed;

    /// <summary>로비와 리그 탭에서 다음에 진행할 단계와 완료한 횟수를 표시한다.</summary>
    internal string ProgressLabel()
    {
        if (InTutorial)
        {
            return LocalizationManager.Text("league.tutorial", tutorialGames);
        }
        if (!current.joined)
        {
            return LocalizationManager.Text("league.not_joined");
        }
        return LocalizationManager.Text("league.placing", current.placementGames, current.placementTarget);
    }

    /// <summary>리그 탭과 시즌 기록에서 함께 안내할 미수령 건수다.</summary>
    internal int PendingCount
    {
        get
        {
            int count = 0;
            foreach (Settlement item in history)
            {
                if (!item.claimed)
                {
                    count++;
                }
            }
            return count;
        }
    }

    /// <summary>서버의 <paramref name="rank"/>에서 알려진 티어만 번역하고 기존 프로필 문구는 보존한다.</summary>
    internal static string LocalRank(string rank)
    {
        if (string.IsNullOrWhiteSpace(rank))
        {
            return LocalizationManager.Text("lobby.unranked");
        }
        int space = rank.IndexOf(' ');
        string tier = space < 0 ? rank : rank.Substring(0, space);
        switch (tier)
        {
            case "Bronze":
            case "Silver":
            case "Gold":
            case "Platinum":
            case "Diamond":
            case "Master":
            case "Champion":
                return LocalizationManager.Text("league." + tier.ToLowerInvariant()) + rank.Substring(tier.Length);
            default:
                return rank;
        }
    }
}
