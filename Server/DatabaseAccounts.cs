using Npgsql;
using NpgsqlTypes;

namespace PuzzleGame.Server;

/// <summary>파일과 PostgreSQL 계정에서 지원하는 고유 조회 키다.</summary>
internal enum AccountKey
{
    Uid,
    Refresh,
    Google,
    Apple
}

/// <summary>한 데이터베이스에 인증 서버 한 개만 허용한다. 인증 행 변경에는 풀에서 별도의 연결을 빌린다.</summary>
internal sealed class DatabaseAccounts : IDisposable
{
    private readonly NpgsqlDataSource _database;
    private readonly NpgsqlConnection _owner;
    private readonly object _probeGate = new object();
    private Task _probe = Task.CompletedTask;
    private volatile bool _unavailable;
    private readonly IHostApplicationLifetime _lifetime;
    internal const long LockId = 734197362041;

    /// <summary><paramref name="database"/>의 전용 세션을 얻는다. 연결 상실 시 <paramref name="lifetime"/>을 종료한다.</summary>
    internal DatabaseAccounts(NpgsqlDataSource database, IHostApplicationLifetime lifetime)
    {
        _lifetime = lifetime;
        _database = database;
        _owner = database.OpenConnection();
        try
        {
            using NpgsqlCommand take = new NpgsqlCommand("SELECT pg_try_advisory_lock($1)", _owner);
            take.Parameters.AddWithValue(LockId);
            if (take.ExecuteScalar() is not true)
            {
                throw new InvalidOperationException("이 DB를 사용하는 인증 서버나 계정 이전 작업이 이미 실행 중입니다.");
            }
            _owner.StateChange += MonitorConnection;
        }
        catch
        {
            _owner.Dispose();
            throw;
        }
    }

    /// <summary>전용 연결 <paramref name="sender"/>의 상태 <paramref name="change"/>가 끊김이면 인증 사본 사용을 중단한다.</summary>
    private void MonitorConnection(object? sender, System.Data.StateChangeEventArgs change)
    {
        if (change.CurrentState is System.Data.ConnectionState.Closed or System.Data.ConnectionState.Broken)
        {
            _unavailable = true;
            _lifetime.StopApplication();
        }
    }

    /// <summary>동시에 들어온 요청은 진행 중인 소유권 확인만 공유한다. 완료된 성공 결과는 재사용하지 않는다.</summary>
    internal Task VerifyOwnerAsync()
    {
        lock (_probeGate)
        {
            if (_unavailable)
            {
                throw new NpgsqlException("인증 DB 소유권 확인 중단");
            }
            if (_probe.IsCompleted)
            {
                _probe = ProbeAsync();
            }
            return _probe;
        }
    }

    /// <summary>인증 변경 트랜잭션과 독립된 전용 연결이 끊기면 더 이상 접근을 허용하지 않는다.</summary>
    private async Task ProbeAsync()
    {
        try
        {
            using NpgsqlCommand ping = new NpgsqlCommand("SELECT 1", _owner);
            await ping.ExecuteScalarAsync();
        }
        catch (Exception error) when (error is NpgsqlException or InvalidOperationException or TimeoutException)
        {
            _unavailable = true;
            _lifetime.StopApplication();
            throw new NpgsqlException("인증 DB 전용 연결을 확인할 수 없습니다.", error);
        }
    }

    /// <summary>계정 행을 기다린 후에도 소유권이 있을 때만 <paramref name="transaction"/>을 승인한다.</summary>
    private void Confirm(NpgsqlTransaction transaction)
    {
        VerifyOwnerAsync().GetAwaiter().GetResult();
        try
        {
            transaction.Commit();
        }
        catch
        {
            // 응답 유실로 승인 여부가 불확실하면 기존 토큰을 더 이상 사용하지 않는다.
            _unavailable = true;
            _lifetime.StopApplication();
            throw;
        }
    }

    private const string ReadAccount = """
        SELECT uid, refresh_hash, google_subject, apple_subject, apple_grant, deleting, buckets, has_progress
        FROM puzzle_game.accounts WHERE NOT is_dev AND
        """;

