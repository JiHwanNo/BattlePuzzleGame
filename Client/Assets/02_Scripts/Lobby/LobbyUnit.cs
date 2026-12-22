using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Puzzle.Core;
#if !PUZZLE_SERVER
using UnityEngine;
#endif

/// <summary>카드 ID로 조회하는 원본 능력치와 전투·표시 방식을 보관하고, 검증된 XML 목록을 한 세션에서 공유한다.</summary>
internal sealed class LobbyUnit
{
    internal const string CatalogAddress = "LobbyUnitCatalog";
    // 현재 뽑기 범위는 XML에서 읽고, 과거에 지급한 점수는 이 저장 형식의 표현 범위 안에서 보존한다.
    internal const int MaxSupportedBonus = 10000;
    private const int MaxDurationSeconds = int.MaxValue / GameSpec.LogicFramesPerSecond;
    private static CatalogData _current;

    internal readonly string Key;
    internal readonly int CatalogIndex;
    /// <summary>카드 이름을 가리키는 문구 표의 로컬 키다.</summary>
    internal readonly string Name;
    /// <summary>전투 거리 분류를 가리키는 문구 표의 로컬 키다. 트랩에는 없다.</summary>
    internal readonly string DistanceTag;
    internal readonly LobbyDefenseBoard.Piece Role;
    internal readonly VisualStyle Visual;
    internal readonly string PrefabPath;
    internal readonly int BaseAttack;
    internal readonly int BaseDefense;
    internal readonly int BaseHealth;
    /// <summary>배치 칸을 기준으로 기본 공격의 표적을 고를 수 있는 칸이다. 공격하지 않는 카드는 비어 있다.</summary>
    internal readonly AttackArea Area;
    /// <summary>기본 공격 주기(논리 틱)다. 공격하지 않는 카드는 0이다.</summary>
    internal readonly int AttackIntervalFrames;
    private readonly int _attackReferenceTicks;

    /// <summary>뽑기 공격 점수 <paramref name="points"/>를 기본 공격 주기에 비례해 반올림한다. 트랩과 방벽은 원래 점수를 유지한다.</summary>
    internal long ScaleAttackBonus(int points)
    {
        if (AttackIntervalFrames == 0)
        {
            return points;
        }
        return ((long)points * AttackIntervalFrames + _attackReferenceTicks / 2) / _attackReferenceTicks;
    }
    /// <summary>화면에 표시할 초 단위 공격 주기다.</summary>
    internal float AttackIntervalSeconds => (float)AttackIntervalFrames / GameSpec.LogicFramesPerSecond;
    internal readonly UnitTrait Trait;
    internal readonly TrapEffect Effect;
    internal readonly int EffectValue;
    internal readonly int RechargeSeconds;
    internal readonly int BonusPointsPerSecond;
    internal static bool IsLoaded => _current != null;
    internal static IReadOnlyList<LobbyUnit> Catalog => _current.Units;
    internal static IReadOnlyList<LobbyUnit> Starters => _current.Starters;
    internal static LobbyUnit Ghost => _current.Ghost;
    internal static GrowthRules Growth => _current.Growth;
    internal static int DrawBonusMax => _current.DrawBonusMax;
    internal static IReadOnlyList<GradeRule> Grades => _current.Grades;

    /// <summary>카드에 지정한 이미지 시트 또는 파츠 프리팹의 표시 방식을 구분한다.</summary>
    internal enum VisualStyle { RabbitAtlas, TrapIcon, TurtleRig, RosterRig }

    /// <summary>등급별 분해 보상, 강화 상한과 체력 회복·회복약 지급 설정을 보관한다.</summary>
    internal sealed class GrowthRules
    {
        public readonly int CardPointPerGrade;
        public readonly int CapPerGrade;
        public readonly int RecoverySeconds;
        public readonly int InitialPotions;
        public readonly int ClearPotions;
        private readonly int _potionStageInterval;

        /// <summary>첫 클리어 <paramref name="stage"/>에 지급하는 물약의 회복량을 구한다.</summary>
        internal int ClearPotionPower(int stage) => ((stage - 1) / _potionStageInterval) switch
        {
            0 => 10,
            1 => 30,
            2 => 50,
            _ => 100
        };

