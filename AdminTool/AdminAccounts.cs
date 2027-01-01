using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace PuzzleGame.Server;

/// <summary>관리자가 화면에서 본 계정과 진행 버전을 함께 제출한다.</summary>
internal sealed record AdminDelete(string Uid, string ConfirmUid, string Reason, long Version,
    [property: System.Text.Json.Serialization.JsonRequired] long Revision);

/// <summary>운영 화면에 필요한 최소한의 값만 조회한다. 제공자 ID, 갱신 자격과 게임 원본은 반환하지 않는다.</summary>
internal static class AdminAccounts
{
    /// <summary><paramref name="database"/>에서 <paramref name="request"/>의 조건으로 계정을 찾고 <paramref name="sessions"/>의
    /// 요청 상태와 <paramref name="environment"/> 환경을 함께 반환한다.</summary>
    internal static async Task<IResult> ListAsync(NpgsqlDataSource database, HttpRequest request,
        GameSessions sessions, string environment)
    {
        string query = request.Query["query"].ToString().Trim();
        if (query.Length > 100 || query.Any(char.IsControl) ||
            !int.TryParse(request.Query["offset"].FirstOrDefault() ?? "0", out int offset) || offset < 0 ||
            !int.TryParse(request.Query["limit"].FirstOrDefault() ?? "30", out int limit) || limit is < 1 or > 100)
        {
            return Results.BadRequest();
        }
        await using NpgsqlCommand command = database.CreateCommand("""
            WITH matches AS (
              SELECT uid, nickname, is_dev, google_subject IS NOT NULL AS google, apple_subject IS NOT NULL AS apple,
                     deleting, version, created_at
              FROM puzzle_game.accounts
              WHERE strpos(lower(uid), lower($1)) > 0 OR strpos(lower(nickname), lower($1)) > 0
            ), page AS (
              SELECT * FROM matches ORDER BY created_at DESC, uid LIMIT $2 OFFSET $3
            )
            SELECT totals.n, a.uid, a.nickname, a.is_dev, a.google, a.apple, a.deleting, a.version,
                   coalesce(p.revision,0), coalesce(p.gold,0)::text, coalesce(p.free_dia+p.paid_dia,0)::text,
                   coalesce((p.state->>'LastSeen')::bigint,0), coalesce((p.state#>>'{Defense,Board,Stage}')::integer,0)
            FROM (SELECT count(*) AS n FROM matches) totals LEFT JOIN page a ON true
            LEFT JOIN puzzle_game.progress p ON a.uid=p.uid ORDER BY a.created_at DESC, a.uid
            """);
        command.Parameters.AddWithValue(query);
        command.Parameters.AddWithValue(limit);
        command.Parameters.AddWithValue(offset);
        List<object> items = [];
        long total = 0;
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(request.HttpContext.RequestAborted);
        while (await reader.ReadAsync(request.HttpContext.RequestAborted))
        {
            total = reader.GetInt64(0);
            if (reader.IsDBNull(1))
            {
                break;
            }
            string uid = reader.GetString(1);
            bool google = reader.GetBoolean(4);
            bool apple = reader.GetBoolean(5);
            items.Add(new
            {
                uid, nickname = reader.GetString(2), kind = reader.GetBoolean(3) ? "dev" : google || apple ? "linked" : "guest",
                google, apple, deleting = reader.GetBoolean(6), version = reader.GetInt64(7), revision = reader.GetInt64(8),
                gold = reader.GetString(9), dia = reader.GetString(10), lastSeen = reader.GetInt64(11),
                stage = reader.GetInt32(12), active = sessions.IsBusy(uid)
            });
        }
        return Results.Ok(new { items, total, environment });
    }

