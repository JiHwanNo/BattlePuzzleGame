using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>대전 상대의 실제 퍼즐을 원래 블록 색으로 그려 우측 최상단의 어두운 프레임에 점수와 함께 표시한다.</summary>
internal sealed class BattleReplayPreview : MonoBehaviour
{
    private const int Side = 176;
    private const float Border = 3f;
    private const float Footer = 22f;
    private const float Inset = 8f;
    internal const float MaxHeight = Inset + Side + Border + Footer;
    internal const float MaxWidth = Inset + Side + 2f * Border;
    private const int Resolution = Side * 2;
    [SerializeField] private RawImage _image;
    [SerializeField] private Camera _camera;
    [SerializeField] internal TMP_Text Status;
    private RectTransform Panel => (RectTransform)transform;
    private Canvas _canvas;
    private Material _previewMaterial;
    private RenderTexture _target;
    private bool _inField;
    private UILayout.Viewport _layout;

    /// <summary>점수 글꼴을 <paramref name="template"/>에서 가져오고 미리보기 셰이더를 연결한다.</summary>
    internal void Initialize(TMP_Text template)
    {
        _canvas = template.canvas.rootCanvas;
        Status.font = template.font;
        Status.fontSharedMaterial = template.fontSharedMaterial;
        Shader shader = AssetManager.Instance.LoadAsset<Shader>("BattleReplayInk");
        if (shader != null)
        {
            _previewMaterial = new Material(shader);
            _image.material = _previewMaterial;
        }
        UpdateSafeArea();
    }

    /// <summary>미리보기를 캐릭터와 전투 효과 위의 <paramref name="host"/> 우측 상단에 고정한다.</summary>
    internal void Attach(RectTransform host)
    {
        Panel.SetParent(host, false);
        Panel.anchoredPosition = new Vector2(-Inset, -Inset);
        _inField = true;
    }

    /// <summary>전장 스냅샷이 없는 이전 대전에서는 미리보기에 기기의 안전 영역 여백을 적용한다.</summary>
    internal void UpdateSafeArea()
    {
        if (!_inField && UILayout.TryUpdate(ref _layout, _canvas.scaleFactor))
        {
            Panel.anchoredPosition = _layout.SafeArea.max - _layout.CanvasSize - Vector2.one * Inset;
        }
    }

    /// <summary><paramref name="board"/>를 플레이 영역 밖에 배치하고 전용 카메라의 영상을 UI에 연결한다.</summary>
    internal void ShowBoard(PuzzleBoardView board)
    {
        // 상대 보드의 블럭 마스크에도 스텐실 버퍼가 필요하다.
        _target = new RenderTexture(Resolution, Resolution, 24, RenderTextureFormat.ARGB32);
        _target.name = "상대 퍼즐 영상";
        _target.filterMode = FilterMode.Bilinear;
        _target.wrapMode = TextureWrapMode.Clamp;
        _target.Create();
        _camera.transform.SetParent(null, false);
        _camera.targetTexture = _target;
        _camera.enabled = true;

        // 상대 블록의 2D 충돌체와 렌더러가 플레이어의 입력 및 카메라 영역에 들어가지 않게 한다.
        Vector3 previewCenter = new Vector3(4096f, 0f, -64f);
        _camera.transform.position = previewCenter - Vector3.forward * 8f;
        board.transform.position = previewCenter;
        Rect fitted = board.FitBattleBoard(_camera, new Rect(0f, 0f, Resolution, Resolution), true);
        float height = Side * fitted.height / Resolution;
        Panel.sizeDelta = new Vector2(Side + 2f * Border, height + Border + Footer);
        _image.rectTransform.sizeDelta = new Vector2(Side, height);
        _image.uvRect = new Rect(0f, fitted.yMin / Resolution, 1f, fitted.height / Resolution);
        _image.texture = _target;
        _image.enabled = true;
    }

    /// <summary>결과창 뒤에는 렌더 텍스처에 남은 마지막 한 장만 표시한다.</summary>
    internal void Freeze()
    {
        _camera.enabled = false;
    }

    /// <summary>미리보기가 소유한 UI와 카메라, 렌더 텍스처와 머티리얼을 해제한다.</summary>
    internal void Dispose()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    /// <summary>씬 종료 시에도 분리된 카메라와 미리보기 전용 렌더 자원을 해제한다.</summary>
    private void OnDestroy()
    {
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
