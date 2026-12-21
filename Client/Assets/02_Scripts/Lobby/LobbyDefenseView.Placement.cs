using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>로비의 상하좌우 이동과 두 손가락·휠 확대를 처리하고 전장과 외곽 원화를 같은 좌표에 맞춘다.</summary>
internal sealed partial class LobbyDefenseView : IPointerUpHandler, IBeginDragHandler, IDragHandler, IScrollHandler
{
    private const float SideMargin = (LobbyMeadowImage.LeftCells + LobbyMeadowImage.RightCells) * .5f;
    private const float CenterOffset = (LobbyMeadowImage.RightCells - LobbyMeadowImage.LeftCells) * CellWidth * .5f;
    private const float EndMargin = 2.1f;
    // 첫 행의 캐릭터는 발판보다 위로 솟고 마지막 행 아래에는 울타리가 있다.
    private const float Headroom = 1.4f;
    private const float Footroom = .9f;
    /// <summary>해상도가 바뀌어도 사용자가 고른 확대율 또는 전체 보기를 복원한다.</summary>
    private struct CameraState
    {
        internal float Zoom;
        internal Vector2 Focus;
        internal bool Overview;
    }

    private CameraState _placementCamera;
    private CameraState _lobbyCamera;
    private Vector2 _focus;
    private int? _firstPointer;
    private int? _secondPointer;
    private Vector2 _firstPoint;
    private Vector2 _secondPoint;
    private bool _gesture;
    private int? _tapPointer;

    private Vector2 MapSize => new Vector2(FieldWidth + SideMargin * 2f * CellWidth, FieldHeight + EndMargin * 2f * CellWidth);
    private float FitScale => Mathf.Min(_viewport.rect.width / MapSize.x, _viewport.rect.height / MapSize.y);
    // 로비는 전장의 세로 전체를 맞추고 폭이 모자라면 좌우로 탐색한다. 배치할 때는 눌러야 할 칸을 키운다.
    private float EntryScale => _placing
        ? Mathf.Min(_viewport.rect.height / _session.VisibleRows, _viewport.rect.width / 6f) / CellWidth
        : _viewport.rect.height / ((Rows + Headroom + Footroom) * CellWidth);

    /// <summary>가운데를 비운 9분할 테두리가 창 안의 칸을 가리지 않도록 바깥 5단위에 맞춘다.</summary>
    private void BindRim()
    {
        LagoonUI.Surface(_rim, _rim.color);
        _rim.pixelsPerUnitMultiplier *= _rim.sprite.border.x / 5f;
    }

    /// <summary>제목과 하단 카드를 제외한 안전 영역에 보이는 창을 고정하고 일반 로비와 배치 전장의 시점을 구분한다.</summary>
    private void FitBattlefield()
    {
        const float headerSpace = 136f;
        float tabScale = _mainTab.localScale.x;
        float headerScale = 1f;
        Vector2 headerCenter = new Vector2(0f, 410f);
        bool valid = _placementBounds.width > 0f && _placementBounds.height > 0f;
        if (valid)
        {
            headerScale = Mathf.Min(_placementBounds.width / 744f, tabScale) / tabScale;
            headerCenter = new Vector2(400f * headerScale - _canvasSize.x * .5f / tabScale,
                _placementBounds.yMax / tabScale - 65f * headerScale);
        }
        if (_placing && valid)
        {
            float titleScale = Mathf.Min(_placementBounds.width / 744f, _placementBounds.height / (headerSpace + 372f));
            float titleHeight = headerSpace * titleScale;
            headerScale = titleScale / tabScale;
            headerCenter = new Vector2(_placementBounds.center.x, _placementBounds.yMax - titleHeight * .5f) / tabScale;
            Vector2 size = new Vector2(_placementBounds.width, _placementBounds.height - titleHeight) / tabScale;
            Vector2 center = (_placementBounds.center - Vector2.up * (titleHeight * .5f)) / tabScale;
            SetBoardFrame(size, center);
            if (_placementCamera.Zoom <= 0f)
            {
                _placementCamera.Zoom = 1f;
                // 로비에서 살펴보던 열을 유지하고 중앙 행을 기준으로 온전한 칸을 보여 준다.
                float offset = (Rows - _session.VisibleRows) % 2 * .5f * CellWidth;
                _placementCamera.Focus = new Vector2(_focus.x, offset);
            }
            SetCamera(_placementCamera.Overview ? FitScale : EntryScale * _placementCamera.Zoom, _placementCamera.Focus);
        }
        else
        {
            FitLobbyField(headerCenter.y + _stageHeader.rect.yMin * headerScale, tabScale);
        }
        _stageHeader.localScale = Vector3.one * headerScale;
        _stageHeader.anchoredPosition = headerCenter;
    }