        /// <summary><paramref name="row"/>의 보상·상한이 <paramref name="gradeCount"/>단계까지 안전한 정수인지 확인한다.</summary>
        internal GrowthRules(XElement row, int gradeCount)
        {
            RecoverySeconds = Number(row, "recoverySeconds", 1, 86400);
            InitialPotions = Number(row, "initialPotions", 0, 10000);
            ClearPotions = Number(row, "clearPotions", 0, 10000);
            _potionStageInterval = Number(row, "potionStageInterval", 1, 10000);
            CardPointPerGrade = Number(row, "cardPointPerGrade", 1, int.MaxValue / gradeCount);
            CapPerGrade = Number(row, "capPerGrade", 1, (int.MaxValue - MaxSupportedBonus - 1) / gradeCount);
        }
    }

    /// <summary>한 별 등급을 시작하는 보너스 합, 등급 이름과 별 아이콘 정보를 보관한다.</summary>
    internal sealed class GradeRule
    {
        public readonly int MinBonus;
        /// <summary>등급 이름을 가리키는 문구 표의 로컬 키다.</summary>
        public readonly string Name;
        public readonly int Stars;
        public readonly bool Gold;
        /// <summary>현재 뽑기 상한 안에서 이 등급에 드는 마지막 보너스 합계다.</summary>
        internal int BandEnd { get; private set; }

        /// <summary><paramref name="row"/>의 등급 시작점과 현재 카드 UI에 표시할 별을 읽는다.</summary>
        internal GradeRule(XElement row)
        {
            MinBonus = Number(row, "minBonus", 0, MaxSupportedBonus * 3);
            Name = Text(row, "name");
            Stars = Number(row, "stars", 1, 4);
            if (!bool.TryParse(Text(row, "gold"), out Gold))
            {
                throw new FormatException("Grade의 gold는 true 또는 false여야 합니다.");
            }
            // 기존 카탈로그의 마지막 금별 등급은 개봉과 보유 카드에 모두 4성으로 표시한다.
            if (Gold && Stars == 3 && Name == "grade.gold3")
            {
                Stars = 4;
            }
        }

        /// <summary>카드 상세에 표시할 등급 범위의 끝을 <paramref name="end"/>로 정한다.</summary>
        internal void SetBand(int end)
        {
            BandEnd = end;
        }
    }

    /// <summary>한 XML에 있는 전체 카드·시작 명단·등급을 검증한 뒤 ID와 과거 종류 번호의 색인을 함께 제공한다.</summary>
    private sealed class CatalogData
    {
        public readonly Dictionary<string, LobbyUnit> ById = new Dictionary<string, LobbyUnit>(StringComparer.Ordinal);
        public readonly Dictionary<int, LobbyUnit> ByLegacyKind = new Dictionary<int, LobbyUnit>();
        public readonly IReadOnlyList<LobbyUnit> Units;
        public readonly IReadOnlyList<LobbyUnit> Starters;
        public readonly IReadOnlyList<GradeRule> Grades;
        public readonly LobbyUnit Ghost;
        public readonly GrowthRules Growth;
        public readonly int DrawBonusMax;

