using Puzzle.Core;
using UnityEngine;
using UnityEngine.UI;

/// <summary>화살·마법탄, 방울펭귄의 마무리 사격과 트랩 전격을 표시한다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class BattleHitGraphic : MaskableGraphic
{
    internal const float TrapDuration = 0.48f;
    private Vector2 _source;
    private bool _arrow;
    private float _start;
    private float _trapProgress;
    private bool _drawTrap;
    private int _bubbleDirection = -1;
    private float _bubbleAge;
    private float _bubbleSize;
    private Vector2 _bubbleTarget;
    // 공격 그림으로 바뀌는 순간 총구에서 물방울을 날린다.
    internal const float BubbleRelease = .16f;
    private static readonly Vector2[] DropRing = BuildRing(16, Vector2.right, Vector2.up);
    private static readonly Vector2[] ShineRing = BuildRing(12, new Vector2(.25f, .15f), new Vector2(-.1f, .17f));
    // Attack의 발사 시점 회전·크기와 발 피벗을 반영한 총구 중심이다. 남쪽부터 8방향 순서다.
    private static readonly Vector2[] BubbleTips =
    {
        new Vector2(.113f, -.174f), new Vector2(.328f, -.131f),
        new Vector2(.392f, -.069f), new Vector2(.358f, -.012f),
        new Vector2(.380f, .018f), new Vector2(-.358f, -.012f),
        new Vector2(-.392f, -.069f), new Vector2(-.328f, -.131f)
    };
    private Color _tint;
    private Vector2 _previous;
    internal BattleSummonField.CombatHit Hit { get; private set; }
    [SerializeField] internal RawImage Projectile;
    internal int CardCell { get; private set; } = -1;

    /// <summary><paramref name="cardCell"/>의 <paramref name="source"/> 지점에서 <paramref name="hit"/>에 해당하는 연출을 <paramref name="now"/>부터 시작한다.
    /// <paramref name="arrow"/>는 화살 여부, <paramref name="effect"/>는 색, <paramref name="previous"/>는 번개 출발점, <paramref name="bubbleDirection"/>은 물방울 방향(-1은 일반 탄)이다.</summary>
    internal void Show(int cardCell, Vector2 source, bool arrow, BattleSummonField.CombatHit hit, float now, TrapEffect effect, Vector2 previous, int bubbleDirection = -1)
    {
        _drawArc = false;
        _drawTrap = false;
        _bubbleDirection = bubbleDirection;
        _bubbleAge = 0f;
        CardCell = cardCell;
        _source = source;
        _arrow = arrow;
        Hit = hit;
        _start = now;
        Projectile.enabled = false;
        if (hit.IsTrap)
        {
            ShowTrap(effect, previous, source, 0f);
        }
        else
        {
            SetVerticesDirty();
        }
    }

    /// <summary>로비와 배틀에서 <paramref name="effect"/> 발동 후 <paramref name="elapsed"/>초의 섬광을 그린다.
    /// 번개는 <paramref name="previous"/>에서 이번 <paramref name="target"/>까지 이어진다.</summary>
    internal void ShowTrap(TrapEffect effect, Vector2 previous, Vector2 target, float elapsed)
    {
        Projectile.enabled = false;
        _drawArc = false;
        _drawTrap = true;
        _bubbleDirection = -1;
        _source = target;
        _previous = previous;
        _tint = effect == TrapEffect.Stun ? new Color(0.53f, 0.24f, 0.88f) : LobbyDefenseView.TrapTint(effect);
        _trapProgress = Mathf.Clamp01(elapsed / TrapDuration);
        SetVerticesDirty();
    }

    /// <summary><paramref name="now"/>에 맞춰 실제 <paramref name="target"/>을 향해 탄을 날리거나 트랩을 발동하고 재생이 남았는지 반환한다.</summary>
    internal bool Refresh(Vector2 target, float now)
    {
        float elapsed = now - _start;
        if (Hit.IsTrap)
        {
            _trapProgress = Mathf.Clamp01(elapsed / TrapDuration);
            SetVerticesDirty();
            return _trapProgress < 1f;
        }
        if (_bubbleDirection >= 0)
        {
            if (elapsed > BubbleRelease && elapsed < LobbyDefenseView.ImpactEnd)
            {
                ShowBubble(_source, target, _bubbleDirection, elapsed, LobbyDefenseView.CellWidth * 1.92f);
            }
            return elapsed < LobbyDefenseView.ImpactEnd;
        }
        LobbyDefenseView.RenderProjectile(Projectile, _source, target, _arrow, elapsed, 38f);
        return elapsed < LobbyDefenseView.ImpactEnd;
    }

    /// <summary><paramref name="source"/>의 사수가 <paramref name="target"/>으로 쏜 물방울을 표시한다.
    /// <paramref name="direction"/>은 총구 방향, <paramref name="age"/>는 경과 초, <paramref name="size"/>는 유닛 한 칸의 표시 너비다.</summary>
    internal void ShowBubble(Vector2 source, Vector2 target, int direction, float age, float size)
    {
        Projectile.enabled = false;
        _drawArc = false;
        _drawTrap = false;
        _bubbleDirection = direction;
        _bubbleAge = age;
        _bubbleSize = size;
        _bubbleTarget = target;
        _source = source;
        SetVerticesDirty();
    }

    /// <summary><paramref name="mesh"/>에 총구에서 자라는 물방울과 착탄 후 여덟 갈래로 퍼지는 물방울을 그린다.</summary>
    private void DrawBubble(VertexHelper mesh)
    {
        float travel = Mathf.InverseLerp(BubbleRelease, LobbyDefenseView.ImpactTime, _bubbleAge);
        float burst = Mathf.InverseLerp(LobbyDefenseView.ImpactTime, LobbyDefenseView.ImpactEnd, _bubbleAge);
        if (travel <= 0f || burst >= 1f)
        {
            return;
        }
        float radius = _bubbleSize * (.085f + .045f * travel);
        if (burst > 0f)
        {
            float spread = radius * (1f + burst * 1.6f);
            float dropRadius = radius * .33f * (1f - burst);
            for (int i = 0; i < DropRing.Length; i += 2)
            {
                WaterDrop(mesh, _bubbleTarget + DropRing[i] * spread, dropRadius);
            }
            return;
        }
        Vector2 tip = _source + BubbleTips[_bubbleDirection] * _bubbleSize;
        Vector2 center = Vector2.Lerp(tip, _bubbleTarget, travel);
        center.y += _bubbleSize * .16f * Mathf.Sin(Mathf.PI * travel);
        WaterDrop(mesh, center, radius);
    }

    /// <summary>두 축 <paramref name="major"/>, <paramref name="minor"/>로 만든 타원의 둘레를
    /// <paramref name="sides"/>등분해 모든 물방울이 공유할 좌표를 한 번 계산한다.</summary>
    private static Vector2[] BuildRing(int sides, Vector2 major, Vector2 minor)
    {
        Vector2[] ring = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float angle = i * 2f * Mathf.PI / sides;
            ring[i] = major * Mathf.Cos(angle) + minor * Mathf.Sin(angle);
        }
        return ring;
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="center"/>에 반지름 <paramref name="radius"/>의 투명한 방울과 반사광을 그린다.</summary>
    private static void WaterDrop(VertexHelper mesh, Vector2 center, float radius)
    {
        int start = mesh.currentVertCount;
        mesh.AddVert(center, new Color32(169, 250, 236, 235), Vector2.zero);
        foreach (Vector2 point in DropRing)
        {
            mesh.AddVert(center + point * radius, new Color32(45, 177, 177, 245), Vector2.zero);
        }
        for (int i = 0; i < DropRing.Length; i++)
        {
            mesh.AddTriangle(start, start + 1 + (i + 1) % DropRing.Length, start + 1 + i);
        }
        Vector2 shine = center + new Vector2(-.35f, .46f) * radius;
        start = mesh.currentVertCount;
        mesh.AddVert(shine, Color.white, Vector2.zero);
        foreach (Vector2 point in ShineRing)
        {
            mesh.AddVert(shine + point * radius, Color.white, Vector2.zero);
        }
        for (int i = 0; i < ShineRing.Length; i++)
        {
            mesh.AddTriangle(start, start + 1 + (i + 1) % ShineRing.Length, start + 1 + i);
        }
    }

    /// <summary><paramref name="mesh"/>에 마무리 물방울 또는 트랩의 파동과 섬광을 그린다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (_drawArc)
        {
            DrawArc(mesh);
            return;
        }
        if (_bubbleDirection >= 0)
        {
            DrawBubble(mesh);
            return;
        }
        if (!_drawTrap)
        {
            return;
        }
        float fade = 1f - _trapProgress;
        float radius = Mathf.Lerp(9f, 28f, 1f - fade * fade);
        Color32 violet = new Color(_tint.r, _tint.g, _tint.b, fade);
        Color32 mint = new Color(1f, 1f, 0.93f, fade);
        if (_previous != _source)
        {
            Vector2 mid = (_previous + _source) * .5f + Vector2.up * 5f;
            Stroke(mesh, _previous, mid, 4f, violet);
            Stroke(mesh, mid, _source, 4f, violet);
            Stroke(mesh, _previous, mid, 1.5f, mint);
            Stroke(mesh, mid, _source, 1.5f, mint);
        }
        Vector2 previous = _source + Vector2.right * radius;
        for (int side = 1; side <= 16; side++)
        {
            float angle = side * Mathf.PI / 8f;
            Vector2 next = _source + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.52f) * radius;
            Stroke(mesh, previous, next, 3.2f * fade, violet);
            Stroke(mesh, previous, next, 1.4f * fade, mint);
            previous = next;
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 basePoint = _source + Vector2.right * (side * radius * 0.44f);
            Vector2 bend = basePoint + new Vector2(side * 4f, 9f * fade);
            Vector2 notch = bend + Vector2.left * (side * 6f);
            Vector2 tip = notch + new Vector2(side * 5f, 12f * fade);
            Stroke(mesh, basePoint, bend, 2.4f, mint);
            Stroke(mesh, bend, notch, 2.4f, mint);
            Stroke(mesh, notch, tip, 2.4f, mint);
        }
    }

    private bool _drawArc;
    private float _arcAge;
    private int _arcOrder;
    private readonly Vector2[] _arcPath = new Vector2[15];

    /// <summary>지정된 두 몸체 사이의 전격을 타격 전후의 경과 시간에 맞춘다.</summary>
    internal void ShowArc(Vector2 start, Vector2 end, float age, int order)
    {
        _drawArc = true;
        _previous = start;
        _source = end;
        _arcAge = age;
        _arcOrder = order;
        Projectile.enabled = false;
        SetVerticesDirty();
    }

    /// <summary>첫 대상과 다음 대상 사이의 전류는 중간 칸을 비켜 가도록 바깥으로 휘어진다.</summary>
    private void TraceArc()
    {
        Vector2 span = _source - _previous;
        Vector2 side = new Vector2(-span.y, span.x).normalized;
        float bend = _arcOrder > 0 ? Mathf.Min(span.magnitude * .55f, 41f) : 0f;
        float flicker = Mathf.Floor((_arcAge + .12f) * 21f);
        for (int n = 0; n < _arcPath.Length; n++)
        {
            float u = n / 14f;
            float arc = Mathf.Sin(u * Mathf.PI);
            float zig = Mathf.Sin((_arcOrder == 0 ? 1.14f : 2.58f) * n + flicker * .83f) * 3.3f;
            float offset = arc * zig + Mathf.Pow(Mathf.Max(0f, arc), .67f) * bend;
            _arcPath[n] = _previous + u * span + side * offset;
        }
    }

    /// <summary>분절된 한 줄의 전류를 그리며 양끝을 조금 겹쳐 이음새를 메운다.</summary>
    private void ArcLayer(VertexHelper mesh, float reach, float width, Color color)
    {
        for (int n = 0; n < 14 && n < reach; n++)
        {
            Vector2 a = _arcPath[n];
            Vector2 b = Vector2.Lerp(a, _arcPath[n + 1], reach - n);
            Vector2 overlap = (b - a).normalized * width * .23f;
            Stroke(mesh, a - overlap, b + overlap, width, color);
        }
    }

    /// <summary>실제 도달한 순간에만 표적에 작은 전기 불꽃을 튀긴다.</summary>
    private void DrawArc(VertexHelper mesh)
    {
        TraceArc();
        float fade = 1f - Mathf.SmoothStep(0f, 1f, (_arcAge - .028f) / .145f);
        float reach = 14f * Mathf.Clamp01(1f + _arcAge / .12f);
        if (fade > .01f)
        {
            ArcLayer(mesh, reach, 6.3f, new Color(.36f, .12f, .77f, .5f * fade));
            ArcLayer(mesh, reach, 4.25f, new Color(1f, .67f, .015f, fade));
            ArcLayer(mesh, reach, 2.45f, new Color(1f, .96f, .16f, fade));
            ArcLayer(mesh, reach, 1.27f, new Color(1f, 1f, 1f, fade));
        }
        if (_arcAge < 0f)
        {
            return;
        }
        float progress = Mathf.Clamp01(_arcAge / .235f);
        for (int n = 0; n < 8; n++)
        {
            float angle = (n + .35f) * Mathf.PI * .25f;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 a = _source + direction * (3f + progress * 17f);
            Vector2 b = a + direction * ((n % 2 == 0 ? 12f : 7f) * (1f - progress));
            Stroke(mesh, a, b, 2.7f, new Color(1f, .67f, 0f, 1f - progress));
            Stroke(mesh, a, b, 1.25f, new Color(1f, 1f, .85f, 1f - progress));
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="start"/>에서 <paramref name="end"/>까지 <paramref name="width"/> 두께로 <paramref name="tint"/> 색 선을 그린다.</summary>
    private static void Stroke(VertexHelper mesh, Vector2 start, Vector2 end, float width, Color32 tint)
    {
        Vector2 direction = (end - start).normalized;
        Vector2 offset = new Vector2(-direction.y, direction.x) * (width * 0.5f);
        int index = mesh.currentVertCount;
        mesh.AddVert(start + offset, tint, Vector2.zero);
        mesh.AddVert(end + offset, tint, Vector2.zero);
        mesh.AddVert(end - offset, tint, Vector2.zero);
        mesh.AddVert(start - offset, tint, Vector2.zero);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}
