using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>배치 기록에 저장하는 고유 특성 번호다. 기존 번호는 변경하지 않는다.</summary>
    public enum UnitTrait
    {
        None = 0, Focus = 1, Sprout = 2, Burn = 3, Frost = 4, Acorn = 5,
        Bubble = 6, Bolt = 7, Thorns = 8, Honey = 9, Sweep = 10, Haste = 11,
        Claw = 12, Slime = 13, Rain = 14, Repair = 15, Moon = 16, Chill = 17,
        Peck = 18, Push = 19
    }

    /// <summary>사격과 지원에 사용하는 장별 상태다. 도전이 바뀔 때 초기화한다.</summary>
    [Serializable]
    internal struct TraitState
    {
        public long NextShot;
        public long Ready;
        public int LastTarget;
        public int Combo;
        public bool Stored;
        public bool Rain;
    }

    /// <summary>적과 함께 이동하는 효과다. 발동 칸 번호는 미지정을 구분하기 위해 1을 더해 보관한다.</summary>
    [Serializable]
    internal struct TraitMarks
    {
        public int Bubble;
        public int Fire;
        public int Burns;
        public long NextBurn;
        public int Slime;
        public int Steps;
        public bool Moon;

        /// <summary><paramref name="time"/>에 화상 한 번을 소모하고 피해를 준 칸을 반환한다.</summary>
        internal int BurnAt(long time)
        {
            if (Burns <= 0 || time < NextBurn)
            {
                return -1;
            }
            Burns--;
            NextBurn += GameSpec.LogicFramesPerSecond;
            return Fire - 1;
        }
    }

    /// <summary>로비와 대전의 배치 자료에서 특성 판정에 필요한 값만 읽고 변경한다.</summary>
    internal interface ITraitField
    {
        int Columns { get; }
        int Cells { get; }
        /// <summary>이웃 <paramref name="cell"/>의 특성을 조회한다.</summary>
        UnitTrait TraitAt(int cell);
        /// <summary>배치된 <paramref name="cell"/>의 특성 상태를 직접 갱신한다.</summary>
        ref TraitState StateAt(int cell);
    }

    /// <summary>기본 공격 한 번으로 생긴 피해와 주변 공격이다. 주변 공격은 특성을 재발동하지 않는다.</summary>
    internal struct TraitShot
    {
        public int Damage;
        public bool Bubble;
        public bool Thorns;
        public bool Bolt;
        public bool Sweep;

        /// <summary><paramref name="cell"/>의 적이 공격자 <paramref name="from"/> 또는 표적 <paramref name="target"/>에 인접하는지 너비 <paramref name="width"/>로 계산한다.
        /// <paramref name="inRange"/>는 기본 사거리 안인지 나타낸다.</summary>
        internal bool Includes(int width, int from, int target, int cell, bool inRange)
        {
            bool nearby = TraitRules.Adjacent(width, target, cell);
            bool hit = (Bubble && nearby) || (Thorns && TraitRules.Adjacent(width, from, cell)) ||
                (Bolt && nearby) || (Sweep && inRange);
            if (hit)
            {
                Bolt &= !nearby;
                Sweep &= !inRange;
            }
            return hit;
        }

        internal bool HasExtra => Bubble || Thorns || Bolt || Sweep;
    }

    /// <summary>두 전장에서 같은 논리 틱과 셀 순서를 사용하는 특성 규칙이다.</summary>
    internal static class TraitRules
    {
        private const int Second = GameSpec.LogicFramesPerSecond;

        /// <summary>너비 <paramref name="width"/>에서 <paramref name="a"/>와 <paramref name="b"/>가 상하좌우로 닿아 있는지 판정한다.</summary>
        internal static bool Adjacent(int width, int a, int b) =>
            Math.Abs(a % width - b % width) + Math.Abs(a / width - b / width) == 1;

        /// <summary><paramref name="field"/>의 <paramref name="cell"/> 이웃을 <paramref name="side"/>에 따라 셀 번호 순서로 찾는다.</summary>
        private static int Neighbor(ITraitField field, int cell, int side)
        {
            int width = field.Columns;
            switch (side)
            {
                case 0: return cell >= width ? cell - width : -1;
                case 1: return cell % width != 0 ? cell - 1 : -1;
                case 2: return cell % width != width - 1 ? cell + 1 : -1;
                default: return cell + width < field.Cells ? cell + width : -1;
            }
        }

        /// <summary><paramref name="field"/>의 <paramref name="cell"/>에서 적이 쓰러지면 인접한 곰마다 꿀을 한 번만 보관한다.</summary>
        internal static void Killed(ITraitField field, int cell)
        {
            for (int side = 0; side < 4; side++)
            {
                int next = Neighbor(field, cell, side);
                if (next >= 0 && field.TraitAt(next) == UnitTrait.Honey)
                {
                    field.StateAt(next).Stored = true;
                }
            }
        }

        /// <summary><paramref name="field"/>의 <paramref name="cell"/>에 인접한 비버가 있으면 재충전을 1초 단축한다.</summary>
        internal static int Repair(ITraitField field, int cell)
        {
            for (int side = 0; side < 4; side++)
            {
                int next = Neighbor(field, cell, side);
                if (next >= 0 && field.TraitAt(next) == UnitTrait.Repair)
                {
                    return 1;
                }
            }
            return 0;
        }

        /// <summary><paramref name="field"/>에서 <paramref name="time"/>에 <paramref name="cell"/>로 들어온 적의 <paramref name="marks"/>와
        /// 새싹 목록 <paramref name="seeds"/>을 갱신한다. <paramref name="hold"/>는 정지 여부이며 반환값은 밀치기 여부다.</summary>
        internal static bool Enter(ITraitField field, int cell, long time, ref TraitMarks marks, List<int> seeds, out bool hold)
        {
            hold = seeds.Remove(cell);
            bool push = false;
            for (int side = 0; side < 4; side++)
            {
                int next = Neighbor(field, cell, side);
                if (next < 0)
                {
                    continue;
                }
                UnitTrait trait = field.TraitAt(next);
                switch (trait)
                {
                    case UnitTrait.Moon:
                        marks.Moon = true;
                        break;
                    case UnitTrait.Slime:
                        marks.Slime = next + 1;
                        marks.Steps = 3;
                        break;
                    case UnitTrait.Claw:
                    case UnitTrait.Push:
                        ref TraitState state = ref field.StateAt(next);
                        if (time >= state.Ready && (trait == UnitTrait.Push ? !push : !hold))
                        {
                            state.Ready = time + 5 * Second;
                            push |= trait == UnitTrait.Push;
                            hold |= trait == UnitTrait.Claw;
                        }
                        break;
                }
            }
            return push;
        }

        /// <summary><paramref name="field"/>에서 <paramref name="from"/>의 지원 특성 <paramref name="trait"/>을 <paramref name="time"/> 기준으로 한 기에 적용한다.</summary>
        internal static void Support(ITraitField field, int from, UnitTrait trait, long time)
        {
            if (trait != UnitTrait.Haste && trait != UnitTrait.Rain)
            {
                return;
            }
            ref TraitState source = ref field.StateAt(from);
            if (source.Ready > time)
            {
                return;
            }
            for (int side = 0; side < 4; side++)
            {
                int next = Neighbor(field, from, side);
                if (next < 0 || field.TraitAt(next) == UnitTrait.None)
                {
                    continue;
                }
                ref TraitState ally = ref field.StateAt(next);
                if (trait == UnitTrait.Rain)
                {
                    ally.Rain = true;
                }
                else if (ally.NextShot > time)
                {
                    ally.NextShot = Math.Max(time + 1, ally.NextShot - Second / 2);
                }
                else
                {
                    continue;
                }
                source.Ready = time + 5 * Second;
                return;
            }
        }

        /// <summary>표적이 없는 <paramref name="trait"/>의 사격을 건너뛰고 <paramref name="state"/>에 비축 여부를 기록한다.</summary>
        internal static void Miss(UnitTrait trait, ref TraitState state)
        {
            if (trait == UnitTrait.Focus)
            {
                state.LastTarget = 0;
            }
            state.Stored |= trait == UnitTrait.Acorn;
        }

        /// <summary><paramref name="from"/>의 <paramref name="trait"/>과 <paramref name="state"/>로 <paramref name="id"/>번 적을 맞힌다.
        /// <paramref name="cell"/>의 <paramref name="marks"/>와 <paramref name="seeds"/>를 갱신하고 <paramref name="time"/> 기준 <paramref name="interval"/> 주기와 <paramref name="attack"/> 피해를 보정한다.</summary>
        internal static TraitShot Hit(UnitTrait trait, ref TraitState state, int from, int id, int cell,
            ref TraitMarks marks, List<int> seeds, long time, int interval, int attack)
        {
            TraitShot shot = new TraitShot { Bubble = marks.Bubble > 0 && marks.Bubble != from + 1 };
            if (shot.Bubble)
            {
                marks.Bubble = 0;
            }
            long damage = attack;
            if (marks.Moon || state.Rain || state.Stored)
            {
                damage += (marks.Moon ? 4 : 0) + (state.Rain ? 4 : 0) + (state.Stored ? (long)attack : 0);
                marks.Moon = false;
                state.Rain = false;
                state.Stored = false;
            }
            switch (trait)
            {
                case UnitTrait.Focus:
                    if (state.LastTarget == id)
                    {
                        state.NextShot -= interval / 20;
                    }
                    break;
                case UnitTrait.Sprout:
                    if (!seeds.Contains(cell))
                    {
                        seeds.Add(cell);
                    }
                    break;
                case UnitTrait.Burn:
                    if (marks.Burns == 0)
                    {
                        marks.NextBurn = time + Second;
                    }
                    marks.Burns = 2;
                    marks.Fire = from + 1;
                    break;
                case UnitTrait.Bubble:
                    marks.Bubble = from + 1;
                    break;
                case UnitTrait.Bolt:
                    shot.Bolt = true;
                    break;
                case UnitTrait.Thorns:
                    state.Combo = (state.Combo + 1) % 3;
                    shot.Thorns = state.Combo == 0;
                    break;
                case UnitTrait.Sweep:
                    shot.Sweep = true;
                    break;
                case UnitTrait.Peck:
                    if (state.LastTarget != id)
                    {
                        damage += attack;
                    }
                    break;
            }
            state.LastTarget = id;
            shot.Damage = (int)Math.Min(int.MaxValue, damage);
            return shot;
        }
    }
}
