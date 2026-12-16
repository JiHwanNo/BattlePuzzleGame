using System.Text.Json;

namespace PuzzleGame.Server;

/// <summary>Unity의 UserData와 같은 이름과 정수 범위로 직렬화하는 계정 기본 정보다.</summary>
internal sealed class PlayerProfile
{
    public required string Uid { get; init; }
    public required string Nickname { get; init; }
    public required int FreeCoin { get; init; }
    public required int PaidCoin { get; init; }
    public required int FreeDia { get; init; }
    public required int PaidDia { get; init; }

    /// <summary>계정 식별자와 닉네임이 있고 잔액이 모두 유효한지 확인한다.</summary>
    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(Uid) && !string.IsNullOrWhiteSpace(Nickname) &&
        FreeCoin >= 0 && PaidCoin >= 0 && FreeDia >= 0 && PaidDia >= 0;
}

/// <summary>로컬 테스트 계정 한 개를 관리한다. 매 요청에서 파일을 다시 확인한다.</summary>
internal sealed class LocalProfileStore
{
    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;
    private readonly ILogger<LocalProfileStore> _logger;

    /// <summary><paramref name="environment"/>의 서버 루트에서 파일 위치를 정하고 <paramref name="logger"/>로 실패를 기록한다.</summary>
    public LocalProfileStore(IHostEnvironment environment, ILogger<LocalProfileStore> logger)
    {
        _path = Path.Combine(environment.ContentRootPath, "Data", "player.json");
        _logger = logger;
    }

    /// <summary>최신 프로필을 읽는다. 읽기나 검증에 실패하면 이전 정보로 진행하지 않는다.</summary>
    public async Task<PlayerProfile?> ReadAsync()
    {
        try
        {
            await using FileStream stream = File.OpenRead(_path);
            PlayerProfile? profile = await JsonSerializer.DeserializeAsync<PlayerProfile>(stream, Options);
            if (profile != null && profile.IsValid())
            {
                return profile;
            }
            _logger.LogWarning("로컬 계정의 식별자, 닉네임 또는 잔액을 확인하세요.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning("Data/player.json 읽기 실패 ({Kind})", error.GetType().Name);
        }

        return null;
    }
}
