using System.IO.Pipes;
using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace PuzzleGame.Server;

/// <summary>게임 세션이나 계정 정리 작업을 실행하지 않는 로컬 조회 전용 서버다.</summary>
internal sealed class AdminPreview
{
    private readonly IMemoryCache _tokens;
    private readonly object _gate = new object();

    /// <summary>조회 프로세스의 일회용 코드와 접속 권한을 <paramref name="tokens"/>에만 보관한다.</summary>
    private AdminPreview(IMemoryCache tokens)
    {
        _tokens = tokens;
    }

    /// <summary>게임 포트를 열지 않고 관리 포트와 현재 Windows 사용자 전용 실행 명령을 받는다.</summary>
    internal static async Task RunAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        builder.Services.AddSingleton<ProgressStorage>();
        using MemoryCache tokens = new MemoryCache(new MemoryCacheOptions());
        AdminPreview preview = new AdminPreview(tokens);
        AdminHost host = new AdminHost(builder, 7777, preview);
        await using WebApplication app = builder.Build();
        await app.Services.GetRequiredService<ProgressStorage>().CheckAsync();
        host.Attach(app);
        await app.StartAsync();
        try
        {
            await preview.ListenAsync(builder.Configuration.GetValue<int>("Admin:Port"), app.Lifetime.ApplicationStopping);
        }
        catch (OperationCanceledException) when (app.Lifetime.ApplicationStopping.IsCancellationRequested)
        {
            // 서버 종료로 대기 중인 실행 명령이 취소됐다.
        }
        finally
        {
            await app.StopAsync();
        }
    }

    /// <summary>같은 사용자의 명령에만 <paramref name="port"/> 전용 코드를 발급하고 <paramref name="cancellation"/>으로 대기를 종료한다.</summary>
    private async Task ListenAsync(int port, CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            await using NamedPipeServerStream pipe = new NamedPipeServerStream("BattlePuzzle.Admin." + port,
                PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.WaitForConnectionAsync(cancellation);
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                byte[] command = new byte[1];
                await pipe.ReadExactlyAsync(command, timeout.Token);
                if (command[0] == 0)
                {
                    return;
                }
                if (command[0] == 1)
                {
                    byte[] nonce = RandomNumberGenerator.GetBytes(32);
                    _tokens.Set("Bearer " + Convert.ToHexString(nonce), true, TimeSpan.FromMinutes(1));
                    await pipe.WriteAsync(nonce, timeout.Token);
                }
            }
            catch (Exception error) when (error is IOException or OperationCanceledException)
            {
                // 실행 명령이 중간에 닫혀도 기존 브라우저의 조회를 유지한다.
            }
        }
    }

    /// <summary>브라우저가 보낸 <paramref name="authorization"/>을 한 번만 소비하고 별도의 조회 권한을 발급한다.</summary>
    internal IResult Redeem(string authorization)
    {
        lock (_gate)
        {
            if (!_tokens.TryGetValue(authorization, out bool unused) || !unused)
            {
                return Results.Unauthorized();
            }
            _tokens.Remove(authorization);
        }
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _tokens.Set("Bearer " + token, false, TimeSpan.FromMinutes(30));
        return Results.Ok(new { token });
    }

    /// <summary><paramref name="authorization"/>이 교환을 마친 유효한 조회 권한인지 확인한다.</summary>
    internal bool Authorized(string authorization)
    {
        return _tokens.TryGetValue(authorization, out bool unused) && !unused;
    }
}