        /// <summary><paramref name="root"/>의 규칙과 카드를 임시 목록에 읽고 모든 참조가 유효한지 검사한다.</summary>
        internal CatalogData(XElement root)
        {
            if (root.Name != "LobbyUnitCatalog")
            {
                throw new FormatException("최상위 요소는 LobbyUnitCatalog여야 합니다.");
            }
            XElement draw = Single(root, "Draw");
            DrawBonusMax = Number(draw, "maxBonus", 0, MaxSupportedBonus);
            int referenceTicks = Number(draw, "attackReferenceTicks", 1, int.MaxValue);
            List<GradeRule> grades = new List<GradeRule>();
            foreach (XElement row in Rows(root, "Grades", "Grade"))
            {
                GradeRule grade = new GradeRule(row);
                bool firstGrade = grades.Count == 0;
                if ((firstGrade && grade.MinBonus != 0) || (!firstGrade && grade.MinBonus <= grades[grades.Count - 1].MinBonus))
                {
                    throw new FormatException("등급은 보너스 0점부터 시작하고 시작 점수가 오름차순이어야 합니다.");
                }
                grades.Add(grade);
            }
            for (int i = 0; i < grades.Count; i++)
            {
                int end = Math.Max(DrawBonusMax * 3, grades[i].MinBonus);
                if (i + 1 < grades.Count)
                {
                    end = grades[i + 1].MinBonus - 1;
                }
                grades[i].SetBand(end);
            }
            Grades = grades.AsReadOnly();
            Growth = new GrowthRules(Single(root, "Growth"), grades.Count);

            List<LobbyUnit> units = new List<LobbyUnit>();
            int maxGrowth = Growth.CapPerGrade * grades.Count;
            foreach (XElement row in Rows(root, "Cards", "Card"))
            {
                LobbyUnit unit = new LobbyUnit(row, units.Count, maxGrowth, referenceTicks);
                if (!ById.TryAdd(unit.Key, unit))
                {
                    throw new FormatException($"중복된 카드 ID '{unit.Key}'입니다.");
                }
                if (row.Attribute("legacyKind") != null)
                {
                    int legacyKind = Number(row, "legacyKind", 0, int.MaxValue);
                    if (!ByLegacyKind.TryAdd(legacyKind, unit))
                    {
                        throw new FormatException($"중복된 과거 종류 번호 {legacyKind}입니다.");
                    }
                }
                units.Add(unit);
            }
            Units = units.AsReadOnly();
            Ghost = new LobbyUnit(Single(root, "Ghost"), -1, maxGrowth, referenceTicks);
            if (ById.ContainsKey(Ghost.Key))
            {
                throw new FormatException("유령과 보유 카드의 ID가 겹칩니다.");
            }
            List<LobbyUnit> starters = new List<LobbyUnit>();
            foreach (XElement row in Rows(root, "Starters", "Card"))
            {
                string id = Text(row, "id");
                if (!ById.TryGetValue(id, out LobbyUnit unit) || starters.Contains(unit))
                {
                    throw new FormatException($"시작 카드 '{id}'가 없거나 중복됐습니다.");
                }
                starters.Add(unit);
            }
            Starters = starters.AsReadOnly();
        }
    }

