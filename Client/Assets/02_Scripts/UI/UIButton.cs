using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 유니티 버튼 컴포넌트를 기반으로 특정 객체(root)에 메시지를 전달하는 UI 클래스입니다.
/// 버튼 클릭 시 설정된 콜백 메서드를 실행합니다.
/// </summary>
public class UIButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerEnterHandler
{
    /// <summary> 클릭 시 줄어드는 스케일 비율입니다. </summary>
    private const float ClickScale = 0.9f;

    /// <summary> 클릭 트윈의 복귀 시간입니다. </summary>
    private const float ClickUpDuration = 0.12f;

    /// <summary> 유니티 버튼 컴포넌트 </summary>
    [SerializeField] 
    private Button _unityButton;

    /// <summary> 버튼 뷰 스프라이트를 표시할 이미지 </summary>
    [SerializeField]
    private Image _buttonImage;

    [Space(10f)]

    /// <summary> 메시지를 수신할 대상 스크립트 </summary>
    [SerializeField] 
    private MonoBehaviour _root;

    /// <summary> 실행할 콜백 메서드의 이름 </summary>
    [SerializeField] 
    private string _callbackName;

    /// <summary> 콜백 메서드에 전달할 인자값 (선택 사항) </summary>
    [SerializeField] 
    private string _callbackValue;

    private int? _pressedPointer;
    private Tween _releaseTween;
    private Vector3 _originScale;
    private Vector4 _originPadding;

