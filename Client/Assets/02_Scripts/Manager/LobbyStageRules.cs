using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Puzzle.Core;
using EnemyKind = LobbyDefenseBoard.EnemyKind;

/// <summary>로비 방어전의 적 능력치, 스테이지 편성과 성장 곡선, 봉쇄·유령·보상 수치를 XML에서 검증해 제공한다.</summary>
internal sealed class LobbyStageRules
{
    internal const string Address = "LobbyStageRules";
    private const int MaxValue = 1000000;
    internal int BoardWidth { get; }
    internal int BoardHeight { get; }
    internal int VisibleRows { get; }
    /// <summary>전장의 왼쪽 출현 구역과 오른쪽 도착 구역에 예약한 열 수다.</summary>
    internal int SpawnColumns { get; }
    internal int ExitColumns { get; }
    /// <summary>양쪽 몬스터 전용 구역을 제외한 전장의 최대 배치 수다.</summary>
    internal int MaxPlacedCards => (BoardWidth - SpawnColumns - ExitColumns) * BoardHeight;
    /// <summary>전장의 배치 가능 칸 수에 XML의 보유 비율을 적용한 정수 장수다.</summary>
    internal int CardInventoryLimit { get; }
    private readonly int _inventoryPercent;
    private const int InventoryLimitExclusive = 10000;

    /// <summary>이전 기기 저장본 <paramref name="saved"/>의 전장 크기로 이관 가능한 장수를 계산한다.
    /// 도착 열을 기록하지 않던 버전은 단일 출구로 복원하고 신규 구매에는 현재 한도만 쓴다.</summary>
    internal int ImportCardLimit(LobbyDefenseBoard.Progress saved)
    {
        int width = saved.Version == 2 ? BattleDefenseSnapshot.MinWidth : saved.BoardWidth;
        int height = saved.Version == 2 ? BattleDefenseSnapshot.MinHeight : saved.BoardHeight;
        if ((saved.Version != 2 && saved.Version != 3) || !BattleDefenseSnapshot.SupportsSize(width, height))
        {
            return CardInventoryLimit;
        }
        int slots;
        if (saved.SpawnColumns == 0 && saved.ExitColumns == 0)
        {
            slots = (width - SpawnColumns) * height - 1;
        }
        else if (saved.SpawnColumns > 0 && saved.ExitColumns > 0 && saved.SpawnColumns < width - saved.ExitColumns)
        {
            slots = (width - saved.SpawnColumns - saved.ExitColumns) * height;
        }
        else
        {
            return CardInventoryLimit;
        }
        return Math.Clamp(slots * _inventoryPercent / 100, CardInventoryLimit, InventoryLimitExclusive - 1);
    }

    /// <summary>방치형 보상 한 번에 지급하는 재화 한 종류와 수량이다.</summary>
    internal readonly struct IdleReward
    {
        internal readonly RewardType Currency;
        internal readonly string UnitKey;
        internal readonly ulong Amount;

        /// <summary><paramref name="currency"/>와 카드 ID <paramref name="unitKey"/>를 한 번에 <paramref name="amount"/>개 지급하도록 기록한다.</summary>
        internal IdleReward(RewardType currency, string unitKey, ulong amount)
        {
            Currency = currency;
            UnitKey = unitKey;
            Amount = amount;
        }
    }

