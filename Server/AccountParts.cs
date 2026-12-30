using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Puzzle.Core;
using Progress = LobbyDefenseBoard.Progress;

namespace PuzzleGame.Server;

/// <summary>유저의 재화와 설정, 대전 진행 및 기록을 보관한다.</summary>
internal sealed record UserData(int Gold, int PaidGold, int FreeDia, int PaidDia, long FullAt, bool Motion,
    long AwaySince, string[] Records, bool HasCompletedBattle, bool InRound, bool CanRetry, string? Opponent,
    string? RoundRule, long RoundStart, long RoundPausedSeconds, int ExtraLives = 0,
    BattleLeague? League = null, bool Ranked = false, LeagueChange? Change = null, int PendingPuzzleGold = 0,
    int ShopDay = 0, int ShopMask = 0, bool TutorialRound = false,
    int OwnedSkins = 0, int BlockSkin = 0, int BoardSkin = 0, ulong LastSkinPrice = 0)
{
    /// <summary>현재 <paramref name="account"/>의 유저 정보를 추린다.</summary>
    internal static UserData Capture(Account account) => new UserData(account.Board.Gold, account.PaidGold,
        account.FreeDia, account.PaidDia, account.FullAt, account.Motion, account.AwaySince, account.Records,
        account.HasCompletedBattle, account.InRound, account.CanRetry, account.Opponent, account.RoundRule,
        account.RoundStart, account.RoundPausedSeconds, account.ExtraLives, account.League, account.Ranked, account.Change,
        account.PendingPuzzleGold, account.ShopDay, account.ShopMask, account.TutorialRound,
        account.OwnedSkins, account.BlockSkin, account.BoardSkin, account.LastSkinPrice);

    /// <summary>읽은 값을 <paramref name="account"/>의 공용 판정 모델에 연결한다.</summary>
    internal void Restore(Account account)
    {
        account.Board.Gold = Gold;
        account.PaidGold = PaidGold;
        account.FreeDia = FreeDia;
        account.PaidDia = PaidDia;
        account.ShopDay = ShopDay;
        account.ShopMask = ShopMask;
        account.FullAt = FullAt;
        if (ExtraLives < 0 || ExtraLives > int.MaxValue - PlayerLives.Capacity)
        {
            throw new InvalidDataException("라이프 초과 보유량 오류");
        }
        account.ExtraLives = ExtraLives;
        account.League = League;
        account.Ranked = Ranked;
        account.TutorialRound = TutorialRound || (League?.InTutorial == true && Opponent == null && (InRound || CanRetry));
        account.Change = Change;
        if (PendingPuzzleGold < 0)
        {
            throw new InvalidDataException("미정산 퍼즐 골드 오류");
        }
        account.PendingPuzzleGold = PendingPuzzleGold;
        account.Motion = Motion;
        account.OwnedSkins = OwnedSkins;
        account.BlockSkin = SkinCatalog.Equipped(OwnedSkins, true, BlockSkin);
        account.BoardSkin = SkinCatalog.Equipped(OwnedSkins, false, BoardSkin);
        account.LastSkinPrice = LastSkinPrice;
        account.AwaySince = AwaySince;
        account.Records = Records;
        account.HasCompletedBattle = HasCompletedBattle;
        account.InRound = InRound;
        account.CanRetry = CanRetry;
        account.Opponent = Opponent;
        account.RoundRule = RoundRule;
        account.RoundStart = RoundStart;
        account.RoundPausedSeconds = RoundPausedSeconds;
    }
}

/// <summary>같은 종류의 카드도 장별 번호로 구분한다. 목록 순서는 클라이언트 행동 인덱스와 일치한다.</summary>
internal readonly record struct OwnedCard(Guid Id, string UnitKey, int Kind, int Attack, int Defense, int Health,
    int AttackGrowth, int DefenseGrowth, int HealthGrowth)
{
    /// <summary><paramref name="card"/>의 영구 능력치와 장별 번호 <paramref name="id"/>를 보관한다.</summary>
    internal static OwnedCard Capture(LobbyCard card, Guid id) => new OwnedCard(id, card.UnitKey, card.Kind,
        card.Attack, card.Defense, card.Health, card.AttackGrowth, card.DefenseGrowth, card.HealthGrowth);

    /// <summary>전투 상태가 없는 카드는 미배치·완전 회복 상태로 복원한다.</summary>
    internal LobbyCard Restore()
    {
        LobbyCard card = new LobbyCard
        {
            UnitKey = UnitKey, Kind = Kind, Attack = Attack, Defense = Defense, Health = Health,
            AttackGrowth = AttackGrowth, DefenseGrowth = DefenseGrowth, HealthGrowth = HealthGrowth
        };
        if (Id == Guid.Empty || !card.ResolveUnit())
        {
            throw new InvalidDataException("보유 카드 번호 또는 종류 오류");
        }
        card.Recover();
        return card;
    }
}

