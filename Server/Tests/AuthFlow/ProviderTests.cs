using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace PuzzleGame.Server.Tests;

/// <summary>외부 계정이나 네트워크 없이 실제 ID 토큰 검증 경로와 Apple 권한 철회를 확인한다.</summary>
internal static class ProviderTests
{
    /// <summary><paramref name="valid"/>가 거짓이면 검사 위치를 알린다.</summary>
    private static void Check(bool valid, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!valid)
        {
            throw new InvalidOperationException($"로그인 제공자 검사 실패, {line}행");
        }
    }

    /// <summary>임시 서명 키와 앱 보호 키를 사용해 두 제공자 설정부터 코드 교환과 오류 처리까지 검사한다.</summary>
    internal static async Task RunAsync()
    {
        ConfigurationManager config = new ConfigurationManager();
        config["Auth:Google:RedirectUri"] = "http://localhost:7777/auth/callback/google";
        config["Auth:Apple:RedirectUri"] = "https://login.example.org/auth/callback/apple";
        string[] providers = ["google", "apple"];
        foreach (string provider in providers)
        {
            config[$"Auth:{provider}:ClientId"] = provider + "-id";
            config[$"Auth:{provider}:ClientSecret"] = provider + "-secret";
        }
        using RSA signing = RSA.Create(2048);
        using RSA other = RSA.Create(2048);
        Handler handler = new Handler(signing, other);
        EphemeralDataProtectionProvider protection = new EphemeralDataProtectionProvider();
        using ProviderLogin login = new ProviderLogin(config, protection, handler);
        Check(!login.IsConfigured("other"));
        foreach (string provider in providers)
        {
            string state = GameSessions.Token();
            Uri uri = new Uri(login.Start(provider, state));
            Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query = QueryHelpers.ParseQuery(uri.Query);
            Check(uri.Scheme == "https" && !uri.Query.Contains("-secret"));
            Check(query["state"] == state && query["redirect_uri"] == config[$"Auth:{provider}:RedirectUri"]);
            Check(query["response_type"] == "code" && query["client_id"] == provider + "-id");
            handler.Nonce = query["nonce"].ToString();
            if (provider == "apple")
            {
                Check(uri.Host == "appleid.apple.com" && query["response_mode"] == "form_post");
            }
            else
            {
                Check(uri.Host == "accounts.google.com" && query["code_challenge_method"] == "S256");
                handler.Challenge = query["code_challenge"].ToString();
            }
            ProviderIdentity identity = await login.ExchangeAsync(provider, "ok", state, default);
            Check(identity.Subject == "user-" + provider);
            if (provider == "apple")
            {
                Check(identity.ProtectedGrant != null && !identity.ProtectedGrant.Contains("test-grant"));
                await login.RevokeAppleAsync(identity.ProtectedGrant!, default);
                Check(handler.Revoked);
                using ProviderLogin lost = new ProviderLogin(config, new EphemeralDataProtectionProvider(), new Handler(signing, other));
                try
                {
                    await lost.RevokeAppleAsync(identity.ProtectedGrant!, default);
                    throw new Exception("이전 서버 보호 키 없이 철회 정보가 복원됐습니다.");
                }
                catch (InvalidDataException)
                {
                    // 토큰 복원 실패는 일시적인 외부 서비스 장애와 구분한다.
                }
            }
            else
            {
                Check(identity.ProtectedGrant == null);
            }
            foreach (string invalid in new[] { "issuer", "audience", "nonce", "expired", "subject", "signature", "azp", "error" })
            {
                try
                {
                    await login.ExchangeAsync(provider, invalid, state, default);
                    throw new Exception($"{provider}가 잘못된 {invalid} 응답을 수락했습니다.");
                }
                catch (InvalidOperationException)
                {
                    // 유효한 코드로 성공한 같은 검증 경로에서 해당 오류만 거절해야 한다.
                }
            }
        }
        config["Auth:Apple:RedirectUri"] = "https://localhost/auth/callback/apple";
        config["Auth:Google:RedirectUri"] = "https://example.org/auth/callback/apple";
        using ProviderLogin invalidConfig = new ProviderLogin(config, protection, new Handler(signing, other));
        Check(!invalidConfig.IsConfigured("apple") && !invalidConfig.IsConfigured("google"));
    }

    /// <summary>모의 발급자의 공개 키와 실제 서명한 JWT를 반환한다. <paramref name="other"/>는 잘못된 서명에만 사용한다.</summary>
    private sealed class Handler(RSA signing, RSA other) : HttpMessageHandler
    {
        internal string Nonce = string.Empty;
        internal string Challenge = string.Empty;
        internal bool Revoked;

        /// <summary><paramref name="data"/>를 모의 서버의 JSON 응답으로 만든다.</summary>
        private static HttpResponseMessage Reply(object data) => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(data) };

        /// <summary><paramref name="request"/>의 고정 주소와 입력을 확인하고 인가 코드가 지정한 응답을 만든다. <paramref name="cancellationToken"/>으로 취소한다.</summary>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri uri = request.RequestUri!;
            bool apple = uri.Host == "appleid.apple.com";
            string provider = apple ? "apple" : "google";
            string issuer = apple ? "https://appleid.apple.com" : "https://accounts.google.com";
            if (uri.AbsoluteUri == issuer + "/.well-known/openid-configuration")
            {
                return Reply(new { issuer, jwks_uri = issuer + "/keys" });
            }
            if (uri.AbsoluteUri == issuer + "/keys")
            {
                RSAParameters key = signing.ExportParameters(false);
                string n = WebEncoders.Base64UrlEncode(key.Modulus!);
                string e = WebEncoders.Base64UrlEncode(key.Exponent!);
                return Reply(new { keys = new[] { new { kty = "RSA", use = "sig", kid = "test", alg = "RS256", n, e } } });
            }
            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Dictionary<string, Microsoft.Extensions.Primitives.StringValues> form = QueryHelpers.ParseQuery(body);
            Check(form["client_secret"] == provider + "-secret" && form["client_id"] == provider + "-id");
            if (uri.AbsoluteUri == "https://appleid.apple.com/auth/revoke")
            {
                Revoked = form["token"] == "test-grant" && form["token_type_hint"] == "refresh_token";
                return Reply(new { });
            }
            Check(uri.AbsoluteUri == (apple ? "https://appleid.apple.com/auth/token" : "https://oauth2.googleapis.com/token"));
            Check(form["grant_type"] == "authorization_code" && form["redirect_uri"].ToString().EndsWith("/" + provider));
            if (!apple)
            {
                byte[] verifier = Encoding.ASCII.GetBytes(form["code_verifier"].ToString());
                Check(Challenge == WebEncoders.Base64UrlEncode(SHA256.HashData(verifier)));
            }
            string code = form["code"].ToString();
            if (code == "error")
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            }
            RsaSecurityKey signer = new RsaSecurityKey(code == "signature" ? other : signing) { KeyId = "test" };
            DateTime now = DateTime.UtcNow;
            SecurityTokenDescriptor descriptor = new SecurityTokenDescriptor
            {
                Issuer = code == "issuer" ? "unknown" : issuer,
                Audience = code == "audience" ? "wrong" : provider + "-id",
                Claims = new Dictionary<string, object>
                {
                    ["nonce"] = code == "nonce" ? "wrong" : Nonce,
                    ["sub"] = code == "subject" ? "" : "user-" + provider,
                    ["azp"] = code == "azp" ? "wrong" : provider + "-id"
                },
                NotBefore = now.AddMinutes(-10),
                IssuedAt = now.AddMinutes(-10),
                Expires = now.AddMinutes(code == "expired" ? -1 : 5),
                SigningCredentials = new SigningCredentials(signer, SecurityAlgorithms.RsaSha256)
            };
            return Reply(new { id_token = new JsonWebTokenHandler().CreateToken(descriptor), refresh_token = "test-grant" });
        }
    }
}
