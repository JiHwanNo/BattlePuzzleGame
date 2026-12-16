using UnityEngine;

/// <summary>안전 영역 변환과 동적 UI 배치를 공유한다. 마지막으로 적용한 값은 화면마다 따로 보관한다.</summary>
internal static class UILayout
{
    /// <summary>화면 크기는 픽셀, 안전 영역은 왼쪽 아래를 원점으로 하는 앵커와 캔버스 단위로 제공한다.</summary>
    internal struct Viewport
    {
        internal Vector2 ScreenSize;
        internal Vector2 CanvasSize;
        internal Rect SafePixels;
        internal Rect Anchors;
        internal Rect SafeArea;

        /// <summary>하단에 가로로 늘어나는 <paramref name="bar"/>에 좌우와 아래 안전 여백을 적용한다.</summary>
        internal void FitBottom(RectTransform bar)
        {
            bar.offsetMin = SafeArea.min;
            bar.offsetMax = new Vector2(SafeArea.xMax - CanvasSize.x, 0f);
        }
    }

    /// <summary>스크린 공간 캔버스의 <paramref name="scale"/>을 적용해 <paramref name="layout"/>의 변경 여부를 반환한다.</summary>
    internal static bool TryUpdate(ref Viewport layout, float scale)
    {
        Vector2 screen = new Vector2(Screen.width, Screen.height);
        return scale > 0f && TryUpdate(ref layout, screen, Screen.safeArea, screen / scale);
    }

    /// <summary>실제 <paramref name="canvas"/> 크기로 <paramref name="layout"/>을 갱신한다. 요소 자체가 바뀌면 <paramref name="force"/>로 재적용한다.</summary>
    internal static bool TryUpdate(ref Viewport layout, Vector2 canvas, bool force = false) =>
        TryUpdate(ref layout, new Vector2(Screen.width, Screen.height), Screen.safeArea, canvas, force);

    /// <summary><paramref name="screen"/>의 <paramref name="safe"/>를 <paramref name="canvas"/>로 변환한다.
    /// <paramref name="force"/>가 없으면 직전 <paramref name="layout"/>과 달라졌을 때만 계산한다.</summary>
    internal static bool TryUpdate(ref Viewport layout, Vector2 screen, Rect safe, Vector2 canvas, bool force = false)
    {
        if (screen.x <= 0f || screen.y <= 0f || canvas.x <= 0f || canvas.y <= 0f)
        {
            return false;
        }
        if (safe.width <= 0f || safe.height <= 0f)
        {
            safe = new Rect(Vector2.zero, screen);
        }
        if (!force && layout.ScreenSize == screen && layout.SafePixels == safe && layout.CanvasSize == canvas)
        {
            return false;
        }
        layout.ScreenSize = screen;
        layout.CanvasSize = canvas;
        layout.SafePixels = safe;
        layout.Anchors = new Rect(safe.min / screen, safe.size / screen);
        layout.SafeArea = new Rect(layout.Anchors.min * canvas, layout.Anchors.size * canvas);
        return true;
    }

    /// <summary><paramref name="rect"/>의 여백과 피벗은 유지하고 부모 기준 비율로 네 가장자리를 정한다.</summary>
    internal static void SetAnchors(this RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
    }

    /// <summary><paramref name="rect"/>를 기존 앵커와 피벗 기준 위치와 크기로 배치한다.</summary>
    internal static void SetFrame(this RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
