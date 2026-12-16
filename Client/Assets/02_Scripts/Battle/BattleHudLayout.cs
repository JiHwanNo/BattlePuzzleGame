using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>안전 영역 안에서 내 퍼즐 위에 시간·피벗·점수를 한 줄로 모으고 그 위에 방어 전장을 배치한다.</summary>
internal sealed class BattleHudLayout
{
    private const float RowWidth = 764f;
    private const float RowHeight = 56f;
    private const float TimeWidth = 306f;
    private const float ScoreWidth = 150f;
    private const float GroupGap = 22f;
    private const float ScorePulseDuration = 0.25f;
    private static readonly Color32 ScoreCream = new Color32(255, 249, 220, 255);
    private static readonly Color32 TimerMint = new Color32(229, 250, 242, 255);
    private readonly RectTransform _row;
    private readonly Canvas _canvas;
    private readonly TMP_Text _timer;
    private readonly TMP_Text _score;
    private readonly TMP_Text _hint;
    private bool _ending;
    private bool _pivotActive;
    private float _scorePulseStart = -1f;
    private readonly Image _timeGlow;
    private readonly Image _pivotGlow;
    private readonly Image _scoreGlow;
    private readonly RectTransform _track;
    private readonly Image _fill;
    private readonly PuzzleBoardView _board;
    private readonly Camera _camera;
    private readonly TutorialBackdrop _tutorialBackdrop;
    private readonly bool _hasOpponent;
    private readonly bool _hasField;
    private Rect _lastSafe;
    private Vector2 _lastSize;
    private float _lastScale;
    internal RectTransform FieldHost { get; }
    internal RectTransform PivotHost { get; }

    /// <summary><paramref name="timer"/>, <paramref name="score"/>, <paramref name="hint"/>를 배틀에 맞추고 <paramref name="board"/>와 <paramref name="camera"/>를 연결한다.
    /// <paramref name="hasOpponent"/>와 <paramref name="hasField"/>로 상대 미리보기와 방어 전장의 공간을 정한다.</summary>
    internal BattleHudLayout(TMP_Text timer, TMP_Text score, TMP_Text hint, PuzzleBoardView board, Camera camera, bool hasOpponent, bool hasField)
    {
        _timer = timer;
        _score = score;
        _hint = hint;
        _board = board;
        _camera = camera;
        _hasOpponent = hasOpponent;
        _hasField = hasField;
        RectTransform hud = (RectTransform)timer.transform.parent;
        _canvas = timer.canvas.rootCanvas;
        if (!hasOpponent)
        {
            _tutorialBackdrop = TutorialBackdrop.Create(board);
        }
        PrepareLabel(timer, 30f, TextAlignmentOptions.Center);
        PrepareLabel(score, 34f, TextAlignmentOptions.Center);
        PrepareLabel(hint, 23f, TextAlignmentOptions.Center);
        // 반짝임은 렌더러의 색만 바꿔 매 프레임 글자 메시를 다시 만들지 않는다.
        timer.color = score.color = Color.white;
        timer.canvasRenderer.SetColor(TimerMint);
        score.canvasRenderer.SetColor(ScoreCream);
        _row = Child("보드 위 경기 정보", hud);
        Texture2D capsules = AssetManager.Instance.LoadAsset<Texture2D>("LobbyResourceBar");
        RectTransform timePlate = CreateCapsule("시계와 남은 시간", capsules, 0);
        Place(timePlate, 8f, 1f, TimeWidth, 54f);
        CreateClock(timePlate, capsules);
        timer.rectTransform.SetParent(timePlate, false);
        _track = Child("시간 게이지", timePlate);
        _fill = CreateGauge(_track);
        _timeGlow = CreateGlow(timePlate, 8f);
        LayoutClock();

        RectTransform scorePlate = CreateCapsule("경기 점수", capsules, 1);
        float scoreLeft = RowWidth - ScoreWidth;
        Place(scorePlate, scoreLeft, 1f, ScoreWidth, 54f);
        _scoreGlow = CreateGlow(scorePlate, 0f);
        RectTransform number = score.rectTransform;
        number.SetParent(scorePlate, false);
        number.anchorMin = number.anchorMax = number.pivot = new Vector2(0.5f, 0.5f);
        number.anchoredPosition = Vector2.zero;
        number.sizeDelta = new Vector2(ScoreWidth - 26f, 40f);

        PivotHost = Child("피벗 게이지", _row);
        float pivotLeft = 8f + TimeWidth + GroupGap;
        float pivotRight = scoreLeft - GroupGap;
        // 발동 시 테두리까지 가운데에서 커지도록 양옆 여백을 같게 둔다.
        PivotHost.anchorMin = PivotHost.anchorMax = Vector2.zero;
        PivotHost.anchoredPosition = new Vector2((pivotLeft + pivotRight) * 0.5f, RowHeight * 0.5f);
        PivotHost.sizeDelta = new Vector2(pivotRight - pivotLeft, 48f);
        _pivotGlow = CreateGlow(PivotHost, 0f);
        FieldHost = Child("방어 전장 영역", hud);
        FieldHost.gameObject.SetActive(hasField);
        RefreshLayout();
    }

