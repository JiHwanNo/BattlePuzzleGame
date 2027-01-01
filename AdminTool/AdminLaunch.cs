using System.IO.Pipes;
using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace PuzzleGame.Server;

/// <summary>현재 Windows 사용자가 실행한 명령의 일회용 코드와 브라우저 권한을 프로세스 안에서만 관리한다.</summary>
internal sealed class AdminLaunch : BackgroundService
{
    private readonly IMemoryCache _tokens;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly int _port;
    private readonly bool _preview;
    private readonly object _gate = new object();

    /// <summary><paramref name="port"/>의 실행 명령을 <paramref name="lifetime"/>에 연결하고 <paramref name="tokens"/>에 등록한다.
    /// <paramref name="preview"/>일 때만 명령으로 종료할 수 있다.</summary>
    internal AdminLaunch(int port, bool preview, IMemoryCache tokens, IHostApplicationLifetime lifetime)
    {
        _port = port;
        _preview = preview;
        _tokens = tokens;
        _lifetime = lifetime;
    }

    /// <summary>HTTP 포트가 열리면 코드를 발급하고 <paramref name="cancellation"/>으로 실행 명령 대기를 끝낸다.</summary>
    protected override async Task ExecuteAsync(CancellationToken cancellation)
    {
        TaskCompletionSource ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration started = _lifetime.ApplicationStarted.Register(ready.SetResult);
        await ready.Task.WaitAsync(cancellation);
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                await using NamedPipeServerStream pipe = new NamedPipeServerStream("BattlePuzzle.Admin." + _port,
                    PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellation);
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                byte[] command = new byte[1];
                await pipe.ReadExactlyAsync(command, timeout.Token);
                if (_preview && command[0] == 0)
                {
                    _lifetime.StopApplication();
                    return;
                }
                if (command[0] == 1)
                {
                    byte[] nonce = RandomNumberGenerator.GetBytes(32);
                    _tokens.Set("Bearer " + Convert.ToHexString(nonce), true, TimeSpan.FromMinutes(1));
                    await pipe.WriteAsync(nonce, timeout.Token);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                // 파이프가 사용 중이거나 실행 창을 닫아도 게임 서버는 계속 처리한다.
                await Task.Delay(250, cancellation);
            }
        }
    }

    /// <summary>브라우저가 보낸 <paramref name="authorization"/>을 한 번만 소비하고 이 서버 전용 접속 권한을 발급한다.</summary>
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

    /// <summary><paramref name="authorization"/>이 교환을 마친 유효한 접속 권한인지 확인한다.</summary>
    internal bool Authorized(string authorization)
    {
        return _tokens.TryGetValue(authorization, out bool unused) && !unused;
    }

    /// <summary>브라우저에서 연결을 종료한 임시 권한 <paramref name="authorization"/>만 폐기한다.</summary>
    internal void Revoke(string authorization)
    {
        if (Authorized(authorization))
        {
            _tokens.Remove(authorization);
        }
    }
}
