using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>하나의 캔버스 메시로 방울의 반사광, 별, 피벗 파동과 보드 가장자리를 그린다.</summary>
internal sealed partial class JellyPopView
{
    private static readonly Color Mint = new Color32(110, 255, 220, 255);
    private static readonly Color Gold = new Color32(255, 210, 54, 255);
    private const float Circle = Mathf.PI * 2f;
    private static readonly Vector2[] Droplets = Directions(10);
    private static readonly Vector2[] Rim = Directions(24);
    private static readonly Vector2[] Rays = Directions(18);
    private static readonly Vector2[] Spray = Directions(9, Capacity);
    private bool _ending;
    private HexOutline _hexOutline;

    /// <summary>보드 연결 시 한 번만 구한 셀 단위 꼭짓점, 연결부의 바깥 방향, 경로 누적 길이다.</summary>
    private sealed class HexOutline
    {
        internal readonly Vector2[] Points;
        internal readonly Vector2[] Joins;
        internal readonly float[] Lengths;
        internal readonly float TopLength;
        internal readonly float Perimeter;

        /// <summary><paramref name="view"/>의 피벗 경로를 닫고 각 꼭짓점에서 두 변의 테두리가 빈틈없이 만나도록 보정한다.</summary>
        internal HexOutline(PuzzleBoardView view)
        {
            IReadOnlyList<Vector3> vertices = view.BuildPivotOutline(out int topEdges);
            int count = vertices.Count;
            Points = new Vector2[count + 1];
            Joins = new Vector2[count + 1];
            Lengths = new float[count + 1];
            for (int i = 0; i <= count; i++)
            {
                Points[i] = vertices[i % count] / view.cellSize;
                if (i > 0)
                {
                    Lengths[i] = Lengths[i - 1] + Vector2.Distance(Points[i - 1], Points[i]);
                }
            }
            Vector2 incoming = (Points[count] - Points[count - 1]).normalized;
            for (int i = 0; i < count; i++)
            {
                Vector2 outgoing = (Points[i + 1] - Points[i]).normalized;
                Vector2 tangent = (incoming + outgoing) / (1f + Vector2.Dot(incoming, outgoing));
                Joins[i] = new Vector2(-tangent.y, tangent.x);
                incoming = outgoing;
            }
            Joins[count] = Joins[0];
            TopLength = Lengths[topEdges];
            Perimeter = Lengths[count];
        }
    }

