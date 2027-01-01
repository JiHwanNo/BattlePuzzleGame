using System.Text.Json;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>서버 시각, 저장된 카드와 비용표를 바탕으로 한 계정의 요청을 처리한다.</summary>
internal sealed class ProgressActions
{
    private readonly GameRules _rules;

    /// <summary>검증한 <paramref name="rules"/>의 게임 데이터로 행동과 방치형 보상을 판정한다.</summary>
    public ProgressActions(GameRules rules)
    {
        _rules = rules;
    }

    /// <summary>서버의 마지막 수령 기준부터 <paramref name="now"/>까지 접속과 비접속을 구분 없이 한 번만 센다.
    /// <paramref name="account"/>에 이미 남은 웨이브와 1회 미만의 초를 더하되 조회로 기준을 옮기지 않는다.</summary>
    internal (int Waves, int Remainder) IdleBalance(Account account, long now)
    {
        LobbyDefenseBoard.Progress state = account.Board;
        long elapsed = account.IdleSince > 0 ? Math.Clamp(now - account.IdleSince, 0, _rules.Stages.IdleMaxSeconds) : 0;
        int rate = state.IdleWaveSeconds > 0 ? state.IdleWaveSeconds : _rules.Stages.GetWaveSeconds(Math.Max(1, state.HighestClearedStage));
        ReturnReward result = new ReturnReward(elapsed, state.HighestClearedStage, state.IdleRemainder, 0,
            Math.Min(rate, ReturnReward.IdleSecondsPerUnit));
        return ((int)Math.Min(_rules.Stages.IdleMaxWaves, state.IdleWaves + result.IdleUnits), result.IdleRemainder);
    }

    /// <summary>팝업 조회 시 <paramref name="account"/>의 재화 사본에만 수령을 적용해 한도까지 반영한 값을 돌려준다.</summary>
    internal Grant[] PreviewIdle(Account account)
    {
        LobbyDefenseBoard.Progress state = account.Board;
        Account preview = new Account
        {
            Uid = account.Uid, FullAt = account.FullAt, ExtraLives = account.ExtraLives,
            FreeDia = account.FreeDia, PaidDia = account.PaidDia, PaidGold = account.PaidGold,
            IdleSince = account.IdleSince,
            Board = new LobbyDefenseBoard.Progress
            {
                Gold = state.Gold, AllCardPoint = state.AllCardPoint, HighestClearedStage = state.HighestClearedStage,
                IdleWaveSeconds = state.IdleWaveSeconds, IdleWaves = state.IdleWaves, IdleRemainder = state.IdleRemainder
            }
        };
        foreach (LobbyDefenseBoard.CardPointBalance point in state.CardPoints)
        {
            preview.Board.CardPoints.Add(new LobbyDefenseBoard.CardPointBalance { UnitKey = point.UnitKey, Amount = point.Amount });
        }
        return ClaimIdle(preview, account.LastSeen);
    }

    /// <summary><paramref name="account"/>가 <paramref name="now"/>에 <paramref name="stage"/>의 보상을 온전히 받을 수 있는 횟수로 <paramref name="payouts"/>를 제한한다.</summary>
    private static ulong LimitPayouts(Account account, long now, LobbyStageRules.Stage stage, ulong payouts)
    {
        LobbyDefenseBoard.Progress board = account.Board;
        ulong gold = 0;
        ulong dia = 0;
        foreach (LobbyStageRules.IdleReward item in stage.IdleRewards)
        {
            // 무료분과 유료분은 한 잔액 한도를 공유한다. 한 회에 두 종류가 함께 지급될 수도 있다.
            switch (item.Currency)
            {
                case RewardType.FreeGold:
                case RewardType.PaidGold:
                    gold += item.Amount;
                    payouts = Math.Min(payouts, (ulong.MaxValue - board.Gold) / gold);
                    break;
                case RewardType.FreeDia:
                case RewardType.PaidDia:
                    dia += item.Amount;
                    payouts = Math.Min(payouts, (ulong.MaxValue - account.FreeDia - account.PaidDia) / dia);
                    break;
                case RewardType.Lives:
                    ulong lives = PlayerLives.Remaining(account.FullAt, now, account.ExtraLives, out _);
                    payouts = Math.Min(payouts, (ulong.MaxValue - lives) / item.Amount);
                    break;
                case RewardType.AllCardPoint:
                    payouts = Math.Min(payouts, (ulong.MaxValue - board.AllCardPoint) / item.Amount);
                    break;
                case RewardType.CardPoint:
                    ulong amount = board.CardPoints.Find(point => point.UnitKey == item.UnitKey)?.Amount ?? 0;
                    payouts = Math.Min(payouts, (ulong.MaxValue - amount) / item.Amount);
                    break;
            }
        }
        return payouts;
    }

