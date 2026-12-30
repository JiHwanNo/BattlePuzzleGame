using UnityEngine;
using UnityEngine.UI;

/// <summary>로비 해적과 배틀 정찰병의 초상, 기절 표시와 체력 막대를 관리한다.</summary>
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
    private int _direction = 2;
    private Vector2 _aim = Vector2.right;
    private LobbyDefenseBoard.EnemyKind _kind;
    private Texture2D _sheet;
    private float _fullHealthWidth;
    private float _healthSurfaceScale;

    /// <summary>옆으로 걸을 때 <paramref name="direction"/>을 화면 쪽으로 한 단계 돌려 해골의 눈과 장비가 함께 보이게 한다.</summary>
    internal static int WalkingDirection(int direction)
    {
        if (direction == 2)
        {
            return 1;
        }
        return direction == 6 ? 7 : direction;
    }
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

    /// <summary>공용 배우를 처음 만들 때 체력 막대의 표면을 연결한다.</summary>
    internal void Initialize()
    {
        LagoonUI.Surface(Track, Track.color);
        LagoonUI.Surface(Health, Health.color);
        _fullHealthWidth = Bar.rect.width - 2f * Fill.anchoredPosition.x;
        // 비활성 전장에서도 Surface가 찾아둔 캔버스 배율을 보존해, 체력이 바뀔 때마다 배율이 누적되지 않게 한다.
        _healthSurfaceScale = Health.pixelsPerUnitMultiplier;
        FitHealthSurface(Track, Track.pixelsPerUnitMultiplier);
        FitHealthSurface(Health, _healthSurfaceScale);
    }

    /// <summary>캔버스 기준 배율 <paramref name="surfaceScale"/>에 <paramref name="image"/>의 높이를 반영한다.
    /// 폭이 양 끝 테두리보다 짧으면 가로와 세로를 같은 비율로 줄인다.</summary>
    private static void FitHealthSurface(Image image, float surfaceScale)
    {
        Rect rect = image.rectTransform.rect;
        if (rect.width <= 0f || rect.height <= 0f)
        {
            return;
        }
        Sprite sprite = image.sprite;
        Vector4 border = sprite.border;
        float density = Mathf.Max(sprite.rect.height / rect.height, (border.x + border.z) / rect.width);
        image.pixelsPerUnitMultiplier = surfaceScale * density;
    }

    /// <summary>이동 또는 타격의 화면상 방향 <paramref name="aim"/>을 기억한다. 제자리에서는 마지막 방향을 유지한다.</summary>
    internal void Face(Vector2 aim)
    {
        if (aim != Vector2.zero)
        {
            _aim = aim.normalized;
            _direction = LobbyDefenseView.DirectionIndex(aim);
        }
    }

    /// <summary>해적 <paramref name="kind"/>의 전용 시트를 셀 너비 <paramref name="size"/>에 맞추고
    /// <paramref name="placing"/>과 <paramref name="stunned"/>에 따라 몸체와 상태 표시를 배치한다.</summary>
    internal void SetAppearance(LobbyDefenseBoard.EnemyKind kind, float size, bool placing, bool stunned)
    {
        if (_sheet == null || _kind != kind)
        {
            _kind = kind;
            string name = kind.ToString();
            if (kind == LobbyDefenseBoard.EnemyKind.Soldier)
            {
                name = "Cutlass";
            }
            else if (kind == LobbyDefenseBoard.EnemyKind.Guard)
            {
                name = "Helm";
            }
            _sheet = AssetManager.Instance.LoadResource<Texture2D>("Texture/LobbyRoster/Pirate" + name);
            Body.texture = _sheet;
        }
        float span = size * (placing ? 1.12f : 1.88f);
        if (LobbyDefenseBoard.IsBoss(kind))
        {
            span *= 1.19f;
        }
        Body.rectTransform.sizeDelta = Vector2.one * span;
        Body.uvRect = LobbyDefenseView.PoseRegion(WalkingDirection(_direction), false);
        Stun.enabled = stunned;
        Stun.rectTransform.sizeDelta = new Vector2(span, span * 1.09f);
        Stun.rectTransform.anchoredPosition = Vector2.up * span * .08f;
        Bar.anchoredPosition = Vector2.up * span * (stunned ? .64f : .45f);
    }

    /// <summary><paramref name="position"/>에 걸음 <paramref name="walk"/>, 반동 <paramref name="recoil"/>,
    /// 불투명도 <paramref name="fade"/>, 공격 <paramref name="strike"/>과 기술 자세 <paramref name="special"/>을 적용한다.</summary>
    internal void Move(Vector2 position, float walk, float recoil, float fade, float strike, bool special = false)
    {
        float facing = _aim.x < 0f ? -1f : 1f;
        position += _aim * (strike * 6f - recoil * 4f);
        position.y += Mathf.Abs(walk) * 3.2f;
        Root.anchoredPosition = position;
        RectTransform body = Body.rectTransform;
        // 대기·걷기·공격·특수 순서의 원화다. 안대와 무기가 반대 손으로 바뀌지 않게 실제 방향을 선택한다.
        int row = 0;
        if (strike > .12f)
        {
            row = 2;
        }
        else if (Stun.enabled || recoil > .55f || special)
        {
            row = 3;
        }
        else if (Mathf.Abs(walk) > .38f)
        {
            row = 1;
        }
        int direction = row == 2 ? _direction : WalkingDirection(_direction);
        Body.uvRect = new Rect(direction * .125f, (3 - row) * .25f, .125f, .25f);
        body.localScale = new Vector3(1f - Mathf.Abs(walk) * 0.045f, 1f + Mathf.Abs(walk) * 0.06f, 1f);
        body.localEulerAngles = new Vector3(0f, 0f, facing * (walk * 5f - strike * 11f + (1f - fade) * 40f));
        Color baseColor = Stun.enabled ? new Color32(194, 163, 255, 255) : _status;
        Color color = Color.Lerp(baseColor, new Color32(255, 128, 91, 255), recoil);
        color.a = fade;
        Body.color = color;
    }

    /// <summary><paramref name="health"/>와 <paramref name="maximum"/>의 비율을 표시하고 <paramref name="showFull"/>이면 최대 체력도 표시한다.</summary>
    internal void SetHealth(int health, int maximum, bool showFull)
    {
        bool visible = maximum > 0 && health > 0 && (showFull || health < maximum);
        Bar.gameObject.SetActive(visible);
        if (!visible)
        {
            return;
        }
        Vector2 size = Fill.sizeDelta;
        float width = _fullHealthWidth * Mathf.Clamp01((float)health / maximum);
        if (size.x != width)
        {
            Fill.sizeDelta = new Vector2(width, size.y);
            FitHealthSurface(Health, _healthSurfaceScale);
        }
    }
}