    /// <summary><paramref name="plate"/> 뒤에 금빛을 두고 왼쪽으로 나온 시계 너비 <paramref name="overhang"/>도 감싼다.</summary>
    private static Image CreateGlow(RectTransform plate, float overhang)
    {
        RectTransform rect = Child("피벗 금빛", plate);
        rect.SetAsFirstSibling();
        // 9분할 표면의 둥근 끝(반지름 18)을 캡슐 높이에 맞춰 확대하고 가운데만 가로로 늘린다.
        const float inset = 4f;
        const float diameter = 36f;
        float height = plate.rect.height + inset * 2f;
        float width = plate.rect.width + overhang + inset * 2f;
        float scale = height / diameter;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.left * (overhang * 0.5f);
        rect.sizeDelta = new Vector2(width / scale, diameter);
        rect.localScale = Vector3.one * scale;
        Image glow = rect.gameObject.AddComponent<Image>();
        LagoonUI.Surface(glow, new Color32(255, 184, 53, 255));
        glow.raycastTarget = false;
        glow.enabled = false;
        return glow;
    }

    /// <summary>마지막 5초에는 소환 종료 안내에 필요한 만큼만 시계 옆 숫자 영역을 넓힌다.</summary>
    private void LayoutClock()
    {
        float textWidth = _ending ? 138f : 78f;
        float trackLeft = 60f + textWidth;
        Place(_timer.rectTransform, 51f, 7f, textWidth, 40f);
        Place(_track, trackLeft, 14f, TimeWidth - trackLeft - 17f, 26f);
    }

    /// <summary><paramref name="plate"/> 왼쪽에 <paramref name="atlas"/>의 민트 테두리와 크림색 문자판으로 시계를 만든다.</summary>
    private static void CreateClock(RectTransform plate, Texture2D atlas)
    {
        RectTransform rim = Child("시계", plate);
        Place(rim, -8f, -1f, 56f, 56f);
        SetArtwork(rim, atlas, new Rect(0.75f, 0f, 0.25f, 1f / 3f));
        RectTransform dial = ClockPart("문자판", rim, 43f, 43f, new Color32(255, 248, 211, 255));
        Color32 ink = new Color32(8, 72, 89, 255);
        RectTransform minute = ClockPart("분침", dial, 5f, 17f, ink);
        minute.pivot = new Vector2(0.5f, 0.15f);
        RectTransform hour = ClockPart("시침", dial, 6f, 14f, ink);
        hour.pivot = new Vector2(0.5f, 0.15f);
        hour.localRotation = Quaternion.Euler(0f, 0f, -120f);
        ClockPart("중심축", dial, 7f, 7f, ink);
    }