    /// <summary>한 스테이지의 적 순서, 소환 간격, 웨이브 크기, 제한 시간과 최초·방치 보상이다.</summary>
    internal sealed class Stage
    {
        /// <summary>같은 웨이브 안에서 다음 적이 나오기까지의 초다.</summary>
        internal int Interval { get; }
        /// <summary>한 웨이브에 내보내는 최대 적 수다.</summary>
        internal int WaveSize { get; }
        /// <summary>편성에 적힌 적만 나올 때의 제한 시간(초)이다.</summary>
        internal int TimeLimit { get; }
        /// <summary>이 스테이지를 처음 클리어했을 때 주는 골드다.</summary>
        internal ulong FirstClearGold { get; }
        /// <summary>단계 성장으로 구한 적 체력에 이 편성만 곱하는 보정 비율(%)이며 100이면 보정이 없다.</summary>
        internal int HealthPercent { get; }
        /// <summary>이 스테이지가 최고 클리어 단계일 때 방치형 보상 한 번에 필요한 처치 웨이브 수다.</summary>
        internal int IdleWaves { get; }
        /// <summary>이 스테이지가 최고 클리어 단계일 때 <see cref="IdleWaves"/>마다 받는 보상이며 비어 있을 수 있다.</summary>
        internal IReadOnlyList<IdleReward> IdleRewards { get; }
        /// <summary>출현 순서대로 나열한 적 종류다. 추가 적은 처음부터 다시 따른다.</summary>
        internal IReadOnlyList<LobbyDefenseBoard.EnemyKind> Enemies { get; }

        /// <summary><paramref name="row"/>의 간격·웨이브·시간·보상·체력 보정과 공백으로 구분한 적 순서를 읽는다.</summary>
        internal Stage(XElement row)
        {
            Interval = Number(row, "interval", 1, 600);
            WaveSize = Number(row, "waveSize", 1, 1000);
            TimeLimit = Number(row, "timeLimit", 1, 36000);
            FirstClearGold = (ulong)Number(row, "firstClearGold", 0, MaxValue);
            HealthPercent = Number(row, "healthPercent", 1, 10000);
            string list = (string)row.Attribute("enemies");
            string[] names = list == null ? new string[0] : list.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 0 || names.Length > 1000)
            {
                throw new FormatException("Stage의 enemies에는 적 종류를 1~1000개 적어야 합니다.");
            }
            LobbyDefenseBoard.EnemyKind[] enemies = new LobbyDefenseBoard.EnemyKind[names.Length];
            for (int index = 0; index < names.Length; index++)
            {
                enemies[index] = ReadKind(names[index]);
                if (enemies[index] > EnemyKind.Guard)
                {
                    throw new FormatException("Stage에는 기본 적만 배치하고 추가 해적과 보스는 Pirates에서 편성해야 합니다.");
                }
            }
            Enemies = enemies;
            IdleWaves = Number(row, "idleWaves", 1, MaxValue);
            IdleRewards = ReadIdleRewards((string)row.Attribute("idleReward"));
        }

