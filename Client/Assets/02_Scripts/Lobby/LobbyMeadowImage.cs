using UnityEngine;
using UnityEngine.UI;

/// <summary>스킨 공통 원화 규격으로 울타리와 양쪽 지형을 전장 경계에 맞춘다. 다리와 문은 한 번만 그린다.</summary>
internal sealed class LobbyMeadowImage : RawImage
{
    // 원화의 왼쪽 위를 기준으로 한 픽셀 좌표. 원본 크기로 정규화해 플랫폼별 텍스처 해상도와 분리한다.
    private const float ArtWidth = 1536f;
    private const float ArtHeight = 1024f;
    private const float Left = 174f;
    private const float Right = 1316f;
    private const float Top = 230f;
    private const float Bottom = 788f;
    private const float Bridge = 532f;
    private const float PixelsPerCell = 88f;
    internal const float LeftCells = Left / PixelsPerCell;
    internal const float RightCells = (ArtWidth - Right) / PixelsPerCell;
    private static readonly Color Transparent = new Color(1f, 1f, 1f, 0f);
    private Rect _window;
    private Rect _field;
    private Rect _clip;
    private float _cell;
    private float _entranceY;
    private bool _clipToWindow;
    private Color _upperTint;
    private Color _lowerTint;

    /// <summary><paramref name="skin"/>의 전장 원화와 여백 색을 바꾼다. 같은 원화를 쓰는 스킨도 색상을 갱신한다.</summary>
    internal void SetSkin(LobbyFieldSkin skin)
    {
        texture = skin.Background;
        _upperTint = skin.UpperTint;
        _lowerTint = skin.LowerTint;
        SetVerticesDirty();
    }

    /// <summary><paramref name="window"/> 안에 <paramref name="center"/> 중심의 <paramref name="columns"/>열, <paramref name="rows"/>행을 맞춘다.
    /// <paramref name="cell"/>은 확대된 한 칸 크기이며 <paramref name="clipToWindow"/>일 때 창 바깥의 지형은 잘라 낸다.</summary>
    internal void SetField(Rect window, Vector2 center, int columns, int rows, float cell, bool clipToWindow)
    {
        Vector2 size = new Vector2(columns * cell, rows * cell);
        Rect field = new Rect(center - size * .5f, size);
        if (_window == window && _field == field && _clipToWindow == clipToWindow && _cell == cell)
        {
            return;
        }
        _window = window;
        _field = field;
        _cell = cell;
        _clipToWindow = clipToWindow;
        _entranceY = field.yMax - ((rows - 1) / 2 + .5f) * cell;
        SetVerticesDirty();
    }

