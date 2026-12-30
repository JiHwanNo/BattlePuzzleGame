using System;
using System.Collections.Generic;
using Puzzle.Core;

/// <summary>로비 방어전의 배치, 보유 카드, 최단 경로와 스테이지 전투를 관리한다.</summary>
internal sealed class LobbyDefenseBoard : ITraitField
{
    int ITraitField.Columns => Width;
    int ITraitField.Cells => Count;
    /// <summary>이웃 <paramref name="cell"/>의 특성을 조회한다.</summary>
    UnitTrait ITraitField.TraitAt(int cell) => _lineup[cell] == null ? UnitTrait.None : _lineup[cell].Unit.Trait;
    /// <summary>배치된 <paramref name="cell"/>의 특성 상태를 직접 갱신한다.</summary>
    ref TraitState ITraitField.StateAt(int cell) => ref _lineup[cell].Skill;

    public int Width => _rules.BoardWidth;
    public int Height => _rules.BoardHeight;
    internal int VisibleRows => _rules.VisibleRows;
    public int Entrance => CentralCell(Width, Height);
    public int Exit => Entrance + Width - 1;

    /// <summary><paramref name="width"/>열, <paramref name="height"/>행에서 중앙 두 행 중 위쪽을 입구로 삼는다.</summary>
    private static int CentralCell(int width, int height) => (height - 1) / 2 * width;

    public int SpawnColumnCount => _rules.SpawnColumns;
    public int ExitColumnCount => _rules.ExitColumns;
    public int SpawnCellCount => SpawnColumnCount * Height;
    private const int IdleSecondsPerUnit = ReturnReward.IdleSecondsPerUnit;
    private int Count => Width * Height;
    public const int InvalidPlacement = -2;

    /// <summary><paramref name="trap"/>의 방어 보너스를 지속 시간, 감속 걸음 수 또는 추가 피해로 환산한다.</summary>
    internal static int TrapPower(LobbyCard trap) =>
        trap.Unit.EffectValue + (trap.Defense + trap.DefenseGrowth) / trap.Unit.BonusPointsPerSecond;

    /// <summary>불과 번개는 <paramref name="trap"/>의 방어 보너스를 추가 타격 피해로 사용한다.</summary>
    internal static int TrapDamage(LobbyCard trap)
    {
        TrapEffect effect = trap.Unit.Effect;
        return effect == TrapEffect.Fire || effect == TrapEffect.Lightning
            ? (int)Math.Min(int.MaxValue, (long)trap.TotalAttack + TrapPower(trap)) : trap.TotalAttack;
    }

    /// <summary><paramref name="trap"/>의 체력 보너스를 반영한 재충전 시간을 구한다.</summary>
    internal static int GetRechargeSeconds(LobbyCard trap) =>
        Math.Max(1, trap.Unit.RechargeSeconds - (trap.Health + trap.HealthGrowth) / trap.Unit.BonusPointsPerSecond);
    /// <summary>빈 땅, 공격 유닛, 길막 유닛, 통과 가능한 트랩을 구분한다.</summary>
    internal enum Piece { Empty, Archer, Wall, Trap }
    /// <summary>스테이지 편성에서 체력과 봉쇄 공격력이 다른 세 종류의 적을 구분한다. 수치는 로비 스테이지 규칙 데이터에 있다.</summary>
    // 기존 저장 기록에 사용한 처음 세 값은 유지하고 새 해적은 뒤에 추가한다.
    internal enum EnemyKind
    {
        Scout, Soldier, Guard,
        Bomber, Barrel, Gunner,
        Hook, Drummer, Anchor,
        Diver, Coral, Claw,
        Potion, Banner, Moon,
        Coin, Chest, King
    }

    /// <summary>해적단의 마지막 적 <paramref name="kind"/>가 보스인지 판별한다.</summary>
    internal static bool IsBoss(EnemyKind kind) =>
        kind == EnemyKind.Gunner || kind == EnemyKind.Anchor || kind == EnemyKind.Claw ||
        kind == EnemyKind.Moon || kind == EnemyKind.King;

    /// <summary>진행 중인 방어와 이번 도전의 종료 사유를 구분한다.</summary>
    internal enum StageResult { Active, Breached, TimedOut, Cleared }

    /// <summary>카드 종류의 고정 식별자와 전용 일반 별의 모래 잔액을 저장한다.</summary>
    [Serializable]
    internal sealed class CardPointBalance
    {
        public string UnitKey;
        public ulong Amount;
    }

    /// <summary>카드와 성장 재료, 골드, 방어 배치와 진행 중인 적을 한 번에 저장한다.</summary>
    [Serializable]
    internal sealed class Progress
    {
        private const int LegacyWidth = 100;
        public int Version = 2;
        public int BoardWidth;
        public int BoardHeight;
        public int SpawnColumns;
        public int ExitColumns;

        /// <summary>기존에 저장된 좌표를 <paramref name="rules"/>의 행과 열로 해석할 수 있는지 확인한다.</summary>
        internal bool MatchesLayout(LobbyStageRules rules) =>
            Version == 3 && BoardWidth == rules.BoardWidth && BoardHeight == rules.BoardHeight &&
            SpawnColumns == rules.SpawnColumns && ExitColumns == rules.ExitColumns;
        public List<LobbyCard> Cards = new List<LobbyCard>();
        public List<CardPointBalance> CardPoints = new List<CardPointBalance>();
        public ulong AllCardPoint;
        public int RecoveryVersion;
        // 기존 저장본의 Potions는 체력 10 회복약의 수량이다.
        public ulong Potions;
        public ulong Potions30;
        public ulong Potions50;
        public ulong Potions100;

        /// <summary>회복량 <paramref name="power"/>에 해당하는 공용 물약의 보유 수량을 구한다.</summary>
        internal ulong PotionCount(int power) => power switch
        {
            10 => Potions,
            30 => Potions30,
            50 => Potions50,
            100 => Potions100,
            _ => 0
        };

        /// <summary>회복량 <paramref name="power"/>의 물약을 <paramref name="amount"/>개 지급하거나 <paramref name="spend"/>이면 소비하고 처리한 수량을 반환한다.</summary>
        internal ulong ChangePotions(int power, ulong amount, bool spend = false)
        {
            ulong before = PotionCount(power);
            ulong changed = Math.Min(amount, spend ? before : ulong.MaxValue - before);
            ulong after = spend ? before - changed : before + changed;
            switch (power)
            {
                case 10: Potions = after; break;
                case 30: Potions30 = after; break;
                case 50: Potions50 = after; break;
                case 100: Potions100 = after; break;
                default: return 0;
            }
            return changed;
        }

        /// <summary>서버가 구형 저장의 회복을 <paramref name="now"/>에 마감한다. 이후 체력은 시간에 따라 변하지 않는다.</summary>
        internal void MigrateRecovery(long now)
        {
            if (RecoveryVersion == 1)
            {
                foreach (LobbyCard card in Cards)
                {
                    card.MigrateRecovery(now);
                }
                RecoveryVersion = 2;
            }
        }
#if PUZZLE_SERVER
        /// <summary>기기 이관과 기존 서버 저장본에서만 이전 잔액 이름을 읽는다. 저장할 때는 AllCardPoint만 쓴다.</summary>
        [System.Text.Json.Serialization.JsonPropertyName("GoldenSand")]
        public ulong LegacyAllCardPoint
        {
            set => AllCardPoint = value;
        }

        /// <summary>이전 서버가 CardPoint로 저장한 공용 잔액을 복원한다.</summary>
        [System.Text.Json.Serialization.JsonPropertyName("CardPoint")]
        public ulong PreviousAllCardPoint
        {
            set => AllCardPoint = value;
        }

        /// <summary>이전 카드별 재료 목록은 카드 종류 ID와 수량을 그대로 유지한다.</summary>
        [System.Text.Json.Serialization.JsonPropertyName("Sand")]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public List<CardPointBalance> LegacyCardPoints
        {
            // 목록을 역직렬화할 수 있게 읽기 접근자를 두되, 이전 필드는 다시 저장하지 않는다.
            get => null;
            set => CardPoints = value;
        }
#endif
        public List<int> Sprouts = new List<int>();
        public List<Monster> Monsters = new List<Monster>();
        public ulong Gold;
        public bool HasAwayBaseline;
        public long AccountedAwaySeconds;
        public int IdleRemainder;
        /// <summary>서버는 수령 후 이월분을 저장하고 클라이언트는 서버가 계산한 전체 미수령분을 표시한다.</summary>
        public int IdleWaves;
        /// <summary>최고 클리어 단계를 마지막으로 클리어할 때 이 배치가 웨이브 하나에 쓴 평균 초다. 0이면 기록이 없다.</summary>
        public int IdleWaveSeconds;
        // 도전 결과와 소환 기록은 그대로 두고 정비 중 반복 전투의 진행만 따로 저장한다.
        public int IdleTime;
        public int IdleSpawned;
        public int IdleLastSpawnTime;
        /// <summary>구형 저장에서 아직 지급하지 않은 완주 틱을 가져온다. 새 판은 서버가 골드로 기록한다.</summary>
        public long PendingPuzzleFrames = 0;
        public int Stage = 1;
        public int Spawned;
        public int Escaped;
        public int StageTime;
        /// <summary>이번 도전에서 완전히 막힌 뒤 처음 맞은 시각이다. 0이면 아직 맞지 않았거나 길이 열렸다.</summary>
        public int BlockadeStartSecond;
        public bool HasWaveProgress;
        public int LastSpawnTime;
        public int HighestClearedStage;
        public ulong AwardedGold;
        public ulong AwardedPotions;
        public StageResult Result;
        public int Seconds;
        public bool Started;

        /// <summary>전투와 서버 정산에서 <paramref name="asset"/>의 <paramref name="amount"/>만큼 보드 잔액을 늘린다.
        /// 일반 별의 모래는 <paramref name="unitKey"/>의 잔액에 적립한다.</summary>
        internal ulong Credit(AssetType asset, ulong amount, string unitKey = null)
        {
            ulong count = amount;
            switch (asset)
            {
                case AssetType.FreeGold:
                case AssetType.PaidGold:
                    count = Math.Min(count, ulong.MaxValue - Gold);
                    Gold += count;
                    return count;
                case AssetType.AllCardPoint:
                    count = Math.Min(count, ulong.MaxValue - AllCardPoint);
                    AllCardPoint += count;
                    return count;
                case AssetType.CardPoint when !string.IsNullOrWhiteSpace(unitKey):
                    return CreditCardPoint(unitKey, count);
                default:
                    throw new ArgumentOutOfRangeException(nameof(asset));
            }
        }