/// <summary>강화로 수량이 변하므로 원본 객체와 분리해 비교하는 종류별 모래 잔액이다.</summary>
internal readonly record struct MaterialBalance(string UnitKey, int Amount);

/// <summary>보유 목록과 성장 재료, 회복약, 진행 중인 팩을 같은 영역에 저장한다.</summary>
internal sealed record InventoryData(OwnedCard[] Cards, MaterialBalance[] CardPoints, int AllCardPoint,
    int Potions, int Potions30, int Potions50, int Potions100, int RecoveryVersion, int Seed, CardPack? Pack)
{
    /// <summary>변경된 <paramref name="account"/>의 목록을 복사하고 새 카드에만 <paramref name="ids"/>에 번호를 발급한다.</summary>
    internal static InventoryData Capture(Account account, Dictionary<LobbyCard, Guid> ids)
    {
        Progress board = account.Board;
        OwnedCard[] cards = new OwnedCard[board.Cards.Count];
        for (int i = 0; i < cards.Length; i++)
        {
            LobbyCard card = board.Cards[i];
            if (!ids.TryGetValue(card, out Guid id))
            {
                id = Guid.NewGuid();
                ids.Add(card, id);
            }
            cards[i] = OwnedCard.Capture(card, id);
        }
        MaterialBalance[] points = board.CardPoints.Select(
            point => new MaterialBalance(point.UnitKey, point.Amount)).ToArray();
        return new InventoryData(cards, points, board.AllCardPoint, board.Potions, board.Potions30,
            board.Potions50, board.Potions100, board.RecoveryVersion, account.Seed, account.Pack);
    }

    /// <summary>전투 중 <paramref name="account"/>의 보유 정보와 <paramref name="ids"/>의 순서가 그대로면 카드 직렬화를 생략한다.</summary>
    internal bool Matches(Account account, Dictionary<LobbyCard, Guid> ids)
    {
        Progress board = account.Board;
        // 팩 내부 후보가 바뀔 수 있는 행동에서는 파일 내용까지 비교한다.
        if ((Pack != null && account.LastKind != "heartbeat") || Pack != account.Pack || Seed != account.Seed ||
            Cards.Length != board.Cards.Count || CardPoints.Length != board.CardPoints.Count ||
            AllCardPoint != board.AllCardPoint || Potions != board.Potions || Potions30 != board.Potions30 ||
            Potions50 != board.Potions50 || Potions100 != board.Potions100 || RecoveryVersion != board.RecoveryVersion)
        {
            return false;
        }
        for (int i = 0; i < Cards.Length; i++)
        {
            LobbyCard card = board.Cards[i];
            if (!ids.TryGetValue(card, out Guid id) || Cards[i] != OwnedCard.Capture(card, id))
            {
                return false;
            }
        }
        for (int i = 0; i < CardPoints.Length; i++)
        {
            LobbyDefenseBoard.CardPointBalance point = board.CardPoints[i];
            if (CardPoints[i] != new MaterialBalance(point.UnitKey, point.Amount))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary><paramref name="account"/>의 카드를 장별로 복원해 <paramref name="ids"/>에 연결하고 <paramref name="states"/>의 전투 정보를 적용한다.</summary>
    internal void Restore(Account account, Dictionary<LobbyCard, Guid> ids, CardState[] states)
    {
        if (Cards == null || Cards.Length == 0 || CardPoints == null || states == null)
        {
            throw new InvalidDataException("보유 카드 또는 전투 목록 누락");
        }
        Progress board = account.Board;
        Dictionary<Guid, LobbyCard> byId = new Dictionary<Guid, LobbyCard>(Cards.Length);
        foreach (OwnedCard owned in Cards)
        {
            LobbyCard card = owned.Restore();
            if (!byId.TryAdd(owned.Id, card))
            {
                throw new InvalidDataException("중복된 보유 카드 번호");
            }
            ids.Add(card, owned.Id);
            board.Cards.Add(card);
        }
        HashSet<int> occupied = new HashSet<int>();
        foreach (CardState state in states)
        {
            if (!byId.Remove(state.Id, out LobbyCard? card) || state.Cell < -1 ||
                (state.Cell >= 0 && ((long)board.BoardWidth * board.BoardHeight <= state.Cell || !occupied.Add(state.Cell))))
            {
                throw new InvalidDataException("배치 카드 번호 또는 위치 오류");
            }
            state.Restore(card);
        }
        foreach (MaterialBalance point in CardPoints)
        {
            board.CardPoints.Add(new LobbyDefenseBoard.CardPointBalance { UnitKey = point.UnitKey, Amount = point.Amount });
        }
        board.AllCardPoint = AllCardPoint;
        board.Potions = Potions;
        board.Potions30 = Potions30;
        board.Potions50 = Potions50;
        board.Potions100 = Potions100;
        board.RecoveryVersion = RecoveryVersion;
        account.Seed = Seed;
        account.Pack = Pack;
    }
}

/// <summary>장별 번호로 연결되는 배치, 전투 및 회복 상태다.</summary>
internal readonly record struct CardState(Guid Id, int Cell, int RemainingHealth, long RecoveryEndUtc,
    int RecoveryMaxHealth, TraitState Skill, int ReadyAt)
{
    /// <summary>보유 목록의 같은 <paramref name="card"/>에 전장 상태를 적용한다.</summary>
    internal void Restore(LobbyCard card)
    {
        card.Cell = Cell;
        card.RemainingHealth = RemainingHealth;
        card.RecoveryEndUtc = RecoveryEndUtc;
        card.RecoveryMaxHealth = RecoveryMaxHealth;
        card.Skill = Skill;
        card.ReadyAt = ReadyAt;
    }
}

/// <summary>전장 진척과 전투에 필요한 장별 상태만 저장한다. 공용 모델과 API의 필드는 그대로 둔다.</summary>
internal sealed record DefenseData(Progress Board, CardState[] States)
{
    internal static readonly JsonSerializerOptions Fields = CreateFields();

    /// <summary>전장 파일에만 적용할 직렬화 규칙에서 유저와 인벤토리가 소유한 필드를 제외한다.</summary>
    private static JsonSerializerOptions CreateFields()
    {
        DefaultJsonTypeInfoResolver resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type != typeof(Progress))
            {
                return;
            }
            for (int i = info.Properties.Count - 1; i >= 0; i--)
            {
                if (info.Properties[i].Name is nameof(Progress.Gold) or nameof(Progress.Cards) or
                    nameof(Progress.CardPoints) or nameof(Progress.AllCardPoint) or nameof(Progress.RecoveryVersion) or
                    nameof(Progress.Potions) or nameof(Progress.Potions30) or nameof(Progress.Potions50) or
                    nameof(Progress.Potions100) or "GoldenSand" or "Sand" or "CardPoint")
                {
                    info.Properties.RemoveAt(i);
                }
            }
        });
        return new JsonSerializerOptions(GameRules.Fields) { TypeInfoResolver = resolver };
    }

    /// <summary>미배치 카드의 <paramref name="skill"/>에 복원할 특성 값이 있는지 객체 할당 없이 검사한다.</summary>
    private static bool HasSkill(in TraitState skill) => skill.NextShot != 0 || skill.Ready != 0 ||
        skill.LastTarget != 0 || skill.Combo != 0 || skill.Stored || skill.Rain;

    /// <summary><paramref name="board"/>에서 기본 상태가 아닌 카드만 <paramref name="ids"/>의 번호와 함께 추린다.</summary>
    internal static DefenseData Capture(Progress board, Dictionary<LobbyCard, Guid> ids)
    {
        List<CardState> states = new List<CardState>();
        foreach (LobbyCard card in board.Cards)
        {
            if (card.Cell < 0 && card.RecoveryEndUtc == 0 && card.RecoveryMaxHealth == 0 &&
                card.ReadyAt == 0 && card.RemainingHealth == card.TotalHealth && !HasSkill(card.Skill))
            {
                continue;
            }
            states.Add(new CardState(ids[card], card.Cell, card.RemainingHealth, card.RecoveryEndUtc,
                card.RecoveryMaxHealth, card.Skill, card.ReadyAt));
        }
        return new DefenseData(board, states.ToArray());
    }
}
