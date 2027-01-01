using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;

namespace PuzzleGame.Server;

/// <summary>관리 화면은 전용 IPv4 루프백 포트에서만 제공한다. 게임 라우터와 관리 라우터는 서로 호출할 수 없다.</summary>
internal sealed class AdminHost
{
    private readonly int _port;
    private readonly string _actor;
    private readonly string _environment;
    private readonly byte[]? _authorization;
    private readonly bool _preview;

    /// <summary><paramref name="builder"/>에서 관리자 키와 포트를 검증하고 게임 포트 <paramref name="gamePort"/>와 분리한다.
    /// <paramref name="preview"/>를 켜면 로그인과 조회만 허용한다.</summary>
    internal AdminHost(WebApplicationBuilder builder, int gamePort, bool preview = false)
    {
        _preview = preview;
        IConfiguration settings = builder.Configuration.GetSection("Admin");
        _port = settings.GetValue<int>("Port");
        _actor = settings["Actor"]?.Trim() ?? "";
        _environment = settings["Environment"]?.Trim() ?? "";
        if (_port is < 1024 or > 65535 || _port == gamePort || _actor.Length is < 1 or > 64 ||
            _environment.Length is < 1 or > 40)
        {
            throw new InvalidOperationException("관리자 포트, 담당자, 환경 이름을 확인하세요.");
        }
        if (!preview)
        {
            string key = settings["Key"] ?? "";
            if (key.Length is < 43 or > 128 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
            {
                throw new InvalidOperationException("관리자 32바이트 이상 난수 키 설정을 확인하세요.");
            }
            _authorization = Encoding.ASCII.GetBytes("Bearer " + key);
        }
        if (preview || (OperatingSystem.IsWindows() && settings.GetValue<bool>("EnableLauncher")))
        {
            builder.Services.AddMemoryCache();
            builder.Services.AddSingleton(services => new AdminLaunch(_port, preview,
                services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>(),
                services.GetRequiredService<IHostApplicationLifetime>()));
            builder.Services.AddHostedService(services => services.GetRequiredService<AdminLaunch>());
        }
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, _port));
    }

    /// <summary>관리 포트에서 들어온 요청만 <paramref name="app"/>의 공용 계정 서비스에 연결한다.</summary>
    internal void Attach(WebApplication app)
    {
        NpgsqlDataSource database = app.Services.GetRequiredService<ProgressStorage>().Database
            ?? throw new InvalidOperationException("계정 관리는 PostgreSQL 모드에서만 사용할 수 있습니다.");
        app.Use(async (context, next) =>
        {
            if (context.Connection.LocalPort == _port)
            {
                await ServeAsync(context, database);
            }
            else
            {
                await next(context);
            }
        });
    }

    /// <summary><paramref name="context"/>의 접근 경계를 검증한 뒤 <paramref name="database"/> 전용 작업만 처리한다.</summary>
    private async Task ServeAsync(HttpContext context, NpgsqlDataSource database)
    {
        HttpRequest request = context.Request;
        string host = "127.0.0.1:" + _port;
        IHeaderDictionary headers = context.Response.Headers;
        headers.CacheControl = "no-store";
        headers["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; object-src 'none'";
        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        if (!IPAddress.Loopback.Equals(context.Connection.RemoteIpAddress) || request.Host.Value != host ||
            request.Headers.ContainsKey("Forwarded") || request.Headers.Keys.Any(name => name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)) ||
            (request.Headers.ContainsKey("Origin") && request.Headers.Origin.ToString() != "http://" + host))
        {
            context.Response.StatusCode = 403;
            return;
        }
        IHttpMaxRequestBodySizeFeature? max = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (max != null && !max.IsReadOnly)
        {
            max.MaxRequestBodySize = 4096;
        }
        try
        {
            IResult response = await DispatchAsync(request, database);
            await response.ExecuteAsync(context);
        }
        catch (Exception error) when (error is JsonException or BadHttpRequestException or InvalidDataException or NpgsqlException or TimeoutException)
        {
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = error is JsonException or BadHttpRequestException ? 400 : 503;
            }
        }
    }

    /// <summary>공개 화면 파일 외에는 인증한 <paramref name="request"/>만 <paramref name="database"/>에 접근시킨다.</summary>
    private async Task<IResult> DispatchAsync(HttpRequest request, NpgsqlDataSource database)
    {
        string? path = request.Path.Value;
        if (HttpMethods.IsGet(request.Method) && path is "/" or "/admin.js" or "/history.js" or "/admin.css")
        {
            string file = path == "/" ? "index.html" : path[1..];
            Stream? content = typeof(AdminHost).Assembly.GetManifestResourceStream("AdminTool." + file);
            if (_preview && path == "/" && content != null)
            {
                using StreamReader template = new StreamReader(content);
                string html = await template.ReadToEndAsync(request.HttpContext.RequestAborted);
                return Results.Content(html.Replace("<body>", "<body data-preview>"), "text/html", Encoding.UTF8);
            }
            string type = path == "/" ? "text/html" : path == "/admin.css" ? "text/css" : "text/javascript";
            return content == null ? Results.NotFound() : Results.Stream(content, type + "; charset=utf-8");
        }
        string supplied = request.Headers.Authorization.ToString();
        IServiceProvider services = request.HttpContext.RequestServices;
        AdminLaunch? launcher = services.GetService<AdminLaunch>();
        if (launcher != null && HttpMethods.IsPost(request.Method))
        {
            if (path == "/admin/launch")
            {
                return launcher.Redeem(supplied);
            }
            if (path == "/admin/logout")
            {
                launcher.Revoke(supplied);
                return Results.NoContent();
            }
        }
        if (_preview && !HttpMethods.IsGet(request.Method))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }
        bool authorized = launcher?.Authorized(supplied) == true ||
            (_authorization != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), _authorization));
        if (!authorized)
        {
            return Results.Unauthorized();
        }
        GameSessions? sessions = _preview ? null : services.GetRequiredService<GameSessions>();
        if (HttpMethods.IsGet(request.Method))
        {
            const string accountPrefix = "/admin/accounts/";
            if (path != null && path.StartsWith(accountPrefix, StringComparison.Ordinal))
            {
                string[] parts = path[accountPrefix.Length..].Split('/');
                string uid = parts[0];
                if (uid.Length is < 1 or > 64 || uid.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')))
                {
                    return Results.BadRequest();
                }
                return parts switch
                {
                    [_] => await AdminAccounts.SummaryAsync(database, uid, sessions, request.HttpContext.RequestAborted),
                    [_, "history"] => await AdminHistory.ReadAsync(database, request, uid, null),
                    [_, "receipts", string id] => await AdminHistory.ReadAsync(database, request, uid, id),
                    _ => Results.BadRequest()
                };
            }
            return path switch
            {
                "/admin/accounts" => await AdminAccounts.ListAsync(database, request, sessions, _environment),
                "/admin/audit" => await AdminAccounts.HistoryAsync(database),
                _ => Results.NotFound()
            };
        }
        if (sessions == null || path != "/admin/delete" || !HttpMethods.IsPost(request.Method) || !request.HasJsonContentType())
        {
            return Results.BadRequest();
        }
        AdminDelete? body = await request.ReadFromJsonAsync<AdminDelete>();
        if (body == null || string.IsNullOrWhiteSpace(body.Uid) || body.Uid.Length > 64 || body.ConfirmUid != body.Uid ||
            body.Version < 1 || body.Revision < 0 || body.Reason == null || body.Reason.Trim().EnumerateRunes().Count() is < 2 or > 120 ||
            body.Reason.Any(char.IsControl))
        {
            return Results.BadRequest();
        }
        AccountLocation? account = await services.GetRequiredService<IAccountProfiles>().ReadAsync(body.Uid);
        if (account == null)
        {
            return Results.StatusCode(503);
        }
        int status = sessions.DeleteByAdmin(body, _actor, services.GetRequiredService<AccountRouter>(), account.Directory);
        return status == 202 ? Results.Json(new { ok = true }, statusCode: 202) : Results.StatusCode(status);
    }
}
