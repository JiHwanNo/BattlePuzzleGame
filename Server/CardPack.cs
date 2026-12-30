using System.Security.Cryptography;
using System.Text.Json;

namespace PuzzleGame.Server;

/// <summary>한 번 결제한 묶음의 미공개 후보와 이미 지급한 카드 사본을 재접속까지 보관한다.</summary>
internal sealed class CardPack
{
    public int Total { get; init; }
    public List<LobbyCard> Won { get; init; } = [];
    public LobbyCard[] Hidden { get; set; } = [];
    public LobbyCard[] Revealed { get; set; } = [];
    public int Choice { get; set; } = -1;

    /// <summary>보드 시뮬레이션이 필요 없는 팩 명령을 구분한다.</summary>
    internal static bool IsCommand(string kind) => kind is "packBuy" or "packPick" or "packSkip" or "packDone";

    /// <summary>저장된 공개 상태와 다음 후보들을 모두 복원한다. 사라진 카드를 새 후보로 바꾸지 않는다.</summary>
    internal bool TryRestore() =>
        LobbyCard.RestorePack(Total, Won, Revealed, Choice) && Hidden != null &&
        Hidden.Length == (Won.Count == Total ? 0 : 5) && LobbyCard.RestoreDrawn(Hidden);

    /// <summary>클라이언트에 전달한 전장 난수와 독립적으로 다음 다섯 장을 확정한다.</summary>
    private void Deal()
    {
        Hidden = new LobbyCard[5];
        for (int i = 0; i < Hidden.Length; i++)
        {
            int kind = RandomNumberGenerator.GetInt32(LobbyUnit.Catalog.Count);
            Hidden[i] = new LobbyCard
            {
                Kind = kind,
                UnitKey = LobbyUnit.Catalog[kind].Key,
                Attack = RandomNumberGenerator.GetInt32(LobbyUnit.DrawBonusMax + 1),
                Defense = RandomNumberGenerator.GetInt32(LobbyUnit.DrawBonusMax + 1),
                Health = RandomNumberGenerator.GetInt32(LobbyUnit.DrawBonusMax + 1)
            };
            Hidden[i].Recover();
        }
    }

    /// <summary><paramref name="account"/>의 팩 명령 <paramref name="cmd"/>을 처리한다.
    /// <paramref name="cardLimit"/>은 결제 전에 묶음 전체에 적용하며 이미 결제한 팩은 끝까지 지급한다.</summary>
    internal static bool Apply(Account account, Command cmd, int cardLimit)
    {
        CardPack? pack = account.Pack;
        if (cmd.Kind == "packBuy")
        {
            if (pack != null || !SpendingCosts.Current.TryGetDrawCost(cmd.First, out ulong cost) ||
                cmd.First > cardLimit - account.Board.Cards.Count || account.Board.Gold < cost || cmd.Second != 0)
            {
                return false;
            }
            account.Board.Gold -= cost;
            account.Pack = new CardPack { Total = cmd.First };
            account.Pack.Deal();
            return true;
        }
        if (pack == null || cmd.Second != pack.Won.Count)
        {
            return false;
        }
        if (cmd.Kind == "packDone")
        {
            if (pack.Won.Count != pack.Total || cmd.First != 0)
            {
                return false;
            }
            account.Pack = null;
            return true;
        }
        bool skip = cmd.Kind == "packSkip";
        if (pack.Won.Count >= pack.Total || pack.Hidden.Length != 5 ||
            (skip ? pack.Total == 1 || cmd.First != 0 : (uint)cmd.First >= 5))
        {
            return false;
        }
        pack.Choice = skip ? -1 : cmd.First;
        pack.Revealed = skip ? [] : pack.Hidden;
        do
        {
            int index = skip ? RandomNumberGenerator.GetInt32(5) : cmd.First;
            LobbyCard chosen = pack.Hidden[index];
            pack.Won.Add(chosen);
            chosen.Recover();
            account.Board.Cards.Add(chosen);
            if (pack.Won.Count == pack.Total)
            {
                pack.Hidden = [];
                break;
            }
            pack.Deal();
        } while (skip);
        return true;
    }

    /// <summary>공개가 끝난 카드만 인벤토리와 같은 필드 이름으로 전송한다.</summary>
    internal JsonElement PublicState() =>
        JsonSerializer.SerializeToElement(new { Total, Won, Revealed, Choice }, PublicFields);

    private static readonly JsonSerializerOptions PublicFields = new JsonSerializerOptions { IncludeFields = true };
}
