using Npgsql;
using NpgsqlTypes;

namespace PuzzleGame.Server;

/// <summary>한 데이터베이스에 인증 서버 한 개만 허용한다. 인증 변경은 GameSessions의 잠금 안에서 직렬화한다.</summary>
internal sealed class DatabaseAccounts : IDisposable
{
    private readonly NpgsqlConnection _owner;
    private readonly IHostApplicationLifetime _lifetime;
    internal const long LockId = 734197362041;

    /// <summary><paramref name="database"/>의 전용 세션을 얻는다. 연결 상실 시 <paramref name="lifetime"/>을 종료한다.</summary>
    internal DatabaseAccounts(NpgsqlDataSource database, IHostApplicationLifetime lifetime)
    {
        _lifetime = lifetime;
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
            _lifetime.StopApplication();
        }
    }

    /// <summary>잠금을 보유한 전용 세션으로 왕복한다. 연결이 사라지면 메모리 자격 사용을 중단한다.</summary>
    internal void VerifyOwner()
    {
        try
        {
            using NpgsqlCommand ping = new NpgsqlCommand("SELECT 1", _owner);
            ping.ExecuteScalar();
        }
        catch (Exception error) when (error is NpgsqlException or InvalidOperationException or TimeoutException)
        {
            _lifetime.StopApplication();
            throw new NpgsqlException("인증 DB 전용 연결을 확인할 수 없습니다.", error);
        }
    }

    /// <summary>진행 정보가 사라진 계정을 초기화하지 않고 누락을 보고한다.</summary>
    internal Dictionary<string, SessionAccount> Load()
    {
        using NpgsqlCommand check = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM puzzle_game.accounts a FULL JOIN puzzle_game.progress p USING (uid)
                WHERE a.uid IS NULL OR (NOT a.deleting AND a.has_progress <> (p.uid IS NOT NULL)))
            """, _owner);
        if (check.ExecuteScalar() is true)
        {
            throw new InvalidDataException("계정 및 진행 정보가 일치하지 않습니다. 인증 정보 이전 또는 백업 복원이 필요합니다.");
        }
        using NpgsqlCommand command = new NpgsqlCommand("""
            SELECT uid, refresh_hash, google_subject, apple_subject, apple_grant, deleting, buckets, has_progress
            FROM puzzle_game.accounts WHERE NOT is_dev
            """, _owner);
        using NpgsqlDataReader reader = command.ExecuteReader();
        Dictionary<string, SessionAccount> result = new Dictionary<string, SessionAccount>();
        while (reader.Read())
        {
            string uid = reader.GetString(0);
            SessionAccount account = new SessionAccount(uid, reader[1] as string, reader[2] as string,
                reader[3] as string, reader[4] as string, reader.GetBoolean(5), reader.GetFieldValue<string[]>(6), reader.GetBoolean(7));
            GameSessions.ValidateAccount(uid, account);
            result.Add(uid, account);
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

    /// <summary>인증 변경이 필요한 <paramref name="account"/>만 현재 <paramref name="transaction"/>에서 수정한다.</summary>
    private void Update(NpgsqlTransaction transaction, SessionAccount account)
    {
        using NpgsqlCommand update = new NpgsqlCommand("""
            UPDATE puzzle_game.accounts SET refresh_hash=$2, google_subject=$3, apple_subject=$4, apple_grant=$5,
                deleting=$6, buckets=$7, version=nextval('puzzle_game.account_versions')
            WHERE uid=$1 AND NOT is_dev
            """, _owner, transaction);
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
        using NpgsqlTransaction transaction = _owner.BeginTransaction();
        if (previous != null && previous.Uid != account.Uid)
        {
            Update(transaction, previous);
        }
        if (remove)
        {
            using NpgsqlCommand delete = new NpgsqlCommand(
                "DELETE FROM puzzle_game.accounts WHERE uid=$1 AND deleting AND NOT is_dev", _owner, transaction);
            delete.Parameters.AddWithValue(account.Uid);
            if (delete.ExecuteNonQuery() != 1)
            {
                throw new InvalidDataException("정리 대상이 없습니다.");
            }
        }
        else if (create)
        {
            Insert(_owner, transaction, account, LocalProfileStore.NicknameFor(account.Uid), false);
        }
        else
        {
            Update(transaction, account);
        }
        transaction.Commit();
    }

    /// <summary><paramref name="request"/>가 조회한 버전의 계정만 <paramref name="actor"/> 권한으로 처리한다.
    /// <paramref name="remaining"/>에 외부 정리 작업이 남으면 접근 자격만 우선 폐기한다.</summary>
    internal int DeleteByAdmin(AdminDelete request, string actor, SessionAccount? remaining)
    {
        using NpgsqlTransaction transaction = _owner.BeginTransaction();
        int status = AdminAccounts.Verify(_owner, transaction, request, remaining == null);
        if (status != 200)
        {
            return status;
        }
        bool pending = remaining != null && (remaining.AppleGrant != null || remaining.Buckets is { Length: > 0 });
        if (pending)
        {
            Update(transaction, remaining!);
        }
        using NpgsqlCommand delete = new NpgsqlCommand(pending
            ? "DELETE FROM puzzle_game.progress WHERE uid=$1"
            : "DELETE FROM puzzle_game.accounts WHERE uid=$1", _owner, transaction);
        delete.Parameters.AddWithValue(request.Uid);
        delete.ExecuteNonQuery();
        AdminAccounts.Audit(_owner, transaction, request, actor);
        transaction.Commit();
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
