using System;

/// <summary>서버가 확정한 현재 시즌 성적과 마감 내역을 받는다.</summary>
[Serializable]
internal sealed class LeagueData
{
#pragma warning disable CS0649
    /// <summary>서버 티어 이름과 시즌 정산으로 받는 무료 다이아 수량이다.</summary>
    [Serializable]
    internal sealed class Tier
    {
        public string name;
        public ulong dia;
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
        public string[] divisions;

        private static readonly string[] LegacyDivisions = { "III", "II", "I" };
        /// <summary>구형 서버가 단계 목록을 보내지 않으면 이전 세 단계를 표시한다.</summary>
        private string[] Divisions => divisions != null && divisions.Length > 0 ? divisions : LegacyDivisions;
        /// <summary>마지막 티어의 최고 단계 번호다.</summary>
        internal int MaxLevel => tiers.Length * Divisions.Length - 1;

        /// <summary>세부 단계 번호 <paramref name="level"/>가 속하는 보상표 행을 반환한다.</summary>
        internal int TierIndex(int level) => level / Divisions.Length;

        /// <summary>방패와 등급명에 표시할 세부 단계 <paramref name="level"/>의 이름이다.</summary>
        internal string DivisionName(int level) => Divisions[level % Divisions.Length];

        /// <summary>현재 점수 <paramref name="points"/>가 속하는 세부 단계 번호다.</summary>
        internal int Level(int points) => Math.Min(MaxLevel, Math.Max(0, points - start) / step);

        /// <summary>현재 점수 <paramref name="points"/>의 등급을 화면 언어로 변환한다.</summary>
        internal string Rank(int points)
        {
            int level = Level(points);
            return LocalizationManager.Text("common.pair_space", LocalRank(tiers[TierIndex(level)].name), DivisionName(level));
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
                string localized = LocalizationManager.Text("league." + tier.ToLowerInvariant());
                return space < 0 ? localized : LocalizationManager.Text("common.pair_space", localized, rank.Substring(space + 1));
            default:
                return rank;
        }
    }
}
