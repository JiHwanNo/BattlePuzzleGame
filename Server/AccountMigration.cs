using System.Text;
using System.Text.Json;
using Npgsql;

namespace PuzzleGame.Server;

/// <summary>중지한 파일 서버의 확정본을 빈 PostgreSQL 저장소에 한 번만 옮긴다.</summary>
internal static class AccountMigration
{
    /// <summary>개인 정보를 출력하지 않고 원본과 대상의 건수를 대조한다.</summary>
    private sealed class Counts
    {
        internal long Accounts;
        internal long Progress;
        internal long History;
        internal long Receipts;
        internal long Pending;
    }

    /// <summary><paramref name="sourceRoot"/>의 계정을 <paramref name="stages"/> 기준으로 검증해 <paramref name="database"/>에 적재한다.
    /// <paramref name="apply"/>가 지정되었을 때만 트랜잭션을 확정한다.</summary>
    internal static async Task RunAsync(string sourceRoot, NpgsqlDataSource database, LobbyStageRules stages, bool apply)
    {
        string root = Path.Combine(Path.GetFullPath(sourceRoot), "App_Data");
        PlayerProfile profile = ReadProfile(sourceRoot);
        Dictionary<string, SessionAccount> guests = ReadGuests(root);
        HashSet<string> folders = ReadFolders(root, profile.Uid, guests);
        if (guests.Count == 0 && folders.Count == 0 && !File.Exists(Path.Combine(root, "progress.json")))
        {
            throw new InvalidDataException("이전할 계정 기록이 없습니다.");
        }
        await using NpgsqlConnection connection = await database.OpenConnectionAsync();
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        await using NpgsqlCommand take = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock($1)", connection, transaction);
        take.Parameters.AddWithValue(DatabaseAccounts.LockId);
        if (await take.ExecuteScalarAsync() is not true)
        {
            throw new InvalidOperationException("이 DB를 사용하는 인증 서버나 계정 이전 작업이 이미 실행 중입니다.");
        }
        await using NpgsqlCommand claim = new NpgsqlCommand("""
            LOCK TABLE puzzle_game.accounts, puzzle_game.progress, puzzle_game.history,
                puzzle_game.receipts, puzzle_game.admin_audit IN SHARE ROW EXCLUSIVE MODE NOWAIT
            """, connection, transaction);
        await claim.ExecuteNonQueryAsync();
        Counts totals = new Counts();
        await CheckAsync(connection, transaction, totals);
        await CopyAsync(connection, transaction, root, new SessionAccount(profile.Uid, null), profile.Nickname, stages, totals);
        foreach ((string uid, SessionAccount guest) in guests)
        {
            if (!folders.Remove(uid) && guest.HasProgressFile && !guest.Deleting)
            {
                throw new InvalidDataException("게스트 진행 폴더 누락");
            }
            await CopyAsync(connection, transaction, LocalProfileStore.DirectoryFor(root, uid), guest,
                LocalProfileStore.NicknameFor(uid), stages, totals);
        }
        foreach (string uid in folders)
        {
            await CopyAsync(connection, transaction, LocalProfileStore.DirectoryFor(root, uid),
                new SessionAccount(uid, null), LocalProfileStore.NicknameFor(uid), stages, totals);
        }
        await CheckAsync(connection, transaction, totals);
        if (apply)
        {
            await transaction.CommitAsync();
        }
        else
        {
            await transaction.RollbackAsync();
        }
        string result = apply ? "이전 완료" : "검증 완료 후 롤백";
        Console.WriteLine($"{result} | 계정 {totals.Accounts}, 진행 {totals.Progress}, 이력 {totals.History}, " +
            $"영수증 {totals.Receipts}, 게시 대기 {totals.Pending}");
    }

