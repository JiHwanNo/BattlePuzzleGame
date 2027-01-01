using TMPro;
using UnityEngine;

/// <summary>안전 영역 안에서 내 퍼즐 위에 시간·피벗·점수를 한 줄로 모으고 그 위에 방어 전장을 배치한다.</summary>
internal sealed class BattleHudLayout
{
    private float RowWidth => View.Row.sizeDelta.x;
    private float RowHeight => View.Row.sizeDelta.y;
    private const float ScorePulseDuration = 0.25f;
    private static readonly Color32 ScoreCream = new Color32(255, 249, 220, 255);
    private static readonly Color32 TimerMint = new Color32(229, 250, 242, 255);
    private readonly Canvas _canvas;
    private readonly TMP_Text _timer;
    private readonly TMP_Text _score;
    private readonly TMP_Text _hint;
    private bool _ending;
    private bool _pivotActive;
    private float _scorePulseStart = -1f;
    private readonly PuzzleBoardView _board;
    private readonly Camera _camera;
    private readonly bool _hasField;
    private readonly bool _hasOpponent;
    private readonly float _pauseRightEdge;
    private UILayout.Viewport _layout;
    internal BattleSummonFieldView Field { get; }
    internal BattleHudView View { get; }

    /// <summary>경기 정보와 퍼즐을 연결하고 배경을 준비한다. 가로 배치에는 일시정지 버튼 끝 <paramref name="pauseRightEdge"/>를 반영한다.</summary>
    internal BattleHudLayout(BattleHudView hudPrefab, BattleSummonFieldView fieldPrefab, TMP_Text timer, TMP_Text score, TMP_Text hint,
        PuzzleBoardView board, Camera camera, bool hasField, bool hasOpponent, LobbyMeadowImage tutorialBackground, float pauseRightEdge)
    {
        _timer = timer;
        _score = score;
        _hint = hint;
        _board = board;
        _camera = camera;
        _hasField = hasField;
        _hasOpponent = hasOpponent;
        _pauseRightEdge = pauseRightEdge;
        if (!hasOpponent)
        {
            tutorialBackground.SetForest(LobbyFieldSkin.Current);
            tutorialBackground.gameObject.SetActive(true);
            // 타이틀에서 이어진 카메라가 게임 씬의 카메라를 대체할 수 있다.
            tutorialBackground.canvas.worldCamera = camera;
        }
        RectTransform hud = (RectTransform)timer.transform.parent;
        _canvas = timer.canvas.rootCanvas;
        PrepareLabel(timer, 30f, TextAlignmentOptions.Center);
        PrepareLabel(score, 34f, TextAlignmentOptions.Center);
        PrepareLabel(hint, 23f, TextAlignmentOptions.Center);
        // 반짝임은 렌더러의 색만 바꿔 매 프레임 글자 메시를 다시 만들지 않는다.
        timer.color = score.color = Color.white;
        timer.canvasRenderer.SetColor(TimerMint);
        score.canvasRenderer.SetColor(ScoreCream);
        View = Object.Instantiate(hudPrefab, hud, false);
        View.Bind(timer, score);
        LayoutClock();
        if (hasField)
        {
            Field = Object.Instantiate(fieldPrefab, hud, false);
        }
        RefreshLayout();
    }

    /// <summary>마지막 5초에는 소환 종료 안내에 필요한 만큼만 시계 옆 숫자 영역을 넓힌다.</summary>
    private void LayoutClock()
    {
        float textWidth = _ending ? 138f : 78f;
        float trackLeft = 60f + textWidth;
        // 종료 안내는 문장 원래의 자간을 쓰고 글꼴 외곽에 좌우 여백을 남긴다.
        _timer.characterSpacing = _ending ? 0f : View.NumberSpacing;
        _timer.margin = _ending ? new Vector4(3f, 0f, 3f, 0f) : Vector4.zero;
        Place(_timer.rectTransform, 51f, 7f, textWidth, 40f);
        Place(View.Track, trackLeft, 14f, View.TimePlate.rect.width - trackLeft - 17f, 26f);
    }

