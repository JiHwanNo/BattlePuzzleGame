using System.Text.Json;

namespace PuzzleGame.Server;

/// <summary>서버에서 새 계정에 적용할 기본 정보와 초기 잔액이다.</summary>
internal sealed record PlayerProfile
{
    public required string Uid { get; init; }
    public required string Nickname { get; init; }
    public string? LeagueRank { get; init; }
    public required ulong FreeGold { get; init; }
    public required ulong PaidGold { get; init; }
    public required ulong FreeDia { get; init; }
    public required ulong PaidDia { get; init; }

    /// <summary>기본 프로필과 개발 헤더의 <paramref name="uid"/>가 DB의 개발 계정 조건에 맞는지 확인한다.</summary>
    internal static bool IsValidDevUid(string? uid)
    {
        if (uid == null || uid.Length is < 1 or > 64)
        {
            return false;
        }
        foreach (char value in uid)
        {
            if (!char.IsAsciiLetterOrDigit(value) && value != '-' && value != '_')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>개발 계정은 DB 형식까지 확인한다. <paramref name="guest"/>이면 독립된 서버 UID로 초기값만 사용한다.</summary>
    public bool IsValid(bool guest = false) =>
        (guest || IsValidDevUid(Uid)) && !string.IsNullOrWhiteSpace(Nickname) &&
        FreeGold <= ulong.MaxValue - PaidGold && FreeDia <= ulong.MaxValue - PaidDia;
}

/// <summary>한 요청에서 함께 사용할 계정 정보와 서버가 정한 저장 폴더다.</summary>
internal sealed record AccountLocation(PlayerProfile Profile, string Directory);

/// <summary>요청이 사용할 프로필과 저장 위치를 결정한다.</summary>
internal interface IAccountProfiles
{
    /// <summary>선택한 <paramref name="devUid"/> 또는 기본 계정을 읽는다. 잘못된 설정은 null을 반환한다.</summary>
    Task<AccountLocation?> ReadAsync(string? devUid);
}

/// <summary>기본 계정의 초기값을 매번 읽고 개발용 UID마다 독립된 저장 위치를 지정한다.</summary>
internal sealed class LocalProfileStore : IAccountProfiles
{
    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;
    private readonly string _root;
    private readonly ILogger<LocalProfileStore> _logger;

    /// <summary>서버의 <paramref name="root"/> 아래에 <paramref name="uid"/>를 대소문자 충돌 없이 저장한다.</summary>
    internal static string DirectoryFor(string root, string uid) =>
        Path.Combine(root, "Accounts", Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(uid)));

    /// <summary><paramref name="environment"/>의 서버 루트에서 파일 위치를 정하고 <paramref name="logger"/>로 실패를 기록한다.</summary>
    public LocalProfileStore(IHostEnvironment environment, ILogger<LocalProfileStore> logger)
    {
        _path = Path.Combine(environment.ContentRootPath, "Data", "player.json");
        _root = Path.Combine(environment.ContentRootPath, "App_Data");
        _logger = logger;
    }

    /// <summary>신규 또는 이전된 <paramref name="uid"/>에 같은 기본 표시 이름을 사용한다.</summary>
    internal static string NicknameFor(string uid) =>
        GameSessions.IsGuestUid(uid) ? GameText.Get("ko", "account.guest_name", uid.Substring(2, 8)) :
            GameText.Get("ko", "account.tester_name", uid);

    /// <summary>기본 계정은 기존 저장본을 유지하고 별도 <paramref name="devUid"/>는 초기 잔액만 같은 새 계정으로 시작한다.</summary>
    public async Task<AccountLocation?> ReadAsync(string? devUid)
    {
        try
        {
            await using FileStream stream = File.OpenRead(_path);
            PlayerProfile? profile = await JsonSerializer.DeserializeAsync<PlayerProfile>(stream, Options);
            bool guest = devUid != null && GameSessions.IsGuestUid(devUid);
            if (profile != null && profile.IsValid(guest))
            {
                if (devUid == null || (!guest && devUid == profile.Uid))
                {
                    return new AccountLocation(profile, _root);
                }
                // 대소문자를 구분하지 않는 파일 시스템에서도 UID별 폴더가 겹치지 않게 한다.
                string nickname = NicknameFor(devUid);
                PlayerProfile selected = profile with { Uid = devUid, Nickname = nickname, LeagueRank = null };
                return new AccountLocation(selected, DirectoryFor(_root, devUid));
            }
            _logger.LogWarning("Data/player.json의 UID(영문·숫자·밑줄·하이픈 1~64자), 닉네임 또는 잔액을 확인하세요.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning("Data/player.json 읽기 실패 ({Kind})", error.GetType().Name);
        }

        return null;
    }
}