    /// <summary>스테이지 표시 하단 <paramref name="top"/>과 조작 버튼 사이를 탭 배율 <paramref name="tabScale"/> 기준으로 채운다.</summary>
    private void FitLobbyField(float top, float tabScale)
    {
        RectTransform join = (RectTransform)_controls.Join.transform;
        RectTransform placement = (RectTransform)_controls.Placement.transform;
        float bottom = Mathf.Max(join.anchoredPosition.y + join.rect.yMax, placement.anchoredPosition.y + placement.rect.yMax);
        Vector2 size = new Vector2(_canvasSize.x / tabScale, Mathf.Max(1f, top - bottom));
        SetBoardFrame(size, Vector2.up * (top + bottom) * .5f);
        if (_lobbyCamera.Zoom <= 0f)
        {
            SetCamera(EntryScale, new Vector2(-FieldWidth * .5f, (Headroom - Footroom) * CellWidth * .5f));
            return;
        }
        SetCamera(_lobbyCamera.Overview ? FitScale : EntryScale * _lobbyCamera.Zoom, _lobbyCamera.Focus);
    }

    /// <summary><paramref name="center"/>를 중심으로 <paramref name="size"/> 안에 다리와 성문을 포함한 전장을 맞춘다.</summary>
    private void FitOverview(Vector2 size, Vector2 center)
    {
        SetBoardFrame(size, center);
        float scale = FitScale;
        rectTransform.localScale = Vector3.one * scale;
        rectTransform.anchoredPosition = Vector2.left * (CenterOffset * scale);
        SyncLandscape();
    }

    /// <summary>고정 창의 <paramref name="size"/>와 <paramref name="center"/>를 적용한다. 모든 배우는 전장과 같은 배율을 상속한다.</summary>
    private void SetBoardFrame(Vector2 size, Vector2 center)
    {
        if (_viewport.sizeDelta != size || _viewport.anchoredPosition != center)
        {
            // 이전 화면의 손가락 좌표로 확대하거나 잘못된 칸에 배치하지 않는다.
            ClearTouches();
        }
        _viewport.sizeDelta = size;
        _viewport.anchoredPosition = center;
        rectTransform.sizeDelta = new Vector2(FieldWidth, FieldHeight);
        _actorsRoot.sizeDelta = rectTransform.sizeDelta;
        _fieldMask.enabled = _battle == null;
        _rim.rectTransform.sizeDelta = size + Vector2.one * 10f;
        _rim.rectTransform.anchoredPosition = center;
        _rim.enabled = _placing;
        raycastTarget = _battle == null;
        canvasRenderer.cullTransparentMesh = !raycastTarget || _placing;
    }

    /// <summary>확대율 <paramref name="scale"/>과 중앙 전장 좌표 <paramref name="focus"/>를 외곽 여백 안으로 제한한다.</summary>
    private void SetCamera(float scale, Vector2 focus)
    {
        scale = LimitScale(scale);
        float extent = Mathf.Max(0f, (MapSize.x - _viewport.rect.width / scale) * .5f);
        // 좁은 화면에서 최대 확대해도 다리나 성문이 창의 절반을 넘지 않게 한다.
        float left = Mathf.Max(-FieldWidth * .5f, CenterOffset - extent);
        float right = Mathf.Min(FieldWidth * .5f, CenterOffset + extent);
        GetLobbyVerticalLimits(scale, out float minimum, out float maximum);
        _focus = new Vector2(Mathf.Clamp(focus.x, left, right), Mathf.Clamp(focus.y, minimum, maximum));
        rectTransform.localScale = Vector3.one * scale;
        rectTransform.anchoredPosition = -_focus * scale;
        // 최소 배율에서도 빈 여백으로 시작한 드래그를 받는다. 실제 배치는 PointerCell에서 격자 안으로 제한한다.
        raycastPadding = Vector4.one * (-Mathf.Max(_viewport.rect.width, _viewport.rect.height) / scale);
        SyncLandscape();
    }

