using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>기존 트랩 기록의 기본값은 마비다.</summary>
    public enum TrapEffect { Stun = 0, Fire = 1, Ice = 2, Lightning = 3, Water = 4, Mud = 5 }

    /// <summary>트랩에 맞을 수 있는 적의 위치를 제공한다. 유령은 음수다.</summary>
    internal interface ITrapTarget
    {
        int TrapCell { get; }
    }

    /// <summary>두 전장에서 발동 순간의 위치와 소환 순번으로 같은 대상을 고른다.</summary>
    internal static class TrapRules
    {
        /// <summary>기록 <paramref name="version"/>에 맞게 <paramref name="card"/>의 효과와 지속 수치를 검사한다.</summary>
        internal static bool ValidEffect(int version, BattleDefenseSnapshot.PlacedCard card)
        {
            if (version < 4 || card.RechargeSeconds == 0)
            {
                return card.Effect == TrapEffect.Stun && card.EffectValue == 0;
            }
            switch (card.Effect)
            {
                case TrapEffect.Stun:
                case TrapEffect.Mud:
                    return card.StunSeconds > 0 && card.EffectValue == 0;
                case TrapEffect.Ice:
                case TrapEffect.Water:
                    return card.StunSeconds == 0 && card.EffectValue > 0;
                case TrapEffect.Fire:
                case TrapEffect.Lightning:
                    return card.StunSeconds == 0 && card.EffectValue == 0;
                default:
                    return false;
            }
        }

        /// <summary>젖은 상태 <paramref name="wet"/>이면 후속 피해 <paramref name="damage"/>에 절반을 더하고 소수점은 버린다.</summary>
        internal static int Damage(int damage, bool wet) => wet ? (int)Math.Min(int.MaxValue, (long)damage * 3 / 2) : damage;

        /// <summary><paramref name="width"/>열에서 <paramref name="first"/>번째 적이 밟은 <paramref name="effect"/>의 대상들을
        /// <paramref name="enemies"/>에서 골라 <paramref name="targets"/>에 발동 순서대로 넣는다.</summary>
        internal static void Select<T>(int width, int first, TrapEffect effect, IReadOnlyList<T> enemies, List<int> targets) where T : ITrapTarget
        {
            targets.Clear();
            targets.Add(first);
            if (effect != TrapEffect.Lightning && effect != TrapEffect.Mud)
            {
                return;
            }
            int origin = enemies[first].TrapCell;
            while (targets.Count < 3)
            {
                int closest = -1;
                int best = 3;
                for (int index = 0; index < enemies.Count; index++)
                {
                    int cell = enemies[index].TrapCell;
                    if (index == first || cell < 0)
                    {
                        continue;
                    }
                    int distance = Math.Abs(cell % width - origin % width) + Math.Abs(cell / width - origin / width);
                    if (effect == TrapEffect.Mud)
                    {
                        if (distance <= 1)
                        {
                            targets.Add(index);
                        }
                    }
                    else if (distance < best && !targets.Contains(index))
                    {
                        closest = index;
                        best = distance;
                    }
                }
                if (closest < 0)
                {
                    break;
                }
                targets.Add(closest);
                origin = enemies[closest].TrapCell;
            }
        }

        /// <summary><paramref name="targets"/> 중 <paramref name="hit"/>번째 대상을 제거한 뒤 남은 대상과
        /// 이동 중인 <paramref name="moving"/>의 인덱스를 보정해 다음 적을 건너뛰거나 다시 이동시키지 않는다.</summary>
        internal static int Removed(List<int> targets, int hit, int moving)
        {
            int removed = targets[hit];
            for (int i = hit + 1; i < targets.Count; i++)
            {
                if (targets[i] > removed)
                {
                    targets[i]--;
                }
            }
            return removed <= moving ? moving - 1 : moving;
        }
    }

    /// <summary>배틀 카드 피벗의 효과다. 숫자는 완주 기록에 저장하므로 바꾸지 않는다.</summary>
    public enum CardPivotEffect { AttackSpeed = 1, DamageReduction = 2, RechargeSpeed = 3, AttackPower = 4 }

    /// <summary>카드 역할 하나에 적용하는 피벗 효과와 백분율이다.</summary>
    [Serializable]
    public struct CardPivotSetting
    {
        public CardPivotEffect Effect;
        public int Percent;

        /// <summary><paramref name="trap"/> 여부에 맞는 효과와 허용된 백분율인지 확인한다.</summary>
        internal bool IsValid(bool trap)
        {
            if (Percent < 0 || Percent > 100)
            {
                return false;
            }
            if (Effect == CardPivotEffect.AttackPower)
            {
                return true;
            }
            return trap ? Effect == CardPivotEffect.RechargeSpeed :
                Effect == CardPivotEffect.AttackSpeed || Effect == CardPivotEffect.DamageReduction;
        }

        /// <summary><paramref name="effect"/>에 해당하는 효과율만 반환한다.</summary>
        internal int Rate(CardPivotEffect effect) => Effect == effect ? Percent : 0;
    }

    /// <summary>현재 경기의 역할별 피벗 규칙이다. 전장 양쪽과 검증용 기록에 같은 값을 복사한다.</summary>
    [Serializable]
    public struct CardPivotRules
    {
        public CardPivotSetting Archer;
        public CardPivotSetting Wall;
        public CardPivotSetting Trap;

        internal bool IsValid => Archer.IsValid(false) && Wall.IsValid(false) && Trap.IsValid(true);
    }

    /// <summary>로비와 배틀에서 완전 봉쇄가 이어진 동안 타격당 추가할 피해를 계산한다.</summary>
    [Serializable]
    public struct BlockadePenalty
    {
        public int BonusSeconds;
        public int MaxBonusDamage;

        internal bool IsValid => BonusSeconds > 0 && MaxBonusDamage > 0;

        /// <summary>배율 적용 후 공격력 <paramref name="attack"/>에서 방어력 <paramref name="defense"/>을 빼고 첫 타격 후
        /// 경과 초 <paramref name="elapsedSeconds"/>에 따른 피해를 더한다. 구형 기록은 추가 피해가 없다.</summary>
        internal long Damage(long attack, int defense, int elapsedSeconds)
        {
            int bonus = IsValid ? Math.Min(MaxBonusDamage, elapsedSeconds / BonusSeconds) : 0;
            return Math.Max(1L, attack - defense) + bonus;
        }
    }

    /// <summary>게임 데이터에서 읽은 정찰병 수치와 방어 판정 코드의 버전이다. 클라이언트와 서버가 같은 데이터에서 같은 값을 쓴다.
    /// 소환 공식·처리 순서·표적 규칙처럼 코드의 판정 방식을 바꾸면 버전을 올려 지난 기록의 판정을 보존한다.</summary>
    internal sealed class BattleDefenseRules
    {
        /// <summary>현재 방어 판정 코드의 버전이다. 기록에 함께 저장한다.</summary>
        internal const int CurrentVersion = 6;
        /// <summary>신규 소환을 멈추는 첫 논리 틱이다. 종료 5초 전부터는 남은 정찰병만 싸운다.</summary>
        internal const int StopFrame = (GameSpec.BattleDurationSeconds - 5) * GameSpec.LogicFramesPerSecond;

        /// <summary>정찰병이 한 칸 이동하는 논리 틱 수다.</summary>
        internal int ScoutStepFrames { get; }
        /// <summary>새로 소환한 정찰병의 체력이다.</summary>
        internal int ScoutHealth { get; }

        internal int ScoutAttack { get; }
        internal int GhostAttack { get; }
        internal int GhostSeconds { get; }
        internal int RangedDamagePercent { get; }
        internal CardPivotRules CardPivot { get; }
        internal BlockadePenalty Penalty { get; }
        internal bool UsesBlockade => GhostSeconds > 0;

        /// <summary>정찰병 이동·체력·공격력(<paramref name="scoutStepFrames"/>, <paramref name="scoutHealth"/>, <paramref name="scoutAttack"/>), 유령 공격력·주기
        /// (<paramref name="ghostAttack"/>, <paramref name="ghostSeconds"/>), 원거리 피해율 <paramref name="rangedDamagePercent"/>, 피벗 <paramref name="cardPivot"/>과 봉쇄 가중 <paramref name="penalty"/>를 고정한다.</summary>
        internal BattleDefenseRules(int scoutStepFrames, int scoutHealth, int scoutAttack, int ghostAttack, int ghostSeconds,
            int rangedDamagePercent, CardPivotRules cardPivot, BlockadePenalty penalty)
            : this(scoutStepFrames, scoutHealth, scoutAttack, ghostAttack, ghostSeconds, rangedDamagePercent)
        {
            if (!cardPivot.IsValid)
            {
                throw new ArgumentException("역할별 카드 피벗 규칙이 올바르지 않습니다.", nameof(cardPivot));
            }
            CardPivot = cardPivot;
            Penalty = penalty;
        }

        /// <summary>정찰병의 이동 틱 <paramref name="scoutStepFrames"/>, 체력 <paramref name="scoutHealth"/>, 공격력 <paramref name="scoutAttack"/>과
        /// 유령 공격력 <paramref name="ghostAttack"/>, 주기 <paramref name="ghostSeconds"/>, 원거리 피해율 <paramref name="rangedDamagePercent"/>을 고정한다.</summary>
        private BattleDefenseRules(int scoutStepFrames, int scoutHealth, int scoutAttack, int ghostAttack, int ghostSeconds, int rangedDamagePercent)
            : this(scoutStepFrames, scoutHealth)
        {
            if (scoutAttack < 1 || ghostAttack < 1 || ghostSeconds < 1 || rangedDamagePercent < 1)
            {
                throw new ArgumentException("봉쇄 공격력, 유령 주기와 피해율은 양수여야 합니다.");
            }
            ScoutAttack = scoutAttack;
            GhostAttack = ghostAttack;
            GhostSeconds = ghostSeconds;
            RangedDamagePercent = rangedDamagePercent;
        }

        /// <summary>방어 판정 2에서 사용하던 이동 간격 <paramref name="scoutStepFrames"/>과 체력 <paramref name="scoutHealth"/>만 초기화한다.</summary>
        private BattleDefenseRules(int scoutStepFrames, int scoutHealth)
        {
            if (scoutStepFrames < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(scoutStepFrames), "이동 간격은 1틱 이상이어야 합니다.");
            }
            if (scoutHealth < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(scoutHealth), "정찰병 체력은 1 이상이어야 합니다.");
            }
            ScoutStepFrames = scoutStepFrames;
            ScoutHealth = scoutHealth;
        }

        /// <summary>이미 저장된 한 경기 <paramref name="record"/>를 그대로 재생할 때만 쓴다. 신규 경기 검증에는 서버의 현재 규칙을 쓴다.</summary>
        internal static BattleDefenseRules ForReplay(ReplayData record)
        {
            if (record.defenseRuleVersion == 2)
            {
                return new BattleDefenseRules(record.ScoutStepFrames, record.ScoutHealth);
            }
            if (record.defenseRuleVersion == 3)
            {
                return new BattleDefenseRules(record.ScoutStepFrames, record.ScoutHealth, record.ScoutAttack,
                    record.GhostAttack, record.GhostSeconds, record.RangedDamagePercent);
            }
            bool legacy = record.defenseRuleVersion == 4;
            if (!legacy && ((record.defenseRuleVersion != 5 && record.defenseRuleVersion != CurrentVersion) || !record.Penalty.IsValid))
            {
                throw new ArgumentException("지원하지 않는 방어 판정 버전입니다.", nameof(record));
            }
            return new BattleDefenseRules(record.ScoutStepFrames, record.ScoutHealth, record.ScoutAttack,
                record.GhostAttack, record.GhostSeconds, record.RangedDamagePercent, record.CardPivot, legacy ? default : record.Penalty);
        }

        /// <summary>새 완주 또는 연습 기록 <paramref name="record"/>에 양쪽 전장에 적용한 규칙을 저장한다.</summary>
        internal void WriteTo(ReplayData record)
        {
            record.defenseRuleVersion = UsesBlockade ? 3 : 2;
            if (CardPivot.IsValid)
            {
                record.defenseRuleVersion = Penalty.IsValid ? CurrentVersion : 4;
            }
            record.Penalty = Penalty;
            record.CardPivot = CardPivot;
            record.ScoutStepFrames = ScoutStepFrames;
            record.ScoutHealth = ScoutHealth;
            record.ScoutAttack = ScoutAttack;
            record.GhostAttack = GhostAttack;
            record.GhostSeconds = GhostSeconds;
            record.RangedDamagePercent = RangedDamagePercent;
        }

        /// <summary><paramref name="record"/>가 현재 판정 버전과 이 규칙의 정찰병 수치로 진행한 경기인지 확인한다.</summary>
        internal bool Matches(ReplayData record) =>
            Penalty.IsValid && Penalty.BonusSeconds == record.Penalty.BonusSeconds && Penalty.MaxBonusDamage == record.Penalty.MaxBonusDamage &&
            CardPivot.IsValid && CardPivot.Equals(record.CardPivot) &&
            record.defenseRuleVersion == CurrentVersion && record.ScoutStepFrames == ScoutStepFrames && record.ScoutHealth == ScoutHealth &&
            record.ScoutAttack == ScoutAttack && record.GhostAttack == GhostAttack && record.GhostSeconds == GhostSeconds &&
            record.RangedDamagePercent == RangedDamagePercent;
    }

    /// <summary>상대 매칭으로 정찰병을 소환하고 시작 배치의 경로, 트랩과 카드별 기본 공격으로 전투를 진행한다.
    /// 정수 논리 틱만 사용하므로 같은 배치와 소환·피벗 기록에서는 기기와 서버가 같은 결과를 낸다.</summary>
    internal sealed class BattleSummonField : ITraitField
    {
        private readonly TraitState[] _skills;
        private readonly List<int> _sprouts = new List<int>();
        int ITraitField.Columns => Defense.Width;
        int ITraitField.Cells => _cardsByCell.Length;
        /// <summary>배치된 <paramref name="cell"/>의 고유 특성을 조회한다.</summary>
        UnitTrait ITraitField.TraitAt(int cell) => _health[cell] > 0 ? _cardsByCell[cell].Trait : UnitTrait.None;
        /// <summary>배치된 <paramref name="cell"/>의 특성 상태를 직접 갱신한다.</summary>
        ref TraitState ITraitField.StateAt(int cell) => ref _skills[cell];

        internal const int StopFrame = BattleDefenseRules.StopFrame;
        private const ulong ChecksumSeed = 14695981039346656037UL;
        private const ulong ChecksumPrime = 1099511628211UL;
        private const ulong SpawnEvent = 1;
        private const ulong MoveEvent = 2;
        private const ulong HitEvent = 3;
        private const ulong ScoutStrike = 4;
        private const ulong GhostStrike = 5;

        /// <summary>정찰병과 분리해 표적·트랩·생존 감점에서 제외하는 등불유령의 현재 걸음이다.</summary>
        internal struct Ghost
        {
            internal int Cell;
            internal int PreviousCell;
            internal int FacingCell;
            internal ulong SpawnFrame;
            internal ulong ActionFrame;
        }

        /// <summary>방어 유닛이 마지막으로 공격받은 틱과 공격자의 칸이다.</summary>
        internal struct Contact
        {
            internal ulong Frame;
            internal int From;
        }

        /// <summary>정찰병의 소환 순번, 직전 걸음과 봉쇄 공격, 다음 이동 시각과 남은 체력을 보관한다.</summary>
        internal struct Monster : ITrapTarget
        {
            int ITrapTarget.TrapCell => Cell;
            public TraitMarks Marks;
            public int SlowSteps;
            public ulong WetUntil;
            public ulong StunUntil;
            public readonly int Id;
            public readonly ulong SpawnFrame;
            public int Cell;
            public int PreviousCell;
            public ulong EnteredFrame;
            public ulong NextStepFrame;
            public ulong StrikeFrame;
            public int StrikeTarget;
            public int Health;

            /// <summary><paramref name="id"/>번째 정찰병이 <paramref name="spawnFrame"/>에 나타난 <paramref name="cell"/>과 다음 걸음 <paramref name="nextStepFrame"/>,
            /// 남은 체력 <paramref name="health"/>를 기록한다.</summary>
            public Monster(int id, ulong spawnFrame, int cell, ulong nextStepFrame, int health)
            {
                Marks = default;
                SlowSteps = 0;
                WetUntil = 0;
                StunUntil = 0;
                Id = id;
                SpawnFrame = spawnFrame;
                Cell = cell;
                PreviousCell = cell;
                EnteredFrame = spawnFrame;
                NextStepFrame = nextStepFrame;
                StrikeFrame = 0;
                StrikeTarget = -1;
                Health = health;
            }
        }

        /// <summary>한 카드가 마지막으로 타격한 시점과 칸을 연출에 전달한다.</summary>
        internal readonly struct CombatHit
        {
            public readonly bool HasHit;
            public readonly ulong Frame;
            public readonly Monster Target;
            public readonly int HealthAfter;
            public int TargetCell => Target.Cell;
            public readonly bool IsTrap;
            public readonly bool Defeated;

            /// <summary><paramref name="frame"/>의 피격 직전 <paramref name="target"/>과 타격 뒤 <paramref name="healthAfter"/>, 트랩 여부 <paramref name="isTrap"/>을 기록한다.</summary>
            public CombatHit(ulong frame, Monster target, int healthAfter, bool isTrap)
            {
                HasHit = true;
                Frame = frame;
                Target = target;
                HealthAfter = healthAfter;
                IsTrap = isTrap;
                Defeated = healthAfter <= 0;
            }
        }

        /// <summary>전투 중 해당 칸에서 사용할 카드 공격과 트랩 시간을 경기 시작 값으로 보관한다.</summary>
        private readonly struct FieldCard
        {
            public readonly int Cell;
            public readonly int Attack;
            public readonly int Defense;
            public readonly bool IsRanged;
            public readonly CardPivotSetting Pivot;
            public readonly AttackArea Area;
            public readonly ulong ShotInterval;
            public readonly ulong RechargeFrames;
            public readonly ulong StunFrames;
            public readonly UnitTrait Trait;
            public readonly TrapEffect Effect;
            public readonly int EffectValue;

            /// <summary><paramref name="card"/>의 배치 능력치와 공격 범위 <paramref name="area"/>, <paramref name="shotInterval"/> 공격 주기와 원거리 여부 <paramref name="ranged"/>, 피벗 <paramref name="pivot"/>을 고정한다.</summary>
            public FieldCard(BattleDefenseSnapshot.PlacedCard card, AttackArea area, int shotInterval, bool ranged, CardPivotSetting pivot)
            {
                Cell = card.Cell;
                Attack = card.Attack;
                Defense = card.Defense;
                IsRanged = ranged;
                Pivot = pivot;
                Area = area;
                ShotInterval = (ulong)shotInterval;
                RechargeFrames = (ulong)card.RechargeSeconds * GameSpec.LogicFramesPerSecond;
                Trait = card.Trait;
                Effect = card.Effect;
                EffectValue = card.EffectValue;
                StunFrames = (ulong)card.StunSeconds * GameSpec.LogicFramesPerSecond;
            }
        }

        private readonly List<Monster> _monsters = new List<Monster>();
        private readonly ulong _stepFrames;
        private readonly int _scoutHealth;
        private readonly int[] _nextCells;
        private readonly int[] _distances;
        private readonly BattleDefenseRules _rules;
        private ulong? _firstBlockadeStrike;
        private readonly int[] _health;
        private readonly Contact[] _contacts;
        private readonly List<Ghost> _ghosts = new List<Ghost>();
        internal IReadOnlyList<Ghost> Ghosts => _ghosts;
        internal IReadOnlyList<int> UnitHealth => _health;
        internal IReadOnlyList<Contact> Contacts => _contacts;
        internal int DestroyedUnits { get; private set; }
        private readonly int[] _cellCounts;
        private readonly FieldCard[] _cardsByCell;
        private readonly List<FieldCard> _shooters = new List<FieldCard>();
        // 발동 직전까지의 가속 소수부를 재충전에 넘기지 않도록 시작·완료 시각을 모두 1/100틱으로 보관한다.
        private const ulong TrapUnitsPerFrame = 100;
        private readonly ulong[] _trapReadyUnits;
        private readonly int[] _pivotDamageRemainders;
        private bool _pivotActive;
        private int _pivotTicks;
        /// <summary>트랩 발동 시에만 증가한다. 화면은 재충전 표시가 바뀔 때까지 같은 시계를 사용한다.</summary>
        internal int TrapVersion { get; private set; }
        internal ulong TrapClock => CurrentFrame * TrapUnitsPerFrame +
            (ulong)(_pivotTicks * _rules.CardPivot.Trap.Rate(CardPivotEffect.RechargeSpeed));
        private readonly CombatHit[] _lastHits;
        private readonly List<int> _trapTargets = new List<int>();
        private Queue<(int Cell, CombatHit Hit, bool Extra)> _pendingHits;
        /// <summary>화면을 연결한 전장만 다음 화면 갱신까지 모든 피격을 판정 순서로 보관한다.</summary>
        internal Queue<(int Cell, CombatHit Hit, bool Extra)> TrackHits()
        {
            _pendingHits = new Queue<(int Cell, CombatHit Hit, bool Extra)>();
            return _pendingHits;
        }
        private ulong _processedFrameCount;
        private ulong _checksum = ChecksumSeed;
        internal BattleDefenseSnapshot Defense { get; }
        internal IReadOnlyList<Monster> Monsters => _monsters;
        internal ulong StepFrames => _stepFrames;
        internal int ScoutHealth => _scoutHealth;
        internal IReadOnlyList<int> CellCounts => _cellCounts;
        /// <summary>현재 배치의 각 칸에서 정찰병이 다음 걸음에 도착할 칸이다.</summary>
        internal IReadOnlyList<int> NextCells => _nextCells;
        internal int OccupancyVersion { get; private set; }
        internal int TotalSpawned { get; private set; }
        internal int DefeatedCount => TotalSpawned - _monsters.Count;
        /// <summary>현재 전장에 살아 있는 정찰병 수이며 종료 시 감점 대상이다.</summary>
        internal int SurvivorCount => _monsters.Count;
        internal int CombatVersion { get; private set; }
        internal ulong CurrentFrame => _processedFrameCount > 0 ? _processedFrameCount - 1 : 0;
        internal IReadOnlyList<CombatHit> LastHits => _lastHits;

        /// <summary>피해를 남긴 <paramref name="cell"/>에 아직 발사 유닛이나 트랩이 있는지 확인한다.</summary>
        internal bool HasHitSource(int cell) => _health[cell] > 0 || _cardsByCell[cell].RechargeFrames > 0;

        /// <summary><paramref name="cell"/>에 설치된 트랩의 재충전이 현재 논리 틱에 끝났는지 확인한다.</summary>
        internal bool IsTrapReady(int cell) => TrapClock >= _trapReadyUnits[cell];

        /// <summary><paramref name="cell"/>의 트랩이 다시 준비되기까지 남은 논리 초를 올림한다.</summary>
        internal int RechargeSecondsLeft(int cell) => RechargeSecondsLeft(cell, out _);

        /// <summary><paramref name="cell"/>의 남은 초와 표시가 다음에 바뀌는 트랩 시각 <paramref name="nextChange"/>를 구한다.</summary>
        internal int RechargeSecondsLeft(int cell, out ulong nextChange)
        {
            ulong ready = _trapReadyUnits[cell];
            ulong now = TrapClock;
            if (now >= ready)
            {
                nextChange = ulong.MaxValue;
                return 0;
            }
            const ulong unitsPerSecond = GameSpec.LogicFramesPerSecond * TrapUnitsPerFrame;
            ulong seconds = (ready - now + unitsPerSecond - 1) / unitsPerSecond;
            nextChange = ready - (seconds - 1) * unitsPerSecond;
            return (int)seconds;
        }

        /// <summary>지금까지의 소환·처치·생존 수와 진행 검증값이다. 종료 뒤에는 기록에 저장해 서버 재계산과 대조한다.</summary>
        internal BattleDefenseResult Result => new BattleDefenseResult
        {
            Spawned = TotalSpawned,
            Defeated = DefeatedCount,
            Survivors = _monsters.Count,
            Checksum = _checksum
        };

        /// <summary><paramref name="defense"/>의 배치를 검증한 뒤 <paramref name="rules"/>의 정찰병 수치로 전장을 준비한다. 소환 수는 틱마다 밖에서 받는다.</summary>
        internal BattleSummonField(BattleDefenseSnapshot defense, BattleDefenseRules rules)
        {
            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }
            // 모델이 직접 검증해 로비를 거치지 않은 호출(서버 재계산 등)에서도 잘못된 배치로 진행하지 않는다.
            if (defense == null || !defense.IsValid())
            {
                throw new ArgumentException("방어선 배치가 없거나 재생할 수 없는 값입니다.", nameof(defense));
            }
            Defense = defense;
            _stepFrames = (ulong)rules.ScoutStepFrames;
            _scoutHealth = rules.ScoutHealth;
            _rules = rules;
            int cells = defense.Width * defense.Height;
            _nextCells = new int[cells];
            _distances = new int[cells];
            _health = new int[cells];
            _pivotDamageRemainders = new int[cells];
            _contacts = new Contact[cells];
            _cellCounts = new int[_nextCells.Length];
            _cardsByCell = new FieldCard[_nextCells.Length];
            _skills = new TraitState[_nextCells.Length];
            _trapReadyUnits = new ulong[_nextCells.Length];
            _lastHits = new CombatHit[_nextCells.Length];
            foreach (BattleDefenseSnapshot.PlacedCard card in defense.Cards)
            {
                bool ranged = defense.Version >= 8 && card.IsRanged;
                CardPivotSetting pivot = ranged ? rules.CardPivot.Archer : rules.CardPivot.Wall;
                if (card.RechargeSeconds > 0)
                {
                    pivot = rules.CardPivot.Trap;
                }
                _cardsByCell[card.Cell] = new FieldCard(card, defense.GetAttackArea(card), defense.GetAttackIntervalFrames(card), ranged, pivot);
                if (card.RechargeSeconds == 0)
                {
                    _health[card.Cell] = card.RemainingHealth;
                }
                if (card.RemainingRechargeSeconds > 0)
                {
                    // 0번 틱이 첫 경과 틱이므로 처음 1초의 재충전은 49번 틱에 끝난다.
                    _trapReadyUnits[card.Cell] = ((ulong)card.RemainingRechargeSeconds * GameSpec.LogicFramesPerSecond - 1) * TrapUnitsPerFrame;
                }
            }
            BuildRoute();
            // 같은 틱에 여러 카드가 발사할 때 배치 기록의 나열 순서와 관계없이 셀 번호 순으로 처리한다.
            foreach (FieldCard card in _cardsByCell)
            {
                if (card.ShotInterval > 0)
                {
                    _skills[card.Cell].NextShot = (long)card.ShotInterval;
                    _shooters.Add(card);
                }
            }
        }

        /// <summary>배치가 바뀔 때 거리표와 다음 걸음을 함께 갱신한다. 탐색 큐는 다음 걸음 배열을 재사용한다.</summary>
        private void BuildRoute()
        {
            DefenseGridPath.FillDistances(Defense.Width, Defense.Exit, _distances, _nextCells, cell => _health[cell] > 0, -1, Defense.ExitColumns);
            if (_distances[Defense.Entrance] >= 0)
            {
                _firstBlockadeStrike = null;
            }
            for (int cell = 0; cell < _nextCells.Length; cell++)
            {
                int next = DefenseGridPath.StepTowardExit(Defense.Width, Defense.Exit, _distances, cell);
                if (next < 0 || _health[next] > 0)
                {
                    next = cell;
                }
                else if (_distances[next] == 0)
                {
                    next = Defense.Entrance;
                }
                _nextCells[cell] = next;
            }
        }

        /// <summary><paramref name="from"/>의 정찰병 또는 유령(<paramref name="ghost"/>)이 우회할 수 없는 유닛을 한 번 때리고 대상 칸을 반환한다.</summary>
        private int StrikeBlocker(int from, bool ghost)
        {
            int target = DefenseGridPath.StepTowardExit(Defense.Width, Defense.Exit, _distances, from);
            if (_distances[from] >= 0 || target < 0 || _health[target] <= 0)
            {
                return -1;
            }
            FieldCard card = _cardsByCell[target];
            long attack = ghost ? _rules.GhostAttack : _rules.ScoutAttack;
            if (card.IsRanged)
            {
                attack = attack * _rules.RangedDamagePercent / 100;
            }
            int elapsed = 0;
            if (_distances[Defense.Entrance] < 0)
            {
                if (!_firstBlockadeStrike.HasValue)
                {
                    _firstBlockadeStrike = CurrentFrame;
                }
                elapsed = (int)((CurrentFrame - _firstBlockadeStrike.Value) / GameSpec.LogicFramesPerSecond);
            }
            long damage = _rules.Penalty.Damage(attack, card.Defense, elapsed);
            damage -= PivotDamage(card, CardPivotEffect.DamageReduction, damage);
            _health[target] = (int)Math.Max(0L, _health[target] - damage);
            _contacts[target] = new Contact { Frame = CurrentFrame, From = from };
            Fold(ghost ? GhostStrike : ScoutStrike, CurrentFrame, ((ulong)from << 32) | (uint)target, (ulong)_health[target]);
            CombatVersion++;
            if (_health[target] == 0)
            {
                // 시작 배치와 이미 발동한 화상 정보는 남기고, 같은 틱의 후속 이동과 사격부터 빈칸으로 처리한다.
                DestroyedUnits++;
                for (int i = 0; i < _shooters.Count; i++)
                {
                    if (_shooters[i].Cell == target)
                    {
                        _shooters.RemoveAt(i);
                        break;
                    }
                }
                BuildRoute();
            }
            return target;
        }

        /// <summary><paramref name="frame"/>까지 한 걸음이 지난 유령은 이동 또는 봉쇄 공격을 하고 출구에서 퇴장한다.</summary>
        private void AdvanceGhosts(ulong frame)
        {
            for (int i = 0; i < _ghosts.Count; i++)
            {
                Ghost ghost = _ghosts[i];
                if (frame < ghost.ActionFrame + _stepFrames)
                {
                    continue;
                }
                int next = _nextCells[ghost.Cell];
                ghost.PreviousCell = ghost.Cell;
                ghost.ActionFrame = frame;
                if (next == ghost.Cell)
                {
                    ghost.FacingCell = StrikeBlocker(ghost.Cell, true);
                }
                else if (next == Defense.Entrance && _distances[ghost.Cell] == 1)
                {
                    _ghosts.RemoveAt(i--);
                    CombatVersion++;
                    continue;
                }
                else
                {
                    ghost.Cell = next;
                    ghost.FacingCell = next;
                }
                _ghosts[i] = ghost;
                CombatVersion++;
            }
            ulong interval = (ulong)_rules.GhostSeconds * GameSpec.LogicFramesPerSecond;
            if (frame > 0 && frame < StopFrame && frame % interval == 0)
            {
                int start = Defense.Entrance;
                _ghosts.Add(new Ghost
                {
                    Cell = start,
                    PreviousCell = start,
                    FacingCell = start + 1,
                    SpawnFrame = frame,
                    ActionFrame = frame
                });
                CombatVersion++;
            }
        }

        /// <summary><paramref name="frame"/>에 이동·트랩과 봉쇄 공격, 유령 행동, <paramref name="summonCount"/>마리의 신규 소환, 카드 사격을 차례로 처리한다.
        /// <paramref name="pivotActive"/>는 이 전장을 방어하는 보드의 피벗 상태다.</summary>
        internal void Advance(ulong frame, int summonCount, bool pivotActive = false)
        {
            if (frame >= GameSpec.BattleFrameCount || frame < _processedFrameCount)
            {
                return;
            }
            _processedFrameCount = frame + 1;
            _pivotActive = pivotActive;
            if (_pivotActive)
            {
                _pivotTicks++;
            }
            MoveMonsters(frame);
            if (_rules.UsesBlockade)
            {
                AdvanceGhosts(frame);
            }
            if (frame < StopFrame)
            {
                SpawnScouts(frame, summonCount);
            }
            FireShots(frame);
        }

        /// <summary><paramref name="frame"/>에 걸을 정찰병을 선입 순으로 이동시키고 새로 밟은 트랩을 발동한다.</summary>
        private void MoveMonsters(ulong frame)
        {
            for (int index = 0; index < _monsters.Count; index++)
            {
                Monster monster = _monsters[index];
                long time = (long)frame + 1;
                int fire = monster.Marks.BurnAt(time);
                if (fire >= 0)
                {
                    _monsters[index] = monster;
                    if (ApplyHit(index, _cardsByCell[fire], false, 2, true))
                    {
                        index--;
                        continue;
                    }
                    monster = _monsters[index];
                }
                if (frame < monster.NextStepFrame)
                {
                    continue;
                }
                int next = _nextCells[monster.Cell];
                ulong nextStep = frame + _stepFrames;
                monster.NextStepFrame = nextStep;
                if (next == monster.Cell)
                {
                    if (_rules.UsesBlockade)
                    {
                        monster.StrikeFrame = frame;
                        monster.StrikeTarget = StrikeBlocker(monster.Cell, false);
                    }
                    _monsters[index] = monster;
                    continue;
                }
                _cellCounts[monster.Cell]--;
                _cellCounts[next]++;
                monster.PreviousCell = monster.Cell;
                monster.Cell = next;
                monster.EnteredFrame = frame;
                if (monster.SlowSteps > 0)
                {
                    monster.SlowSteps--;
                    if (monster.SlowSteps > 0)
                    {
                        monster.NextStepFrame += _stepFrames;
                    }
                }
                if (monster.Marks.Steps > 0)
                {
                    monster.Marks.Steps--;
                    _monsters[index] = monster;
                    if (ApplyHit(index, _cardsByCell[monster.Marks.Slime - 1], false, 2, true))
                    {
                        index--;
                        continue;
                    }
                    monster = _monsters[index];
                }
                bool push = TraitRules.Enter(this, next, time, ref monster.Marks, _sprouts, out bool hold);
                if (hold)
                {
                    Stun(ref monster, frame, GameSpec.LogicFramesPerSecond);
                }
                _monsters[index] = monster;
                OccupancyVersion++;
                Fold(MoveEvent, frame, (ulong)monster.Id, (ulong)next);
                FieldCard trap = _cardsByCell[next];
                if (trap.RechargeFrames > 0 && IsTrapReady(next))
                {
                    ulong reduction = (ulong)TraitRules.Repair(this, next) * GameSpec.LogicFramesPerSecond;
                    ulong duration = Math.Max((ulong)GameSpec.LogicFramesPerSecond, trap.RechargeFrames - reduction);
                    _trapReadyUnits[next] = TrapClock + duration * TrapUnitsPerFrame;
                    TrapVersion++;
                    index = TriggerTrap(index, trap, frame);
                }
                // 트랩 연쇄 처치로 목록의 인덱스가 바뀌어도 원래 밟은 생존자만 밀어낸다.
                if (push && index >= 0 && _monsters[index].Id == monster.Id)
                {
                    monster = _monsters[index];
                    _cellCounts[next]--;
                    _cellCounts[monster.PreviousCell]++;
                    monster.Cell = monster.PreviousCell;
                    _monsters[index] = monster;
                    Fold(MoveEvent, frame, (ulong)monster.Id, (ulong)monster.Cell);
                }
            }
        }

        /// <summary><paramref name="frame"/>에 <paramref name="moving"/>번째 적이 밟은 <paramref name="trap"/>의
        /// 모든 대상을 먼저 정한 뒤 피해와 다음 걸음 시각을 반영한다.</summary>
        private int TriggerTrap(int moving, FieldCard trap, ulong frame)
        {
            TrapRules.Select(Defense.Width, moving, trap.Effect, _monsters, _trapTargets);
            for (int hit = 0; hit < _trapTargets.Count; hit++)
            {
                int index = _trapTargets[hit];
                if (ApplyHit(index, trap, hit > 0))
                {
                    moving = TrapRules.Removed(_trapTargets, hit, moving);
                    continue;
                }
                Monster target = _monsters[index];
                switch (trap.Effect)
                {
                    case TrapEffect.Stun:
                    case TrapEffect.Mud:
                        Stun(ref target, frame, trap.StunFrames);
                        break;
                    case TrapEffect.Ice:
                        Slow(ref target, trap.EffectValue);
                        break;
                    case TrapEffect.Water:
                        target.WetUntil = Math.Max(target.WetUntil, frame + (ulong)trap.EffectValue * GameSpec.LogicFramesPerSecond);
                        break;
                }
                _monsters[index] = target;
            }
            return moving;
        }

        /// <summary><paramref name="frame"/>에 <paramref name="summonCount"/>마리를 소환 순번대로 입구에 보낸다.</summary>
        private void SpawnScouts(ulong frame, int summonCount)
        {
            for (int spawned = 0; spawned < summonCount; spawned++)
            {
                _monsters.Add(new Monster(TotalSpawned + 1, frame, Defense.Entrance, frame + _stepFrames, _scoutHealth));
                TotalSpawned++;
                _cellCounts[Defense.Entrance]++;
                OccupancyVersion++;
                Fold(SpawnEvent, frame, (ulong)TotalSpawned, (ulong)Defense.Entrance);
            }
        }

        /// <summary><paramref name="card"/>의 <paramref name="effect"/>에 따른 <paramref name="damage"/> 증감량을 구한다.
        /// 한 칸에는 한 효과만 적용한다. 소수부를 모아 피해가 1인 경우에도 효과율을 유지한다.</summary>
        private long PivotDamage(FieldCard card, CardPivotEffect effect, long damage)
        {
            if (!_pivotActive || card.Pivot.Effect != effect)
            {
                return 0;
            }
            long scaled = damage * card.Pivot.Percent + _pivotDamageRemainders[card.Cell];
            _pivotDamageRemainders[card.Cell] = (int)(scaled % 100);
            return scaled / 100;
        }

        /// <summary><paramref name="frame"/>에 공격 주기가 찬 카드가 각각 공격 범위 안의 정찰병 한 마리를 공격한다.</summary>
        private void FireShots(ulong frame)
        {
            long time = (long)frame + 1;
            bool secondElapsed = time % GameSpec.LogicFramesPerSecond == 0;
            foreach (FieldCard shooter in _shooters)
            {
                ref TraitState state = ref _skills[shooter.Cell];
                if (secondElapsed)
                {
                    if (shooter.Trait == UnitTrait.Rain)
                    {
                        TraitRules.Support(this, shooter.Cell, shooter.Trait, time);
                    }
                    if (shooter.Trait == UnitTrait.Chill)
                    {
                        Chill(shooter.Cell);
                    }
                }
                // 활성 틱 누계가 이 카드의 속도 보너스 한 틱을 채운 순간에만 사격을 당긴다.
                int rate = shooter.Pivot.Rate(CardPivotEffect.AttackSpeed);
                bool faster = _pivotActive && _pivotTicks * rate % 100 < rate;
                bool carryToNextShot = faster && state.NextShot == time;
                if (faster && state.NextShot > time)
                {
                    state.NextShot--;
                }
                if (time < state.NextShot)
                {
                    continue;
                }
                int interval = (int)shooter.ShotInterval;
                if ((time - state.NextShot) % interval != 0)
                {
                    continue;
                }
                // 원래 발사하는 틱과 추가 틱이 겹치면 다음 사격에 한 틱을 넘긴다.
                state.NextShot = time + interval;
                if (carryToNextShot && interval > 1)
                {
                    state.NextShot--;
                }
                int target = FindTarget(shooter);
                if (target < 0)
                {
                    TraitRules.Miss(shooter.Trait, ref state);
                    continue;
                }
                Monster primary = _monsters[target];
                TraitShot shot = TraitRules.Hit(shooter.Trait, ref state, shooter.Cell, primary.Id, primary.Cell,
                    ref primary.Marks, _sprouts, time, interval, shooter.Attack);
                if (shooter.Trait == UnitTrait.Frost)
                {
                    Slow(ref primary, 2);
                }
                _monsters[target] = primary;
                ApplyHit(target, shooter, false, shot.Damage);
                int width = Defense.Width;
                for (int i = 0; shot.HasExtra && i < _monsters.Count; i++)
                {
                    Monster other = _monsters[i];
                    bool inRange = shooter.Area.Contains(other.Cell % width - shooter.Cell % width, other.Cell / width - shooter.Cell / width);
                    if (other.Id != primary.Id && shot.Includes(width, shooter.Cell, primary.Cell, other.Cell, inRange)
                        && ApplyHit(i, shooter, true))
                    {
                        i--;
                    }
                }
            }
            // 이번 틱에 발사할 아군의 다음 공격 시각까지 확정한 후에만 가속한다.
            if (secondElapsed)
            {
                foreach (FieldCard shooter in _shooters)
                {
                    if (shooter.Trait == UnitTrait.Haste)
                    {
                        TraitRules.Support(this, shooter.Cell, UnitTrait.Haste, time);
                    }
                }
            }
        }

        /// <summary><paramref name="target"/>에 <paramref name="frame"/>부터 <paramref name="duration"/>틱 정지를 겹치지 않게 적용한다.</summary>
        private static void Stun(ref Monster target, ulong frame, ulong duration)
        {
            ulong end = frame + duration;
            if (end > target.StunUntil)
            {
                target.NextStepFrame += end - Math.Max(frame, target.StunUntil);
                target.StunUntil = end;
            }
        }

        /// <summary><paramref name="target"/>의 다음 <paramref name="steps"/>걸음을 늦춘다.</summary>
        private void Slow(ref Monster target, int steps)
        {
            if (target.SlowSteps == 0)
            {
                target.NextStepFrame += _stepFrames;
            }
            if (target.SlowSteps < steps)
            {
                target.SlowSteps = steps;
                CombatVersion++;
            }
        }

        /// <summary><paramref name="cell"/>에 둘 이상 인접한 정찰병을 함께 둔화한다.</summary>
        private void Chill(int cell)
        {
            int first = -1;
            for (int i = 0; i < _monsters.Count; i++)
            {
                Monster target = _monsters[i];
                if (!TraitRules.Adjacent(Defense.Width, cell, target.Cell))
                {
                    continue;
                }
                if (first < 0)
                {
                    first = i;
                    continue;
                }
                if (first < i)
                {
                    Monster other = _monsters[first];
                    Slow(ref other, 2);
                    _monsters[first] = other;
                    first = int.MaxValue;
                }
                Slow(ref target, 2);
                _monsters[i] = target;
            }
        }

        /// <summary><paramref name="shooter"/>의 공격 범위에서 출구까지 가장 가깝고 동률이면 먼저 소환된 정찰병의 인덱스를 고른다.</summary>
        private int FindTarget(FieldCard shooter)
        {
            int width = Defense.Width;
            int x = shooter.Cell % width;
            int y = shooter.Cell / width;
            int bestDistance = int.MaxValue;
            int target = -1;
            for (int index = 0; index < _monsters.Count; index++)
            {
                int cell = _monsters[index].Cell;
                if (!shooter.Area.Contains(cell % width - x, cell / width - y))
                {
                    continue;
                }
                int distance = _distances[cell];
                if (distance < 0)
                {
                    distance = int.MaxValue;
                }
                if (target < 0 || distance < bestDistance)
                {
                    bestDistance = distance;
                    target = index;
                }
            }
            return target;
        }

        /// <summary><paramref name="card"/>가 <paramref name="index"/>의 정찰병을 처치했는지 반환한다.
        /// <paramref name="extra"/>이면 첫 연출을 보존한다. <paramref name="damage"/> 생략 시 기본 피해를 쓰며 <paramref name="ongoing"/>은 피벗 증가에서 제외한다.</summary>
        private bool ApplyHit(int index, FieldCard card, bool extra, int damage = -1, bool ongoing = false)
        {
            Monster monster = _monsters[index];
            int direct = damage < 0 ? card.Attack : damage;
            if (!ongoing)
            {
                direct = (int)Math.Min(int.MaxValue, direct + PivotDamage(card, CardPivotEffect.AttackPower, direct));
            }
            int health = monster.Health - TrapRules.Damage(direct, CurrentFrame < monster.WetUntil);
            bool defeated = health <= 0;
            CombatHit hit = new CombatHit(CurrentFrame, monster, health, card.RechargeFrames > 0);
            if (_pendingHits != null)
            {
                _pendingHits.Enqueue((card.Cell, hit, extra));
            }
            if (!extra)
            {
                _lastHits[card.Cell] = hit;
            }
            CombatVersion++;
            Fold(HitEvent, CurrentFrame, ((ulong)card.Cell << 32) | (uint)monster.Id, (ulong)(long)health);
            if (defeated)
            {
                TraitRules.Killed(this, monster.Cell);
                _monsters.RemoveAt(index);
                _cellCounts[monster.Cell]--;
                OccupancyVersion++;
            }
            else
            {
                monster.Health = health;
                _monsters[index] = monster;
            }
            return defeated;
        }

        /// <summary><paramref name="kind"/> 사건이 <paramref name="frame"/>에 일어난 대상 <paramref name="subject"/>와 값 <paramref name="value"/>를
        /// 발생 순서대로 검증값에 접는다. 순서나 시점이 하나라도 다르면 최종 값이 달라진다.</summary>
        private void Fold(ulong kind, ulong frame, ulong subject, ulong value)
        {
            unchecked
            {
                _checksum = (_checksum ^ kind) * ChecksumPrime;
                _checksum = (_checksum ^ frame) * ChecksumPrime;
                _checksum = (_checksum ^ subject) * ChecksumPrime;
                _checksum = (_checksum ^ value) * ChecksumPrime;
            }
        }
    }

    /// <summary>로비와 배틀에서 같은 4방향 거리표와 동률 우선순위로 방어선의 다음 칸을 선택한다.</summary>
    internal static class DefenseGridPath
    {
        /// <summary><paramref name="width"/>열, <paramref name="count"/>칸에서 <paramref name="cell"/>의 <paramref name="direction"/> 이웃을 찾는다.</summary>
        private static int Neighbor(int width, int count, int cell, int direction)
        {
            switch (direction)
            {
                case 0: return cell % width < width - 1 ? cell + 1 : -1;
                case 1: return cell >= width ? cell - width : -1;
                case 2: return cell < count - width ? cell + width : -1;
                default: return cell % width > 0 ? cell - 1 : -1;
            }
        }

        /// <summary><paramref name="width"/>열 중 오른쪽 <paramref name="exitColumns"/>열(구버전은 <paramref name="exit"/> 한 칸)에서 <paramref name="queue"/>로 역탐색해 <paramref name="distances"/>를 채운다.
        /// <paramref name="blocksCell"/>의 캐릭터와 배치 미리보기 칸 <paramref name="extraBlocked"/>를 우회한다.</summary>
        internal static void FillDistances(int width, int exit, int[] distances, int[] queue, Predicate<int> blocksCell, int extraBlocked, int exitColumns)
        {
            Array.Fill(distances, -1);
            int tail = 0;
            if (exitColumns == 0)
            {
                distances[exit] = 0;
                queue[tail++] = exit;
            }
            else
            {
                for (int end = width; end <= distances.Length; end += width)
                {
                    for (int goal = end - exitColumns; goal < end; goal++)
                    {
                        distances[goal] = 0;
                        queue[tail++] = goal;
                    }
                }
            }
            for (int head = 0; head < tail; head++)
            {
                int cell = queue[head];
                for (int direction = 0; direction < 4; direction++)
                {
                    int next = Neighbor(width, distances.Length, cell, direction);
                    if (next >= 0 && distances[next] < 0 && next != extraBlocked && !blocksCell(next))
                    {
                        distances[next] = distances[cell] + 1;
                        queue[tail++] = next;
                    }
                }
            }
        }

        /// <summary><paramref name="width"/>열의 <paramref name="distances"/>에서 <paramref name="cell"/>보다 출구에 한 칸 가까운 이웃을 고른다.</summary>
        internal static int Next(int width, int[] distances, int cell)
        {
            for (int direction = 0; direction < 4; direction++)
            {
                int next = Neighbor(width, distances.Length, cell, direction);
                if (next >= 0 && distances[cell] > 0 && distances[next] == distances[cell] - 1)
                {
                    return next;
                }
            }
            return -1;
        }

        /// <summary><paramref name="width"/>열 전장에서 <paramref name="cell"/>은 <paramref name="distances"/>를 따르고, 고립되면 <paramref name="exit"/> 열부터 접근한다.</summary>
        internal static int StepTowardExit(int width, int exit, int[] distances, int cell)
        {
            if (distances[cell] >= 0)
            {
                return Next(width, distances, cell);
            }
            int columnOffset = exit % width - cell % width;
            if (columnOffset != 0)
            {
                return cell + Math.Sign(columnOffset);
            }
            return cell < exit ? cell + width : cell - width;
        }
    }
}