        /// <summary>카드 <paramref name="unitKey"/>의 일반 별의 모래를 <paramref name="amount"/>만큼 적립하고 실제 증가량을 반환한다.</summary>
        private ulong CreditCardPoint(string unitKey, ulong amount)
        {
            CardPointBalance balance = CardPoints.Find(item => item.UnitKey == unitKey);
            if (balance == null)
            {
                balance = new CardPointBalance { UnitKey = unitKey };
                CardPoints.Add(balance);
            }
            ulong credited = Math.Min(amount, ulong.MaxValue - balance.Amount);
            balance.Amount += credited;
            return credited;
        }

        /// <summary>저장 당시 행과 열을 기준으로 배치와 적을 검증하고 <paramref name="rules"/>의 전장에 옮긴다.</summary>
        internal bool TryRestoreLayout(LobbyStageRules rules)
        {
            // 성장 기능 이전 저장본에는 모래 목록이 없다.
            if (CardPoints == null)
            {
                CardPoints = new List<CardPointBalance>();
            }
            if (RecoveryVersion < 0 || RecoveryVersion > 2)
            {
                return false;
            }
            HashSet<string> keys = new HashSet<string>();
            foreach (CardPointBalance balance in CardPoints)
            {
                if (balance == null || string.IsNullOrEmpty(balance.UnitKey) || !keys.Add(balance.UnitKey))
                {
                    return false;
                }
            }
            int savedWidth = Version == 1 ? LegacyWidth : 20;
            int savedHeight = 10;
            if (Version == 3)
            {
                savedWidth = BoardWidth;
                savedHeight = BoardHeight;
                if (!BattleDefenseSnapshot.SupportsSize(savedWidth, savedHeight))
                {
                    return false;
                }
            }
            if (Version < 1 || Version > 3 || !ValidLayout(savedWidth, savedHeight, rules))
            {
                return false;
            }
            int width = rules.BoardWidth;
            int height = rules.BoardHeight;
            int exitStart = width - rules.ExitColumns;
            int entrance = CentralCell(width, height);
            bool resized = savedWidth != width || savedHeight != height;
            foreach (LobbyCard card in Cards)
            {
                if (card.Cell >= 0 && (card.Cell % savedWidth < rules.SpawnColumns || card.Cell % savedWidth >= exitStart))
                {
                    card.Cell = -1;
                    if (RecoveryVersion < 2)
                    {
                        card.Recover();
                    }
                    card.ReadyAt = 0;
                }
                // 이전 미배치 카드는 체력 0으로도 저장됐다. 기존 유저에게 부상이나 추가 소모를 부과하지 않는다.
                if (card.Cell < 0 && (RecoveryVersion == 0 || (RecoveryVersion == 1 && card.RecoveryEndUtc == 0)))
                {
                    card.Recover();
                }
            }
            if (RecoveryVersion == 0)
            {
                Potions = LobbyUnit.Growth.InitialPotions;
                Potions30 = Potions50 = Potions100 = 0;
                RecoveryVersion = 1;
            }
            Version = 3;
            BoardWidth = width;
            BoardHeight = height;
            SpawnColumns = rules.SpawnColumns;
            ExitColumns = rules.ExitColumns;
            if (!resized && !Monsters.Exists(monster => monster.Cell % width >= exitStart))
            {
                return true;
            }
            // 원래 행과 열을 유지할 수 있는 새싹만 옮긴다.
            if (Sprouts != null)
            {
                for (int i = Sprouts.Count - 1; i >= 0; i--)
                {
                    int column = Sprouts[i] % savedWidth;
                    int row = Sprouts[i] / savedWidth;
                    if (column >= width || row >= height || Sprouts[i] < 0)
                    {
                        Sprouts.RemoveAt(i);
                        continue;
                    }
                    Sprouts[i] = row * width + column;
                }
            }
            bool[] blocked = new bool[width * height];
            foreach (LobbyCard card in Cards)
            {
                if (card.Cell < 0)
                {
                    continue;
                }
                int column = card.Cell % savedWidth;
                int cell = card.Cell / savedWidth * width + column;
                if (cell >= blocked.Length)
                {
                    card.Cell = -1;
                    if (RecoveryVersion < 2)
                    {
                        card.Recover();
                    }
                    card.ReadyAt = 0;
                    continue;
                }
                card.Cell = cell;
                blocked[cell] = card.Unit.Role != Piece.Trap;
            }
            foreach (Monster monster in Monsters)
            {
                if (!resized && monster.Cell % width < exitStart)
                {
                    continue;
                }
                int column = Math.Min(monster.Cell % savedWidth, width - 1);
                int row = Math.Min(monster.Cell / savedWidth, height - 1);
                int target = row * width + column;
                int current = target;
                if (blocked[target] || column >= exitStart)
                {
                    // 새 출구나 방벽과 겹친 적은 가장 가까운 통행 칸에서 진행을 이어간다.
                    current = entrance;
                    for (int cell = 0; cell < blocked.Length; cell++)
                    {
                        if (cell % width < exitStart && !blocked[cell] && Separation(cell, target, width) < Separation(current, target, width))
                        {
                            current = cell;
                        }
                    }
                }
                monster.Cell = current;
                monster.PreviousCell = current;
                monster.FacingCell = current;
            }
            return true;
        }

        /// <summary>현재 정의로 복원할 수 없는 보유 카드의 고정 ID 또는 옛 번호를 반환한다.</summary>
        internal string FindIncompatibleCard()
        {
            if (Cards != null)
            {
                foreach (LobbyCard card in Cards)
                {
                    if (card != null && (!card.ResolveUnit() || !CanRepresentStats(card)))
                    {
                        return string.IsNullOrEmpty(card.UnitKey) ? $"#{card.Kind}" : card.UnitKey;
                    }
                }
            }
            return null;
        }

        /// <summary>새 기본값에 <paramref name="card"/>의 과거 보너스와 강화량을 더할 때 전투 정수 범위를 넘지 않는지 검사한다.</summary>
        private static bool CanRepresentStats(LobbyCard card) =>
            card.Unit.BaseAttack + card.Unit.ScaleAttackBonus(card.Attack) + card.AttackGrowth <= int.MaxValue &&
            (long)card.Unit.BaseDefense + card.Defense + card.DefenseGrowth <= int.MaxValue &&
            (long)card.Unit.BaseHealth + card.Health + card.HealthGrowth <= int.MaxValue;

        /// <summary>저장된 <paramref name="width"/>열과 <paramref name="height"/>행의 좌표와 <paramref name="rules"/>의 증원·진행 수치를 검사한다.</summary>
        private bool ValidLayout(int width, int height, LobbyStageRules rules)
        {
            int entrance = CentralCell(width, height);
            int exit = entrance + width - 1;
            if (Cards == null || Cards.Count == 0 || Monsters == null || Stage < 1 ||
                StageTime < 0 || BlockadeStartSecond < 0 || BlockadeStartSecond > StageTime ||
                Seconds < 0 || Escaped < 0 || Spawned < Escaped ||
                AccountedAwaySeconds < 0 || PendingPuzzleFrames < 0 || IdleRemainder < 0 || IdleRemainder >= IdleSecondsPerUnit || IdleWaves < 0 || IdleWaveSeconds < 0)
            {
                return false;
            }
            HashSet<int> occupied = new HashSet<int>();
            foreach (LobbyCard card in Cards)
            {
                if (card == null || !card.ResolveUnit() ||
                    card.Attack < 0 || card.Attack > LobbyUnit.MaxSupportedBonus || card.Defense < 0 || card.Defense > LobbyUnit.MaxSupportedBonus ||
                    card.Health < 0 || card.Health > LobbyUnit.MaxSupportedBonus ||
                    card.AttackGrowth < 0 || card.DefenseGrowth < 0 || card.HealthGrowth < 0 || !CanRepresentStats(card) ||
                    card.Cell < -1 || card.Cell >= width * height || card.Cell == entrance || card.Cell == exit)
                {
                    return false;
                }
                if ((RecoveryVersion == 2 && (card.RemainingHealth < 0 || card.RecoveryEndUtc != 0)) ||
                    card.RecoveryEndUtc < 0 || (card.RecoveryEndUtc > 0 &&
                    (card.Cell >= 0 || card.Unit.Role == Piece.Trap || card.RemainingHealth < 0)))
                {
                    return false;
                }
                if (card.Cell >= 0 && (!occupied.Add(card.Cell) || card.RemainingHealth <= 0))
                {
                    return false;
                }
            }
            int regular = 0;
            int reinforcements = 0;
            foreach (Monster monster in Monsters)
            {
                if (monster == null || monster.Cell < 0 || monster.Cell >= width * height || monster.Cell == exit ||
                    monster.Stun < 0 || monster.SlowSteps < 0 || monster.WetUntil < 0 || (monster.SlowWait && monster.SlowSteps == 0))
                {
                    return false;
                }
                if (monster.Ghost)
                {
                    if (monster.Kind != EnemyKind.Scout || monster.Reinforcement)
                    {
                        return false;
                    }
                    continue;
                }
                if (monster.Health <= 0 || monster.Health > monster.MaxHealth ||
                    (uint)monster.Kind > (uint)EnemyKind.King)
                {
                    return false;
                }
                if (monster.Reinforcement)
                {
                    if (monster.Kind != EnemyKind.Scout || ++reinforcements > 2 || (uint)monster.ReinforcementNumber > 1)
                    {
                        return false;
                    }
                    // 이전 저장의 번호 없는 증원 두 마리는 소환 순서로 구별한다.
                    if (reinforcements == 2)
                    {
                        monster.ReinforcementNumber = 1;
                    }
                    continue;
                }
                regular++;
            }
            // 증원은 처치 대상이지만 정규 소환 수에 포함되지 않는다.
            if (reinforcements > 0)
            {
                bool active = Result == StageResult.Active;
                int stage = active ? Stage : Math.Max(1, HighestClearedStage);
                int count = rules.GetEnemyCount(stage);
                if ((active ? Spawned : IdleSpawned) != count || rules.GetEnemyKind(stage, count - 1) != EnemyKind.King)
                {
                    return false;
                }
            }
            if (IdleTime < 0 || IdleSpawned < 0 || IdleLastSpawnTime < 0 || IdleLastSpawnTime > IdleTime)
            {
                return false;
            }
            return ValidWaveProgress(regular);
        }

