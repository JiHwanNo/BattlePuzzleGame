namespace PuzzleGame.Server;

/// <summary>이 컴퓨터의 Unity 클라이언트에 계정 조회 API를 제공한다.</summary>
internal static class Program
{
    /// <summary>실행 옵션 <paramref name="args"/>에서 로컬 포트를 읽고 HTTP 서버를 시작한다.</summary>
    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);
        int port = builder.Configuration.GetValue("LocalPort", 7777);
        builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(port));
        // Google 콜백의 일회용 인증 코드와 상태값이 요청 URL 로그에 남지 않게 한다.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        builder.Services.AddDataProtection();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IProviderLogin, ProviderLogin>();
        builder.Services.AddSingleton<GameSessions>();
        builder.Services.AddSingleton<SocialLogin>();
        builder.Services.AddHostedService<AccountRemoval>();
        builder.Services.AddSingleton<IAccountProfiles, LocalProfileStore>();
        builder.Services.AddSingleton<GameRules>();
        builder.Services.AddSingleton<S3ReplayStore>();
        builder.Services.AddSingleton<ProgressActions>();
        builder.Services.AddSingleton<AccountRouter>();

        WebApplication app = builder.Build();
        // 외부 키 설정 오류는 첫 계정 요청이 오기 전에 알린다.
        S3ReplayStore replays = app.Services.GetRequiredService<S3ReplayStore>();
        app.Logger.LogInformation("리플레이 모드 {Mode}", replays.Enabled ? "S3" : "Local");
        app.MapGet("/health", Health);
        SocialLogin.Map(app);
        foreach (string name in new[] { "identity", "session", "cards", "progress", "replays", "snapshot" })
        {
            app.MapGet("/user/" + name, (AccountRouter router, HttpRequest request) => router.Handle(request, name));
        }
        app.MapGet("/user/history", (AccountRouter router, HttpRequest request, int? offset, int? limit) =>
            router.Handle(request, "history", offset: offset, limit: limit));
        app.MapPost("/user/actions", (AccountRouter router, HttpRequest request, Command command) => router.Handle(request, "actions", command));
        app.Run();
    }

    /// <summary>서버 프로세스의 응답 여부와 <paramref name="rules"/>가 읽은 게임 데이터 버전을 알린다.</summary>
    private static IResult Health(GameRules rules) => Results.Ok(new { status = "ok", dataVersion = rules.DataVersion });
}
