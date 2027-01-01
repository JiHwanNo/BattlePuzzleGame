using System.Text.Json;
using System.Text.Json.Serialization;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>진행도 생성 전후에 같은 형식으로 전달하는 계정 정보다. 등급이 없는 계정은 기존 필드만 보낸다.</summary>
internal sealed record IdentityResponse(string Uid, string Nickname, ulong FreeGold, ulong PaidGold, ulong FreeDia,
    ulong PaidDia, ulong Lives, long FullAtUtc, long NextLifeAtUtc, long ServerUtc, long Revision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LeagueRank,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LocalStore = null);

/// <summary>기기 저장본은 첫 연결에서만 받고 이후에는 게임 행동과 대상만 받는다.</summary>
internal sealed class Command
{
    public required string Uid { get; init; }
    public required string Kind { get; init; }
    public required string RequestId { get; init; }
    public required long Revision { get; init; }
    public string? Data { get; init; }
    public int DefenseSeconds { get; init; }
    public bool AllowUnchanged { get; init; }
    public int First { get; init; }
    public int Second { get; init; }
    public bool Option { get; init; }
    public ulong SkinPrice { get; init; }
    public string? Replay { get; init; }
    public string? LegacyBoard { get; init; }
    public long LegacyFullAt { get; init; }
    public string[]? LegacyRecords { get; init; }
    public string? Opponent { get; init; }
    public string? OfferId { get; init; }
}

/// <summary>한 종류의 보상과 지급량이다.</summary>
internal sealed record Grant(RewardType Currency, ulong Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? UnitKey = null);

/// <summary>기존 서버의 문자열 재화 키와 현재 숫자 ID를 읽고, 새 이력에는 공용 번호만 쓴다.</summary>
internal sealed class StoredGrantConverter : JsonConverter<Grant>
{
    /// <summary><paramref name="reader"/>의 저장값을 <paramref name="options"/>에 등록된 <paramref name="type"/>으로 복원한다.</summary>
    public override Grant Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        JsonElement row = document.RootElement;
        if (!row.TryGetProperty(nameof(Grant.Currency), out JsonElement key) ||
            !row.TryGetProperty(nameof(Grant.Amount), out JsonElement amount) ||
            amount.ValueKind != JsonValueKind.Number || !amount.TryGetUInt64(out ulong count) || count <= 0)
        {
            throw new JsonException("저장된 보상 형식 오류");
        }
        string? unitKey = null;
        RewardType currency = RewardType.None;
        if (key.ValueKind == JsonValueKind.String)
        {
            // 이전 이력의 키만 여기서 변환하고 현재 보상표에는 공용 재화 키만 허용한다.
            string name = key.GetString()!;
            if (name is "goldenSand" or "cardPoint")
            {
                currency = RewardType.AllCardPoint;
            }
            else if (name.StartsWith("sand/", StringComparison.Ordinal))
            {
                unitKey = name.Substring("sand/".Length);
                currency = RewardType.CardPoint;
            }
            else
            {
                currency = RewardKey.Parse(name, out unitKey);
            }
        }
        else if (key.ValueKind == JsonValueKind.Number && key.TryGetInt32(out int id))
        {
            currency = (RewardType)id;
        }
        if (row.TryGetProperty(nameof(Grant.UnitKey), out JsonElement unit) && unit.ValueKind == JsonValueKind.String)
        {
            unitKey = unit.GetString();
        }
        if (currency == RewardType.None || !Enum.IsDefined(currency) ||
            (currency == RewardType.CardPoint && string.IsNullOrWhiteSpace(unitKey)))
        {
            throw new JsonException("지원하지 않는 재화 번호 또는 카드 ID");
        }
        return new Grant(currency, count, unitKey);
    }

    /// <summary><paramref name="options"/>로 저장하는 <paramref name="writer"/>에 <paramref name="value"/>의 번호·수량·카드 ID를 기록한다.</summary>
    public override void Write(Utf8JsonWriter writer, Grant value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber(nameof(Grant.Currency), (int)value.Currency);
        writer.WriteNumber(nameof(Grant.Amount), value.Amount);
        if (value.UnitKey != null)
        {
            writer.WriteString(nameof(Grant.UnitKey), value.UnitKey);
        }
        writer.WriteEndObject();
    }
}

/// <summary>시즌 수령 영수증이다. 과거에 지급한 골드와 모래만 거래 내역에 보존한다.</summary>
internal sealed record LeagueReceipt(string Name, ulong Dia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ulong Gold = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ulong Sand = 0);

/// <summary>한 행동의 거래 내역과 경기 결과를 보관한다.</summary>
internal sealed record History(long Revision, long Utc, string Kind, ulong Gold, int Stage,
    decimal GoldChange, ulong PaidGold, ulong FreeDia, ulong PaidDia, string? UnitKey, int First, int Second,
    ulong Lives, Grant[] IdleRewards, ulong PuzzleGold, string? RecordId, int? Score, int? OpponentScore,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? DrawnUnitKeys = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LeagueChange? League = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LeagueReceipt? SeasonReward = null);