    /// <summary><paramref name="row"/>의 영구 ID·표시·능력치를 <paramref name="index"/> 순서로 읽고 <paramref name="maxGrowth"/>를 더할 수 있는지 검사한다.</summary>
    /// <remarks>공격 보너스의 기준 간격은 <paramref name="referenceTicks"/>다.</remarks>
    private LobbyUnit(XElement row, int index, int maxGrowth, int referenceTicks)
    {
        Key = Text(row, "id");
        CatalogIndex = index;
        Name = Text(row, "name");
        if (row.Name == "Ghost")
        {
            PrefabPath = ReadPrefab(row);
            Visual = VisualStyle.RosterRig;
            return;
        }
        Role = ReadEnum<LobbyDefenseBoard.Piece>(row, "role");
        if (Role == LobbyDefenseBoard.Piece.Empty)
        {
            throw new FormatException($"카드 '{Key}'의 role은 Archer, Wall 또는 Trap이어야 합니다.");
        }
        Visual = ReadEnum<VisualStyle>(row, "visual");
        if (Visual == VisualStyle.RosterRig || Visual == VisualStyle.TurtleRig)
        {
            PrefabPath = ReadPrefab(row);
        }
        if (Role != LobbyDefenseBoard.Piece.Trap)
        {
            DistanceTag = Text(row, "distance");
        }
        int maxBase = int.MaxValue - MaxSupportedBonus - maxGrowth;
        BaseAttack = Number(row, "attack", 0, maxBase);
        BaseDefense = Number(row, "defense", 0, maxBase);
        BaseHealth = Number(row, "health", 1, maxBase);
        // 전장 크기를 줄인 뒤에도 기존 카드와 기록을 복원할 수 있도록 최소 전장을 기준으로 검증한다.
        int maxReach = Math.Max(Puzzle.Core.BattleDefenseSnapshot.MinWidth, Puzzle.Core.BattleDefenseSnapshot.MinHeight) - 1;
        Area = new AttackArea(ReadEnum<AttackShape>(row, "attackShape"), Number(row, "reachLeft", 0, maxReach),
            Number(row, "reachRight", 0, maxReach), Number(row, "reachUp", 0, maxReach), Number(row, "reachDown", 0, maxReach));
        if (!Area.IsValid(maxReach))
        {
            throw new FormatException($"카드 '{Key}'의 Diamond 범위는 네 방향 도달 칸 수가 같아야 합니다.");
        }
        AttackIntervalFrames = Number(row, "attackIntervalTicks", 0, int.MaxValue);
        _attackReferenceTicks = referenceTicks;
        if (BaseAttack + ScaleAttackBonus(MaxSupportedBonus) + maxGrowth > int.MaxValue)
        {
            throw new FormatException($"카드 '{Key}'의 보정 후 공격력이 정수 범위를 넘습니다.");
        }
        bool attacks = AttackIntervalFrames > 0;
        if (row.Attribute("trait") != null)
        {
            Trait = ReadEnum<UnitTrait>(row, "trait");
            if (!attacks || Trait == UnitTrait.None)
            {
                throw new FormatException($"카드 '{Key}'의 공격 여부와 고유 특성을 확인하세요.");
            }
        }
        // 공격하는 카드만 범위를 갖고, 사수는 반드시 공격하며 트랩은 밟을 때만 발동한다.
        if (attacks == Area.IsEmpty || (Role == LobbyDefenseBoard.Piece.Archer && !attacks) ||
            (Role == LobbyDefenseBoard.Piece.Trap && attacks))
        {
            throw new FormatException($"카드 '{Key}'의 역할에 맞는 공격 간격과 공격 범위를 확인하세요.");
        }
        if (Role == LobbyDefenseBoard.Piece.Trap)
        {
            Effect = row.Attribute("effect") == null ? TrapEffect.Stun : ReadEnum<TrapEffect>(row, "effect");
            if (Visual != VisualStyle.TrapIcon)
            {
                throw new FormatException($"트랩 '{Key}'의 표시 방식을 확인하세요.");
            }
            if (Effect == TrapEffect.Stun)
            {
                EffectValue = Number(row, "stunSeconds", 1, MaxDurationSeconds);
            }
            else if (Effect != TrapEffect.Fire && Effect != TrapEffect.Lightning)
            {
                EffectValue = Number(row, "effectValue", 1, MaxDurationSeconds);
            }
            RechargeSeconds = Number(row, "rechargeSeconds", 1, MaxDurationSeconds);
            BonusPointsPerSecond = Number(row, "bonusPointsPerSecond", 1, int.MaxValue);
            if (EffectValue + ((long)MaxSupportedBonus + maxGrowth) / BonusPointsPerSecond > MaxDurationSeconds)
            {
                throw new FormatException($"트랩 '{Key}'의 강화 후 효과가 프레임 범위를 넘습니다.");
            }
        }
    }

    /// <summary><paramref name="parent"/>에서 반드시 하나만 있어야 하는 <paramref name="name"/> 요소를 반환한다.</summary>
    private static XElement Single(XElement parent, string name)
    {
        XElement element = parent.Element(name);
        if (element == null || element.ElementsAfterSelf(name).Any())
        {
            throw new FormatException($"{name} 요소가 하나여야 합니다.");
        }
        return element;
    }

    /// <summary><paramref name="root"/> 아래 <paramref name="section"/>의 행이 모두 <paramref name="name"/>이고 한 개 이상인지 검사한다.</summary>
    private static IEnumerable<XElement> Rows(XElement root, string section, string name)
    {
        XElement parent = Single(root, section);
        if (!parent.HasElements)
        {
            throw new FormatException($"{section} 목록이 비었습니다.");
        }
        foreach (XElement row in parent.Elements())
        {
            if (row.Name != name)
            {
                throw new FormatException($"{section}의 행 이름은 {name}이어야 합니다.");
            }
            yield return row;
        }
    }