    /// <summary>살아 있는 효과만 <paramref name="mesh"/>에 그린다. 최대 64개 블록에서 정점 수를 제한한다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (_cell <= 0 || !_drawn)
        {
            return;
        }
        DrawBorder(mesh);
        for (int i = 0; i < _pops.Length; i++)
        {
            PopData pop = _pops[i];
            float age = (_now - pop.Start) / Life;
            if (pop.Color.a > 0f && age >= 0 && age < 1f)
            {
                DrawPop(mesh, _origin + pop.Cell * _cell, pop.Color, age, i);
            }
        }
        if (_score != null)
        {
            foreach (PopData label in _labels)
            {
                float age = (_now - label.Start) / .68f;
                if (age > 0 && age < 1f)
                {
                    DrawTrail(mesh, label, age);
                }
            }
        }
        float wave = (_now - _waveAt) / .45f;
        if (wave < 1f)
        {
            Ring(mesh, _origin + _wave * _cell, _cell * (.4f + wave * 2.4f), _cell * .105f * (1f - wave), Fade(Gold, 1f - wave));
        }
        float banner = (_now - _bannerAt) / .9f;
        if (banner < 1f)
        {
            Vector2 center = BannerPosition();
            for (int i = 0; i < 18; i++)
            {
                Vector2 ray = Rays[i];
                Vector2 tip = Vector2.Scale(ray, new Vector2(2.65f, .96f)) * _cell;
                Vector2 offset = _cell * .14f * new Vector2(-ray.y, ray.x);
                Color light = Fade(_banner.color, (1f - banner) * .68f);
                Triangle(mesh, center, center + tip - offset, center + tip + offset, light);
                if (i % 2 == 0)
                {
                    Bubble(mesh, center + tip * (.8f + banner * .6f), _cell * .17f * (1f - banner), _banner.color);
                }
            }
        }
    }

    /// <summary><paramref name="label"/>의 득점 방울이 <paramref name="age"/>에 따라 점수판으로 날아가는 궤적을 <paramref name="mesh"/>에 그린다.</summary>
    private void DrawTrail(VertexHelper mesh, PopData label, float age)
    {
        Vector2 start = _origin + _cell * label.Cell;
        for (int i = 6; i >= 0; i--)
        {
            float t = age * 1.2f - i * .032f;
            if (t <= 0 || t >= 1f)
            {
                continue;
            }
            Vector2 pos = Vector2.Lerp(start, _target, t * t);
            pos += new Vector2(-1f, 2f) * (_cell * Mathf.Sin(t * Mathf.PI));
            float size = _cell * (.16f - i * .022f);
            if (i == 0)
            {
                Bubble(mesh, pos, size, label.Color);
            }
            else
            {
                Spark(mesh, pos, size, i % 2 == 0 ? Color.white : label.Color);
            }
        }
    }

    /// <summary>파괴된 <paramref name="center"/>에서 <paramref name="tint"/> 색을 흩뿌린다.
    /// <paramref name="age"/>와 <paramref name="seed"/>로 <paramref name="mesh"/> 안의 각 방울을 다르게 움직인다.</summary>
    private void DrawPop(VertexHelper mesh, Vector2 center, Color tint, float age, int seed)
    {
        float left = 1f - age;
        float spread = 1f - left * left * left;
        float flash = Mathf.Clamp01(1f - age * 2.5f);
        if (flash > 0)
        {
            Ring(mesh, center, _cell * (.22f + spread * .48f), _cell * flash * .1f, Fade(Color.white, flash));
            Spark(mesh, center, _cell * .56f * flash, Fade(Color.white, flash));
        }
        for (int i = 0; i < 9; i++)
        {
            float variation = (i * 13 + seed * 7) % 17 / 17f;
            Vector2 d = Spray[seed * 9 + i] * (spread * (.45f + variation * .65f));
            d.y += .35f * age - .96f * age * age;
            Vector2 pos = center + d * _cell;
            float size = _cell * (.075f + .086f * variation) * left;
            if (i % 3 == 0)
            {
                Spark(mesh, pos, size * 1.32f, Color.Lerp(Gold, Color.white, .65f));
            }
            else
            {
                Bubble(mesh, pos, size, tint);
            }
        }
    }

    /// <summary><paramref name="mesh"/>에 피버 잔량과 보드 가장자리의 방울, 종료 임박 신호를 표시한다.</summary>
    private void DrawBorder(VertexHelper mesh)
    {
        if (_feverLeft <= 0 && !_pivot && !_ending)
        {
            return;
        }
        Color tint = _pivot ? Gold : Mint;
        if (_ending)
        {
            tint = new Color32(255, 104, 94, 255);
        }
        float pulse = .5f + .5f * Mathf.Cos(_now * Circle);
        if (_hexOutline != null)
        {
            DrawHexBorder(mesh, tint, pulse);
            return;
        }
        if (_feverLeft > 0f)
        {
            Vector2 bar = new Vector2(_bounds.width * _feverLeft, _cell * .064f);
            Quad(mesh, new Vector2(_bounds.xMin + bar.x * .5f, _bounds.yMax + _cell * .045f), bar, Mint);
        }
        for (int j = 0; j < 4; j++)
        {
            bool horizontal = j % 2 == 0;
            float side = j < 2 ? 1f : -1f;
            Vector2 axis = horizontal ? Vector2.right : Vector2.up;
            Vector2 normal = horizontal ? Vector2.up : Vector2.right;
            float length = horizontal ? _bounds.width : _bounds.height;
            float radius = horizontal ? _bounds.height * .5f : _bounds.width * .5f;
            Vector2 origin = _bounds.center + normal * (side * radius);
            if (_ending || _feverLeft > 0f)
            {
                Quad(mesh, origin, axis * length + normal * _cell * (.03f + .04f * pulse), Fade(tint, .45f + .52f * pulse));
            }
            for (int k = 0; k < 9; k++)
            {
                float t = Mathf.Repeat(k / 9f + .11f * _now, 1f);
                Vector2 pos = origin + axis * ((t - .5f) * length * side);
                float size = _cell * (.065f + .032f * Mathf.Sin(_now * 8f + k));
                Bubble(mesh, pos, size, k % 2 == 0 ? tint : Color.white);
            }
        }
    }

    /// <summary>육각 칸의 바깥 변을 따라 <paramref name="mesh"/>에 <paramref name="tint"/> 테두리를 그린다.
    /// <paramref name="pulse"/>는 테두리의 맥동이며 방울은 꼭짓점 간격과 무관하게 같은 속도로 이동한다.</summary>
    private void DrawHexBorder(VertexHelper mesh, Color tint, float pulse)
    {
        HexOutline outline = _hexOutline;
        if (_ending || _feverLeft > 0f)
        {
            float half = .015f + .02f * pulse;
            HexStrip(mesh, outline.Perimeter, -half, half, Fade(tint, .45f + .52f * pulse));
        }
        if (_feverLeft > 0f)
        {
            HexStrip(mesh, outline.TopLength * _feverLeft, .013f, .077f, Mint);
        }
        const int count = 36;
        float spacing = outline.Perimeter / count;
        float travel = Mathf.Repeat(_now * .99f, count);
        int passed = Mathf.FloorToInt(travel);
        int edge = 0;
        for (int i = 0; i < count; i++)
        {
            float distance = (i + travel - passed) * spacing;
            while (edge + 2 < outline.Lengths.Length && distance > outline.Lengths[edge + 1])
            {
                edge++;
            }
            float t = Mathf.InverseLerp(outline.Lengths[edge], outline.Lengths[edge + 1], distance);
            Vector2 point = Vector2.Lerp(outline.Points[edge], outline.Points[edge + 1], t);
            int bubble = (i + count - passed) % count;
            float size = _cell * (.065f + .032f * Mathf.Sin(_now * 8f + bubble));
            Bubble(mesh, _origin + point * _cell, size, bubble % 2 == 0 ? tint : Color.white);
        }
    }

    /// <summary>외곽 시작점부터 <paramref name="length"/>까지 안팎 간격 <paramref name="inner"/>, <paramref name="outer"/>를 유지한
    /// <paramref name="tint"/> 띠를 <paramref name="mesh"/>에 넣는다. 마지막 선분은 잔량에 맞춰 자른다.</summary>
    private void HexStrip(VertexHelper mesh, float length, float inner, float outer, Color tint)
    {
        HexOutline outline = _hexOutline;
        for (int i = 0; i + 1 < outline.Points.Length && outline.Lengths[i] < length; i++)
        {
            float t = Mathf.InverseLerp(outline.Lengths[i], outline.Lengths[i + 1], length);
            Vector2 start = _origin + outline.Points[i] * _cell;
            Vector2 end = _origin + Vector2.Lerp(outline.Points[i], outline.Points[i + 1], t) * _cell;
            Vector2 a = outline.Joins[i] * _cell;
            Vector2 b = Vector2.Lerp(outline.Joins[i], outline.Joins[i + 1], t) * _cell;
            FourCorners(mesh, start + a * inner, start + a * outer, end + b * outer, end + b * inner, tint);
        }
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="p"/> 중심의 반지름 <paramref name="r"/>인
    /// <paramref name="tint"/> 방울과 왼쪽 위 반사광을 함께 그린다.</summary>
    private static void Bubble(VertexHelper mesh, Vector2 p, float r, Color tint)
    {
        int start = mesh.currentVertCount;
        mesh.AddVert(p + new Vector2(-r * .25f, r * .3f), Color.Lerp(tint, Color.white, .65f), Vector2.zero);
        for (int i = 0; i < 10; i++)
        {
            mesh.AddVert(p + Droplets[i] * r, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1 + (i + 1) % 10, start + i + 1);
        }
        Spark(mesh, p + new Vector2(-r * .32f, r * .43f), r * .42f, Color.white);
    }

    /// <summary><paramref name="mesh"/>에 중심 <paramref name="p"/>, 반지름 <paramref name="r"/>,
    /// 두께 <paramref name="width"/>와 <paramref name="tint"/>를 사용해 원을 그린다.</summary>
    private static void Ring(VertexHelper mesh, Vector2 p, float r, float width, Color tint)
    {
        int start = mesh.currentVertCount;
        for (int i = 0; i <= 24; i++)
        {
            Vector2 d = Rim[i % Rim.Length];
            mesh.AddVert(p + d * r, tint, Vector2.zero);
            mesh.AddVert(p + d * (r + width), tint, Vector2.zero);
            if (i > 0)
            {
                int v = start + 2 * i;
                mesh.AddTriangle(v - 2, v, v - 1);
                mesh.AddTriangle(v, v + 1, v - 1);
            }
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="p"/>에 반경 <paramref name="r"/>의 <paramref name="tint"/> 별을 그린다.</summary>
    private static void Spark(VertexHelper mesh, Vector2 p, float r, Color tint)
    {
        Vector2 x = Vector2.right * r;
        Vector2 y = Vector2.up * r;
        FourCorners(mesh, p + y, p + x * .32f, p - y, p - x * .32f, tint);
        FourCorners(mesh, p - x, p + y * .32f, p + x, p - y * .32f, tint);
    }

    /// <summary><paramref name="mesh"/>에 중심 <paramref name="p"/>, 크기 <paramref name="size"/>인 <paramref name="tint"/> 사각형을 그린다.</summary>
    private static void Quad(VertexHelper mesh, Vector2 p, Vector2 size, Color tint)
    {
        Vector2 d = size * .5f;
        FourCorners(mesh, p - d, p + new Vector2(-d.x, d.y), p + d, p + new Vector2(d.x, -d.y), tint);
    }

    /// <summary><paramref name="mesh"/>에 네 꼭짓점 <paramref name="a"/>, <paramref name="b"/>, <paramref name="c"/>, <paramref name="d"/>를
    /// <paramref name="tint"/> 색으로 한 번씩만 넣어 두 삼각형이 대각선을 공유하게 한다.</summary>
    private static void FourCorners(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
    {
        int start = mesh.currentVertCount;
        mesh.AddVert(a, tint, Vector2.zero);
        mesh.AddVert(b, tint, Vector2.zero);
        mesh.AddVert(c, tint, Vector2.zero);
        mesh.AddVert(d, tint, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start, start + 2, start + 3);
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="a"/>, <paramref name="b"/>, <paramref name="c"/>로
    /// <paramref name="tint"/> 색의 삼각형을 추가한다.</summary>
    private static void Triangle(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Color tint)
    {
        int start = mesh.currentVertCount;
        mesh.AddVert(a, tint, Vector2.zero);
        mesh.AddVert(b, tint, Vector2.zero);
        mesh.AddVert(c, tint, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
    }

    /// <summary>원을 <paramref name="count"/>등분한 방향을 <paramref name="variants"/>개의 회전 각도별로 한 번씩 계산한다.</summary>
    private static Vector2[] Directions(int count, int variants = 1)
    {
        Vector2[] result = new Vector2[count * variants];
        for (int seed = 0; seed < variants; seed++)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = seed * 1.72f + Circle * i / count;
                result[seed * count + i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
        }
        return result;
    }

    /// <summary><paramref name="tint"/>에 지정한 <paramref name="alpha"/>를 적용한다.</summary>
    private static Color Fade(Color tint, float alpha) => new Color(tint.r, tint.g, tint.b, alpha);
}
