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
        builder.Services.AddSingleton<LocalProfileStore>();

        WebApplication app = builder.Build();
        app.MapGet("/health", Health);
        app.MapGet("/user/identity", Identity);
        app.Run();
    }

    /// <summary>서버 프로세스의 응답 여부를 확인한다.</summary>
    private static IResult Health() => Results.Ok(new { status = "ok" });

    /// <summary><paramref name="store"/>에서 유효한 계정을 읽고 <paramref name="response"/>의 캐시를 막는다.</summary>
    private static async Task<IResult> Identity(LocalProfileStore store, HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        PlayerProfile? profile = await store.ReadAsync();
        if (profile == null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Ok(profile);
    }
}
