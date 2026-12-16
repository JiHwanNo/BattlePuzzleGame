using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>게임 데이터에서 읽은 정찰병 수치와 방어 판정 코드의 버전이다. 클라이언트와 서버가 같은 데이터에서 같은 값을 쓴다.
    /// 소환 공식·처리 순서·표적 규칙처럼 코드의 판정 방식을 바꾸면 버전을 올려 지난 기록의 판정을 보존한다.</summary>
    internal sealed class BattleDefenseRules
    {
        /// <summary>현재 방어 판정 코드의 버전이다. 기록에 함께 저장한다.</summary>
        internal const int CurrentVersion = 1;
        /// <summary>신규 소환을 멈추는 첫 논리 틱이다. 종료 5초 전부터는 남은 정찰병만 싸운다.</summary>
        internal const int StopFrame = (GameSpec.BattleDurationSeconds - 5) * GameSpec.LogicFramesPerSecond;

        /// <summary>정찰병이 한 칸 이동하는 논리 틱 수다.</summary>
        internal int ScoutStepFrames { get; }
        /// <summary>새로 소환한 정찰병의 체력이다.</summary>
        internal int ScoutHealth { get; }

        /// <summary>게임 데이터의 <paramref name="scoutStepFrames"/>틱 이동 간격과 <paramref name="scoutHealth"/> 체력을 검증해 보관한다.</summary>
        internal BattleDefenseRules(int scoutStepFrames, int scoutHealth)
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

        /// <summary><paramref name="record"/>가 현재 판정 버전과 이 규칙의 정찰병 수치로 진행한 경기인지 확인한다.</summary>
        internal bool Matches(ReplayData record) =>
            record.defenseRuleVersion == CurrentVersion && record.ScoutStepFrames == ScoutStepFrames && record.ScoutHealth == ScoutHealth;
    }

    /// <summary>상대 매칭으로 정찰병을 소환하고 시작 배치의 경로, 트랩과 카드별 기본 공격으로 전투를 진행한다.
    /// 정수 논리 틱만 사용하므로 같은 배치와 같은 매칭 집계에서는 기기와 서버가 같은 결과를 낸다.</summary>
    internal sealed class BattleSummonField
    {
        internal const int StopFrame = BattleDefenseRules.StopFrame;
        private const ulong ChecksumSeed = 14695981039346656037UL;
        private const ulong ChecksumPrime = 1099511628211UL;
        private const ulong SpawnEvent = 1;
        private const ulong MoveEvent = 2;
        private const ulong HitEvent = 3;

        /// <summary>정찰병의 소환 순번, 직전 걸음과 위치, 다음 이동 시각과 남은 체력을 보관한다.</summary>
        internal struct Monster
        {
            public readonly int Id;
            public readonly ulong SpawnFrame;
            public int Cell;
            public int PreviousCell;
            public ulong EnteredFrame;
            public ulong NextStepFrame;
            public int Health;

            /// <summary><paramref name="id"/>번째 정찰병이 <paramref name="spawnFrame"/>에 나타난 <paramref name="cell"/>과 다음 걸음 <paramref name="nextStepFrame"/>,
            /// 남은 체력 <paramref name="health"/>를 기록한다.</summary>
            public Monster(int id, ulong spawnFrame, int cell, ulong nextStepFrame, int health)
            {
                Id = id;
                SpawnFrame = spawnFrame;
                Cell = cell;
                PreviousCell = cell;
                EnteredFrame = spawnFrame;
                NextStepFrame = nextStepFrame;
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
            public readonly AttackArea Area;
            public readonly ulong ShotInterval;
            public readonly ulong RechargeFrames;
            public readonly ulong StunFrames;

            /// <summary><paramref name="card"/>의 배치 능력치와 공격 범위 <paramref name="area"/>, <paramref name="shotInterval"/> 공격 주기를 논리 틱 단위로 고정한다.</summary>
            public FieldCard(BattleDefenseSnapshot.PlacedCard card, AttackArea area, int shotInterval)
            {
                Cell = card.Cell;
                Attack = card.Attack;
                Area = area;
                ShotInterval = (ulong)shotInterval;
                RechargeFrames = (ulong)card.RechargeSeconds * GameSpec.LogicFramesPerSecond;
                StunFrames = (ulong)card.StunSeconds * GameSpec.LogicFramesPerSecond;
            }
        }

        private readonly List<Monster> _monsters = new List<Monster>();
        private readonly ulong _stepFrames;
        private readonly int _scoutHealth;
        private readonly int[] _nextCells;
        private readonly int[] _distances;
        private readonly int[] _cellCounts;
        private readonly FieldCard[] _cardsByCell;
        private readonly List<FieldCard> _shooters = new List<FieldCard>();
        private readonly ulong[] _trapReadyFrames;
        private readonly CombatHit[] _lastHits;
        private ulong _processedFrameCount;
        private ulong _checksum = ChecksumSeed;
        internal BattleDefenseSnapshot Defense { get; }
        internal IReadOnlyList<Monster> Monsters => _monsters;
        internal ulong StepFrames => _stepFrames;
        internal int ScoutHealth => _scoutHealth;
        internal IReadOnlyList<int> CellCounts => _cellCounts;
        /// <summary>시작 배치의 각 칸에서 정찰병이 다음 걸음에 도착할 칸이다.</summary>
        internal IReadOnlyList<int> NextCells => _nextCells;
        internal int OccupancyVersion { get; private set; }
        internal int TotalSpawned { get; private set; }
        internal int DefeatedCount => TotalSpawned - _monsters.Count;
        /// <summary>현재 전장에 살아 있는 정찰병 수이며 종료 시 감점 대상이다.</summary>
        internal int SurvivorCount => _monsters.Count;
        internal int CombatVersion { get; private set; }
        internal ulong CurrentFrame => _processedFrameCount > 0 ? _processedFrameCount - 1 : 0;
        internal IReadOnlyList<CombatHit> LastHits => _lastHits;

        /// <summary><paramref name="cell"/>에 설치된 트랩의 재충전이 현재 논리 틱에 끝났는지 확인한다.</summary>
        internal bool IsTrapReady(int cell) => CurrentFrame >= _trapReadyFrames[cell];

        /// <summary><paramref name="cell"/>의 트랩이 다시 준비되기까지 남은 논리 초를 올림한다.</summary>
        internal int RechargeSecondsLeft(int cell)
        {
            if (IsTrapReady(cell))
            {
                return 0;
            }
            const ulong frames = GameSpec.LogicFramesPerSecond;
            return (int)((_trapReadyFrames[cell] - CurrentFrame + frames - 1) / frames);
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
            _nextCells = BuildRoute(defense, out _distances);
            _cellCounts = new int[_nextCells.Length];
            _cardsByCell = new FieldCard[_nextCells.Length];
            _trapReadyFrames = new ulong[_nextCells.Length];
            _lastHits = new CombatHit[_nextCells.Length];
            foreach (BattleDefenseSnapshot.PlacedCard card in defense.Cards)
            {
                _cardsByCell[card.Cell] = new FieldCard(card, defense.GetAttackArea(card), defense.GetAttackIntervalFrames(card));
                if (card.RemainingRechargeSeconds > 0)
                {
                    // 0번 틱이 첫 경과 틱이므로 처음 1초의 재충전은 49번 틱에 끝난다.
                    _trapReadyFrames[card.Cell] = (ulong)card.RemainingRechargeSeconds * GameSpec.LogicFramesPerSecond - 1;
                }
            }
            // 같은 틱에 여러 카드가 발사할 때 배치 기록의 나열 순서와 관계없이 셀 번호 순으로 처리한다.
            foreach (FieldCard card in _cardsByCell)
            {
                if (card.ShotInterval > 0)
                {
                    _shooters.Add(card);
                }
            }
        }

        /// <summary><paramref name="defense"/>의 고정 배치에서 이동할 다음 칸을 구하고 <paramref name="distances"/>에 출구까지 남은 걸음 수를 저장한다.</summary>
        private static int[] BuildRoute(BattleDefenseSnapshot defense, out int[] distances)
        {
            int cellCount = defense.Width * defense.Height;
            bool[] blocked = new bool[cellCount];
            foreach (BattleDefenseSnapshot.PlacedCard card in defense.Cards)
            {
                // 저장된 트랩은 재충전 주기가 있고 캐릭터는 해당 값이 0이다.
                blocked[card.Cell] = card.RechargeSeconds == 0;
            }
            distances = new int[cellCount];
            int[] nextCells = new int[cellCount];
            // 거리표를 완성한 뒤 탐색 큐를 각 칸의 다음 걸음을 저장하는 표로 재사용한다.
            DefenseGridPath.FillDistances(defense.Width, defense.Exit, distances, nextCells, cell => blocked[cell], -1);
            for (int cell = 0; cell < cellCount; cell++)
            {
                int next = DefenseGridPath.StepTowardExit(defense.Width, defense.Exit, distances, cell);
                if (next < 0 || blocked[next])
                {
                    next = cell;
                }
                else if (next == defense.Exit)
                {
                    next = defense.Entrance;
                }
                nextCells[cell] = next;
            }
            return nextCells;
        }

        /// <summary><paramref name="frame"/>에 이동·트랩, <paramref name="summonCount"/>마리의 신규 소환, 원거리 사격을 차례로 처리한다.
        /// 퍼즐을 모르고 소환 수만 받으므로 실시간 경기와 방어 리플레이가 같은 판정을 쓴다.</summary>
        internal void Advance(ulong frame, int summonCount)
        {
            if (frame >= GameSpec.BattleFrameCount || frame < _processedFrameCount)
            {
                return;
            }
            _processedFrameCount = frame + 1;
            MoveMonsters(frame);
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
                if (frame < monster.NextStepFrame)
                {
                    continue;
                }
                int next = _nextCells[monster.Cell];
                ulong nextStep = frame + _stepFrames;
                monster.NextStepFrame = nextStep;
                if (next == monster.Cell)
                {
                    _monsters[index] = monster;
                    continue;
                }
                _cellCounts[monster.Cell]--;
                _cellCounts[next]++;
                monster.PreviousCell = monster.Cell;
                monster.Cell = next;
                monster.EnteredFrame = frame;
                _monsters[index] = monster;
                OccupancyVersion++;
                Fold(MoveEvent, frame, (ulong)monster.Id, (ulong)next);
                FieldCard trap = _cardsByCell[next];
                if (trap.RechargeFrames > 0 && frame >= _trapReadyFrames[next])
                {
                    _trapReadyFrames[next] = frame + trap.RechargeFrames;
                    nextStep += trap.StunFrames;
                    if (ApplyHit(index, trap, nextStep))
                    {
                        index--;
                    }
                }
            }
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

        /// <summary><paramref name="frame"/>에 공격 주기가 찬 카드가 각각 공격 범위 안의 정찰병 한 마리를 공격한다.</summary>
        private void FireShots(ulong frame)
        {
            foreach (FieldCard shooter in _shooters)
            {
                if ((frame + 1) % shooter.ShotInterval != 0)
                {
                    continue;
                }
                int target = FindTarget(shooter);
                if (target >= 0)
                {
                    ApplyHit(target, shooter, _monsters[target].NextStepFrame);
                }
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

        /// <summary><paramref name="card"/>가 <paramref name="index"/>의 정찰병에 피해를 주고 생존하면 <paramref name="nextStep"/>을 적용하며 처치 여부를 반환한다.</summary>
        private bool ApplyHit(int index, FieldCard card, ulong nextStep)
        {
            Monster monster = _monsters[index];
            int health = monster.Health - card.Attack;
            bool defeated = health <= 0;
            _lastHits[card.Cell] = new CombatHit(CurrentFrame, monster, health, card.RechargeFrames > 0);
            CombatVersion++;
            Fold(HitEvent, CurrentFrame, ((ulong)card.Cell << 32) | (uint)monster.Id, (ulong)(long)health);
            if (defeated)
            {
                _monsters.RemoveAt(index);
                _cellCounts[monster.Cell]--;
                OccupancyVersion++;
            }
            else
            {
                monster.NextStepFrame = nextStep;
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

        /// <summary><paramref name="width"/>열 전장의 <paramref name="exit"/>에서 <paramref name="queue"/>로 역탐색해 <paramref name="distances"/>를 채운다.
        /// <paramref name="blocksCell"/>의 캐릭터와 배치 미리보기 칸 <paramref name="extraBlocked"/>를 우회한다.</summary>
        internal static void FillDistances(int width, int exit, int[] distances, int[] queue, Predicate<int> blocksCell, int extraBlocked)
        {
            Array.Fill(distances, -1);
            distances[exit] = 0;
            queue[0] = exit;
            int tail = 1;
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
