using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;

namespace PuzzleGame.Server;

/// <summary>승인한 요청과 당시 응답이다. 데이터 버전이 바뀐 뒤에도 승인 여부부터 확인한다.</summary>
internal sealed record ActionReceipt(Guid Id, long Revision, string Digest, JsonElement Response)
{
    /// <summary><paramref name="command"/>의 판정 입력을 고정된 순서로 직렬화한다. 계정과 요청 ID는 별도 키다.</summary>
    internal static string Fingerprint(Command command)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            command.Kind, command.Revision, command.DefenseSeconds, command.AllowUnchanged,
            command.First, command.Second, command.Option, command.SkinPrice, command.Replay,
            command.LegacyBoard, command.LegacyFullAt, command.LegacyRecords, command.Opponent, command.OfferId
        });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    /// <summary>조회한 <paramref name="id"/>의 응답이 <paramref name="uid"/> 계정의 <paramref name="current"/> 이내에 승인됐는지 검증한다.</summary>
    internal void Validate(string uid, Guid id, long current)
    {
        if (Id != id || Revision < 1 || Revision > current || Digest is not { Length: 64 } ||
            Response.ValueKind != JsonValueKind.Object || !Response.TryGetProperty("user", out JsonElement user) ||
            user.ValueKind != JsonValueKind.Object || !user.TryGetProperty("uid", out JsonElement owner) ||
            owner.ValueKind != JsonValueKind.String || owner.GetString() != uid ||
            !user.TryGetProperty("revision", out JsonElement number) || number.ValueKind != JsonValueKind.Number ||
            !number.TryGetInt64(out long approved) || approved != Revision ||
            !Response.TryGetProperty("lastRequest", out JsonElement request) || request.ValueKind != JsonValueKind.String ||
            !Guid.TryParseExact(request.GetString(), "N", out Guid original) || original != Id)
        {
            throw new InvalidDataException("진행과 영수증이 일치하지 않습니다.");
        }
    }

    /// <summary>현재 번호 <paramref name="current"/>를 응답에 붙여 클라이언트가 오래된 결과를 식별하게 한다.</summary>
    internal IResult Replay(long current)
    {
        if (current == Revision)
        {
            return Results.Ok(Response);
        }
        JsonObject body = JsonObject.Create(Response) ?? throw new InvalidDataException();
        body["latestRevision"] = current;
        return Results.Ok(body);
    }
}

/// <summary>조회 또는 변경 한 건이 사용할 계정 사본이다. 저장 성공 전까지 다른 요청에 노출하지 않는다.</summary>
internal interface IProgressSession
{
    Account? State { get; }
    bool IsLegacy { get; }
    ReplayPublication[] PendingReplays { get; }

    /// <summary><paramref name="query"/>에 필요한 상태를 읽는다. 변경 요청은 모든 영역을 읽는다.</summary>
    Task LoadAsync(string? query);
    /// <summary>같은 계정에서 승인한 <paramref name="id"/>의 결과를 찾는다.</summary>
    Task<ActionReceipt?> FindReceiptAsync(Guid id);
    /// <summary><paramref name="account"/>와 <paramref name="pendingReplays"/>, <paramref name="receipt"/>를 함께 확정한다.</summary>
    Task SaveAsync(Account account, ReplayPublication[] pendingReplays, ActionReceipt receipt);
    /// <summary>성공한 <paramref name="publication"/>만 게시 대기에서 뺀다.</summary>
    Task MarkPublishedAsync(ReplayPublication publication);
    /// <summary><paramref name="recordId"/>에 해당하는 완주가 이미 보관됐는지 검사한다.</summary>
    Task<bool> ContainsRecordAsync(string recordId);
    /// <summary>현재 변경 번호까지의 이력을 <paramref name="offset"/>부터 최대 <paramref name="limit"/>건 읽는다.</summary>
    Task<List<History>> ReadHistoryAsync(int offset, int limit);
}

/// <summary>서버 시작 때 저장 방식을 결정한다. 데이터베이스 장애 때 파일에 새 진행을 만드는 경로는 허용하지 않는다.</summary>
internal sealed class ProgressStorage : IDisposable
{
    private readonly NpgsqlDataSource? _database;
    internal string Root { get; }
    internal NpgsqlDataSource? Database => _database;

    /// <summary><paramref name="configuration"/>의 저장소와 <paramref name="environment"/>의 데이터 위치를 연결한다.</summary>
    public ProgressStorage(IConfiguration configuration, IHostEnvironment environment)
    {
        Root = Path.Combine(environment.ContentRootPath, "App_Data");
        string? connection = configuration.GetConnectionString("Progress");
        switch (configuration["ProgressStore"])
        {
            case null or "Files" when string.IsNullOrWhiteSpace(connection):
                return;
            case "Postgres" when !string.IsNullOrWhiteSpace(connection):
                Root = Path.Combine(Root, "Postgres");
                _database = NpgsqlDataSource.Create(connection);
                return;
            default:
                throw new InvalidOperationException("ProgressStore와 ConnectionStrings__Progress 설정을 확인하세요.");
        }
    }

    /// <summary>시작 전 설치된 게임 테이블과 읽기 권한을 확인한다.</summary>
    internal async Task CheckAsync()
    {
        if (_database != null)
        {
            await using NpgsqlCommand check = _database.CreateCommand("""
                SELECT p.state, p.pending, h.entry, r.response, r.digest, a.version FROM puzzle_game.progress p
                JOIN puzzle_game.accounts a USING (uid)
                JOIN puzzle_game.history h USING (uid) JOIN puzzle_game.receipts r USING (uid) LIMIT 0;
                SELECT id, target, actor, reason, created_at FROM puzzle_game.admin_audit LIMIT 0
                """);
            await check.ExecuteNonQueryAsync();
        }
    }

    /// <summary><paramref name="profile"/>의 사본을 연다. 파일 모드는 <paramref name="path"/>와 <paramref name="history"/>를 사용한다.</summary>
    internal IProgressSession Open(PlayerProfile profile, string path, HistoryArchive history) =>
        _database == null ? new AccountFiles(path, history) : new PostgresProgress(_database, profile.Uid, profile.Nickname);

    /// <summary>탈퇴 대기 중인 <paramref name="uid"/>의 진행과 이력, 영수증을 정리한다.</summary>
    internal async Task RemoveAsync(string uid)
    {
        if (_database != null)
        {
            await using NpgsqlCommand command = _database.CreateCommand("DELETE FROM puzzle_game.progress WHERE uid = $1");
            command.Parameters.AddWithValue(uid);
            await command.ExecuteNonQueryAsync();
            return;
        }
        string folder = LocalProfileStore.DirectoryFor(Root, uid);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>서버 종료 시 연결 풀을 해제한다.</summary>
    public void Dispose() => _database?.Dispose();
}
