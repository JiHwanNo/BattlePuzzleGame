namespace PuzzleGame.Server;

/// <summary>탈퇴를 확정한 계정만 정리한다. 외부 서비스 장애로 남은 작업은 다음 주기나 재시작 후 다시 시도한다.</summary>
internal sealed class AccountRemoval(GameSessions sessions, IHostEnvironment environment, IProviderLogin providers,
    S3ReplayStore replays, ILogger<AccountRemoval> log) : BackgroundService
{
    /// <summary><paramref name="stoppingToken"/>이 취소될 때까지 대기 중인 계정을 순서대로 정리한다.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (SessionAccount account in sessions.PendingRemoval())
            {
                try
                {
                    if (!GameSessions.IsGuestUid(account.Uid))
                    {
                        throw new InvalidDataException();
                    }
                    string root = Path.Combine(environment.ContentRootPath, "App_Data");
                    string folder = LocalProfileStore.DirectoryFor(root, account.Uid);
                    if (Directory.Exists(folder))
                    {
                        Directory.Delete(folder, true);
                    }
                    SessionAccount remaining = account with { Apple = null, Google = null };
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
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }
}