        /// <summary><paramref name="livingEnemies"/>와 저장한 웨이브 결과·보상·소환 시각이 일치하는지 검사한다.</summary>
        private bool ValidWaveProgress(int livingEnemies)
        {
            if (!HasWaveProgress)
            {
                return livingEnemies <= Spawned - Escaped && IdleTime == 0 && IdleSpawned == 0;
            }
            if (LastSpawnTime < 0 || LastSpawnTime > StageTime || HighestClearedStage < 0)
            {
                return false;
            }
            if (Result == StageResult.Active)
            {
                return IdleTime == 0 && IdleSpawned == 0 && livingEnemies <= Spawned - Escaped &&
                    Escaped == 0 && AwardedGold == 0 && (Started || Spawned == 0);
            }
            if (!Started || Spawned == 0 || livingEnemies > IdleSpawned)
            {
                return false;
            }
            switch (Result)
            {
                case StageResult.Cleared:
                    return Escaped == 0 && HighestClearedStage >= Stage;
                case StageResult.Breached:
                    return Escaped > 0 && AwardedGold == 0;
                case StageResult.TimedOut:
                    return Escaped == 0 && AwardedGold == 0;
                default:
                    return false;
            }
        }
    }

    private readonly LobbyStageRules _rules;
    private readonly PuzzleRandom _random;
    internal readonly Progress Save;

    /// <summary>같은 거래를 서버와 화면에서 동일하게 예측하도록 서버의 <paramref name="seed"/>를 사용한다.</summary>
    internal void SetDrawSeed(int seed) => _random.SetSeed(seed);
    private readonly LobbyCard[] _lineup;
    /// <summary>사격 또는 방어 유닛 피격이 일어난 논리 초, 상대 방향과 처치 여부를 보관한다.</summary>
    internal struct UnitContact
    {
        public int Second;
        public int ColumnDelta;
        public int RowDelta;
        public bool FinishingBlow;
        public bool Defending;
        public Monster Target;
    }

    private readonly UnitContact[] _contacts;
    // 처치된 적도 해당 논리 초의 피격 연출이 끝날 때까지 뷰에 전달한다.
    private readonly List<Monster> _defeated = new List<Monster>();
    private readonly HashSet<int> _clampedCells = new HashSet<int>();
    internal IReadOnlyList<Monster> Defeated => _defeated;
    private int _regularCount;
    private readonly List<int> _trapTargets = new List<int>();
    // 발동 칸과 순번, 표적, 당시 위치와 실제 체력 감소분을 기록해 이동과 중복 피격을 표시한다.
    internal readonly List<(TrapEffect Effect, int Origin, int Order, Monster Target, int Cell, int Damage)> TrapHits =
        new List<(TrapEffect, int, int, Monster, int, int)>();
    private readonly int[] _distance;
    private readonly int[] _preview;
    private readonly int[] _queue;
    private readonly Predicate<int> _blocksRoute;

    /// <summary>한 적의 종류와 전투 상태, 움직임을 보관한다.</summary>
    [Serializable]
    internal sealed class Monster : ITrapTarget
    {
        int ITrapTarget.TrapCell => Ghost ? -1 : Cell;
        public TraitMarks Marks;
        public int SlowSteps;
        public bool SlowWait;
        public long WetUntil;
        public int Cell;
        public int Health;
        public int MaxHealth;
        public EnemyKind Kind;
        public bool Ghost;
        // 재접속 후에도 일회성 기술과 해적왕의 무보상 증원 여부를 보존한다.
        public bool UsedSkill;
        public bool Reinforcement;
        // 같은 초에 소환된 해적왕의 두 증원은 서로 다른 표적으로 저장한다.
        public int ReinforcementNumber;
        internal int TargetId => Reinforcement ? -1 - ReinforcementNumber : SpawnSecond + 1;
        public bool Shielded;
        [NonSerialized] public int SkillSecond = -1;
        public int PreviousCell;
        public int FacingCell;
        public int SpawnSecond;
        public bool AwaitingSpawnAttack;
        public int StrikeSecond = -1;
        public int Stun;
        [NonSerialized] public int HitSecond;
        [NonSerialized] public int HealthBeforeHit;
    }

    private int CombatStage => Finished ? IdleStage : Stage;
    private int CombatTime => Finished ? Save.IdleTime : Save.StageTime;
    private LobbyStageRules.Stage CurrentPlan => _rules.GetStage(Stage);
    public IReadOnlyList<Monster> Monsters => Save.Monsters;
    internal IReadOnlyList<LobbyCard> Cards => Save.Cards;
    /// <summary>배치 여부와 관계없이 유닛과 시설을 합산한 카드 보유 한도다.</summary>
    internal int CardInventoryLimit => _rules.CardInventoryLimit;
    /// <summary>기존 초과 보유분을 유지하면서 추가 구매에 사용할 수 있는 칸 수다.</summary>
    internal int FreeCardSlots => Math.Max(0, CardInventoryLimit - Save.Cards.Count);
    public ulong Gold => Save.Gold;
    public int Stage => Save.Stage;
    public bool Started => Save.Started;
    private int EnemyCount => _rules.GetEnemyCount(Stage);
    public int Wave => Cleared ? WaveCount : Math.Min(WaveCount, 1 + Math.Max(0, Save.Spawned - 1) / CurrentPlan.WaveSize);
    public int WaveCount => 1 + (EnemyCount - 1) / CurrentPlan.WaveSize;
    public int RemainingTime => Math.Max(0, _rules.GetTimeLimit(Stage) - Save.StageTime);
    public int NextSpawn => Math.Max(0, CurrentPlan.Interval - (Save.StageTime - Save.LastSpawnTime));
    public bool SpawnsFinished => Save.Spawned >= EnemyCount || (Save.Spawned > 0 && Save.Spawned % CurrentPlan.WaveSize == 0);
    public bool Finished => Save.Result != StageResult.Active;
    public bool Cleared => Save.Result == StageResult.Cleared;
    public int RouteLength => _distance[Entrance];
    public bool PreviewSiege { get; private set; }
    public bool PreviewCutsRoute { get; private set; }
    public int Seconds => Save.Seconds;
    internal int RosterVersion { get; private set; }

    internal int HealthVersion { get; private set; }
    internal int DeployedVersion { get; private set; }

    /// <summary>치료가 확정된 카드의 체력과 재배치 가능 여부를 갱신한다.</summary>
    internal void NotifyHealthChanged()
    {
        HealthVersion++;
        RosterVersion++;
    }

    /// <summary>서버에서 이번 요청으로 지급한 카드만 목록에 추가하고 로비 표시를 갱신한다.</summary>
    internal void ReceivePackCards(LobbyCard[] cards, int first)
    {
        for (int i = first; i < cards.Length; i++)
        {
            Save.Cards.Add(cards[i]);
        }
        RosterVersion++;
    }
    internal int GhostExitSecond { get; private set; } = -1;
    internal int GhostExitFrom { get; private set; }

    /// <summary><paramref name="cell"/>의 연출용 교전 기록을 반환한다. 같은 초에는 근접 피격을 우선한다.</summary>
    public UnitContact ContactAt(int cell) => _contacts[cell];

    /// <summary><paramref name="unit"/>이 <paramref name="opponent"/>와 교전한 방향, 처치 <paramref name="finishingBlow"/>와
    /// 방어 동작 여부 <paramref name="defending"/>를 기록한다.</summary>
    private void RecordContact(int unit, Monster opponent, bool finishingBlow, bool defending = false)
    {
        // 이동 단계에서 기록한 봉쇄 피격은 같은 초의 기본 공격으로 덮어쓰지 않는다.
        if (!defending && _contacts[unit].Second == Seconds && _contacts[unit].Defending)
        {
            return;
        }
        _contacts[unit] = new UnitContact
        {
            Second = Seconds,
            ColumnDelta = opponent.Cell % Width - unit % Width,
            RowDelta = opponent.Cell / Width - unit / Width,
            FinishingBlow = finishingBlow,
            Defending = defending,
            Target = opponent
        };
    }

    /// <summary><paramref name="rules"/>의 스테이지 규칙과 <paramref name="seed"/>로 보드를 열고 <paramref name="saved"/>가 있으면 진행을 복구한다.</summary>
    internal LobbyDefenseBoard(LobbyStageRules rules, int seed, Progress saved)
    {
        if (rules == null)
        {
            throw new ArgumentNullException(nameof(rules));
        }
        _blocksRoute = BlocksRoute;
        _rules = rules;
        _lineup = new LobbyCard[Count];
        _contacts = new UnitContact[Count];
        _distance = new int[Count];
        _preview = new int[Count];
        _queue = new int[Count];
        _random = new PuzzleRandom(seed);
        if (saved == null)
        {
            Save = new Progress
            {
                HasWaveProgress = true, Version = 3, BoardWidth = Width, BoardHeight = Height,
                SpawnColumns = SpawnColumnCount, ExitColumns = ExitColumnCount,
                RecoveryVersion = 2, Potions = LobbyUnit.Growth.InitialPotions
            };
            foreach (LobbyUnit starter in LobbyUnit.Starters)
            {
                AddCard(starter.CatalogIndex);
            }
        }
        else
        {
            Save = saved;
            if (Save.Sprouts == null)
            {
                Save.Sprouts = new List<int>();
            }
            foreach (LobbyCard card in Save.Cards)
            {
                if (card.Cell >= 0)
                {
                    // 이전 저장본의 남은 체력을 살리되 현재 카드의 최대 체력을 넘지 않게 한다.
                    card.RemainingHealth = Math.Min(card.RemainingHealth, card.TotalHealth);
                    if (card.Unit.Role == Piece.Trap)
                    {
                        // 재충전 시간이 짧아진 새 데이터에서도 남은 시간은 현재 한 주기를 넘지 않는다.
                        card.ReadyAt = (int)Math.Min(card.ReadyAt, (long)Seconds + GetRechargeSeconds(card));
                    }
                    _lineup[card.Cell] = card;
                }
            }
            if (Finished && Save.IdleSpawned == 0)
            {
                // 구버전에서 정비 중인 전장에 남겨 둔 유령은 배치 칸을 막지 않는다.
                Save.Monsters.Clear();
            }
            bool firstSpawnPending = Started && !Finished && Save.StageTime == 0 && Save.Spawned == 1;
            foreach (Monster monster in Save.Monsters)
            {
                if (!monster.Ghost)
                {
                    _regularCount++;
                    // 이전 저장본에도 첫 배치 직후였다면 출현 칸에서의 첫 사격 기회를 복구한다.
                    if (firstSpawnPending && monster.Cell == Entrance)
                    {
                        monster.AwaitingSpawnAttack = true;
                    }
                }
            }
        }
        if (!Save.HasWaveProgress)
        {
            RestoreLegacyAttempt();
        }
        RebuildRoute();
    }

