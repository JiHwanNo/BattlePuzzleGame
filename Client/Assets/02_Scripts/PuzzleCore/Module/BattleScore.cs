using System;

namespace Puzzle.Core
{
    /// <summary>90초 대전의 퍼즐 점수에서 자기 전장에 살아남은 정찰병의 감점을 빼 최종 점수와 승패를 정한다.</summary>
    public readonly struct BattleScore
    {
        /// <summary>감점 전 퍼즐 점수다.</summary>
        public readonly int PuzzleScore;
        /// <summary>종료 시 자기 전장에 살아 있던 정찰병 수다.</summary>
        public readonly int Survivors;
        /// <summary>생존 수에 마리당 감점을 곱한 값이며 퍼즐 점수보다 클 수 있다.</summary>
        public readonly int Penalty;
        /// <summary>퍼즐 점수에서 감점을 뺀 값이며 0 아래로 내려가지 않는다.</summary>
        public readonly int FinalScore;

        /// <summary><paramref name="puzzleScore"/>에서 <paramref name="survivors"/>마리마다 <paramref name="penaltyPerSurvivor"/>점을 빼고 0점을 하한으로 둔다.</summary>
        public BattleScore(int puzzleScore, int survivors, int penaltyPerSurvivor)
        {
            if (puzzleScore < 0 || survivors < 0 || penaltyPerSurvivor < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(puzzleScore), "퍼즐 점수, 생존 수와 마리당 감점은 0 이상이어야 합니다.");
            }
            PuzzleScore = puzzleScore;
            Survivors = survivors;
            // 두 int의 곱은 long 중간값에서 계산해 넘침 없이 포화시킨다.
            long penalty = (long)survivors * penaltyPerSurvivor;
            Penalty = (int)Math.Min(penalty, int.MaxValue);
            long finalScore = puzzleScore - penalty;
            FinalScore = finalScore > 0 ? (int)finalScore : 0;
        }

        /// <summary><paramref name="opponent"/>와 최종 점수, 적은 생존 수, 높은 퍼즐 점수 순으로 겨뤄 이기면 양수, 지면 음수, 모두 같으면 0을 반환한다.</summary>
        public int CompareTo(BattleScore opponent)
        {
            if (FinalScore != opponent.FinalScore)
            {
                return FinalScore.CompareTo(opponent.FinalScore);
            }
            if (Survivors != opponent.Survivors)
            {
                return opponent.Survivors.CompareTo(Survivors);
            }
            return PuzzleScore.CompareTo(opponent.PuzzleScore);
        }
    }
}
