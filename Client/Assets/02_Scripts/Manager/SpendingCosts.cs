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
    internal int CardDrawGold { get; }
    internal int CardFusionGold { get; }
    internal int CardUpgradePoint { get; }
    internal int PuzzleEntryLives { get; }
    internal int LifeReferenceGold { get; }
    internal int FirstRoundGold { get; }
    internal int RetryGold { get; }

    /// <summary>한 번에 구매할 수 있는 <paramref name="count"/>팩의 전체 골드 비용을 계산한다.</summary>
    internal bool TryGetDrawCost(int count, out int cost)
    {
        cost = 0;
        if (count != 1 && count != 5 && count != 10)
        {
            return false;
        }
        long sum = (long)CardDrawGold * count;
        if (sum > int.MaxValue)
        {
            return false;
        }
        cost = (int)sum;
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
        if (PuzzleEntryLives > PlayerLives.Capacity)
        {
            throw new FormatException("PuzzleEntry의 lives가 최대 라이프를 초과합니다.");
        }
    }

    /// <summary><paramref name="root"/> 안의 유일한 <paramref name="action"/> 항목에서
    /// <paramref name="currency"/> 수량이 <paramref name="minimum"/> 이상인지 확인한다.</summary>
    private static int ReadCost(XElement root, string action, string currency, int minimum = 1)
    {
        XElement element = root.Element(action);
        if (element == null || element.ElementsAfterSelf(action).Any())
        {
            throw new FormatException($"{action} 항목은 하나여야 합니다.");
        }
        string value = (string)element.Attribute(currency);
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int cost) || cost < minimum)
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