    /// <summary><paramref name="account"/>가 <paramref name="now"/>에 실제로 받을 수 있는 보상만 적립하고 나머지를 다음 수령까지 보존한다.</summary>
    private Grant[] ClaimIdle(Account account, long now)
    {
        LobbyDefenseBoard.Progress state = account.Board;
        LobbyStageRules.Stage stage = _rules.Stages.GetStage(Math.Max(1, state.HighestClearedStage));
        (int waves, int remainder) = IdleBalance(account, now);
        ulong payouts = LimitPayouts(account, now, stage, (ulong)(waves / stage.IdleWaves));
        if (payouts == 0)
        {
            return [];
        }
        List<Grant> granted = new List<Grant>();
        foreach (LobbyStageRules.IdleReward item in stage.IdleRewards)
        {
            ulong count = account.Credit(item.Currency.ToAssetType(), payouts * item.Amount, now, item.UnitKey);
            if (count > 0)
            {
                granted.Add(new Grant(item.Currency, count, item.UnitKey));
            }
        }
        if (granted.Count > 0)
        {
            state.IdleWaves = waves - (int)payouts * stage.IdleWaves;
            state.IdleRemainder = remainder;
            account.IdleSince = now;
        }
        return granted.ToArray();
    }

    /// <summary>복귀한 <paramref name="account"/>의 전투 시각을 <paramref name="now"/>로 맞추고
    /// <paramref name="includePuzzle"/>이면 누적 완주 골드만 별도로 정산한다.</summary>
    private static void Settle(Account account, long now, bool includePuzzle = true)
    {
        LobbyDefenseBoard.Progress state = account.Board;
        if (includePuzzle)
        {
            ulong legacyGold = checked((ulong)(state.PendingPuzzleFrames / ReturnReward.PuzzleFramesPerGold));
            ulong gold = account.PendingPuzzleGold + Math.Min(legacyGold, ulong.MaxValue - account.PendingPuzzleGold);
            account.PuzzleGold = account.Credit(RewardType.FreeGold.ToAssetType(), gold, now);
            account.PendingPuzzleGold = 0;
            state.PendingPuzzleFrames %= ReturnReward.PuzzleFramesPerGold;
        }
        account.AwaySince = 0;
        account.TickAt = now;
    }