    /// <summary><paramref name="row"/>의 필수 문자열 속성 <paramref name="name"/>을 읽는다.</summary>
    private static string Text(XElement row, string name)
    {
        string value = (string)row.Attribute(name);
        if (string.IsNullOrWhiteSpace(value) || value.Trim() != value)
        {
            throw new FormatException($"{row.Name}의 {name} 값이 비었거나 앞뒤에 공백이 있습니다.");
        }
        return value;
    }

    /// <summary><paramref name="row"/>의 <paramref name="name"/>을 <paramref name="min"/>~<paramref name="max"/> 범위의 정수로 읽는다.</summary>
    private static int Number(XElement row, string name, int min, int max)
    {
        if (!int.TryParse((string)row.Attribute(name), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
            value < min || value > max)
        {
            throw new FormatException($"{row.Name}의 {name}가 {min}~{max} 범위의 정수여야 합니다.");
        }
        return value;
    }

    /// <summary><paramref name="row"/>의 <paramref name="name"/>을 등록된 열거형 이름으로 읽는다.</summary>
    private static T ReadEnum<T>(XElement row, string name) where T : struct, Enum
    {
        string text = Text(row, name);
        if (!Enum.TryParse(text, out T value) || !Enum.IsDefined(typeof(T), value) || value.ToString() != text)
        {
            throw new FormatException($"{row.Name}의 {name} 값 '{text}'를 인식할 수 없습니다.");
        }
        return value;
    }

    /// <summary><paramref name="row"/>의 프리팹 경로가 Resources의 Prefab 하위인지 확인한다.</summary>
    private static string ReadPrefab(XElement row)
    {
        string path = Text(row, "prefab");
        if (!path.StartsWith("Prefab/", StringComparison.Ordinal) || path.EndsWith("/", StringComparison.Ordinal) ||
            path.Contains("..") || path.Contains("//") || path.Contains("\\"))
        {
            throw new FormatException($"올바르지 않은 프리팹 경로 '{path}'입니다.");
        }
        return path;
    }

#if !PUZZLE_SERVER
    /// <summary>새 플레이 세션에서 이전 세션의 테이블을 비운다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCatalog() => _current = null;
#endif

    /// <summary>로컬 또는 서버에서 받은 <paramref name="xml"/>을 한 세션에 한 번 등록하고 실패 이유를 <paramref name="error"/>로 반환한다.</summary>
    internal static bool TryInitialize(string xml, out string error)
    {
        if (IsLoaded || string.IsNullOrWhiteSpace(xml))
        {
            error = IsLoaded ? "이번 세션에 이미 카드 목록을 적용했습니다." : "카드 목록이 비어 있습니다.";
            return false;
        }
        try
        {
            using (StringReader source = new StringReader(xml))
            using (XmlReader reader = XmlReader.Create(source))
            {
                _current = new CatalogData(XElement.Load(reader));
            }
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is FormatException || exception is XmlException)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>영구 식별자 <paramref name="id"/>의 보유 카드 정의를 <paramref name="unit"/>에 반환한다.</summary>
    internal static bool TryGetById(string id, out LobbyUnit unit)
    {
        unit = null;
        return IsLoaded && id != null && _current.ById.TryGetValue(id, out unit);
    }

    /// <summary>이전 저장본의 종류 번호 <paramref name="kind"/>에 해당하는 정의를 <paramref name="unit"/>에 반환한다.</summary>
    internal static bool TryGetByLegacyKind(int kind, out LobbyUnit unit)
    {
        unit = null;
        return IsLoaded && _current.ByLegacyKind.TryGetValue(kind, out unit);
    }
}


/// <summary>인벤토리의 카드 한 장에 뽑기 결과와 전장 배치 상태를 보관한다.</summary>
[Serializable]
internal sealed class LobbyCard
{
    // 과거 저장본의 종류 번호도 읽고, 이후에는 카탈로그 순서와 무관한 키를 보관한다.
    public int Kind;
    public string UnitKey;
    // 별 등급은 뽑기 보너스로만 계산하고 모래로 올린 점수는 별도로 보관한다.
    public int Attack;
    public int Defense;
    public int Health;
    public int AttackGrowth;
    public int DefenseGrowth;
    public int HealthGrowth;
    public int Cell = -1;
    public int RemainingHealth;
    public long RecoveryEndUtc;
    // 회복 도중 최대 체력을 강화해도 이미 회복한 양과 남은 시간은 그대로 유지한다.
    public int RecoveryMaxHealth;

    /// <summary>회수·파괴 당시 부족한 체력의 비율만큼 회복 시간을 올림한다.</summary>
    private int RecoveryDuration()
    {
        int maximum = RecoveryMaxHealth > 0 ? RecoveryMaxHealth : TotalHealth;
        long missing = Math.Clamp(TotalHealth - RemainingHealth, 0, maximum);
        return (int)((missing * LobbyUnit.Growth.RecoverySeconds + maximum - 1) / maximum);
    }

    /// <summary>미배치 카드의 남은 치료 시간을 서버 시각 <paramref name="now"/>로 구한다. -1은 서버 확인 대기 상태다.</summary>
    internal int RecoveryLeft(long now)
    {
        if (Cell >= 0 || RecoveryEndUtc == 0 || Unit.Role == LobbyDefenseBoard.Piece.Trap)
        {
            return 0;
        }
        int duration = RecoveryDuration();
        return RecoveryEndUtc < 0 ? duration : (int)Math.Clamp(RecoveryEndUtc - now, 0L, duration);
    }

    /// <summary>서버 시각 <paramref name="now"/>에서의 체력이다. 원본 체력은 치료 시작 시점 기준으로 보존한다.</summary>
    internal int HealthAt(long now)
    {
        if (Cell >= 0)
        {
            return RemainingHealth;
        }
        int left = RecoveryLeft(now);
        if (left == 0)
        {
            return TotalHealth;
        }
        int maximum = RecoveryMaxHealth > 0 ? RecoveryMaxHealth : TotalHealth;
        int seconds = LobbyUnit.Growth.RecoverySeconds;
        int missing = (int)(((long)left * maximum + seconds - 1) / seconds);
        return Math.Max(RemainingHealth, TotalHealth - missing);
    }

    /// <summary>서버가 확정한 <paramref name="now"/>부터 부족한 체력만큼 회복한다. 0이면 요청 확인을 기다린다.</summary>
    internal void BeginRecovery(long now)
    {
        RemainingHealth = Math.Clamp(RemainingHealth, 0, TotalHealth);
        if (Unit.Role == LobbyDefenseBoard.Piece.Trap || RemainingHealth == TotalHealth)
        {
            Recover();
            return;
        }
        RecoveryMaxHealth = TotalHealth;
        RecoveryEndUtc = now > 0 ? now + RecoveryDuration() : -1;
    }

    /// <summary>완전 회복하고 진행 중인 회복 시간을 지운다.</summary>
    internal void Recover()
    {
        RemainingHealth = TotalHealth;
        RecoveryEndUtc = 0;
        RecoveryMaxHealth = 0;
    }

    public TraitState Skill;
    public int ReadyAt;

    /// <summary>팩에서 뽑힌 카드 목록의 고정 ID와 보너스를 검사하고 현재 카탈로그 순서에 맞춘다.</summary>
    internal static bool RestoreDrawn(IReadOnlyList<LobbyCard> cards)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            LobbyCard card = cards[i];
            if (card == null || string.IsNullOrEmpty(card.UnitKey) || !card.ResolveUnit() ||
                (uint)card.Attack > LobbyUnit.MaxSupportedBonus || (uint)card.Defense > LobbyUnit.MaxSupportedBonus ||
                (uint)card.Health > LobbyUnit.MaxSupportedBonus || card.Cell != -1 ||
                card.AttackGrowth != 0 || card.DefenseGrowth != 0 || card.HealthGrowth != 0)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>첫 결제, 직접 선택, 자동 개봉 중 하나에 맞는 공개 상태인지 서버와 클라이언트에서 함께 검사한다.</summary>
    internal static bool RestorePack(int total, IReadOnlyList<LobbyCard> won, LobbyCard[] revealed, int choice)
    {
        if ((total != 1 && total != 5 && total != 10) || won == null || revealed == null ||
            won.Count > total || !RestoreDrawn(won))
        {
            return false;
        }
        if (choice == -1)
        {
            return revealed.Length == 0 && (won.Count == 0 || (total > 1 && won.Count == total));
        }
        if ((uint)choice >= 5 || won.Count == 0 || revealed.Length != 5 || !RestoreDrawn(revealed))
        {
            return false;
        }
        LobbyCard last = won[won.Count - 1];
        LobbyCard picked = revealed[choice];
        return last.UnitKey == picked.UnitKey && last.Attack == picked.Attack &&
            last.Defense == picked.Defense && last.Health == picked.Health;
    }

    /// <summary>저장된 식별자로 카탈로그 번호를 복원하고 예전 번호형 저장본에 식별자를 채운다.</summary>
    internal bool ResolveUnit()
    {
        if (TryFindUnit(out LobbyUnit unit))
        {
            Kind = unit.CatalogIndex;
            UnitKey = unit.Key;
            return true;
        }
        return false;
    }

    /// <summary>이 장의 영구 ID 또는 과거 저장 번호로 찾은 카드 원본을 <paramref name="unit"/>에 반환한다.</summary>
    private bool TryFindUnit(out LobbyUnit unit)
    {
        if (string.IsNullOrEmpty(UnitKey))
        {
            return LobbyUnit.TryGetByLegacyKind(Kind, out unit);
        }
        return LobbyUnit.TryGetById(UnitKey, out unit);
    }

    internal LobbyUnit Unit
    {
        get
        {
            if (TryFindUnit(out LobbyUnit unit))
            {
                return unit;
            }
            throw new InvalidOperationException($"카드 ID '{UnitKey}', 과거 번호 {Kind}에 해당하는 정의가 없습니다.");
        }
    }
    internal int AttackBonus => (int)Unit.ScaleAttackBonus(Attack);
    internal int TotalAttack => Unit.BaseAttack + AttackBonus + AttackGrowth;
    internal int TotalDefense => Unit.BaseDefense + Defense + DefenseGrowth;
    internal int TotalHealth => Unit.BaseHealth + Health + HealthGrowth;
    internal int BonusTotal => Attack + Defense + Health;
    private int GradeIndex
    {
        get
        {
            int total = BonusTotal;
            for (int index = LobbyUnit.Grades.Count - 1; index > 0; index--)
            {
                if (total >= LobbyUnit.Grades[index].MinBonus)
                {
                    return index;
                }
            }
            return 0;
        }
    }
    internal int StarCount => LobbyUnit.Grades[GradeIndex].Stars;
    internal bool HasGoldStars => LobbyUnit.Grades[GradeIndex].Gold;
    internal string Grade => LobbyUnit.Grades[GradeIndex].Name;
    internal LobbyUnit.GradeRule GradeRule => LobbyUnit.Grades[GradeIndex];
    internal int GrowthLimit => (GradeIndex + 1) * LobbyUnit.Growth.CapPerGrade;
    internal int SalvageCardPoint => (GradeIndex + 1) * LobbyUnit.Growth.CardPointPerGrade;

    internal const int FusionOutcomeCount = 8;

    /// <summary>합성 결과에서 가능한 별 등급과 새 상한 때문에 사라지는 능력치별 최대 강화 점수를 보관한다.</summary>
    internal struct FusionPreview
    {
        public string LowestGrade;
        public string HighestGrade;
        public int MaxAttackLoss;
        public int MaxDefenseLoss;
        public int MaxHealthLoss;
    }

    /// <summary><paramref name="first"/>와 <paramref name="second"/>에서 가능한 여덟 조합의 등급과 강화 손실을 계산한다.</summary>
    internal static FusionPreview PreviewFusion(LobbyCard first, LobbyCard second)
    {
        FusionPreview preview = default;
        LobbyCard result = new LobbyCard();
        int lowestGrade = LobbyUnit.Grades.Count - 1;
        int highestGrade = 0;
        for (int selection = 0; selection < FusionOutcomeCount; selection++)
        {
            result.InheritStats(first, second, selection, out int attackLoss, out int defenseLoss, out int healthLoss);
            int grade = result.GradeIndex;
            lowestGrade = Math.Min(lowestGrade, grade);
            highestGrade = Math.Max(highestGrade, grade);
            preview.MaxAttackLoss = Math.Max(preview.MaxAttackLoss, attackLoss);
            preview.MaxDefenseLoss = Math.Max(preview.MaxDefenseLoss, defenseLoss);
            preview.MaxHealthLoss = Math.Max(preview.MaxHealthLoss, healthLoss);
        }
        preview.LowestGrade = LobbyUnit.Grades[lowestGrade].Name;
        preview.HighestGrade = LobbyUnit.Grades[highestGrade].Name;
        return preview;
    }

    /// <summary><paramref name="first"/>와 <paramref name="second"/>의 능력치를 <paramref name="selection"/> 조합대로 물려받은 미배치 카드를 만든다.</summary>
    internal static LobbyCard CreateFusionResult(LobbyCard first, LobbyCard second, int selection)
    {
        LobbyCard result = new LobbyCard();
        result.InheritStats(first, second, selection, out _, out _, out _);
        return result;
    }

    /// <summary><paramref name="selection"/>의 세 비트로 <paramref name="first"/>·<paramref name="second"/>에서 공격·방어·체력의 출처를 고르고,
    /// 새 등급의 상한을 넘어 깎인 강화량을 <paramref name="attackLoss"/>·<paramref name="defenseLoss"/>·<paramref name="healthLoss"/>에 담는다.</summary>
    private void InheritStats(LobbyCard first, LobbyCard second, int selection, out int attackLoss, out int defenseLoss, out int healthLoss)
    {
        LobbyCard attackSource = (selection & 1) == 0 ? first : second;
        LobbyCard defenseSource = (selection & 2) == 0 ? first : second;
        LobbyCard healthSource = (selection & 4) == 0 ? first : second;
        Kind = first.Kind;
        UnitKey = first.Unit.Key;
        Attack = attackSource.Attack;
        Defense = defenseSource.Defense;
        Health = healthSource.Health;

        int limit = GrowthLimit;
        AttackGrowth = Math.Min(attackSource.AttackGrowth, limit);
        DefenseGrowth = Math.Min(defenseSource.DefenseGrowth, limit);
        HealthGrowth = Math.Min(healthSource.HealthGrowth, limit);
        Recover();
        attackLoss = attackSource.AttackGrowth - AttackGrowth;
        defenseLoss = defenseSource.DefenseGrowth - DefenseGrowth;
        healthLoss = healthSource.HealthGrowth - HealthGrowth;
    }

    /// <summary>한 번에 강화할 수 있는 카드 능력치를 구분한다.</summary>
    internal enum Stat { Attack, Defense, Health }

    /// <summary><paramref name="stat"/>에 투자한 강화 점수를 반환한다.</summary>
    internal int GrowthPoints(Stat stat)
    {
        switch (stat)
        {
            case Stat.Attack: return AttackGrowth;
            case Stat.Defense: return DefenseGrowth;
            case Stat.Health: return HealthGrowth;
            default: throw new ArgumentOutOfRangeException(nameof(stat));
        }
    }

    /// <summary><paramref name="stat"/>의 뽑기·강화를 포함한 현재 전투 값을 반환한다.</summary>
    internal int TotalStat(Stat stat)
    {
        switch (stat)
        {
            case Stat.Attack: return TotalAttack;
            case Stat.Defense: return TotalDefense;
            case Stat.Health: return TotalHealth;
            default: throw new ArgumentOutOfRangeException(nameof(stat));
        }
    }
}
