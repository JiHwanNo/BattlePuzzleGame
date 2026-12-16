using System;

namespace Puzzle.Core
{
    /// <summary>로비로 돌아왔을 때 받는 퍼즐 처치 골드와 방치 골드를 정수만으로 계산한다.
    /// 기기와 서버가 같은 입력에서 같은 금액과 이월값을 얻으며, 보유 한도 적용과 저장은 호출한 쪽이 맡는다.</summary>
    internal readonly struct ReturnReward
    {
        /// <summary>퍼즐 골드 1개에 필요한 완주 논리 틱 수다. 6초에 해당한다.</summary>
        internal const int PuzzleFramesPerGold = GameSpec.LogicFramesPerSecond * 6;
        /// <summary>최고 클리어 단계 하나가 방치 골드 1개를 만드는 비활성 초다.</summary>
        internal const int IdleSecondsPerGold = 60;

        /// <summary>완주한 퍼즐 시간으로 지급할 골드다.</summary>
        internal readonly long PuzzleGold;
        /// <summary>비활성 시간과 최고 클리어 단계로 지급할 골드다.</summary>
        internal readonly long IdleGold;
        /// <summary>골드 1개에 못 미쳐 다음 정산으로 넘기는 퍼즐 틱이다.</summary>
        internal readonly long PendingPuzzleFrames;
        /// <summary>골드 1개에 못 미쳐 다음 정산으로 넘기는 방치 몫이다. 0 이상 <see cref="IdleSecondsPerGold"/> 미만이다.</summary>
        internal readonly int IdleGoldRemainder;

        /// <summary>새로 인정한 비활성 <paramref name="elapsedAwaySeconds"/>초와 <paramref name="highestClearedStage"/>,
        /// 이월된 <paramref name="idleGoldRemainder"/>와 <paramref name="pendingPuzzleFrames"/>로 지급액과 다음 이월값을 구한다.</summary>
        internal ReturnReward(long elapsedAwaySeconds, int highestClearedStage, int idleGoldRemainder, long pendingPuzzleFrames)
        {
            if (elapsedAwaySeconds < 0 || highestClearedStage < 0 || pendingPuzzleFrames < 0 ||
                idleGoldRemainder < 0 || idleGoldRemainder >= IdleSecondsPerGold)
            {
                throw new ArgumentOutOfRangeException(nameof(elapsedAwaySeconds), "복귀 정산 값은 0 이상이어야 하며 방치 이월은 한 골드 미만이어야 합니다.");
            }
            PuzzleGold = pendingPuzzleFrames / PuzzleFramesPerGold;
            PendingPuzzleFrames = pendingPuzzleFrames % PuzzleFramesPerGold;

            // 분 단위 몫과 초 단위 나머지를 따로 곱해 긴 비활성 시간에서도 넘치지 않게 한다.
            long stage = highestClearedStage;
            long minutes = Math.Min(int.MaxValue, elapsedAwaySeconds / IdleSecondsPerGold);
            long fraction = elapsedAwaySeconds % IdleSecondsPerGold * stage + idleGoldRemainder;
            IdleGold = minutes * stage + fraction / IdleSecondsPerGold;
            IdleGoldRemainder = (int)(fraction % IdleSecondsPerGold);
        }
    }
}
