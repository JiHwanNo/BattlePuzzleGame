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

    /// <summary>쌓인 웨이브로 받을 수 있는 방치형 보상을 <paramref name="board"/>에서 꺼내 서버 시각 <paramref name="now"/>에 <paramref name="account"/>에 적립하고 실제 적립한 재화 목록을 반환한다.</summary>
    private static Grant[] ClaimIdle(Account account, LobbyDefenseBoard board, long now)
    {
        // 지급량은 최고 클리어 단계의 게임 데이터에서 읽는다.
        IReadOnlyList<LobbyStageRules.IdleReward> table = board.IdleRewards;
        long payouts = board.TakeIdlePayouts();
        List<Grant> granted = new List<Grant>();
        foreach (LobbyStageRules.IdleReward item in table)
        {
            int count = account.Credit(item.Currency.ToAssetType(), payouts * item.Amount, now, item.UnitKey);
            if (count > 0)
            {
                granted.Add(new Grant(item.Currency, count, item.UnitKey));
            }
        }
        return granted.ToArray();
    }

    /// <summary>서버 시각 <paramref name="now"/>까지 비활성 초를 한 번만 <paramref name="board"/>의 방치형 웨이브로 쌓고 <paramref name="includePuzzle"/>이면 <paramref name="account"/>의 완주 보상도 함께 갱신한다.</summary>
    private void Settle(Account account, LobbyDefenseBoard board, long now, bool includePuzzle = true)
    {
        long since = account.AwaySince > 0 ? account.AwaySince : account.LastSeen;
        long elapsed = Math.Clamp(now - since, 0, _rules.Stages.IdleMaxSeconds);
        LobbyDefenseBoard.Progress state = account.Board;
        // 자리를 비운 동안에는 지금 배치가 웨이브 하나를 잡는 시간마다 한 웨이브씩 쌓고, 보상은 유저가 수령할 때 준다.
        ReturnReward result = new ReturnReward(elapsed, state.HighestClearedStage, state.IdleRemainder,
            includePuzzle ? state.PendingPuzzleFrames : 0, Math.Min(board.IdleWaveSeconds, ReturnReward.IdleSecondsPerUnit));
        board.AddIdleWaves(result.IdleUnits);
        state.IdleRemainder = result.IdleRemainder;
        if (includePuzzle)
        {
            // 구형 저장의 미정산 틱만 기존 비율로 환산한다. 새 완주 보상은 이미 골드로 확정했다.
            long gold = result.PuzzleGold + account.PendingPuzzleGold;
            account.PuzzleGold = account.Credit(RewardType.FreeGold.ToAssetType(), gold, now);
            account.PendingPuzzleGold = 0;
            state.PendingPuzzleFrames = result.PendingPuzzleFrames;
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
            if (legacy != null && boardJson.RootElement.TryGetProperty("IdleGoldRemainder", out JsonElement remainder))
            {
                legacy.IdleRemainder = remainder.GetInt32();
            }
            if (legacy != null)
            {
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
        long lastSeen = now;
        if (legacy != null && legacy.HasAwayBaseline && !string.IsNullOrEmpty(command.LegacyClock))
        {
            using JsonDocument clock = JsonDocument.Parse(command.LegacyClock);
            long since = clock.RootElement.GetProperty("SinceUtc").GetInt64();
            long total = clock.RootElement.GetProperty("TotalSeconds").GetInt64();
            long pending = Math.Clamp(total - legacy.AccountedAwaySeconds, 0, _rules.Stages.IdleMaxSeconds);
            lastSeen -= pending + (since > 0 ? Math.Clamp(now - since, 0, _rules.Stages.IdleMaxSeconds) : 0);
        }
        return new Account
        {
            Uid = profile.Uid, Board = board.Save, FreeDia = profile.FreeDia, PaidDia = profile.PaidDia,
            PaidGold = profile.PaidGold, Motion = command.Option, Records = records,
            FullAt = Math.Clamp(command.LegacyFullAt, 0, now + PlayerLives.Capacity * PlayerLives.RechargeSeconds),
            LastSeen = lastSeen, TickAt = now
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
            board.Gold > int.MaxValue - item.Coins || board.AllCardPoint > int.MaxValue - item.Sand ||
            board.Potions > int.MaxValue - item.Potion10 || board.Potions30 > int.MaxValue - item.Potion30 ||
            board.Potions50 > int.MaxValue - item.Potion50 || board.Potions100 > int.MaxValue - item.Potion100)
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
        account.Revision++;
        account.LastRequest = cmd.RequestId;
        account.LastKind = cmd.Kind;
        account.LastFirst = cmd.First;
        account.LastSecond = cmd.Second;
        account.LastOption = cmd.Option;
        account.LastSeen = now;
    }

    /// <summary>서버 <paramref name="account"/>에 <paramref name="cmd"/>를 <paramref name="now"/> 기준으로 적용한다.
    /// S3 매칭은 입장 전에 확인한 <paramref name="selected"/>를 그대로 사용한다.</summary>
    internal bool Apply(Account account, Command cmd, long now, ReplayMatch? selected)
    {
        if (!CanApply(account, cmd.Kind))
        {
            return false;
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
        if (cmd.Kind == "heartbeat")
        {
            Confirm(account, cmd, now);
            return true;
        }
        LobbyDefenseBoard.Progress state = account.Board;
        if (cmd.Kind == "shop")
        {
            int balance = state.Gold;
            return Purchase(account, cmd, now) && RecordAction(account, cmd, now, balance, true);
        }
        // 팩은 잔액과 수집 목록만 바꾼다. 한 장을 열 때마다 방어선과 이동 거리표를 재구성하지 않는다.
        if (CardPack.IsCommand(cmd.Kind))
        {
            int balance = state.Gold;
            return CardPack.Apply(account, cmd, _rules.Stages.CardInventoryLimit) && RecordAction(account, cmd, now, balance, true);
        }
        // 기기 이관을 거치지 않는 기존 계정도 클라이언트와 같은 좌표로 복원한 뒤 전장을 만든다.
        if ((cmd.Kind == "open" || cmd.Kind == "lobby" || !state.MatchesLayout(_rules.Stages)) &&
            !state.TryRestoreLayout(_rules.Stages))
        {
            return false;
        }
        LobbyDefenseBoard board = new LobbyDefenseBoard(_rules.Stages, account.Seed, state);
        int oldGold = state.Gold;
        string? unit = (uint)cmd.First < state.Cards.Count && cmd.Kind is "upgrade" or "place" or "recall" or "heal" or "salvage"
            ? state.Cards[cmd.First].UnitKey : null;
        int oldStage = state.Stage;
        int oldWave = board.Wave;
        LobbyDefenseBoard.StageResult oldResult = state.Result;
        string? id = null;
        int? score = null;
        int? opponentScore = null;

        switch (cmd.Kind)
        {
            case "open":
            case "lobby":
                board.FinishRecovery(now);
                if (cmd.Kind == "open")
                {
                    account.Records = _rules.CompatibleRecords(account.Records);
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
                account.RoundPausedSeconds = 0;
                Settle(account, board, now);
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
                account.Rewards = ClaimIdle(account, board, now);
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
                    Settle(account, board, now, includePuzzle: false);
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
                    int cost = SpendingCosts.Current.PuzzleEntryLives;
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
                if (!retry && account.League.InTutorial && !opponentScore.HasValue)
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
                int reward = retry ? costs.RetryGold : costs.FirstRoundGold;
                account.PendingPuzzleGold += Math.Min(reward, int.MaxValue - account.PendingPuzzleGold);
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
        if (cmd.Kind is "tick" or "recall")
        {
            state.ConfirmRecovery(now);
        }
        bool changed = state.Gold != oldGold || state.Stage != oldStage || state.Result != oldResult || board.Wave != oldWave;
        return RecordAction(account, cmd, now, oldGold, changed || cmd.Kind != "tick", unit, id, score, opponentScore);
    }

    /// <summary>행동 전 골드로 유료 잔액을 정산하고 진행 번호와 이력을 함께 확정한다.</summary>
    private static bool RecordAction(Account account, Command cmd, long now, int oldGold, bool record,
        string? unit = null, string? id = null, int? score = null, int? opponentScore = null)
    {
        LobbyDefenseBoard.Progress state = account.Board;
        // 뽑기·합성 비용은 보드에서 이미 뺐으므로 유료 잔액만 갱신한다.
        if (state.Gold < oldGold)
        {
            int freeGold = oldGold - account.PaidGold;
            if (!CurrencyBalance.TrySpend(freeGold, account.PaidGold, oldGold - state.Gold, out _, out int paidLeft))
            {
                return false;
            }
            account.PaidGold = paidLeft;
        }
        Confirm(account, cmd, now);
        if (record)
        {
            if (cmd.Kind is "draw" or "fuse" or "packPick")
            {
                unit = state.Cards[^1].UnitKey;
            }
            account.Events.Add(new History(account.Revision, now, cmd.Kind, state.Gold, state.Stage,
                state.Gold - oldGold, account.PaidGold, account.FreeDia, account.PaidDia, unit, cmd.First, cmd.Second,
                PlayerLives.Remaining(account.FullAt, now, account.ExtraLives, out _), account.Rewards, account.PuzzleGold, id, score, opponentScore,
                cmd.Kind == "packSkip" ? account.Pack!.Won.Skip(cmd.Second).Select(card => card.UnitKey).ToArray() : null,
                cmd.Kind == "finish" ? account.Change : null,
                cmd.Kind == "leagueClaim" ? account.League!.History.Single(item => item.Season.Id == cmd.First).Reward : null));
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
            case "tick":
                if (!board.Started || cmd.First < 1 || cmd.First > 60 || account.TickAt + cmd.First > now + 1)
                {
                    return false;
                }
                account.TickAt = Math.Max(account.TickAt, now - 60) + cmd.First;
                for (int i = 0; i < cmd.First; i++)
                {
                    board.Tick();
                }
                return true;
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
                return first != null && board.TryHeal(first, now, cmd.Second);
            case "place":
                return first != null && (uint)cmd.Second < board.Width * board.Height &&
                    board.PlaceCard(cmd.Second, first, now);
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
