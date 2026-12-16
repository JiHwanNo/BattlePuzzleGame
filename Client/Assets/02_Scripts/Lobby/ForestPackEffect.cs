using UnityEngine;
using UnityEngine.UI;

/// <summary>햇살 한 잎의 단색 패널과 선택한 카드 주변의 짧은 별빛을 처리한다.</summary>
internal static class ForestPackEffect
{
    private static Sprite _surface;

    /// <summary>공통 모서리를 한 번 만들어 가격 버튼과 상점 항목에 같은 반경으로 사용한다.</summary>
    internal static void Round(Image panel, float reference)
    {
        if (_surface == null)
        {
            Texture2D texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - 31.5f) - 2f);
                    float dy = Mathf.Max(0f, Mathf.Abs(y - 31.5f) - 2f);
                    float alpha = Mathf.Clamp01(30f - Mathf.Sqrt(dx * dx + dy * dy));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            texture.Apply(false, true);
            _surface = Sprite.Create(texture, new Rect(0, 0, 64, 64), Vector2.one * .5f,
                100f, 0, SpriteMeshType.FullRect, new Vector4(31, 31, 31, 31));
        }
        panel.sprite = _surface;
        panel.type = Image.Type.Sliced;
        panel.pixelsPerUnitMultiplier = reference / _surface.pixelsPerUnit;
    }

    /// <summary>카드가 앞면으로 돌아온 순간부터 별빛을 흩뿌린다. 높은 등급은 더 넓게 펼친다.</summary>
    internal static void Shine(RawImage[] sparks, Vector2 center, float elapsed, bool bright)
    {
        int count = bright ? sparks.Length : 13;
        for (int i = 0; i < count; i++)
        {
            RawImage star = sparks[i];
            float t = (elapsed - i % 4 * .07f) / .79f;
            bool visible = t > 0f && t < 1f;
            star.gameObject.SetActive(visible);
            if (!visible)
            {
                continue;
            }
            float angle = i * 2.4f + .14f * t;
            Vector2 ring = new Vector2(259f * Mathf.Cos(angle), 319f * Mathf.Sin(angle));
            star.rectTransform.anchoredPosition = center + ring * (.63f + .57f * Mathf.Sqrt(t)) * (bright ? 1.19f : 1f);
            star.rectTransform.localScale = Vector3.one * Mathf.Sin(t * Mathf.PI) * (.38f + .17f * (i % 4));
            star.rectTransform.localEulerAngles = new Vector3(0f, 0f, 102f * t);
        }
    }
}
