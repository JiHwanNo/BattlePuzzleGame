using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>한 UID의 게임 진행을 읽고 판정 결과와 이력, 영수증을 같은 PostgreSQL 트랜잭션으로 확정한다.</summary>
internal sealed class PostgresProgress(NpgsqlDataSource database, string uid, string nickname) : IProgressSession
{
    /// <summary>파일 모드와 같은 장별 카드 번호와 배치 정보를 유지한다. 이력과 게시 대기는 별도로 관리한다.</summary>
    private sealed record Snapshot(string LastRequest, string LastKind, int LastFirst, int LastSecond, bool LastOption,
        long LastSeen, long TickAt, long IdleSince, int LastDefenseSeconds, Grant[] Rewards, ulong PuzzleGold,
        UserData User, InventoryData Inventory, DefenseData Defense);

    private const string SnapshotQuery = """
        SELECT p.revision, a.has_progress, a.deleting, p.state::text, p.pending::text
        FROM puzzle_game.accounts a LEFT JOIN puzzle_game.progress p USING (uid) WHERE a.uid = $1
        """;

    // 큰 JSON을 필드마다 다시 풀지 않도록 한 행에서 필요한 값과 필수 영역의 존재 여부만 추린다.
    private const string SessionQuery = """
        SELECT p.revision, a.has_progress, a.deleting,
               jsonb_typeof(s."Defense"->'Board') = 'object' AND jsonb_typeof(s."Defense"->'States') = 'array'
               AND jsonb_typeof(s."Inventory"->'CardPoints') = 'array'
               AND jsonb_typeof(s."Inventory"->'Cards') = 'array' AND jsonb_typeof(s."Inventory"#>'{Cards,0}') = 'object'
               AND jsonb_typeof(s."User") = 'object' AND jsonb_typeof(s."Rewards") = 'array'
               AND COALESCE((s."User"->>'ExtraLives')::numeric, 0) BETWEEN 0 AND $2 AS valid,
               COALESCE(s."IdleSince", 0), COALESCE(b."HighestClearedStage", 0),
               COALESCE(b."IdleWaveSeconds", 0), COALESCE(b."IdleWaves", 0), COALESCE(b."IdleRemainder", 0)
        FROM puzzle_game.accounts a LEFT JOIN puzzle_game.progress p USING (uid)
        LEFT JOIN LATERAL jsonb_to_record(p.state) AS s(
            "IdleSince" bigint, "Defense" jsonb, "Inventory" jsonb, "User" jsonb, "Rewards" jsonb) ON true
        LEFT JOIN LATERAL jsonb_to_record(s."Defense"->'Board') AS b(
            "HighestClearedStage" int, "IdleWaveSeconds" int, "IdleWaves" int, "IdleRemainder" int) ON true
        WHERE a.uid = $1
        """;

    private readonly Dictionary<LobbyCard, Guid> _ids = new Dictionary<LobbyCard, Guid>();
    private long _revision;
    private bool _registered;
    public bool IsLegacy => false;
    public Account? State { get; private set; }
    public ReplayPublication[] PendingReplays { get; private set; } = [];

