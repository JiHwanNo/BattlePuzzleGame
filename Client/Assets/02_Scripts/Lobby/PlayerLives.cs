using System;

/// <summary>서버가 확정한 완충 시각과 초과 보유량으로 라이프 잔량과 다음 회복 시각을 계산한다.</summary>
internal static class PlayerLives
{
    internal const int Capacity = 5;
    internal const int RechargeSeconds = 30 * 60;

    /// <summary>완충 시각 <paramref name="fullAt"/>과 서버 시각 <paramref name="now"/>로 잔량과 <paramref name="secondsToNext"/>를 구한다.
    /// 자연 충전 한도 위에 보상 <paramref name="extraLives"/>가 남아 있으면 충전하지 않는다.</summary>
    internal static int Remaining(long fullAt, long now, int extraLives, out int secondsToNext)
    {
        if (extraLives > 0)
        {
            secondsToNext = 0;
            return Capacity + extraLives;
        }
        long debt = Math.Max(0L, Math.Min((long)Capacity * RechargeSeconds, fullAt - now));
        secondsToNext = debt == 0 ? 0 : (int)((debt - 1) % RechargeSeconds) + 1;
        return Capacity - (int)((debt + RechargeSeconds - 1) / RechargeSeconds);
    }

#if !PUZZLE_SERVER
    /// <summary>기기 시계를 쓰지 않고 서버 동기화 기준으로 <paramref name="secondsToNext"/>와 잔량을 표시한다.</summary>
    internal static int GetRemaining(out int secondsToNext) =>
        Remaining(ServerProgress.FullAt, ServerProgress.Now, ServerProgress.ExtraLives, out secondsToNext);
#endif
}
