using System.Text.Json;
using Amazon.Runtime;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>한 계정의 요청을 순차 처리하고 변경된 저장 영역을 함께 확정한다.</summary>
internal sealed class AccountStore
{
    // 저장 형식과 달리 응답에는 읽기 전용 익명 타입의 속성도 포함한다.
    private static readonly JsonSerializerOptions SnapshotFields = new JsonSerializerOptions { IncludeFields = true };
    private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
    private readonly IAccountProfiles _profiles;
    private readonly ProgressStorage _storage;
    private readonly Dictionary<PuzzleType, string?> _nextPage = new Dictionary<PuzzleType, string?>();
    private readonly ProgressActions _actions;
    private readonly GameRules _rules;
    private readonly S3ReplayStore _replays;
    private ReplayMatch? _offer;
    private PuzzleType _offeredTutorial;
    private string? _offeredTo;
    private long _offerUntil;
    private string? _offerId;
    private long _matchGeneration;
    private readonly string _path;
    private readonly HistoryArchive _history;
    private readonly ILogger<AccountStore> _log;
    private AccountFiles? _lastDefense;

    /// <summary><paramref name="directory"/>의 저장 경로에 <paramref name="profiles"/> 기본 정보, <paramref name="actions"/> 처리기,
    /// <paramref name="rules"/> 게임 규칙, <paramref name="storage"/> 진행 저장소, <paramref name="log"/>와 <paramref name="replays"/> 저장소를 연결한다.</summary>
    internal AccountStore(string directory, IAccountProfiles profiles, ProgressActions actions, GameRules rules,
        ILogger<AccountStore> log, S3ReplayStore replays, ProgressStorage storage)
    {
        _storage = storage;
        _path = Path.Combine(directory, "progress.json");
        _history = new HistoryArchive(Path.Combine(directory, "History"));
        _profiles = profiles;
        _actions = actions;
        _rules = rules;
        _replays = replays;
        _log = log;
    }

