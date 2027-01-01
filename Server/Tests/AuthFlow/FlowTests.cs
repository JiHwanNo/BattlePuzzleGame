using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace PuzzleGame.Server.Tests;

/// <summary>외부 자격 증명 없이 임시 서버의 실제 세션 교체와 브라우저 콜백 계약을 검사한다.</summary>
internal static class FlowTests
{
    /// <summary>유효 기간을 실제 대기 없이 넘긴다.</summary>
    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        /// <summary>현재 검사 시각이다.</summary>
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>요청별 테스트 코드만 제공자 응답으로 돌려준다. 서버 실행 파일에는 포함하지 않는다.</summary>
    private sealed class TestProvider : IProviderLogin
    {
        internal bool GoogleEnabled = true;
        internal bool DelayRevocation;
        /// <inheritdoc/>
        public bool IsConfigured(string provider) => provider == "apple" || (provider == "google" && GoogleEnabled);
        /// <inheritdoc/>
        public string Start(string provider, string state) => "https://example.invalid/" + state;
        /// <inheritdoc/>
        public Task<ProviderIdentity> ExchangeAsync(string provider, string code, string state, CancellationToken cancellation)
        {
            if (code == "invalid")
            {
                throw new InvalidOperationException();
            }
            return Task.FromResult(new ProviderIdentity(code, provider == "apple" ? "protected" : null));
        }
        /// <inheritdoc/>
        public Task RevokeAppleAsync(string protectedGrant, CancellationToken cancellation) =>
            DelayRevocation ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
    }

    /// <summary><paramref name="ok"/>가 거짓이면 <paramref name="label"/> 검사를 중단한다.</summary>
    private static void Check(bool ok, string label)
    {
        if (!ok)
        {
            throw new InvalidOperationException(label);
        }
    }