    /// <summary>하나의 확정본에서 <paramref name="query"/>에 필요한 계정과 게시 상태를 복원한다.</summary>
    public async Task LoadAsync(string? query)
    {
        bool session = query == "session";
        await using NpgsqlCommand command = database.CreateCommand(session ? SessionQuery : SnapshotQuery);
        command.Parameters.AddWithValue(uid);
        if (session)
        {
            command.Parameters.AddWithValue(NpgsqlDbType.Numeric, (decimal)ulong.MaxValue - PlayerLives.Capacity);
        }
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            if (GameSessions.IsGuestUid(uid))
            {
                throw new InvalidDataException("인증 계정 누락");
            }
            return;
        }
        _registered = true;
        if (reader.GetBoolean(2) || reader.GetBoolean(1) == reader.IsDBNull(0))
        {
            throw new InvalidDataException("계정과 진행 정보 불일치");
        }
        if (reader.IsDBNull(0))
        {
            return;
        }
        _revision = reader.GetInt64(0);
        if (session)
        {
            State = ReadSession(reader);
            return;
        }
        Snapshot saved = JsonSerializer.Deserialize<Snapshot>(reader.GetString(3), DefenseData.Fields)
            ?? throw new InvalidDataException("DB 계정 정보 누락");
        if (saved.Defense?.Board == null || saved.Inventory == null || saved.User == null || saved.Rewards == null ||
            saved.User.ExtraLives > ulong.MaxValue - PlayerLives.Capacity)
        {
            throw new InvalidDataException("DB 저장 영역 오류");
        }
        State = new Account
        {
            Uid = uid, Board = saved.Defense.Board, Revision = _revision,
            LastRequest = saved.LastRequest, LastKind = saved.LastKind, LastFirst = saved.LastFirst,
            LastSecond = saved.LastSecond, LastOption = saved.LastOption, LastSeen = saved.LastSeen,
            TickAt = saved.TickAt, IdleSince = saved.IdleSince, LastDefenseSeconds = saved.LastDefenseSeconds,
            Rewards = saved.Rewards, PuzzleGold = saved.PuzzleGold
        };
        saved.User.Restore(State);
        saved.Inventory.Restore(State, _ids, saved.Defense.States);
        PendingReplays = JsonSerializer.Deserialize<ReplayPublication[]>(reader.GetString(4), GameRules.Fields)
            ?? throw new InvalidDataException("DB 게시 목록 누락");
    }

    /// <summary>정기 조회의 <paramref name="reader"/>에서 공용 방치 보상 계산에 필요한 값만 복원한다.</summary>
    private Account ReadSession(NpgsqlDataReader reader)
    {
        if (reader.IsDBNull(3) || !reader.GetBoolean(3))
        {
            throw new InvalidDataException("DB 저장 영역 오류");
        }
        LobbyDefenseBoard.Progress board = new LobbyDefenseBoard.Progress
        {
            HighestClearedStage = reader.GetInt32(5),
            IdleWaveSeconds = reader.GetInt32(6),
            IdleWaves = reader.GetInt32(7),
            IdleRemainder = reader.GetInt32(8)
        };
        if (board.HighestClearedStage < 0 || board.IdleWaves < 0 ||
            board.IdleRemainder is < 0 or >= ReturnReward.IdleSecondsPerUnit)
        {
            throw new InvalidDataException("DB 방치 보상 정보 오류");
        }
        return new Account { Uid = uid, Revision = _revision, IdleSince = reader.GetInt64(4), Board = board };
    }

    /// <summary>요청 <paramref name="id"/>가 이미 반영되었다면 처음 승인한 응답을 읽는다.</summary>
    public async Task<ActionReceipt?> FindReceiptAsync(Guid id)
    {
        await using NpgsqlCommand command = database.CreateCommand("""
            SELECT revision, digest, response::text FROM puzzle_game.receipts
            WHERE uid = $1 AND request_id = $2 AND revision <= $3
            """);
        command.Parameters.AddWithValue(uid);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(_revision);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync()
            ? new ActionReceipt(id, reader.GetInt64(0), reader.GetString(1), JsonSerializer.Deserialize<JsonElement>(reader.GetString(2)))
            : null;
    }

    /// <summary><paramref name="recordId"/>를 같은 계정에서 두 번 정산하지 않게 한다.</summary>
    public async Task<bool> ContainsRecordAsync(string recordId)
    {
        await using NpgsqlCommand command = database.CreateCommand(
            "SELECT 1 FROM puzzle_game.history WHERE uid = $1 AND record_id = $2");
        command.Parameters.AddWithValue(uid);
        command.Parameters.AddWithValue(recordId);
        return await command.ExecuteScalarAsync() != null;
    }

    /// <summary>조회 중 변경이 생겨도 처음 읽은 번호까지의 이력만 <paramref name="offset"/>부터 <paramref name="limit"/>건 반환한다.</summary>
    public async Task<List<History>> ReadHistoryAsync(int offset, int limit)
    {
        await using NpgsqlCommand command = database.CreateCommand("""
            SELECT entry::text FROM puzzle_game.history WHERE uid = $1 AND revision <= $2
            ORDER BY revision LIMIT $3 OFFSET $4
            """);
        command.Parameters.AddWithValue(uid);
        command.Parameters.AddWithValue(_revision);
        command.Parameters.AddWithValue(limit);
        command.Parameters.AddWithValue(offset);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        List<History> events = [];
        while (await reader.ReadAsync())
        {
            events.Add(JsonSerializer.Deserialize<History>(reader.GetString(0), GameRules.Fields)
                ?? throw new InvalidDataException("DB 이력 오류"));
        }
        return events;
    }

    /// <summary>기존 변경 번호가 일치할 때만 <paramref name="account"/>, <paramref name="pendingReplays"/>와 <paramref name="receipt"/>를 확정한다.</summary>
    public async Task SaveAsync(Account account, ReplayPublication[] pendingReplays, ActionReceipt receipt)
    {
        await using NpgsqlConnection connection = await database.OpenConnectionAsync();
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        if (!_registered && !GameSessions.IsGuestUid(uid))
        {
            DatabaseAccounts.Insert(connection, transaction, new SessionAccount(uid, null), nickname, true);
        }
        await WriteAsync(connection, transaction, account, pendingReplays, [receipt], _ids, _revision);
        await transaction.CommitAsync();
        _revision = account.Revision;
        State = account;
        PendingReplays = pendingReplays;
    }

    /// <summary>이전용 <paramref name="connection"/>과 <paramref name="transaction"/>에서 <paramref name="account"/>와
    /// 게시 목록 <paramref name="pending"/>, 보관 영수증 <paramref name="receipts"/>, 카드 번호 <paramref name="ids"/>를 새 행으로 옮긴다.</summary>
    internal static Task ImportAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Account account,
        ReplayPublication[] pending, IEnumerable<ActionReceipt> receipts, Dictionary<LobbyCard, Guid> ids) =>
        WriteAsync(connection, transaction, account, pending, receipts, ids, 0);

    /// <summary><paramref name="connection"/>의 <paramref name="transaction"/>에 <paramref name="account"/>, <paramref name="pendingReplays"/>,
    /// <paramref name="receipts"/>를 기록한다. <paramref name="ids"/>는 장별 번호, <paramref name="expected"/>는 직전 변경 번호다.</summary>
    private static async Task WriteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Account account,
        ReplayPublication[] pendingReplays, IEnumerable<ActionReceipt> receipts, Dictionary<LobbyCard, Guid> ids, long expected)
    {
        string uid = account.Uid;
        Snapshot snapshot = new Snapshot(account.LastRequest, account.LastKind, account.LastFirst,
            account.LastSecond, account.LastOption, account.LastSeen, account.TickAt, account.IdleSince,
            account.LastDefenseSeconds, account.Rewards, account.PuzzleGold, UserData.Capture(account),
            InventoryData.Capture(account, ids), DefenseData.Capture(account.Board, ids));
        string state = JsonSerializer.Serialize(snapshot, DefenseData.Fields);
        if (expected == 0)
        {
            await using NpgsqlCommand mark = new NpgsqlCommand(
                "UPDATE puzzle_game.accounts SET has_progress = true WHERE uid = $1", connection, transaction);
            mark.Parameters.AddWithValue(uid);
            if (await mark.ExecuteNonQueryAsync() != 1)
            {
                throw new InvalidDataException("게임 계정이 없습니다.");
            }
        }
        // 기존 행을 읽은 뒤 삭제됐다면 새 계정으로 되살리지 않는다.
        await using NpgsqlCommand save = new NpgsqlCommand(expected == 0
            ? "INSERT INTO puzzle_game.progress (uid, revision, state, pending) VALUES ($1, $2, $3, $4)"
            : "UPDATE puzzle_game.progress SET revision = $2, state = $3, pending = $4 WHERE uid = $1 AND revision = $5",
            connection, transaction);
        save.Parameters.AddWithValue(uid);
        save.Parameters.AddWithValue(account.Revision);
        save.Parameters.AddWithValue(NpgsqlDbType.Jsonb, state);
        save.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(pendingReplays, GameRules.Fields));
        if (expected > 0)
        {
            save.Parameters.AddWithValue(expected);
        }
        if (await save.ExecuteNonQueryAsync() != 1)
        {
            throw new ProgressConflictException();
        }
        await using NpgsqlCommand store = new NpgsqlCommand("""
            INSERT INTO puzzle_game.receipts (uid, request_id, revision, digest, response)
            VALUES ($1, $2, $3, $4, $5)
            """, connection, transaction);
        foreach (ActionReceipt receipt in receipts)
        {
            receipt.Validate(uid, receipt.Id, account.Revision);
            store.Parameters.Clear();
            store.Parameters.AddWithValue(uid);
            store.Parameters.AddWithValue(receipt.Id);
            store.Parameters.AddWithValue(receipt.Revision);
            store.Parameters.AddWithValue(receipt.Digest);
            store.Parameters.AddWithValue(NpgsqlDbType.Jsonb, receipt.Response.GetRawText());
            await store.ExecuteNonQueryAsync();
        }

        foreach (History item in account.Events)
        {
            await using NpgsqlCommand history = new NpgsqlCommand("""
                INSERT INTO puzzle_game.history (uid, revision, record_id, entry) VALUES ($1, $2, $3, $4)
                """, connection, transaction);
            history.Parameters.AddWithValue(uid);
            history.Parameters.AddWithValue(item.Revision);
            history.Parameters.AddWithValue(NpgsqlDbType.Text, (object?)item.RecordId ?? DBNull.Value);
            history.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(item, GameRules.Fields));
            await history.ExecuteNonQueryAsync();
        }
    }

    /// <summary>같은 변경 번호에 게시된 <paramref name="publication"/>만 지우고 이후의 대기 목록은 그대로 둔다.</summary>
    public async Task MarkPublishedAsync(ReplayPublication publication)
    {
        ReplayPublication[] remaining = Array.FindAll(PendingReplays, item => item.RecordId != publication.RecordId);
        await using NpgsqlCommand command = database.CreateCommand("""
            UPDATE puzzle_game.progress SET pending = $1 WHERE uid = $2 AND revision = $3 AND pending = $4
            """);
        command.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(remaining, GameRules.Fields));
        command.Parameters.AddWithValue(uid);
        command.Parameters.AddWithValue(_revision);
        command.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(PendingReplays, GameRules.Fields));
        if (await command.ExecuteNonQueryAsync() != 1)
        {
            throw new ProgressConflictException();
        }
        PendingReplays = remaining;
    }
}

/// <summary>판정 중 다른 요청이 먼저 변경 번호를 확정했다.</summary>
internal sealed class ProgressConflictException : Exception;
