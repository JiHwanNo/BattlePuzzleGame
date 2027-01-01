namespace PuzzleGame.Server;

/// <summary>한 번만 사용할 브라우저 인증 요청을 게임 세션의 결과 조회와 연결한다.</summary>
internal sealed class SocialLogin
{
    /// <summary>제공자 검증을 끝내도 시작한 클라이언트가 결과를 요청하기 전에는 계정을 바꾸지 않는다.</summary>
    private sealed class Flow(SessionAccount owner, string provider, bool link, DateTimeOffset expires)
    {
        internal readonly SessionAccount Owner = owner;
        internal readonly string Provider = provider;
        internal readonly bool Link = link;
        internal DateTimeOffset Expires = expires;
        internal readonly string State = GameSessions.Token();
        internal bool Consumed;
        internal ProviderIdentity? Identity;
        internal string Status = "pending";
        internal string? Previous;
        internal LoginSession? Result;
    }

    /// <summary>기기 복귀 요청이다.</summary>
    private sealed record RefreshRequest(string RefreshToken);
    /// <summary>계정 연결 또는 기존 게임 계정 복구 요청이다.</summary>
    private sealed record StartRequest(string Provider, bool? Link);
    /// <summary>브라우저로 전달하지 않는 결과 조회용 난수다.</summary>
    private sealed record PollRequest(string PollToken);

    private readonly Dictionary<string, Flow> _flows = new Dictionary<string, Flow>();
    private readonly IProviderLogin _providers;
    private readonly GameSessions _sessions;
    private readonly TimeProvider _time;

    /// <summary><paramref name="sessions"/>의 인증 상태와 <paramref name="providers"/> 검증기, <paramref name="time"/>의 시각을 사용한다.</summary>
    public SocialLogin(GameSessions sessions, IProviderLogin providers, TimeProvider time)
    {
        _sessions = sessions;
        _providers = providers;
        _time = time;
    }

    /// <summary><paramref name="app"/>에 인증과 계정 관리 경로를 등록한다.</summary>
    internal static void Map(WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/auth");
        group.AddEndpointFilter(NoStore);
        group.MapPost("/guest", (GameSessions sessions) => Results.Ok(sessions.Guest()));
        group.MapPost("/refresh", (GameSessions sessions, RefreshRequest body) =>
            sessions.Refresh(body.RefreshToken) is LoginSession login ? Results.Ok(login) : Results.Unauthorized());
        group.MapPost("/logout", (GameSessions sessions, HttpRequest request) => sessions.End(GameSessions.Bearer(request), false));
        group.MapPost("/delete", (GameSessions sessions, HttpRequest request) => sessions.End(GameSessions.Bearer(request), true));
        group.MapPost("/start", (SocialLogin login, HttpRequest request, StartRequest body) => login.Start(request, body));
        group.MapPost("/poll", (SocialLogin login, HttpRequest request, PollRequest body) => login.Poll(request, body, false));
        group.MapPost("/cancel", (SocialLogin login, HttpRequest request, PollRequest body) => login.Poll(request, body, true));
        group.MapGet("/callback/google", (SocialLogin login, HttpRequest request) => login.CallbackAsync(request, "google"));
        group.MapPost("/callback/apple", (SocialLogin login, HttpRequest request) => login.CallbackAsync(request, "apple"));
    }