    /// <summary><paramref name="text"/>를 <paramref name="size"/> 크기와 <paramref name="alignment"/> 정렬의 배틀 한 줄 표시로 설정한다.</summary>
    private static void PrepareLabel(TMP_Text text, float size, TextAlignmentOptions alignment)
    {
        text.margin = Vector4.zero;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = size;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.alignment = alignment;
        text.color = TimerMint;
        text.raycastTarget = false;
    }

    /// <summary>보드의 실제 윗변을 기준으로 경기 정보 줄과 조작 안내 또는 방어 전장을 맞춘다.</summary>
    internal void RefreshLayout()
    {
        // 화면 크기가 같아도 캔버스의 기준 픽셀 수는 달라질 수 있다.
        View.RefreshSurfaceDensity(_canvas.referencePixelsPerUnit);
        float scale = _canvas.scaleFactor;
        if (!UILayout.TryUpdate(ref _layout, scale))
        {
            return;
        }
        Rect safe = _layout.SafeArea;
        float left = safe.xMin + 18f;
        float bottom = safe.yMin + 14f;
        float top = safe.yMax;
        float width = Mathf.Max(1f, safe.width - 36f);
        const float borderGap = 19f;
        const float topGap = 10f;
        const float hintHeight = 48f;
        bool separatePreview = _hasOpponent && !_hasField;
        // 구형 대전의 상대 퍼즐은 가로 화면에서 오른쪽, 세로 화면에서 위쪽 공간을 쓴다.
        bool previewOnRight = separatePreview && safe.width > safe.height;
        bool tutorialOnRight = !_hasOpponent && safe.width > safe.height;
        // 위쪽에 전장 대신 보드가 닿는 가로 배치에서는 버튼 오른쪽부터 퍼즐과 안내를 나눈다.
        if (previewOnRight || tutorialOnRight)
        {
            left += _pauseRightEdge;
            width = Mathf.Max(1f, width - _pauseRightEdge);
        }
        float boardWidth = previewOnRight ? Mathf.Max(1f, width - BattleReplayPreview.MaxWidth) : width;
        float reservedTop = separatePreview && !previewOnRight ? BattleReplayPreview.MaxHeight : 0f;
        if (tutorialOnRight)
        {
            boardWidth = width * .54f;
        }
        else if (!_hasOpponent)
        {
            reservedTop = Mathf.Min(550f, safe.height * .39f);
        }
        float rowScale = Mathf.Min(1f, boardWidth / RowWidth);
        float available = Mathf.Max(1f, top - bottom - reservedTop - borderGap - RowHeight * rowScale - topGap);
        float boardHeight = _hasField ? available * 0.54f : available;
        Rect bounds = new Rect(left * scale, bottom * scale, boardWidth * scale, boardHeight * scale);
        Rect fitted = _board.FitBattleBoard(_camera, bounds);

        // 아이콘과 글자를 같은 비율로 줄이고 피벗이 커질 때도 보드 테두리와 겹치지 않게 한다.
        float rowBottom = fitted.yMax / scale + borderGap;
        float rowLeft = fitted.center.x / scale - RowWidth * rowScale * 0.5f;
        Place(View.Row, rowLeft, rowBottom, RowWidth, RowHeight);
        View.Row.localScale = Vector3.one * rowScale;
        float aboveRow = rowBottom + RowHeight * rowScale + topGap;
        if (Field != null)
        {
            Place((RectTransform)Field.transform, safe.xMin, aboveRow, safe.width, Mathf.Max(1f, top - aboveRow));
            Field.FitField();
        }
        if (!_hasOpponent)
        {
            // 시범은 정보 줄의 자식이다. 보드 위의 콤보 문구와 겹치지 않도록 간격을 둔다.
            float gap = Mathf.Min(112f, (top - aboveRow) * .24f);
            Rect area = tutorialOnRight
                ? new Rect(left + boardWidth, bottom, width - boardWidth, top - bottom)
                : new Rect(left, aboveRow + gap, width, top - aboveRow - gap);
            area.position -= new Vector2(rowLeft, rowBottom);
            View.Tutorial.Fit(area, rowScale);
        }
        Place(_hint.rectTransform, left, aboveRow, boardWidth, hintHeight);
    }