    /// <summary>웨이브 도입 전 기록의 소환 수와 정산된 골드를 유지하고 현재 판의 결과를 한 번 변환한다.</summary>
    private void RestoreLegacyAttempt()
    {
        Save.HasWaveProgress = true;
        Save.HighestClearedStage = Stage - 1;
        Save.LastSpawnTime = Save.StageTime - Save.StageTime % CurrentPlan.Interval;
        if (Save.Escaped > 0)
        {
            FinishAttempt(StageResult.Breached);
        }
        else if (Started && Save.Spawned >= EnemyCount && _regularCount == 0)
        {
            FinishAttempt(StageResult.Cleared);
        }
        else if (Started && RemainingTime == 0)
        {
            // 제한 시간이 없던 저장본에는 지난 시간만으로 패배를 부여하지 않는다.
            Save.StageTime = 0;
            Save.LastSpawnTime = 0;
        }
    }

    /// <summary><paramref name="result"/>로 도전을 끝내고 최고 단계 갱신과 최초 보상을 같은 저장 상태에 반영한다.</summary>
    private void FinishAttempt(StageResult result)
    {
        Save.Result = result;
        Save.BlockadeStartSecond = 0;
        // 도전이 끝나면 반복 전투와 섞이지 않도록 유령까지 모두 퇴장시킨다.
        Save.Monsters.Clear();
        _regularCount = 0;
        if (result == StageResult.Cleared)
        {
            if (Stage > Save.HighestClearedStage)
            {
                Save.HighestClearedStage = Stage;
                Save.AwardedPotions = Save.ChangePotions(LobbyUnit.Growth.ClearPotionPower(Stage), LobbyUnit.Growth.ClearPotions);
                Save.AwardedGold = Save.Credit(RewardType.FreeGold.ToAssetType(), CurrentPlan.FirstClearGold);
            }
            if (Stage == Save.HighestClearedStage)
            {
                // 자리를 비운 동안에는 지금 배치가 이 단계의 웨이브 하나를 잡는 데 쓴 시간마다 한 웨이브를 인정한다.
                Save.IdleWaveSeconds = Math.Max(1, Save.StageTime / WaveCount);
            }
        }
    }

    /// <summary>결제한 팩의 미지급 수량 <paramref name="reservedCards"/>을 제외하고 한 칸이 더 있을 때만 한 장을 뽑는다.</summary>
    internal LobbyCard Draw(int reservedCards = 0)
    {
        ulong cost = SpendingCosts.Current.CardDrawGold;
        if (Gold < cost || reservedCards < 0 || FreeCardSlots <= reservedCards)
        {
            return null;
        }
        Save.Gold -= cost;
        return AddCard(_random.Next(0, LobbyUnit.Catalog.Count));
    }

    /// <summary><paramref name="unitKey"/>에 대응하는 일반 모래 저장 항목을 찾는다.</summary>
    private CardPointBalance FindCardPoint(string unitKey)
    {
        foreach (CardPointBalance balance in Save.CardPoints)
        {
            if (balance.UnitKey == unitKey)
            {
                return balance;
            }
        }
        return null;
    }

    /// <summary><paramref name="card"/> 종류의 일반 별의 모래 잔액을 반환한다.</summary>
    internal ulong CardPointFor(LobbyCard card)
    {
        CardPointBalance balance = FindCardPoint(card.Unit.Key);
        return balance == null ? 0 : balance.Amount;
    }

    /// <summary><paramref name="card"/>를 분해할 수 없으면 화면에 표시할 사유를 반환한다.</summary>
    internal string SalvageRestriction(LobbyCard card)
    {
        if (card == null || !Save.Cards.Contains(card))
        {
            return "board.not_owned";
        }
        if (Save.Cards.Count <= 1)
        {
            return "board.last_card";
        }
        if (CardPointFor(card) > ulong.MaxValue - card.SalvageCardPoint)
        {
            return "board.card_point_cap";
        }
        return null;
    }

    /// <summary>배치 경고 확인 여부 <paramref name="confirmed"/>를 검사한 뒤 <paramref name="card"/>를 분해해 모래를 지급한다.</summary>
    internal bool TrySalvage(LobbyCard card, bool confirmed = false)
    {
        if (SalvageRestriction(card) != null || !CanConsume(card, confirmed))
        {
            return false;
        }
        if (DetachMaterial(card))
        {
            RebuildRoute();
        }
        Save.Cards.Remove(card);
        Save.Credit(RewardType.CardPoint.ToAssetType(), card.SalvageCardPoint, card.Unit.Key);
        RosterVersion++;
        return true;
    }

    /// <summary><paramref name="first"/>와 <paramref name="second"/> 두 장으로 합성할 수 없으면 그 사유를 반환한다.</summary>
    internal string FusionRestriction(LobbyCard first, LobbyCard second)
    {
        if (first == null || second == null)
        {
            return "board.pick_two";
        }
        if (!Save.Cards.Contains(first) || !Save.Cards.Contains(second))
        {
            return "board.fuse_owned_only";
        }
        if (first == second || first.Unit != second.Unit)
        {
            return "board.fuse_same_kind";
        }
        if (Gold < SpendingCosts.Current.CardFusionGold)
        {
            return "board.fuse_gold";
        }
        return null;
    }

    /// <summary><paramref name="card"/>가 미배치이거나 <paramref name="confirmed"/>로 경고를 확인한 현재 배치 카드인지 검사한다.</summary>
    private bool CanConsume(LobbyCard card, bool confirmed) =>
        card.Cell == -1 || (confirmed && (uint)card.Cell < Count && _lineup[card.Cell] == card);

    /// <summary>재료 <paramref name="card"/>의 전장 칸과 교전 기록을 비우고 경로 재계산이 필요한지 반환한다.</summary>
    private bool DetachMaterial(LobbyCard card)
    {
        if (card.Cell < 0)
        {
            return false;
        }
        _lineup[card.Cell] = null;
        _contacts[card.Cell] = default;
        card.Cell = -1;
        return card.Unit.Role != Piece.Trap;
    }

    /// <summary><paramref name="confirmed"/>로 배치 여부를 확인한 <paramref name="first"/>와 <paramref name="second"/>를 소비해 합성한다.</summary>
    internal LobbyCard TryFuse(LobbyCard first, LobbyCard second, bool confirmed = false)
    {
        if (FusionRestriction(first, second) != null || !CanConsume(first, confirmed) || !CanConsume(second, confirmed))
        {
            return null;
        }
        int selection = _random.Next(0, LobbyCard.FusionOutcomeCount);
        LobbyCard result = LobbyCard.CreateFusionResult(first, second, selection);
        // 두 장을 모두 제거한 최종 배치에서만 거리를 갱신한다.
        bool routeChanged = DetachMaterial(first);
        routeChanged |= DetachMaterial(second);
        if (routeChanged)
        {
            RebuildRoute();
        }
        Save.Cards.Remove(first);
        Save.Cards.Remove(second);
        Save.Cards.Add(result);
        Save.Gold -= SpendingCosts.Current.CardFusionGold;
        RosterVersion++;
        return result;
    }

    /// <summary><paramref name="unit"/>이 기본 공격, 트랩 또는 반사 피해에 공격력을 쓰는지 확인한다.</summary>
    internal bool UsesAttack(LobbyUnit unit) =>
        unit.AttackIntervalFrames > 0 || unit.Role == Piece.Trap ||
        (unit.Role == Piece.Wall && _rules.ReflectPercent > 0);

    /// <summary><paramref name="card"/>의 <paramref name="stat"/>을 강화할 때 <paramref name="useAllCardPoint"/> 선택에 따른 카드별 재료와 공용 재료의 비용을
    /// <paramref name="normalCost"/>·<paramref name="allCardPointCost"/>로 전달하고, 확정할 수 없으면 사유를 반환한다.</summary>
    internal string QuoteUpgrade(LobbyCard card, LobbyCard.Stat stat, bool useAllCardPoint, out ulong normalCost, out ulong allCardPointCost)
    {
        normalCost = 0;
        allCardPointCost = 0;
        if (card == null || !Save.Cards.Contains(card))
        {
            return "board.not_owned";
        }
        if (stat == LobbyCard.Stat.Attack && !UsesAttack(card.Unit))
        {
            return "board.no_attack";
        }
        if (card.GrowthPoints(stat) >= card.GrowthLimit)
        {
            return "board.upgrade_cap";
        }
        ulong cost = SpendingCosts.Current.CardUpgradePoint;
        ulong normal = CardPointFor(card);
        normalCost = cost;
        if (normal >= cost)
        {
            return null;
        }
        if (!useAllCardPoint)
        {
            return "board.need_card_point";
        }
        normalCost = normal;
        allCardPointCost = cost - normal;
        return Save.AllCardPoint < allCardPointCost ? "board.need_all_card_point" : null;
    }

    /// <summary><paramref name="card"/>의 <paramref name="stat"/>을 1 올리고 <paramref name="useAllCardPoint"/> 선택대로 재료를 차감한다.</summary>
    internal bool TryUpgrade(LobbyCard card, LobbyCard.Stat stat, bool useAllCardPoint)
    {
        if (QuoteUpgrade(card, stat, useAllCardPoint, out ulong normalCost, out ulong allCardPointCost) != null)
        {
            return false;
        }
        if (normalCost > 0)
        {
            FindCardPoint(card.Unit.Key).Amount -= normalCost;
        }
        Save.AllCardPoint -= allCardPointCost;
        switch (stat)
        {
            case LobbyCard.Stat.Attack:
                card.AttackGrowth++;
                break;
            case LobbyCard.Stat.Defense:
                card.DefenseGrowth++;
                break;
            case LobbyCard.Stat.Health:
                card.HealthGrowth++;
                card.RemainingHealth++;
                if (card.Cell >= 0)
                {
                    if (card.Unit.Role == Piece.Trap)
                    {
                        long nextReady = (long)Seconds + GetRechargeSeconds(card);
                        card.ReadyAt = (int)Math.Min(card.ReadyAt, nextReady);
                    }
                }
                break;
        }
        RosterVersion++;
        return true;
    }

