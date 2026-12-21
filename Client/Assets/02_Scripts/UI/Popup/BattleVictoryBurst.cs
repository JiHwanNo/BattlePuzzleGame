using UnityEngine;
using UnityEngine.UI;

/// <summary>승리 문구 뒤의 햇살, 양쪽에서 터지는 색종이와 별빛을 하나의 UI 메시로 그린다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class BattleVictoryBurst : MaskableGraphic
{
    private const float Duration = 2.7f;
    private const float Circle = 2f * Mathf.PI;
    [SerializeField] private Color[] _confetti;
    private float _elapsed;

    /// <summary>판정이 공개된 프레임에 승리 연출을 시작한다.</summary>
    internal void Play()
    {
        _elapsed = 0f;
        enabled = true;
    }

    /// <summary>결과창과 같은 시간 기준으로 재생하고 마지막 조각이 사라지면 갱신을 멈춘다.</summary>
    private void Update()
    {
        if (Main.Instance.IsAppInactive)
        {
            return;
        }
        _elapsed += Time.unscaledDeltaTime;
        if (_elapsed >= Duration)
        {
            enabled = false;
            return;
        }
        SetVerticesDirty();
    }

    /// <summary>제목 중심을 원점으로 <paramref name="mesh"/>에 뒤쪽 빛부터 차례로 쌓는다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        DrawSunburst(mesh);
        DrawConfetti(mesh);
        DrawStars(mesh);
    }

    /// <summary><paramref name="mesh"/>에 바깥으로 흐려지는 금빛 광채와 회전하는 빛줄기를 그린다.</summary>
    private void DrawSunburst(VertexHelper mesh)
    {
        float open = Mathf.SmoothStep(0f, 1f, _elapsed / 0.22f);
        float fade = Mathf.SmoothStep(1f, 0f, (_elapsed - 0.55f) / 1.65f);
        if (fade <= 0f)
        {
            return;
        }
        Color light = color;
        light.a *= fade * (1f - 0.4f * open);
        Vector2 radius = new Vector2(370f, 212f) * (0.35f + open * 0.65f);
        int center = mesh.currentVertCount;
        mesh.AddVert(Vector2.zero, light, Vector2.zero);
        for (int i = 0; i <= 40; i++)
        {
            Vector2 edge = Vector2.Scale(Direction(i * Circle / 40f), radius);
            mesh.AddVert(edge, Color.clear, Vector2.zero);
            if (i > 0)
            {
                mesh.AddTriangle(center, center + i + 1, center + i);
            }
        }
        for (int i = 0; i < 18; i++)
        {
            float angle = i * Circle / 18f + _elapsed * 0.42f;
            float width = i % 2 == 0 ? 0.10f : 0.055f;
            Vector2 size = radius * (i % 2 == 0 ? 1.24f : 1f);
            int start = mesh.currentVertCount;
            mesh.AddVert(Vector2.zero, light, Vector2.zero);
            mesh.AddVert(Vector2.Scale(Direction(angle + width), size), Color.clear, Vector2.zero);
            mesh.AddVert(Vector2.Scale(Direction(angle - width), size), Color.clear, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }
    }

    /// <summary><paramref name="mesh"/>의 양쪽에서 색종이를 쏘고 회전·낙하시키며 프로필 높이에서 지운다.</summary>
    private void DrawConfetti(VertexHelper mesh)
    {
        for (int i = 0; i < 68; i++)
        {
            float t = _elapsed - (i * 17 % 31) * 0.012f;
            if (t < 0f)
            {
                continue;
            }
            // 인덱스별로 발사 속도와 각도를 분산해 게임 난수에 영향을 주지 않는다.
            float speed = 335f + (i * 73 % 287);
            float height = -97f + speed * t - 305f * t * t;
            if (height < -150f)
            {
                continue;
            }
            float side = i % 2 == 0 ? -1f : 1f;
            float spread = (i * 137 % 390) - 115f;
            float x = 154f + spread * (1f - Mathf.Exp(-2.6f * t)) + 18f * Mathf.Sin(6f * t + i);
            Vector2 center = new Vector2(side * x, height);
            Color tint = _confetti[i % _confetti.Length];
            tint.a *= Mathf.SmoothStep(0f, 1f, (height + 150f) / 68f);
            Vector2 axis = Direction(i + side * t * (3f + i % 6));
            Vector2 along = axis * (5f + i % 6);
            Vector2 across = new Vector2(-axis.y, axis.x) * (1f + 3.6f * Mathf.Abs(Mathf.Sin(8f * t + i)));
            int start = mesh.currentVertCount;
            mesh.AddVert(center - along - across, tint, Vector2.zero);
            mesh.AddVert(center - along + across, tint, Vector2.zero);
            mesh.AddVert(center + along + across, tint, Vector2.zero);
            mesh.AddVert(center + along - across, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }

    /// <summary><paramref name="mesh"/>에서 제목 둘레를 따라 네 갈래 별빛을 시차를 두고 두 번 밝힌다.</summary>
    private void DrawStars(VertexHelper mesh)
    {
        for (int i = 0; i < 24; i++)
        {
            float t = (_elapsed - 0.12f - (i * 7 % 24) * 0.085f) / 0.62f;
            if (t <= 0f || t >= 1f)
            {
                continue;
            }
            Vector2 orbit = Direction(i * Circle / 12f + (i / 12) * 0.26f);
            Vector2 center = Vector2.Scale(orbit, new Vector2(209f + i % 4 * 32f, 106f)) + Vector2.up * (32f * t);
            float size = (16f + i % 3 * 5f) * Mathf.Sin(Mathf.PI * t);
            int start = mesh.currentVertCount;
            mesh.AddVert(center, Color.white, Vector2.zero);
            for (int j = 0; j < 8; j++)
            {
                Vector2 offset = Direction(j * Circle / 8f) * (j % 2 == 0 ? size : size * 0.26f);
                offset.x *= 0.72f;
                mesh.AddVert(center + offset, j % 2 == 0 ? color : Color.white, Vector2.zero);
            }
            for (int j = 0; j < 8; j++)
            {
                mesh.AddTriangle(start, start + 1 + (j + 1) % 8, start + 1 + j);
            }
        }
    }

    /// <summary>라디안 각도 <paramref name="angle"/>에 해당하는 단위 방향을 반환한다.</summary>
    private static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
}