    /// <summary><paramref name="rect"/>를 화면 왼쪽 아래 기준 <paramref name="x"/>, <paramref name="y"/>에 <paramref name="width"/>와 <paramref name="height"/>로 배치한다.</summary>
    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.SetFrame(new Vector2(x, y), new Vector2(width, height));
    }

    /// <summary><paramref name="ratio"/>만큼 시간 게이지를 채우고 <paramref name="ending"/>인 마지막 5초를 강조한다.</summary>
    internal void SetTime(float ratio, bool ending)
    {
        if (_ending != ending)
        {
            _ending = ending;
            _timer.canvasRenderer.SetColor(ending ? Color.white : (Color)TimerMint);
            LayoutClock();
        }
        View.Fill.fillAmount = Mathf.Clamp01(ratio);
        if (!_pivotActive)
        {
            View.Fill.color = TimeColor;
        }
    }

    private Color32 TimeColor => _ending ? new Color32(255, 190, 83, 255) : new Color32(100, 236, 211, 255);

    /// <summary>보드 테두리의 <paramref name="pulse"/> 강도에 맞춘 두 게이지의 공통 채움색을 반환한다.</summary>
    internal static Color PivotGold(float pulse) =>
        Color.Lerp(new Color32(255, 166, 45, 255), new Color32(255, 235, 125, 255), pulse);

    /// <summary>득점하면 현재 숫자를 중심으로 한 번 확대하고 연속 득점 시에도 효과를 겹치지 않는다.</summary>
    internal void PlayScorePulse() => _scorePulseStart = Time.time;

    /// <summary><paramref name="pivotActive"/> 동안 보드 테두리와 같은 박자로 경기 정보 줄을 밝히고 득점 강조를 함께 반영한다.</summary>
    internal void RefreshEffects(bool pivotActive)
    {
        if (!pivotActive && !_pivotActive && _scorePulseStart < 0f)
        {
            return;
        }
        if (_pivotActive != pivotActive)
        {
            _pivotActive = pivotActive;
            View.TimeGlow.enabled = View.PivotGlow.enabled = View.ScoreGlow.enabled = pivotActive;
            if (!pivotActive)
            {
                if (!_ending)
                {
                    _timer.canvasRenderer.SetColor(TimerMint);
                }
                View.Fill.color = TimeColor;
            }
        }
        Color number = ScoreCream;
        if (pivotActive)
        {
            float pulse = _board.PivotPulse;
            Color glow = new Color(1f, 1f, 1f, Mathf.Lerp(0.32f, 0.95f, pulse));
            View.TimeGlow.color = View.PivotGlow.color = View.ScoreGlow.color = glow;
            View.Fill.color = PivotGold(pulse);
            number = Color.Lerp(new Color32(255, 201, 74, 255), new Color32(255, 247, 176, 255), pulse);
            if (!_ending)
            {
                _timer.canvasRenderer.SetColor(number);
            }
        }

        if (_scorePulseStart < 0f)
        {
            _score.canvasRenderer.SetColor(number);
            return;
        }
        float progress = Mathf.Clamp01((Time.time - _scorePulseStart) / ScorePulseDuration);
        float pop = progress < 1f ? Mathf.Sin(progress * Mathf.PI) : 0f;
        _score.rectTransform.localScale = Vector3.one * (1f + 0.12f * pop);
        Color highlight = pivotActive ? Color.white : (Color)new Color32(255, 221, 96, 255);
        _score.canvasRenderer.SetColor(Color.Lerp(number, highlight, pop));
        if (progress >= 1f)
        {
            _scorePulseStart = -1f;
        }
    }
}