    /// <summary><paramref name="sourceRoot"/>의 기본 프로필을 게스트와 구별해 확인한다.</summary>
    private static PlayerProfile ReadProfile(string sourceRoot)
    {
        JsonSerializerOptions options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false
        };
        using FileStream input = File.OpenRead(Path.Combine(sourceRoot, "Data", "player.json"));
        PlayerProfile? profile = JsonSerializer.Deserialize<PlayerProfile>(input, options);
        if (profile == null || !profile.IsValid() || GameSessions.IsGuestUid(profile.Uid))
        {
            throw new InvalidDataException("기본 프로필 오류");
        }
        return profile;
    }

    /// <summary><paramref name="root"/>의 인증 목록을 읽는다. 인증 도입 전 파일에는 초기화 표시와 인증 폴더가 모두 없다.</summary>
    private static Dictionary<string, SessionAccount> ReadGuests(string root)
    {
        string auth = Path.Combine(root, "Auth");
        if (!Directory.Exists(root))
        {
            throw new InvalidDataException("원본 저장 폴더 누락");
        }
        if (!Directory.Exists(auth) && !File.Exists(Path.Combine(root, "auth.initialized")))
        {
            return [];
        }
        using FileStream input = File.OpenRead(Path.Combine(auth, "accounts.json"));
        JsonSerializerOptions options = new JsonSerializerOptions { AllowDuplicateProperties = false };
        Dictionary<string, SessionAccount> guests = JsonSerializer.Deserialize<Dictionary<string, SessionAccount>>(input, options)
            ?? throw new InvalidDataException("인증 목록 누락");
        foreach ((string uid, SessionAccount guest) in guests)
        {
            GameSessions.ValidateAccount(uid, guest);
        }
        return guests;
    }

    /// <summary><paramref name="root"/>의 UID 폴더에서 <paramref name="defaultUid"/> 중복과
    /// <paramref name="guests"/>에 없는 게스트, 잘못된 개발용 UID를 거른다.</summary>
    private static HashSet<string> ReadFolders(string root, string defaultUid, Dictionary<string, SessionAccount> guests)
    {
        HashSet<string> folders = new HashSet<string>(StringComparer.Ordinal);
        string accounts = Path.Combine(root, "Accounts");
        if (!Directory.Exists(accounts))
        {
            return folders;
        }
        foreach (string folder in Directory.EnumerateDirectories(accounts))
        {
            string uid = Encoding.ASCII.GetString(Convert.FromHexString(Path.GetFileName(folder)));
            if (folder != LocalProfileStore.DirectoryFor(root, uid) || !folders.Add(uid) || uid == defaultUid ||
                !File.Exists(Path.Combine(folder, "progress.json")) ||
                (!guests.ContainsKey(uid) && (uid.Length is < 1 or > 64 ||
                    uid.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))))
            {
                throw new InvalidDataException("계정 진행 폴더와 인증 목록 불일치");
            }
        }
        return folders;
    }

    /// <summary><paramref name="directory"/>의 확정본을 <paramref name="stages"/>로 검증하고 <paramref name="session"/>, <paramref name="nickname"/>과 함께
    /// <paramref name="connection"/>의 <paramref name="transaction"/>에 넣고 <paramref name="totals"/>에 합산한다.</summary>
    private static async Task CopyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string directory,
        SessionAccount session, string nickname, LobbyStageRules stages, Counts totals)
    {
        string path = Path.Combine(directory, "progress.json");
        AccountFiles files = new AccountFiles(path, new HistoryArchive(Path.Combine(directory, "History")));
        await files.LoadAsync(null);
        Account? account = files.State;
        if ((account == null && File.Exists(path)) || (account != null && account.Uid != session.Uid))
        {
            throw new InvalidDataException("계정 확정본 오류");
        }
        DatabaseAccounts.Insert(connection, transaction, session with { HasProgressFile = account != null },
            nickname, !GameSessions.IsGuestUid(session.Uid));
        totals.Accounts++;
        if (account == null)
        {
            return;
        }
        // 구형 단일 파일은 저장 당시 전장 크기를 기준으로 카드와 적의 위치를 복원한 뒤 영역별로 분리한다.
        if (files.IsLegacy && !account.Board.TryRestoreLayout(stages))
        {
            throw new InvalidDataException("구형 계정 전장 배치 오류");
        }
        if (account.Records == null || account.Records.Any(string.IsNullOrWhiteSpace) ||
            account.Pack?.TryRestore() == false || account.Board.Cards is not { Count: > 0 })
        {
            throw new InvalidDataException("계정 진행 정보 오류");
        }
        account.Events = await files.ReadHistoryAsync(0, int.MaxValue);
        account.HistoryPages = 0;
        long previous = 0;
        foreach (History entry in account.Events)
        {
            if (entry == null || entry.Revision <= previous || entry.Revision > account.Revision ||
                string.IsNullOrWhiteSpace(entry.Kind) || entry.PaidGold > entry.Gold || entry.FreeDia > ulong.MaxValue - entry.PaidDia)
            {
                throw new InvalidDataException("저장된 행동 이력 오류");
            }
            previous = entry.Revision;
            account.HasCompletedBattle |= entry.Kind == "finish";
        }
        ValidatePending(account, files.PendingReplays);
        await PostgresProgress.ImportAsync(connection, transaction, account, files.PendingReplays,
            ReadReceipts(directory, files.CurrentReceipt, account, totals), files.CopyCardIds());
        totals.Progress++;
        totals.History += account.Events.Count;
        totals.Pending += files.PendingReplays.Length;
    }

    /// <summary><paramref name="pending"/>에 남은 게시마다 <paramref name="account"/>에 원본이 한 건씩 있는지 확인한다.</summary>
    private static void ValidatePending(Account account, ReplayPublication[] pending)
    {
        if (pending.Length == 0)
        {
            return;
        }
        HashSet<string> ids = account.Records.Select(text => GameRules.Parse(text).recordId).ToHashSet(StringComparer.Ordinal);
        foreach (ReplayPublication item in pending)
        {
            if (item == null || !ids.Remove(item.RecordId) || string.IsNullOrWhiteSpace(item.Bucket) ||
                string.IsNullOrWhiteSpace(item.DataVersion) || string.IsNullOrWhiteSpace(item.Nickname))
            {
                throw new InvalidDataException("게시 대기와 경기 원본 불일치");
            }
        }
    }

    /// <summary><paramref name="directory"/>에서 <paramref name="account"/>의 영수증을 하나씩 읽고,
    /// 최신 <paramref name="current"/>까지 중복 없이 셈한 결과를 <paramref name="totals"/>에 더한다.</summary>
    private static IEnumerable<ActionReceipt> ReadReceipts(string directory, ActionReceipt? current, Account account, Counts totals)
    {
        string root = Path.Combine(directory, "Receipts");
        long first = account.Revision;
        long count = 0;
        if (Directory.Exists(root))
        {
            foreach (string path in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!Guid.TryParseExact(name, "N", out Guid id) || name != id.ToString("N") ||
                    path != Path.Combine(root, name[..2], name + ".json"))
                {
                    throw new InvalidDataException("영수증 경로 오류");
                }
                using FileStream input = File.OpenRead(path);
                ActionReceipt receipt = JsonSerializer.Deserialize<ActionReceipt>(input, GameRules.Fields)
                    ?? throw new InvalidDataException("영수증 누락");
                receipt.Validate(account.Uid, id, account.Revision);
                // 다음 저장 중 중단되면 직전 확정본의 영수증이 두 곳에 남을 수 있다.
                if (current != null && current.Id == id && current.Digest == receipt.Digest &&
                    JsonElement.DeepEquals(current.Response, receipt.Response))
                {
                    continue;
                }
                if (current == null || !receipt.Digest.All(char.IsAsciiHexDigitUpper))
                {
                    throw new InvalidDataException("영수증과 확정본 불일치");
                }
                first = Math.Min(first, receipt.Revision);
                count++;
                yield return receipt;
            }
        }
        // DB의 계정별 변경 번호 고유 제약과 함께 영수증 도입 후 중간 누락을 검출한다.
        if (current != null)
        {
            if (!current.Digest.All(char.IsAsciiHexDigitUpper) || count != account.Revision - first)
            {
                throw new InvalidDataException("영수증 누락 또는 형식 오류");
            }
            count++;
            yield return current;
        }
        totals.Receipts += count;
    }

    /// <summary><paramref name="connection"/>의 <paramref name="transaction"/>에서 대상 행 수를
    /// <paramref name="expected"/>와 대조해 기존 데이터나 적재 누락이 있으면 중단한다.</summary>
    private static async Task CheckAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Counts expected)
    {
        await using NpgsqlCommand check = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM puzzle_game.accounts), (SELECT count(*) FROM puzzle_game.progress),
                (SELECT count(*) FROM puzzle_game.history), (SELECT count(*) FROM puzzle_game.receipts),
                (SELECT coalesce(sum(jsonb_array_length(pending)), 0) FROM puzzle_game.progress),
                EXISTS (SELECT FROM puzzle_game.admin_audit)
            """, connection, transaction);
        await using NpgsqlDataReader rows = await check.ExecuteReaderAsync();
        if (!await rows.ReadAsync() || rows.GetInt64(0) != expected.Accounts || rows.GetInt64(1) != expected.Progress ||
            rows.GetInt64(2) != expected.History || rows.GetInt64(3) != expected.Receipts ||
            rows.GetInt64(4) != expected.Pending || rows.GetBoolean(5))
        {
            throw new InvalidDataException("이전 대상이 비어 있지 않거나 이전 건수가 일치하지 않습니다.");
        }
    }
}
