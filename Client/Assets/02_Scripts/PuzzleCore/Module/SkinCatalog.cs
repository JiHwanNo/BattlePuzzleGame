namespace Puzzle.Core
{
    /// <summary>클라이언트와 서버가 같은 상품 번호와 가격으로 퍼즐 조합을 검증한다.
    /// 각 분류의 번호는 영구 저장되므로 재사용하지 않는다. 기본 상품은 항상 보유한다.</summary>
    internal static class SkinCatalog
    {
        internal const int Count = 3;
        // 저장된 비트 번호는 분류별 상품 수가 늘어나도 바꾸지 않는다.
        private static readonly (string Key, int Bit, ulong Price)[] Blocks =
        {
            ("skin.jelly", 0, 0), ("skin.sugar", 1, 100), ("skin.crystal", 2, 150)
        };
        private static readonly (string Key, int Bit, ulong Price)[] Boards =
        {
            ("skin.lagoon", 3, 0), ("skin.berry", 4, 100), ("skin.forest", 5, 150)
        };

        /// <summary>블록 또는 보드 <paramref name="index"/>번의 변경되지 않는 원화 키를 반환한다.</summary>
        internal static string Key(bool block, int index) => (block ? Blocks : Boards)[index].Key;

        /// <summary>두 분류에서 선택한 번호의 소유 비트를 합친다.</summary>
        internal static int Mask(int block, int tile) => (1 << Blocks[block].Bit) | (1 << Boards[tile].Bit);

        /// <summary>삭제되었거나 미보유한 장착 번호는 기본 스킨으로 복구한다.</summary>
        internal static int Equipped(int owned, bool block, int index) =>
            (uint)index < Count && Cost(owned, block, index) == 0 ? index : 0;

        /// <summary>기본 상품과 <paramref name="owned"/>에 기록된 소유 상품은 무료로 재장착한다.</summary>
        internal static ulong Cost(int owned, bool block, int index)
        {
            (string Key, int Bit, ulong Price) item = (block ? Blocks : Boards)[index];
            return (owned & (1 << item.Bit)) == 0 ? item.Price : 0UL;
        }

        /// <summary>유효한 상품 조합에서 미보유분만 합산하고 잘못된 번호나 가격 초과는 거부한다.</summary>
        internal static bool Quote(int owned, int block, int tile, out ulong price)
        {
            price = 0;
            if ((uint)block >= Count || (uint)tile >= Count)
            {
                return false;
            }
            ulong first = Cost(owned, true, block);
            ulong second = Cost(owned, false, tile);
            if (second > ulong.MaxValue - first)
            {
                return false;
            }
            price = first + second;
            return true;
        }
    }
}