    /// <summary>저장된 계정이 없을 때만 <paramref name="command"/>의 이전 기록을 <paramref name="profile"/>과 합쳐 <paramref name="now"/> 기준으로 초기화한다.</summary>
    internal Account Create(PlayerProfile profile, Command command, long now)
    {
        LobbyDefenseBoard.Progress? legacy = null;
        if (!string.IsNullOrEmpty(command.LegacyBoard))
        {
            using JsonDocument boardJson = JsonDocument.Parse(command.LegacyBoard);
            legacy = boardJson.RootElement.Deserialize<LobbyDefenseBoard.Progress>(GameRules.Fields);
            if (legacy != null)
            {
                // 기기 시계와 기기에서 쌓은 웨이브는 서버의 수령 근거로 사용하지 않는다.
                legacy.IdleWaves = legacy.IdleRemainder = legacy.IdleWaveSeconds = 0;
                legacy.RecoveryVersion = 0;
                legacy.Potions = 0;
                legacy.AwardedPotions = 0;
                legacy.Sprouts = new List<int>();
            }
            int limit = legacy != null && boardJson.RootElement.TryGetProperty("Version", out _)
                ? _rules.Stages.ImportCardLimit(legacy) : _rules.Stages.CardInventoryLimit;
            if (legacy?.Cards == null || legacy.Cards.Count > limit ||
                !legacy.TryRestoreLayout(_rules.Stages))
            {
                throw new InvalidDataException("기존 방어 데이터를 확인하세요.");
            }
            // 기기 저장본에는 특성 도입 이후의 서버 전투 상태가 존재하지 않는다.
            foreach (LobbyCard card in legacy.Cards)
            {
                card.Skill = default;
            }
            foreach (LobbyDefenseBoard.Monster monster in legacy.Monsters)
            {
                monster.Marks = default;
            }
        }
        LobbyDefenseBoard board = new LobbyDefenseBoard(_rules.Stages, Random.Shared.Next(), legacy);
        board.Save.Gold = checked(board.Gold + profile.FreeGold + profile.PaidGold);
        string[] records = command.LegacyRecords ?? [];
        if (records.Length > 3)
        {
            throw new InvalidDataException("이전 대전 기록 오류");
        }
        return new Account
        {
            Uid = profile.Uid, Board = board.Save, FreeDia = profile.FreeDia, PaidDia = profile.PaidDia,
            PaidGold = profile.PaidGold, Motion = command.Option, Records = records,
            FullAt = Math.Clamp(command.LegacyFullAt, 0, now + PlayerLives.Capacity * PlayerLives.RechargeSeconds),
            LastSeen = now, TickAt = now
        };
    }

    /// <summary><paramref name="account"/>의 경기 및 비활성 상태에서 <paramref name="kind"/>를 처리할 수 있는지 확인한다.</summary>
    private static bool CanApply(Account account, string kind)
    {
        if (account.AwaySince != 0)
        {
            return kind is "open" or "resume";
        }
        if (kind is "open" or "lobby" or "pause" or "resume" or "heartbeat")
        {
            return true;
        }
        if (account.InRound)
        {
            return kind == "finish";
        }
        if (account.CanRetry)
        {
            return kind == "retry";
        }
        return kind is not ("retry" or "finish");
    }

    /// <summary>한국 시각 <paramref name="now"/>의 남은 한도와 <paramref name="account"/> 잔액을 확인한 뒤
    /// <paramref name="cmd"/>가 지정한 일반 상품만 차감과 지급을 한 번에 반영한다.</summary>
    private static bool Purchase(Account account, Command cmd, long now)
    {
        SpendingCosts.ShopOffer[] shop = SpendingCosts.Current.Shop;
        int day = SpendingCosts.ShopDay(now);
        if ((uint)cmd.First >= shop.Length || cmd.Second != day || cmd.Option || account.Pack != null)
        {
            return false;
        }
        SpendingCosts.ShopOffer item = shop[cmd.First];
        int mask = account.ShopDay == day ? account.ShopMask : 0;
        LobbyDefenseBoard.Progress board = account.Board;
        if ((mask & item.DailyBit) != 0 || item.Currency == "krw" ||
            board.Gold > ulong.MaxValue - item.Coins || board.AllCardPoint > ulong.MaxValue - item.Sand ||
            board.Potions > ulong.MaxValue - item.Potion10 || board.Potions30 > ulong.MaxValue - item.Potion30 ||
            board.Potions50 > ulong.MaxValue - item.Potion50 || board.Potions100 > ulong.MaxValue - item.Potion100)
        {
            return false;
        }
        if (item.Currency == "gold")
        {
            if (board.Gold < item.Price)
            {
                return false;
            }
            board.Gold -= item.Price;
        }
        if (item.Currency == "dia" && !account.TrySpendDia(item.Price))
        {
            return false;
        }
        board.Gold += item.Coins;
        board.AllCardPoint += item.Sand;
        board.Potions += item.Potion10;
        board.Potions30 += item.Potion30;
        board.Potions50 += item.Potion50;
        board.Potions100 += item.Potion100;
        account.ShopDay = day;
        account.ShopMask = mask | item.DailyBit;
        return true;
    }

