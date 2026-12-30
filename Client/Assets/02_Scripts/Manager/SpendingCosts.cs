using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
#if !PUZZLE_SERVER
using UnityEngine;
#endif

/// <summary>한 세션의 소비 비용과 퍼즐 완주 보상을 XML에서 함께 검증해 구매·성장·퍼즐 진입에 제공한다.</summary>
internal sealed class SpendingCosts
{
    internal const string Address = "SpendingCosts";

    internal static SpendingCosts Current { get; private set; }
    internal ulong CardDrawGold { get; }
    internal ulong CardFusionGold { get; }
    internal ulong CardUpgradePoint { get; }
    internal ulong PuzzleEntryLives { get; }
    internal ulong LifeReferenceGold { get; }
    internal ulong FirstRoundGold { get; }
    internal ulong RetryGold { get; }
    internal ShopOffer[] Shop { get; }

    /// <summary>서버가 지정한 튜토리얼 <paramref name="tutorial"/>에서는 라이프를 사용하지 않는다.</summary>
    internal ulong EntryLives(bool tutorial) => tutorial ? 0 : PuzzleEntryLives;

    /// <summary>한국 시각 자정을 경계로 <paramref name="utc"/>의 상점 영업일을 계산한다.</summary>
    internal static int ShopDay(long utc) => (int)((utc + 9 * 3600) / 86400);

    /// <summary>서버 시각 <paramref name="utc"/> 다음 한국 자정에 해당하는 UTC 초를 구한다.</summary>
    internal static long NextShopReset(long utc) => (ShopDay(utc) + 1L) * 86400 - 9 * 3600;

    /// <summary>화면과 서버에서 같은 가격과 지급 수량을 쓰는 고정 상품 한 종류다.</summary>
    internal sealed class ShopOffer
    {
        internal readonly int Id;
        internal readonly ulong Price, Original, Coins, Diamonds, Sand, Potion10, Potion30, Potion50, Potion100;
        internal readonly string Currency;
        internal int DailyBit => Id <= 3 ? 1 << Id : 0;
        internal int Discount => Original == 0 ? 0 : (int)(100m * (Original - Price) / Original);

        /// <summary>상품 <paramref name="item"/>의 가격과 수량을 검증하고 일일 할인 또는 상시 상품으로 구분한다.</summary>
        internal ShopOffer(XElement item)
        {
            if (!int.TryParse((string)item.Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out Id))
            {
                throw new FormatException("상점 상품 번호 오류");
            }
            Currency = (string)item.Attribute("currency");
            Price = Quantity(item, "price", true);
            Original = Quantity(item, "original");
            Coins = Quantity(item, "coins");
            Diamonds = Quantity(item, "diamonds");
            Sand = Quantity(item, "sand");
            Potion10 = Quantity(item, "potion10");
            Potion30 = Quantity(item, "potion30");
            Potion50 = Quantity(item, "potion50");
            Potion100 = Quantity(item, "potion100");
            if ((Id == 0 ? Currency != "gift" || Price != 0 : Price <= 0) ||
                (Id >= 12 ? Currency != "krw" : Id > 0 && Currency != "gold" && Currency != "dia") ||
                (Id >= 1 && Id <= 3 ? Original <= Price : Original != 0) ||
                (Currency == "gold" && Coins > 0) || (Currency != "krw" && Diamonds > 0) ||
                (Coins | Diamonds | Sand | Potion10 | Potion30 | Potion50 | Potion100) == 0)
            {
                throw new FormatException($"상점 상품 {Id}의 결제 수단, 가격 또는 지급 수량 오류");
            }
        }

