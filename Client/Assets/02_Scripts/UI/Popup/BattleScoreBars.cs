using UnityEngine;
using UnityEngine.UI;

/// <summary>대결 결과 한 줄에서 양쪽 바깥 가장자리부터 중앙까지 두 수치의 비율을 그린다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class BattleScoreBars : MaskableGraphic
{
    [SerializeField] private Color _opponentColor;
    private float _left;
    private float _right;

    /// <summary>내 값 <paramref name="mine"/>과 상대 값 <paramref name="theirs"/> 중 큰 쪽을 기준으로 <paramref name="progress"/>만큼 채운다.</summary>
    internal void SetValues(int mine, int theirs, float progress)
    {
        float largest = Mathf.Max(1, Mathf.Max(mine, theirs));
        _left = mine / largest * progress;
        _right = theirs / largest * progress;
        SetVerticesDirty();
    }

    /// <summary>영역 <paramref name="mesh"/>에 두 막대를 각각 한 사각형으로 그린다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = GetPixelAdjustedRect();
        float half = rect.width * 0.5f;
        AddBar(mesh, rect, rect.xMin, half * _left, color);
        AddBar(mesh, rect, rect.xMax, -half * _right, _opponentColor);
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="rect"/> 높이로 <paramref name="edge"/>부터 <paramref name="width"/>만큼
    /// <paramref name="tint"/>가 점차 옅어지는 막대를 그린다.</summary>
    private static void AddBar(VertexHelper mesh, Rect rect, float edge, float width, Color tint)
    {
        if (Mathf.Approximately(width, 0f))
        {
            return;
        }
        int start = mesh.currentVertCount;
        Color end = tint;
        end.a *= 0.28f;
        mesh.AddVert(new Vector3(edge, rect.yMin), tint, Vector2.zero);
        mesh.AddVert(new Vector3(edge, rect.yMax), tint, Vector2.zero);
        mesh.AddVert(new Vector3(edge + width, rect.yMax), end, Vector2.zero);
        mesh.AddVert(new Vector3(edge + width, rect.yMin), end, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start, start + 2, start + 3);
    }
}
