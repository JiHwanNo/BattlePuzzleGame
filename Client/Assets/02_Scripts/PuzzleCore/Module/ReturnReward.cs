using System;

namespace Puzzle.Core
{
    /// <summary>로비로 돌아왔을 때 받는 퍼즐 처치 골드와 방치형 보상을 정수만으로 계산한다.
    /// 기기와 서버가 같은 입력에서 같은 금액과 이월값을 얻으며, 보유 한도 적용과 저장은 호출한 쪽이 맡는다.</summary>
    internal readonly struct ReturnReward
    {
        /// <summary>구형 저장에 남은 완주 틱을 변환하는 비율이다. 새 판은 완주 시점에 골드로 저장한다.</summary>
        internal const int PuzzleFramesPerGold = GameSpec.LogicFramesPerSecond * 6;
        /// <summary>다음 정산으로 넘기는 방치 초의 상한이다. 웨이브 하나로 인정하는 시간은 이보다 짧다.</summary>
        internal const int IdleSecondsPerUnit = 3600;

        /// <summary>구형 저장의 미정산 퍼즐 시간으로 지급할 골드다.</summary>
        internal readonly long PuzzleGold;
        /// <summary>비활성 시간으로 구한 방치형 웨이브 수다. 한 단계도 클리어하지 않았으면 0이다.</summary>
        internal readonly long IdleUnits;
        /// <summary>골드 1개에 못 미쳐 다음 정산으로 넘기는 퍼즐 틱이다.</summary>
        internal readonly long PendingPuzzleFrames;
        /// <summary>다음 정산으로 넘기는 방치형 보상 몫이다. 0 이상 <see cref="IdleSecondsPerUnit"/> 미만이다.</summary>
        internal readonly int IdleRemainder;

        /// <summary>새로 인정한 비활성 <paramref name="elapsedAwaySeconds"/>초와 <paramref name="highestClearedStage"/>,
        /// 이월된 <paramref name="idleRemainder"/>와 <paramref name="pendingPuzzleFrames"/>, 웨이브 하나로 인정하는 <paramref name="idleWaveSeconds"/>초로 지급액과 다음 이월값을 구한다.</summary>
        internal ReturnReward(long elapsedAwaySeconds, int highestClearedStage, int idleRemainder, long pendingPuzzleFrames, int idleWaveSeconds)
        {
            if (elapsedAwaySeconds < 0 || highestClearedStage < 0 || pendingPuzzleFrames < 0 ||
                idleRemainder < 0 || idleRemainder >= IdleSecondsPerUnit || idleWaveSeconds < 1 || idleWaveSeconds > IdleSecondsPerUnit)
            {
                throw new ArgumentOutOfRangeException(nameof(elapsedAwaySeconds), "복귀 정산 값은 0 이상이어야 하며 방치 이월은 한 단위 미만이어야 합니다.");
            }
            PuzzleGold = pendingPuzzleFrames / PuzzleFramesPerGold;
            PendingPuzzleFrames = pendingPuzzleFrames % PuzzleFramesPerGold;

            // 첫 클리어 전에는 쌓지 않고, 그 뒤에는 이월한 초를 합쳐 웨이브 하나에 걸리는 시간 단위로 끊는다.
            long seconds = highestClearedStage == 0 ? idleRemainder : Math.Min(elapsedAwaySeconds, long.MaxValue - idleRemainder) + idleRemainder;
            IdleUnits = seconds / idleWaveSeconds;
            IdleRemainder = (int)(seconds % idleWaveSeconds);
        }
    }
}