        /// <summary><paramref name="item"/>에서 음수가 아닌 <paramref name="name"/> 값을 읽고 선택 수량 생략 시 0을 쓴다.</summary>
        private static ulong Quantity(XElement item, string name, bool required = false)
        {
            string value = (string)item.Attribute(name);
            if (value == null && !required)
            {
                return 0;
            }
            if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong amount))
            {
                throw new FormatException($"상점 {name} 값 오류");
            }
            return amount;
        }
    }

    /// <summary>한 번에 구매할 수 있는 <paramref name="count"/>팩의 전체 골드 비용을 계산한다.</summary>
    internal bool TryGetDrawCost(int count, out ulong cost)
    {
        cost = 0;
        if (count != 1 && count != 5 && count != 10)
        {
            return false;
        }
        if (CardDrawGold > ulong.MaxValue / (ulong)count)
        {
            return false;
        }
        cost = CardDrawGold * (ulong)count;
        return true;
    }

    /// <summary><paramref name="root"/>의 구매·합성·강화·입장 항목에서 차감할 수량을 읽는다.</summary>
    private SpendingCosts(XElement root)
    {
        if (root.Name != "SpendingCosts")
        {
            throw new FormatException("최상위 요소는 SpendingCosts여야 합니다.");
        }
        CardDrawGold = ReadCost(root, "CardDraw", "gold");
        CardFusionGold = ReadCost(root, "CardFusion", "gold");
        CardUpgradePoint = ReadCost(root, "CardUpgrade", "cardPoint");
        PuzzleEntryLives = ReadCost(root, "PuzzleEntry", "lives");
        LifeReferenceGold = ReadCost(root, "Life", "referenceGold");
        FirstRoundGold = ReadCost(root, "PuzzleReward", "firstGold", 0);
        RetryGold = ReadCost(root, "PuzzleReward", "retryGold", 0);
        Shop = root.Elements("Shop").SelectMany(group => group.Elements("Item"))
            .Select(item => new ShopOffer(item)).OrderBy(item => item.Id).ToArray();
        if (Shop.Length != 18 || Shop.Where((item, index) => item.Id != index).Any())
        {
            throw new FormatException("상점 상품 번호 0~17이 하나씩 필요합니다.");
        }
        if (PuzzleEntryLives > PlayerLives.Capacity)
        {
            throw new FormatException("PuzzleEntry의 lives가 최대 라이프를 초과합니다.");
        }
    }

    /// <summary><paramref name="root"/> 안의 유일한 <paramref name="action"/> 항목에서
    /// <paramref name="currency"/> 수량이 <paramref name="minimum"/> 이상인지 확인한다.</summary>
    private static ulong ReadCost(XElement root, string action, string currency, ulong minimum = 1)
    {
        XElement element = root.Element(action);
        if (element == null || element.ElementsAfterSelf(action).Any())
        {
            throw new FormatException($"{action} 항목은 하나여야 합니다.");
        }
        string value = (string)element.Attribute(currency);
        if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong cost) || cost < minimum)
        {
            throw new FormatException($"{action}의 {currency} 값은 {minimum} 이상의 정수여야 합니다.");
        }
        return cost;
    }

#if !PUZZLE_SERVER
    /// <summary>플레이 세션을 시작할 때 이전 비용표를 비운다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => Current = null;
#endif

    /// <summary><paramref name="xml"/> 전체를 검증해 아직 세션에 적용하지 않은 <paramref name="costs"/> 또는 실패 사유 <paramref name="error"/>를 반환한다.</summary>
    internal static bool TryParse(string xml, out SpendingCosts costs, out string error)
    {
        costs = null;
        if (string.IsNullOrWhiteSpace(xml))
        {
            error = "비용표가 비어 있습니다.";
            return false;
        }
        try
        {
            using (StringReader source = new StringReader(xml))
            using (XmlReader reader = XmlReader.Create(source))
            {
                XDocument document = XDocument.Load(reader);
                costs = new SpendingCosts(document.Root);
            }
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is XmlException || exception is FormatException)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>검증을 마친 비용표를 현재 세션에 적용한다.</summary>
    internal void Apply() => Current = this;

}
