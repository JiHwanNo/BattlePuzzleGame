using System;
using System.Globalization;
using UnityEngine;

/// <summary>라이프가 모두 충전될 UTC 시각을 기기에 저장해 오프라인 충전도 반영합니다.</summary>
internal static class PlayerLives
{
    internal const int Capacity = 5;
    private const int RechargeSeconds = 30 * 60;
    private const string FullAtKey = "StageLives.FullAtUtc";

    /// <summary><paramref name="now"/> UTC 초를 기준으로 잔량과 다음 충전까지의 시간을 계산합니다.</summary>
    /// <param name="secondsToNext">가득 찼으면 0, 아니면 다음 충전까지 남은 초입니다.</param>
    internal static int GetRemaining(long now, out int secondsToNext)
    {
        long.TryParse(PlayerPrefs.GetString(FullAtKey, "0"), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out long fullAt);
        long debt = Math.Max(0L, Math.Min((long)Capacity * RechargeSeconds, fullAt - now));
        secondsToNext = 0;
        if (debt == 0)
        {
            return Capacity;
        }
        secondsToNext = (int)((debt - 1) % RechargeSeconds) + 1;
        return Capacity - (int)((debt + RechargeSeconds - 1) / RechargeSeconds);
    }

    /// <summary><paramref name="now"/> UTC 초의 잔량에서 입장 비용을 차감하고 다음 라이프 충전 시각을 보존한다.</summary>
    internal static bool TrySpend(long now)
    {
        int remaining = GetRemaining(now, out int secondsToNext);
        SpendingCosts costs = SpendingCosts.Current;
        if (costs == null || remaining < costs.PuzzleEntryLives)
        {
            return false;
        }
        int missingAfterSpend = Capacity - remaining + costs.PuzzleEntryLives;
        long fullAt = now + (long)missingAfterSpend * RechargeSeconds;
        if (secondsToNext > 0)
        {
            fullAt -= RechargeSeconds - secondsToNext;
        }
        PlayerPrefs.SetString(FullAtKey, fullAt.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
        return true;
    }
}
