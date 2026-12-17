using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>선택한 버튼의 위치와 설명 길이에 맞춰 크기와 화살표를 조절하는 공용 말풍선이다.</summary>
internal sealed class UIResourceTooltip : MonoBehaviour
{
    [SerializeField] private RectTransform _panel;
    [SerializeField] private RectTransform _arrow;
    [SerializeField] private TMP_Text _body;
    [SerializeField] private Vector2 _minimumSize;
    [SerializeField] private float _maximumWidth;
    [SerializeField] private float _margin;
    [SerializeField] private float _corner;
    [SerializeField] private float _arrowOverlap;

    private Action _onClosed;
    private bool _preferAbove;
    private float _heightRatio;
    private Vector2 _areaSize;
    private Rect _region;
    private readonly Vector3[] _corners = new Vector3[4];

    internal Button Source { get; private set; }
    internal RectTransform Area => (RectTransform)transform;

    /// <summary>안전 영역 안에서 호출 화면이 지정한 비율을 캔버스 좌표로 변환한다.</summary>
    private Rect Bounds => new Rect(Rect.NormalizedToPoint(Area.rect, _region.min), Vector2.Scale(Area.rect.size, _region.size));

    /// <summary><paramref name="source"/>의 <paramref name="descriptionKey"/> 설명을 <paramref name="region"/>의 비율 범위에 표시한다.
    /// 영역을 생략하면 전체를 쓰고, 닫을 때 <paramref name="onClosed"/>를 호출한다.</summary>
    internal void Show(Button source, string descriptionKey, Action onClosed = null, Rect? region = null)
    {
        ShowText(source, LocalizationManager.Text(descriptionKey), false, onClosed, region);
    }

    /// <summary><paramref name="source"/>에 번역한 <paramref name="text"/>를 표시하고 <paramref name="preferAbove"/>면 위쪽을 우선한다.
    /// <paramref name="region"/> 영역 높이의 <paramref name="heightRatio"/>까지 쓰고 닫을 때 <paramref name="onClosed"/>를 호출한다.</summary>
    internal void ShowText(Button source, string text, bool preferAbove, Action onClosed = null, Rect? region = null, float heightRatio = 1f)
    {
        if (Source != null && Source != source)
        {
            Hide();
        }
        Source = source;
        _onClosed = onClosed;
        if (region.HasValue)
        {
            _region = region.Value;
        }
        else
        {
            _region = new Rect(0f, 0f, 1f, 1f);
        }
        source.Select();
        _preferAbove = preferAbove;
        _heightRatio = heightRatio;
        _body.text = text;
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        Measure();
        Place();
    }

    /// <summary>말풍선을 닫고 호출 화면에 한 번만 알린다.</summary>
    internal void Hide() => ClearSelection(true);

    /// <summary>닫거나 재사용하는 <paramref name="parent"/>에 속한 버튼의 말풍선만 정리한다.</summary>
    internal void HideWithin(Transform parent)
    {
        if (Source != null && Source.transform.IsChildOf(parent))
        {
            Hide();
        }
    }

    /// <summary>상위 화면을 닫아도 호출 화면에서 숨긴 조작부를 복원한다.</summary>
    private void OnDisable() => ClearSelection(false);

    /// <summary>기존 선택을 먼저 해제하고 <paramref name="hide"/>가 참이면 직접 숨긴 뒤 호출 화면에 알린다.</summary>
    private void ClearSelection(bool hide)
    {
        Action closed = _onClosed;
        _onClosed = null;
        Source = null;
        if (hide && gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
        if (closed != null)
        {
            closed();
        }
    }

    /// <summary>선택이 풀리면 닫고, 선택 중에는 이동하는 버튼과 화면 크기를 따라간다.</summary>
    private void LateUpdate()
    {
        if (Source == null || !Source.isActiveAndEnabled || !Source.IsInteractable() ||
            EventSystem.current == null || EventSystem.current.currentSelectedGameObject != Source.gameObject)
        {
            Hide();
            return;
        }
        if (_areaSize != Area.rect.size)
        {
            Measure();
        }
        Place();
    }

    /// <summary>프리팹의 여백을 보존하고 긴 설명은 최대 폭에서 줄을 바꿔 아래로 늘린다.</summary>
    private void Measure()
    {
        _areaSize = Area.rect.size;
        RectTransform body = _body.rectTransform;
        float textWidth = _body.GetPreferredValues(_body.text).x;
        float inset = -body.sizeDelta.x;
        float limit = Mathf.Min(_maximumWidth, Bounds.width - 2f * _margin);
        float width = Mathf.Max(_minimumSize.x, Mathf.Min(limit, Mathf.Ceil(textWidth) + inset + 2f));
        float height = _body.GetPreferredValues(_body.text, width - inset, Mathf.Infinity).y - body.sizeDelta.y;
        _panel.sizeDelta = new Vector2(width, Mathf.Max(_minimumSize.y, Mathf.Ceil(height)));
    }

    /// <summary>우선하는 방향이 좁으면 여유가 있는 쪽으로 뒤집는다. 화살표는 둥근 모서리를 피해 버튼 중앙을 가리킨다.</summary>
    private void Place()
    {
        RectTransform area = Area;
        Rect bounds = Bounds;
        ((RectTransform)Source.transform).GetWorldCorners(_corners);
        Vector3 bottom = area.InverseTransformPoint(_corners[0]);
        Vector3 top = area.InverseTransformPoint(_corners[2]);
        float targetX = (bottom.x + top.x) * .5f;
        float below = bottom.y - bounds.yMin - _margin;
        float above = bounds.yMax - top.y - _margin;
        Vector2 size = _panel.sizeDelta;
        Vector2 arrow = _arrow.rect.size;
        float tail = arrow.y - _arrowOverlap;
        float scale = Mathf.Clamp01((bounds.width - 2f * _margin) / size.x);
        scale = Mathf.Min(scale, bounds.height * _heightRatio / (size.y + tail));
        float requiredHeight = (size.y + tail) * scale;
        bool flip = _preferAbove ? above >= requiredHeight || above > below : below < requiredHeight && above > below;
        scale = Mathf.Min(scale, Mathf.Max(0f, Mathf.Max(above, below)) / (size.y + tail));
        if (scale <= 0f)
        {
            _panel.localScale = Vector3.zero;
            return;
        }
        float edge = _margin + size.x * scale * .5f;
        float x = Mathf.Clamp(targetX, bounds.xMin + edge, bounds.xMax - edge);
        float direction = flip ? -1f : 1f;
        float y = (flip ? top.y : bottom.y) - direction * (size.y * .5f + tail) * scale;
        _panel.localScale = Vector3.one * scale;
        _panel.anchoredPosition = new Vector2(x, y) - area.rect.center;
        float travel = Mathf.Max(0f, (size.x - arrow.x) * .5f - _corner);
        float offset = Mathf.Clamp((targetX - x) / scale, -travel, travel);
        _arrow.localScale = new Vector3(1f, direction, 1f);
        _arrow.anchoredPosition = new Vector2(offset, direction * ((size.y + arrow.y) * .5f - _arrowOverlap));
    }
}