    /// <summary><paramref name="http"/>를 통해 <paramref name="path"/>로 <paramref name="body"/>와 <paramref name="access"/>를 보낸다.
    /// <paramref name="expected"/> 상태를 검사하고 응답을 반환한다.</summary>
    private static async Task<JsonElement> Post(HttpClient http, string path, object body, string? access = null, int expected = 200)
    {
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "/auth/" + path);
        request.Content = JsonContent.Create(body);
        if (access != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        }
        using HttpResponseMessage response = await http.SendAsync(request);
        Check((int)response.StatusCode == expected, path + " 응답 " + (int)response.StatusCode);
        return expected == 200 ? await response.Content.ReadFromJsonAsync<JsonElement>() : default;
    }

    /// <summary><paramref name="http"/>의 <paramref name="owner"/>가 <paramref name="provider"/>에 <paramref name="link"/> 목적으로 접속한다.
    /// <paramref name="code"/>의 처리 결과와 <paramref name="expected"/>를 대조한다.</summary>
    private static async Task<LoginSession> Social(HttpClient http, LoginSession owner, string provider, string code, bool link, string expected)
    {
        JsonElement start = await Post(http, "start", new { provider, link }, owner.AccessToken);
        string state = new Uri(start.GetProperty("url").GetString()!).Segments.Last();
        object body = new { pollToken = start.GetProperty("pollToken").GetString() };
        JsonElement status = await Post(http, "poll", body, owner.AccessToken);
        Check(status.GetProperty("status").GetString() == "pending", "브라우저 대기");
        if (provider == "google")
        {
            using HttpResponseMessage response = await http.GetAsync("/auth/callback/google?state=" + state + "&code=" + code);
            response.EnsureSuccessStatusCode();
            using HttpResponseMessage duplicate = await http.GetAsync("/auth/callback/google?state=" + state + "&code=" + code);
            Check(duplicate.StatusCode == HttpStatusCode.BadRequest, "중복 콜백");
        }
        else
        {
            using FormUrlEncodedContent form = new FormUrlEncodedContent(new Dictionary<string, string> { ["state"] = state, ["code"] = code });
            using HttpResponseMessage response = await http.PostAsync("/auth/callback/apple", form);
            response.EnsureSuccessStatusCode();
        }
        JsonElement result = await Post(http, "poll", body, owner.AccessToken);
        Check(result.GetProperty("status").GetString() == expected, provider + " " + expected);
        if (expected != "ok")
        {
            return owner;
        }
        JsonElement retry = await Post(http, "poll", body, owner.AccessToken);
        Check(JsonElement.DeepEquals(retry, result), "복구 응답 재전송");
        LoginSession session = result.GetProperty("session").Deserialize<LoginSession>(JsonSerializerOptions.Web)!;
        if (link)
        {
            await Post(http, "poll", body, session.AccessToken, 401);
            await Post(http, "cancel", body, session.AccessToken, 401);
            Check(JsonElement.DeepEquals(await Post(http, "poll", body, owner.AccessToken), result), "확정한 세션 유지");
            Check(session.RefreshToken == "", "기존 갱신 자격 보존");
            return session with { RefreshToken = owner.RefreshToken };
        }
        return session;
    }

    /// <summary>임시 서버 <paramref name="http"/>의 저장 파일을 잠가 <paramref name="root"/>에
    /// 미확정 자격이 반영되지 않는지 <paramref name="sessions"/>의 기존 접근 권한과 함께 검사한다.</summary>
    private static async Task VerifyFileLock(HttpClient http, string root, GameSessions sessions)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        LoginSession guest = sessions.Guest();
        string file = Path.Combine(root, "App_Data", "Auth", "accounts.json");
        byte[] before = File.ReadAllBytes(file);
        using (FileStream locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Post(http, "delete", new { }, guest.AccessToken, 503);
            Check(File.ReadAllBytes(file).SequenceEqual(before), "교체 실패 시 기존 인증 목록 유지");
            Check(sessions.Identify(guest.AccessToken)?.Uid == guest.Uid, "교체 실패 시 기존 접근 유지");
        }
        await Post(http, "delete", new { }, guest.AccessToken);
        Check(sessions.Refresh(guest.RefreshToken) == null, "잠금 해제 후 재시도 성공");
    }

    /// <summary><paramref name="services"/>로 재시작할 때 <paramref name="root"/>의 인증 목록 누락을 감지한다.</summary>
    private static void VerifyMissingAccounts(IServiceProvider services, string root)
    {
        string data = Path.Combine(root, "App_Data");
        string auth = Path.Combine(data, "Auth");
        string file = Path.Combine(auth, "accounts.json");
        GameSessions sessions = services.GetRequiredService<GameSessions>();
        byte[] previous = File.ReadAllBytes(file);
        LoginSession guest = sessions.Guest();
        Directory.Move(auth, auth + ".backup");
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (attempt == 1)
            {
                File.Delete(Path.Combine(data, "auth.initialized"));
                Directory.CreateDirectory(LocalProfileStore.DirectoryFor(data, guest.Uid));
            }
            try
            {
                ActivatorUtilities.CreateInstance<GameSessions>(services);
                throw new InvalidOperationException("인증 목록 누락을 최초 접속으로 처리함");
            }
            catch (InvalidDataException)
            {
                Check(!File.Exists(file), "빈 인증 목록 생성 금지");
            }
        }
        Directory.Move(auth + ".backup", auth);
        byte[] complete = File.ReadAllBytes(file);
        File.WriteAllBytes(file, previous);
        try
        {
            ActivatorUtilities.CreateInstance<GameSessions>(services);
            throw new InvalidOperationException("일부 계정이 누락된 백업 허용");
        }
        catch (InvalidDataException)
        {
            Check(File.ReadAllBytes(file).SequenceEqual(previous), "과거 백업 변경 금지");
        }
        Dictionary<string, SessionAccount> incomplete = JsonSerializer.Deserialize<Dictionary<string, SessionAccount>>(complete)!;
        incomplete[guest.Uid] = incomplete[guest.Uid] with { RefreshHash = null };
        File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(incomplete));
        try
        {
            ActivatorUtilities.CreateInstance<GameSessions>(services);
            throw new InvalidOperationException("미연동 계정의 갱신 정보 누락 허용");
        }
        catch (InvalidDataException)
        {
            Check(sessions.Identify(guest.AccessToken) != null, "기존 세션 보존");
        }
        File.WriteAllBytes(file, complete);
        GameSessions restored = ActivatorUtilities.CreateInstance<GameSessions>(services);
        Check(restored.Refresh(guest.RefreshToken)?.Uid == guest.Uid, "목록 복원 후 같은 계정으로 복귀");
    }

    /// <summary><paramref name="http"/>와 <paramref name="clock"/>으로 <paramref name="guest"/>의 만료 직전 복구를 확인한다.
    /// <paramref name="sessions"/>로 별도 시도를 만들어 만료 정리도 실행한다.</summary>
    private static async Task VerifyRetry(HttpClient http, Clock clock, GameSessions sessions, LoginSession guest)
    {
        JsonElement start = await Post(http, "start", new { provider = "google", link = false }, guest.AccessToken);
        string state = new Uri(start.GetProperty("url").GetString()!).Segments.Last();
        object body = new { pollToken = start.GetProperty("pollToken").GetString() };
        clock.Now = clock.Now.AddSeconds(298);
        using HttpResponseMessage callback = await http.GetAsync("/auth/callback/google?state=" + state + "&code=late");
        callback.EnsureSuccessStatusCode();
        string browser = await callback.Content.ReadAsStringAsync();
        Check(browser.Contains(GameText.Get("ko", "account.return_to_game")) &&
            browser.Contains(GameText.Get("en", "account.return_to_game")), "브라우저 한영 복귀 안내");
        JsonElement result = await Post(http, "poll", body, guest.AccessToken);
        Check(result.GetProperty("status").GetString() == "ok", "만료 직전 복구 확정");
        clock.Now = clock.Now.AddSeconds(3);
        await Post(http, "start", new { provider = "google", link = true }, sessions.Guest().AccessToken);
        foreach (string path in new[] { "poll", "cancel" })
        {
            JsonElement retry = await Post(http, path, body, guest.AccessToken);
            Check(JsonElement.DeepEquals(result, retry), "확정된 복구 응답 재전송");
        }
        clock.Now = clock.Now.AddMinutes(5);
        JsonElement expired = await Post(http, "poll", body, guest.AccessToken);
        Check(expired.GetProperty("status").GetString() == "timeout", "확정 결과 보존 기한 종료");
    }

    /// <summary>미연동, 중복 연동, 두 제공자 복구, 이전 기기 무효화, 만료와 취소를 점검한다.</summary>
    public static async Task Main()
    {
        await ProviderTests.RunAsync();
        DirectoryInfo root = Directory.CreateTempSubdirectory("PuzzleAuth-");
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = root.FullName });
        builder.Logging.ClearProviders();
        Clock clock = new Clock();
        builder.Services.AddSingleton<TimeProvider>(clock);
        TestProvider providers = new TestProvider();
        builder.Services.AddSingleton<IProviderLogin>(providers);
        builder.Configuration["ProgressStore"] = "Files";
        builder.Configuration["ConnectionStrings:Progress"] = "";
        builder.Services.AddSingleton<ProgressStorage>();
        builder.Configuration["ReplayS3:Bucket"] = "";
        builder.Services.AddSingleton<GameRules>();
        builder.Services.AddSingleton<S3ReplayStore>();
        builder.Services.AddSingleton<GameSessions>();
        builder.Services.AddSingleton<SocialLogin>();
        await using WebApplication app = builder.Build();
        SocialLogin.Map(app);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        try
        {
            using HttpClient http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            GameSessions sessions = app.Services.GetRequiredService<GameSessions>();
            LoginSession a = sessions.Guest();
            LoginSession b = sessions.Guest();
            await Post(http, "start", new { provider = "google" }, b.AccessToken, 400);
            await Post(http, "start", new { provider = "google", link = (bool?)null }, b.AccessToken, 400);
            Check(sessions.Identify(b.AccessToken)?.Uid == b.Uid, "잘못된 연동 요청 후 세션 보존");
            await Social(http, a, "google", "unknown", false, "not_linked");
            await Social(http, a, "google", "invalid", true, "unavailable");
            LoginSession google = await Social(http, a, "google", "first", true, "ok");
            Check(google.Uid == a.Uid && google.GoogleLinked && !google.AppleLinked, "Google 연동");
            providers.GoogleEnabled = false;
            await Post(http, "logout", new { }, google.AccessToken, 503);
            Check(sessions.Identify(google.AccessToken)?.Uid == a.Uid, "연동 제공자 중단 시 로그아웃 금지");
            providers.GoogleEnabled = true;
            google = sessions.Refresh(a.RefreshToken) ?? throw new InvalidOperationException("연동 응답 유실 후 복귀");
            await Social(http, b, "google", "first", true, "conflict");
            await Social(http, google, "google", "other", true, "conflict");
            LoginSession both = await Social(http, google, "apple", "second", true, "ok");
            Check(both.GoogleLinked && both.AppleLinked && both.Uid == a.Uid, "두 제공자 유지");
            LoginSession restored = await Social(http, b, "apple", "second", false, "ok");
            Check(restored.Uid == a.Uid && sessions.Identify(both.AccessToken) == null &&
                sessions.Refresh(both.RefreshToken) == null && sessions.Refresh(b.RefreshToken) == null, "기기 교체");
            JsonElement start = await Post(http, "start", new { provider = "google", link = true }, restored.AccessToken);
            object poll = new { pollToken = start.GetProperty("pollToken").GetString() };
            await Post(http, "poll", poll, sessions.Guest().AccessToken, 401);
            JsonElement cancelled = await Post(http, "cancel", poll, restored.AccessToken);
            JsonElement repeated = await Post(http, "cancel", poll, restored.AccessToken);
            Check(cancelled.GetProperty("status").GetString() == "cancelled" && JsonElement.DeepEquals(cancelled, repeated),
                "취소 응답 유실 후 같은 결과 재전송");
            Check((await Post(http, "poll", poll, restored.AccessToken)).GetProperty("status").GetString() == "timeout", "취소 후 조회");
            clock.Now = clock.Now.AddMinutes(16);
            Check(sessions.Identify(restored.AccessToken) == null, "접근 만료");
            LoginSession refreshed = sessions.Refresh(restored.RefreshToken)!;
            await Post(http, "logout", new { }, refreshed.AccessToken);
            Check(sessions.Refresh(restored.RefreshToken) == null, "로그아웃");
            LoginSession recovered = await Social(http, sessions.Guest(), "google", "first", false, "ok");
            Check(recovered.Uid == a.Uid && recovered.AppleLinked, "Google 복구");
            await Post(http, "delete", new { }, recovered.AccessToken);
            Check(sessions.PendingRemoval().Any(row => row.Uid == a.Uid && row.AppleGrant == "protected"), "삭제 및 철회 대기");
            providers.DelayRevocation = true;
            using (AccountRemoval removal = ActivatorUtilities.CreateInstance<AccountRemoval>(app.Services))
            {
                await removal.CleanPendingAsync(CancellationToken.None);
                Check(sessions.PendingRemoval().Any(row => row.Uid == a.Uid && row.Apple == "second"), "철회 실패 시 연결 유지");
                LoginSession next = sessions.Guest();
                await Social(http, next, "apple", "second", true, "conflict");
                providers.DelayRevocation = false;
                await removal.CleanPendingAsync(CancellationToken.None);
                Check(!sessions.PendingRemoval().Any(row => row.Uid == a.Uid), "철회 성공 후 삭제 완료");
                await Social(http, next, "apple", "second", true, "ok");
            }
            await Social(http, sessions.Guest(), "google", "late", true, "ok");
            await VerifyRetry(http, clock, sessions, sessions.Guest());
            // 재발급과 만료가 같은 시각의 다른 UID를 지우거나 과거 토큰을 되살리지 않는다.
            LoginSession expired = sessions.Guest();
            LoginSession valid = sessions.Guest();
            clock.Now = clock.Now.AddMinutes(5);
            LoginSession active = sessions.Refresh(valid.RefreshToken)!;
            clock.Now = clock.Now.AddMinutes(10);
            sessions.PendingRemoval();
            Check(sessions.Identify(expired.AccessToken) == null && sessions.Identify(valid.AccessToken) == null &&
                sessions.Identify(active.AccessToken)?.Uid == valid.Uid, "만료·교체된 토큰만 제외");
            clock.Now = clock.Now.AddMinutes(-1);
            Check(sessions.Identify(expired.AccessToken) == null, "만료 목록 청소 후 과거 자격 부활 금지");
            await VerifyFileLock(http, root.FullName, sessions);
            VerifyMissingAccounts(app.Services, root.FullName);
            await DatabaseTests.RunAsync(app.Services);
            Console.WriteLine("인증 흐름 검사 통과");
        }
        finally
        {
            await app.StopAsync();
            root.Delete(true);
        }
    }
}
