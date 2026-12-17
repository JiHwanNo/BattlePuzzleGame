using UnityEngine;
using UnityEngine.UI;

/// <summary>일시정지 창과 버튼에 프리팹에서 지정한 모서리 반경, 테두리와 세로 그라데이션을 그린다.</summary>
internal sealed class PausePanelGraphic : MaskableGraphic
{
    private enum Shape
    {
        Panel,
        Highlight,
        Play
    }

    [SerializeField] private Shape _shape;
    [SerializeField, Min(0f)] private float _radius;
    [SerializeField, Min(0f)] private float _border;
    [SerializeField] private Color _edgeColor;
    [SerializeField] private Color _bottomColor;

    /// <summary>안쪽 면과 바깥 테두리를 같은 원호에서 계산해 <paramref name="helper"/>에 채운다.</summary>
    protected override void OnPopulateMesh(VertexHelper helper)
    {
        helper.Clear();
        Rect rect = rectTransform.rect;
        if (_shape == Shape.Play)
        {
            helper.AddVert(rect.min, color, Vector2.zero);
            helper.AddVert(new Vector2(rect.xMin, rect.yMax), color, Vector2.zero);
            helper.AddVert(new Vector2(rect.xMax, rect.center.y), color, Vector2.zero);
            helper.AddTriangle(0, 1, 2);
            return;
        }
        if (_shape == Shape.Highlight)
        {
            DrawHighlight(helper, rect);
            return;
        }
        float radius = Mathf.Min(_radius, Mathf.Min(rect.width, rect.height) * 0.5f);
        float border = Mathf.Min(radius, _border);
        int steps = Mathf.Clamp(Mathf.CeilToInt(radius * 0.4f), 3, 18);
        int count = (steps + 1) * 4;
        helper.AddVert(rect.center, Color.Lerp(_bottomColor, color, 0.5f), Vector2.zero);
        for (int i = 0; i < count; i++)
        {
            int corner = i / (steps + 1);
            float angle = (corner + (float)(i % (steps + 1)) / steps) * Mathf.PI * 0.5f;
            Vector2 normal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 center = new Vector2(corner == 0 || corner == 3 ? rect.xMax - radius : rect.xMin + radius,
                corner < 2 ? rect.yMax - radius : rect.yMin + radius);
            Vector2 inner = center + normal * (radius - border);
            Color fill = Color.Lerp(_bottomColor, color, Mathf.InverseLerp(rect.yMin, rect.yMax, inner.y));
            Color edge = border > 0f ? _edgeColor : fill;
            Color transparent = edge;
            transparent.a = 0f;
            helper.AddVert(inner, fill, Vector2.zero);
            helper.AddVert(inner, edge, Vector2.zero);
            helper.AddVert(center + normal * radius, edge, Vector2.zero);
            helper.AddVert(center + normal * (radius + 1f), transparent, Vector2.zero);
        }
        for (int i = 0; i < count; i++)
        {
            int current = 1 + i * 4;
            int next = 1 + (i + 1) % count * 4;
            helper.AddTriangle(0, next, current);
            // 안쪽 색과 테두리 색을 분리하고 바깥 1픽셀만 투명하게 만든다.
            for (int j = border > 0f ? 1 : 2; j <= 2; j++)
            {
                helper.AddTriangle(current + j, next + j, current + j + 1);
                helper.AddTriangle(current + j + 1, next + j, next + j + 1);
            }
        }
    }

    /// <summary>블록 묶음의 <paramref name="rect"/>를 감싸는 점선을 여러 오브젝트로 나누지 않고 <paramref name="helper"/>에 그린다.</summary>
    private void DrawHighlight(VertexHelper helper, Rect rect)
    {
        float radius = Mathf.Min(_radius, Mathf.Min(rect.width, rect.height) * 0.5f);
        for (int side = 0; side < 4; side++)
        {
            float angle = side * Mathf.PI * 0.5f;
            Vector2 normal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 tangent = new Vector2(-normal.y, normal.x);
            float length = side % 2 == 0 ? rect.height : rect.width;
            float width = side % 2 == 0 ? rect.width : rect.height;
            Vector2 center = rect.center + normal * (width * 0.5f - radius);
            int count = Mathf.Max(1, Mathf.RoundToInt((length - 2f * radius) / 9f));
            for (int i = 0; i < count; i++)
            {
                float offset = ((i + 0.5f) / count - 0.5f) * (length - 2f * radius);
                AddDash(helper, center + normal * radius + tangent * offset, normal);
            }
            Vector2 corner = center + tangent * (length * 0.5f - radius);
            for (int i = 0; i < 2; i++)
            {
                float turn = (i + 0.5f) * Mathf.PI * 0.25f;
                Vector2 direction = normal * Mathf.Cos(turn) + tangent * Mathf.Sin(turn);
                AddDash(helper, corner + direction * radius, direction);
            }
        }
    }

    /// <summary><paramref name="center"/>에서 바깥 방향 <paramref name="normal"/>에 수직인 선분을 <paramref name="helper"/>에 넣는다.</summary>
    private void AddDash(VertexHelper helper, Vector2 center, Vector2 normal)
    {
        Vector2 along = new Vector2(-normal.y, normal.x) * 2.5f;
        Vector2 across = normal * 1.5f;
        int start = helper.currentVertCount;
        helper.AddVert(center - along - across, color, Vector2.zero);
        helper.AddVert(center + along - across, color, Vector2.zero);
        helper.AddVert(center + along + across, color, Vector2.zero);
        helper.AddVert(center - along + across, color, Vector2.zero);
        helper.AddTriangle(start, start + 1, start + 2);
        helper.AddTriangle(start, start + 2, start + 3);
    }
}