    /// <summary>승인한 <paramref name="cmd"/>의 재전송 식별자와 시각 <paramref name="now"/>를 <paramref name="account"/>에 기록한다.</summary>
    private static void Confirm(Account account, Command cmd, long now)
    {
        account.LastRequest = cmd.RequestId;
        account.LastKind = cmd.Kind;
        account.LastDefenseSeconds = cmd.DefenseSeconds;
        account.LastFirst = cmd.First;
        account.LastSecond = cmd.Second;
        account.LastOption = cmd.Option;
        account.LastSeen = now;
    }

    /// <summary>저장할 변경이 없는 <paramref name="cmd"/>만 요청 전용 <paramref name="account"/> 사본에
    /// <paramref name="now"/> 기준 응답을 준비한다. 직전 거래의 지급 내역은 다시 보내지 않는다.</summary>
    internal static bool TryCheckSession(Account account, Command cmd, long now)
    {
        if (!cmd.AllowUnchanged || cmd.Kind != "heartbeat" || cmd.DefenseSeconds != 0 || !CanApply(account, cmd.Kind))
        {
            return false;
        }
        LobbyDefenseBoard.Progress state = account.Board;
        if (state.RecoveryVersion < 2 || (account.IdleSince == 0 && state.HighestClearedStage > 0) ||
            !ReferenceEquals(account.League, BattleLeague.At(account.League, now)))
        {
            return false;
        }
        account.Rewards = [];
        account.PuzzleGold = 0;
        Confirm(account, cmd, now);
        return true;
    }

