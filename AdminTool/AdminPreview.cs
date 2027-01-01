namespace PuzzleGame.Server;

/// <summary>게임 세션이나 계정 정리 작업을 실행하지 않는 로컬 조회 전용 서버다.</summary>
internal static class AdminPreview
{
    /// <summary>게임 포트를 열지 않고 조회 전용 관리 포트와 실행 명령을 받는다.</summary>
    internal static async Task RunAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        builder.Services.AddSingleton<ProgressStorage>();
        AdminHost host = new AdminHost(builder, 7777, preview: true);
        await using WebApplication app = builder.Build();
        await app.Services.GetRequiredService<ProgressStorage>().CheckAsync();
        host.Attach(app);
        await app.RunAsync();
    }
}
