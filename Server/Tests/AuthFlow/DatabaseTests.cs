using Npgsql;

namespace PuzzleGame.Server.Tests;

/// <summary>일회용 PostgreSQL에서 다른 UID의 DB 대기와 세션 교체를 확인한다.</summary>
internal static class DatabaseTests
{
    /// <summary><paramref name="services"/>의 임시 서버 환경과 테스트 제공자를 사용한다. 명시한 일회용 DB에만 쓴다.</summary>
    internal static async Task RunAsync(IServiceProvider services)
    {
        string? connection = Environment.GetEnvironmentVariable("PUZZLE_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection))
        {
            return;
        }
        ConfigurationManager configuration = new ConfigurationManager();
        configuration["ProgressStore"] = "Postgres";
        configuration["ConnectionStrings:Progress"] = connection;
        using ProgressStorage storage = new ProgressStorage(configuration, services.GetRequiredService<IHostEnvironment>());
        using GameSessions sessions = ActivatorUtilities.CreateInstance<GameSessions>(services, storage);
        LoginSession first = sessions.Guest();
        LoginSession other = sessions.Guest();
        await VerifyIndependentAccounts(storage.Database!, sessions, first, other);
        await VerifyLinkAsync(sessions, other);
        Console.WriteLine("DB 계정 잠금 분리·세션 교체·연동 경합 검사 통과");
    }

    /// <summary><paramref name="database"/>에서 <paramref name="first"/>의 행을 잠근 채
    /// <paramref name="sessions"/>가 <paramref name="other"/>의 게임 요청을 승인하는지 확인한다.</summary>
    private static async Task VerifyIndependentAccounts(NpgsqlDataSource database, GameSessions sessions,
        LoginSession first, LoginSession other)
    {
        await using NpgsqlConnection connection = await database.OpenConnectionAsync();
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        await using NpgsqlCommand hold = new NpgsqlCommand(
            "SELECT uid FROM puzzle_game.accounts WHERE uid=$1 FOR UPDATE", connection, transaction);
        hold.Parameters.AddWithValue(first.Uid);
        if (await hold.ExecuteScalarAsync() as string != first.Uid)
        {
            throw new InvalidOperationException("시험 계정 없음");
        }
        Task<IResult> deletion = Task.Run(() => sessions.End(first.AccessToken, true));
        Task<GameSessions.Lease?> same;
        try
        {
            await WaitForBlockAsync(connection, transaction);
            same = sessions.EnterAsync(first.AccessToken).AsTask();
            using GameSessions.Lease? active = await sessions.EnterAsync(other.AccessToken).AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            if (active?.Uid != other.Uid || same.IsCompleted || deletion.IsCompleted)
            {
                throw new InvalidOperationException("다른 계정만 진입해야 합니다.");
            }
            if (sessions.End(other.AccessToken, true) is not IStatusCodeHttpResult { StatusCode: 409 })
            {
                throw new InvalidOperationException("활성 요청 중 탈퇴 허용");
            }
        }
        finally
        {
            await transaction.RollbackAsync();
            await deletion.WaitAsync(TimeSpan.FromSeconds(5));
        }
        using GameSessions.Lease? stale = await same.WaitAsync(TimeSpan.FromSeconds(3));
        if (stale != null || sessions.Refresh(first.RefreshToken) != null ||
            !sessions.PendingRemoval().Any(row => row.Uid == first.Uid))
        {
            throw new InvalidOperationException("탈퇴 중 대기한 자격이 승인됐습니다.");
        }
    }

    /// <summary><paramref name="connection"/>의 <paramref name="transaction"/>이 실제 DB 대기를 일으킨 뒤에만 검사한다.</summary>
    private static async Task WaitForBlockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        await using NpgsqlCommand command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid)))
            """, connection, transaction);
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (await command.ExecuteScalarAsync(timeout.Token) is not true)
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    /// <summary><paramref name="sessions"/>에서 <paramref name="other"/>와 신규 계정 중 하나만 같은 제공자 ID를 연결한다.</summary>
    private static async Task VerifyLinkAsync(GameSessions sessions, LoginSession other)
    {
        LoginSession renewed = sessions.Refresh(other.RefreshToken)!;
        if (sessions.Identify(other.AccessToken) != null)
        {
            throw new InvalidOperationException("이전 접근 토큰이 살아 있습니다.");
        }
        ProviderIdentity identity = new ProviderIdentity(Guid.NewGuid().ToString("N"));
        LoginSession[] pair = [renewed, sessions.Guest()];
        Task<LoginSession?>[] attempts = pair.Select(login => Task.Run(() => Link(sessions, login, identity))).ToArray();
        LoginSession?[] results = await Task.WhenAll(attempts).WaitAsync(TimeSpan.FromSeconds(5));
        LoginSession linked = results.Single(result => result != null)!;
        LoginSession next = sessions.Guest();
        SessionAccount owner = sessions.Identify(next.AccessToken)!;
        LoginSession? recovered = sessions.Complete(owner, "google", identity, false);
        if (recovered?.Uid != linked.Uid || sessions.Identify(linked.AccessToken) != null ||
            sessions.Identify(next.AccessToken) != null || sessions.Refresh(next.RefreshToken) != null)
        {
            throw new InvalidOperationException("복구 전 접근 자격이 폐기되지 않았습니다.");
        }
    }

    /// <summary><paramref name="sessions"/>의 <paramref name="login"/>에 <paramref name="identity"/>를 연결한다.</summary>
    private static LoginSession? Link(GameSessions sessions, LoginSession login, ProviderIdentity identity)
    {
        SessionAccount owner = sessions.Identify(login.AccessToken)!;
        try
        {
            return sessions.Complete(owner, "google", identity, true);
        }
        catch (InvalidOperationException error) when (error.Message == "conflict")
        {
            return null;
        }
    }
}