    /// <summary><paramref name="profile"/>의 <paramref name="request"/>를 <paramref name="name"/>으로 조회하고 <paramref name="command"/> 변경을 순차 처리한다.
    /// 이력은 <paramref name="offset"/>부터 <paramref name="limit"/>건까지 읽는다.</summary>
    internal async Task<IResult> Handle(PlayerProfile profile, HttpRequest request, string name, Command? command, int? offset, int? limit)
    {
        // 조회 중 두 번의 변경으로 같은 파일 번호를 재사용하지 않도록 읽기도 보호한다.
        await _gate.WaitAsync(request.HttpContext.RequestAborted);
        try
        {
            IProgressSession? files = command == null ? null : TakeDefenseState(command);
            if (files == null)
            {
                files = _storage.Open(profile, _path, _history);
                await files.LoadAsync(command == null ? name : null);
            }
            Account? account = files.State;
            if (account != null && account.Uid != profile.Uid)
            {
                return Results.StatusCode(503);
            }
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (command == null)
            {
                if (name == "replays" && request.Query["match"] == "1" && account != null)
                {
                    return await MatchAsync(account, profile, now, request.Query["preview"] == "1", request.HttpContext.RequestAborted);
                }
                if (name == "history" && account != null)
                {
                    List<History> events = await files.ReadHistoryAsync(offset.GetValueOrDefault(), limit.GetValueOrDefault(int.MaxValue));
                    return Results.Ok(new { account.Revision, events });
                }
                return Read(name, account, profile, now, request);
            }
            return await Commit(command, profile, files, now, request.HttpContext.RequestAborted);
        }
        catch (Exception error) when (error is AmazonServiceException or AmazonClientException or HttpRequestException or OperationCanceledException)
        {
            _log.LogWarning("S3 리플레이 요청 실패 {Type} {Code}", error.GetType().Name, (error as AmazonServiceException)?.ErrorCode);
            return Results.StatusCode(503);
        }
        catch (Exception error) when (error is ProgressConflictException or Npgsql.NpgsqlException or TimeoutException or IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
        {
            _log.LogWarning("진행도 저장소 오류 {Type}", error.GetType().Name);
            return Results.StatusCode(503);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>로비 선조회는 참여 후의 시즌만 계산한다. 실제 가입과 비용 차감은 입장 시 확정한다.</summary>
    private async Task<IResult> MatchAsync(Account account, PlayerProfile profile, long now, bool preview, CancellationToken cancellation)
    {
        long generation = ++_matchGeneration;
        _offer = null;
        _offeredTutorial = PuzzleType.None;
        _offerId = null;
        BattleLeague? league = preview ? BattleLeague.At(account.League, now).Participate(account) : account.League;
        string practice;
        int? target = null;
        bool cpu = true;
        if (league?.InTutorial == true)
        {
            _offeredTutorial = league.TutorialMode;
            _offeredTo = account.Uid;
            _offerUntil = Math.Min(now + 300, league.Current.EndUtc);
            _offerId = preview ? Guid.NewGuid().ToString("N") : null;
            return Results.Ok(new
            {
                account.Revision, records = Array.Empty<string>(), opponent = (object?)null,
                offerId = _offerId, expiresUtc = _offerUntil,
                league = new { league.Current, tutorialGames = league.TutorialGames(account), league.TutorialMode }
            });
        }
        if (league?.Current.Placing == true)
        {
            practice = _rules.Matches.DrawPlacement(account.Uid, league, out int score);
            target = score;
        }
        else
        {
            practice = _rules.Matches.Draw(account.Uid, _replays.Enabled ? [] : account.Records, out cpu);
        }
        int? points = league?.Current.Placed == true ? league.Current.Points : null;
        if (preview && cpu && points.HasValue)
        {
            practice = _rules.Matches.ForLeague(practice, league!);
        }
        ReplayMatch? match = null;
        if (_replays.Enabled && account.HasCompletedBattle)
        {
            PuzzleType mode = GameRules.Parse(practice).RecordedPuzzleType;
            string? page = _nextPage.GetValueOrDefault(mode);
            // 원격 조회 중에는 다른 계정 조회와 전장 저장을 허용한다. 바깥 finally와 잠금 짝을 맞춘다.
            _gate.Release();
            try
            {
                (match, page) = await _replays.DrawAsync(account.Uid, mode, page, cancellation, target, points);
            }
            finally
            {
                await _gate.WaitAsync();
            }
            cancellation.ThrowIfCancellationRequested();
            AccountLocation? current = await _profiles.ReadAsync(account.Uid);
            if (generation != _matchGeneration || current == null || current.Profile.Uid != account.Uid ||
                current.Directory != Path.GetDirectoryName(_path))
            {
                return Results.Conflict();
            }
            // 무효가 된 조회는 새 매칭의 탐색 위치를 덮어쓰지 않는다.
            _nextPage[mode] = page;
            now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }
        _offerUntil = Math.Min(now + 300, league?.Current.EndUtc ?? long.MaxValue);
        if (now >= _offerUntil)
        {
            return Results.Conflict();
        }
        match ??= cpu ? new ReplayMatch(practice, GameText.Get("en", "match.cpu"), null, false)
            : new ReplayMatch(practice, profile.Nickname, account.Rank(profile, now), true);
        _offer = match;
        _offeredTo = account.Uid;
        if (preview)
        {
            _offerId = Guid.NewGuid().ToString("N");
            return Results.Ok(new
            {
                account.Revision, records = new[] { match.Record }, offerId = _offerId, expiresUtc = _offerUntil,
                league = new { league!.Current, tutorialGames = league.TutorialGames(account) },
                opponent = new { match.Nickname, match.LeagueRank }
            });
        }
        return Results.Ok(new
        {
            account.Revision, records = new[] { match.Record },
            opponent = new { match.Nickname, match.LeagueRank }
        });
    }

    /// <summary>기본 정보 <paramref name="profile"/>와 진행도 <paramref name="account"/>에서 <paramref name="name"/>의 항목만 <paramref name="now"/> 기준으로 읽는다.
    /// <paramref name="request"/>의 조회 조건과 개발 계정의 저장소 구분을 확인한다.</summary>
    private IResult Read(string name, Account? account, PlayerProfile profile, long now, HttpRequest request)
    {
        IQueryCollection query = request.Query;
        if (name == "identity")
        {
            IdentityResponse identity = account?.Identity(profile, now) ??
                new IdentityResponse(profile.Uid, profile.Nickname, profile.FreeGold, profile.PaidGold,
                    profile.FreeDia, profile.PaidDia, PlayerLives.Capacity, 0, 0, now, 0, profile.LeagueRank);
            // 같은 로컬 주소로 번갈아 실행하는 파일 서버와 개발 DB의 대기 요청을 구분한다.
            if (_storage.Database != null && !request.Headers.ContainsKey("Authorization"))
            {
                identity = identity with { LocalStore = "db" };
            }
            return Results.Ok(identity);
        }
        if (account == null)
        {
            return Results.Conflict();
        }
        if (name == "session")
        {
            // 접속 확인은 이력과 변경 번호, 미확정 전투를 건드리지 않는다.
            return Results.Ok(new
            {
                account.Uid, account.Revision, _rules.DataVersion, serverUtc = now,
                idleWaves = _actions.IdleBalance(account, now).Waves
            });
        }
        if (name == "replays")
        {
            return Results.Ok(new { account.Revision, account.Records });
        }
        long revision = account.Revision;
        bool motion = account.Motion;
        LobbyDefenseBoard.Progress board = account.Board;
        // 외부 필드는 camelCase, Unity가 읽는 모델 내부는 PascalCase로 유지한다.
        object inventory = new { board.Cards, board.CardPoints, board.AllCardPoint, board.Potions, board.Potions30, board.Potions50, board.Potions100, board.RecoveryVersion };
        if (name == "cards")
        {
            return Results.Json(new { revision, inventory }, SnapshotFields);
        }
        object defense = new
        {
            board.Version, board.BoardWidth, board.BoardHeight, board.Sprouts, board.Monsters, IdleWaves = _actions.IdleBalance(account, now).Waves, board.IdleWaveSeconds,
            board.IdleTime, board.IdleSpawned, board.IdleLastSpawnTime, board.Stage,
            board.Spawned, board.Escaped, board.StageTime, board.BlockadeStartSecond, board.HasWaveProgress, board.LastSpawnTime,
            board.HighestClearedStage, board.AwardedGold, board.AwardedPotions, board.Result, board.Seconds, board.Started
        };
        return name switch
        {
            "progress" => Results.Json(new { revision, motion, defense }, SnapshotFields),
            "snapshot" when query["replays"] == "0" => Results.Json(new { revision, inventory, motion, defense }, SnapshotFields),
            "snapshot" => Results.Json(new { revision, inventory, motion, defense, records = account.Records }, SnapshotFields),
            _ => Results.NotFound()
        };
    }

    /// <summary>쓰기 잠금 안에서 <paramref name="command"/>가 연속 전투 요청이면 직전에 저장한 계정을 한 번만 넘긴다.</summary>
    private AccountFiles? TakeDefenseState(Command command)
    {
        // 다음 판정 중 거부되거나 저장에 실패해도 변경된 사본을 다시 쓰지 않는다.
        AccountFiles? saved = _lastDefense;
        _lastDefense = null;
        if (saved?.State == null || command.DefenseSeconds <= 0 || saved.State.Revision != command.Revision ||
            saved.State.Uid != command.Uid || !saved.Unchanged())
        {
            return null;
        }
        return saved;
    }

    /// <summary><paramref name="cmd"/>를 <paramref name="profile"/>의 <paramref name="files"/> 사본에 적용하고 <paramref name="now"/> 기준으로 한 번만 확정한다.
    /// <paramref name="requestAborted"/>는 확정 후 게시 재시도에만 적용한다.</summary>
    private async Task<IResult> Commit(Command cmd, PlayerProfile profile, IProgressSession files, long now, CancellationToken requestAborted)
    {
        Account? account = files.State;
        if (cmd.Uid != profile.Uid || !Guid.TryParseExact(cmd.RequestId, "N", out Guid requestId) || string.IsNullOrEmpty(cmd.Kind))
        {
            return Results.BadRequest();
        }
        ActionReceipt? previous = account == null ? null : await files.FindReceiptAsync(requestId);
        if (previous != null)
        {
            previous.Validate(profile.Uid, requestId, account!.Revision);
            if (previous.Digest != ActionReceipt.Fingerprint(cmd))
            {
                return Results.Conflict();
            }
            if (previous.Revision == account.Revision)
            {
                await PublishPendingAsync(files, account, requestAborted, replaying: true);
            }
            return previous.Replay(account.Revision);
        }
        if (account?.Pack != null && (cmd.Kind is "open" or "lobby" || CardPack.IsCommand(cmd.Kind)) && !account.Pack.TryRestore())
        {
            return Results.UnprocessableEntity();
        }
        // 영수증 보관 기능 이전의 확정본에서는 마지막 행동만 검증할 수 있다.
        if (account != null && account.LastRequest == cmd.RequestId)
        {
            if (account.LastKind != cmd.Kind || account.Revision != cmd.Revision + 1)
            {
                return Results.Conflict();
            }
            bool hasOption = cmd.Kind is "upgrade" or "salvage" or "fuse" or "skin" or "shop";
            bool differentSelection = (CardPack.IsCommand(cmd.Kind) || cmd.Kind is "heal" or "leagueClaim" or "place" or "move" or "recall" || hasOption) &&
                (account.LastFirst != cmd.First || account.LastSecond != cmd.Second);
            if (account.LastDefenseSeconds != cmd.DefenseSeconds || differentSelection ||
                (hasOption && account.LastOption != cmd.Option) || (cmd.Kind == "skin" && account.LastSkinPrice != cmd.SkinPrice))
            {
                return Results.Conflict();
            }
            await PublishPendingAsync(files, account, requestAborted, replaying: true);
            return Results.Ok(Receipt(account, profile, now));
        }
        // 클라이언트가 다른 게임 데이터로 예측한 행동은 판정하지 않고 데이터부터 맞추게 한다. 이미 확정한 요청의 재전송은 위에서 그대로 답한다.
        if (cmd.Data != _rules.DataVersion)
        {
            return Results.StatusCode(412);
        }
        if (cmd.Revision != (account?.Revision ?? 0) || (account == null && cmd.Kind != "open"))
        {
            return Results.Conflict();
        }
        try
        {
            if (account == null)
            {
                account = _actions.Create(profile, cmd, now);
            }
            else if (!string.IsNullOrEmpty(cmd.LegacyBoard) || cmd.LegacyRecords?.Length > 0)
            {
                return Results.BadRequest();
            }
            // 전장을 만들지 않는 첫 요청도 이관 전에 구형 좌표와 카드 번호를 검증한다.
            else if (files.IsLegacy && (cmd.Kind is "heartbeat" or "shop" or "skin" || CardPack.IsCommand(cmd.Kind)) &&
                !account.Board.TryRestoreLayout(_rules.Stages))
            {
                return Results.UnprocessableEntity();
            }
            if (!files.IsLegacy && ProgressActions.TryCheckSession(account, cmd, now))
            {
                return Results.Ok(Receipt(account, profile, now));
            }
            ReplayMatch? selected = null;
            bool guided = account.League?.Current.Placing == true || account.League?.InTutorial == true;
            bool preview = !string.IsNullOrEmpty(cmd.OfferId);
            if (cmd.Kind == "enter" && (preview || _replays.Enabled || guided))
            {
                if (preview || guided || account.HasCompletedBattle || !string.IsNullOrEmpty(cmd.Opponent))
                {
                    if (_offerId != (preview ? cmd.OfferId : null) || _offeredTo != account.Uid || now >= _offerUntil)
                    {
                        return Results.UnprocessableEntity();
                    }
                    if (_offeredTutorial != PuzzleType.None)
                    {
                        BattleLeague? league = preview ? BattleLeague.At(account.League, now).Participate(account) : account.League;
                        if (!string.IsNullOrEmpty(cmd.Opponent) || league?.TutorialMode != _offeredTutorial)
                        {
                            return Results.UnprocessableEntity();
                        }
                    }
                    else if (_offer == null || GameRules.Parse(_offer.Record).ComputeInputHash() != cmd.Opponent)
                    {
                        return Results.UnprocessableEntity();
                    }
                    selected = _offer;
                }
            }
            if (!_actions.Apply(account, cmd, now, selected))
            {
                return Results.UnprocessableEntity();
            }
        }
        catch (Exception error) when (error is InvalidDataException or JsonException or ArgumentException or OverflowException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            _log.LogWarning("진행 요청 거부 {Type}", error.GetType().Name);
            return Results.UnprocessableEntity();
        }
        if (cmd.Kind == "open" && !account.HasCompletedBattle && account.HistoryPages > 0)
        {
            account.HasCompletedBattle = await _history.HasBattleAsync(account);
        }
        if (cmd.Kind == "finish" && await files.ContainsRecordAsync(account.Events[^1].RecordId!))
        {
            return Results.UnprocessableEntity();
        }
        ReplayPublication[] pending = files.PendingReplays;
        if (pending.Length > 0 && cmd.Kind is "open" or "finish")
        {
            // 호환되지 않거나 같은 모드의 새 완주로 교체된 기록은 뒤늦게 게시하지 않는다.
            HashSet<string> retained = account.Records.Select(text => GameRules.Parse(text).recordId).ToHashSet(StringComparer.Ordinal);
            pending = Array.FindAll(pending, item => retained.Contains(item.RecordId));
        }
        if (cmd.Kind == "finish" && _replays.Enabled && !account.TutorialRound)
        {
            pending = [_replays.PreparePublication(account, profile, now), .. pending];
        }
        JsonElement response = JsonSerializer.SerializeToElement(Receipt(account, profile, now), JsonSerializerOptions.Web);
        ActionReceipt receipt = new ActionReceipt(requestId, account.Revision, ActionReceipt.Fingerprint(cmd), response);
        try
        {
            await files.SaveAsync(account, pending, receipt);
        }
        catch (Exception error) when (error is ProgressConflictException or Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            // 다른 처리기가 같은 요청을 먼저 확정한 경우에만 저장된 결과를 반환한다.
            IProgressSession current = _storage.Open(profile, _path, _history);
            await current.LoadAsync("identity");
            ActionReceipt? savedReceipt = await current.FindReceiptAsync(requestId);
            if (current.State == null || savedReceipt == null)
            {
                return Results.Conflict();
            }
            savedReceipt.Validate(profile.Uid, requestId, current.State.Revision);
            return savedReceipt.Digest == receipt.Digest ? savedReceipt.Replay(current.State.Revision) : Results.Conflict();
        }
        if (cmd.Kind is "enter" or "open" or "lobby" or "leagueJoin" or "finish" or "retry")
        {
            ++_matchGeneration;
            _offerId = null;
            _offer = null;
            _offeredTutorial = PuzzleType.None;
        }
        await PublishPendingAsync(files, account, requestAborted);
        if (cmd.DefenseSeconds > 0 && files is AccountFiles saved)
        {
            saved.RememberFiles();
            _lastDefense = saved;
        }
        return Results.Ok(response);
    }

    /// <summary><paramref name="files"/>에 확정된 <paramref name="account"/>의 이번 완주를 게시하고 재접속 때 남은 모드도 재시도한다.
    /// <paramref name="replaying"/>이면 기존 영수증을 반환하고 <paramref name="requestAborted"/>로 게시 재시도를 중단한다.</summary>
    private async Task PublishPendingAsync(IProgressSession files, Account account, CancellationToken requestAborted, bool replaying = false)
    {
        bool reconnect = account.LastKind == "open";
        if (files.PendingReplays.Length == 0 || !_replays.Enabled ||
            (!reconnect && (account.LastKind != "finish" || account.TutorialRound)))
        {
            return;
        }
        // 재접속과 영수증 재전송에서는 모든 PUT이 같은 제한 시간을 공유한다. 미완료 건은 다음 접속 때 다시 시도한다.
        bool retry = reconnect || replaying;
        using CancellationTokenSource timeout = retry
            ? CancellationTokenSource.CreateLinkedTokenSource(requestAborted)
            : new CancellationTokenSource();
        timeout.CancelAfter(TimeSpan.FromSeconds(retry ? 2 : 7));
        int count = reconnect ? account.Records.Length : 1;
        for (int i = 0; i < count && files.PendingReplays.Length > 0 && !timeout.IsCancellationRequested; i++)
        {
            string record = account.Records[i];
            ReplayData replay = GameRules.Parse(record);
            ReplayPublication? publication = Array.Find(files.PendingReplays, item => item.RecordId == replay.recordId);
            if (publication == null || !_replays.CanPublish(publication))
            {
                continue;
            }
            try
            {
                await _replays.UploadAsync(account.Uid, replay.RecordedPuzzleType, record, publication, timeout.Token);
            }
            catch (Exception error) when (retry && error is AmazonServiceException or AmazonClientException or HttpRequestException or OperationCanceledException)
            {
                _log.LogWarning("S3 게시 재시도 보류 {Type}", error.GetType().Name);
                break;
            }
            await files.MarkPublishedAsync(publication);
        }
    }

    /// <summary><paramref name="value"/>를 임시 파일에 모두 쓴 뒤 <paramref name="path"/>를 한 번에 교체한다.</summary>
    internal static async Task WriteAsync<T>(string path, T value)
    {
        string temp = path + ".next";
        await File.WriteAllBytesAsync(temp, JsonSerializer.SerializeToUtf8Bytes(value, GameRules.Fields));
        File.Move(temp, path, true);
    }

    /// <summary>시즌이 바뀌어도 <paramref name="account"/>의 성적과 같은 규칙을 한 응답으로 전달한다.</summary>
    private static bool IncludesLeague(Account account) => account.League != null &&
        account.LastKind is "open" or "lobby" or "enter" or "finish" or "resume" or "leagueJoin" or "leagueClaim" or "heartbeat";

    /// <summary>처리한 <paramref name="account"/>의 거래와 <paramref name="profile"/> 기본 정보를 <paramref name="now"/> 시각에 동기화한다.</summary>
    private object Receipt(Account account, PlayerProfile profile, long now) => new
    {
        user = account.Identity(profile, now), latestRevision = account.Revision, account.Seed, account.Rewards, account.PuzzleGold, supportsSnapshot = true,
        leagueEndsAtUtc = account.League?.Current.EndUtc ?? 0,
        league = IncludesLeague(account) ? new
        {
            account.League!.Current, account.League.History,
            tutorialGames = account.League.TutorialGames(account), tutorialMode = account.League.TutorialMode
        } : null,
        leagueRules = IncludesLeague(account) ? account.League!.Rules : null,
        leagueChange = account.LastKind == "finish" ? account.Change : null,
        pendingPuzzleGold = Math.Min(account.PendingPuzzleGold, ulong.MaxValue - account.Board.Gold),
        account.ShopDay, account.ShopMask,
        supportsSkins = true, account.OwnedSkins, account.BlockSkin, account.BoardSkin,
        supportsPacks = true, potions = account.Board.Potions, account.Board.Potions30, account.Board.Potions50,
        account.Board.Potions100, actionUtc = account.LastSeen,
        healed = account.LastKind == "heal" ? new
        {
            account.Board.Cards[account.LastFirst].RemainingHealth,
            account.Board.Cards[account.LastFirst].RecoveryEndUtc,
            account.Board.Cards[account.LastFirst].RecoveryMaxHealth
        } : null,
        pack = account.LastKind is "open" or "lobby" or "packBuy" or "packPick" or "packSkip"
            ? account.Pack?.PublicState() : null,
        account.LastRequest, account.IdleSince, allCardPoint = account.Board.AllCardPoint, idleWaves = _actions.IdleBalance(account, account.LastSeen).Waves,
        idlePreview = account.LastKind == "idle" ? _actions.PreviewIdle(account) : null
    };
}
