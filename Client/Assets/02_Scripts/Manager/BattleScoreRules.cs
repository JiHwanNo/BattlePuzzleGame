using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Puzzle.Core;

/// <summary>90초 대전의 종료 점수 규칙을 XML에서 검증해 승패 판정에 제공한다.</summary>
internal sealed class BattleScoreRules
{
    internal const string Address = "BattleScoreRules";

    /// <summary>종료 시 자기 전장에 살아남은 정찰병 한 마리가 최종 점수에서 깎는 점수다.</summary>
    internal int SurvivorPenalty { get; }

    /// <summary>양쪽 전장에 소환하는 정찰병의 체력과 이동 간격이며 판정 엔진과 완주 기록에 그대로 쓴다.</summary>
    internal Puzzle.Core.BattleDefenseRules Defense { get; }

    /// <summary><paramref name="root"/>의 점수 항목에서 생존 정찰병 감점을, 정찰병 항목에서 체력과 이동 간격을 읽는다.</summary>
    private BattleScoreRules(XElement root)
    {
        if (root.Name != "BattleScoreRules")
        {
            throw new FormatException("최상위 요소는 BattleScoreRules여야 합니다.");
        }
        XElement score = root.Element("Score");
        if (score == null || score.ElementsAfterSelf("Score").Any())
        {
            throw new FormatException("Score 항목은 하나여야 합니다.");
        }
        string value = (string)score.Attribute("survivorPenalty");
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int penalty))
        {
            throw new FormatException("Score의 survivorPenalty는 0 이상의 정수여야 합니다.");
        }
        SurvivorPenalty = penalty;

        XElement scout = root.Element("Scout");
        if (scout == null || scout.ElementsAfterSelf("Scout").Any())
        {
            throw new FormatException("Scout 항목은 하나여야 합니다.");
        }
        if (!int.TryParse((string)scout.Attribute("health"), NumberStyles.None, CultureInfo.InvariantCulture, out int health) || health < 1 ||
            !int.TryParse((string)scout.Attribute("stepFrames"), NumberStyles.None, CultureInfo.InvariantCulture, out int stepFrames) || stepFrames < 1)
        {
            throw new FormatException("Scout의 health와 stepFrames는 1 이상의 정수여야 합니다.");
        }

        XElement blockade = root.Element("Blockade");
        if (blockade == null || blockade.ElementsAfterSelf("Blockade").Any())
        {
            throw new FormatException("Blockade 항목은 하나여야 합니다.");
        }
        XElement pivot = root.Element("CardPivot");
        if (pivot == null || pivot.ElementsAfterSelf("CardPivot").Any())
        {
            throw new FormatException("CardPivot 항목은 하나여야 합니다.");
        }
        if (pivot.HasAttributes || pivot.Elements().Count() != 3)
        {
            throw new FormatException("CardPivot에는 Archer, Wall, Trap을 하나씩 지정해야 합니다.");
        }
        CardPivotRules effects = new CardPivotRules
        {
            Archer = ReadPivot(pivot, "Archer", false),
            Wall = ReadPivot(pivot, "Wall", false),
            Trap = ReadPivot(pivot, "Trap", true)
        };
        Defense = new BattleDefenseRules(stepFrames, health, Positive(blockade, "scoutAttack"),
            Positive(blockade, "ghostAttack"), Positive(blockade, "ghostSeconds"), Positive(blockade, "rangedDamagePercent"),
            effects, new BlockadePenalty
            {
                BonusSeconds = Positive(blockade, "bonusSeconds"),
                MaxBonusDamage = Positive(blockade, "maxBonusDamage")
            });
    }

    /// <summary><paramref name="pivot"/>의 <paramref name="role"/> 설정을 읽고 <paramref name="trap"/> 여부와 효과의 호환성을 확인한다.</summary>
    private static CardPivotSetting ReadPivot(XElement pivot, string role, bool trap)
    {
        XElement row = pivot.Element(role);
        if (row == null || row.HasElements || row.Attributes().Count() != 2)
        {
            throw new FormatException($"CardPivot의 {role}에는 effect와 percent가 필요합니다.");
        }
        string name = (string)row.Attribute("effect");
        if (!Enum.TryParse(name, out CardPivotEffect effect) || effect.ToString() != name ||
            !int.TryParse((string)row.Attribute("percent"), NumberStyles.None, CultureInfo.InvariantCulture, out int percent))
        {
            throw new FormatException($"CardPivot의 {role} 효과 이름이나 백분율이 잘못됐습니다.");
        }
        CardPivotSetting setting = new CardPivotSetting { Effect = effect, Percent = percent };
        if (!setting.IsValid(trap))
        {
            throw new FormatException($"CardPivot의 {role}에 적용할 수 없는 효과이거나 0~100% 범위를 벗어났습니다.");
        }
        return setting;
    }

    /// <summary>전장 규칙 <paramref name="element"/>에서 <paramref name="name"/>에 해당하는 양의 정수를 읽는다.</summary>
    private static int Positive(XElement element, string name)
    {
        if (!int.TryParse((string)element.Attribute(name), NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < 1)
        {
            throw new FormatException($"{element.Name}의 {name}은 1 이상의 정수여야 합니다.");
        }
        return value;
    }

    /// <summary><paramref name="xml"/> 전체를 검증해 <paramref name="rules"/> 또는 실패 사유 <paramref name="error"/>를 반환한다.</summary>
    internal static bool TryParse(string xml, out BattleScoreRules rules, out string error)
    {
        rules = null;
        if (string.IsNullOrWhiteSpace(xml))
        {
            error = "대전 점수 규칙이 비어 있습니다.";
            return false;
        }
        try
        {
            using (StringReader source = new StringReader(xml))
            using (XmlReader reader = XmlReader.Create(source))
            {
                XDocument document = XDocument.Load(reader);
                rules = new BattleScoreRules(document.Root);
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
}
