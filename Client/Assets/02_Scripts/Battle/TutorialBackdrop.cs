using UnityEngine;

/// <summary>첫 기록 튜토리얼에서 퍼즐 뒤에 버들 울타리 길을 깔고 시간과 조작 안내에 맞춰 그늘을 드리운다.</summary>
internal sealed class TutorialBackdrop : MonoBehaviour
{
    internal const string Address = "TutorialWillowPath";
    private const int ShadeRows = 128;
    private SpriteRenderer _landscape;
    private RenderTexture _softLandscape;
    private Texture2D _shadeTexture;
    private Sprite _shadeSprite;

    /// <summary><paramref name="board"/>와 같은 씬에 배경을 만들어 로비 복귀 시 함께 정리한다.</summary>
    internal static TutorialBackdrop Create(PuzzleBoardView board)
    {
        GameObject root = new GameObject("튜토리얼 배경");
        // 공용 카메라는 게임 씬이 닫힌 뒤에도 살아 있으므로 그 아래에 배경을 남기지 않는다.
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, board.gameObject.scene);
        TutorialBackdrop backdrop = root.AddComponent<TutorialBackdrop>();
        backdrop.Initialize();
        return backdrop;
    }

    /// <summary>미리 불러온 스프라이트와 가로로 늘려 쓰는 작은 음영 텍스처를 연결한다.</summary>
    private void Initialize()
    {
        Sprite path = AssetManager.Instance.LoadAsset<Sprite>(Address);
        _landscape = AddLayer("버들 울타리 길", path, -32000);
        SoftenLandscape(path.texture);
        _shadeTexture = new Texture2D(2, ShadeRows, TextureFormat.RGBA32, false);
        _shadeTexture.wrapMode = TextureWrapMode.Clamp;
        _shadeSprite = Sprite.Create(_shadeTexture, new Rect(0, 0, 2, ShadeRows),
            new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
        SpriteRenderer shade = AddLayer("시간과 안내 음영", _shadeSprite, -31999);
        shade.transform.localScale = new Vector3(0.5f, 1f / ShadeRows, 1f);
    }

    /// <summary><paramref name="source"/>의 작은 잎과 울타리 경계만 부드럽게 만든다.</summary>
    private void SoftenLandscape(Texture2D source)
    {
        // 화면 전체에 매 프레임 필터를 적용하지 않고 배경 스프라이트만 부드럽게 확대한다.
        RenderTexture half = RenderTexture.GetTemporary(source.width / 2, source.height / 2);
        RenderTexture quarter = RenderTexture.GetTemporary(source.width / 4, source.height / 4);
        RenderTexture previous = RenderTexture.active;
        try
        {
            half.filterMode = quarter.filterMode = FilterMode.Bilinear;
            quarter.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(source, half);
            Graphics.Blit(half, quarter);
            if (_softLandscape == null)
            {
                _softLandscape = new RenderTexture(quarter.width, quarter.height, 0);
                _softLandscape.wrapMode = TextureWrapMode.Clamp;
                _softLandscape.filterMode = FilterMode.Bilinear;
            }
            // 반 픽셀씩 양방향으로 이동하며 이웃 네 점을 섞어 윤곽의 계단을 완화한다.
            Vector2 offset = new Vector2(0.5f / quarter.width, 0.5f / quarter.height);
            Graphics.Blit(quarter, _softLandscape, Vector2.one, offset);
            Graphics.Blit(_softLandscape, quarter, Vector2.one, -offset);
            Graphics.Blit(quarter, _softLandscape, Vector2.one, offset);
            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            _landscape.GetPropertyBlock(properties);
            properties.SetTexture("_MainTex", _softLandscape);
            _landscape.SetPropertyBlock(properties);
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(half);
            RenderTexture.ReleaseTemporary(quarter);
        }
    }

    /// <summary><paramref name="paused"/>가 해제될 때 기기가 반납한 배경 텍스처를 복구한다.</summary>
    private void OnApplicationPause(bool paused)
    {
        if (!paused && _softLandscape != null && !_softLandscape.IsCreated())
        {
            SoftenLandscape(_landscape.sprite.texture);
        }
    }

    /// <summary><paramref name="label"/> 레이어에 <paramref name="sprite"/>를 퍼즐보다 뒤인 <paramref name="order"/> 순서로 표시한다.</summary>
    private SpriteRenderer AddLayer(string label, Sprite sprite, int order)
    {
        GameObject layer = new GameObject(label);
        layer.transform.SetParent(transform, false);
        SpriteRenderer renderer = layer.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerName = "Ingame";
        renderer.sortingOrder = order;
        return renderer;
    }

    /// <summary><paramref name="camera"/> 화면을 채우고 <paramref name="hintTop"/> 안내 문구 윗변에
    /// <paramref name="scale"/> 배율로 음영을 맞춘다.</summary>
    internal void Fit(Camera camera, float hintTop, float scale)
    {
        float height = camera.orthographicSize * 2f;
        Vector3 center = camera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, camera.farClipPlane * 0.8f));
        transform.SetPositionAndRotation(center, camera.transform.rotation);
        transform.localScale = new Vector3(height * camera.aspect, height, 1f);
        // 원화의 위쪽을 기준으로 비율을 유지하고 남는 가장자리는 화면 바깥으로 보낸다.
        Vector2 size = _landscape.sprite.bounds.size;
        float aspect = size.x / size.y;
        float widthRatio = Mathf.Max(1f, aspect / camera.aspect);
        float heightRatio = Mathf.Max(1f, camera.aspect / aspect);
        _landscape.transform.localScale = new Vector3(widthRatio / size.x, heightRatio / size.y, 1f);
        _landscape.transform.localPosition = Vector3.down * ((heightRatio - 1f) * 0.5f);

        // 안내가 사라진 뒤에도 같은 음영을 유지해 첫 매칭 때 화면이 밝아지지 않도록 한다.
        for (int row = 0; row < ShadeRows; row++)
        {
            float y = (row + 0.5f) * camera.pixelHeight / ShadeRows;
            float lower = Mathf.InverseLerp(hintTop + 133f * scale, hintTop, y);
            float alpha = Mathf.SmoothStep(0.40f, 0.96f, lower);
            Color tint = new Color(0.01f, 0.16f, 0.20f, alpha);
            _shadeTexture.SetPixel(0, row, tint);
            _shadeTexture.SetPixel(1, row, tint);
        }
        _shadeTexture.Apply(false);
    }

    /// <summary>씬이 닫히면 직접 만든 축소 배경과 음영 리소스를 해제한다.</summary>
    private void OnDestroy()
    {
        Destroy(_softLandscape);
        Destroy(_shadeSprite);
        Destroy(_shadeTexture);
    }
}
