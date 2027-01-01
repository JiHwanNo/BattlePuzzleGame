using System.Globalization;
using System.Text.Json;
using Npgsql;

namespace PuzzleGame.Server;

/// <summary>선택 계정의 행동과 승인 결과를 변경 번호로 연결하고 화면에 필요한 기록만 반환한다.</summary>
internal static class AdminHistory
{
    // 각 인덱스에서 한 페이지씩 후보를 뽑은 뒤 같은 번호를 합친다. 이력 또는 영수증만 있는 번호도 보존한다.
    private const string Page = """
        (SELECT revision FROM puzzle_game.history
         WHERE uid=$1 AND revision <= $2
           AND $3::text[] <> ARRAY['receiptOnly']
           AND (cardinality($3)=0 OR entry->>'Kind'=ANY($3))
         ORDER BY revision DESC LIMIT $4)
        UNION
        (SELECT r.revision FROM puzzle_game.receipts r
         WHERE r.uid=$1 AND r.revision <= $2
           AND (cardinality($3)=0 OR ($3=ARRAY['receiptOnly'] AND NOT EXISTS (
             SELECT 1 FROM puzzle_game.history h WHERE h.uid=r.uid AND h.revision=r.revision)))
         ORDER BY r.revision DESC LIMIT $4)
        ORDER BY revision DESC LIMIT $4
        """;

    private const string Lookup = "SELECT revision FROM puzzle_game.receipts WHERE uid=$1 AND request_id=$2";

    private const string Details = """
        SELECT a.version, a.deleting, coalesce(p.revision,0), k.revision, h.entry::text, r.request_id,
               (r.response->'user')::text, r.response->>'actionUtc',
               r.response->>'pendingPuzzleGold', r.response->>'puzzleGold'
        FROM puzzle_game.accounts a
        LEFT JOIN puzzle_game.progress p USING (uid)
        LEFT JOIN keys k ON true
        LEFT JOIN puzzle_game.history h ON h.uid=a.uid AND h.revision=k.revision
        LEFT JOIN puzzle_game.receipts r ON r.uid=a.uid AND r.revision=k.revision
        WHERE a.uid=$1 ORDER BY k.revision DESC
        """;

    /// <summary>영수증에서 승인 시점의 재화와 시각만 읽는다.</summary>
    private sealed record ReceiptUser(ulong? FreeGold, ulong? PaidGold, ulong? FreeDia, ulong? PaidDia, ulong? Lives, long? ServerUtc);

    /// <summary><paramref name="database"/>에서 <paramref name="uid"/>의 기록을 읽는다. <paramref name="id"/>가 있으면 해당 영수증만,
    /// 없으면 <paramref name="request"/>의 필터와 페이지 경계를 적용한다.</summary>
    internal static async Task<IResult> ReadAsync(NpgsqlDataSource database, HttpRequest request, string uid, string? id)
    {
        IQueryCollection query = request.Query;
        string sql = id == null ? Page : Lookup;
        await using NpgsqlCommand command = database.CreateCommand($"WITH keys AS ({sql}) {Details}");
        command.Parameters.AddWithValue(uid);
        int limit = 1;
        if (id != null)
        {
            if (!Guid.TryParseExact(id, "D", out Guid key) && !Guid.TryParseExact(id, "N", out key))
            {
                return Results.BadRequest();
            }
            command.Parameters.AddWithValue(key);
        }
        else
        {
            string[] kinds = query["kind"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (!int.TryParse(query.ContainsKey("limit") ? query["limit"].ToString() : "20", out limit) || limit is < 1 or > 50 ||
                !Boundary(query, "beforeRevision", out long before) || !Boundary(query, "throughRevision", out long upper) ||
                kinds.Length > 32 || kinds.Any(kind => kind.Length > 40 || !kind.All(char.IsAsciiLetterOrDigit)))
            {
                return Results.BadRequest();
            }
            command.Parameters.AddWithValue(query.ContainsKey("beforeRevision") ? Math.Min(upper, before - 1) : upper);
            command.Parameters.AddWithValue(kinds);
            command.Parameters.AddWithValue(limit + 1);
        }

        CancellationToken cancellation = request.HttpContext.RequestAborted;
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellation);
        if (!await reader.ReadAsync(cancellation))
        {
            // 버전을 보낸 화면에는 계정 삭제와 영수증 미보관을 구분해 알린다.
            return query.ContainsKey("version") ? Results.Conflict() : Results.NotFound();
        }
        long version = reader.GetInt64(0);
        long latestRevision = reader.GetInt64(2);
        if (reader.GetBoolean(1) || (query.ContainsKey("version") && query["version"].ToString() != version.ToString()))
        {
            return Results.Conflict();
        }
        List<object> items = [];
        bool hasMore = false;
        try
        {
            do
            {
                if (reader.IsDBNull(3))
                {
                    break;
                }
                if (items.Count == limit)
                {
                    hasMore = true;
                    break;
                }
                items.Add(ReadItem(reader));
            } while (await reader.ReadAsync(cancellation));
        }
        catch (Exception error) when (error is JsonException or OverflowException or FormatException)
        {
            throw new InvalidDataException("저장된 거래 내역을 확인할 수 없습니다.", error);
        }
        if (id != null)
        {
            return items.Count == 0 ? Results.NotFound() : Results.Ok(new { uid, version, latestRevision, item = items[0] });
        }
        return Results.Ok(new { uid, version, latestRevision, items, hasMore });
    }