    /// <summary><paramref name="context"/>의 인증 응답 캐시를 막고 <paramref name="next"/>로 전달한다.</summary>
    private static async ValueTask<object?> NoStore(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        context.HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (context.HttpContext.Request.Headers.ContainsKey("X-Dev-UID"))
        {
            return Results.BadRequest();
        }
        try
        {
            return await next(context);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary><paramref name="request"/>의 로그인과 <paramref name="body"/>가 선택한 제공자를 결합한다.</summary>
    private IResult Start(HttpRequest request, StartRequest body)
    {
        SessionAccount? owner = _sessions.Identify(GameSessions.Bearer(request));
        if (owner == null)
        {
            return Results.Unauthorized();
        }
        if (body.Link is not bool link)
        {
            return Results.BadRequest();
        }
        if (body.Provider is not ("google" or "apple") || !_providers.IsConfigured(body.Provider))
        {
            return Results.StatusCode(503);
        }
        lock (_flows)
        {
            DateTimeOffset now = _time.GetUtcNow();
            foreach ((string key, Flow old) in _flows)
            {
                if (old.Expires <= now || (old.Result == null && old.Owner.Uid == owner.Uid))
                {
                    _flows.Remove(key);
                }
            }
            Flow flow = new Flow(owner, body.Provider, link, now.AddMinutes(5));
            string pollToken = GameSessions.Token();
            string url = _providers.Start(flow.Provider, flow.State);
            _flows.Add(pollToken, flow);
            return Results.Ok(new { url, pollToken });
        }
    }

    /// <summary><paramref name="provider"/>가 돌려준 <paramref name="request"/>의 상태값을 한 번만 소비하고 서버에서 코드를 교환한다.</summary>
    private async Task<IResult> CallbackAsync(HttpRequest request, string provider)
    {
        string state;
        string code;
        if (provider == "apple")
        {
            if (!request.HasFormContentType)
            {
                return Results.BadRequest();
            }
            IFormCollection form = await request.ReadFormAsync();
            state = form["state"].ToString();
            code = form["code"].ToString();
        }
        else
        {
            state = request.Query["state"].ToString();
            code = request.Query["code"].ToString();
        }
        Flow? flow;
        lock (_flows)
        {
            flow = _flows.Values.FirstOrDefault(row => row.State == state && row.Provider == provider);
            if (flow == null || flow.Consumed || flow.Expires <= _time.GetUtcNow())
            {
                return Results.BadRequest();
            }
            flow.Consumed = true;
        }
        ProviderIdentity? identity = null;
        string status = "cancelled";
        if (!string.IsNullOrWhiteSpace(code))
        {
            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            try
            {
                identity = await _providers.ExchangeAsync(provider, code, state, timeout.Token);
                status = "unavailable";
            }
            catch (Exception error) when (error is InvalidOperationException or OperationCanceledException or HttpRequestException)
            {
                status = "unavailable";
            }
        }
        lock (_flows)
        {
            if (identity == null || string.IsNullOrWhiteSpace(identity.Subject))
            {
                flow.Status = status;
            }
            else
            {
                flow.Identity = identity;
            }
        }
        return Results.Text("게임으로 돌아가 결과를 확인하세요. Return to the game to continue.");
    }

    /// <summary><paramref name="request"/>가 시작한 <paramref name="body"/>의 결과만 반환한다. <paramref name="cancel"/>이면 대기를 중단한다.</summary>
    private IResult Poll(HttpRequest request, PollRequest body, bool cancel)
    {
        string? bearer = GameSessions.Bearer(request);
        if (bearer == null || string.IsNullOrEmpty(body.PollToken))
        {
            return Results.Unauthorized();
        }
        lock (_flows)
        {
            if (!_flows.TryGetValue(body.PollToken, out Flow? flow) || flow.Expires <= _time.GetUtcNow())
            {
                return Results.Ok(new { status = "timeout" });
            }
            // 응답을 잃으면 원래 토큰으로 같은 결과만 재조회할 수 있다.
            if (flow.Result != null)
            {
                if (flow.Previous != bearer || _sessions.Identify(flow.Result.AccessToken) == null)
                {
                    return Results.Unauthorized();
                }
                return Results.Ok(new { status = "ok", session = flow.Result });
            }
            if (flow.Previous != null)
            {
                // 취소 응답을 잃은 원래 요청만 취소 결과를 다시 받는다.
                string status = cancel && flow.Previous == bearer ? "cancelled" : "timeout";
                return Results.Ok(new { status });
            }
            SessionAccount? owner = _sessions.Identify(bearer);
            if (owner == null || owner.Uid != flow.Owner.Uid || owner.RefreshHash != flow.Owner.RefreshHash)
            {
                return Results.Unauthorized();
            }
            if (cancel)
            {
                flow.Consumed = true;
                flow.Previous = bearer;
                flow.Expires = _time.GetUtcNow().AddMinutes(5);
                return Results.Ok(new { status = "cancelled" });
            }
            if (flow.Status != "pending")
            {
                _flows.Remove(body.PollToken);
                return Results.Ok(new { status = flow.Status });
            }
            if (flow.Identity == null)
            {
                return Results.Ok(new { status = "pending" });
            }
            try
            {
                flow.Result = _sessions.Complete(owner, flow.Provider, flow.Identity, flow.Link);
            }
            catch (InvalidOperationException error) when (error.Message is "conflict" or "not_linked" or "cancelled")
            {
                _flows.Remove(body.PollToken);
                return Results.Ok(new { status = error.Message });
            }
            if (flow.Result == null)
            {
                return Results.Ok(new { status = "pending" });
            }
            // 브라우저 만료 직전 확정한 결과도 응답 유실 후 같은 요청으로 다시 받을 수 있다.
            flow.Expires = _time.GetUtcNow().AddMinutes(5);
            flow.Previous = bearer;
            return Results.Ok(new { status = "ok", session = flow.Result });
        }
    }
}