    /// <summary>배율 <paramref name="scale"/>에서 위아래 끝 행을 맞출 시점의 <paramref name="minimum"/>과 <paramref name="maximum"/>을 구한다.</summary>
    private void GetLobbyVerticalLimits(float scale, out float minimum, out float maximum)
    {
        float space = _viewport.rect.height / scale - FieldHeight;
        float top = Headroom * CellWidth;
        float bottom = Footroom * CellWidth;
        // 전장이 창보다 작아지면 두 끝의 순서가 바뀐다. 남는 공간에서도 같은 방향으로 드래그한다.
        float alignTop = top - space * .5f;
        float alignBottom = space * .5f - bottom;
        minimum = Mathf.Min(alignTop, alignBottom);
        maximum = Mathf.Max(alignTop, alignBottom);
    }

    /// <summary>요청한 <paramref name="scale"/>을 전장 전체가 보이는 크기와 진입 크기의 두 배 사이로 제한한다.</summary>
    private float LimitScale(float scale) => Mathf.Clamp(scale, FitScale, EntryScale * 2f);

    /// <summary>배경의 좌표계에 격자의 위치와 배율, 보이는 창을 한 번에 전달한다.</summary>
    private void SyncLandscape()
    {
        Vector2 center = _viewport.anchoredPosition - _background.rectTransform.anchoredPosition;
        Rect window = new Rect(center - _viewport.rect.size * .5f, _viewport.rect.size);
        LobbyMeadowImage.Layout layout = LobbyMeadowImage.Layout.Lobby;
        if (_battle != null)
        {
            layout = LobbyMeadowImage.Layout.Battle;
        }
        else if (_placing)
        {
            layout = LobbyMeadowImage.Layout.Placement;
        }
        _background.SetField(window, center + rectTransform.anchoredPosition, Columns, Rows,
            CellWidth * rectTransform.localScale.x, layout);
    }

