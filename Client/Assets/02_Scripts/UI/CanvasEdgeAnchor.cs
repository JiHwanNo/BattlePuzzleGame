using UnityEngine;

/// <summary>
/// 루트 캔버스의 가장자리(상단/세이프상단/하단/세이프하단) 기준으로 UI 오브젝트의 세로 위치를 잡는 공용 컴포넌트입니다.
/// 캔버스가 match-width로 스케일되어 화면 비율마다 세로 가시 범위가 달라져도, 캔버스 rect와 Screen.safeArea를 읽어
/// 선택한 가장자리에 항상 정렬합니다(가로 위치는 작성된 값 유지). 에디트 모드에서도 동작합니다.
/// 전제: 루트 캔버스가 Screen Space - Overlay이고(픽셀↔캔버스 단위 환산이 scaleFactor로 일치) 회전·비균등 스케일이 없는 계층입니다.
/// 가로 세이프영역(좌우 노치, 가로 모드 등)은 의도적으로 처리하지 않습니다(세로 전용).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class CanvasEdgeAnchor : MonoBehaviour
{
    /// <summary> 배치 기준 가장자리입니다. </summary>
    public enum AnchorEdge
    {
        /// <summary> 캔버스 최상단입니다. </summary>
        Top,
        /// <summary> 세이프 영역 상단(노치 등 아래)입니다. </summary>
        SafeTop,
        /// <summary> 캔버스 최하단입니다. </summary>
        Bottom,
        /// <summary> 세이프 영역 하단(홈 인디케이터 등 위)입니다. </summary>
        SafeBottom
    }

    /// <summary> 배치 기준 가장자리입니다. </summary>
    [SerializeField]
    private AnchorEdge _edge = AnchorEdge.Bottom;

    /// <summary> 가장자리로부터 안쪽으로 띄울 여백입니다(캔버스 단위, +면 화면 안쪽). </summary>
    [SerializeField]
    private float _offset = 0f;

    /// <summary> 배치 대상 RectTransform입니다. </summary>
    private RectTransform _rt;

    /// <summary> 기준이 되는 루트 캔버스입니다. </summary>
    private Canvas _rootCanvas;

    /// <summary> 루트 캔버스의 RectTransform입니다. </summary>
    private RectTransform _canvasRt;

    /// <summary> 재배치 중 재진입을 막는 플래그입니다. </summary>
    private bool _applying;

    private UILayout.Viewport _layout;

    /// <summary>다시 켜진 요소는 화면 크기가 그대로여도 재배치한다.</summary>
    private void OnEnable() => Apply();

    /// <summary>화면 또는 안전 영역이 바뀔 때만 정렬한다.</summary>
    private void Update() => Apply(false);

    /// <summary>
    /// 캔버스/요소 크기(해상도·세이프영역 변화 포함)가 바뀌면 다시 배치합니다.
    /// </summary>
    private void OnRectTransformDimensionsChange()
    {
        if (isActiveAndEnabled)
        {
            Apply();
        }
    }

    /// <summary>
    /// 부모가 바뀌면(다른 캔버스로 이동 포함) 캐시된 캔버스 참조를 버리고 다시 배치합니다.
    /// </summary>
    private void OnTransformParentChanged()
    {
        _rootCanvas = null;
        _canvasRt = null;
        if (isActiveAndEnabled)
        {
            Apply();
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// 인스펙터에서 값 변경 시 에디트 모드에서도 즉시 반영합니다.
    /// transform 변경은 OnValidate 호출 스택에서 직접 하면 경고/프리팹 문제가 생길 수 있어 다음 에디터 틱으로 미룹니다.
    /// </summary>
    private void OnValidate()
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this == null)
            {
                return;
            }

            Apply();
        };
    }
#endif

    /// <summary>
    /// 배치 기준 가장자리를 런타임에 변경하고 즉시 재배치합니다.
    /// </summary>
    /// <param name="edge">새 배치 기준 가장자리입니다.</param>
    public void SetEdge(AnchorEdge edge)
    {
        _edge = edge;
        Apply();
    }

    /// <summary>
    /// 필요한 참조(RectTransform, 루트 캔버스)를 확보합니다.
    /// </summary>
    private void Resolve()
    {
        if (_rt == null)
        {
            _rt = transform as RectTransform;
        }

        if (_rootCanvas == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                _rootCanvas = canvas.rootCanvas;
                _canvasRt = _rootCanvas.transform as RectTransform;
            }
        }
    }

    /// <summary>
    /// 선택한 가장자리에 맞춰 요소의 세로 위치를 다시 계산해 적용합니다.
    /// </summary>
    public void Apply() => Apply(true);

    /// <summary>요소 자체가 변하면 <paramref name="force"/>로 위치를 다시 맞춘다.</summary>
    private void Apply(bool force)
    {
        if (_applying)
        {
            return;
        }

        Resolve();
        if (_rt == null || _rootCanvas == null || _canvasRt == null)
        {
            return;
        }

        Rect canvasRect = _canvasRt.rect;
        if (!UILayout.TryUpdate(ref _layout, canvasRect.size, force))
        {
            return;
        }
        bool fromTop = _edge == AnchorEdge.Top || _edge == AnchorEdge.SafeTop;
        float edgeY = _edge switch
        {
            AnchorEdge.Top => canvasRect.yMax,
            AnchorEdge.Bottom => canvasRect.yMin,
            AnchorEdge.SafeTop => canvasRect.yMin + _layout.SafeArea.yMax,
            _ => canvasRect.yMin + _layout.SafeArea.yMin
        };
        float pivotLocalY = edgeY + (fromTop ? -_offset : _offset) + (_rt.pivot.y - (fromTop ? 1f : 0f)) * _rt.rect.height;
        Vector3 worldPivot = _canvasRt.TransformPoint(new Vector3(0f, pivotLocalY, 0f));

        Vector3 position = _rt.position;
        if (Mathf.Approximately(position.y, worldPivot.y))
        {
            return;
        }

        _applying = true;
        position.y = worldPivot.y;
        try
        {
            _rt.position = position;
        }
        finally
        {
            _applying = false;
        }
    }
}
