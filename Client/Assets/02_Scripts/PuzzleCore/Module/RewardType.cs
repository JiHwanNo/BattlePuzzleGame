using System;

namespace Puzzle.Core
{
    /// <summary>클라이언트와 서버가 공유하는 보상 종류별 번호다. 기존 번호를 바꾸거나 재사용하지 않는다.</summary>
    public enum RewardType
    {
        None = 0,
        FreeGold = 1,
        PaidGold = 2,
        FreeDia = 3,
        PaidDia = 4,
        Lives = 5,
        AllCardPoint = 6,
        CardPoint = 7
    }

    /// <summary>콘텐츠에서 지급한 보상과 유저가 보유하는 재화를 연결한다.</summary>
    internal static class RewardAsset
    {
        /// <summary>보상 <paramref name="reward"/>을 적립할 재화를 반환한다. 연결하지 않은 보상은 적립할 수 없다.</summary>
        internal static AssetType ToAssetType(this RewardType reward)
        {
            return reward switch
            {
                RewardType.FreeGold => AssetType.FreeGold,
                RewardType.PaidGold => AssetType.PaidGold,
                RewardType.FreeDia => AssetType.FreeDia,
                RewardType.PaidDia => AssetType.PaidDia,
                RewardType.Lives => AssetType.Life,
                RewardType.AllCardPoint => AssetType.AllCardPoint,
                RewardType.CardPoint => AssetType.CardPoint,
                _ => AssetType.None
            };
        }
    }

    /// <summary>콘텐츠 보상표의 키를 공용 보상 번호로 변환한다.</summary>
    internal static class RewardKey
    {
        /// <summary><paramref name="key"/>에서 재화 종류와 개별 포인트의 카드 종류 ID <paramref name="unitKey"/>를 분리한다.</summary>
        internal static RewardType Parse(string key, out string unitKey)
        {
            unitKey = null;
            const string prefix = "cardPoint/";
            if (key != null && key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.Ordinal))
            {
                unitKey = key.Substring(prefix.Length);
                return RewardType.CardPoint;
            }
            return key switch
            {
                "freeGold" => RewardType.FreeGold,
                "paidGold" => RewardType.PaidGold,
                "freeDia" => RewardType.FreeDia,
                "paidDia" => RewardType.PaidDia,
                "lives" => RewardType.Lives,
                "all_CardPoint" => RewardType.AllCardPoint,
                _ => RewardType.None
            };
        }
    }
}
