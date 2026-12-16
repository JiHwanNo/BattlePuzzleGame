namespace Puzzle.Core
{
    /// <summary>유저가 보유하고 사용하는 재화 종류다. 카드별 포인트는 카드 종류 ID와 함께 관리한다.</summary>
    public enum AssetType
    {
        None = 0,
        FreeGold = 1,
        PaidGold = 2,
        FreeDia = 3,
        PaidDia = 4,
        Life = 5,
        AllCardPoint = 6,
        CardPoint = 7
    }

    /// <summary>골드와 다이아에 같은 무료 우선 차감 규칙을 적용한다.</summary>
    internal static class CurrencyBalance
    {
        /// <summary>무료분 <paramref name="free"/>부터 비용 <paramref name="cost"/>을 빼고 부족분만 유료분 <paramref name="paid"/>에서 뺀다.
        /// <paramref name="freeLeft"/>와 <paramref name="paidLeft"/>에 남은 잔액을 반환하며 실패하면 두 잔액을 유지한다.</summary>
        internal static bool TrySpend(int free, int paid, int cost, out int freeLeft, out int paidLeft)
        {
            freeLeft = free;
            paidLeft = paid;
            if (free < 0 || paid < 0 || cost < 0 || (long)free + paid < cost)
            {
                return false;
            }
            int freeSpent = System.Math.Min(free, cost);
            freeLeft -= freeSpent;
            paidLeft -= cost - freeSpent;
            return true;
        }
    }
}