    /// <summary>배경과 격자를 같은 중심에서 그리며 <paramref name="mesh"/>에는 창과 겹치는 조각만 추가한다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (texture == null || _cell <= 0f)
        {
            return;
        }
        Rect screen = rectTransform.rect;
        _clip = screen;
        // 안전 영역 밖이나 전장을 축소했을 때의 여백에는 캐릭터와 겹치지 않는 짙은 숲만 남긴다.
        DrawSurround(mesh, screen);
        if (_clipToWindow)
        {
            _clip = _window;
        }
        float unit = _cell / PixelsPerCell;
        float left = _field.xMin - Left * unit;
        float right = _field.xMax + (ArtWidth - Right) * unit;
        float top = _field.yMax + Top * unit;
        float bottom = _field.yMin - (ArtHeight - Bottom) * unit;
        Patch(mesh, _field, Left, Top, Right, Bottom);
        DrawFence(mesh, _field.yMax, top, 0f, Top, left, right);
        DrawFence(mesh, bottom, _field.yMin, Bottom, ArtHeight, left, right);
        DrawSide(mesh, left, _field.xMin, 0f, Left, 470f, 600f);
        // 성문 아래 첫 징검돌의 그림자까지 포함하고 다음 돌과의 잔디 틈에서 나눈다.
        DrawSide(mesh, _field.xMax, right, Right, ArtWidth, 264f, 631f);
    }

    /// <summary>안전 영역과 축소 여백에 수관의 색을 깐다. <paramref name="screen"/> 크기와 무관하게 <paramref name="mesh"/> 한 면만 쓴다.</summary>
    private void DrawSurround(VertexHelper mesh, Rect screen)
    {
        Patch(mesh, screen, 1028f, 24f, 1066f, 68f, _upperTint, _lowerTint);
    }

    /// <summary><paramref name="low"/>부터 <paramref name="high"/>까지 원화의 <paramref name="v0"/>~<paramref name="v1"/>을 배치한다.
    /// <paramref name="left"/>와 <paramref name="right"/>의 모서리는 고정하고 기둥 사이의 온전한 구간만 반복한다.</summary>
    private void DrawFence(VertexHelper mesh, float low, float high, float v0, float v1, float left, float right)
    {
        if (low >= _clip.yMax || high <= _clip.yMin)
        {
            return;
        }
        const float firstPost = 287f;
        const float lastPost = 1227f;
        const float panel = (lastPost - firstPost) / 8f;
        float unit = _cell / PixelsPerCell;
        float start = _field.xMin + (firstPost - Left) * unit;
        float end = _field.xMax - (Right - lastPost) * unit;
        FenceStrip(mesh, Rect.MinMaxRect(left, low, start, high), 0f, v0, firstPost, v1);
        FenceStrip(mesh, Rect.MinMaxRect(end, low, right, high), lastPost, v0, ArtWidth, v1);
        int pairs = Mathf.Max(0, Mathf.RoundToInt(((end - start) / (panel * unit) - 8f) * .5f));
        float step = (end - start) / (8 + 2 * pairs);
        // 양쪽의 원래 네 구간은 보존한다. 가운데서 추가한 만큼 되짚어 같은 기둥으로 돌아온다.
        const float middle = 753f;
        float x = start + 4f * step;
        FenceStrip(mesh, Rect.MinMaxRect(start, low, x, high), firstPost, v0, middle, v1);
        while (pairs > 0)
        {
            int span = Mathf.Min(4, pairs);
            float edge = middle + (lastPost - middle) * span / 4f;
            float turn = x + span * step;
            float next = turn + span * step;
            FenceStrip(mesh, Rect.MinMaxRect(x, low, turn, high), middle, v0, edge, v1);
            FenceStrip(mesh, Rect.MinMaxRect(turn, low, next, high), edge, v0, middle, v1);
            x = next;
            pairs -= span;
        }
        FenceStrip(mesh, Rect.MinMaxRect(x, low, end, high), middle, v0, lastPost, v1);
    }

    /// <summary>울타리 <paramref name="area"/>의 바깥쪽 수관만 여백에 녹인다.
    /// <paramref name="mesh"/>에서 원화 <paramref name="u0"/>~<paramref name="u1"/>과 <paramref name="v0"/>~<paramref name="v1"/>을 쓴다.</summary>
    private void FenceStrip(VertexHelper mesh, Rect area, float u0, float v0, float u1, float v1)
    {
        const float fade = 86f;
        float depth = _cell * fade / PixelsPerCell;
        if (v0 == 0f)
        {
            Rect edge = new Rect(area.xMin, area.yMax - depth, area.width, depth);
            Patch(mesh, edge, u0, v0, u1, fade, Transparent, Color.white);
            area.yMax = edge.yMin;
            v0 = fade;
        }
        else
        {
            Rect edge = new Rect(area.xMin, area.yMin, area.width, depth);
            Patch(mesh, edge, u0, v1 - fade, u1, v1, Color.white, Transparent);
            area.yMin = edge.yMax;
            v1 -= fade;
        }
        Patch(mesh, area, u0, v0, u1, v1);
    }

    /// <summary><paramref name="left"/>~<paramref name="right"/>에 원화 <paramref name="u0"/>~<paramref name="u1"/>을 연결한다.
    /// <paramref name="start"/>~<paramref name="end"/>의 다리와 문은 원본 비율을 유지하며 중앙 행에 맞춘다.</summary>
    private void DrawSide(VertexHelper mesh, float left, float right, float u0, float u1, float start, float end)
    {
        if (left >= _clip.xMax || right <= _clip.xMin)
        {
            return;
        }
        float unit = _cell / PixelsPerCell;
        float top = _entranceY + (Bridge - start) * unit;
        float bottom = _entranceY - (end - Bridge) * unit;
        Patch(mesh, Rect.MinMaxRect(left, bottom, right, top), u0, start, u1, end);
        Rect upper = Rect.MinMaxRect(left, top, right, _field.yMax);
        if (u0 == Right && upper.height > 2f * (start - Top) * unit)
        {
            // 성문 지붕 위의 좁은 수풀을 여러 번 복제하면 줄무늬가 생긴다. 돌길을 연장하고 양끝을 수풀에 잇는다.
            RepeatBank(mesh, upper, u0, u1, end, 778f);
            float depth = (start - Top) * unit;
            Rect tree = new Rect(left, upper.yMax - depth, upper.width, depth);
            Rect roof = new Rect(left, upper.yMin, upper.width, depth);
            Patch(mesh, tree, u0, Top, u1, start, Color.white, Transparent);
            Patch(mesh, roof, u0, Top, u1, start, Transparent, Color.white);
        }
        else
        {
            RepeatBank(mesh, upper, u0, u1, Top, start);
        }
        RepeatBank(mesh, Rect.MinMaxRect(left, _field.yMin, right, bottom), u0, u1, end, Bottom);
    }

    /// <summary>원화의 <paramref name="u0"/>~<paramref name="u1"/>, <paramref name="v0"/>~<paramref name="v1"/> 구간을
    /// <paramref name="area"/>에 같은 방향으로 반복하고 겹치는 경계만 섞어 <paramref name="mesh"/>에 넣는다.</summary>
    private void RepeatBank(VertexHelper mesh, Rect area, float u0, float u1, float v0, float v1)
    {
        // 아래 모서리의 큰 수풀과 연꽃은 마지막에 한 번만 그린다. 중간은 돌 사이의 잔디나 물에서 잇는다.
        float seam = v1;
        float overlap = 16f;
        if (v0 != Top)
        {
            seam = u0 == Right ? 725f : 738f;
            overlap = 6f;
        }
        float step = seam - v0 - overlap;
        float pixels = area.height * PixelsPerCell / _cell;
        int repeats = Mathf.Max(0, Mathf.RoundToInt((pixels - (v1 - v0)) / step));
        float scale = area.height / (repeats * step + v1 - v0);
        for (int i = 0; i <= repeats; i++)
        {
            float high = area.yMax - i * step * scale;
            float end = i == repeats ? v1 : seam;
            float low = i == repeats ? area.yMin : high - (end - v0) * scale;
            float start = v0;
            if (i > 0)
            {
                float join = high - overlap * scale;
                start += overlap;
                Patch(mesh, Rect.MinMaxRect(area.xMin, join, area.xMax, high), u0, v0, u1, start, Transparent, Color.white);
                high = join;
            }
            Patch(mesh, Rect.MinMaxRect(area.xMin, low, area.xMax, high), u0, start, u1, end);
        }
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="area"/>의 좌상단 <paramref name="u0"/>, <paramref name="v0"/>에서
    /// 우하단 <paramref name="u1"/>, <paramref name="v1"/> 까지 잘라 <paramref name="upper"/>와 <paramref name="lower"/>로 위아래를 물들인다.</summary>
    private void Patch(VertexHelper mesh, Rect area, float u0, float v0, float u1, float v1,
        Color? upper = null, Color? lower = null)
    {
        if (!_clip.Overlaps(area) || area.width <= 0f || area.height <= 0f)
        {
            return;
        }
        float l = Mathf.Max(area.xMin, _clip.xMin);
        float r = Mathf.Min(area.xMax, _clip.xMax);
        float b = Mathf.Max(area.yMin, _clip.yMin);
        float t = Mathf.Min(area.yMax, _clip.yMax);
        float x0 = Mathf.Lerp(u0, u1, (l - area.xMin) / area.width) / ArtWidth;
        float x1 = Mathf.Lerp(u0, u1, (r - area.xMin) / area.width) / ArtWidth;
        float y0 = 1f - Mathf.Lerp(v0, v1, (area.yMax - t) / area.height) / ArtHeight;
        float y1 = 1f - Mathf.Lerp(v0, v1, (area.yMax - b) / area.height) / ArtHeight;
        Color topColor = upper ?? color;
        Color bottomColor = lower ?? color;
        if (upper.HasValue || lower.HasValue)
        {
            Color first = topColor;
            topColor = Color.Lerp(first, bottomColor, (area.yMax - t) / area.height);
            bottomColor = Color.Lerp(first, bottomColor, (area.yMax - b) / area.height);
        }
        int index = mesh.currentVertCount;
        mesh.AddVert(new Vector2(l, b), bottomColor, new Vector2(x0, y1));
        mesh.AddVert(new Vector2(l, t), topColor, new Vector2(x0, y0));
        mesh.AddVert(new Vector2(r, t), topColor, new Vector2(x1, y0));
        mesh.AddVert(new Vector2(r, b), bottomColor, new Vector2(x1, y1));
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}
