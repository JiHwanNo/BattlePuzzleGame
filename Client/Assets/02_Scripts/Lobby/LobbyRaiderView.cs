using UnityEngine;
using UnityEngine.UI;

/// <summary>로비의 적 한 기에 필요한 초상과 기절 표시, 체력 막대를 보관한다.</summary>
internal sealed class LobbyRaiderView : MonoBehaviour
{
    [SerializeField] internal RawImage Body;
    [SerializeField] internal Image Stun;
    [SerializeField] internal Image Track;
    [SerializeField] internal Image Health;

    internal RectTransform Root => (RectTransform)transform;
    internal RectTransform Bar => Track.rectTransform;
    internal RectTransform Fill => Health.rectTransform;
    internal LobbyDefenseBoard.Monster Monster;
    internal bool Seen;
    internal bool FacesLeft;

    /// <summary>공유 원화 <paramref name="atlas"/>와 체력 막대의 표면을 생성 시 한 번 적용한다.</summary>
    internal void Initialize(Texture2D atlas)
    {
        Body.texture = atlas;
        LagoonUI.Surface(Track, Track.color);
        LagoonUI.Surface(Health, Health.color);
    }
}
