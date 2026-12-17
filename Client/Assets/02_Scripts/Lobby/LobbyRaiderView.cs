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
    private Color _status = Color.white;

    /// <summary>얼음 감속 <paramref name="slow"/>과 물의 젖음 <paramref name="wet"/>을 몸체 색으로 구별한다.</summary>
    internal void SetStatus(bool slow, bool wet)
    {
        _status = wet ? new Color32(80, 150, 255, 255) : Color.white;
        if (slow)
        {
            _status = wet ? new Color32(64, 210, 255, 255) : new Color32(143, 255, 255, 255);
        }
    }

    /// <summary>공유 원화 <paramref name="atlas"/>와 체력 막대의 표면을 생성 시 한 번 적용한다.</summary>
    internal void Initialize(Texture2D atlas)
    {
        Body.texture = atlas;
        LagoonUI.Surface(Track, Track.color);
        LagoonUI.Surface(Health, Health.color);
    }

    /// <summary>공용 시트의 <paramref name="region"/>을 셀 너비 <paramref name="size"/>에 맞추고
    /// <paramref name="placing"/>과 <paramref name="stunned"/>에 따라 몸체와 상태 표시를 배치한다.</summary>
    internal void SetAppearance(Rect region, float size, bool placing, bool stunned)
    {
        float span = size * (placing ? 0.96f : 1.64f);
        Body.rectTransform.sizeDelta = Vector2.one * span;
        Body.uvRect = region;
        Stun.enabled = stunned;
        Stun.rectTransform.sizeDelta = new Vector2(span, span * 1.09f);
        Stun.rectTransform.anchoredPosition = Vector2.up * span * .08f;
        Bar.anchoredPosition = Vector2.up * span * (stunned ? .67f : .53f);
    }

    /// <summary><paramref name="position"/>에 걸음 <paramref name="walk"/>, 반동 <paramref name="recoil"/>,
    /// 남은 불투명도 <paramref name="fade"/>와 공격 동작 <paramref name="strike"/>을 적용한다.</summary>
    internal void Move(Vector2 position, float walk, float recoil, float fade, float strike)
    {
        float facing = FacesLeft ? -1f : 1f;
        position.x += facing * (strike * 6f - recoil * 4f);
        position.y += Mathf.Abs(walk) * 3.2f;
        Root.anchoredPosition = position;
        RectTransform body = Body.rectTransform;
        body.localScale = new Vector3(facing * (1f - Mathf.Abs(walk) * 0.045f), 1f + Mathf.Abs(walk) * 0.06f, 1f);
        body.localEulerAngles = new Vector3(0f, 0f, facing * (walk * 5f - strike * 11f + (1f - fade) * 40f));
        Color baseColor = Stun.enabled ? new Color32(194, 163, 255, 255) : _status;
        Color color = Color.Lerp(baseColor, new Color32(255, 128, 91, 255), recoil);
        color.a = fade;
        Body.color = color;
    }

    /// <summary><paramref name="health"/>와 <paramref name="maximum"/>의 비율을 표시하고 <paramref name="showFull"/>이면 최대 체력도 표시한다.</summary>
    internal void SetHealth(int health, int maximum, bool showFull)
    {
        Bar.gameObject.SetActive(health > 0 && (showFull || health < maximum));
        Fill.sizeDelta = new Vector2(36f * Mathf.Clamp01((float)health / maximum), 5f);
    }
}
