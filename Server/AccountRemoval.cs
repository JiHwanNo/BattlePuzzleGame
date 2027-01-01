namespace PuzzleGame.Server;

/// <summary>탈퇴를 확정한 계정만 정리한다. 외부 서비스 장애로 남은 작업은 다음 주기나 재시작 후 다시 시도한다.</summary>
internal sealed class AccountRemoval(GameSessions sessions, ProgressStorage storage, IProviderLogin providers,
    S3ReplayStore replays, ILogger<AccountRemoval> log) : BackgroundService
{
    /// <summary><paramref name="stoppingToken"/>이 취소될 때까지 대기 중인 계정을 순서대로 정리한다.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await CleanPendingAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }

    /// <summary>현재 대기 목록을 한 번 처리한다. <paramref name="stoppingToken"/>으로 외부 호출을 취소한다.</summary>
    internal async Task CleanPendingAsync(CancellationToken stoppingToken)
    {
        foreach (SessionAccount account in sessions.PendingRemoval())
        {
            try
            {
                if (!GameSessions.IsGuestUid(account.Uid))
                {
                    throw new InvalidDataException();
                }
                await storage.RemoveAsync(account.Uid);
                SessionAccount remaining = account with { Google = null };
                if (account.AppleGrant != null)
                {
                    try
                    {
                        await providers.RevokeAppleAsync(account.AppleGrant, stoppingToken);
                        remaining = remaining with { AppleGrant = null };
                    }
                    catch (InvalidDataException)
                    {
                        log.LogWarning("Apple 연결 해제 키를 복원할 수 없어 게임 계정 삭제를 먼저 완료합니다.");
                        remaining = remaining with { AppleGrant = null };
                    }
                    catch (InvalidOperationException)
                    {
                        log.LogWarning("Apple 연결 해제 재시도 예정");
                    }
                }
                // 철회 요청이 실패한 동안에는 같은 Apple 계정으로 다른 UID에 연결할 수 없다.
                if (remaining.AppleGrant == null)
                {
                    remaining = remaining with { Apple = null };
                }
                sessions.SaveRemoval(remaining);
                if (remaining.Buckets is { Length: > 0 })
                {
                    sessions.SaveRemoval(await replays.RemoveAsync(remaining, stoppingToken));
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("탈퇴 데이터 정리 재시도 예정 {Type}", error.GetType().Name);
            }
        }
    }
}
