using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>한 논리 틱에 전장 입구로 들어온 정찰병 수다.</summary>
    [Serializable]
    public struct SummonRecord
    {
        /// <summary>정찰병이 소환된 논리 틱이다.</summary>
        public ulong frame;
        /// <summary>그 틱에 새로 소환된 정찰병 수다.</summary>
        public int count;
    }

    /// <summary>한 전장에 정찰병이 언제 몇 마리 들어왔는지를 틱 순서로 담은 소환 기록이다.
    /// 퍼즐 재생의 결과물이자 방어 재생의 유일한 입력이어서, 방어 리플레이는 퍼즐 없이 이 기록만으로 돈다.</summary>
    [Serializable]
    public sealed class BattleSummonTimeline
    {
        /// <summary>소환이 있었던 틱만 틱 번호 오름차순으로 담는다.</summary>
        public List<SummonRecord> entries = new List<SummonRecord>();

        /// <summary><paramref name="frame"/>에 <paramref name="count"/>마리가 소환됐음을 끝에 덧붙인다. 마지막 항목과 같은 틱이면 그 항목에 더한다.</summary>
        internal void Add(ulong frame, int count)
        {
            int last = entries.Count - 1;
            if (last >= 0 && entries[last].frame == frame)
            {
                entries[last] = new SummonRecord { frame = frame, count = entries[last].count + count };
                return;
            }
            entries.Add(new SummonRecord { frame = frame, count = count });
        }

        /// <summary>틱이 소환 중단 전 범위에서 오름차순이고 수가 양수여서 방어 재생에 쓸 수 있는지 확인한다.</summary>
        internal bool IsValid()
        {
            if (entries == null)
            {
                return false;
            }
            for (int index = 0; index < entries.Count; index++)
            {
                SummonRecord entry = entries[index];
                bool ordered = index == 0 || entry.frame > entries[index - 1].frame;
                if (!ordered || entry.frame >= BattleDefenseRules.StopFrame || entry.count < 1)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary><paramref name="first"/>와 <paramref name="second"/>의 소환 틱과 수가 모두 같은지 확인한다. 없는 기록은 빈 기록과 같다.</summary>
        internal static bool HasSameContent(BattleSummonTimeline first, BattleSummonTimeline second)
        {
            int firstCount = first == null || first.entries == null ? 0 : first.entries.Count;
            int secondCount = second == null || second.entries == null ? 0 : second.entries.Count;
            if (firstCount != secondCount)
            {
                return false;
            }
            for (int index = 0; index < firstCount; index++)
            {
                if (first.entries[index].frame != second.entries[index].frame || first.entries[index].count != second.entries[index].count)
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>퍼즐 보드의 매칭 누적을 틱마다 읽어 그 틱의 소환 수로 바꾸고 소환 기록에 남긴다.
    /// 퍼즐과 방어 사이의 유일한 연결점이며 방어 결과는 퍼즐로 되돌아가지 않는다.</summary>
    internal sealed class BattleSummonCounter
    {
        private readonly ObjectiveManager _attacker;
        private int _counted;

        /// <summary>지금까지 센 소환 기록이다.</summary>
        internal BattleSummonTimeline Timeline { get; } = new BattleSummonTimeline();

        /// <summary><paramref name="attacker"/> 보드의 플레이어·콤보·낙하 연쇄 매칭을 소환 수로 센다.</summary>
        internal BattleSummonCounter(ObjectiveManager attacker)
        {
            if (attacker == null)
            {
                throw new ArgumentNullException(nameof(attacker));
            }
            _attacker = attacker;
        }

        /// <summary>보드가 <paramref name="frame"/>을 마친 뒤 새로 쌓인 매칭 수를 반환하고 기록한다. 소환 중단 틱부터는 세지 않는다.</summary>
        internal int Take(ulong frame)
        {
            if (frame >= BattleDefenseRules.StopFrame)
            {
                return 0;
            }
            long total = (long)_attacker.TotalPlayerMatches + _attacker.TotalComboMatches + _attacker.TotalCascadeMatches;
            int reached = (int)Math.Min(total, int.MaxValue);
            int count = reached - _counted;
            _counted = reached;
            if (count > 0)
            {
                Timeline.Add(frame, count);
            }
            return count;
        }
    }

    /// <summary>방어선 배치와 소환 기록만으로 한 전장을 0번 틱부터 다시 진행하는 방어 리플레이다.
    /// 퍼즐 보드가 필요 없어 서버의 방어 재계산, 복귀 보상과 방어만 보여 주는 화면이 같은 판정을 쓴다.</summary>
    internal sealed class BattleDefenseReplay
    {
        private readonly BattleSummonTimeline _timeline;
        private int _index;

        /// <summary>재생 중인 전장 모델이다. 화면은 이 모델을 읽어 그린다.</summary>
        internal BattleSummonField Field { get; }
        /// <summary>지금까지 진행한 논리 틱 수다.</summary>
        internal ulong Frame { get; private set; }
        /// <summary>경기 길이만큼 진행을 마쳤는지 나타낸다.</summary>
        internal bool IsComplete => Frame >= GameSpec.BattleFrameCount;

        /// <summary><paramref name="defense"/> 배치에 <paramref name="timeline"/>의 소환을 <paramref name="rules"/>의 정찰병 수치로 재생할 준비를 한다.</summary>
        internal BattleDefenseReplay(BattleDefenseSnapshot defense, BattleSummonTimeline timeline, BattleDefenseRules rules)
        {
            if (timeline == null || !timeline.IsValid())
            {
                throw new ArgumentException("소환 기록이 없거나 재생할 수 없는 값입니다.", nameof(timeline));
            }
            _timeline = timeline;
            Field = new BattleSummonField(defense, rules);
        }

        /// <summary>논리 틱 하나를 진행한다. 이 틱에 기록된 소환이 있으면 전장에 넣는다.</summary>
        internal void Advance()
        {
            if (IsComplete)
            {
                return;
            }
            int count = 0;
            if (_index < _timeline.entries.Count && _timeline.entries[_index].frame == Frame)
            {
                count = _timeline.entries[_index].count;
                _index++;
            }
            Field.Advance(Frame, count);
            Frame++;
        }

        /// <summary><paramref name="defense"/>와 <paramref name="timeline"/>을 <paramref name="rules"/>로 끝까지 재생한 전장 결과를 반환한다.</summary>
        internal static BattleDefenseResult Run(BattleDefenseSnapshot defense, BattleSummonTimeline timeline, BattleDefenseRules rules)
        {
            BattleDefenseReplay replay = new BattleDefenseReplay(defense, timeline, rules);
            while (!replay.IsComplete)
            {
                replay.Advance();
            }
            return replay.Field.Result;
        }
    }
}
