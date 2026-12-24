using TMPro;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>로비 전투와 경로를 표시하고 보유 카드 배치와 스테이지 진행 입력을 전달한다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed partial class LobbyDefenseView : MaskableGraphic, IPointerClickHandler, IPointerDownHandler, IPointerMoveHandler, IPointerExitHandler
{
    private int Columns => _battle == null ? _session.Width : _battle.Defense.Width;
    private int Rows => _battle == null ? _session.Height : _battle.Defense.Height;
    private float FieldWidth => Columns * CellWidth;
    private float FieldHeight => Rows * CellWidth;
    private const int WestDirection = 6;
    private const float GhostAttackDuration = .48f;
    private static LobbyDefenseBoard _session;
    private LobbyMainControls _controls;
    private Texture2D _archerSheet;
    private readonly Dictionary<LobbyUnit, UnitArt> _artByUnit = new Dictionary<LobbyUnit, UnitArt>();
    private readonly List<UnitArt> _loadedArt = new List<UnitArt>();
    private readonly List<FieldActor> _walkingGhosts = new List<FieldActor>();
    private readonly HashSet<int> _shownGhostCells = new HashSet<int>();
    private readonly List<FieldActor> _idlePenguins = new List<FieldActor>();
    private readonly Puzzle.Core.PuzzleRandom _idleRandom = new Puzzle.Core.PuzzleRandom(System.Environment.TickCount);
    private static readonly int _penguinSmile = Animator.StringToHash("Base Layer.Special_SW");
    private static readonly string[] _directions = { "S", "SE", "E", "NE", "N", "NW", "W", "SW" };
    private readonly List<RawImage> _unitIcons = new List<RawImage>();
    private readonly List<int> _occupiedCells = new List<int>();
    private readonly List<LobbyCard> _traps = new List<LobbyCard>();
    private int _groundVersion = -1;
    private bool _groundPlacing;
    private bool _groundCharging;
    private readonly List<int> _visibleCells = new List<int>();
    private static readonly Color DeepTeal = new Color32(10, 89, 100, 255);
    private static readonly Color Honey = new Color32(255, 220, 85, 255);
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

    [SerializeField] private CanvasGroup _fieldVisibility;
    private GameObject _playHint;
    private bool _placing;
    internal bool IsPlacing => _placing;
    private Rect _placementBounds;
    [SerializeField] private LobbyCardPortrait _previewActor;
    [SerializeField] private LobbyMeadowImage _background;
    private LobbyFieldSkin _skin;
    public override Texture mainTexture => _skin != null ? _skin.Terrain : base.mainTexture;
    internal bool CanChangeSkin => _skin != null && _battle == null && _controls != null &&
        (Main.Instance == null || !Main.Instance.IsMovingScene);
    private LobbyCard _selectedCard;
    internal LobbyCard SelectedCard => _selectedCard;
    internal event System.Action PlacementChanged;
    internal event System.Action CombatChanged;
    internal event System.Action<ServerProgress.Grant[]> ReturnRewardsReceived;
    [SerializeField] private RectTransform _actorsRoot;
    private int _selected = -1;
    private int _moving = -1;
    private int _previewLength = -1;
    private int _previewAttackCells = -1;
    private int _previewSpawnCells = -1;
    private int[] _visits;
    private int _previewShots;
    private bool _awaitingRangeConfirmation;
    internal bool AwaitingSiegeConfirmation { get; private set; }
    private bool _keepZoneHint;
    private int? _confirmationPointer;
    private float _elapsed;
    private RectTransform _canvasRect;
    private Vector2 _canvasSize;
    [SerializeField] private Canvas _world;
    [SerializeField] private GraphicRaycaster _raycaster;
    [SerializeField] private RawImage _iconPrefab;
    [SerializeField] private LobbyRaiderView _raiderPrefab;
    [SerializeField] private RechargeView _rechargePrefab;
    [SerializeField] private Image _groundPrefab;
    [SerializeField] private Image _sealPrefab;
    private Transform _mainTab;
    internal LobbyDefenseBoard Board => _session;
    internal Texture2D CardIcons { get; private set; }

    /// <summary>같은 프리팹으로 만든 전장 배우와 카드에 표시할 원본 초상을 보관한다.</summary>
    private sealed class UnitArt
    {
        public LobbyUnitRig Prefab;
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
        public int WalkAfterAttack;
        public double JumpAt;
        public bool Jumping;
        public LobbyDefenseBoard.Monster Monster;
        public Vector2 Start;
        public Vector2 End;
    }

    /// <summary>로비와 배틀이 공유하는 전장 원화를 <paramref name="art"/>에 한 번에 등록한다.</summary>
    internal static void PreloadField(AssetManager.PreloadBatch art)
    {
        LobbyFieldSkin.Preload(art);
        art.Add<Texture2D>("LobbyArcher8Way", "LobbyCardIcons", "LobbyRaiders");
    }

    /// <summary>전장 원화와 캐릭터 시트를 공용 프리팹에 연결한다.</summary>
    private void BindFieldArt()
    {
        ApplyFieldSkin(LobbyFieldSkin.Current);
        _archerSheet = AssetManager.Instance.LoadAsset<Texture2D>("LobbyArcher8Way");
        CardIcons = AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardIcons");
        PrepareRows();
        _raiders = AssetManager.Instance.LoadAsset<Texture2D>("LobbyRaiders");
        BindRim();
    }

    /// <summary>준비된 <paramref name="skin"/>을 배경과 배치 격자, 숨겨진 지면까지 함께 반영한다. 선택과 카메라는 유지한다.</summary>
    internal void ApplyFieldSkin(LobbyFieldSkin skin)
    {
        _skin = skin;
        _background.SetSkin(skin);
        foreach (Image tile in _soil)
        {
            tile.sprite = skin.Ground;
        }
        SetMaterialDirty();
        SetVerticesDirty();
    }

    /// <summary>새 플레이 세션의 로비 전투 상태를 초기화한다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetSession()
    {
        _session = null;
    }

    /// <summary>게임 데이터의 스테이지 규칙으로 전장을 <paramref name="camera"/> 앞에 배치하고 <paramref name="status"/>의 화면 크기와 <paramref name="controls"/>의 조작부를 연결한다.</summary>
    internal bool Initialize(TMP_Text status, Camera camera, LobbyMainControls controls)
    {
        if (_session == null)
        {
            LobbyStageRules rules = GameDataManager.Instance == null ? null : GameDataManager.Instance.LobbyStageRules;
            if (rules == null)
            {
                Debug.LogError("[로비] 스테이지 규칙 데이터가 없어 방어전을 시작할 수 없습니다.");
                status.text = LocalizationManager.Text("defense.stage_data_failed");
                return false;
            }
            LobbyDefenseBoard.Progress saved = ServerProgress.Board;
            if (saved == null || !saved.TryRestoreLayout(rules))
            {
                status.text = LocalizationManager.Text("defense.server_cards_failed");
                return false;
            }
            _session = new LobbyDefenseBoard(rules, ServerProgress.Seed, saved);
        }
        _world.worldCamera = camera;
        _world.transform.SetPositionAndRotation(camera.transform.position + camera.transform.forward * 10f, camera.transform.rotation);
        _mainTab = status.transform.parent;
        _controls = controls;
        _playHint = status.gameObject;
        status.color = Cream;
        status.outlineColor = DeepTeal;
        status.outlineWidth = 0.24f;

        _canvasRect = (RectTransform)status.canvas.rootCanvas.transform;
        BindFieldArt();
        FitTab();
        _stageHeader = controls.Header;
        controls.Bind(_world.transform, this);
        Refresh();
        _world.gameObject.SetActive(true);
        return true;
    }

    /// <summary>서버에서 정산을 마친 방치형 보상을 로비에 한 번 표시한다.</summary>
    internal void ShowReturnRewards()
    {
        if (ReturnRewardsReceived != null && ServerProgress.TakeRewards(out ServerProgress.Grant[] grants))
        {
            ReturnRewardsReceived(grants);
        }
    }

    /// <summary>서버에서 직접 선택 또는 생략을 확정한 뒤 새로 받은 카드만 현재 세션에 더한다.</summary>
    internal static void ReceivePackCards(LobbyCard[] cards, int first)
    {
        _session.ReceivePackCards(cards, first);
    }

    /// <summary>서버가 승인한 <paramref name="index"/>번째 카드의 <paramref name="health"/> 체력을 반영한다.</summary>
    internal static void ConfirmHealing(int index, int health)
    {
        LobbyCard card = _session.Save.Cards[index];
        card.RemainingHealth = health;
        _session.NotifyHealthChanged();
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

    /// <summary><paramref name="card"/> 분해 시 <paramref name="confirmed"/>로 배치 경고를 확인하고 카드 제거와 모래 지급을 함께 기록한다.</summary>
    internal bool SalvageCard(LobbyCard card, bool confirmed)
    {
        int index = _session.Save.Cards.IndexOf(card);
        if (!ServerProgress.CanAct || !_session.TrySalvage(card, confirmed))
        {
            return false;
        }
        if (_selectedCard == card)
        {
            _selectedCard = null;
        }
        ServerProgress.Send("salvage", index, option: confirmed);
        Refresh();
        return true;
    }

    /// <summary><paramref name="first"/>와 <paramref name="second"/>의 배치 경고 확인 여부 <paramref name="confirmed"/>를 전달해 합성한다.</summary>
    internal LobbyCard FuseCards(LobbyCard first, LobbyCard second, bool confirmed)
    {
        if (!ServerProgress.CanAct)
        {
            return null;
        }
        int a = _session.Save.Cards.IndexOf(first);
        int b = _session.Save.Cards.IndexOf(second);
        _session.SetDrawSeed(ServerProgress.Seed);
        LobbyCard result = _session.TryFuse(first, second, confirmed);
        if (result == null)
        {
            return null;
        }
        if (_selectedCard == first || _selectedCard == second)
        {
            _selectedCard = null;
        }
        ServerProgress.Send("fuse", a, b, confirmed);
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

    /// <summary>서버에 방치형 보상 수령을 요청한다. 받을 것이 없거나 서버 요청 중이면 false를 반환한다.</summary>
    internal bool ClaimIdleReward()
    {
        if (!ServerProgress.CanAct || ServerProgress.IdlePreview == null || ServerProgress.IdlePreview.Length == 0)
        {
            return false;
        }
        ServerProgress.Send("claim");
        return true;
    }

    /// <summary><paramref name="visible"/>에 맞게 전장의 그리기와 입력을 바꾸고 전투 시간은 계속 진행한다.</summary>
    internal void ShowField(bool visible)
    {
        if (_stageHeader.gameObject.activeSelf != visible)
        {
            // 카드 탭 위에도 숲 배경은 남기고 전장과 조작만 숨긴다.
            _fieldVisibility.alpha = visible ? 1f : 0f;
            _stageHeader.gameObject.SetActive(visible);
            _rim.gameObject.SetActive(visible);
            _actorsRoot.gameObject.SetActive(visible);
            _raycaster.enabled = visible;
            if (!visible)
            {
                ClearTouches();
            }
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
        float scale = LobbyMainControls.FieldScale(size);
        _background.rectTransform.sizeDelta = size / scale;
        _mainTab.localScale = new Vector3(scale, scale, 1f);
        float worldScale = 2f * _world.worldCamera.orthographicSize / size.y * scale;
        _world.transform.localScale = Vector3.one * worldScale;
        AlignPlacementButton();
    }

    /// <summary>배치 방패를 현재 화면의 오른쪽 가장자리에 붙인다.</summary>
    private void AlignPlacementButton()
    {
        RectTransform dock = (RectTransform)_controls.Placement.transform;
        float right = _canvasSize.x / (2f * _mainTab.localScale.x);
        dock.anchoredPosition = new Vector2(right - dock.rect.width * .5f, dock.anchoredPosition.y);
    }

    /// <summary>미배치 카드를 직접 고를 수 있도록 하단 목록을 연다.</summary>
    internal void BeginPlacement() => SelectCard(null);

    /// <summary>방어 결과에 따라 다음 스테이지 또는 같은 스테이지의 새 전투를 시작한다.</summary>
    internal void StartStage()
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
        ClearTouches();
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
        icon.color = Color.white;
        if (unit.Visual == LobbyUnit.VisualStyle.RabbitAtlas)
        {
            icon.texture = _archerSheet;
            icon.uvRect = PoseRegion(1, false);
        }
        else if (unit.Visual == LobbyUnit.VisualStyle.TrapIcon)
        {
            icon.texture = CardIcons;
            icon.uvRect = CardIconRegion(3);
            icon.color = TrapTint(unit.Effect);
        }
        else if (unit.PrefabPath != null)
        {
            LobbyFrames catalog = AssetManager.Instance.LoadResource<LobbyFrames>("Texture/UI/Lobby/Catalog");
            if (catalog != null && catalog.Bind(icon, unit.PrefabPath))
            {
                icon.enabled = true;
                return;
            }
            // 카탈로그에 새로 추가한 유닛은 정지 프레임을 등록하기 전에도 표시한다.
            RawImage portrait = GetArt(unit).Prefab?.Portrait;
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
        art = new UnitArt { Prefab = LobbyUnitRig.Load(unit.PrefabPath) };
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
    internal RawImage MakeIcon(Transform parent, float size)
    {
        RawImage icon = Instantiate(_iconPrefab, parent);
        icon.rectTransform.sizeDelta = Vector2.one * size;
        return icon;
    }

    /// <summary>전장의 사수·방어 유닛·유령을 표시하고 남은 배우는 다음 표시를 위해 숨긴다.</summary>
    private void RefreshUnitIcons()
    {
        _visibleCells.Clear();
        _walkingGhosts.Clear();
        _idlePenguins.Clear();
        foreach (UnitArt art in _loadedArt)
        {
            art.Used = 0;
        }
        float size = rectTransform.rect.width / Columns;
        int count = _battle == null ? _occupiedCells.Count : Columns * Rows;
        for (int index = 0; index < count; index++)
        {
            int cell = _battle == null ? _occupiedCells[index] : index;
            LobbyUnit unit = _battle == null ? _session.UnitAt(cell) : _battleUnits[cell];
            if (HasUnitArt(unit))
            {
                ShowUnit(unit, cell, size);
            }
        }
        if (_battle == null)
        {
            ShowGhosts(size);
            RefreshCombatActors(size);
        }
        else if (_battle.Ghosts.Count > 0 && HasUnitArt(LobbyUnit.Ghost))
        {
            ShowBattleGhosts(size);
        }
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
            icon.rectTransform.SetParent(_rows[cell / Columns], false);
            icon.rectTransform.sizeDelta = Vector2.one * size * (_placing ? 1.18f : 2.05f);
            return;
        }
        AttackPose contact = GetAttackPose(cell);
        bool penguin = unit.Trait == Puzzle.Core.UnitTrait.Bubble;
        int direction = DirectionIndex(contact.Aim);
        string pose = "Idle_";
        if (contact.Age < 1f)
        {
            bool rangedFinish = unit.Role == LobbyDefenseBoard.Piece.Archer && contact.FinishingBlow;
            if (penguin)
            {
                pose = contact.Defending ? "Idle_" : "Attack_";
            }
            else
            {
                pose = contact.Defending || rangedFinish ? "Special_" : "Attack_";
            }
        }
        // 전장을 가린 동안 같은 방향으로 다시 쏜 펭귄도 마지막 사격을 기준으로 점프를 다시 예약한다.
        int actionSecond = penguin || contact.Age < 1f ? contact.Id : -1;
        FieldActor actor = ShowActor(GetArt(unit), size, cell, null, pose, direction, actionSecond);
        if (penguin && !_placing && contact.Age >= 1f)
        {
            actor.Start = actor.Rect.anchoredPosition;
            _idlePenguins.Add(actor);
        }
    }

    /// <summary>전장 칸 크기 <paramref name="size"/>로 배틀 유령의 소환·이동·공격을 논리 틱에 맞춰 표시한다.</summary>
    private void ShowBattleGhosts(float size)
    {
        UnitArt art = GetArt(LobbyUnit.Ghost);
        _shownGhostCells.Clear();
        Vector2 hover = new Vector2(-.25f, .44f) * size;
        foreach (Puzzle.Core.BattleSummonField.Ghost ghost in _battle.Ghosts)
        {
            // 같은 칸에 합류한 유령은 선두만 정찰병 뒤에 띄운다. 각 유령의 타격은 모델에서 별도로 처리한다.
            if (!_shownGhostCells.Add(ghost.Cell))
            {
                continue;
            }
            // 소환 시에도 이전 칸과 현재 칸이 같다. 봉쇄 대상을 실제로 때린 걸음만 공격으로 표시한다.
            bool strike = ghost.ActionFrame > ghost.SpawnFrame && ghost.PreviousCell == ghost.Cell && ghost.FacingCell >= 0;
            int direction = MovementDirection(ghost.PreviousCell, ghost.FacingCell < 0 ? ghost.Cell + 1 : ghost.FacingCell);
            FieldActor actor = ShowActor(art, size, ghost.Cell, null, strike ? "Attack_" : "Walk_", direction,
                (int)ghost.ActionFrame, returnToWalk: strike);
            actor.Rect.SetAsFirstSibling();
            actor.Start = ActorCenter(ghost.PreviousCell, size) + hover;
            actor.End = ActorCenter(ghost.Cell, size) + hover;
            _walkingGhosts.Add(actor);
        }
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
            bool strike = monster.StrikeSecond == _session.Seconds;
            FieldActor actor = ShowActor(GetArt(LobbyUnit.Ghost), size, monster.Cell, monster,
                strike ? "Attack_" : "Walk_", direction, strike ? monster.StrikeSecond : -1, returnToWalk: strike);
            actor.Start = ActorCenter(monster.PreviousCell, size);
            actor.End = ActorCenter(monster.Cell, size);
            _walkingGhosts.Add(actor);
        }
        if (_session.GhostExitSecond == _session.Seconds && HasUnitArt(LobbyUnit.Ghost))
        {
            int arrival = _session.GhostExitFrom + 1;
            int direction = MovementDirection(_session.GhostExitFrom, arrival);
            FieldActor actor = ShowActor(GetArt(LobbyUnit.Ghost), size, arrival, null, "Walk_", direction, _session.Seconds);
            actor.Start = ActorCenter(_session.GhostExitFrom, size);
            actor.End = ActorCenter(arrival, size);
            _walkingGhosts.Add(actor);
        }
    }

    /// <summary><paramref name="art"/>의 <paramref name="size"/> 크기 배우를 <paramref name="cell"/>에 두고 <paramref name="monster"/> 또는 유닛이 표시할
    /// <paramref name="pose"/>를 <paramref name="direction"/> 방향으로 재생한다. <paramref name="actionSecond"/>는 타격 시점, <paramref name="returnToWalk"/>는 공격 후 걷기 여부다.</summary>
    private FieldActor ShowActor(UnitArt art, float size, int cell, LobbyDefenseBoard.Monster monster, string pose, int direction,
        int actionSecond, bool returnToWalk = false)
    {
        if (art.Used == art.Actors.Count)
        {
            LobbyUnitRig rig = Instantiate(art.Prefab, _actorsRoot, false);
            rig.Animator.keepAnimatorStateOnDisable = true;
            art.Actors.Add(new FieldActor { Rect = (RectTransform)rig.transform, Animator = rig.Animator, Group = rig.Group });
        }
        FieldActor actor = art.Actors[art.Used++];
        actor.Rect.gameObject.SetActive(true);
        actor.Rect.SetParent(_rows[cell / Columns], false);
        actor.Rect.localScale = Vector3.one * (size * (_placing ? 1.12f : 1.92f) / actor.Rect.rect.width);
        actor.Rect.anchoredPosition = ActorCenter(cell, size, defender: monster == null && (_battle != null || _session.HasUnit(cell)));
        actor.Group.alpha = cell == _selected && monster == null ? 0.35f : 1f;
        int state = PoseState(pose, direction);
        bool changed = actor.Monster != monster || (monster == null && actor.Cell != cell);
        if (changed || actor.State != state || actor.ActionSecond != actionSecond || (_placing && actor.JumpAt > 0))
        {
            actor.JumpAt = 0;
            actor.Jumping = false;
            actor.WalkAfterAttack = returnToWalk ? PoseState("Walk_", direction) : 0;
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
        float x = rectTransform.rect.xMin + (cell % Columns + 0.5f) * size;
        float y = rectTransform.rect.yMax - (cell / Columns + 0.5f) * rectTransform.rect.height / Rows;
        return new Vector2(x, y);
    }

    /// <summary><paramref name="from"/> 칸에서 <paramref name="to"/> 칸을 바라보는 전장 애니메이션 방향을 구한다.</summary>
    private int MovementDirection(int from, int to)
    {
        int dx = to % Columns - from % Columns;
        int dy = from / Columns - to / Columns;
        return LobbyRaiderView.WalkingDirection(DirectionIndex(new Vector2(dx, dy)));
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

    /// <summary>전투 난수와 별개로 대기 중인 방울펭귄마다 점프 시각을 정하고 착지하면 기존 방향을 복원한다.</summary>
    private void AnimateIdlePenguins()
    {
        double now = _battle == null ? _session.Seconds + (double)_elapsed : BattleTime;
        foreach (FieldActor penguin in _idlePenguins)
        {
            if (penguin.JumpAt == 0)
            {
                penguin.JumpAt = now + 8 + 6 * _idleRandom.NextDouble();
            }
            if (now < penguin.JumpAt)
            {
                continue;
            }
            if (!penguin.Jumping)
            {
                // 보드가 갱신돼도 대기 방향은 보존하고 웃는 동안에만 얼굴을 앞으로 돌린다.
                penguin.Animator.Play(_penguinSmile, 0, 0f);
                penguin.Jumping = true;
                penguin.JumpAt = now;
            }
            float age = (float)(now - penguin.JumpAt);
            if (age >= LobbyUnitRig.PenguinJumpDuration)
            {
                penguin.Animator.Play(penguin.State, 0, 0f);
                penguin.Jumping = false;
                penguin.JumpAt = 0;
            }
            float height = penguin.Rect.localScale.y * LobbyUnitRig.PenguinJumpHeight(age);
            penguin.Rect.anchoredPosition = penguin.Start + Vector2.up * height;
        }
    }

    /// <summary>화면에 보이는 유닛만 마지막 교전 방향으로 움직이고 타격 후 같은 방향의 대기로 되돌린다.</summary>
    private void AnimateUnits()
    {
        if (_idlePenguins.Count > 0)
        {
            AnimateIdlePenguins();
        }
        float progress = Mathf.Clamp01(_elapsed / 0.35f);
        foreach (FieldActor ghost in _walkingGhosts)
        {
            float age = _elapsed;
            if (_battle != null)
            {
                float ticks = _battle.CurrentFrame - (ulong)ghost.ActionSecond;
                age = ticks / Puzzle.Core.GameSpec.LogicFramesPerSecond;
                progress = Mathf.Clamp01(ticks / (.85f * _battle.StepFrames));
            }
            if (ghost.WalkAfterAttack != 0 && age >= GhostAttackDuration)
            {
                // 같은 타격의 보드 갱신으로 공격이 다시 시작되지 않도록 요청 상태는 그대로 둔다.
                ghost.Animator.Play(ghost.WalkAfterAttack, 0, 0f);
                ghost.WalkAfterAttack = 0;
            }
            ghost.Rect.anchoredPosition = Vector2.Lerp(ghost.Start, ghost.End, progress);
        }
        for (int i = 0; i < _visibleCells.Count; i++)
        {
            int cell = _visibleCells[i];
            RawImage icon = _unitIcons[i];
            AttackPose contact = GetAttackPose(cell);
            float time = _battle == null ? _session.Seconds % 2 + _elapsed : BattleTime;
            float breath = 0.04f * Mathf.Sin(time * Mathf.PI + cell);
            float size = rectTransform.rect.width / Columns;
            AnimateRabbit(icon, ActorCenter(cell, size, defender: true), contact.Aim.normalized, size, contact.Age, breath);
        }
        if (_battle == null)
        {
            AnimateCombat();
        }
    }

    /// <summary><paramref name="icon"/>의 토끼 사수를 <paramref name="position"/>에 세우고 <paramref name="aim"/>으로 조준한다.
    /// <paramref name="size"/> 칸 너비, <paramref name="shotAge"/> 발사 경과 초, <paramref name="breath"/> 호흡량으로 자세와 반동을 정한다.</summary>
    internal static void AnimateRabbit(RawImage icon, Vector2 position, Vector2 aim, float size, float shotAge, float breath)
    {
        bool action = shotAge < 0.42f;
        icon.uvRect = PoseRegion(DirectionIndex(aim), action);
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
        if (card != null && (card.Cell >= 0 || card.NeedsTreatment))
        {
            return;
        }
        AwaitingSiegeConfirmation = false;
        _selectedCard = card;
        _moving = -1;
        _selected = -1;
        _awaitingRangeConfirmation = false;
        if (!_placing)
        {
            _placementCamera = default;
            ClearTouches();
        }
        _placing = true;
        Refresh();
    }

    /// <summary>로비가 활성화된 시간만 정수 초 단위로 모델에 전달한다.</summary>
    private void Update()
    {
        FitTab();
        if (Main.Instance != null && Main.Instance.IsSimulationPaused)
        {
            return;
        }
        _controls.RefreshLeagueTime();
        if (!_session.Started || (!ServerProgress.CanAct && !ServerProgress.CheckingSession))
        {
            return;
        }
        _elapsed += Time.deltaTime;
        if (_elapsed < 1f || ServerProgress.CheckingSession)
        {
            if (_stageHeader.gameObject.activeSelf)
            {
                AnimateUnits();
            }
            return;
        }
        // 계정 확인을 기다린 시간도 이월하되, 응답으로 예측 잔액이 덮이지 않도록 승인 뒤 진행한다.
        int remaining = ServerProgress.RemainingDefenseSeconds;
        bool finished = _session.Finished;
        int roster = _session.RosterVersion;
        int deployed = _session.DeployedVersion;
        int health = _session.HealthVersion;
        int gold = _session.Gold;
        while (_elapsed >= 1f && remaining > 0)
        {
            _elapsed -= 1f;
            _session.Tick();
            remaining--;
        }
        if (_session.Gold != gold || _session.HealthVersion != health || _session.RosterVersion != roster || finished != _session.Finished)
        {
            CombatChanged?.Invoke();
        }
        // 평소에는 다음 행동이나 접속 확인에 경과 초를 함께 보낸다. 도전 종료와 카드 파괴는 즉시 확정한다.
        if (remaining == 0 || finished != _session.Finished || deployed != _session.DeployedVersion)
        {
            ServerProgress.Send("heartbeat");
        }
        if (_stageHeader.gameObject.activeSelf)
        {
            Refresh();
        }
    }

    /// <summary><paramref name="eventData"/>가 가리키는 전장 셀을 찾고 격자 밖이면 -1을 반환한다.</summary>
    private int PointerCell(PointerEventData eventData)
    {
        if (!_placing || _gesture || eventData.dragging || !RectTransformUtility.RectangleContainsScreenPoint(_viewport, eventData.position, _world.worldCamera) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, _world.worldCamera, out Vector2 point))
        {
            return -1;
        }
        Rect area = rectTransform.rect;
        int column = Mathf.FloorToInt((point.x - area.xMin) * Columns / area.width);
        int row = Mathf.FloorToInt((area.yMax - point.y) * Rows / area.height);
        if (column < 0 || column >= Columns || row < 0 || row >= Rows)
        {
            return -1;
        }
        return row * Columns + column;
    }

    private bool PreviewNeedsRangeConfirmation => _previewAttackCells == 0 && _previewSpawnCells == 0;
    private bool PreviewNeedsSiegeConfirmation => _previewLength != LobbyDefenseBoard.InvalidPlacement && _session.PreviewCutsRoute;

    /// <summary>터치가 시작된 <paramref name="eventData"/> 위치의 후보를 손을 떼기 전에 표시한다.</summary>
    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && TrackTouch(eventData))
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
        if (_gesture || AwaitingSiegeConfirmation || !_placing || (_selectedCard == null && _moving < 0))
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
            _keepZoneHint = false;
            _awaitingRangeConfirmation = false;
            Refresh();
        }
    }

    /// <summary><paramref name="eventData"/>의 포인터가 전장을 떠나면 탭한 스폰 칸의 안내와 확인 대기 중인 칸을 유지한다.</summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        if (!AwaitingSiegeConfirmation && !_awaitingRangeConfirmation && !_keepZoneHint)
        {
            PreviewCell(-1);
        }
    }

    /// <summary><paramref name="eventData"/>의 셀에 카드를 놓거나 유닛을 옮기며, 새로 통로를 막는 칸은 확인창에서 확정한다.</summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (_tapPointer != eventData.pointerId)
        {
            return;
        }
        _tapPointer = null;
        int cell = PointerCell(eventData);
        if (_gesture || AwaitingSiegeConfirmation || cell < 0 || eventData.button != PointerEventData.InputButton.Left)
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
            if (_session.IsSpawnCell(cell) || _session.IsExitCell(cell))
            {
                // 터치 해제 뒤에도 배치 금지 이유를 읽을 수 있도록 선택한 표식을 유지한다.
                _keepZoneHint = true;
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
        if (!AwaitingSiegeConfirmation || (confirm && !ServerProgress.CanAct))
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
            _keepZoneHint = false;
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
                _previewSpawnCells = _session.GetSpawnCoverage(_selected, _selectedCard.Unit.Area);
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
        if (_placing)
        {
            if (_visits == null || _visits.Length != Columns * Rows)
            {
                _visits = new int[Columns * Rows];
            }
            bool preview = _previewLength != LobbyDefenseBoard.InvalidPlacement;
            LobbyCard candidate = _moving >= 0 ? _session.CardAt(_moving) : _selectedCard;
            _previewShots = _session.TraceApproaches(preview, _visits, _selected, preview ? candidate : null);
        }
        FitBattlefield();
        _controls.RefreshStageControls(_session);
        RefreshPlacementControls();
        bool layoutChanged = _groundVersion != _session.RosterVersion || _groundPlacing != _placing;
        if (layoutChanged)
        {
            _groundVersion = _session.RosterVersion;
            _groundPlacing = _placing;
            _occupiedCells.Clear();
            _traps.Clear();
            for (int cell = 0; cell < Columns * Rows; cell++)
            {
                if (_session.HasUnit(cell))
                {
                    _occupiedCells.Add(cell);
                    if (_session.PieceAt(cell) == LobbyDefenseBoard.Piece.Trap)
                    {
                        _traps.Add(_session.CardAt(cell));
                    }
                }
            }
        }
        bool charging = false;
        foreach (LobbyCard trap in _traps)
        {
            if (trap.ReadyAt > _session.Seconds)
            {
                charging = true;
                break;
            }
        }
        if (layoutChanged || charging || _groundCharging)
        {
            RefreshGround();
            _groundCharging = charging;
        }
        RefreshUnitIcons();
        if (layoutChanged || _placing)
        {
            SetVerticesDirty();
        }
    }

    /// <summary>배치 모드의 조작 도구와 선택한 셀의 유닛 미리보기 및 경로를 갱신한다.</summary>
    private void RefreshPlacementControls()
    {
        bool preview = _placing && _selected >= 0 && _previewLength != LobbyDefenseBoard.InvalidPlacement;
        _previewActor.gameObject.SetActive(preview);
        _controls.Join.SetActive(!_placing);
        _playHint.SetActive(!_placing);
        _controls.Placement.gameObject.SetActive(!_placing);
        if (preview)
        {
            LobbyCard card = _selectedCard;
            if (_moving >= 0)
            {
                card = _session.CardAt(_moving);
            }
            RectTransform actor = (RectTransform)_previewActor.transform;
            actor.anchoredPosition = CellCenter(_selected, rectTransform.rect.width / Columns);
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
        if (!ServerProgress.CanAct)
        {
            return LocalizationManager.Text("card.syncing");
        }
        if (_selected >= 0)
        {
            if (_previewLength == LobbyDefenseBoard.InvalidPlacement)
            {
                if (_session.IsSpawnCell(_selected))
                {
                    return LocalizationManager.Text("defense.hint_spawn_zone", _session.SpawnColumnCount);
                }
                if (_session.IsExitCell(_selected))
                {
                    return LocalizationManager.Text("defense.hint_exit_zone", _session.ExitColumnCount);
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
            LobbyCard candidate = _moving >= 0 ? _session.CardAt(_moving) : _selectedCard;
            if (_previewLength >= 0 && candidate != null && candidate.Unit.Role == LobbyDefenseBoard.Piece.Trap)
            {
                return LocalizationManager.Text("defense.hint_trap", LocalizationManager.Text(candidate.Unit.Name),
                    _visits[_selected], _session.ApproachCount, LobbyDefenseBoard.GetRechargeSeconds(candidate));
            }
            if (_previewAttackCells >= 0)
            {
                return LocalizationManager.Text("defense.hint_route", _previewLength, _previewAttackCells, _previewSpawnCells, _session.SpawnCellCount, _previewShots);
            }
            if (_previewLength >= 0 && candidate != null && candidate.Unit.AttackIntervalFrames > 0)
            {
                return LocalizationManager.Text("defense.hint_shots", _previewLength, _previewShots);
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
        if (_placing)
        {
            return LocalizationManager.Text("defense.hint_paths");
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
            // 일반 로비에도 드래그를 받을 투명한 면을 남겨 빈 격자에서 입력이 빠지지 않게 한다.
            if (_battle == null)
            {
                DrawRect(mesh, rectTransform.rect, Color.clear);
            }
            return;
        }
        LobbyCard previewCard = _moving >= 0 ? _session.CardAt(_moving) : _selectedCard;
        Puzzle.Core.AttackArea area = default;
        if (previewCard != null)
        {
            area = previewCard.Unit.Area;
        }
        for (int cell = 0; cell < Columns * Rows; cell++)
        {
            Color tint = _session.HasUnit(cell) ? Color.white : new Color32(255, 255, 255, 115);
            if (_selected >= 0 && _session.InArea(area, _selected, cell))
            {
                tint = new Color32(174, 243, 236, 255);
            }
            Tile(mesh, cell, 0.016f, tint, GroundUV(cell, _session.HasUnit(cell)));
            if (_visits != null && cell < _visits.Length && _visits[cell] > 0)
            {
                // 작은 점은 후속 적의 이동, 넓은 주황색 표식은 선택한 사수가 노릴 수 있는 구간이다.
                bool covered = _selected >= 0 && _previewLength >= 0 && _session.InArea(area, _selected, cell);
                Color32 shade = covered ? new Color32(249, 114, 39, 230) : new Color32(12, 116, 145, 165);
                float inset = covered ? .28f : .43f - .012f * Mathf.Min(8, _visits[cell]);
                Tile(mesh, cell, inset, shade, square: true);
            }
        }
        DrawSpawnCells(mesh, area);
        DrawRoute(mesh, false, new Color32(20, 146, 167, 255));
        if (_previewLength >= 0)
        {
            DrawRoute(mesh, true, Honey);
        }
        if (_selected >= 0)
        {
            bool valid = _previewLength != LobbyDefenseBoard.InvalidPlacement;
            Color border = valid ? Honey : new Color32(255, 111, 103, 255);
            Tile(mesh, _selected, 0.035f, border);
            Tile(mesh, _selected, 0.105f, Color.white, GroundUV(_selected, _session.HasUnit(_selected)));
        }
    }

    /// <summary><paramref name="cell"/> 위치와 <paramref name="occupied"/>에 맞춰 잔디 또는 흙 아틀라스의 네 무늬 중 하나를 고른다.</summary>
    private Rect GroundUV(int cell, bool occupied)
    {
        int variant = (cell / Columns * 7 + cell * 13 + cell / 3) % 4;
        float u = (occupied ? 0.5f : 0f) + (variant % 2) * 0.25f;
        float v = (variant / 2) * 0.5f;
        return new Rect(u + 0.025f, v + 0.05f, 0.20f, 0.40f);
    }

    /// <summary>전체 전장에서도 경로를 따라갈 수 있도록 <paramref name="preview"/> 경로의 점을 <paramref name="shade"/> 색으로 <paramref name="mesh"/>에 이어 그린다.</summary>
    private void DrawRoute(VertexHelper mesh, bool preview, Color32 shade)
    {
        int cell = _session.Entrance;
        Vector2 from = CellCenter(cell, CellWidth);
        Vector2 halfDot = Vector2.one * (CellWidth * .13f);
        Vector2 halfLine = Vector2.one * (CellWidth * .055f);
        while (cell >= 0)
        {
            DrawRect(mesh, new Rect(from - halfDot, halfDot * 2f), shade);
            int next = _session.Next(cell, preview);
            if (next >= 0)
            {
                Vector2 to = CellCenter(next, CellWidth);
                Vector2 corner = Vector2.Min(from, to) - halfLine;
                Vector2 size = Vector2.Max(from, to) + halfLine - corner;
                DrawRect(mesh, new Rect(corner, size), shade);
                from = to;
            }
            cell = next;
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="cell"/>에 같은 두께의 여백 <paramref name="inset"/>과 <paramref name="shade"/> 색, <paramref name="uv"/>를 적용한다.
    /// <paramref name="square"/>로 경로 점의 가로세로 비율을 유지한다.</summary>
    private void Tile(VertexHelper mesh, int cell, float inset, Color32 shade, Rect uv = default, bool square = false)
    {
        int column = cell % Columns;
        Rect area = rectTransform.rect;
        float width = area.width / Columns;
        float height = area.height / Rows;
        float side = Mathf.Min(width, height);
        float padding = side * inset;
        float halfWidth = (square ? side : width) * .5f - padding;
        float halfHeight = (square ? side : height) * .5f - padding;
        float centerX = area.xMin + (column + .5f) * width;
        float centerY = area.yMax - (cell / Columns + .5f) * height;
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