    /// <summary>입력 <paramref name="data"/>의 화면 좌표를 확대되지 않은 창의 로컬 좌표로 바꾼다.</summary>
    private Vector2 LocalPoint(PointerEventData data)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, data.position, _world.worldCamera, out Vector2 point);
        return point;
    }

    /// <summary>전장에서 시작한 <paramref name="data"/>만 추적한다. 두 번째 손가락부터는 양쪽 탭을 모두 취소한다.</summary>
    private bool TrackTouch(PointerEventData data)
    {
        _tapPointer = null;
        if (_battle != null || AwaitingSiegeConfirmation || !_viewport.rect.Contains(LocalPoint(data)))
        {
            data.eligibleForClick = false;
            return false;
        }
        if (!_firstPointer.HasValue)
        {
            _firstPointer = data.pointerId;
            _firstPoint = LocalPoint(data);
            return true;
        }
        if (!_secondPointer.HasValue && data.pointerId != _firstPointer)
        {
            _secondPointer = data.pointerId;
            _secondPoint = LocalPoint(data);
            BeginGesture();
        }
        data.eligibleForClick = false;
        return false;
    }

    /// <summary>이동 전의 공격 범위와 봉쇄 후보는 지우고 선택한 카드는 유지한다.</summary>
    private void BeginGesture()
    {
        _gesture = true;
        _tapPointer = null;
        _confirmationPointer = null;
        PreviewCell(-1);
    }

    /// <summary>입력 <paramref name="eventData"/>가 탭 범위를 벗어나면 배치를 차단한다.</summary>
    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.pointerId == _firstPointer || eventData.pointerId == _secondPointer)
        {
            BeginGesture();
            eventData.eligibleForClick = false;
        }
    }

    /// <summary>움직인 <paramref name="eventData"/>를 반영하고 두 손가락 사이에 있던 지점을 새 중심에 맞춘다.</summary>
    public void OnDrag(PointerEventData eventData)
    {
        if (_battle != null || AwaitingSiegeConfirmation ||
            (eventData.pointerId != _firstPointer && eventData.pointerId != _secondPointer))
        {
            return;
        }
        Vector2 before = _firstPoint;
        bool pinch = _secondPointer.HasValue;
        float distance = Vector2.Distance(_firstPoint, _secondPoint);
        if (pinch)
        {
            before = (_firstPoint + _secondPoint) * .5f;
        }
        if (eventData.pointerId == _firstPointer)
        {
            _firstPoint = LocalPoint(eventData);
        }
        else
        {
            _secondPoint = LocalPoint(eventData);
        }
        Vector2 after = _firstPoint;
        float factor = 1f;
        if (pinch)
        {
            after = (_firstPoint + _secondPoint) * .5f;
            factor = Mathf.Max(4f, Vector2.Distance(_firstPoint, _secondPoint)) / Mathf.Max(4f, distance);
        }
        ZoomAt(before, after, factor);
    }

    /// <summary>전장 위에서만 <paramref name="eventData"/>의 휠 방향에 맞춰 커서 위치를 유지하며 확대한다.</summary>
    public void OnScroll(PointerEventData eventData)
    {
        if (_battle != null || AwaitingSiegeConfirmation || eventData.scrollDelta.y == 0f)
        {
            return;
        }
        Vector2 point = LocalPoint(eventData);
        if (_viewport.rect.Contains(point))
        {
            BeginGesture();
            ZoomAt(point, point, Mathf.Pow(1.16f, Mathf.Clamp(eventData.scrollDelta.y, -3f, 3f)));
            _gesture = _firstPointer.HasValue;
        }
    }

    /// <summary><paramref name="before"/>의 전장 지점을 <paramref name="factor"/>배 확대 후 <paramref name="after"/>에 유지한다.</summary>
    private void ZoomAt(Vector2 before, Vector2 after, float factor)
    {
        float previous = rectTransform.localScale.x;
        float scale = LimitScale(previous * factor);
        SetCamera(scale, _focus + before / previous - after / scale);
        // 레이아웃 변경으로 제한된 시점은 저장하지 않고 직접 조작한 시점만 기록한다.
        ref CameraState camera = ref (_placing ? ref _placementCamera : ref _lobbyCamera);
        camera.Zoom = scale / EntryScale;
        camera.Overview = Mathf.Approximately(scale, FitScale);
        camera.Focus = _focus;
    }

    /// <summary>놓은 <paramref name="eventData"/>는 클릭에서 제외하고 남은 한 손가락으로 이동을 이어 간다.</summary>
    public void OnPointerUp(PointerEventData eventData)
    {
        // 일부 입력 모듈은 Up을 보내기 전에 클릭 가능 여부를 저장하므로 클릭 수신 시에도 포인터를 대조한다.
        _tapPointer = null;
        if (!_gesture && eventData.pointerId == _firstPointer && !eventData.dragging)
        {
            _tapPointer = eventData.pointerId;
        }
        else
        {
            eventData.eligibleForClick = false;
        }
        if (eventData.pointerId == _firstPointer)
        {
            _firstPointer = _secondPointer;
            _firstPoint = _secondPoint;
            _secondPointer = null;
        }
        else if (eventData.pointerId == _secondPointer)
        {
            _secondPointer = null;
        }
        _gesture = _firstPointer.HasValue && _gesture;
    }

    /// <summary>창이나 화면 전환으로 손을 뗀 이벤트를 받지 못했을 때 남은 입력을 폐기한다.</summary>
    private void ClearTouches()
    {
        _tapPointer = null;
        _firstPointer = null;
        _secondPointer = null;
        _gesture = false;
    }

    /// <summary>앱의 포커스 <paramref name="focused"/>가 사라지면 제스처를 끝낸다.</summary>
    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            ClearTouches();
        }
    }
}
