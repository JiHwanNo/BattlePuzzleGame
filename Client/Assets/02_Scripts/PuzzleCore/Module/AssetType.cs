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
}
