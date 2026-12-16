using System;

namespace Puzzle.Core
{
    /// <summary>클라이언트와 서버가 지급·저장·조회에 공유하는 재화 번호다. 기존 번호를 바꾸거나 재사용하지 않는다.</summary>
    public enum RewardCurrency
    {
        None = 0,
        FreeGold = 1,
        PaidGold = 2,
        FreeDia = 3,
        PaidDia = 4,
        Lives = 5,
        GoldenSand = 6,
        Sand = 7
    }

    /// <summary>기획 데이터와 이전 저장본의 재화 키를 공용 번호로 변환한다.</summary>
    internal static class RewardKey
    {
        /// <summary><paramref name="key"/>에서 재화 종류와 일반 별의 모래의 카드 ID <paramref name="unitKey"/>를 분리한다.</summary>
        internal static RewardCurrency Parse(string key, out string unitKey)
        {
            unitKey = null;
            const string prefix = "sand/";
            if (key != null && key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.Ordinal))
            {
                unitKey = key.Substring(prefix.Length);
                return RewardCurrency.Sand;
            }
            return key switch
            {
                "freeGold" => RewardCurrency.FreeGold,
                "paidGold" => RewardCurrency.PaidGold,
                "freeDia" => RewardCurrency.FreeDia,
                "paidDia" => RewardCurrency.PaidDia,
                "lives" => RewardCurrency.Lives,
                "goldenSand" => RewardCurrency.GoldenSand,
                _ => RewardCurrency.None
            };
        }
    }
}