    /// <summary><paramref name="kind"/> 캐릭터의 세 능력치를 각각 뽑아 새 카드에 보관한다.</summary>
    private LobbyCard AddCard(int kind)
    {
        LobbyCard card = new LobbyCard
        {
            Kind = kind,
            UnitKey = LobbyUnit.Catalog[kind].Key,
            Attack = _random.Next(0, LobbyUnit.DrawBonusMax + 1),
            Defense = _random.Next(0, LobbyUnit.DrawBonusMax + 1),
            Health = _random.Next(0, LobbyUnit.DrawBonusMax + 1)
        };
        card.Recover();
        Save.Cards.Add(card);
        RosterVersion++;
        return card;
    }

    /// <summary><paramref name="spawnIndex"/>번째 일반 적의 출현 칸을 중앙 행에서 바깥으로 정하고, 열을 옮겨 스폰 구역을 한 바퀴 돈다.</summary>
    private int GetSpawnCell(int spawnIndex)
    {
        int slot = spawnIndex % SpawnCellCount;
        int rowOrder = slot % Height;
        int offset = (rowOrder + 1) / 2;
        int row = Entrance / Width + (rowOrder % 2 == 0 ? -offset : offset);
        // 행을 바꿀 때마다 다음 열로 이동한다. 모든 행을 돈 뒤에는 같은 행의 다음 열부터 사용한다.
        int column = (rowOrder + slot / Height) % SpawnColumnCount;
        return row * Width + column;
    }

    /// <summary>다음 일반 적을 스폰 구역에 소환하고 <paramref name="awaitingAttack"/>이면 첫 사격까지 그 칸을 유지한다.</summary>
    private void SpawnMonster(bool awaitingAttack)
    {
        int index = Finished ? Save.IdleSpawned : Save.Spawned;
        EnemyKind kind = _rules.GetEnemyKind(CombatStage, index);
        int health = _rules.GetHealth(kind, CombatStage);
        int spawnCell = GetSpawnCell(index);
        Save.Monsters.Add(new Monster
        {
            Kind = kind,
            Health = health,
            MaxHealth = health,
            Cell = spawnCell,
            PreviousCell = spawnCell,
            FacingCell = spawnCell + 1,
            SpawnSecond = Seconds,
            AwaitingSpawnAttack = awaitingAttack
        });
        _regularCount++;
        if (Finished)
        {
            Save.IdleSpawned++;
            Save.IdleLastSpawnTime = Save.IdleTime;
            return;
        }
        Save.Spawned++;
        Save.LastSpawnTime = Save.StageTime;
    }

    /// <summary>클리어한 스테이지를 넘기거나 돌파당한 스테이지에 다시 도전한다.</summary>
    internal bool StartNextAttempt()
    {
        if (!Finished)
        {
            return false;
        }
        if (Cleared)
        {
            Save.Stage++;
        }
        ResetIdleCombat();
        Array.Clear(_contacts, 0, _contacts.Length);
        _defeated.Clear();
        TrapHits.Clear();
        _clampedCells.Clear();
        Save.Result = StageResult.Active;
        Save.AwardedGold = 0;
        Save.AwardedPotions = 0;
        Save.Escaped = 0;
        Save.StageTime = 0;
        Save.BlockadeStartSecond = 0;
        Save.Spawned = 0;
        ResetRoundSkills(rechargeTraps: true);
        SpawnMonster(true);
        return true;
    }

    /// <summary>새싹과 특성 시각을 초기화하고 새 도전에서만 <paramref name="rechargeTraps"/>로 배치한 트랩을 충전한다.</summary>
    private void ResetRoundSkills(bool rechargeTraps)
    {
        Save.Sprouts.Clear();
        foreach (LobbyCard card in Save.Cards)
        {
            card.Skill = default;
            if (rechargeTraps && card.Cell >= 0 && card.Unit.Role == Piece.Trap)
            {
                card.ReadyAt = Seconds;
            }
        }
    }

    /// <summary><paramref name="cell"/>의 유닛 점유 상태를 반환한다.</summary>
    public bool HasUnit(int cell) => _lineup[cell] != null;

    /// <summary><paramref name="cell"/>에 놓인 보유 카드 원본을 반환한다.</summary>
    internal LobbyCard CardAt(int cell) => _lineup[cell];

    /// <summary><paramref name="cell"/>에 배치된 역할을 반환한다.</summary>
    public Piece PieceAt(int cell)
    {
        if (!HasUnit(cell))
        {
            return Piece.Empty;
        }
        return _lineup[cell].Unit.Role;
    }

    /// <summary><paramref name="cell"/>에 배치된 캐릭터를 반환한다.</summary>
    internal LobbyUnit UnitAt(int cell)
    {
        if (!HasUnit(cell))
        {
            return null;
        }
        return _lineup[cell].Unit;
    }

    /// <summary><paramref name="cell"/>의 트랩이 다시 작동할 수 있는지 반환한다.</summary>
    public bool IsCharged(int cell) => Seconds >= _lineup[cell].ReadyAt;

    /// <summary><paramref name="cell"/>이 몬스터 전용 스폰 칸인지 확인한다.</summary>
    internal bool IsSpawnCell(int cell) => cell >= 0 && cell < Count && cell % Width < SpawnColumnCount;

    /// <summary><paramref name="cell"/>이 오른쪽 도착 구역 안에 있는지 확인한다.</summary>
    internal bool IsExitCell(int cell) => cell >= 0 && cell < Count && cell % Width >= Width - ExitColumnCount;

    /// <summary><paramref name="from"/>에 선 유닛의 <paramref name="area"/>가 <paramref name="target"/> 칸에 닿는지 확인한다.</summary>
    internal bool InArea(AttackArea area, int from, int target) =>
        area.Contains(target % Width - from % Width, target / Width - from / Width);

    /// <summary><paramref name="cell"/>에서 <paramref name="area"/> 범위로 공격할 수 있는 스폰 칸 수를 구한다.</summary>
    internal int GetSpawnCoverage(int cell, AttackArea area)
    {
        if (cell < 0 || cell >= Count)
        {
            return 0;
        }
        int coverage = 0;
        for (int row = 0; row < Height; row++)
        {
            for (int column = 0; column < SpawnColumnCount; column++)
            {
                if (InArea(area, cell, row * Width + column))
                {
                    coverage++;
                }
            }
        }
        return coverage;
    }

    /// <summary><paramref name="width"/>열에서 <paramref name="a"/>와 <paramref name="b"/> 사이의 상하좌우 거리를 구한다.</summary>
    private static int Separation(int a, int b, int width) => Math.Abs(a % width - b % width) + Math.Abs(a / width - b / width);

    /// <summary><paramref name="cell"/>에 <paramref name="piece"/>를 놓은 뒤의 경로 길이, 봉쇄(-1), 배치 불가(-2)를 구분한다.</summary>
    public int Preview(int cell, Piece piece = Piece.Archer)
    {
        PreviewCutsRoute = false;
        if (cell < 0 || cell >= Count || IsSpawnCell(cell) || IsExitCell(cell) || HasUnit(cell))
        {
            return InvalidPlacement;
        }
        int blocked = piece == Piece.Trap ? -1 : cell;
        FindDistances(_preview, blocked);
        PreviewSiege = _preview[Entrance] < 0;
        bool cutsRoute = PreviewSiege && _distance[Entrance] >= 0;
        foreach (Monster monster in Save.Monsters)
        {
            if (monster.Cell == cell || StepTowardExit(monster.Cell) == cell)
            {
                return InvalidPlacement;
            }
            if (_preview[monster.Cell] < 0)
            {
                PreviewSiege = true;
                cutsRoute |= !Finished && _distance[monster.Cell] >= 0;
            }
        }
        PreviewCutsRoute = cutsRoute;
        return _preview[Entrance];
    }

    /// <summary>클리어 뒤 정비 중에는 다음 도전의 출현점을 보여 주고, 같은 지점에서 반복 출현하는 경로는 한 번만 센다.</summary>
    internal int ApproachCount => Math.Min(SpawnCellCount, _rules.GetEnemyCount(Cleared && Stage < int.MaxValue ? Stage + 1 : Stage));

    /// <summary>도전 시작부터 <paramref name="intervalFrames"/>틱 간격으로 <paramref name="second"/>초째 돌아온 공격 횟수를 센다. 주기가 0이면 공격하지 않는다.</summary>
    private static int AttackCount(int intervalFrames, int second)
    {
        if (intervalFrames <= 0)
        {
            return 0;
        }
        // 첫 적이 출현 칸에 있는 첫 초 안에 공격을 시작하고, 이후에도 같은 간격을 유지한다.
        // 정비 시간은 제외하고 새 도전의 첫 초부터 공격 횟수를 센다.
        const int framesPerSecond = GameSpec.LogicFramesPerSecond;
        int offset = Math.Max(0, intervalFrames - framesPerSecond);
        long elapsedFrames = (long)second * framesPerSecond + offset;
        return (int)(elapsedFrames / intervalFrames - (elapsedFrames - framesPerSecond) / intervalFrames);
    }

    /// <summary>해당 단계의 서로 다른 출현점에서 <paramref name="preview"/> 경로를 따라 <paramref name="visits"/>에 통과 수를 모은다.
    /// <paramref name="cell"/>의 <paramref name="card"/>가 첫 적에게 공격할 수 있는 횟수를 기본 이동 속도로 추정한다.</summary>
    internal int TraceApproaches(bool preview, int[] visits, int cell, LobbyCard card)
    {
        Array.Clear(visits, 0, visits.Length);
        int shots = 0;
        int[] distances = preview ? _preview : _distance;
        int paths = ApproachCount;
        for (int spawn = 0; spawn < paths; spawn++)
        {
            int target = GetSpawnCell(spawn);
            int length = distances[target];
            for (int step = 0; step < length; step++)
            {
                visits[target]++;
                if (spawn == 0 && card != null && card.Unit.AttackIntervalFrames > 0 && InArea(card.Unit.Area, cell, target))
                {
                    shots += AttackCount(card.Unit.AttackIntervalFrames, step + 1);
                }
                target = Next(target, preview);
            }
        }
        return shots;
    }

    /// <summary><paramref name="cell"/>에 놓을 <paramref name="card"/>의 예상 경로 길이를 반환하고,
    /// 공격하는 카드의 첫 배치에서 공격할 수 있는 경로 칸 수를 <paramref name="attackCells"/>에 기록한다. 안내 대상 밖이면 -1이다.</summary>
    internal int PreviewCard(int cell, LobbyCard card, out int attackCells)
    {
        int length = Preview(cell, card.Unit.Role);
        attackCells = -1;
        if (Started || length < 0 || card.Unit.AttackIntervalFrames == 0)
        {
            return length;
        }
        attackCells = 0;
        // 출구에 들어선 일반 적은 사격 전에 돌파 처리되므로 입구부터 출구 직전까지만 센다.
        int target = Entrance;
        for (int step = 0; step < length; step++)
        {
            if (InArea(card.Unit.Area, cell, target))
            {
                attackCells++;
            }
            target = Next(target, true);
        }
        return length;
    }

