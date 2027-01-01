namespace PuzzleGame.Server;

/// <summary>이 컴퓨터의 Unity 클라이언트에 계정 조회 API를 제공한다.</summary>
internal static class Program
{
    /// <summary>실행 옵션 <paramref name="args"/>에서 로컬 포트를 읽고 HTTP 서버를 시작한다.</summary>
    public static async Task Main(string[] args)
    {
        if (args.Any(arg => arg.StartsWith("--admin-preview", StringComparison.OrdinalIgnoreCase)))
        {
            if (args is not ["--admin-preview"])
            {
                throw new InvalidOperationException("조회 전용 실행에는 --admin-preview만 지정하세요.");
            }
            await AdminPreview.RunAsync();
            return;
        }
        bool migrate = args.Length > 0 && args[0] is "--import-accounts" or "--import-db-auth";
        if (!migrate && args.Any(arg => arg is "--apply" or "--import-accounts" or "--import-db-auth"))
        {
            throw new InvalidOperationException("이전 명령을 먼저 지정하세요.");
        }
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(migrate ? [] : args);
        int port = builder.Configuration.GetValue("LocalPort", 7777);
        builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(port));
        AdminHost? admin = !migrate && builder.Configuration["Admin:Port"] != null ? new AdminHost(builder, port) : null;
        // Google 콜백의 일회용 인증 코드와 상태값이 요청 URL 로그에 남지 않게 한다.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        builder.Services.AddDataProtection();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ProgressStorage>();
        builder.Services.AddSingleton<IProviderLogin, ProviderLogin>();
        builder.Services.AddSingleton<GameSessions>();
        builder.Services.AddSingleton<SocialLogin>();
        builder.Services.AddHostedService<AccountRemoval>();
        builder.Services.AddSingleton<IAccountProfiles, LocalProfileStore>();
        builder.Services.AddSingleton<GameRules>();
        builder.Services.AddSingleton<S3ReplayStore>();
        builder.Services.AddSingleton<ProgressActions>();
        builder.Services.AddSingleton<AccountRouter>();

        await using WebApplication app = builder.Build();
        if (migrate)
        {
            await MigrateAsync(app, args);
            return;
        }
        await app.Services.GetRequiredService<ProgressStorage>().CheckAsync();
        app.Use(async (context, next) =>
        {
            try
            {
                await next(context);
            }
            catch (Exception error) when (!context.Response.HasStarted && error is Npgsql.NpgsqlException or TimeoutException)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            }
        });
        admin?.Attach(app);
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
        await app.RunAsync();
    }

    /// <summary><paramref name="app"/>의 게임 규칙과 DB만 초기화하고 <paramref name="args"/>에 지정한 저장 사본을 검증한다.</summary>
    private static async Task MigrateAsync(WebApplication app, string[] args)
    {
        try
        {
            if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--apply") || !Directory.Exists(args[1]))
            {
                throw new ArgumentException("이전할 서버 폴더와 적용 옵션을 확인하세요.");
            }
            ProgressStorage storage = app.Services.GetRequiredService<ProgressStorage>();
            await storage.CheckAsync();
            if (storage.Database == null)
            {
                throw new InvalidOperationException("PostgreSQL 연결이 필요합니다.");
            }
            GameRules rules = app.Services.GetRequiredService<GameRules>();
            if (args[0] == "--import-db-auth")
            {
                await LegacyDatabaseAuth.RunAsync(args[1], storage.Database, args.Length == 3);
            }
            else
            {
                await AccountMigration.RunAsync(args[1], storage.Database, rules.Stages, args.Length == 3);
            }
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"계정 이전 중단 ({error.GetType().Name}). 원본, 대상 DB 및 설정을 확인하세요.");
            Environment.ExitCode = 1;
        }
    }

    /// <summary>서버 프로세스의 응답 여부와 <paramref name="rules"/>가 읽은 게임 데이터 버전을 알린다.</summary>
    private static IResult Health(GameRules rules) => Results.Ok(new { status = "ok", dataVersion = rules.DataVersion });
}