    /// <summary>조작 가능한 버튼을 누른 첫 포인터의 <paramref name="eventData"/>를 받아 즉시 축소한다.</summary>
    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || _pressedPointer.HasValue ||
            _unityButton == null || !_unityButton.isActiveAndEnabled || !_unityButton.IsInteractable())
        {
            return;
        }
        _pressedPointer = eventData.pointerId;
        Press();
    }

    /// <summary>누른 포인터의 <paramref name="eventData"/>가 해제되면 클릭 성립 여부와 관계없이 복귀한다.</summary>
    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            EndPress(eventData.pointerId);
        }
    }

    /// <summary>장치 전환 시 해제 없이 이탈만 전달될 수 있어 <paramref name="eventData"/>의 눌림을 정리한다.</summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        EndPress(eventData.pointerId);
    }

    /// <summary>버튼으로 돌아온 <paramref name="eventData"/>가 여전히 이 버튼의 클릭 후보이면 다시 축소한다.</summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData.pointerPress == gameObject && eventData.eligibleForClick && !eventData.dragging)
        {
            OnPointerDown(eventData);
        }
    }

    /// <summary>처음 누른 <paramref name="pointerId"/>의 해제와 이탈 중 한 번만 복귀시킨다.</summary>
    private void EndPress(int pointerId)
    {
        if (_pressedPointer != pointerId)
        {
            return;
        }
        _pressedPointer = null;
        Release();
    }

    /// <summary>
    /// 버튼 클릭 이벤트가 발생했을 때 호출되어 root 객체에 메시지를 전송합니다.
    /// </summary>
    public void OnClickEvent()
    {
        if (_root == null || _unityButton == null || string.IsNullOrEmpty(_callbackName))
        {
            Debug.LogError($"UIButton_{gameObject.name}: Root, Unity Button, or Callback Name is not set.");
            return;
        }

        // 키보드 제출처럼 포인터 없이 실행한 클릭에도 한 번만 피드백을 준다.
        if (isActiveAndEnabled && !_pressedPointer.HasValue && _releaseTween == null)
        {
            Press();
            Release();
        }

        if (!string.IsNullOrEmpty(_callbackValue))
        {
            _root.SendMessage(_callbackName, _callbackValue);
        }
        else
        {
            _root.SendMessage(_callbackName);
        }
    }

    /// <summary>팝업을 다시 열거나 목록 슬롯을 재사용할 때 눌림 상태가 남지 않도록 한다.</summary>
    private void OnDisable()
    {
        if (!_pressedPointer.HasValue && _releaseTween == null)
        {
            return;
        }
        _pressedPointer = null;
        if (_releaseTween != null)
        {
            _releaseTween.Kill();
        }
        ApplyScale(1f);
    }

    /// <summary>
    /// 버튼 이미지를 전달받은 스프라이트로 변경합니다.
    /// </summary>
    /// <param name="sr">변경할 스프라이트입니다.</param>
    public void SetSprite(Sprite sr)
    {
        if (_buttonImage == null || sr == null)
        {
            return;
        }

        _buttonImage.sprite = sr;
    }

    /// <summary>
    /// 코드로 생성한 버튼의 콜백 대상/메서드/인자를 설정합니다.
    /// </summary>
    /// <param name="root">메시지를 수신할 대상 스크립트입니다.</param>
    /// <param name="callbackName">실행할 콜백 메서드 이름입니다.</param>
    /// <param name="callbackValue">콜백에 전달할 인자값입니다.</param>
    public void SetCallback(MonoBehaviour root, string callbackName, string callbackValue)
    {
        _root = root;
        _callbackName = callbackName;
        _callbackValue = callbackValue;
    }

    /// <summary>
    /// 버튼 이미지를 아이콘 스프라이트로 설정합니다(원본 비율 유지, Simple 타입).
    /// </summary>
    /// <param name="sr">표시할 아이콘 스프라이트입니다.</param>
    public void SetIconSprite(Sprite sr)
    {
        if (_buttonImage == null || sr == null)
        {
            return;
        }

        _buttonImage.sprite = sr;
        _buttonImage.type = Image.Type.Simple;
        _buttonImage.preserveAspect = true;
    }

    /// <summary>연타 중에는 직전 복귀를 중단하고 최초 배율을 유지한다.</summary>
    private void Press()
    {
        if (_releaseTween != null)
        {
            _releaseTween.Kill();
        }
        else
        {
            _originScale = transform.localScale;
            if (_buttonImage != null)
            {
                _originPadding = _buttonImage.raycastPadding;
            }
        }
        ApplyScale(ClickScale);
    }

    /// <summary>게임 시간과 독립적으로 버튼을 원래 크기로 복귀시킨다.</summary>
    private void Release()
    {
        _releaseTween = DOVirtual.Float(ClickScale, 1f, ClickUpDuration, ApplyScale)
            .SetEase(Ease.OutBack)
            .SetUpdate(true)
            .OnKill(() => _releaseTween = null);
    }

    /// <summary>표시 배율 <paramref name="scale"/>의 역수로 이미지의 입력 경계를 보정한다.</summary>
    private void ApplyScale(float scale)
    {
        transform.localScale = _originScale * scale;
        if (_buttonImage == null)
        {
            return;
        }
        if (scale == 1f)
        {
            _buttonImage.raycastPadding = _originPadding;
            return;
        }
        RectTransform image = _buttonImage.rectTransform;
        Rect rect = image.rect;
        // 자식 이미지와 버튼 루트의 피벗이 달라도 가장자리에서 시작한 클릭을 유지한다.
        Vector2 pivot = image.InverseTransformPoint(transform.position);
        Vector4 edges = new Vector4(pivot.x - rect.xMin, pivot.y - rect.yMin, rect.xMax - pivot.x, rect.yMax - pivot.y);
        _buttonImage.raycastPadding = _originPadding + (edges - _originPadding) * (1f - 1f / scale);
    }
}

/// <summary>라군 UI 패널과 배지에 같은 둥근 모서리와 윗면의 빛을 그린다.</summary>
internal static class LagoonUI
{
    internal static readonly Color ConfirmInk = new Color32(9, 73, 99, 255);

    /// <summary>선택 창의 빨간 닫기와 단독 안내의 파란 확인을 같은 버튼에서 전환한다.</summary>
    internal static void SetDismiss(Button button, TMPro.TMP_Text label, Sprite sky, bool notice)
    {
        button.image.overrideSprite = notice ? sky : null;
        label.color = notice ? ConfirmInk : Color.white;
        label.text = LocalizationManager.Text(notice ? "common.ok" : "common.close");
    }

    /// <summary>상태에 따라 생성한 표면을 공용 확인 원화로 교체한다.</summary>
    internal static void SetConfirmation(Image face, TMPro.TMP_Text label, Sprite sky)
    {
        face.sprite = sky;
        face.type = Image.Type.Sliced;
        face.pixelsPerUnitMultiplier = 1.8f;
        face.color = Color.white;
        label.color = ConfirmInk;
    }

    private static readonly System.Collections.Generic.Dictionary<Color32, Sprite> _surfaces =
        new System.Collections.Generic.Dictionary<Color32, Sprite>();