    /// <summary>부상 카드 <paramref name="card"/>에 회복약 <paramref name="power"/> 한 개를 적용한다. 0은 구형 미배치 요청이다.</summary>
    internal bool TryHeal(LobbyCard card, int power)
    {
        if (card == null || !Save.Cards.Contains(card) || !card.NeedsTreatment || (card.Cell >= 0 && power == 0))
        {
            return false;
        }
        if (power == 0)
        {
            power = 10;
        }
        if (power != 10 && power != 30 && power != 50 && power != 100)
        {
            return false;
        }
        if (Save.ChangePotions(power, 1, spend: true) != 1)
        {
            return false;
        }
        card.RemainingHealth += Math.Min(power, card.TotalHealth - card.RemainingHealth);
        NotifyHealthChanged();
        return true;
    }

    /// <summary>완치된 미배치 <paramref name="card"/>를 <paramref name="cell"/>에 놓고 첫 전투를 시작한다.</summary>
    internal bool PlaceCard(int cell, LobbyCard card)
    {
        if (card == null || card.Cell >= 0 || !Save.Cards.Contains(card) || card.NeedsTreatment || Preview(cell, card.Unit.Role) == InvalidPlacement)
        {
            return false;
        }
        _lineup[cell] = card;
        card.Cell = cell;
        card.Recover();
        card.Skill = default;
        card.ReadyAt = Seconds;
        _contacts[cell] = default;
        RosterVersion++;
        Array.Copy(_preview, _distance, Count);
        if (!Started)
        {
            Save.Started = true;
            SpawnMonster(true);
        }
        return true;
    }

    /// <summary>정비 중 배치한 <paramref name="card"/>를 보유 목록에 남기고 그 칸을 비워 이동 경로를 갱신한다.</summary>
    internal bool TryRecall(LobbyCard card)
    {
        if (!Finished || card == null || card.Cell < 0 || card.Cell >= Count || _lineup[card.Cell] != card)
        {
            return false;
        }
        int cell = card.Cell;
        _lineup[cell] = null;
        _contacts[cell] = default;
        card.Cell = -1;
        RosterVersion++;
        RebuildRoute();
        return true;
    }

    /// <summary>정비 중 <paramref name="source"/>의 유닛을 <paramref name="cell"/>로 옮길 경로를 확인한다.</summary>
    public int PreviewMove(int source, int cell)
    {
        if (!Finished || source < 0 || source >= Count || !HasUnit(source) || source == cell)
        {
            return InvalidPlacement;
        }
        LobbyCard card = _lineup[source];
        _lineup[source] = null;
        int length = Preview(cell, card.Unit.Role);
        _lineup[source] = card;
        return length;
    }

    /// <summary>정비 중 <paramref name="source"/>의 유닛을 <paramref name="cell"/>로 무료 이동한다.</summary>
    public bool MoveUnit(int source, int cell)
    {
        if (PreviewMove(source, cell) == InvalidPlacement)
        {
            return false;
        }
        _lineup[cell] = _lineup[source];
        _lineup[source] = null;
        _contacts[cell] = _contacts[source];
        _contacts[source] = default;
        _lineup[cell].Cell = cell;
        RosterVersion++;
        Array.Copy(_preview, _distance, Count);
        return true;
    }

    /// <summary><paramref name="cell"/>의 배치 캐릭터가 통행을 막는지 확인한다.</summary>
    private bool BlocksRoute(int cell) => _lineup[cell] != null && _lineup[cell].Unit.Role != Piece.Trap;

    /// <summary>복원 또는 유닛 제거 직후 실제 경로가 열렸으면 같은 초의 후속 공격 전에 가중 피해를 해제한다.</summary>
    private void RebuildRoute()
    {
        FindDistances(_distance, -1);
        if (Finished || RouteLength >= 0 || Save.BlockadeStartSecond > Save.StageTime)
        {
            Save.BlockadeStartSecond = 0;
        }
    }

    /// <summary><paramref name="blocked"/>를 막은 출구 기준 거리표를 <paramref name="distances"/>에 채운다.</summary>
    private void FindDistances(int[] distances, int blocked)
    {
        DefenseGridPath.FillDistances(Width, Exit, distances, _queue, _blocksRoute, blocked, ExitColumnCount);
    }

    /// <summary>현재 거리표와 배치 카드의 전투 값을 경기 전용 복사본에 기록한다.</summary>
    internal BattleDefenseSnapshot CaptureDefense()
    {
        BattleDefenseSnapshot field = new BattleDefenseSnapshot
        {
            Version = BattleDefenseSnapshot.CurrentVersion,
            SpawnZoneColumns = SpawnColumnCount,
            ExitZoneColumns = ExitColumnCount,
            Width = Width,
            Height = Height,
            Entrance = Entrance,
            Exit = Exit,
            RouteLength = RouteLength,
            Cards = new List<BattleDefenseSnapshot.PlacedCard>()
        };
        foreach (LobbyCard card in Save.Cards)
        {
            if (card.Cell < 0)
            {
                continue;
            }
            BattleDefenseSnapshot.PlacedCard placed = new BattleDefenseSnapshot.PlacedCard
            {
                UnitKey = card.Unit.Key,
                Trait = card.Unit.Trait,
                Cell = card.Cell,
                Attack = card.TotalAttack,
                Defense = card.TotalDefense,
                IsRanged = card.Unit.Role == Piece.Archer,
                MaxHealth = card.TotalHealth,
                RemainingHealth = card.RemainingHealth,
                // 사거리는 가장 멀리 닿는 칸 수로 남기고 실제 판정은 셀 모양과 네 방향 도달 칸 수를 쓴다.
                Range = card.Unit.Area.MaxReach,
                AttackShape = (int)card.Unit.Area.Shape,
                ReachLeft = card.Unit.Area.Left,
                ReachRight = card.Unit.Area.Right,
                ReachUp = card.Unit.Area.Up,
                ReachDown = card.Unit.Area.Down,
                AttackIntervalFrames = card.Unit.AttackIntervalFrames
            };
            if (card.Unit.Role == Piece.Trap)
            {
                placed.Effect = card.Unit.Effect;
                placed.Attack = TrapDamage(card);
                if (placed.Effect == TrapEffect.Stun || placed.Effect == TrapEffect.Mud)
                {
                    placed.StunSeconds = TrapPower(card);
                }
                if (placed.Effect == TrapEffect.Ice || placed.Effect == TrapEffect.Water)
                {
                    placed.EffectValue = TrapPower(card);
                }
                placed.RechargeSeconds = GetRechargeSeconds(card);
                // 로비 전투의 재충전 진행은 서버가 다시 계산할 수 없으므로 대전의 트랩은 항상 충전된 상태로 시작한다.
                placed.RemainingRechargeSeconds = 0;
            }
            field.Cards.Add(placed);
        }
        return field;
    }

    /// <summary><paramref name="cell"/>에서 <paramref name="preview"/>에 해당하는 최단 경로의 다음 칸을 구한다.</summary>
    public int Next(int cell, bool preview)
    {
        int[] distances = preview ? _preview : _distance;
        return DefenseGridPath.Next(Width, distances, cell);
    }

    /// <summary>로비 전투를 한 초 진행해 이동, 소환, 공격, 정비를 순서대로 처리한다.</summary>
    public void Tick()
    {
        if (!Started)
        {
            return;
        }
        _defeated.Clear();
        TrapHits.Clear();
        _clampedCells.Clear();
        Save.Seconds++;
        if (Finished)
        {
            TickIdleCombat();
            return;
        }
        Save.StageTime++;
        AdvanceMonsters();
        // 이동 중 돌파로 끝난 도전을 같은 틱에서 다시 클리어로 판정하지 않는다.
        if (Finished)
        {
            return;
        }
        if (Save.StageTime % _rules.GhostSpawnSeconds == 0)
        {
            Save.Monsters.Add(new Monster { Ghost = true, SpawnSecond = Seconds, Cell = Entrance, PreviousCell = Entrance, FacingCell = Entrance + 1 });
        }
        if (!SpawnsFinished && NextSpawn == 0)
        {
            SpawnMonster(false);
        }
        AttackWithCards();
        ResolveWave();
    }

    /// <summary>정비 중에도 최고 클리어 단계의 적을 반복 소환하고 전멸한 웨이브만 적립한다.</summary>
    private void TickIdleCombat()
    {
        if (Save.IdleSpawned == 0)
        {
            Array.Clear(_contacts, 0, _contacts.Length);
            GhostExitSecond = -1;
            ResetRoundSkills(rechargeTraps: false);
            SpawnMonster(true);
        }
        Save.IdleTime++;
        AdvanceMonsters();
        if (Save.IdleSpawned == 0)
        {
            // 돌파한 웨이브는 보상 없이 다음 초부터 다시 시작한다.
            return;
        }
        LobbyStageRules.Stage plan = _rules.GetStage(IdleStage);
        int count = _rules.GetEnemyCount(IdleStage);
        bool waveSent = Save.IdleSpawned >= count || Save.IdleSpawned % plan.WaveSize == 0;
        if (!waveSent && Save.IdleTime - Save.IdleLastSpawnTime >= plan.Interval)
        {
            SpawnMonster(false);
            waveSent = Save.IdleSpawned >= count || Save.IdleSpawned % plan.WaveSize == 0;
        }
        AttackWithCards();
        bool cleared = waveSent && _regularCount == 0;
        if (cleared)
        {
            CompletedWaves++;
        }
        if ((cleared && Save.IdleSpawned >= count) || Save.IdleTime >= _rules.GetTimeLimit(IdleStage))
        {
            ResetIdleCombat();
        }
        else if (cleared)
        {
            SpawnMonster(true);
        }
    }

    /// <summary>반복 전투 중 남은 적과 시계만 비우고 누적 보상과 도전 결과를 보존한다.</summary>
    private void ResetIdleCombat()
    {
        Save.Monsters.Clear();
        _regularCount = 0;
        Save.IdleTime = 0;
        Save.IdleSpawned = 0;
        Save.IdleLastSpawnTime = 0;
    }

