using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>정찰병 한 개체의 걸음·피격·체력 바와 무리 숫자를 표시하는 재사용 배우다.</summary>
internal sealed class BattleRaiderView : MonoBehaviour
{
    internal RectTransform Root => (RectTransform)transform;
    [SerializeField] internal RawImage Body;
    [SerializeField] internal RectTransform Bar;
    [SerializeField] internal RectTransform Fill;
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
    internal bool FacesLeft;
    internal bool Falling;
    internal float RecoilAt;
    internal Vector2 HitPosition;
}