    /// <summary>최근 관리자 삭제 이력 50건만 <paramref name="database"/>에서 조회한다.</summary>
    internal static async Task<IResult> HistoryAsync(NpgsqlDataSource database)
    {
        await using NpgsqlCommand command = database.CreateCommand("""
            SELECT target, actor, reason, floor(extract(epoch from created_at))::bigint
            FROM puzzle_game.admin_audit ORDER BY id DESC LIMIT 50
            """);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        List<object> items = [];
        while (await reader.ReadAsync())
        {
            items.Add(new { target = reader.GetString(0), actor = reader.GetString(1), reason = reader.GetString(2), createdAt = reader.GetInt64(3) });
        }
        return Results.Ok(new { items });
    }

    /// <summary><paramref name="connection"/>의 <paramref name="transaction"/>에서 <paramref name="request"/>가 가리킨 계정을 잠근다.
    /// <paramref name="development"/>와 계정 종류, 인증 상태, 진행 번호를 대조한다.</summary>
    internal static int Verify(NpgsqlConnection connection, NpgsqlTransaction transaction, AdminDelete request, bool development)
    {
        using NpgsqlCommand command = new NpgsqlCommand("""
            SELECT a.is_dev, a.deleting, a.version, coalesce(p.revision,0)
            FROM puzzle_game.accounts a LEFT JOIN puzzle_game.progress p USING (uid)
            WHERE a.uid=$1 FOR UPDATE OF a
            """, connection, transaction);
        command.Parameters.AddWithValue(request.Uid);
        using NpgsqlDataReader reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return 404;
        }
        return reader.GetBoolean(0) == development && !reader.GetBoolean(1) &&
            reader.GetInt64(2) == request.Version && reader.GetInt64(3) == request.Revision ? 200 : 409;
    }

    /// <summary><paramref name="connection"/>에서 삭제와 같은 <paramref name="transaction"/>에
    /// <paramref name="request"/>의 사유와 관리자 <paramref name="actor"/>를 기록한다.</summary>
    internal static void Audit(NpgsqlConnection connection, NpgsqlTransaction transaction, AdminDelete request, string actor)
    {
        using NpgsqlCommand command = new NpgsqlCommand(
            "INSERT INTO puzzle_game.admin_audit(target, actor, reason) VALUES ($1, $2, $3)", connection, transaction);
        command.Parameters.AddWithValue(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Uid)))[..12]);
        command.Parameters.AddWithValue(actor);
        command.Parameters.AddWithValue(request.Reason.Trim());
        command.ExecuteNonQuery();
    }
}

/// <summary>접속과 계정 정리를 같은 잠금에서 처리한다.</summary>
internal sealed partial class GameSessions
{
    /// <summary>게임 요청 중인 <paramref name="uid"/>는 삭제를 보류한다.</summary>
    internal bool IsBusy(string uid)
    {
        lock (_gate)
        {
            return _active.ContainsKey(uid);
        }
    }

    /// <summary>관리자 <paramref name="actor"/>의 <paramref name="request"/>를 DB에 확정하고
    /// <paramref name="router"/>에서 <paramref name="directory"/>의 처리기를 폐기한다.</summary>
    internal int DeleteByAdmin(AdminDelete request, string actor, AccountRouter router, string directory)
    {
        lock (_gate)
        {
            if (_database == null || _active.ContainsKey(request.Uid))
            {
                return 409;
            }
            _accounts.TryGetValue(request.Uid, out SessionAccount? account);
            if (account?.Deleting == true)
            {
                return 409;
            }
            SessionAccount? remaining = account == null ? null : account with { Deleting = true, RefreshHash = null };
            int status = _database.DeleteByAdmin(request, actor, remaining);
            if (status != 202)
            {
                return status;
            }
            _access.Remove(request.Uid);
            if (remaining != null && (remaining.AppleGrant != null || remaining.Buckets is { Length: > 0 }))
            {
                _accounts[request.Uid] = remaining;
            }
            else
            {
                _accounts.Remove(request.Uid);
            }
            router.Forget(request.Uid, directory);
            return 202;
        }
    }
}