        /// <summary>`재화:수량`을 공백으로 나열한 <paramref name="list"/>를 읽는다. 빈 값이면 보상이 없다.</summary>
        private static IdleReward[] ReadIdleRewards(string list)
        {
            if (list == null)
            {
                throw new FormatException("Stage에 idleReward가 있어야 합니다. 보상이 없으면 빈 값으로 둡니다.");
            }
            string[] items = list.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            IdleReward[] rewards = new IdleReward[items.Length];
            for (int index = 0; index < items.Length; index++)
            {
                string[] parts = items[index].Split(':');
                RewardType currency = RewardKey.Parse(parts[0], out string unitKey);
                if (parts.Length != 2 || currency == RewardType.None ||
                    rewards.Any(reward => reward.Currency == currency && reward.UnitKey == unitKey) ||
                    !ulong.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out ulong amount) || amount < 1 || amount > MaxValue)
                {
                    throw new FormatException($"Stage의 idleReward 항목 '{items[index]}'은 중복 없는 '재화:1 이상의 수량'이어야 합니다.");
                }
                rewards[index] = new IdleReward(currency, unitKey, amount);
            }
            return rewards;
        }
    }

    private readonly int[] _health;
    private readonly int[] _attack;
    private const int CrewStages = 5;
    private readonly (EnemyKind First, EnemyKind Second, EnemyKind Boss)[] _crews;
    private readonly Stage[] _stages;
    private readonly int _loopStart;
    // 실제 단계 번호를 키로 사용해 같은 편성을 쓰는 다른 회차와 보상을 유지한다.
    private readonly Dictionary<int, (int HealthPercent, int TimeLimit)> _repeatOverrides =
        new Dictionary<int, (int HealthPercent, int TimeLimit)>();

    /// <summary>스테이지가 하나 오를 때마다 적 체력에 더하는 1단계 체력 대비 비율(%)이다.</summary>
    internal int HealthPercentPerStage { get; }
    /// <summary>스테이지가 하나 오를 때마다 적과 유령의 공격력에 더하는 1단계 공격력 대비 비율(%)이다.</summary>
    internal int AttackPercentPerStage { get; }
    /// <summary>편성표의 반복 구간을 한 바퀴 돌 때마다 각 스테이지에 추가하는 적 수다.</summary>
    internal int EnemiesPerCycle { get; }
    /// <summary>길이 막힌 적이 투사체 공격 유닛을 칠 때 공격력에 곱하는 비율(%)이다.</summary>
    internal int RangedDamagePercent { get; }
    internal BlockadePenalty Penalty { get; }
    /// <summary>근접 유닛을 친 적이 그 유닛의 공격력 중 되돌려 받는 비율(%)이며 0이면 반사 피해가 없다.</summary>
    internal int ReflectPercent { get; }
    /// <summary>등불유령이 막힌 길의 유닛을 칠 때 쓰는 1단계 공격력이다.</summary>
    internal int GhostAttack { get; }
    /// <summary>등불유령이 입구에 나타나는 간격(초)이다.</summary>
    internal int GhostSpawnSeconds { get; }
    /// <summary>방치형 보상으로 한 번에 인정하는 최대 비활성 시간(초)이다.</summary>
    internal int IdleMaxSeconds { get; }
    /// <summary>수령하지 않고 쌓아 둘 수 있는 방치형 보상 웨이브 수의 상한이다.</summary>
    internal int IdleMaxWaves { get; }

    /// <summary>실측 기록이 없을 때 쓰는 <paramref name="stage"/>의 웨이브 하나 기준 시간(초)으로, 제한 시간을 웨이브 수로 나눈 값이다.</summary>
    public int GetWaveSeconds(int stage)
    {
        Stage plan = GetStage(stage);
        int waves = 1 + (plan.Enemies.Count - 1) / plan.WaveSize;
        return Math.Max(1, plan.TimeLimit / waves);
    }

    /// <summary>서버가 최고 클리어 <paramref name="stage"/>의 방치형 보상으로 알린 <paramref name="currency"/> <paramref name="amount"/>개가
    /// 카드 ID <paramref name="unitKey"/>와 한도 도달 여부 <paramref name="capped"/>에 맞는지 확인한다.</summary>
    internal bool IsValidIdleGrant(int stage, RewardType currency, ulong amount, string unitKey, bool capped)
    {
        if (stage < 1 || amount < 1)
        {
            return false;
        }
        foreach (IdleReward reward in GetStage(stage).IdleRewards)
        {
            if (reward.Currency == currency && reward.UnitKey == unitKey)
            {
                return (capped || amount % reward.Amount == 0) && amount <= reward.Amount * (ulong)(IdleMaxWaves / GetStage(stage).IdleWaves);
            }
        }
        return false;
    }

    /// <summary>스테이지 적 한 기를 처치할 때 주는 골드다.</summary>
    internal ulong KillGold { get; }
    /// <summary>직접 편성한 스테이지 수이며 그 뒤 단계는 반복 구간의 편성을 되풀이한다.</summary>
    internal int StageCount => _stages.Length;

    /// <summary><paramref name="root"/>의 적·성장·봉쇄·유령·보상 항목과 스테이지 목록을 검증해 보관한다.</summary>
    private LobbyStageRules(XElement root)
    {
        if (root.Name != "LobbyStageRules")
        {
            throw new FormatException("최상위 요소는 LobbyStageRules여야 합니다.");
        }
        XElement board = Single(root, "DefenseBoard");
        BoardWidth = Number(board, "width", BattleDefenseSnapshot.MinWidth, BattleDefenseSnapshot.MaxWidth);
        BoardHeight = Number(board, "height", BattleDefenseSnapshot.MinHeight, BattleDefenseSnapshot.MaxHeight);
        VisibleRows = Number(board, "visibleRows", 5, BoardHeight);
        SpawnColumns = Number(board, "spawnColumns", 1, BoardWidth - 2);
        ExitColumns = Number(board, "exitColumns", 1, BoardWidth - SpawnColumns - 1);
        // 모든 배치 카드를 보유할 수 있어야 하며 1만 장 이상이 되는 설정은 로딩 단계에서 거부한다.
        _inventoryPercent = Number(board, "inventoryPercent", 100, (InventoryLimitExclusive * 100 - 1) / MaxPlacedCards);
        CardInventoryLimit = MaxPlacedCards * _inventoryPercent / 100;
        int kindCount = Enum.GetValues(typeof(LobbyDefenseBoard.EnemyKind)).Length;
        _health = new int[kindCount];
        _attack = new int[kindCount];
        foreach (XElement row in Single(root, "Enemies").Elements("Enemy"))
        {
            int kind = (int)ReadKind((string)row.Attribute("kind"));
            if (_health[kind] > 0)
            {
                throw new FormatException($"Enemy의 kind '{(string)row.Attribute("kind")}'가 중복됩니다.");
            }
            _health[kind] = Number(row, "health", 1, MaxValue);
            _attack[kind] = Number(row, "attack", 1, MaxValue);
        }
        if (_health.Contains(0))
        {
            throw new FormatException("Enemies에 기본 적과 해적단 전원의 능력치가 필요합니다.");
        }
        _crews = ReadCrews(Single(root, "Pirates"));
        XElement growth = Single(root, "Growth");
        HealthPercentPerStage = Number(growth, "healthPercentPerStage", 0, 10000);
        AttackPercentPerStage = Number(growth, "attackPercentPerStage", 0, 10000);
        EnemiesPerCycle = Number(growth, "enemiesPerCycle", 0, 1000);
        XElement blockade = Single(root, "Blockade");
        RangedDamagePercent = Number(blockade, "rangedDamagePercent", 0, 10000);
        Penalty = new BlockadePenalty
        {
            BonusSeconds = Number(blockade, "bonusSeconds", 1, int.MaxValue),
            MaxBonusDamage = Number(blockade, "maxBonusDamage", 1, int.MaxValue)
        };
        ReflectPercent = Number(blockade, "reflectPercent", 0, 10000);
        XElement ghost = Single(root, "Ghost");
        GhostAttack = Number(ghost, "attack", 1, MaxValue);
        GhostSpawnSeconds = Number(ghost, "spawnSeconds", 1, 3600);
        XElement reward = Single(root, "Reward");
        KillGold = (ulong)Number(reward, "killGold", 0, MaxValue);
        IdleMaxSeconds = Number(reward, "idleMaxHours", 1, 240) * 3600;
        IdleMaxWaves = Number(reward, "idleMaxWaves", 1, MaxValue);
        XElement stages = Single(root, "Stages");
        _stages = stages.Elements("Stage").Select(row => new Stage(row)).ToArray();
        if (_stages.Length == 0)
        {
            throw new FormatException("Stages에 Stage가 하나 이상 있어야 합니다.");
        }
        _loopStart = Number(stages, "loopFrom", 1, _stages.Length) - 1;
        foreach (XElement row in stages.Elements("RepeatOverride"))
        {
            int stage = Number(row, "stage", _stages.Length + 1, int.MaxValue);
            if (_repeatOverrides.ContainsKey(stage))
            {
                throw new FormatException($"RepeatOverride의 stage {stage}가 중복됩니다.");
            }
            _repeatOverrides.Add(stage, (Number(row, "healthPercent", 1, 10000), Number(row, "timeLimit", 1, 36000)));
        }
    }

    /// <summary><paramref name="pirates"/>의 해적을 한 부대에 한 번만 배정하고 보스와 일반 적의 자리를 확인한다.</summary>
    private static (EnemyKind First, EnemyKind Second, EnemyKind Boss)[] ReadCrews(XElement pirates)
    {
        HashSet<EnemyKind> assigned = new HashSet<EnemyKind> { EnemyKind.Scout, EnemyKind.Soldier, EnemyKind.Guard };
        List<(EnemyKind, EnemyKind, EnemyKind)> crews = new List<(EnemyKind, EnemyKind, EnemyKind)>();
        foreach (XElement row in pirates.Elements("Crew"))
        {
            EnemyKind first = ReadKind((string)row.Attribute("first"));
            EnemyKind second = ReadKind((string)row.Attribute("second"));
            EnemyKind boss = ReadKind((string)row.Attribute("boss"));
            if (LobbyDefenseBoard.IsBoss(first) || LobbyDefenseBoard.IsBoss(second) || !LobbyDefenseBoard.IsBoss(boss) ||
                !assigned.Add(first) || !assigned.Add(second) || !assigned.Add(boss))
            {
                throw new FormatException("Crew의 일반 해적 둘과 보스 한 명은 다른 부대나 기본 적과 중복될 수 없습니다.");
            }
            crews.Add((first, second, boss));
        }
        if (crews.Count == 0 || assigned.Count != Enum.GetValues(typeof(EnemyKind)).Length)
        {
            throw new FormatException("Pirates에 모든 해적단을 편성해야 합니다.");
        }
        return crews.ToArray();
    }

    /// <summary><paramref name="stage"/>의 0부터 세는 <paramref name="index"/>번째 적이다.
    /// 기존 웨이브 수와 보상을 유지하고 마지막 소환 한 자리만 보스로 바꾼다.</summary>
    internal EnemyKind GetEnemyKind(int stage, int index)
    {
        Stage plan = GetStage(stage);
        EnemyKind original = plan.Enemies[index % plan.Enemies.Count];
        if (stage <= StageCount)
        {
            return original;
        }
        int offset = stage - StageCount - 1;
        int step = offset % CrewStages;
        (EnemyKind first, EnemyKind second, EnemyKind boss) = _crews[offset / CrewStages % _crews.Length];
        if (step == CrewStages - 1 && index == GetEnemyCount(stage) - 1)
        {
            return boss;
        }
        if (step >= 2 && index > 0 && (index == 1 || original == EnemyKind.Soldier))
        {
            return second;
        }
        return index == 0 || original == EnemyKind.Scout ? first : original;
    }

    /// <summary>1부터 세는 <paramref name="stage"/>단계가 따르는 편성을 반환한다.</summary>
    internal Stage GetStage(int stage) =>
        stage <= _stages.Length ? _stages[stage - 1] : _stages[_loopStart + (stage - 1 - _stages.Length) % (_stages.Length - _loopStart)];

    /// <summary><paramref name="stage"/>단계에 출현하는 전체 적 수를 반환한다.</summary>
    internal int GetEnemyCount(int stage) => Limit(GetStage(stage).Enemies.Count + (long)GetExtraEnemies(stage));

    /// <summary><paramref name="stage"/>단계에 지정한 최종 제한 시간(초)을 우선하고 기본값은 적 수에 비례해 올림한다.</summary>
    internal int GetTimeLimit(int stage)
    {
        if (_repeatOverrides.TryGetValue(stage, out (int HealthPercent, int TimeLimit) adjustment))
        {
            return adjustment.TimeLimit;
        }
        Stage plan = GetStage(stage);
        return Limit(((long)plan.TimeLimit * GetEnemyCount(stage) + plan.Enemies.Count - 1) / plan.Enemies.Count);
    }

    /// <summary><paramref name="stage"/>단계에 나오는 <paramref name="kind"/>의 체력을 반환한다.</summary>
    internal int GetHealth(LobbyDefenseBoard.EnemyKind kind, int stage)
    {
        int percent = _repeatOverrides.TryGetValue(stage, out (int HealthPercent, int TimeLimit) adjustment)
            ? adjustment.HealthPercent : GetStage(stage).HealthPercent;
        return Grow(_health[(int)kind], HealthPercentPerStage, percent, stage);
    }

    /// <summary><paramref name="stage"/>단계의 <paramref name="kind"/>가 길을 막은 유닛을 칠 때의 공격력을 반환한다.</summary>
    internal int GetAttack(LobbyDefenseBoard.EnemyKind kind, int stage) => Grow(_attack[(int)kind], AttackPercentPerStage, 100, stage);

    /// <summary><paramref name="stage"/>단계의 등불유령이 길을 막은 유닛을 칠 때의 공격력을 반환한다.</summary>
    internal int GetGhostAttack(int stage) => Grow(GhostAttack, AttackPercentPerStage, 100, stage);

    /// <summary>편성표가 끝난 뒤 반복 구간에 들어선 횟수만큼 <paramref name="stage"/>단계에 더하는 적 수를 구한다.</summary>
    private long GetExtraEnemies(int stage)
    {
        if (stage <= _stages.Length)
        {
            return 0;
        }
        return (1L + (stage - 1 - _stages.Length) / (_stages.Length - _loopStart)) * EnemiesPerCycle;
    }

    /// <summary>1단계 값 <paramref name="value"/>에 단계마다 <paramref name="percentPerStage"/>%씩 더하고 편성의 <paramref name="stagePercent"/>% 보정을 곱한 <paramref name="stage"/>단계 값을 구한다.
    /// 정수 나눗셈만 써서 기기와 서버가 같은 값을 얻는다.</summary>
    private static int Grow(int value, int percentPerStage, int stagePercent, int stage) =>
        Limit(value * (100L + (long)percentPerStage * (stage - 1)) / 100 * stagePercent / 100);

    /// <summary><paramref name="value"/>를 저장과 계산에 안전한 양의 정수 범위로 제한한다.</summary>
    private static int Limit(long value) => (int)Math.Max(1, Math.Min(int.MaxValue / 2, value));

    /// <summary><paramref name="root"/> 아래에 하나만 있어야 하는 <paramref name="name"/> 항목을 반환한다.</summary>
    private static XElement Single(XElement root, string name)
    {
        XElement row = root.Element(name);
        if (row == null || row.ElementsAfterSelf(name).Any())
        {
            throw new FormatException($"{name} 항목은 하나여야 합니다.");
        }
        return row;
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

    /// <summary>적 종류 이름 <paramref name="text"/>를 등록된 열거형 값으로 읽는다.</summary>
    private static LobbyDefenseBoard.EnemyKind ReadKind(string text)
    {
        if (!Enum.TryParse(text, out LobbyDefenseBoard.EnemyKind kind) || !Enum.IsDefined(typeof(LobbyDefenseBoard.EnemyKind), kind) ||
            kind.ToString() != text)
        {
            throw new FormatException($"적 종류 '{text}'를 인식할 수 없습니다.");
        }
        return kind;
    }

    /// <summary><paramref name="xml"/> 전체를 검증해 <paramref name="rules"/> 또는 실패 사유 <paramref name="error"/>를 반환한다.</summary>
    internal static bool TryParse(string xml, out LobbyStageRules rules, out string error)
    {
        rules = null;
        if (string.IsNullOrWhiteSpace(xml))
        {
            error = "로비 스테이지 규칙이 비어 있습니다.";
            return false;
        }
        try
        {
            using (StringReader source = new StringReader(xml))
            using (XmlReader reader = XmlReader.Create(source))
            {
                rules = new LobbyStageRules(XDocument.Load(reader).Root);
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
