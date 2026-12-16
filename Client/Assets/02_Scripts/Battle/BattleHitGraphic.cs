using Puzzle.Core;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비 아틀라스의 화살·마법탄과 착탄 섬광, 트랩 보석에서 번지는 전격을 재생한다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class BattleHitGraphic : MaskableGraphic
{
    private Vector2 _source;
    private bool _arrow;
    private float _start;
    private float _trapProgress;
    internal BattleSummonField.CombatHit Hit { get; private set; }
    [SerializeField] internal RawImage Projectile;
    internal int CardCell { get; private set; } = -1;

    /// <summary><paramref name="cardCell"/>의 <paramref name="source"/> 지점에서 <paramref name="hit"/>에 해당하는 연출을 <paramref name="now"/>부터 시작한다.
    /// <paramref name="arrow"/>는 원거리 카드가 화살을 쓰는지 결정한다.</summary>
    internal void Show(int cardCell, Vector2 source, bool arrow, BattleSummonField.CombatHit hit, float now)
    {
        CardCell = cardCell;
        _source = source;
        _arrow = arrow;
        Hit = hit;
        _start = now;
        _trapProgress = 0f;
        Projectile.enabled = false;
        SetVerticesDirty();
    }

    /// <summary><paramref name="now"/>에 맞춰 실제 <paramref name="target"/>을 향해 탄을 날리거나 트랩을 발동하고 재생이 남았는지 반환한다.</summary>
    internal bool Refresh(Vector2 target, float now)
    {
        float elapsed = now - _start;
        if (Hit.IsTrap)
        {
            _trapProgress = Mathf.Clamp01(elapsed / 0.48f);
            SetVerticesDirty();
            return _trapProgress < 1f;
        }
        LobbyDefenseView.RenderProjectile(Projectile, _source, target, _arrow, elapsed, 38f);
        return elapsed < LobbyDefenseView.ImpactEnd;
    }

    /// <summary><paramref name="mesh"/>에 트랩 보석을 둘러싼 파동과 짧게 솟는 섬광을 그린다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!Hit.HasHit || !Hit.IsTrap)
        {
            return;
        }
        float fade = 1f - _trapProgress;
        float radius = Mathf.Lerp(9f, 28f, 1f - fade * fade);
        Color32 violet = new Color(0.53f, 0.24f, 0.88f, fade);
        Color32 mint = new Color(0.64f, 1f, 0.93f, fade);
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
