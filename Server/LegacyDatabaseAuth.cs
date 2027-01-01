using System.Text.Json;
using Npgsql;

namespace PuzzleGame.Server;

/// <summary>진행만 PostgreSQL에 저장하던 001 버전에서 인증 파일을 가져온다. 기존 진행과 이력은 수정하지 않는다.</summary>
internal static class LegacyDatabaseAuth
{
    /// <summary><paramref name="sourceRoot"/>의 DB 전용 인증 파일과 <paramref name="database"/>의 진행을 대조한다.
    /// <paramref name="apply"/>일 때만 인증 행과 외래 키 검증을 확정한다.</summary>
    internal static async Task RunAsync(string sourceRoot, NpgsqlDataSource database, bool apply)
    {
        string file = Path.Combine(sourceRoot, "App_Data", "Postgres", "Auth", "accounts.json");
        Dictionary<string, SessionAccount> guests = JsonSerializer.Deserialize<Dictionary<string, SessionAccount>>(
            await File.ReadAllBytesAsync(file), new JsonSerializerOptions { AllowDuplicateProperties = false })
            ?? throw new InvalidDataException();
        PlayerProfile profile = JsonSerializer.Deserialize<PlayerProfile>(
            await File.ReadAllBytesAsync(Path.Combine(sourceRoot, "Data", "player.json")), JsonSerializerOptions.Web)
            ?? throw new InvalidDataException();
        if (!profile.IsValid())
        {
            throw new InvalidDataException();
        }
        await using NpgsqlConnection connection = await database.OpenConnectionAsync();
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        await using NpgsqlCommand check = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock($1)", connection, transaction);
        check.Parameters.AddWithValue(DatabaseAccounts.LockId);
        if (await check.ExecuteScalarAsync() is not true)
        {
            throw new InvalidOperationException();
        }
        await using NpgsqlCommand claim = new NpgsqlCommand("""
            LOCK TABLE puzzle_game.accounts, puzzle_game.progress IN SHARE ROW EXCLUSIVE MODE NOWAIT;
            SELECT EXISTS(SELECT FROM puzzle_game.accounts) OR EXISTS(SELECT FROM puzzle_game.admin_audit)
            """, connection, transaction);
        if (await claim.ExecuteScalarAsync() is not false)
        {
            throw new InvalidDataException();
        }
        HashSet<string> rows = new HashSet<string>();
        await using NpgsqlCommand read = new NpgsqlCommand("SELECT uid FROM puzzle_game.progress", connection, transaction);
        await using (NpgsqlDataReader reader = await read.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                string uid = reader.GetString(0);
                if (!guests.ContainsKey(uid) && !PlayerProfile.IsValidDevUid(uid))
                {
                    throw new InvalidDataException("인증 목록에 없는 UID가 개발 계정 형식과 일치하지 않습니다.");
                }
                rows.Add(uid);
            }
        }
        foreach ((string uid, SessionAccount account) in guests)
        {
            GameSessions.ValidateAccount(uid, account);
            bool hasProgress = rows.Remove(uid);
            if (account.HasProgressFile && !account.Deleting && !hasProgress)
            {
                throw new InvalidDataException();
            }
            DatabaseAccounts.Insert(connection, transaction, account with { HasProgressFile = hasProgress },
                LocalProfileStore.NicknameFor(uid), false);
        }
        foreach (string uid in rows)
        {
            DatabaseAccounts.Insert(connection, transaction, new SessionAccount(uid, null, HasProgressFile: true),
                uid == profile.Uid ? profile.Nickname : LocalProfileStore.NicknameFor(uid), true);
        }
        await using NpgsqlCommand validate = new NpgsqlCommand(
            "ALTER TABLE puzzle_game.progress VALIDATE CONSTRAINT progress_owner", connection, transaction);
        await validate.ExecuteNonQueryAsync();
        if (apply)
        {
            await transaction.CommitAsync();
        }
        else
        {
            await transaction.RollbackAsync();
        }
        Console.WriteLine($"인증 계정 {guests.Count}, 개발 계정 {rows.Count}, 적용 {apply}");
    }
}