    /// <summary>서버 <paramref name="account"/>에 <paramref name="cmd"/>를 <paramref name="now"/> 기준으로 적용한다.
    /// S3 매칭은 입장 전에 확인한 <paramref name="selected"/>를 그대로 사용한다.</summary>
    internal bool Apply(Account account, Command cmd, long now, ReplayMatch? selected)
    {
        if (!CanApply(account, cmd.Kind))
        {
            return false;
        }
        LobbyDefenseBoard.Progress state = account.Board;
        if (state.RecoveryVersion < 2)
        {
            if (!state.TryRestoreLayout(_rules.Stages))
            {
                return false;
            }
            state.MigrateRecovery(now);
        }
        if (account.IdleSince == 0 && state.HighestClearedStage > 0)
        {
            // 이전 서버 저장본은 마지막 정산 이후의 비활성 구간부터 한 번만 이관한다.
            long baseline = account.AwaySince > 0 ? account.AwaySince : account.LastSeen;
            account.IdleSince = baseline > 0 ? Math.Min(now, baseline) : now;
        }
        ulong oldGold = state.Gold;
        bool defenseChanged = false;
        LobbyDefenseBoard? advanced = null;
        if (cmd.DefenseSeconds != 0)
        {
            if (cmd.DefenseSeconds is < 1 or > 60 || account.InRound || account.CanRetry || account.AwaySince != 0 ||
                cmd.Kind is "open" or "resume" || !state.Started || account.TickAt + cmd.DefenseSeconds > now + 1)
            {
                return false;
            }
            if (!state.MatchesLayout(_rules.Stages) && !state.TryRestoreLayout(_rules.Stages))
            {
                return false;
            }
            // 요청에 담긴 초만큼 기존 배치로 먼저 판정한다. 이후 행동이 거부되면 이 사본도 버린다.
            advanced = new LobbyDefenseBoard(_rules.Stages, account.Seed, state);
            int oldWave = advanced.Wave;
            LobbyDefenseBoard.StageResult oldResult = state.Result;
            account.TickAt = Math.Max(account.TickAt, now - 60) + cmd.DefenseSeconds;
            for (int i = 0; i < cmd.DefenseSeconds; i++)
            {
                int completed = advanced.CompletedWaves;
                bool firstStage = state.HighestClearedStage == 0;
                advanced.Tick();
                if (firstStage && advanced.CompletedWaves > completed)
                {
                    advanced.AddIdleWaves(1);
                }
                if (firstStage && state.HighestClearedStage > 0)
                {
                    // 서버가 승인한 묶음 중 첫 클리어 뒤의 초도 시간 보상에 포함한다.
                    account.IdleSince = now - (cmd.DefenseSeconds - i - 1);
                }
            }
            defenseChanged = state.Gold != oldGold || state.Result != oldResult || advanced.Wave != oldWave || advanced.CompletedWaves > 0;
        }
        bool participating = account.League?.Current.Joined == true;
        account.League = BattleLeague.At(account.League, now);
        // 경기 중 heartbeat가 먼저 분기를 바꿔도 입장 때 확정한 집계 자격은 유지한다.
        bool continuing = (cmd.Kind == "enter" && participating) || (cmd.Kind == "finish" && account.Ranked);
        if (continuing && !account.League.Current.Joined)
        {
            account.League = account.League.Join(account.Records);
        }
        account.Rewards = [];
        account.PuzzleGold = 0;
        if (cmd.Kind is "heartbeat" or "idle")
        {
            return RecordAction(account, cmd, now, oldGold, defenseChanged);
        }
        if (cmd.Kind == "shop")
        {
            return Purchase(account, cmd, now) && RecordAction(account, cmd, now, oldGold, true);
        }
        if (cmd.Kind == "skin")
        {
            if (!SkinCatalog.Quote(account.OwnedSkins, cmd.First, cmd.Second, out ulong price) ||
                cmd.SkinPrice != price || cmd.Option != (price > 0) || !account.TrySpendDia(price))
            {
                return false;
            }
            account.OwnedSkins |= SkinCatalog.Mask(cmd.First, cmd.Second);
            account.BlockSkin = cmd.First;
            account.BoardSkin = cmd.Second;
            account.LastSkinPrice = price;
            return RecordAction(account, cmd, now, oldGold, true);
        }
        // 팩은 잔액과 수집 목록만 바꾼다. 한 장을 열 때마다 방어선과 이동 거리표를 재구성하지 않는다.
        if (CardPack.IsCommand(cmd.Kind))
        {
            return CardPack.Apply(account, cmd, _rules.Stages.CardInventoryLimit) && RecordAction(account, cmd, now, oldGold, true);
        }
        // 기기 이관을 거치지 않는 기존 계정도 클라이언트와 같은 좌표로 복원한 뒤 전장을 만든다.
        if ((cmd.Kind == "open" || cmd.Kind == "lobby" || !state.MatchesLayout(_rules.Stages)) &&
            !state.TryRestoreLayout(_rules.Stages))
        {
            return false;
        }
        LobbyDefenseBoard board = advanced ?? new LobbyDefenseBoard(_rules.Stages, account.Seed, state);
        bool wasStarted = board.Started;
        string? unit = (uint)cmd.First < state.Cards.Count && cmd.Kind is "upgrade" or "place" or "recall" or "heal" or "salvage"
            ? state.Cards[cmd.First].UnitKey : null;
        string? id = null;
        int? score = null;
        int? opponentScore = null;

        switch (cmd.Kind)
        {
            case "open":
            case "lobby":
                if (cmd.Kind == "open")
                {
                    account.Records = _rules.CompatibleRecords(account.Uid, account.Records);
                    account.HasCompletedBattle |= account.Records.Length > 0 || account.Events.Any(entry => entry.Kind == "finish");
                }
                else
                {
                    account.LastSeen = now;
                }
                account.InRound = false;
                account.CanRetry = false;
                account.Opponent = null;
                account.Ranked = false;
                account.Change = null;
                account.RoundRule = null;
                account.TutorialRound = false;
                account.RoundPausedSeconds = 0;
                Settle(account, now);
                break;
            case "leagueJoin":
                account.League = account.League.Participate(account);
                break;
            case "leagueClaim":
                if (!account.League.Claim(account, cmd.First, now))
                {
                    return false;
                }
                break;
            case "claim":
                account.Rewards = ClaimIdle(account, now);
                if (account.Rewards.Length == 0)
                {
                    return false;
                }
                break;
            case "resume":
                if (account.AwaySince > 0)
                {
                    if (account.InRound)
                    {
                        // 방치형 보상 상한과 무관하게 실제로 정지한 구간 전체를 경기 시간에서 뺀다.
                        account.RoundPausedSeconds += Math.Max(0, now - Math.Max(account.AwaySince, account.RoundStart));
                    }
                    Settle(account, now, includePuzzle: false);
                }
                break;
            case "pause":
                account.AwaySince = now;
                break;
            case "motion":
                account.Motion = cmd.Option;
                break;
            case "enter":
            case "retry":
                account.Ranked = false;
                account.Change = null;
                if (cmd.Kind == "enter")
                {
                    if (!string.IsNullOrEmpty(cmd.OfferId))
                    {
                        account.League = account.League.Participate(account);
                    }
                    account.RoundRule = null;
                    account.TutorialRound = account.League.InTutorial;
                    ulong cost = SpendingCosts.Current.EntryLives(account.TutorialRound);
                    if (!account.TrySpendLives(cost, now))
                    {
                        return false;
                    }
                    bool ranked = false;
                    account.Opponent = null;
                    if (selected != null)
                    {
                        account.Opponent = selected.Record;
                        ranked = selected.Ranked;
                    }
                    else if (!string.IsNullOrEmpty(cmd.Opponent))
                    {
                        account.Opponent = _rules.Matches.FindOpponent(account, cmd.Opponent, out ranked);
                    }
                    account.Ranked = account.League.Current.Joined && account.Opponent != null &&
                        (ranked || account.League.Current.Placing);
                    if (!string.IsNullOrEmpty(cmd.Opponent) && account.Opponent == null)
                    {
                        return false;
                    }
                }
                account.RoundStart = now;
                account.RoundPausedSeconds = 0;
                account.InRound = true;
                account.CanRetry = false;
                break;
            case "finish":
                long played = now - account.RoundStart - account.RoundPausedSeconds;
                if (string.IsNullOrEmpty(cmd.Replay) || played < GameSpec.BattleDurationSeconds)
                {
                    return false;
                }
                int outcome;
                // 새 입장은 규칙이 비어 있고 재도전은 직전 완주에서 검증한 퍼즐 규칙을 유지한다.
                bool retry = account.RoundRule != null;
                (id, score, opponentScore, outcome) = _rules.Verify(account, board, cmd.Replay);
                if (!retry && account.TutorialRound && !opponentScore.HasValue)
                {
                    account.League = account.League.FinishTutorial(score.Value);
                }
                else if (!retry && account.Ranked && account.League.Current.Joined && opponentScore.HasValue)
                {
                    account.League = account.League.Play(outcome, out LeagueChange change);
                    account.Change = change;
                }
                account.Ranked = false;
                account.HasCompletedBattle = true;
                SpendingCosts costs = SpendingCosts.Current;
                ulong reward = retry ? costs.RetryGold : costs.FirstRoundGold;
                account.PendingPuzzleGold += Math.Min(reward, ulong.MaxValue - account.PendingPuzzleGold);
                account.InRound = false;
                account.CanRetry = true;
                break;
            default:
                if (!ApplyBoard(board, cmd, account, now))
                {
                    return false;
                }
                break;
        }
        if (!wasStarted && board.Started)
        {
            account.TickAt = now;
        }
        return RecordAction(account, cmd, now, oldGold, true, unit, id, score, opponentScore);
    }