/// <summary>로컬 테스트 계정의 진행 상태다. 공개 API는 용도별로 필요한 필드만 반환한다.</summary>
internal sealed class Account
{
    public required string Uid { get; init; }
    public required LobbyDefenseBoard.Progress Board { get; init; }
    public long Revision { get; set; }
    public string LastRequest { get; set; } = "";
    public string LastKind { get; set; } = "";
    public CardPack? Pack { get; set; }
    public int LastFirst { get; set; }
    public int LastSecond { get; set; }
    public bool LastOption { get; set; }
    public long LastSeen { get; set; }
    public long AwaySince { get; set; }
    public long TickAt { get; set; }
    public int LastDefenseSeconds { get; set; }
    // 첫 클리어 또는 마지막 수령 시각이다. 조회와 접속 갱신은 이 값을 바꾸지 않는다.
    public long IdleSince { get; set; }
    public bool TutorialRound { get; set; }
    public long FullAt { get; set; }
    public ulong ExtraLives { get; set; }
    public bool Motion { get; set; } = true;
    public int OwnedSkins { get; set; }
    public int BlockSkin { get; set; }
    public int BoardSkin { get; set; }
    public ulong LastSkinPrice { get; set; }
    public int Seed { get; set; } = Random.Shared.Next();
    public ulong PaidGold { get; set; }
    public ulong FreeDia { get; set; }
    public ulong PaidDia { get; set; }
    public int ShopDay { get; set; }
    public int ShopMask { get; set; }
    public string[] Records { get; set; } = [];
    /// <summary>규칙 변경으로 기록이 사라져도 다른 계정과 매칭할 수 있도록 완주 여부를 보존한다.</summary>
    public bool HasCompletedBattle { get; set; }
    public BattleLeague? League { get; set; }
    public bool Ranked { get; set; }
    public LeagueChange? Change { get; set; }
    public bool InRound { get; set; }
    public bool CanRetry { get; set; }
    public string? Opponent { get; set; }
    public string? RoundRule { get; set; }
    public long RoundStart { get; set; }
    public long RoundPausedSeconds { get; set; }
    public Grant[] Rewards { get; set; } = [];
    /// <summary>완주 시점에 확정한 골드다. 로비 정산 시 영수증에 실제 지급량을 남기고 비운다.</summary>
    public ulong PendingPuzzleGold { get; set; }
    public ulong PuzzleGold { get; set; }
    public List<History> Events { get; set; } = [];
    public Guid HistoryId { get; set; }
    public int HistoryPages { get; set; }

    /// <summary>서버에서 정한 다이아 비용 <paramref name="cost"/>을 무료 잔액부터 차감한다.</summary>
    internal bool TrySpendDia(ulong cost)
    {
        if (!CurrencyBalance.TrySpend(FreeDia, PaidDia, cost, out ulong freeLeft, out ulong paidLeft))
        {
            return false;
        }
        FreeDia = freeLeft;
        PaidDia = paidLeft;
        return true;
    }

    /// <summary>서버 시각 <paramref name="now"/>에 입장 비용 <paramref name="cost"/>을 초과분부터 차감한다.</summary>
    internal bool TrySpendLives(ulong cost, long now)
    {
        if (PlayerLives.Remaining(FullAt, now, ExtraLives, out _) < cost)
        {
            return false;
        }
        ulong extra = Math.Min(ExtraLives, cost);
        ExtraLives -= extra;
        if (cost > extra)
        {
            FullAt = Math.Max(FullAt, now) + (long)(cost - extra) * PlayerLives.RechargeSeconds;
        }
        return true;
    }

    /// <summary>콘텐츠 공통으로 서버 시각 <paramref name="now"/>에 <paramref name="asset"/>를 <paramref name="amount"/>만큼 지급한다.
    /// 카드 재료에는 <paramref name="unitKey"/>를 지정하고 실제 증가량만 반환한다.</summary>
    internal ulong Credit(AssetType asset, ulong amount, long now, string? unitKey = null)
    {
        ulong count = amount;
        switch (asset)
        {
            case AssetType.FreeDia:
                count = Math.Min(count, ulong.MaxValue - FreeDia - PaidDia);
                FreeDia += count;
                return count;
            case AssetType.PaidDia:
                count = Math.Min(count, ulong.MaxValue - FreeDia - PaidDia);
                PaidDia += count;
                return count;
            case AssetType.Life:
                ulong lives = PlayerLives.Remaining(FullAt, now, ExtraLives, out _);
                count = Math.Min(count, ulong.MaxValue - lives);
                if (lives + count >= PlayerLives.Capacity)
                {
                    ExtraLives = lives + count - PlayerLives.Capacity;
                    FullAt = 0;
                }
                else if (count > 0)
                {
                    FullAt = Math.Max(now, FullAt - (long)count * PlayerLives.RechargeSeconds);
                }
                return count;
            case AssetType.PaidGold:
                count = Board.Credit(asset, count);
                PaidGold += count;
                return count;
            default:
                return Board.Credit(asset, count, unitKey);
        }
    }

    /// <summary>참가 전에는 초기 <paramref name="profile"/> 또는 미배치, 이후에는 <paramref name="now"/>의 시즌 등급을 표시한다.</summary>
    internal string? Rank(PlayerProfile profile, long now)
    {
        BattleLeague league = BattleLeague.At(League, now);
        if (!league.Current.Placed)
        {
            return !league.Current.Joined && league.History.Length == 0 ? profile.LeagueRank : null;
        }
        return league.Rules.Rank(league.Current.Points);
    }

    /// <summary>기본 정보 <paramref name="profile"/>와 서버 시각 <paramref name="now"/>를 이용해 보유 재화와 충전 시각을 반환한다.</summary>
    internal IdentityResponse Identity(PlayerProfile profile, long now)
    {
        ulong lives = PlayerLives.Remaining(FullAt, now, ExtraLives, out int next);
        return new IdentityResponse(Uid, profile.Nickname, Board.Gold - PaidGold, PaidGold, FreeDia, PaidDia,
            lives, FullAt, next == 0 ? 0 : now + next, now, Revision, Rank(profile, now));
    }
}
