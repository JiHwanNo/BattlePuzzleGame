using Puzzle.Core;
using TMPro;
using UnityEngine;

/// <summary>정찰병 한 개체의 걸음·피격·체력 바와 무리 숫자를 표시하는 재사용 배우다.</summary>
internal sealed class BattleRaiderView : MonoBehaviour
{
    internal RectTransform Root => (RectTransform)transform;
    internal LobbyRaiderView Visual { get; private set; }

    /// <summary>로비와 같은 <paramref name="actor"/>를 무리 수 아래에 놓는다.</summary>
    internal void Bind(LobbyRaiderView actor)
    {
        Visual = actor;
        Badge.SetParent(actor.Root, false);
        LobbyDefenseView.BindScout(actor, false);
    }

    [SerializeField] internal RectTransform Badge;
    [SerializeField] internal TextMeshProUGUI Number;
    internal BattleSummonField.Monster Monster;
    internal int RemainingHealth;
    internal int PendingDamage;
    internal int VisibleHealth => RemainingHealth + PendingDamage;
    internal int Pending;
    internal int GroupCount;
    internal bool Seen;
    internal bool Companion;
    internal bool Falling;
    internal float RecoilAt;
    internal Vector2 HitPosition;
}