    /// <summary>행동 전 골드로 유료 잔액을 정산하고 진행 번호와 이력을 함께 확정한다.</summary>
    private static bool RecordAction(Account account, Command cmd, long now, ulong oldGold, bool record,
        string? unit = null, string? id = null, int? score = null, int? opponentScore = null)
    {
        LobbyDefenseBoard.Progress state = account.Board;
        // 뽑기·합성 비용은 보드에서 이미 뺐으므로 유료 잔액만 갱신한다.
        if (state.Gold < oldGold)
        {
            ulong freeGold = oldGold - account.PaidGold;
            if (!CurrencyBalance.TrySpend(freeGold, account.PaidGold, oldGold - state.Gold, out _, out ulong paidLeft))
            {
                return false;
            }
            account.PaidGold = paidLeft;
        }
        account.Revision++;
        Confirm(account, cmd, now);
        if (record)
        {
            if (cmd.Kind is "draw" or "fuse" or "packPick")
            {
                unit = state.Cards[^1].UnitKey;
            }
            LeagueReceipt? receipt = null;
            if (cmd.Kind == "leagueClaim")
            {
                LeagueTier reward = account.League!.History.Single(item => item.Season.Id == cmd.First).Reward;
                receipt = new LeagueReceipt(reward.Name, reward.Dia);
            }
            account.Events.Add(new History(account.Revision, now, cmd.Kind, state.Gold, state.Stage,
                (decimal)state.Gold - oldGold, account.PaidGold, account.FreeDia, account.PaidDia, unit, cmd.First, cmd.Second,
                PlayerLives.Remaining(account.FullAt, now, account.ExtraLives, out _), account.Rewards, account.PuzzleGold, id, score, opponentScore,
                cmd.Kind == "packSkip" ? account.Pack!.Won.Skip(cmd.Second).Select(card => card.UnitKey).ToArray() : null,
                cmd.Kind == "finish" ? account.Change : null, receipt));
        }
        return true;
    }