    /// <summary>현재 전투의 논리 시각에 맞춰 유닛별 공격과 지원 특성을 적용한다.</summary>
    private void AttackWithCards()
    {
        long time = (long)CombatTime * GameSpec.LogicFramesPerSecond;
        bool hasHaste = false;
        foreach (LobbyCard card in Save.Cards)
        {
            if (card.Cell < 0 || card.Unit.AttackIntervalFrames == 0)
            {
                continue;
            }
            int interval = card.Unit.AttackIntervalFrames;
            if (card.Skill.NextShot <= time - GameSpec.LogicFramesPerSecond || card.Skill.NextShot > time + interval)
            {
                // 첫 배치와 구버전 복원은 기존 공격 주기의 다음 발사 시각에서 시작한다.
                long start = time - GameSpec.LogicFramesPerSecond;
                int offset = Math.Max(0, interval - GameSpec.LogicFramesPerSecond);
                card.Skill.NextShot = start + interval - (start + offset) % interval;
            }
            if (card.Unit.Trait == UnitTrait.Haste)
            {
                hasHaste = true;
            }
            else if (card.Unit.Trait == UnitTrait.Rain)
            {
                TraitRules.Support(this, card.Cell, card.Unit.Trait, time);
            }
            if (card.Unit.Trait == UnitTrait.Chill)
            {
                Chill(card.Cell);
            }
            while (card.Skill.NextShot <= time)
            {
                card.Skill.NextShot += interval;
                if (!_clampedCells.Contains(card.Cell))
                {
                    Attack(card.Cell);
                }
            }
        }
        // 같은 초의 모든 사격을 끝낸 뒤 셀 순서대로 다음 사격 시각을 앞당긴다.
        if (hasHaste)
        {
            foreach (LobbyCard card in _lineup)
            {
                if (card != null && card.Unit.Trait == UnitTrait.Haste)
                {
                    TraitRules.Support(this, card.Cell, UnitTrait.Haste, time);
                }
            }
        }
    }

    /// <summary><paramref name="monster"/>의 다음 두 걸음을 늦춘다. 같은 둔화는 겹쳐서 기다리지 않는다.</summary>
    private static void Slow(Monster monster)
    {
        if (ResistSlow(monster))
        {
            return;
        }
        if (monster.SlowSteps == 0)
        {
            monster.SlowWait = true;
        }
        monster.SlowSteps = Math.Max(2, monster.SlowSteps);
    }

    /// <summary><paramref name="cell"/>에 일반 적이 둘 이상 인접했을 때만 모두 둔화한다.</summary>
    internal void Chill(int cell)
    {
        Monster first = null;
        bool activated = false;
        foreach (Monster target in Save.Monsters)
        {
            if (target.Ghost || !TraitRules.Adjacent(Width, cell, target.Cell))
            {
                continue;
            }
            if (first == null)
            {
                first = target;
                continue;
            }
            // 두 번째 적을 찾은 순간부터 각 적에게 한 번만 적용해 잠수병 면역을 보존한다.
            if (!activated)
            {
                Slow(first);
                activated = true;
            }
            Slow(target);
        }
    }

    /// <summary>마지막 초의 처치를 반영한 뒤 제한 시간과 다음 웨이브의 첫 소환을 판정한다.</summary>
    private void ResolveWave()
    {
        bool waveCleared = _regularCount == 0 && SpawnsFinished;
        // 마지막 초에 중간 웨이브를 막아도 처치분은 적립하고 다음 웨이브 소환만 생략한다.
        if (waveCleared)
        {
            CompletedWaves++;
        }
        if (waveCleared && Save.Spawned >= EnemyCount)
        {
            FinishAttempt(StageResult.Cleared);
        }
        else if (RemainingTime == 0)
        {
            FinishAttempt(StageResult.TimedOut);
        }
        else if (waveCleared)
        {
            SpawnMonster(true);
        }
    }

    /// <summary>방치형 보상의 지급 기준이 되는 단계다. 첫 클리어 전에는 1단계 기준으로 쌓는다.</summary>
    public int IdleStage => Math.Max(1, Save.HighestClearedStage);
    /// <summary>서버가 확인한 미수령 방치형 웨이브 수다.</summary>
    public int IdleWaves => Save.IdleWaves;
    /// <summary>이 보드에서 전멸시킨 웨이브 수다. 첫 클리어 전의 적립은 서버만 확정한다.</summary>
    internal int CompletedWaves { get; private set; }
    /// <summary>방치형 보상 한 번에 필요한 웨이브 수다.</summary>
    public int IdleWavesPerPayout => _rules.GetStage(IdleStage).IdleWaves;
    /// <summary>지금 수령할 수 있는 방치형 보상 횟수다.</summary>
    public int IdlePayouts => Save.IdleWaves / IdleWavesPerPayout;
    /// <summary>접속 여부와 관계없이 웨이브 하나로 인정하는 초다. 최고 단계를 클리어한 기록이 없으면 그 단계의 기준 시간을 쓴다.</summary>
    public int IdleWaveSeconds => Save.IdleWaveSeconds > 0 ? Save.IdleWaveSeconds : _rules.GetWaveSeconds(IdleStage);
    /// <summary>한 번 수령할 때 방치형 보상으로 인정하는 최대 시간이다.</summary>
    public int IdleMaxHours => _rules.IdleMaxSeconds / 3600;
    /// <summary>처치한 웨이브 <paramref name="waves"/>개를 방치형 보상에 쌓고 보관 상한에서 멈춘다.</summary>
    internal void AddIdleWaves(long waves)
    {
        Save.IdleWaves = (int)Math.Min(_rules.IdleMaxWaves, Save.IdleWaves + Math.Max(0, waves));
    }

    /// <summary><paramref name="cell"/>의 우회로를 우선하며 고립된 적은 출구 방향의 방벽으로 접근한다.</summary>
    private int StepTowardExit(int cell) => DefenseGridPath.StepTowardExit(Width, Exit, _distance, cell);

    /// <summary>잠수병 <paramref name="monster"/>의 잠수모로 첫 감속을 막는다.</summary>
    private static bool ResistSlow(Monster monster)
    {
        if (monster.Kind != EnemyKind.Diver || monster.UsedSkill)
        {
            return false;
        }
        monster.UsedSkill = true;
        return true;
    }

    /// <summary><paramref name="source"/> 주변 두 칸 안에서 <paramref name="kind"/>에 맞는 가장 가까운 동료를 찾는다. 동률은 출현순이다.</summary>
    private Monster NearbyPirate(Monster source, EnemyKind? kind)
    {
        Monster result = null;
        int best = 3;
        foreach (Monster ally in Save.Monsters)
        {
            if (ally == source || ally.Ghost || (kind.HasValue && (kind.Value != ally.Kind || ally.Stun > 0)))
            {
                continue;
            }
            int distance = Math.Abs(ally.Cell % Width - source.Cell % Width) + Math.Abs(ally.Cell / Width - source.Cell / Width);
            if (distance < best)
            {
                best = distance;
                result = ally;
            }
        }
        return result;
    }

    /// <summary>이동 직전 <paramref name="monster"/>의 회복·보호막·증원을 한 번만 발동한다.</summary>
    private void SupportPirates(Monster monster)
    {
        if (monster.UsedSkill)
        {
            return;
        }
        if (monster.Kind == EnemyKind.Moon)
        {
            Monster ally = NearbyPirate(monster, null);
            if (ally == null)
            {
                ally = monster;
            }
            ally.Shielded = true;
        }
        else if (monster.Kind == EnemyKind.Potion && monster.Health <= monster.MaxHealth / 2)
        {
            monster.Health += monster.MaxHealth / 5;
        }
        else if (monster.Kind == EnemyKind.King && monster.Health <= monster.MaxHealth / 2)
        {
            // 정규 편성과 웨이브 보상은 그대로 두고 두 정찰병도 처치해야 완료한다.
            for (int i = 0; i < 2; i++)
            {
                int cell = GetSpawnCell(i);
                int health = Math.Max(1, _rules.GetHealth(EnemyKind.Scout, CombatStage) / 3);
                Save.Monsters.Add(new Monster
                {
                    Kind = EnemyKind.Scout, Cell = cell, PreviousCell = cell, FacingCell = cell + 1,
                    Health = health, MaxHealth = health, SpawnSecond = Seconds, AwaitingSpawnAttack = true,
                    Reinforcement = true, ReinforcementNumber = i
                });
                _regularCount++;
            }
        }
        else
        {
            return;
        }
        monster.UsedSkill = true;
        monster.SkillSecond = Seconds;
    }

    /// <summary><paramref name="monster"/>가 빈 칸 <paramref name="next"/> 너머를 찌르거나 직선으로 한 칸 더 달릴 수 있는지 판정한다.</summary>
    private int PirateStep(Monster monster, int next)
    {
        bool drummerTarget = (monster.Kind == EnemyKind.Soldier || monster.Kind == EnemyKind.Guard) &&
            CombatStage > _rules.StageCount;
        if (!drummerTarget && monster.Kind != EnemyKind.Coral && monster.Kind != EnemyKind.Hook && monster.Kind != EnemyKind.Coin)
        {
            return next;
        }
        if (monster.Ghost || next == monster.Cell || IsExitCell(next) || PieceAt(next) != Piece.Empty)
        {
            return next;
        }
        int beyond = StepTowardExit(next);
        if (monster.Kind == EnemyKind.Coral && BlocksRoute(beyond))
        {
            return beyond;
        }
        if (monster.UsedSkill || monster.SlowSteps > 0 || monster.Marks.Steps > 0 ||
            beyond - next != next - monster.Cell || IsExitCell(beyond) || PieceAt(beyond) != Piece.Empty ||
            Save.Sprouts.Contains(next))
        {
            return next;
        }
        bool dash = monster.Kind == EnemyKind.Hook && Seconds - monster.SpawnSecond >= 3;
        dash |= monster.Kind == EnemyKind.Coin && monster.Health <= monster.MaxHealth / 2;
        if (drummerTarget)
        {
            dash = NearbyPirate(monster, EnemyKind.Drummer) != null;
        }
        if (!dash)
        {
            return next;
        }
        monster.UsedSkill = true;
        monster.SkillSecond = Seconds;
        return beyond;
    }