    /// <summary><paramref name="query"/>에서 <paramref name="name"/> 경계를 읽어 <paramref name="value"/>에 담는다. 생략하면 전체 범위다.</summary>
    private static bool Boundary(IQueryCollection query, string name, out long value)
    {
        value = long.MaxValue;
        return !query.ContainsKey(name) || (long.TryParse(query[name].ToString(), out value) && value > 0);
    }

    /// <summary><paramref name="reader"/>에서 승인 당시의 잔액을 우선하고 이력이 없으면 행동명과 순증감을 비워 둔다.</summary>
    private static object ReadItem(NpgsqlDataReader reader)
    {
        History? history = reader.IsDBNull(4) ? null : JsonSerializer.Deserialize<History>(reader.GetString(4), GameRules.Fields);
        ReceiptUser? user = reader.IsDBNull(6) ? null : JsonSerializer.Deserialize<ReceiptUser>(reader.GetString(6), JsonSerializerOptions.Web);
        ulong? paid = user?.PaidGold ?? history?.PaidGold;
        ulong? free = user?.FreeGold ?? checked(history?.Gold - history?.PaidGold);
        ulong? dia = checked((user?.FreeDia ?? history?.FreeDia) + (user?.PaidDia ?? history?.PaidDia));
        long? utc = reader.IsDBNull(7) ? user?.ServerUtc : long.Parse(reader.GetString(7));
        LeagueReceipt? season = history?.SeasonReward;
        return new
        {
            revision = reader.GetInt64(3), requestId = reader.IsDBNull(5) ? null : reader.GetGuid(5).ToString("D"),
            kind = history?.Kind, utc = history?.Utc ?? utc,
            goldChange = history?.GoldChange.ToString(CultureInfo.InvariantCulture),
            gold = checked(free + paid)?.ToString(), freeGold = free?.ToString(), paidGold = paid?.ToString(),
            dia = dia?.ToString(), lives = (user?.Lives ?? history?.Lives)?.ToString(),
            pendingPuzzleGold = reader.IsDBNull(8) ? null : reader.GetString(8),
            puzzleGold = reader.IsDBNull(9) ? history?.PuzzleGold.ToString() : reader.GetString(9),
            rewards = history?.IdleRewards?.Select(grant => new
            {
                currency = grant.Currency.ToString(), amount = grant.Amount.ToString(), grant.UnitKey
            }),
            season = season == null ? null : new { dia = season.Dia.ToString(), gold = season.Gold.ToString(), sand = season.Sand.ToString() },
            packCount = history?.Kind switch
            {
                "packBuy" => history.First,
                "packDone" => history.Second,
                _ => (int?)null
            },
            cards = history?.Kind is "draw" or "fuse" or "packPick" && history.UnitKey != null
                ? [history.UnitKey] : history?.DrawnUnitKeys
        };
    }
}