    /// <summary>서버의 <paramref name="board"/>에서 <paramref name="cmd"/>를 실행하고 <paramref name="account"/>의 난수와 진행 시각을 <paramref name="now"/>로 제한한다.</summary>
    private static bool ApplyBoard(LobbyDefenseBoard board, Command cmd, Account account, long now)
    {
        List<LobbyCard> cards = board.Save.Cards;
        LobbyCard? first = (uint)cmd.First < cards.Count ? cards[cmd.First] : null;
        switch (cmd.Kind)
        {
            case "draw":
                account.Seed = Random.Shared.Next();
                int reservedCards = account.Pack == null ? 0 : account.Pack.Total - account.Pack.Won.Count;
                return board.Draw(reservedCards) != null;
            case "fuse":
                account.Seed = Random.Shared.Next();
                return first != null && (uint)cmd.Second < cards.Count && board.TryFuse(first, cards[cmd.Second], cmd.Option) != null;
            case "salvage":
                return first != null && board.TrySalvage(first, cmd.Option);
            case "upgrade":
                return first != null && Enum.IsDefined((LobbyCard.Stat)cmd.Second) &&
                    board.TryUpgrade(first, (LobbyCard.Stat)cmd.Second, cmd.Option);
            case "heal":
                return first != null && board.TryHeal(first, cmd.Second);
            case "place":
                return first != null && (uint)cmd.Second < board.Width * board.Height &&
                    board.PlaceCard(cmd.Second, first);
            case "move":
                return (uint)cmd.First < board.Width * board.Height &&
                    (uint)cmd.Second < board.Width * board.Height && board.MoveUnit(cmd.First, cmd.Second);
            case "recall":
                return first != null && board.TryRecall(first);
            case "next":
                return board.StartNextAttempt();
            default:
                return false;
        }
    }
}
