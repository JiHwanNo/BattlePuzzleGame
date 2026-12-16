using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>대전 상대의 실제 퍼즐을 원래 블록 색으로 그려 우측 최상단의 어두운 프레임에 점수와 함께 표시한다.</summary>
internal sealed class BattleReplayPreview
{
    private const int Side = 176;
    private const float Border = 3f;
    private const float Footer = 22f;
    private const float Inset = 8f;
    internal const float MaxHeight = Inset + Side + Border + Footer;
    internal const float MaxWidth = Inset + Side + 2f * Border;
    private const int Resolution = Side * 2;
    private readonly RectTransform _panel;
    private readonly Canvas _canvas;
    private readonly RawImage _image;
    private readonly Material _previewMaterial;
    private Camera _camera;
    private RenderTexture _target;
    private bool _inField;

    internal TMP_Text Status { get; }

    /// <summary><paramref name="template"/>와 같은 캔버스에 보드 배경과 점수 한 줄을 만든다.</summary>
    internal BattleReplayPreview(TMP_Text template)
    {
        _canvas = template.canvas.rootCanvas;
        GameObject panel = new GameObject("상대 퍼즐", typeof(RectTransform), typeof(Image));
        _panel = (RectTransform)panel.transform;
        _panel.SetParent(template.rectTransform.parent, false);
        _panel.anchorMin = _panel.anchorMax = _panel.pivot = Vector2.one;
        _panel.sizeDelta = new Vector2(Side + 2f * Border, Side + Border + Footer);
        Image background = panel.GetComponent<Image>();
        background.color = new Color32(18, 20, 23, 255);
        background.raycastTarget = false;

        GameObject screen = new GameObject("재생 화면", typeof(RectTransform), typeof(RawImage));
        _image = screen.GetComponent<RawImage>();
        RectTransform picture = _image.rectTransform;
        picture.SetParent(_panel, false);
        picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0.5f, 1f);
        picture.anchoredPosition = new Vector2(0f, -Border);
        picture.sizeDelta = new Vector2(Side, Side);
        _image.raycastTarget = false;
        _image.enabled = false;

        Shader shader = AssetManager.Instance.LoadAsset<Shader>("BattleReplayInk");
        if (shader != null)
        {
            _previewMaterial = new Material(shader);
            _image.material = _previewMaterial;
        }
        Status = Object.Instantiate(template, _panel, false);
        Status.name = "ReplayStatus";
        Status.gameObject.SetActive(true);
        RectTransform status = Status.rectTransform;
        status.anchorMin = status.anchorMax = status.pivot = new Vector2(0.5f, 0f);
        status.anchoredPosition = Vector2.zero;
        status.sizeDelta = new Vector2(Side, Footer);
        Status.margin = Vector4.zero;
        Status.enableAutoSizing = true;
        Status.fontSizeMin = 11f;
        Status.fontSizeMax = 17f;
        Status.textWrappingMode = TextWrappingModes.NoWrap;
        Status.alignment = TextAlignmentOptions.Center;
        Status.raycastTarget = false;
        UpdateSafeArea();
    }

    /// <summary>미리보기를 캐릭터와 전투 효과 위의 <paramref name="host"/> 우측 상단에 고정한다.</summary>
    internal void Attach(RectTransform host)
    {
        _panel.SetParent(host, false);
        _panel.anchoredPosition = new Vector2(-Inset, -Inset);
        _inField = true;
    }

    /// <summary>전장 스냅샷이 없는 이전 대전에서는 미리보기에 기기의 안전 영역 여백을 적용한다.</summary>
    internal void UpdateSafeArea()
    {
        if (_inField)
        {
            return;
        }
        Rect safe = Screen.safeArea;
        Vector2 padding = Vector2.zero;
        if (safe.width > 0f && safe.height > 0f)
        {
            padding = new Vector2(Screen.width - safe.xMax, Screen.height - safe.yMax) / _canvas.scaleFactor;
        }
        _panel.anchoredPosition = -Vector2.one * Inset - padding;
    }

    /// <summary><paramref name="board"/>를 플레이 영역 밖에 배치하고 전용 카메라의 영상을 UI에 연결한다.</summary>
    internal void ShowBoard(PuzzleBoardView board)
    {
        _target = new RenderTexture(Resolution, Resolution, 16, RenderTextureFormat.ARGB32);
        _target.name = "상대 퍼즐 영상";
        _target.filterMode = FilterMode.Bilinear;
        _target.wrapMode = TextureWrapMode.Clamp;
        _target.Create();
        _camera = new GameObject("상대 퍼즐 카메라", typeof(Camera)).GetComponent<Camera>();
        _camera.orthographic = true;
        _camera.orthographicSize = 6f;
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = Color.black;
        _camera.allowHDR = false;
        _camera.allowMSAA = false;
        _camera.useOcclusionCulling = false;
        _camera.nearClipPlane = 0.1f;
        _camera.farClipPlane = 20f;
        _camera.depth = -10f;
        _camera.targetTexture = _target;

        // 상대 블록의 2D 충돌체와 렌더러가 플레이어의 입력 및 카메라 영역에 들어가지 않게 한다.
        Vector3 previewCenter = new Vector3(4096f, 0f, -64f);
        _camera.transform.position = previewCenter - Vector3.forward * 8f;
        board.transform.position = previewCenter;
        Rect fitted = board.FitBattleBoard(_camera, new Rect(0f, 0f, Resolution, Resolution), true);
        float height = Side * fitted.height / Resolution;
        _panel.sizeDelta = new Vector2(Side + 2f * Border, height + Border + Footer);
        _image.rectTransform.sizeDelta = new Vector2(Side, height);
        _image.uvRect = new Rect(0f, fitted.yMin / Resolution, 1f, fitted.height / Resolution);
        _image.texture = _target;
        _image.enabled = true;
    }

    /// <summary>미리보기가 소유한 UI와 카메라, 렌더 텍스처와 머티리얼을 해제한다.</summary>
    internal void Dispose()
    {
        if (_panel != null)
        {
            _panel.gameObject.SetActive(false);
            Object.Destroy(_panel.gameObject);
        }
        if (_camera != null)
        {
            _camera.enabled = false;
            _camera.targetTexture = null;
            Object.Destroy(_camera.gameObject);
        }
        if (_target != null)
        {
            _target.Release();
            Object.Destroy(_target);
        }
        if (_previewMaterial != null)
        {
            Object.Destroy(_previewMaterial);
        }
    }
}
