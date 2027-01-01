using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace PuzzleGame.Server;

/// <summary>서버에서 검증한 제공자별 식별자와 탈퇴할 때만 사용할 암호화된 Apple 갱신 토큰이다.</summary>
internal sealed record ProviderIdentity(string Subject, string? ProtectedGrant = null);

/// <summary>클라이언트가 제공한 사용자 정보 대신 외부 제공자의 인가 코드를 검증한다.</summary>
internal interface IProviderLogin
{
    /// <summary><paramref name="provider"/>에 필요한 서버 설정이 모두 있는지 확인한다.</summary>
    bool IsConfigured(string provider);
    /// <summary><paramref name="provider"/> 로그인 주소에 서버가 발급한 일회용 <paramref name="state"/>를 연결한다.</summary>
    string Start(string provider, string state);
    /// <summary><paramref name="provider"/>가 발급한 <paramref name="code"/>를 <paramref name="state"/>와 대조한다. <paramref name="cancellation"/>으로 취소한다.</summary>
    Task<ProviderIdentity> ExchangeAsync(string provider, string code, string state, CancellationToken cancellation);
    /// <summary><paramref name="protectedGrant"/>에 해당하는 Apple 권한을 철회한다. <paramref name="cancellation"/>으로 취소한다.</summary>
    Task RevokeAppleAsync(string protectedGrant, CancellationToken cancellation);
}

/// <summary>Google과 Apple의 고정된 HTTPS 주소에서 인가 코드를 교환하고 공개 키로 ID 토큰을 검증한다.</summary>
internal sealed class ProviderLogin : IProviderLogin, IDisposable
{
    /// <summary>서버 설정과 제공자별 공개 키 캐시를 함께 보관한다.</summary>
    private sealed class Client
    {
        internal required string Id { get; init; }
        internal required string Secret { get; init; }
        internal required string RedirectUri { get; init; }
        internal required string Issuer { get; init; }
        internal required ConfigurationManager<OpenIdConnectConfiguration> Metadata { get; init; }
    }

    private readonly Dictionary<string, Client> _clients = new Dictionary<string, Client>(StringComparer.Ordinal);
    private readonly HttpClient _http;
    private readonly IDataProtectionProvider _protection;
    private readonly byte[] _flowKey = RandomNumberGenerator.GetBytes(32);