    /// <summary><paramref name="reader"/>의 현재 인증 행을 검증해 반환한다.</summary>
    private static SessionAccount Read(NpgsqlDataReader reader)
    {
        string uid = reader.GetString(0);
        SessionAccount account = new SessionAccount(uid, reader[1] as string, reader[2] as string,
            reader[3] as string, reader[4] as string, reader.GetBoolean(5), reader.GetFieldValue<string[]>(6), reader.GetBoolean(7));
        GameSessions.ValidateAccount(uid, account);
        return account;
    }

    /// <summary>고유 인덱스 <paramref name="key"/>에서 <paramref name="value"/>와 일치하는 한 계정만 읽는다.</summary>
    internal SessionAccount? Find(AccountKey key, string value)
    {
        string condition = key switch
        {
            AccountKey.Uid => " uid=$1",
            AccountKey.Refresh => " refresh_hash=$1",
            AccountKey.Google => " google_subject=$1",
            AccountKey.Apple => " apple_subject=$1",
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        using NpgsqlCommand command = _database.CreateCommand(ReadAccount + condition);
        command.Parameters.AddWithValue(value);
        using NpgsqlDataReader reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    /// <summary>기동 시 계정과 진행을 대조하고 재시도할 탈퇴 대기 행만 메모리에 올린다.</summary>
    internal Dictionary<string, SessionAccount> LoadPending()
    {
        // 이전 서버의 전용 연결이 승인 직전에 끊긴 경우, 별도 연결에서 승인 중이던 쓰기가 끝난 뒤 목록을 읽는다.
        using (NpgsqlTransaction handover = _owner.BeginTransaction())
        {
            using NpgsqlCommand wait = new NpgsqlCommand("LOCK TABLE puzzle_game.accounts IN SHARE MODE", _owner, handover);
            wait.ExecuteNonQuery();
            handover.Commit();
        }
        using NpgsqlCommand check = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM puzzle_game.accounts a FULL JOIN puzzle_game.progress p USING (uid)
                WHERE a.uid IS NULL OR (NOT a.deleting AND a.has_progress <> (p.uid IS NOT NULL)))
            """, _owner);
        if (check.ExecuteScalar() is true)
        {
            throw new InvalidDataException("계정 및 진행 정보가 일치하지 않습니다. 인증 정보 이전 또는 백업 복원이 필요합니다.");
        }
        using NpgsqlCommand command = new NpgsqlCommand(ReadAccount + " deleting", _owner);
        using NpgsqlDataReader reader = command.ExecuteReader();
        Dictionary<string, SessionAccount> result = new Dictionary<string, SessionAccount>();
        while (reader.Read())
        {
            SessionAccount account = Read(reader);
            result.Add(account.Uid, account);
        }
        return result;
    }

    /// <summary><paramref name="command"/>에 <paramref name="account"/>의 갱신 자격과 연결, 정리 상태를 바인딩한다.</summary>
    private static void Bind(NpgsqlCommand command, SessionAccount account)
    {
        command.Parameters.AddWithValue(account.Uid);
        command.Parameters.AddWithValue(NpgsqlDbType.Text, (object?)account.RefreshHash ?? DBNull.Value);
        command.Parameters.AddWithValue(NpgsqlDbType.Text, (object?)account.Google ?? DBNull.Value);
        command.Parameters.AddWithValue(NpgsqlDbType.Text, (object?)account.Apple ?? DBNull.Value);
        command.Parameters.AddWithValue(NpgsqlDbType.Text, (object?)account.AppleGrant ?? DBNull.Value);
        command.Parameters.AddWithValue(account.Deleting);
        command.Parameters.AddWithValue(NpgsqlDbType.Array | NpgsqlDbType.Text, account.Buckets ?? []);
    }

    /// <summary><paramref name="connection"/>의 <paramref name="transaction"/>에서 <paramref name="account"/>를
    /// 표시 이름 <paramref name="nickname"/>과 개발 모드 여부 <paramref name="isDev"/>로 최초 등록한다.</summary>
    internal static void Insert(NpgsqlConnection connection, NpgsqlTransaction transaction, SessionAccount account,
        string nickname, bool isDev)
    {
        using NpgsqlCommand command = new NpgsqlCommand("""
            INSERT INTO puzzle_game.accounts
              (uid, refresh_hash, google_subject, apple_subject, apple_grant, deleting, buckets, nickname, is_dev, has_progress)
            VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)
            """, connection, transaction);
        Bind(command, account);
        command.Parameters.AddWithValue(nickname);
        command.Parameters.AddWithValue(isDev);
        command.Parameters.AddWithValue(account.HasProgressFile);
        command.ExecuteNonQuery();
    }

    /// <summary><paramref name="connection"/>의 현재 <paramref name="transaction"/>에서 <paramref name="account"/>의 인증 정보를 수정한다.</summary>
    private static void Update(NpgsqlConnection connection, NpgsqlTransaction transaction, SessionAccount account)
    {
        using NpgsqlCommand update = new NpgsqlCommand("""
            UPDATE puzzle_game.accounts SET refresh_hash=$2, google_subject=$3, apple_subject=$4, apple_grant=$5,
                deleting=$6, buckets=$7, version=nextval('puzzle_game.account_versions')
            WHERE uid=$1 AND NOT is_dev
            """, connection, transaction);
        Bind(update, account);
        if (update.ExecuteNonQuery() != 1)
        {
            throw new InvalidDataException("인증 계정이 없습니다.");
        }
    }

    /// <summary><paramref name="account"/>의 등록 <paramref name="create"/> 또는 변경과 <paramref name="previous"/>의 만료를 함께 반영한다.
    /// 정리가 끝난 계정은 <paramref name="remove"/>로 제거한다.</summary>
    internal void Commit(SessionAccount account, bool create, SessionAccount? previous, bool remove)
    {
        using NpgsqlConnection connection = _database.OpenConnection();
        using NpgsqlTransaction transaction = connection.BeginTransaction();
        if (previous != null && previous.Uid != account.Uid)
        {
            Update(connection, transaction, previous);
        }
        if (remove)
        {
            using NpgsqlCommand delete = new NpgsqlCommand(
                "DELETE FROM puzzle_game.accounts WHERE uid=$1 AND deleting AND NOT is_dev", connection, transaction);
            delete.Parameters.AddWithValue(account.Uid);
            if (delete.ExecuteNonQuery() != 1)
            {
                throw new InvalidDataException("정리 대상이 없습니다.");
            }
        }
        else if (create)
        {
            Insert(connection, transaction, account, LocalProfileStore.NicknameFor(account.Uid), false);
        }
        else
        {
            Update(connection, transaction, account);
        }
        Confirm(transaction);
    }

    /// <summary><paramref name="request"/>가 조회한 버전의 계정만 <paramref name="actor"/> 권한으로 처리한다.
    /// <paramref name="remaining"/>에 외부 정리 작업이 남으면 접근 자격만 우선 폐기한다.</summary>
    internal int DeleteByAdmin(AdminDelete request, string actor, SessionAccount? remaining)
    {
        using NpgsqlConnection connection = _database.OpenConnection();
        using NpgsqlTransaction transaction = connection.BeginTransaction();
        int status = AdminAccounts.Verify(connection, transaction, request, remaining == null);
        if (status != 200)
        {
            return status;
        }
        bool pending = remaining != null && (remaining.AppleGrant != null || remaining.Buckets is { Length: > 0 });
        if (pending)
        {
            Update(connection, transaction, remaining!);
        }
        using NpgsqlCommand delete = new NpgsqlCommand(pending
            ? "DELETE FROM puzzle_game.progress WHERE uid=$1"
            : "DELETE FROM puzzle_game.accounts WHERE uid=$1", connection, transaction);
        delete.Parameters.AddWithValue(request.Uid);
        delete.ExecuteNonQuery();
        AdminAccounts.Audit(connection, transaction, request, actor);
        Confirm(transaction);
        return 202;
    }

    /// <summary>전용 연결을 풀에 돌려주기 전에 인증 서버 잠금을 해제한다.</summary>
    public void Dispose()
    {
        _owner.StateChange -= MonitorConnection;
        try
        {
            if (_owner.State == System.Data.ConnectionState.Open)
            {
                using NpgsqlCommand release = new NpgsqlCommand("SELECT pg_advisory_unlock($1)", _owner);
                release.Parameters.AddWithValue(LockId);
                release.ExecuteNonQuery();
            }
        }
        finally
        {
            _owner.Dispose();
        }
    }
}
