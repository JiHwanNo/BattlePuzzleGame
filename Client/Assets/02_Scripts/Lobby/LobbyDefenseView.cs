using TMPro;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>로비 전투와 경로를 표시하고 보유 카드 배치와 스테이지 진행 입력을 전달한다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed partial class LobbyDefenseView : MaskableGraphic, IPointerClickHandler, IPointerDownHandler, IPointerMoveHandler, IPointerExitHandler
{
    private const int FieldWidth = 744;
    private const int FieldHeight = FieldWidth * LobbyDefenseBoard.Height / LobbyDefenseBoard.Width;
    private const int WestDirection = 6;
    private static LobbyDefenseBoard _session;
    private TMP_FontAsset _font;
    private Texture2D _archerSheet;
    private readonly Dictionary<LobbyUnit, UnitArt> _artByUnit = new Dictionary<LobbyUnit, UnitArt>();
    private readonly List<UnitArt> _loadedArt = new List<UnitArt>();
    private readonly List<FieldActor> _walkingGhosts = new List<FieldActor>();
    private static readonly string[] _directions = { "S", "SE", "E", "NE", "N", "NW", "W", "SW" };
    private readonly List<RawImage> _unitIcons = new List<RawImage>();
    private readonly List<int> _visibleCells = new List<int>();
    private static readonly Color DeepTeal = new Color32(10, 89, 100, 255);
    private static readonly Color Mint = new Color32(150, 246, 230, 255);
    private static readonly Color Honey = new Color32(255, 220, 85, 255);
    private static readonly Color Cocoa = new Color32(95, 55, 19, 255);
    private static readonly Color Cream = new Color32(255, 251, 222, 255);
    /// <summary>현재 로비에 열린 방어 보드에서 대전 진입 시점의 배치를 복사한다.</summary>
    internal static Puzzle.Core.BattleDefenseSnapshot CaptureBattleDefense()
    {
        if (_session == null)
        {
            return null;
        }
        return _session.CaptureDefense();
    }

    private Button _stageButton;
    private TMP_Text _stageAction;
    private GameObject _play;
    private GameObject _playHint;
    private GameObject _placeIcon;
    private bool _placing;
    internal bool IsPlacing => _placing;
    private Rect _placementBounds;
    private LobbyCardPortrait _previewActor;
    private LobbyMeadowImage _background;
    private Texture2D _terrain;
    public override Texture mainTexture => _terrain != null ? _terrain : base.mainTexture;
    private LobbyCard _selectedCard;
    internal LobbyCard SelectedCard => _selectedCard;
    internal event System.Action PlacementChanged;
    internal event System.Action<int, ServerProgress.Grant[]> ReturnRewardsReceived;
    private RectTransform _backdrop;
    private RectTransform _actorsRoot;
    private TMP_Text _waveTime;
    private TMP_Text _summary;
    private int _selected = -1;
    private int _moving = -1;
    private int _previewLength = -1;
    private int _previewAttackCells = -1;
    private int _previewSpawnCells = -1;
    private bool _awaitingRangeConfirmation;
    internal bool AwaitingSiegeConfirmation { get; private set; }
    private bool _keepSpawnHint;
    private int? _confirmationPointer;
    private float _elapsed;
    private RectTransform _canvasRect;
    private Vector2 _canvasSize;
    private Canvas _world;
    private Transform _mainTab;
    internal LobbyDefenseBoard Board => _session;
    internal Texture2D CardIcons { get; private set; }

    /// <summary>같은 프리팹으로 만든 전장 배우와 카드에 표시할 원본 초상을 보관한다.</summary>
    private sealed class UnitArt
    {
        public GameObject Prefab;
        public RawImage Portrait;
        public readonly List<FieldActor> Actors = new List<FieldActor>();
        public int Used;
    }

    /// <summary>방향별 상태를 재생하는 배우와 유령이 한 칸을 이동할 때의 표시 좌표를 보관한다.</summary>
    private sealed class FieldActor
    {
        public RectTransform Rect;
        public Animator Animator;
        public CanvasGroup Group;
        public int Cell = -1;
        public int State;
        public int ActionSecond = -1;
        public LobbyDefenseBoard.Monster Monster;
        public Vector2 Start;
        public Vector2 End;
    }

    /// <summary>새 플레이 세션의 로비 전투 상태를 초기화한다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetSession()
    {
        _session = null;
    }

    /// <summary>게임 데이터의 스테이지 규칙으로 전장을 <paramref name="camera"/> 앞에 만들고 <paramref name="status"/>의 글꼴과 화면 크기를 사용한다.</summary>
    internal static LobbyDefenseView Create(TMP_Text status, Camera camera)
    {
        if (_session == null)
        {
            LobbyStageRules rules = GameDataManager.Instance == null ? null : GameDataManager.Instance.LobbyStageRules;
            if (rules == null)
            {
                Debug.LogError("[로비] 스테이지 규칙 데이터가 없어 방어전을 시작할 수 없습니다.");
                status.text = LocalizationManager.Text("defense.stage_data_failed");
                return null;
            }
            LobbyDefenseBoard.Progress saved = ServerProgress.Board;
            if (saved == null || !saved.TryRestoreLayout())
            {
                status.text = LocalizationManager.Text("defense.server_cards_failed");
                return null;
            }
            _session = new LobbyDefenseBoard(rules, ServerProgress.Seed, saved);
        }
        GameObject field = new GameObject("DefenseWorld", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(field, status.gameObject.scene);
        Canvas world = field.GetComponent<Canvas>();
        world.renderMode = RenderMode.WorldSpace;
        world.worldCamera = camera;
        world.sortingLayerName = "Ingame";
        field.transform.SetPositionAndRotation(camera.transform.position + camera.transform.forward * 10f, camera.transform.rotation);
        RectTransform viewport = Element("FieldViewport", field.transform, 0, 90, FieldWidth, FieldHeight);
        RectTransform board = Element("DefenseBoard", viewport, FieldWidth * .5f, 0, FieldWidth, FieldHeight);
        board.anchorMin = board.anchorMax = new Vector2(0f, .5f);
        LobbyDefenseView view = board.gameObject.AddComponent<LobbyDefenseView>();
        view._fieldMask = viewport.gameObject.AddComponent<RectMask2D>();
        view._fieldScroll = viewport.gameObject.AddComponent<ScrollRect>();
        view._fieldScroll.viewport = viewport;
        view._fieldScroll.content = board;
        view._fieldScroll.horizontal = true;
        view._fieldScroll.vertical = false;
        view._fieldScroll.inertia = false;
        view._fieldScroll.movementType = ScrollRect.MovementType.Clamped;
        view._fieldScroll.scrollSensitivity = CellWidth;
        view._fieldScroll.onValueChanged.AddListener(view.OnFieldScrolled);
        view._world = world;
        view._mainTab = status.transform.parent;
        view._font = status.font;
        view._playHint = status.gameObject;
        status.color = Cream;
        status.outlineColor = DeepTeal;
        status.outlineWidth = 0.24f;
        view._play = view._mainTab.Find("PlayButton").gameObject;
        view._terrain = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTerrain");
        view._archerSheet = AssetManager.Instance.LoadAsset<Texture2D>("LobbyArcher8Way");
        view.CardIcons = AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardIcons");
        view._canvasRect = (RectTransform)status.canvas.rootCanvas.transform;
        view._backdrop = Element("LobbyBackground", field.transform, 0, 0, 1, 1);
        view._backdrop.SetAsFirstSibling();
        view._background = view._backdrop.gameObject.AddComponent<LobbyMeadowImage>();
        view._background.Bind(AssetManager.Instance.LoadAsset<Texture2D>("LobbyWillowMeadow"), viewport);
        view._background.raycastTarget = false;
        view._raiders = AssetManager.Instance.LoadAsset<Texture2D>("LobbyRaiders");
        Image rim = Panel("FieldFrame", field.transform, 0, 160, FieldWidth + 10, FieldHeight + 10, DeepTeal);
        view._rim = rim;
        rim.transform.SetSiblingIndex(viewport.GetSiblingIndex());
        view.FitTab();
        view._actorsRoot = Element("FieldActors", board, 0, 0, FieldWidth, FieldHeight);
        for (int row = 0; row < view._rows.Length; row++)
        {
            view._rows[row] = Element("ActorRow" + row, view._actorsRoot, 0, 0, 0, 0);
        }
        view._effects = Element("CombatEffects", view._actorsRoot, 0, 0, 0, 0);
        float cellSize = FieldWidth / (float)LobbyDefenseBoard.Width;
        RectTransform preview = Element("PlacementPreview", view._actorsRoot, 0, 0, cellSize, cellSize);
        CanvasGroup ghost = preview.gameObject.AddComponent<CanvasGroup>();
        ghost.blocksRaycasts = false;
        ghost.alpha = 0.70f;
        view._previewActor = preview.gameObject.AddComponent<LobbyCardPortrait>();
        view.BuildControls();
        view.Refresh();
        return view;
    }

    /// <summary>서버에서 정산을 마친 퍼즐과 방치형 보상을 로비에 한 번 표시한다.</summary>
    internal void ShowReturnRewards()
    {
        if (ReturnRewardsReceived != null && ServerProgress.TakeRewards(out int gold, out ServerProgress.Grant[] grants))
        {
            ReturnRewardsReceived(gold, grants);
        }
    }

    /// <summary>상점에서 카드 한 장을 뽑아 골드와 획득 결과를 함께 저장한다.</summary>
    internal LobbyCard DrawCard()
    {
        if (!ServerProgress.CanAct)
        {
            return null;
        }
        _session.SetDrawSeed(ServerProgress.Seed);
        LobbyCard drawn = _session.Draw();
        if (drawn != null)
        {
            ServerProgress.Send("draw");
        }
        return drawn;
    }

    /// <summary>정비 중 <paramref name="card"/>를 회수하면 빈 전장 칸과 보유 상태를 저장하고 표시한다.</summary>
    internal bool RecallCard(LobbyCard card)
    {
        int index = _session.Save.Cards.IndexOf(card);
        if (!ServerProgress.CanAct || !_session.TryRecall(card))
        {
            return false;
        }
        ServerProgress.Send("recall", index);
        Refresh();
        return true;
    }

    /// <summary><paramref name="card"/> 분해에 성공하면 카드 제거와 모래 지급을 한 저장본에 기록한다.</summary>
    internal bool SalvageCard(LobbyCard card)
    {
        int index = _session.Save.Cards.IndexOf(card);
        if (!ServerProgress.CanAct || !_session.TrySalvage(card))
        {
            return false;
        }
        if (_selectedCard == card)
        {
            _selectedCard = null;
        }
        ServerProgress.Send("salvage", index);
        Refresh();
        return true;
    }

    /// <summary><paramref name="first"/>와 <paramref name="second"/>를 합성하면 두 재료의 제거와 결과 카드, 골드 잔액을 함께 저장한다.</summary>
    internal LobbyCard FuseCards(LobbyCard first, LobbyCard second)
    {
        if (!ServerProgress.CanAct)
        {
            return null;
        }
        int a = _session.Save.Cards.IndexOf(first);
        int b = _session.Save.Cards.IndexOf(second);
        _session.SetDrawSeed(ServerProgress.Seed);
        LobbyCard result = _session.TryFuse(first, second);
        if (result == null)
        {
            return null;
        }
        if (_selectedCard == first || _selectedCard == second)
        {
            _selectedCard = null;
        }
        ServerProgress.Send("fuse", a, b);
        Refresh();
        return result;
    }

    /// <summary><paramref name="card"/>의 <paramref name="stat"/> 강화에 성공하면 <paramref name="useAllCardPoint"/> 선택에 따른 지출과 상승값을 함께 저장한다.</summary>
    internal bool UpgradeCard(LobbyCard card, LobbyCard.Stat stat, bool useAllCardPoint)
    {
        int index = _session.Save.Cards.IndexOf(card);
        if (!ServerProgress.CanAct || !_session.TryUpgrade(card, stat, useAllCardPoint))
        {
            return false;
        }
        ServerProgress.Send("upgrade", index, (int)stat, useAllCardPoint);
        Refresh();
        return true;
    }

    /// <summary>쌓인 웨이브로 받을 수 있는 방치형 보상을 수령해 서버에 알린다. 받을 것이 없거나 서버 요청 중이면 false를 반환한다.</summary>
    internal bool ClaimIdleReward()
    {
        if (!ServerProgress.CanAct || _session.IdlePayouts == 0)
        {
            return false;
        }
        // 재화는 서버가 적립해 응답으로 알려 주고, 여기서는 쌓인 웨이브만 같은 규칙으로 줄인다.
        _session.TakeIdlePayouts();
        ServerProgress.Send("claim");
        return true;
    }

    /// <summary><paramref name="visible"/>에 맞게 전장의 그리기와 입력을 바꾸고 전투 시간은 계속 진행한다.</summary>
    internal void ShowField(bool visible)
    {
        if (_world.enabled != visible)
        {
            _world.enabled = visible;
            _actorsRoot.gameObject.SetActive(visible);
            _world.GetComponent<GraphicRaycaster>().enabled = visible;
            if (visible)
            {
                Refresh();
            }
        }
    }

    /// <summary>세로 공간이 짧은 창에서도 전장과 기존 모드 버튼이 함께 들어오도록 탭을 축소한다.</summary>
    private void FitTab()
    {
        Vector2 size = _canvasRect.rect.size;
        if (size == _canvasSize || size.x <= 0 || size.y <= 0)
        {
            return;
        }
        _canvasSize = size;
        float scale = Mathf.Min(1f, Mathf.Min(size.x / 780f, size.y / 1400f));
        _backdrop.sizeDelta = size / scale;
        Texture meadow = _background.texture;
        if (meadow != null)
        {
            float ratio = size.x * meadow.height / (size.y * meadow.width);
            float u = Mathf.Min(1f, ratio);
            float v = Mathf.Min(1f, 1f / ratio);
            _background.uvRect = new Rect((1f - u) / 2f, (1f - v) / 2f, u, v);
        }
        _mainTab.localScale = new Vector3(scale, scale, 1f);
        float worldScale = 2f * _world.worldCamera.orthographicSize / size.y * scale;
        _world.transform.localScale = Vector3.one * worldScale;
    }

    /// <summary>이름 <paramref name="name"/>의 UI를 <paramref name="parent"/> 아래 중심 좌표와 크기에 배치한다.</summary>
    private static RectTransform Element(string name, Transform parent, float x, float y, float width, float height)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    /// <summary><paramref name="name"/> 패널을 <paramref name="parent"/>의 (<paramref name="x"/>, <paramref name="y"/>)에 <paramref name="width"/> × <paramref name="height"/> 크기와 <paramref name="color"/> 색으로 만든다.</summary>
    private static Image Panel(string name, Transform parent, float x, float y, float width, float height, Color color)
    {
        Image image = Element(name, parent, x, y, width, height).gameObject.AddComponent<Image>();
        LagoonUI.Surface(image, color);
        image.raycastTarget = false;
        return image;
    }

    /// <summary>전장 위에 스테이지 진행 상태를 표시하고 배치 도구를 연결한다.</summary>
    private void BuildControls()
    {
        RectTransform header = Element("StageHeader", _world.transform, 0, 410, FieldWidth + 8, 110);
        _stageHeader = header;
        RectTransform stage = Panel("StagePlate", header, -112, 0, 510, 100, DeepTeal).rectTransform;
        _summary = Label(Element("Stage", stage, 0, 17, 460, 44), 30);
        _summary.alignment = TextAlignmentOptions.MidlineLeft;
        _summary.fontStyle = FontStyles.Bold;
        _stageButton = MakeButton(header, LocalizationManager.Text("defense.next_stage"), 260, 206, 66, Honey, Cocoa, StartStage);
        _stageAction = _stageButton.GetComponentInChildren<TMP_Text>();
        _waveTime = Label(Element("WaveTimer", stage, 0, -23, 460, 33), 22);
        _waveTime.alignment = TextAlignmentOptions.MidlineLeft;
        _waveTime.color = Mint;
        BuildPlacementButton();
    }

    /// <summary>플레이 오른쪽에 같은 높이의 정사각형 방패 버튼을 만들어 배치 목록을 연다.</summary>
    private void BuildPlacementButton()
    {
        const float gap = 24f;
        RectTransform play = (RectTransform)_play.transform;
        float size = play.rect.height;
        float offset = (play.rect.width + size) * .5f + gap;
        Vector2 position = play.anchoredPosition + Vector2.right * offset;
        RectTransform icon = Element("PlacementIcon", _mainTab, position.x, position.y, size, size);
        RawImage card = icon.gameObject.AddComponent<RawImage>();
        card.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyPlaceIcon");
        Button toggle = icon.gameObject.AddComponent<Button>();
        toggle.targetGraphic = card;
        toggle.onClick.AddListener(BeginPlacement);
        _placeIcon = icon.gameObject;
    }

    /// <summary>미배치 카드를 직접 고를 수 있도록 하단 목록을 연다.</summary>
    private void BeginPlacement() => SelectCard(null);

    /// <summary>방어 결과에 따라 다음 스테이지 또는 같은 스테이지의 새 전투를 시작한다.</summary>
    private void StartStage()
    {
        if (ServerProgress.CanAct && _session.StartNextAttempt())
        {
            ServerProgress.Send("next");
            CancelPlacement();
        }
    }

    /// <summary>확정 전 카드와 셀 선택을 취소한다.</summary>
    internal void CancelPlacement()
    {
        _placing = false;
        AwaitingSiegeConfirmation = false;
        _selectedCard = null;
        _selected = -1;
        _moving = -1;
        Refresh();
    }

    /// <summary><paramref name="icon"/>에 <paramref name="unit"/>의 남동쪽 캐릭터 초상 또는 마비 트랩 보석을 표시한다.</summary>
    internal void SetPortrait(RawImage icon, LobbyUnit unit)
    {
        icon.texture = null;
        if (unit.Visual == LobbyUnit.VisualStyle.RabbitAtlas)
        {
            icon.texture = _archerSheet;
            icon.uvRect = PoseRegion(1, false);
        }
        else if (unit.Visual == LobbyUnit.VisualStyle.TrapIcon)
        {
            icon.texture = CardIcons;
            icon.uvRect = CardIconRegion(3);
        }
        else if (unit.PrefabPath != null)
        {
            RawImage portrait = GetArt(unit).Portrait;
            if (portrait != null)
            {
                icon.texture = portrait.texture;
                icon.uvRect = portrait.uvRect;
            }
        }
        icon.enabled = icon.texture != null;
    }

    /// <summary><paramref name="unit"/>의 프리팹과 정지 초상을 처음 표시할 때 읽고 이후에 재사용한다.</summary>
    private UnitArt GetArt(LobbyUnit unit)
    {
        if (_artByUnit.TryGetValue(unit, out UnitArt art))
        {
            return art;
        }
        art = new UnitArt();
        art.Prefab = AssetManager.Instance.LoadResource<GameObject>(unit.PrefabPath);
        if (art.Prefab != null)
        {
            if (unit.Visual == LobbyUnit.VisualStyle.TurtleRig)
            {
                Transform portrait = art.Prefab.transform.Find("SE/Weight/Chest/SEArt");
                if (portrait != null)
                {
                    art.Portrait = portrait.GetComponent<RawImage>();
                }
            }
            else
            {
                art.Portrait = art.Prefab.GetComponentInChildren<RawImage>(true);
            }
        }
        _artByUnit.Add(unit, art);
        _loadedArt.Add(art);
        return art;
    }

    /// <summary>은별·금별·돋보기·마비 트랩 보석 순서로 들어 있는 카드 아틀라스에서 <paramref name="index"/> 칸의 영역을 반환한다.</summary>
    internal static Rect CardIconRegion(int index) => new Rect(index * 0.25f, 0f, 0.25f, 1f);

    /// <summary><paramref name="unit"/>을 전장의 색 표식 대신 캐릭터로 그릴 수 있는지 확인한다.</summary>
    private bool HasUnitArt(LobbyUnit unit)
    {
        if (unit == null)
        {
            return false;
        }
        if (unit.Visual == LobbyUnit.VisualStyle.RabbitAtlas)
        {
            return _archerSheet != null;
        }
        return unit.PrefabPath != null && GetArt(unit).Prefab != null;
    }

    /// <summary><paramref name="direction"/> 열의 대기 또는 <paramref name="action"/> 동작 칸을 UV로 반환한다.</summary>
    internal static Rect PoseRegion(int direction, bool action) => new Rect(direction * 0.125f, action ? 0.25f : 0.75f, 0.125f, 0.25f);

    /// <summary><paramref name="parent"/> 아래에 한 변이 <paramref name="size"/>인 비입력 캐릭터 이미지를 만든다.</summary>
    private RawImage MakeIcon(Transform parent, float size)
    {
        RawImage icon = Element("UnitPortrait", parent, 0f, 0f, size, size).gameObject.AddComponent<RawImage>();
        icon.raycastTarget = false;
        return icon;
    }

    /// <summary>전장의 사수·방어 유닛·유령을 표시하고 남은 배우는 다음 표시를 위해 숨긴다.</summary>
    private void RefreshUnitIcons()
    {
        _visibleCells.Clear();
        _walkingGhosts.Clear();
        foreach (UnitArt art in _loadedArt)
        {
            art.Used = 0;
        }
        float size = rectTransform.rect.width / LobbyDefenseBoard.Width;
        for (int cell = 0; cell < LobbyDefenseBoard.Width * LobbyDefenseBoard.Height; cell++)
        {
            LobbyUnit unit = _session.UnitAt(cell);
            if (HasUnitArt(unit))
            {
                ShowUnit(unit, cell, size);
            }
        }
        ShowGhosts(size);
        RefreshCombatActors(size);
        for (int i = _visibleCells.Count; i < _unitIcons.Count; i++)
        {
            _unitIcons[i].enabled = false;
        }
        foreach (UnitArt art in _loadedArt)
        {
            for (int i = art.Used; i < art.Actors.Count; i++)
            {
                FieldActor actor = art.Actors[i];
                actor.Rect.gameObject.SetActive(false);
                actor.Cell = -1;
                actor.Monster = null;
            }
        }
        AnimateUnits();
    }

    /// <summary><paramref name="unit"/>의 <paramref name="cell"/> 교전 방향과 실제 역할을 <paramref name="size"/> 크기의 배우에 반영한다.</summary>
    private void ShowUnit(LobbyUnit unit, int cell, float size)
    {
        if (unit.Visual == LobbyUnit.VisualStyle.RabbitAtlas)
        {
            int used = _visibleCells.Count;
            if (used == _unitIcons.Count)
            {
                _unitIcons.Add(MakeIcon(_actorsRoot, size * 1.18f));
            }
            RawImage icon = _unitIcons[used];
            _visibleCells.Add(cell);
            icon.enabled = true;
            icon.color = cell == _selected ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
            icon.texture = _archerSheet;
            icon.rectTransform.SetParent(_rows[cell / LobbyDefenseBoard.Width], false);
            icon.rectTransform.sizeDelta = Vector2.one * size * (_placing ? 1.18f : 2.05f);
            return;
        }
        LobbyDefenseBoard.UnitContact contact = _session.ContactAt(cell);
        int direction = DirectionIndex(new Vector2(contact.ColumnDelta, -contact.RowDelta));
        string pose = "Idle_";
        int actionSecond = -1;
        if (contact.Second > 0 && contact.Second == _session.Seconds)
        {
            bool normalShot = unit.Role == LobbyDefenseBoard.Piece.Archer && !contact.FinishingBlow;
            pose = normalShot ? "Attack_" : "Special_";
            actionSecond = contact.Second;
        }
        ShowActor(GetArt(unit), size, cell, null, pose, direction, actionSecond);
    }

    /// <summary><paramref name="size"/> 크기의 등불유령을 실제 소환·이동·봉쇄 타격·출구 통과에 맞게 표시한다.</summary>
    private void ShowGhosts(float size)
    {
        foreach (LobbyDefenseBoard.Monster monster in _session.Monsters)
        {
            if (!monster.Ghost || !HasUnitArt(LobbyUnit.Ghost))
            {
                continue;
            }
            int direction = MovementDirection(monster.PreviousCell, monster.FacingCell);
            string pose = "Walk_";
            int actionSecond = -1;
            if (monster.SpawnSecond == _session.Seconds)
            {
                pose = "Special_";
                actionSecond = _session.Seconds;
            }
            else if (monster.StrikeSecond == _session.Seconds)
            {
                pose = "Attack_";
                actionSecond = _session.Seconds;
            }
            FieldActor actor = ShowActor(GetArt(LobbyUnit.Ghost), size, monster.Cell, monster, pose, direction, actionSecond);
            if (monster.Cell != monster.PreviousCell)
            {
                actor.Start = ActorCenter(monster.PreviousCell, size);
                actor.End = ActorCenter(monster.Cell, size);
                _walkingGhosts.Add(actor);
            }
        }
        if (_session.GhostExitSecond == _session.Seconds && HasUnitArt(LobbyUnit.Ghost))
        {
            int direction = MovementDirection(_session.GhostExitFrom, LobbyDefenseBoard.Exit);
            ShowActor(GetArt(LobbyUnit.Ghost), size, LobbyDefenseBoard.Exit, null, "Special_", direction, _session.Seconds);
        }
    }

    /// <summary><paramref name="art"/>의 <paramref name="size"/> 크기 배우를 <paramref name="cell"/>에 두고 <paramref name="monster"/> 또는 유닛이 표시할
    /// <paramref name="pose"/>를 <paramref name="direction"/> 방향으로 재생하며 <paramref name="actionSecond"/>로 연속 타격을 구분한다.</summary>
    private FieldActor ShowActor(UnitArt art, float size, int cell, LobbyDefenseBoard.Monster monster, string pose, int direction, int actionSecond)
    {
        if (art.Used == art.Actors.Count)
        {
            RectTransform rect = (RectTransform)Instantiate(art.Prefab, _actorsRoot, false).transform;
            CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            Animator animator = rect.GetComponent<Animator>();
            animator.keepAnimatorStateOnDisable = true;
            art.Actors.Add(new FieldActor { Rect = rect, Animator = animator, Group = group });
        }
        FieldActor actor = art.Actors[art.Used++];
        actor.Rect.gameObject.SetActive(true);
        actor.Rect.SetParent(_rows[cell / LobbyDefenseBoard.Width], false);
        actor.Rect.localScale = Vector3.one * (size * (_placing ? 1.12f : 1.92f) / actor.Rect.rect.width);
        actor.Rect.anchoredPosition = ActorCenter(cell, size);
        actor.Group.alpha = cell == _selected && monster == null ? 0.35f : 1f;
        int state = PoseState(pose, direction);
        bool changed = actor.Monster != monster || (monster == null && actor.Cell != cell);
        if (changed || actor.State != state || actor.ActionSecond != actionSecond)
        {
            actor.Animator.Play(state, 0, 0f);
            actor.State = state;
            actor.ActionSecond = actionSecond;
        }
        actor.Cell = cell;
        actor.Monster = monster;
        return actor;
    }

    /// <summary>셀 너비 <paramref name="size"/>와 전장의 행 높이로 <paramref name="cell"/>의 중심을 구한다.</summary>
    private Vector2 CellCenter(int cell, float size)
    {
        float x = rectTransform.rect.xMin + (cell % LobbyDefenseBoard.Width + 0.5f) * size;
        float y = rectTransform.rect.yMax - (cell / LobbyDefenseBoard.Width + 0.5f) * rectTransform.rect.height / LobbyDefenseBoard.Height;
        return new Vector2(x, y);
    }

    /// <summary><paramref name="from"/> 칸에서 <paramref name="to"/> 칸을 바라보는 전장 애니메이션 방향을 구한다.</summary>
    private static int MovementDirection(int from, int to)
    {
        int dx = to % LobbyDefenseBoard.Width - from % LobbyDefenseBoard.Width;
        int dy = from / LobbyDefenseBoard.Width - to / LobbyDefenseBoard.Width;
        return DirectionIndex(new Vector2(dx, dy));
    }

    /// <summary>화면상 <paramref name="aim"/>을 여덟 방향으로 바꾸고 첫 교전 전에는 서쪽 입구를 바라본다.</summary>
    internal static int DirectionIndex(Vector2 aim)
    {
        if (aim == Vector2.zero)
        {
            return WestDirection;
        }
        float angle = Mathf.Atan2(aim.x, -aim.y) * Mathf.Rad2Deg;
        return (Mathf.RoundToInt(angle / 45f) + 8) % 8;
    }

    /// <summary><paramref name="pose"/> 동작과 <paramref name="direction"/> 방향에 해당하는 전장 배우의 애니메이션 상태를 구한다.</summary>
    internal static int PoseState(string pose, int direction) => Animator.StringToHash("Base Layer." + pose + _directions[direction]);

    /// <summary>화면에 보이는 유닛만 마지막 교전 방향으로 움직이고 타격 후 같은 방향의 대기로 되돌린다.</summary>
    private void AnimateUnits()
    {
        float progress = Mathf.Clamp01(_elapsed / 0.35f);
        foreach (FieldActor ghost in _walkingGhosts)
        {
            ghost.Rect.anchoredPosition = Vector2.Lerp(ghost.Start, ghost.End, progress);
        }
        for (int i = 0; i < _visibleCells.Count; i++)
        {
            int cell = _visibleCells[i];
            RawImage icon = _unitIcons[i];
            LobbyDefenseBoard.UnitContact contact = _session.ContactAt(cell);
            Vector2 aim = new Vector2(contact.ColumnDelta, -contact.RowDelta).normalized;
            float shotAge = contact.Second > 0 && contact.Second == _session.Seconds ? _elapsed : 1f;
            float breath = 0.04f * Mathf.Sin((_session.Seconds % 2 + _elapsed) * Mathf.PI + cell);
            float size = rectTransform.rect.width / LobbyDefenseBoard.Width;
            AnimateRabbit(icon, ActorCenter(cell, size), aim, size, shotAge, breath, false);
        }
        AnimateCombat();
    }

    /// <summary><paramref name="icon"/>의 토끼 사수를 <paramref name="position"/>에 세우고 <paramref name="aim"/>으로 조준한다.
    /// <paramref name="size"/> 칸 너비, <paramref name="shotAge"/> 발사 경과 초, <paramref name="breath"/> 호흡량과 <paramref name="special"/>로 자세와 반동을 정한다.</summary>
    internal static void AnimateRabbit(RawImage icon, Vector2 position, Vector2 aim, float size, float shotAge, float breath, bool special)
    {
        bool action = shotAge < 0.42f;
        Rect region = PoseRegion(DirectionIndex(aim), action);
        if (action && special)
        {
            region.y = 0f;
        }
        icon.uvRect = region;
        RectTransform rect = icon.rectTransform;
        rect.localScale = new Vector3(1f - breath * 0.5f, 1f + breath, 1f);
        if (action)
        {
            float reach = Mathf.Sin(shotAge / 0.42f * Mathf.PI);
            position += aim * (size * 0.22f * reach);
        }
        rect.anchoredPosition = position;
    }

    /// <summary>인벤토리에서 선택한 <paramref name="card"/>를 메인 전장의 배치 후보로 지정한다.</summary>
    internal void SelectCard(LobbyCard card)
    {
        if (card != null && card.Cell >= 0)
        {
            return;
        }
        AwaitingSiegeConfirmation = false;
        _selectedCard = card;
        _moving = -1;
        _selected = -1;
        _awaitingRangeConfirmation = false;
        _placing = true;
        Refresh();
    }

    /// <summary><paramref name="rect"/>에 <paramref name="size"/> 크기의 상태 문구를 만든다.</summary>
    private TMP_Text Label(RectTransform rect, int size)
    {
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = _font;
        label.fontSize = size;
        label.color = Cream;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    /// <summary><paramref name="parent"/>의 <paramref name="x"/> 위치에 <paramref name="width"/> × <paramref name="height"/> 버튼을 만들고 <paramref name="action"/>을 연결한다.
    /// <paramref name="tint"/> 젤리 면 위에 <paramref name="ink"/> 색으로 <paramref name="caption"/>을 표시한다.</summary>
    private Button MakeButton(Transform parent, string caption, int x, int width, int height, Color tint, Color ink, UnityEngine.Events.UnityAction action)
    {
        RectTransform rect = Element(caption, parent, x, 0, width, height);
        Image background = rect.gameObject.AddComponent<Image>();
        LagoonUI.Surface(background, tint);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.onClick.AddListener(action);
        TMP_Text label = Label(Element("Label", rect, 0, 1, width - 12, height), 25);
        label.color = ink;
        label.fontStyle = FontStyles.Bold;
        label.text = caption;
        return button;
    }

    /// <summary>로비가 활성화된 시간만 정수 초 단위로 모델에 전달한다.</summary>
    private void Update()
    {
        FitTab();
        if (Main.Instance != null && Main.Instance.IsAppInactive)
        {
            return;
        }
        ShowReturnRewards();
        if (!_session.Started || !ServerProgress.CanAct)
        {
            return;
        }
        _elapsed += Time.deltaTime;
        if (_elapsed < 1f)
        {
            if (_world.enabled)
            {
                AnimateUnits();
            }
            return;
        }
        int seconds = 0;
        while (_elapsed >= 1f && seconds < 60)
        {
            _elapsed -= 1f;
            _session.Tick();
            seconds++;
        }
        ServerProgress.Send("tick", seconds);
        if (_world.enabled)
        {
            Refresh();
        }
    }

    /// <summary><paramref name="eventData"/>가 가리키는 전장 셀을 찾고 격자 밖이면 -1을 반환한다.</summary>
    private int PointerCell(PointerEventData eventData)
    {
        if (!_placing || eventData.dragging || !RectTransformUtility.RectangleContainsScreenPoint(_fieldScroll.viewport, eventData.position, _world.worldCamera) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, _world.worldCamera, out Vector2 point))
        {
            return -1;
        }
        Rect area = rectTransform.rect;
        int column = Mathf.FloorToInt((point.x - area.xMin) * LobbyDefenseBoard.Width / area.width);
        int row = Mathf.FloorToInt((area.yMax - point.y) * LobbyDefenseBoard.Height / area.height);
        if (column < 0 || column >= LobbyDefenseBoard.Width || row < 0 || row >= LobbyDefenseBoard.Height)
        {
            return -1;
        }
        return row * LobbyDefenseBoard.Width + column;
    }

    private bool PreviewNeedsRangeConfirmation => _previewAttackCells == 0 && _previewSpawnCells == 0;
    private bool PreviewNeedsSiegeConfirmation => _previewLength != LobbyDefenseBoard.InvalidPlacement && _session.PreviewCutsRoute;

    /// <summary>터치가 시작된 <paramref name="eventData"/> 위치의 후보를 손을 떼기 전에 표시한다.</summary>
    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            OnPointerMove(eventData);
            if (_awaitingRangeConfirmation)
            {
                _confirmationPointer = eventData.pointerId;
            }
        }
    }

    /// <summary>배치 후보가 있으면 <paramref name="eventData"/>가 가리키는 칸의 경로를 미리 표시한다.</summary>
    public void OnPointerMove(PointerEventData eventData)
    {
        if (AwaitingSiegeConfirmation || !_placing || (_selectedCard == null && _moving < 0))
        {
            return;
        }
        PreviewCell(PointerCell(eventData));
    }

    /// <summary>후보가 <paramref name="cell"/>로 바뀌면 이전 칸의 확인을 취소하고 경로와 사거리를 갱신한다.</summary>
    private void PreviewCell(int cell)
    {
        if (cell != _selected)
        {
            _selected = cell;
            _keepSpawnHint = false;
            _awaitingRangeConfirmation = false;
            Refresh();
        }
    }

    /// <summary><paramref name="eventData"/>의 포인터가 전장을 떠나면 탭한 스폰 칸의 안내와 확인 대기 중인 칸을 유지한다.</summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        if (!AwaitingSiegeConfirmation && !_awaitingRangeConfirmation && !_keepSpawnHint)
        {
            PreviewCell(-1);
        }
    }

    /// <summary><paramref name="eventData"/>의 셀에 카드를 놓거나 유닛을 옮기며, 새로 통로를 막는 칸은 확인창에서 확정한다.</summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        int cell = PointerCell(eventData);
        if (AwaitingSiegeConfirmation || cell < 0 || eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }
        LobbyCard card = _session.CardAt(cell);
        if (_selectedCard == null && _session.Finished && card != null)
        {
            _moving = cell;
            _selected = -1;
        }
        else if (_selectedCard != null || _moving >= 0)
        {
            PreviewCell(cell);
            if (LobbyDefenseBoard.IsSpawnCell(cell))
            {
                // 터치 해제 뒤에도 배치 금지 이유를 읽을 수 있도록 선택한 표식을 유지한다.
                _keepSpawnHint = true;
                return;
            }
            if (PreviewNeedsSiegeConfirmation)
            {
                AwaitingSiegeConfirmation = true;
                RefreshPlacementControls();
                return;
            }
            if (PreviewNeedsRangeConfirmation)
            {
                if (!_awaitingRangeConfirmation)
                {
                    _awaitingRangeConfirmation = true;
                    _confirmationPointer = null;
                    RefreshPlacementControls();
                }
                // 경고 전에 이미 누르고 있던 다른 손가락을 떼는 동작은 재확인으로 세지 않는다.
                if (_confirmationPointer != eventData.pointerId)
                {
                    return;
                }
            }
            CommitPlacement(cell);
        }
        Refresh();
    }

    /// <summary><paramref name="confirm"/>이면 확인 중인 칸에 배치하고, 취소하면 카드나 이동할 유닛의 선택을 유지한다.</summary>
    internal void ResolveSiegePlacement(bool confirm)
    {
        if (!AwaitingSiegeConfirmation)
        {
            return;
        }
        AwaitingSiegeConfirmation = false;
        if (confirm)
        {
            CommitPlacement(_selected);
        }
        else
        {
            _selected = -1;
        }
        Refresh();
    }

    /// <summary>현재 카드나 이동할 유닛을 <paramref name="cell"/>에 놓을 수 있는지 모델에서 다시 확인하고 성공한 배치를 저장한다.</summary>
    private void CommitPlacement(int cell)
    {
        if (!ServerProgress.CanAct)
        {
            return;
        }
        int source = _moving >= 0 ? _moving : _session.Save.Cards.IndexOf(_selectedCard);
        bool placed = _moving >= 0 ? _session.MoveUnit(_moving, cell) : _session.PlaceCard(cell, _selectedCard);
        if (placed)
        {
            ServerProgress.Send(_moving >= 0 ? "move" : "place", source, cell);
            _selectedCard = null;
            _moving = -1;
            _selected = -1;
            _awaitingRangeConfirmation = false;
        }
    }

    /// <summary>현재 후보 경로와 보유 카드, 스테이지 상태를 화면에 반영한다.</summary>
    private void Refresh()
    {
        if (_moving >= 0 && (!_session.Finished || !_session.HasUnit(_moving)))
        {
            _moving = -1;
            _selected = -1;
        }
        if (_selected < 0)
        {
            _keepSpawnHint = false;
        }
        _previewLength = LobbyDefenseBoard.InvalidPlacement;
        _previewAttackCells = -1;
        _previewSpawnCells = -1;
        if (_moving >= 0)
        {
            _previewLength = _session.PreviewMove(_moving, _selected);
        }
        else if (_selectedCard != null)
        {
            _previewLength = _session.PreviewCard(_selected, _selectedCard, out _previewAttackCells);
            if (_previewAttackCells >= 0)
            {
                _previewSpawnCells = LobbyDefenseBoard.GetSpawnCoverage(_selected, _selectedCard.Unit.Area);
            }
        }
        if (!PreviewNeedsSiegeConfirmation)
        {
            AwaitingSiegeConfirmation = false;
        }
        if (!PreviewNeedsRangeConfirmation)
        {
            _awaitingRangeConfirmation = false;
        }
        FitBattlefield();
        RefreshStageControls();
        RefreshPlacementControls();
        RefreshUnitIcons();
        SetVerticesDirty();
    }

    /// <summary>웨이브와 남은 시간 또는 종료 사유·최초 보상을 표시하고 결과에 맞는 진행 버튼을 연다.</summary>
    private void RefreshStageControls()
    {
        string timer = LocalizationManager.Text("defense.waiting");
        if (_session.Cleared)
        {
            timer = LocalizationManager.Text("defense.cleared");
            if (_session.Save.AwardedGold > 0)
            {
                timer += "  " + LocalizationManager.Text("defense.first_reward", _session.Save.AwardedGold);
            }
        }
        else if (_session.Finished)
        {
            timer = _session.Save.Result == LobbyDefenseBoard.StageResult.Breached ? LocalizationManager.Text("defense.breached") : LocalizationManager.Text("defense.timeout");
        }
        else if (_session.Started)
        {
            string spawn = _session.SpawnsFinished ? LocalizationManager.Text("defense.hold") : LocalizationManager.Text("defense.next_spawn", _session.NextSpawn);
            int seconds = _session.RemainingTime;
            timer = LocalizationManager.Text("defense.timer", seconds / 60, seconds % 60, spawn);
        }
        _stageButton.gameObject.SetActive(_session.Finished);
        _stageAction.text = _session.Cleared ? LocalizationManager.Text("defense.next_stage") : LocalizationManager.Text("defense.retry");
        _summary.text = LocalizationManager.Text("defense.stage", _session.Stage);
        if (_session.Started)
        {
            _summary.text += "  " + LocalizationManager.Text("defense.wave", _session.Wave, _session.WaveCount);
        }
        _waveTime.text = timer;
    }

    /// <summary>배치 모드의 조작 도구와 선택한 셀의 유닛 미리보기 및 경로를 갱신한다.</summary>
    private void RefreshPlacementControls()
    {
        bool preview = _placing && _selected >= 0 && _previewLength != LobbyDefenseBoard.InvalidPlacement;
        _previewActor.gameObject.SetActive(preview);
        _play.SetActive(!_placing);
        _playHint.SetActive(!_placing);
        _placeIcon.SetActive(!_placing);
        if (preview)
        {
            LobbyCard card = _selectedCard;
            if (_moving >= 0)
            {
                card = _session.CardAt(_moving);
            }
            RectTransform actor = (RectTransform)_previewActor.transform;
            actor.anchoredPosition = CellCenter(_selected, rectTransform.rect.width / LobbyDefenseBoard.Width);
            _previewActor.Bind(card.Unit, this);
        }
        if (PlacementChanged != null)
        {
            PlacementChanged();
        }
    }

    /// <summary>선택한 카드와 후보 칸에 맞는 하단 배치 안내를 반환한다.</summary>
    internal string GetPlacementHint()
    {
        if (_selected >= 0)
        {
            if (_previewLength == LobbyDefenseBoard.InvalidPlacement)
            {
                if (LobbyDefenseBoard.IsSpawnCell(_selected))
                {
                    return LocalizationManager.Text("defense.hint_spawn_zone");
                }
                return LocalizationManager.Text("defense.hint_blocked_cell");
            }
            if (PreviewNeedsSiegeConfirmation)
            {
                return LocalizationManager.Text("defense.hint_siege");
            }
            if (_awaitingRangeConfirmation && PreviewNeedsRangeConfirmation)
            {
                return LocalizationManager.Text("defense.hint_no_reach");
            }
            if (_previewAttackCells >= 0)
            {
                return LocalizationManager.Text("defense.hint_route", _previewLength, _previewAttackCells, _previewSpawnCells, LobbyDefenseBoard.SpawnCellCount);
            }
            return _session.PreviewSiege ? LocalizationManager.Text("defense.hint_siege_wall") : LocalizationManager.Text("defense.hint_route_len", _previewLength);
        }
        if (_moving >= 0)
        {
            return LocalizationManager.Text("defense.hint_move");
        }
        if (_selectedCard == null)
        {
            return _session.Finished ? LocalizationManager.Text("defense.hint_select_any") : LocalizationManager.Text("defense.hint_select_card");
        }
        if (_fieldScroll.viewport.rect.width < FieldWidth - .01f)
        {
            return LocalizationManager.Text("defense.hint_swipe");
        }
        return LocalizationManager.Text("defense.hint_pick_cell");
    }

    /// <summary><paramref name="mesh"/>에 격자, 경로, 유닛과 체력이 표시된 몬스터를 그린다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (_session == null)
        {
            return;
        }
        if (!_placing)
        {
            DrawBattleGround(mesh);
            return;
        }
        LobbyCard previewCard = _moving >= 0 ? _session.CardAt(_moving) : _selectedCard;
        Puzzle.Core.AttackArea area = default;
        if (previewCard != null)
        {
            area = previewCard.Unit.Area;
        }
        for (int cell = 0; cell < LobbyDefenseBoard.Width * LobbyDefenseBoard.Height; cell++)
        {
            Color tint = Color.white;
            if (_selected >= 0 && LobbyDefenseBoard.InArea(area, _selected, cell))
            {
                tint = new Color32(174, 243, 236, 255);
            }
            Tile(mesh, cell, 0.036f, tint, GroundUV(cell, _session.HasUnit(cell)));
        }
        DrawSpawnCells(mesh, area);
        DrawRoute(mesh, false, new Color32(29, 169, 185, 255));
        if (_previewLength >= 0)
        {
            DrawRoute(mesh, true, Honey);
        }
        DrawTraps(mesh);
        Tile(mesh, LobbyDefenseBoard.Exit, 0.12f, new Color32(202, 159, 239, 255));
        if (_selected >= 0)
        {
            bool valid = _previewLength != LobbyDefenseBoard.InvalidPlacement;
            Color border = valid ? Honey : new Color32(255, 111, 103, 255);
            Tile(mesh, _selected, 0.035f, border);
            Tile(mesh, _selected, 0.105f, Color.white, GroundUV(_selected, _session.HasUnit(_selected)));
        }
    }

    /// <summary><paramref name="cell"/> 위치와 <paramref name="occupied"/>에 맞춰 잔디 또는 흙 아틀라스의 네 무늬 중 하나를 고른다.</summary>
    private static Rect GroundUV(int cell, bool occupied)
    {
        int variant = (cell / LobbyDefenseBoard.Width * 7 + cell * 13 + cell / 3) % 4;
        float u = (occupied ? 0.5f : 0f) + (variant % 2) * 0.25f;
        float v = (variant / 2) * 0.5f;
        return new Rect(u + 0.025f, v + 0.05f, 0.20f, 0.40f);
    }

    /// <summary><paramref name="preview"/> 경로를 <paramref name="shade"/> 색으로 <paramref name="mesh"/>에 표시한다.</summary>
    private void DrawRoute(VertexHelper mesh, bool preview, Color32 shade)
    {
        int cell = LobbyDefenseBoard.Entrance;
        while (cell >= 0)
        {
            Tile(mesh, cell, 0.385f, shade, square: true);
            cell = _session.Next(cell, preview);
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="cell"/>에 같은 두께의 여백 <paramref name="inset"/>과 <paramref name="shade"/> 색, <paramref name="uv"/>를 적용한다.
    /// <paramref name="square"/>로 경로 점의 가로세로 비율을 유지한다.</summary>
    private void Tile(VertexHelper mesh, int cell, float inset, Color32 shade, Rect uv = default, bool square = false)
    {
        int column = cell % LobbyDefenseBoard.Width;
        Rect area = rectTransform.rect;
        float width = area.width / LobbyDefenseBoard.Width;
        float height = area.height / LobbyDefenseBoard.Height;
        float side = Mathf.Min(width, height);
        float padding = side * inset;
        float halfWidth = (square ? side : width) * .5f - padding;
        float halfHeight = (square ? side : height) * .5f - padding;
        float centerX = area.xMin + (column + .5f) * width;
        float centerY = area.yMax - (cell / LobbyDefenseBoard.Width + .5f) * height;
        Rect tile = Rect.MinMaxRect(centerX - halfWidth, centerY - halfHeight, centerX + halfWidth, centerY + halfHeight);
        DrawRect(mesh, tile, shade, uv);
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="area"/> 영역을 <paramref name="shade"/> 색과 <paramref name="uv"/> 무늬로 그린다.</summary>
    private static void DrawRect(VertexHelper mesh, Rect area, Color32 shade, Rect uv = default)
    {
        // 아틀라스 왼쪽 아래 흰 견본은 경로·체력 등 단색 표식에 사용한다.
        if (uv.width == 0f)
        {
            uv = new Rect(0.01f, 0.02f, 0f, 0f);
        }
        int index = mesh.currentVertCount;
        mesh.AddVert(new Vector3(area.xMin, area.yMin), shade, new Vector2(uv.xMin, uv.yMin));
        mesh.AddVert(new Vector3(area.xMin, area.yMax), shade, new Vector2(uv.xMin, uv.yMax));
        mesh.AddVert(new Vector3(area.xMax, area.yMax), shade, new Vector2(uv.xMax, uv.yMax));
        mesh.AddVert(new Vector3(area.xMax, area.yMin), shade, new Vector2(uv.xMax, uv.yMin));
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}