    /// <summary><paramref name="parent"/> 중앙에 <paramref name="name"/> 부품을 <paramref name="width"/> 너비와
    /// <paramref name="height"/> 높이로 만들고 <paramref name="tint"/> 색의 둥근 표면을 입힌다.</summary>
    private static RectTransform ClockPart(string name, RectTransform parent, float width, float height, Color32 tint)
    {
        RectTransform rect = Child(name, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        Image surface = rect.gameObject.AddComponent<Image>();
        LagoonUI.Surface(surface, tint);
        surface.pixelsPerUnitMultiplier *= 32f / Mathf.Min(width, height);
        surface.raycastTarget = false;
        return rect;
    }

    /// <summary><paramref name="name"/>에 <paramref name="atlas"/>의 아래에서 <paramref name="row"/>번째 캡슐을 세 조각으로 배치한다.</summary>
    private RectTransform CreateCapsule(string name, Texture2D atlas, int row)
    {
        RectTransform plate = Child(name, _row);
        // 양 끝의 반원은 높이와 같은 지름을 유지하고 가운데만 늘린다.
        RectTransform left = Child("왼쪽 끝", plate);
        RectTransform middle = Child("가운데", plate);
        RectTransform right = Child("오른쪽 끝", plate);
        left.anchorMin = middle.anchorMin = Vector2.zero;
        right.anchorMax = middle.anchorMax = Vector2.one;
        left.anchorMax = Vector2.up;
        right.anchorMin = Vector2.right;
        left.offsetMin = right.offsetMax = Vector2.zero;
        left.offsetMax = middle.offsetMin = new Vector2(27f, 0f);
        right.offsetMin = middle.offsetMax = new Vector2(-27f, 0f);
        float bottom = row / 3f;
        SetArtwork(left, atlas, new Rect(0f, bottom, 0.125f, 1f / 3f));
        SetArtwork(middle, atlas, new Rect(0.125f, bottom, 0.5f, 1f / 3f));
        SetArtwork(right, atlas, new Rect(0.625f, bottom, 0.125f, 1f / 3f));
        return plate;
    }

    /// <summary><paramref name="rect"/>에 <paramref name="atlas"/>의 <paramref name="uv"/> 영역을 입력을 받지 않도록 표시한다.</summary>
    private static void SetArtwork(RectTransform rect, Texture2D atlas, Rect uv)
    {
        RawImage image = rect.gameObject.AddComponent<RawImage>();
        image.texture = atlas;
        image.uvRect = uv;
        image.raycastTarget = false;
    }

    /// <summary><paramref name="track"/> 안에 어두운 홈과 남은 시간 젤리 막대를 만든다.</summary>
    private static Image CreateGauge(RectTransform track)
    {
        Image background = track.gameObject.AddComponent<Image>();
        LagoonUI.Surface(background, new Color32(4, 37, 53, 255));
        background.raycastTarget = false;
        RectTransform inner = Child("채움", track);
        inner.anchorMin = Vector2.zero;
        inner.anchorMax = Vector2.one;
        inner.offsetMin = new Vector2(3f, 3f);
        inner.offsetMax = new Vector2(-3f, -3f);
        Image fill = inner.gameObject.AddComponent<Image>();
        fill.sprite = AssetManager.Instance.LoadAsset<Sprite>("PivotGaugeFill");
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.raycastTarget = false;
        return fill;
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

    /// <summary><paramref name="parent"/> 아래에 <paramref name="name"/> UI 영역을 만든다.</summary>
    private static RectTransform Child(string name, RectTransform parent)
    {
        GameObject child = new GameObject(name, typeof(RectTransform));
        child.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)child.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    /// <summary>보드의 실제 윗변을 기준으로 경기 정보 줄과 조작 안내 또는 방어 전장을 맞춘다.</summary>
    internal void RefreshLayout()
    {
        Rect safe = Screen.safeArea;
        Vector2 screen = new Vector2(Screen.width, Screen.height);
        if (safe.width <= 0f || safe.height <= 0f)
        {
            safe = new Rect(Vector2.zero, screen);
        }
        float scale = _canvas.scaleFactor;
        if ((_lastSafe == safe && _lastSize == screen && _lastScale == scale) || scale <= 0f)
        {
            return;
        }
        _lastSafe = safe;
        _lastSize = screen;
        _lastScale = scale;
        float left = safe.xMin / scale + 18f;
        float bottom = safe.yMin / scale + 14f;
        float top = safe.yMax / scale;
        float width = Mathf.Max(1f, safe.width / scale - 36f);
        const float borderGap = 19f;
        const float topGap = 10f;
        const float hintHeight = 48f;
        bool separatePreview = !_hasField && _hasOpponent;
        // 구형 대전의 상대 퍼즐은 가로 화면에서 오른쪽, 세로 화면에서 위쪽 공간을 쓴다.
        bool previewOnRight = separatePreview && safe.width > safe.height;
        float boardWidth = previewOnRight ? Mathf.Max(1f, width - BattleReplayPreview.MaxWidth) : width;
        float reservedTop = _hasOpponent ? 0f : hintHeight;
        if (separatePreview && !previewOnRight)
        {
            reservedTop = BattleReplayPreview.MaxHeight;
        }
        float rowScale = Mathf.Min(1f, boardWidth / RowWidth);
        float available = Mathf.Max(1f, top - bottom - reservedTop - borderGap - RowHeight * rowScale - topGap);
        float boardHeight = _hasField ? available * 0.60f : available;
        Rect bounds = new Rect(left * scale, bottom * scale, boardWidth * scale, boardHeight * scale);
        Rect fitted = _board.FitBattleBoard(_camera, bounds);

        // 아이콘과 글자를 같은 비율로 줄이고 피벗이 커질 때도 보드 테두리와 겹치지 않게 한다.
        float rowBottom = fitted.yMax / scale + borderGap;
        float rowLeft = fitted.center.x / scale - RowWidth * rowScale * 0.5f;
        Place(_row, rowLeft, rowBottom, RowWidth, RowHeight);
        _row.localScale = Vector3.one * rowScale;
        float aboveRow = rowBottom + RowHeight * rowScale + topGap;
        Place(FieldHost, safe.xMin / scale, aboveRow, safe.width / scale, Mathf.Max(1f, top - aboveRow));
        Place(_hint.rectTransform, left, aboveRow, boardWidth, hintHeight);
        if (_tutorialBackdrop != null)
        {
            _tutorialBackdrop.Fit(_camera, (aboveRow + hintHeight) * scale, scale);
        }
    }

    /// <summary><paramref name="rect"/>를 화면 왼쪽 아래 기준 <paramref name="x"/>, <paramref name="y"/>에 <paramref name="width"/>와 <paramref name="height"/>로 배치한다.</summary>
    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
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
        _fill.fillAmount = Mathf.Clamp01(ratio);
        if (!_pivotActive)
        {
            _fill.color = TimeColor;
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
            _timeGlow.enabled = _pivotGlow.enabled = _scoreGlow.enabled = pivotActive;
            if (!pivotActive)
            {
                if (!_ending)
                {
                    _timer.canvasRenderer.SetColor(TimerMint);
                }
                _fill.color = TimeColor;
            }
        }
        Color number = ScoreCream;
        if (pivotActive)
        {
            float pulse = _board.PivotPulse;
            Color glow = new Color(1f, 1f, 1f, Mathf.Lerp(0.32f, 0.95f, pulse));
            _timeGlow.color = _pivotGlow.color = _scoreGlow.color = glow;
            _fill.color = PivotGold(pulse);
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