    /// <summary>소환 순서로 이동하고 막힌 유닛의 체력과 트랩 재충전 시각을 공유한다.</summary>
    private void AdvanceMonsters()
    {
        // 자기 이동 차례 전에 연쇄로 쓰러진 적도 이번 초의 출발 칸에서 표시한다.
        foreach (Monster enemy in Save.Monsters)
        {
            enemy.PreviousCell = enemy.Cell;
        }
        for (int i = 0; i < Save.Monsters.Count; i++)
        {
            Monster monster = Save.Monsters[i];
            long time = (long)CombatTime * GameSpec.LogicFramesPerSecond;
            if (!monster.Ghost && monster.Marks.BurnAt(time) >= 0 && Damage(monster, 2))
            {
                i--;
                continue;
            }
            if (monster.AwaitingSpawnAttack)
            {
                // 직전 웨이브의 마지막 적과 첫 적이 같은 초에 소환될 수 있다.
                // 재접속도 첫 사격 직전에 표적만 지우고, 진행 중인 웨이브의 해적왕 증원은 제외한다.
                if (!monster.Reinforcement)
                {
                    foreach (LobbyCard card in Save.Cards)
                    {
                        card.Skill.LastTarget = 0;
                    }
                }
                // 전투 시작과 웨이브 전환은 사격 단계 밖에서 소환하므로 첫 사격 판정 뒤부터 이동한다.
                monster.AwaitingSpawnAttack = false;
                continue;
            }
            if (monster.Stun > 0)
            {
                monster.Stun--;
                continue;
            }
            if (monster.SlowWait)
            {
                monster.SlowWait = false;
                continue;
            }
            SupportPirates(monster);
            int next = PirateStep(monster, StepTowardExit(monster.Cell));
            Piece piece = PieceAt(next);
            monster.FacingCell = next;
            if (piece == Piece.Archer || piece == Piece.Wall)
            {
                if (Finished)
                {
                    // 정비 중에는 길이 막혀도 배치한 카드의 체력을 깎지 않는다.
                    continue;
                }
                monster.StrikeSecond = Seconds;
                LobbyCard blocker = _lineup[next];
                // 공격력과 원거리 유닛 배율, 반사 비율은 로비 스테이지 규칙 데이터에서 온다.
                long impact = monster.Ghost ? _rules.GetGhostAttack(Stage) : _rules.GetAttack(monster.Kind, CombatStage);
                if (!monster.UsedSkill && (monster.Kind == EnemyKind.Bomber || monster.Kind == EnemyKind.Gunner ||
                    monster.Kind == EnemyKind.Anchor || monster.Kind == EnemyKind.Claw))
                {
                    monster.UsedSkill = true;
                    monster.SkillSecond = Seconds;
                    if (monster.Kind == EnemyKind.Claw)
                    {
                        _clampedCells.Add(next);
                    }
                    else
                    {
                        impact *= 2;
                    }
                }
                if (piece == Piece.Archer)
                {
                    impact = impact * _rules.RangedDamagePercent / 100;
                }
                int elapsed = 0;
                if (RouteLength < 0)
                {
                    if (Save.BlockadeStartSecond == 0)
                    {
                        Save.BlockadeStartSecond = Save.StageTime;
                    }
                    elapsed = Save.StageTime - Save.BlockadeStartSecond;
                }
                long damage = _rules.Penalty.Damage(impact, blocker.TotalDefense, elapsed);
                if (damage > 0)
                {
                    if (!blocker.NeedsTreatment)
                    {
                        RosterVersion++;
                    }
                    blocker.RemainingHealth = (int)Math.Max(0L, blocker.RemainingHealth - damage);
                    HealthVersion++;
                }
                if (piece == Piece.Wall)
                {
                    RecordContact(next, monster, false, defending: true);
                    if (!monster.Ghost && Damage(monster, GetReflectDamage(blocker)))
                    {
                        i--;
                    }
                }
                if (blocker.RemainingHealth <= 0)
                {
                    blocker.Cell = -1;
                    DeployedVersion++;
                    _lineup[next] = null;
                    RosterVersion++;
                    RebuildRoute();
                }
                continue;
            }
            monster.Cell = next;
            if (monster.SlowSteps > 0)
            {
                monster.SlowSteps--;
                monster.SlowWait = monster.SlowSteps > 0;
            }
            if (!monster.Ghost && !IsExitCell(next) && next != monster.PreviousCell)
            {
                if (monster.Marks.Steps > 0)
                {
                    monster.Marks.Steps--;
                    if (Damage(monster, 2))
                    {
                        i--;
                        continue;
                    }
                }
                bool push = TraitRules.Enter(this, next, time, ref monster.Marks, Save.Sprouts, out bool hold);
                if (hold)
                {
                    monster.Stun = Math.Max(1, monster.Stun);
                }
                // 밟은 트랩부터 처리한다. 도중 처치되면 밀어낼 대상도 사라진다.
                if (piece == Piece.Trap && IsCharged(next))
                {
                    i = TriggerTrap(i, _lineup[next]);
                }
                if (push && monster.Health > 0 && !BlocksRoute(monster.PreviousCell))
                {
                    monster.Cell = monster.PreviousCell;
                }
            }
            if (IsExitCell(next))
            {
                if (monster.Ghost)
                {
                    GhostExitSecond = Seconds;
                    GhostExitFrom = monster.PreviousCell;
                }
                else
                {
                    if (Finished)
                    {
                        ResetIdleCombat();
                        return;
                    }
                    Save.Escaped++;
                    FinishAttempt(StageResult.Breached);
                    return;
                }
                Save.Monsters.RemoveAt(i);
                i--;
            }
        }
    }

    /// <summary>길을 막은 근접 <paramref name="blocker"/>를 친 적이 되돌려 받는 피해이며 반사 비율이 0이면 없다.</summary>
    private int GetReflectDamage(LobbyCard blocker) => (int)((long)blocker.TotalAttack * _rules.ReflectPercent / 100);

    /// <summary><paramref name="unit"/>의 공격 범위에서 출구에 가까운 적을 공격하고 처치 보상을 지급한다.</summary>
    private void Attack(int unit)
    {
        LobbyCard attacker = _lineup[unit];
        Monster target = null;
        int bestDistance = int.MaxValue;
        foreach (Monster monster in Save.Monsters)
        {
            if (monster.Ghost)
            {
                continue;
            }
            int distance = _distance[monster.Cell];
            if (distance < 0)
            {
                distance = int.MaxValue;
            }
            if (InArea(attacker.Unit.Area, unit, monster.Cell) && (target == null || distance < bestDistance))
            {
                target = monster;
                bestDistance = distance;
            }
        }
        UnitTrait trait = attacker.Unit.Trait;
        if (target == null)
        {
            TraitRules.Miss(trait, ref attacker.Skill);
            return;
        }
        TraitShot shot = TraitRules.Hit(trait, ref attacker.Skill, unit, target.TargetId, target.Cell,
            ref target.Marks, Save.Sprouts, (long)CombatTime * GameSpec.LogicFramesPerSecond,
            attacker.Unit.AttackIntervalFrames, attacker.TotalAttack);
        if (trait == UnitTrait.Frost)
        {
            Slow(target);
        }
        bool defeated = Damage(target, shot.Damage);
        RecordContact(unit, target, defeated);
        for (int i = 0; shot.HasExtra && i < Save.Monsters.Count; i++)
        {
            Monster other = Save.Monsters[i];
            if (other != target && !other.Ghost && shot.Includes(Width, unit, target.Cell, other.Cell,
                InArea(attacker.Unit.Area, unit, other.Cell)) && Damage(other, attacker.TotalAttack))
            {
                i--;
            }
        }
    }

    /// <summary><paramref name="moving"/>번째 적이 밟은 <paramref name="trap"/>을 한 번만 소모한다.
    /// 연쇄 처치까지 반영해 이동 반복문이 이어갈 인덱스를 돌려준다.</summary>
    private int TriggerTrap(int moving, LobbyCard trap)
    {
        TrapEffect effect = trap.Unit.Effect;
        int power = TrapPower(trap);
        int damage = TrapDamage(trap);
        int recharge = Math.Max(1, GetRechargeSeconds(trap) - TraitRules.Repair(this, trap.Cell));
        trap.ReadyAt = (int)Math.Min(int.MaxValue, (long)Seconds + recharge);
        TrapRules.Select(Width, moving, effect, Monsters, _trapTargets);
        for (int hit = 0; hit < _trapTargets.Count; hit++)
        {
            Monster target = Monsters[_trapTargets[hit]];
            int before = target.Health;
            bool defeated = Damage(target, damage);
            int lost = Math.Max(0, before - Math.Max(0, target.Health));
            TrapHits.Add((effect, trap.Cell, hit, target, target.Cell, lost));
            if (defeated)
            {
                moving = TrapRules.Removed(_trapTargets, hit, moving);
                continue;
            }
            switch (effect)
            {
                case TrapEffect.Stun:
                case TrapEffect.Mud:
                    target.Stun = Math.Max(target.Stun, power);
                    break;
                case TrapEffect.Ice:
                    if (ResistSlow(target))
                    {
                        break;
                    }
                    target.SlowSteps = Math.Max(target.SlowSteps, power);
                    target.SlowWait = true;
                    break;
                case TrapEffect.Water:
                    target.WetUntil = Math.Max(target.WetUntil, (long)Seconds + power);
                    break;
            }
        }
        return moving;
    }

    /// <summary><paramref name="target"/>에 <paramref name="damage"/>를 주고 처치 시 한 번만 보상을 지급한다.</summary>
    private bool Damage(Monster target, int damage)
    {
        if (damage > 0 && (target.Shielded || (target.Kind == EnemyKind.Barrel && !target.UsedSkill)))
        {
            if (target.Shielded)
            {
                target.Shielded = false;
            }
            else
            {
                target.UsedSkill = true;
            }
            target.SkillSecond = Seconds;
            return false;
        }
        damage = TrapRules.Damage(damage, Seconds < target.WetUntil);
        if (damage >= 5 && target.Kind != EnemyKind.Banner && CombatStage > _rules.StageCount &&
            NearbyPirate(target, EnemyKind.Banner) != null)
        {
            damage -= damage / 5;
        }
        if (damage > 0 && target.HitSecond != Seconds)
        {
            target.HealthBeforeHit = target.Health;
            target.HitSecond = Seconds;
        }
        target.Health -= damage;
        if (target.Health > 0)
        {
            return false;
        }
        if (target.Kind == EnemyKind.Chest)
        {
            target.Kind = EnemyKind.Scout;
            target.Health = Math.Max(1, target.MaxHealth / 5);
            target.SkillSecond = Seconds;
            return false;
        }
        TraitRules.Killed(this, target.Cell);
        Save.Monsters.Remove(target);
        _defeated.Add(target);
        _regularCount--;
        if (!target.Reinforcement)
        {
            Save.Credit(RewardType.FreeGold.ToAssetType(), _rules.KillGold);
        }
        return true;
    }
}