    /// <summary><paramref name="configuration"/>에서 접속 정보를 읽고 <paramref name="protection"/>으로 저장할 Apple 토큰을 보호한다.</summary>
    public ProviderLogin(IConfiguration configuration, IDataProtectionProvider protection)
        : this(configuration, protection, new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        })
    {
    }

    /// <summary><paramref name="configuration"/>과 <paramref name="protection"/>은 유지하면서 테스트에서 <paramref name="handler"/>로 외부 응답을 대체한다.</summary>
    internal ProviderLogin(IConfiguration configuration, IDataProtectionProvider protection, HttpMessageHandler handler)
    {
        _protection = protection;
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 256 * 1024 };
        Configure(configuration, "google", "https://accounts.google.com");
        Configure(configuration, "apple", "https://appleid.apple.com");
    }

    /// <summary><paramref name="configuration"/>의 키와 반환 주소를 검토한 후 <paramref name="provider"/>의 고정 발급자 <paramref name="issuer"/>를 등록한다.</summary>
    private void Configure(IConfiguration configuration, string provider, string issuer)
    {
        IConfigurationSection settings = configuration.GetSection("Auth:" + provider);
        string? id = settings["ClientId"];
        string? secret = settings["ClientSecret"];
        string? redirect = settings["RedirectUri"];
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(secret) ||
            !Uri.TryCreate(redirect, UriKind.Absolute, out Uri? uri) || !uri.IsWellFormedOriginalString() ||
            uri.UserInfo.Length > 0 || uri.Fragment.Length > 0 || uri.Query.Length > 0 ||
            uri.AbsolutePath != "/auth/callback/" + provider)
        {
            return;
        }
        bool local = provider == "google" && uri.IsLoopback && uri.Scheme is "http" or "https";
        bool external = uri.Scheme == "https" && !uri.IsLoopback && uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.');
        if (!local && !external)
        {
            return;
        }
        _clients.Add(provider, new Client
        {
            Id = id,
            Secret = secret,
            RedirectUri = redirect,
            Issuer = issuer,
            Metadata = new ConfigurationManager<OpenIdConnectConfiguration>(
                issuer + "/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever(), _http)
        });
    }

    /// <inheritdoc/>
    public bool IsConfigured(string provider) => _clients.ContainsKey(provider);

    /// <summary>등록된 <paramref name="provider"/>만 사용한다.</summary>
    private Client GetClient(string provider)
    {
        if (!_clients.TryGetValue(provider, out Client? client))
        {
            throw new InvalidOperationException("로그인 제공자가 설정되지 않았습니다.");
        }
        return client;
    }

    /// <summary>서버만 아는 키와 무작위 <paramref name="state"/>로 <paramref name="provider"/>와 <paramref name="purpose"/>별 값을 만든다.</summary>
    private string FlowValue(string provider, string state, string purpose)
    {
        byte[] input = Encoding.UTF8.GetBytes(provider + "/" + purpose + "/" + state);
        return WebEncoders.Base64UrlEncode(HMACSHA256.HashData(_flowKey, input));
    }

    /// <inheritdoc/>
    public string Start(string provider, string state)
    {
        Client client = GetClient(provider);
        Dictionary<string, string?> query = new Dictionary<string, string?>
        {
            ["client_id"] = client.Id,
            ["redirect_uri"] = client.RedirectUri,
            ["response_type"] = "code",
            ["state"] = state,
            ["nonce"] = FlowValue(provider, state, "nonce")
        };
        if (provider == "apple")
        {
            query["response_mode"] = "form_post";
            return QueryHelpers.AddQueryString("https://appleid.apple.com/auth/authorize", query);
        }
        query["scope"] = "openid email";
        query["prompt"] = "select_account";
        byte[] verifier = Encoding.ASCII.GetBytes(FlowValue(provider, state, "pkce"));
        query["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(verifier));
        query["code_challenge_method"] = "S256";
        return QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth", query);
    }

    /// <summary>같은 Apple 서비스 ID에서만 철회용 토큰을 복원한다.</summary>
    private IDataProtector AppleGrant => _protection.CreateProtector("PuzzleGame.AppleRefreshToken.v1", GetClient("apple").Id);

    /// <inheritdoc/>
    public async Task<ProviderIdentity> ExchangeAsync(string provider, string code, string state, CancellationToken cancellation)
    {
        Client client = GetClient(provider);
        Dictionary<string, string> fields = new Dictionary<string, string>
        {
            ["client_id"] = client.Id,
            ["client_secret"] = client.Secret,
            ["redirect_uri"] = client.RedirectUri,
            ["grant_type"] = "authorization_code",
            ["code"] = code
        };
        string endpoint = "https://appleid.apple.com/auth/token";
        if (provider == "google")
        {
            endpoint = "https://oauth2.googleapis.com/token";
            fields["code_verifier"] = FlowValue(provider, state, "pkce");
        }
        try
        {
            using FormUrlEncodedContent form = new FormUrlEncodedContent(fields);
            using HttpResponseMessage response = await _http.PostAsync(endpoint, form, cancellation);
            response.EnsureSuccessStatusCode();
            using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellation));
            string? token = body.RootElement.GetProperty("id_token").GetString();
            string nonce = FlowValue(provider, state, "nonce");
            string subject = await ValidateAsync(client, token, nonce, cancellation);
            if (provider == "google")
            {
                return new ProviderIdentity(subject);
            }
            string? grant = body.RootElement.GetProperty("refresh_token").GetString();
            if (string.IsNullOrWhiteSpace(grant))
            {
                throw new InvalidDataException();
            }
            return new ProviderIdentity(subject, AppleGrant.Protect(grant));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // 제공자 응답과 JWT 검증 예외에는 인증 정보가 포함될 수 있다.
            throw new InvalidOperationException("외부 계정을 검증하지 못했습니다.");
        }
    }

    /// <summary><paramref name="client"/>의 공개 키로 <paramref name="token"/>의 서명·수신자·유효 시간과 <paramref name="nonce"/>를 확인한다.
    /// <paramref name="cancellation"/>은 공개 키를 기다리는 동안 사용한다.</summary>
    private static async Task<string> ValidateAsync(Client client, string? token, string nonce, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidDataException();
        }
        OpenIdConnectConfiguration metadata = await client.Metadata.GetConfigurationAsync(cancellation);
        if (metadata.Issuer != client.Issuer)
        {
            throw new InvalidDataException();
        }
        TokenValidationParameters validation = new TokenValidationParameters
        {
            IssuerSigningKeys = metadata.SigningKeys,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidIssuer = client.Issuer,
            ValidAudience = client.Id,
            IgnoreTrailingSlashWhenValidatingAudience = false,
            ClockSkew = TimeSpan.Zero,
            TryAllIssuerSigningKeys = false
        };
        if (client.Issuer == "https://accounts.google.com")
        {
            validation.ValidIssuers = ["accounts.google.com"];
        }
        TokenValidationResult result = await new JsonWebTokenHandler().ValidateTokenAsync(token, validation);
        if (!result.IsValid)
        {
            if (result.Exception is SecurityTokenSignatureKeyNotFoundException)
            {
                client.Metadata.RequestRefresh();
            }
            throw new InvalidDataException();
        }
        JsonWebToken jwt = (JsonWebToken)result.SecurityToken;
        if (!jwt.TryGetPayloadValue("nonce", out string? actual) || actual != nonce ||
            !jwt.Audiences.SequenceEqual([client.Id]) ||
            (jwt.TryGetPayloadValue("azp", out string? party) && party != client.Id) ||
            jwt.IssuedAt == DateTime.MinValue || jwt.IssuedAt > DateTime.UtcNow.AddMinutes(1) ||
            string.IsNullOrWhiteSpace(jwt.Subject) || jwt.Subject.Length > 255)
        {
            throw new InvalidDataException();
        }
        return jwt.Subject;
    }

    /// <inheritdoc/>
    public async Task RevokeAppleAsync(string protectedGrant, CancellationToken cancellation)
    {
        Client client = GetClient("apple");
        string refresh;
        try
        {
            refresh = AppleGrant.Unprotect(protectedGrant);
        }
        catch (CryptographicException)
        {
            // 키 유실이나 손상된 암호문은 Apple 장애와 구분해 수동 철회를 안내한다.
            throw new InvalidDataException("Apple 철회 정보를 복원할 수 없습니다.");
        }
        try
        {
            using FormUrlEncodedContent form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = client.Id,
                ["client_secret"] = client.Secret,
                ["token"] = refresh,
                ["token_type_hint"] = "refresh_token"
            });
            using HttpResponseMessage response = await _http.PostAsync("https://appleid.apple.com/auth/revoke", form, cancellation);
            response.EnsureSuccessStatusCode();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            throw new InvalidOperationException("Apple 권한을 철회하지 못했습니다.");
        }
    }

    /// <summary>서버 종료 시 외부 제공자 연결을 반환한다.</summary>
    public void Dispose() => _http.Dispose();
}