    /// <summary>프리팹에 원화가 없는 <paramref name="panel"/>만 기본 표면으로 초기화한다.</summary>
    internal static void PrepareSurface(Image panel)
    {
        if (panel.sprite == null)
        {
            Surface(panel, panel.color);
        }
    }

    /// <summary>선택한 <paramref name="face"/>의 금색 받침만 표시하고 <paramref name="label"/>은 선택에 맞춰 대비를 바꾼다.</summary>
    internal static void SetTab(Image face, TMPro.TMP_Text label, bool selected)
    {
        face.color = selected ? Color.white : Color.clear;
        label.color = selected ? new Color32(101, 51, 14, 255) : new Color32(137, 83, 37, 255);
    }

    /// <summary><paramref name="image"/>에 모서리가 늘어나지 않는 젤리 표면과 <paramref name="tint"/> 색을 적용한다.</summary>
    internal static void Surface(Image image, Color tint)
    {
        Color32 color = tint;
        if (!_surfaces.TryGetValue(color, out Sprite surface) || surface == null)
        {
            surface = CreateSurfaceSprite(color);
            _surfaces[color] = surface;
        }
        image.sprite = surface;
        image.type = Image.Type.Sliced;
        Canvas canvas = image.GetComponentInParent<Canvas>(true);
        if (canvas != null)
        {
            image.pixelsPerUnitMultiplier = canvas.referencePixelsPerUnit / surface.pixelsPerUnit;
        }
        image.color = Color.white;
    }

    /// <summary><paramref name="prefab"/>을 복제해 <paramref name="anchor"/> 바로 뒤에 <paramref name="name"/> 배경을 만들고 <paramref name="tint"/> 색과 양쪽 <paramref name="padding"/> 여백을 적용한다.</summary>
    internal static Image Backplate(Image prefab, RectTransform anchor, string name, Color tint, Vector2 padding)
    {
        Image background = Object.Instantiate(prefab, anchor.parent, false);
        background.name = name;
        background.gameObject.layer = anchor.gameObject.layer;
        RectTransform rect = background.rectTransform;
        rect.SetSiblingIndex(anchor.GetSiblingIndex());
        rect.anchorMin = anchor.anchorMin;
        rect.anchorMax = anchor.anchorMax;
        rect.pivot = anchor.pivot;
        rect.offsetMin = anchor.offsetMin - padding;
        rect.offsetMax = anchor.offsetMax + padding;
        rect.localRotation = anchor.localRotation;
        rect.localScale = anchor.localScale;
        Surface(background, tint);
        return background;
    }

    /// <summary><paramref name="tint"/>마다 한 번만 9분할 표면을 구워 밝은 테두리와 반사광의 색을 보존한다.</summary>
    private static Sprite CreateSurfaceSprite(Color tint)
    {
        const int size = 64;
        const float radius = 18f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "Lagoon Panel";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        Color lowerFace = Color.Lerp(tint, new Color(0.02f, 0.19f, 0.24f), 0.13f);
        Color upperFace = Color.Lerp(tint, Color.white, 0.14f);
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // 모서리 원호와의 거리로 윤곽을 부드럽게 하고, 반사광을 왼쪽 위 고정 영역 안에 담는다.
                float dx = Mathf.Max(Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius), 0f);
                float dy = Mathf.Max(Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius), 0f);
                float inset = radius - Mathf.Sqrt(dx * dx + dy * dy);
                float height = y / (size - 1f);
                Color face = Color.Lerp(lowerFace, upperFace, height);
                Color rim = Color.Lerp(lowerFace * 0.70f, Color.Lerp(tint, Color.white, 0.56f), height);
                Color pixel = Color.Lerp(rim, face, Mathf.Clamp01((inset - 1f) / 3f));
                float glintX = (x - 12f) / 5.2f;
                float glintY = (y - 55f - (x - 12f) * 0.42f) / 1.9f;
                float glint = Mathf.Clamp01(1.5f - glintX * glintX - glintY * glintY);
                pixel = Color.Lerp(pixel, Color.white, 0.46f * glint);
                pixel.a = tint.a * Mathf.Clamp01(inset + 0.5f);
                pixels[y * size + x] = pixel;
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
            100f, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
        sprite.name = texture.name;
        return sprite;
    }
}
