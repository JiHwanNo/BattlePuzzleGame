using TMPro;
using Puzzle.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>고정된 로비 전장 위에 선택한 페이지를 슬라이드하고 하단 탭과 전장 입력을 관리한다.</summary>
internal sealed partial class LobbyNavigation : MonoBehaviour
{
    [SerializeField] private TMP_Text _drawCost;

    [Header("원화와 번역")]
    [SerializeField] private UIResourceTooltip _resourceTip;
    [SerializeField] private Image _backIcon;
    [SerializeField] private string _goldenSandTipKey;
    [SerializeField] private string _cardSandTipKey;
    [SerializeField] private Image _inventorySandIcon;
    [SerializeField] private Image _detailGoldenSandIcon;
    [SerializeField] private Image _detailSandIcon;
    [SerializeField] private RawImage _forest;
    [SerializeField] private RawImage _lens;
    [SerializeField] private RawImage[] _navigationArt;
    [SerializeField] private RawImage _lifeIcon;
    [SerializeField] private RawImage _goldIcon;
    [SerializeField] private RawImage _gemIcon;
    [SerializeField] private RawImage[] _detailArt;
    [SerializeField] private Image[] _surfaces;
    [SerializeField] private Caption[] _captions;

    /// <summary>프리팹의 고정 문구와 번역 키를 연결한다.</summary>
    [System.Serializable]
    private sealed class Caption
    {
        public TMP_Text Label;
        public string Key;
    }

    private const int MainPage = 2;
    private const int CardsPerPage = 6;
    private static readonly Color Ink = new Color32(13, 67, 79, 255);
    private static readonly Color Lagoon = new Color32(6, 105, 117, 255);
    private static readonly Color Mint = new Color32(159, 245, 222, 255);
    private static readonly Color PageBackground = new Color32(218, 246, 238, 255);
    private static readonly Color Pearl = new Color32(253, 255, 240, 255);
    private static readonly Color Lemon = new Color32(255, 226, 91, 255);

    [Header("페이지와 재화")]
    [SerializeField] private LeaguePage _leaguePage;
    [SerializeField] private CanvasGroup[] _pages = new CanvasGroup[5];
    [SerializeField] private RawImage[] _tabIcons = new RawImage[5];
    [SerializeField] private Image[] _marks = new Image[5];
    [SerializeField] private TMP_Text[] _tabLabels = new TMP_Text[5];
    [SerializeField] private CatalogPage _shop = new CatalogPage();
    private int _barGold = -1;
    private bool? _canSubmitCard;
    private int _barLives = -1;
    private int _barSecondsToNextLife = -1;
    private UserDataManager _user;
    [SerializeField] private TMP_Text _lifeAmount;
    [SerializeField] private Image _lifeTimerBadge;
    [SerializeField] private TMP_Text _lifeTimer;
    [SerializeField] private TMP_Text _goldAmount;
    [SerializeField] private RectTransform _returnReward;
    private Sprite _cardPointSprite;
    private Sprite _allCardPointSprite;
    [SerializeField] private UIResourceAmount _rewardPrefab;
    private readonly List<UIResourceAmount> _returnItems = new List<UIResourceAmount>();
    private double _hideReturnRewardAt;
    private readonly Queue<ServerProgress.Grant> _rewardMessages = new Queue<ServerProgress.Grant>();
    [SerializeField] private TMP_Text _gemAmount;
    [SerializeField] private TMP_Text _profileName;
    [SerializeField] private TMP_Text _profileRank;
    [SerializeField] private TMP_Text _inventorySand;
    [SerializeField] private RectTransform _tabs;
    private int _shownSand = -1;
    [SerializeField] private RectTransform _resourceBar;
    private UILayout.Viewport _layout;
    private int _shownRosterVersion = -1;
    [SerializeField] private TMP_Text _motionLabel;
    [SerializeField] private Image _motionIndicator;
    [SerializeField] private RectTransform _motionKnob;
    [SerializeField] private Button _draw;
    private LobbyDefenseView _field;
    [SerializeField] private RectTransform _root;
    [SerializeField] private GameObject _shield;
    private int _current = MainPage;
    private int _target = MainPage;
    private int _requested = MainPage;
    private float _elapsed;
    private bool _motion;
    /// <summary>저장 응답을 기다리는 동안에도 목록 초상에 현재 화면의 모션 설정을 적용한다.</summary>
    internal bool MotionEnabled => _motion;

    /// <summary>상점 도감 한 칸에 종류별 초상과 이름, 보유 수량, 기본 능력치와 역할을 표시한다.</summary>
    [System.Serializable]
    private sealed class UnitCard
    {
        public Image Surface;
        public Image RoleSurface;
        public Button TraitInfo;
        public RawImage Portrait;
        public TMP_Text Ownership;
        public TMP_Text Name;
        public TMP_Text BaseStats;
        public TMP_Text Value;
        public readonly List<Image> RangeCells = new List<Image>();
    }

    /// <summary>상점 도감의 현재 페이지와 여섯 개의 표시 슬롯을 보관한다.</summary>
    [System.Serializable]
    private sealed class CatalogPage
    {
        public UnitCard[] Cards = new UnitCard[CardsPerPage];
        public readonly int[] OwnedCounts = new int[CardsPerPage];
        public readonly HashSet<int> OwnedKinds = new HashSet<int>();
        public TMP_Text OwnedTotal;
        public int Index;
        public TMP_Text PageNumber;
        public Button Previous;
        public Button Next;
    }

    /// <summary>로비의 화면 준비가 끝나면 <paramref name="field"/>와 리그 참여 동작 <paramref name="join"/>을 탭에 연결한다.</summary>
    internal void Bind(LobbyDefenseView field, Action join)
    {
        _leaguePage.Join = join;
        _leaguePage.Close = () => Select(MainPage);
        _field = field;
        _motion = ServerProgress.Motion;
        BindArtwork();
        _sortMenu.Bind(_field.CardIcons, ShowFirstInventoryRow);
        _placementScroll.onValueChanged.AddListener(position => BindPlacementSlots(false));
        _inventoryScroll.onValueChanged.AddListener(position => RefreshInventoryList(false));
        _tagInput.onValueChanged.AddListener(OnTagQueryChanged);
        _user = UserDataManager.Instance;
        if (_user != null)
        {
            _user.ProfileChanged += RefreshProfile;
        }
        RefreshProfile(_user == null ? null : _user.Profile);
        UpdateMotionIndicator();
        ShowSelectedTab(MainPage);
        RefreshResources();
        RefreshCardAvailability();
        LayoutResourceBar();
        field.ReturnRewardsReceived += ShowReturnReward;
        field.PlacementChanged += RefreshBottomBar;
        field.ShowReturnRewards();
        RefreshBottomBar();
        gameObject.SetActive(true);
        if (ServerProgress.Pack != null)
        {
            DrawCard();
        }
    }

    /// <summary>로딩에서 준비한 원화와 언어별 문구를 비활성 페이지까지 한 번 연결한다.</summary>
    private void BindArtwork()
    {
        foreach (UnitCard card in _shop.Cards)
        {
            LagoonUI.Surface(card.TraitInfo.image, card.TraitInfo.image.color);
        }
        foreach (Image panel in _surfaces)
        {
            LagoonUI.Surface(panel, panel.color);
        }
        foreach (Caption caption in _captions)
        {
            caption.Label.text = LocalizationManager.Text(caption.Key);
        }
        LagoonUI.Surface(_lifeTimerBadge, _lifeTimerBadge.color);
        LagoonUI.Surface(_healthTrack, _healthTrack.color);
        LagoonUI.Surface(_healthFill, _healthFill.color);
        BindAtlas(_navigationArt, "LobbyNavigation");
        LobbyFrames tab = AssetManager.Instance.LoadResource<LobbyFrames>("Texture/UI/Lobby/LeagueTab");
        if (tab == null || !tab.Bind(_tabIcons[3], "Texture/UI/Lobby/LeagueArt"))
        {
            _tabIcons[3].texture = AssetManager.Instance.LoadResource<Texture2D>("Texture/UI/Lobby/LeagueArt");
        }
        BindAtlas(new RawImage[] { _lifeIcon, _goldIcon, _gemIcon }, "LobbyResourceBar");
        BindAtlas(_detailArt, "LobbyCardDetailIcons");
        _cardFrame = AssetManager.Instance.LoadAsset<Texture2D>("LobbyInventoryCard");
        _forest.texture = _cardFrame;
        _backIcon.sprite = AssetManager.Instance.LoadAsset<Sprite>("LobbyCardBack");
        _lens.texture = _field.CardIcons;
        foreach (RawImage star in _detailStars)
        {
            star.texture = _field.CardIcons;
        }
        Texture2D points = AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardPoints");
        _inventoryCountIcon.texture = points;
        _inventoryCountIcon.enabled = points != null;
        CreatePointSprites(points);
        BindPointIcon(_inventorySandIcon, AssetType.AllCardPoint);
        BindPointIcon(_detailGoldenSandIcon, AssetType.AllCardPoint);
        BindPointIcon(_detailSandIcon, AssetType.CardPoint);
        BindResource(_salvageSand, AssetType.CardPoint);
        BindResource(_upgradeSand, AssetType.CardPoint);
        BindResource(_upgradeGoldenSand, AssetType.AllCardPoint);
        BindResource(_fusionGoldAmount, AssetType.FreeGold);
        _salvageCards.Bind(_resourceTip, points, _inventoryCountIcon.uvRect, Mint, "inv.card_count_tip");
        _fusionCardCount.Bind(_resourceTip, points, _inventoryCountIcon.uvRect, Mint, "inv.card_count_tip");
    }

    /// <summary><paramref name="view"/>에 <paramref name="type"/>의 아이콘과 용도를 연결한다.
    /// <paramref name="unitKey"/>로 전용 보상의 대상을 구분한다.</summary>
    private void BindResource(UIResourceAmount view, AssetType type, string unitKey = null)
    {
        Color sky = new Color32(211, 241, 255, 255);
        Color gold = new Color32(255, 240, 182, 255);
        if (type == AssetType.CardPoint || type == AssetType.AllCardPoint)
        {
            bool shared = type == AssetType.AllCardPoint;
            Sprite sprite = shared ? _allCardPointSprite : _cardPointSprite;
            string description = shared ? _goldenSandTipKey : _cardSandTipKey;
            string nameKey = null;
            if (!shared && !string.IsNullOrEmpty(unitKey) && LobbyUnit.TryGetById(unitKey, out LobbyUnit unit))
            {
                nameKey = unit.Name;
                description = "inv.unit_sand_tip";
            }
            Rect region = default;
            Texture texture = null;
            if (sprite != null)
            {
                texture = sprite.texture;
                Rect rect = sprite.rect;
                region = new Rect(rect.x / texture.width, rect.y / texture.height, rect.width / texture.width, rect.height / texture.height);
            }
            view.Bind(_resourceTip, texture, region, shared ? gold : sky, description, nameKey);
            return;
        }

        (RawImage source, string key, Color tint) = type switch
        {
            AssetType.Life => (_lifeIcon, "inv.life_tip", Pearl),
            AssetType.FreeDia => (_gemIcon, "inv.dia_tip", sky),
            AssetType.PaidDia => (_gemIcon, "inv.paid_dia_tip", sky),
            AssetType.PaidGold => (_goldIcon, "inv.paid_gold_tip", gold),
            AssetType.FreeGold => (_goldIcon, "inv.gold_tip", gold),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "재화 아이콘이 없습니다.")
        };
        view.Bind(_resourceTip, source.texture, source.uvRect, tint, key);
    }

    /// <summary>프리팹에 저장한 <paramref name="images"/>의 각 영역에 <paramref name="address"/> 원화를 공통으로 사용한다.</summary>
    private static void BindAtlas(RawImage[] images, string address)
    {
        Texture2D atlas = AssetManager.Instance.LoadAsset<Texture2D>(address);
        foreach (RawImage image in images)
        {
            image.texture = atlas;
            image.enabled = atlas != null;
        }
    }

    /// <summary>프리팹의 탭 번호 <paramref name="value"/>에 해당하는 페이지를 연다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickTab(string value)
    {
        if (int.TryParse(value, out int index) && index >= 0 && index < _pages.Length)
        {
            Select(index);
        }
    }

    /// <summary>배치 모드를 끝내고 메인 화면으로 돌아간다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CancelPlacement() => _field.CancelPlacement();

    /// <summary>이동 경로를 막는 배치를 취소한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CancelSiege() => _field.ResolveSiegePlacement(false);

    /// <summary>이동 경로를 막는 배치를 확정한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ConfirmSiege() => _field.ResolveSiegePlacement(true);

    /// <summary>로비 UI가 닫히면 계정·배치·정산 알림 구독을 해제한다.</summary>
    private void OnDestroy()
    {
        // 원본 텍스처는 AssetManager가 관리하고 로비에서 만든 두 영역만 해제한다.
        if (_cardPointSprite != null)
        {
            Destroy(_cardPointSprite);
        }
        if (_allCardPointSprite != null)
        {
            Destroy(_allCardPointSprite);
        }
        if (_user != null)
        {
            _user.ProfileChanged -= RefreshProfile;
        }
        if (_field != null)
        {
            _field.ReturnRewardsReceived -= ShowReturnReward;
            _field.PlacementChanged -= RefreshBottomBar;
        }
    }

    /// <summary>수령한 방치형 보상 <paramref name="rewards"/>를 전장 아래에 잠시 표시한다.</summary>
    private void ShowReturnReward(ServerProgress.Grant[] rewards)
    {
        foreach (ServerProgress.Grant grant in rewards)
        {
            _rewardMessages.Enqueue(grant);
        }
        if (!_returnReward.gameObject.activeSelf)
        {
            ShowRewardPage();
        }
        RefreshResources();
        if (_growthOverlay.gameObject.activeSelf)
        {
            RefreshGrowthPreview();
        }
    }

    /// <summary>서로 다른 재화가 한 줄에 겹치지 않도록 한 번에 두 항목까지 순서대로 표시한다.</summary>
    private void ShowRewardPage()
    {
        _resourceTip.HideWithin(_returnReward);
        if (_rewardMessages.Count == 0)
        {
            _returnReward.gameObject.SetActive(false);
            return;
        }
        int count = Math.Min(_rewardMessages.Count, 2);
        ArrangeRewards(_returnItems, _returnReward, count, 2);
        for (int i = 0; i < count; i++)
        {
            ServerProgress.Grant grant = _rewardMessages.Dequeue();
            BindResource(_returnItems[i], grant.currency.ToAssetType(), grant.unitKey);
            _returnItems[i].SetReward(grant.amount);
        }
        _hideReturnRewardAt = Time.unscaledTimeAsDouble + (_rewardMessages.Count == 0 ? 8d : 4d);
        _returnReward.gameObject.SetActive(true);
    }

    /// <summary>원본 <paramref name="atlas"/>의 네 번째 열에서 파란 별과 금빛 왕관 별을 한 번씩 만든다.</summary>
    private void CreatePointSprites(Texture2D atlas)
    {
        if (atlas == null)
        {
            return;
        }
        // 원본 좌하단을 기준으로 임포트 해상도에 맞춰 영역을 환산한다.
        float scale = atlas.width / 1983f;
        float side = Mathf.Round(380f * scale);
        float x = Mathf.Round(1181f * scale);
        Rect individual = new Rect(x, Mathf.Round(404f * atlas.height / 793f), side, side);
        Rect shared = new Rect(x, Mathf.Round(22f * atlas.height / 793f), side, side);
        _cardPointSprite = Sprite.Create(atlas, individual, Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
        _allCardPointSprite = Sprite.Create(atlas, shared, Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
    }

    /// <summary><paramref name="type"/>에 맞는 별 모래더미를 <paramref name="icon"/>에 표시하며 그림이 없으면 수량만 남긴다.</summary>
    private void BindPointIcon(Image icon, AssetType type)
    {
        icon.sprite = type switch
        {
            AssetType.CardPoint => _cardPointSprite,
            AssetType.AllCardPoint => _allCardPointSprite,
            _ => null
        };
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.gameObject.SetActive(icon.sprite != null);
    }

    /// <summary>등급을 받기 전에는 미배치로 안내한다.</summary>
    private void RefreshProfile(UserProfile profile)
    {
        LocalizationManager.ShowNickname(_profileName, profile?.Nickname);
        _profileRank.text = LeagueData.LocalRank(profile == null ? null : profile.LeagueRank);
        LeagueData league = ServerProgress.League;
        bool pending = league != null && league.PendingCount > 0;
        _tabLabels[3].text = LocalizationManager.Text(pending ? "league.notice" : "league.tab");
        _gemAmount.text = profile == null ? "—" : profile.TotalDia.ToString("N0", CultureInfo.InvariantCulture);
    }

    /// <summary>화면 안전 영역의 너비에 맞춰 메달을 정사각형으로 유지하고, 그 아래에 탭 페이지 공간을 확보한다.</summary>
    private void LayoutResourceBar()
    {
        Vector2 canvas = _root.rect.size;
        if (!UILayout.TryUpdate(ref _layout, canvas))
        {
            return;
        }
        Rect safe = _layout.SafeArea;
        Rect anchors = _layout.Anchors;
        _detailSafeArea.SetAnchors(anchors.xMin, 0f, anchors.xMax, 1f);
        float width = Mathf.Min(safe.width, safe.height * .72f);
        float height = width * .2f;
        _resourceBar.anchorMin = _resourceBar.anchorMax = new Vector2(anchors.center.x, anchors.yMax);
        _resourceBar.SetFrame(Vector2.zero, new Vector2(width, height));
        float fieldScale = LobbyMainControls.FieldScale(canvas);
        _returnReward.SetFrame(Vector2.down * (231f * fieldScale), new Vector2(Mathf.Min(safe.width, 340f * fieldScale), 132f * fieldScale));

        float pageTop = anchors.yMax - height / canvas.y;
        float tabTop = anchors.yMin + anchors.height * .1125f;
        RectTransform bar = (RectTransform)_tabInput.transform;
        bar.anchorMax = new Vector2(1f, tabTop);
        _layout.FitBottom(_tabs);
        RectTransform detail = (RectTransform)_detailPanel.transform;
        detail.SetAnchors(0, tabTop, 1, pageTop);
        float detailHeight = Mathf.Max(.01f, pageTop - tabTop);
        ((RectTransform)_treatment.transform).SetAnchors(0f, -tabTop / detailHeight, 1f, (1f - tabTop) / detailHeight);
        _resourceTip.Area.SetAnchors(anchors.xMin, tabTop, anchors.xMax, pageTop);
        LayoutPlacementArea(pageTop * canvas.y);
        // 긴 화면에서도 선물함을 스테이지 바로 아래에 두어 입구를 가리지 않는다.
        RectTransform gift = (RectTransform)_idleButton.transform;
        gift.sizeDelta = width * new Vector2(120f / 720f, 132f / 720f);
        gift.anchoredPosition = new Vector2(safe.xMin, pageTop * canvas.y - width * .205f);
        for (int i = 0; i < _pages.Length; i++)
        {
            if (_pages[i] != null)
            {
                RectTransform page = (RectTransform)_pages[i].transform;
                page.SetAnchors(0f, i == 3 ? 0f : tabTop - .0075f, 1f, i == 3 ? 1f : pageTop);
            }
        }
    }

    /// <summary>로컬 보상·소비와 서버 기준 라이프 회복을 상단 바에 반영한다.</summary>
    private void RefreshResources()
    {
        UpdateRecovery();
        int sand = _field.Board.Save.AllCardPoint;
        if (_shownSand != sand)
        {
            _shownSand = sand;
            _inventorySand.text = sand.ToString("N0", CultureInfo.InvariantCulture);
            _detailGoldenSand.text = LocalizationManager.Text("inv.sand_balance", LocalizationManager.Text("currency.all_card_point"), _inventorySand.text);
        }
        int gold = _field.Board.Gold;
        if (gold != _barGold)
        {
            _barGold = gold;
            _goldAmount.text = gold.ToString("N0", CultureInfo.InvariantCulture);
        }

        double now = Time.unscaledTimeAsDouble;
        if (_returnReward.gameObject.activeSelf && now >= _hideReturnRewardAt)
        {
            ShowRewardPage();
        }
        RefreshLives();
    }

    /// <summary>라이프 잔량과 충전 배지를 각각 갱신한다. 자연 충전 한도 이상이면 배지를 숨긴다.</summary>
    private void RefreshLives()
    {
        int lives = PlayerLives.GetRemaining(out int seconds);
        if (lives != _barLives)
        {
            _barLives = lives;
            _lifeAmount.text = $"{lives}/{PlayerLives.Capacity}";
        }
        if (seconds == _barSecondsToNextLife)
        {
            return;
        }

        bool charging = seconds > 0;
        if (_lifeTimerBadge.gameObject.activeSelf != charging)
        {
            _lifeTimerBadge.gameObject.SetActive(charging);
            // 평소에는 다른 재화와 줄을 맞추고, 충전 중에는 하트와 배지 사이에 숫자를 둔다.
            RectTransform amount = _lifeAmount.rectTransform;
            RectTransform gold = _goldAmount.rectTransform;
            float lift = charging ? 2f / 160f : 0f;
            amount.SetAnchors(amount.anchorMin.x, gold.anchorMin.y + lift, amount.anchorMax.x, gold.anchorMax.y + lift);
        }
        _barSecondsToNextLife = seconds;
        if (charging)
        {
            _lifeTimer.SetText("<mspace=0.6em>{0:00}:{1:00}</mspace>", seconds / 60, seconds % 60);
        }
    }

    /// <summary>입력 처리 후 서버 요청에 맞춰 카드 거래 가능 여부를 갱신한다.</summary>
    private void LateUpdate() => RefreshCardAvailability();

    /// <summary>서버 응답 대기 중에는 재화를 쓰거나 배치를 바꾸는 확정만 막고 취소와 탐색은 유지한다.</summary>
    private void RefreshCardAvailability()
    {
        bool ready = ServerProgress.CanAct && !_savingGrowth;
        if (_canSubmitCard == ready && _draw.interactable == ServerProgress.SupportsPacks)
        {
            return;
        }
        _canSubmitCard = ready;
        _draw.interactable = ServerProgress.SupportsPacks;
        _drawCost.text = LocalizationManager.Text(ServerProgress.SupportsPacks ? "pack.open" : "pack.unavailable");
        _confirmSiege.interactable = ready;
        _confirmSiegeText.text = LocalizationManager.Text("common.place");
        if (_field.IsPlacing)
        {
            _placementHint.text = _field.GetPlacementHint();
        }
        // 매초 전투 저장을 시작하거나 마칠 때는 미리보기를 다시 만들지 않는다.
        if (_growthOverlay.gameObject.activeSelf && !_growthComplete)
        {
            _growthConfirm.interactable = ready && _growthAllowed;
        }
        if (_fusionOverlay.gameObject.activeSelf && !_fusionComplete)
        {
            _fusionConfirm.interactable = ready && _fusionAllowed;
        }
    }

    /// <summary>도감의 <paramref name="slot"/>번째 카드에서 미보유 유닛도 특성을 확인한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ShowCatalogTrait(string slot)
    {
        if (!int.TryParse(slot, out int number) || number < 0 || number >= CardsPerPage)
        {
            return;
        }
        int index = _shop.Index * CardsPerPage + number;
        if (index < LobbyUnit.Catalog.Count)
        {
            ShowUnitTrait(_shop.Cards[number].TraitInfo, LobbyUnit.Catalog[index]);
        }
    }

    /// <summary>상점 도감에서 <paramref name="offset"/>만큼 페이지를 이동한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void TurnPage(string offset)
    {
        if (!int.TryParse(offset, out int step))
        {
            return;
        }
        int lastPage = (LobbyUnit.Catalog.Count - 1) / CardsPerPage;
        _resourceTip.Hide();
        _shop.Index = Mathf.Clamp(_shop.Index + step, 0, lastPage);
        RefreshCatalog(0);
    }

    /// <summary>서버에서 받아 둔 상대가 있는지 리그 탭에 전달한다.</summary>
    internal void SetMatchReady(bool ready) => _leaguePage.MatchReady = ready;

    private ForestPackView _packView;
    private AssetManager.PreloadBatch _packArt;
    private bool _openingPack;
    private bool _loadingLeague;
    private bool _wantsLeague;

    /// <summary>상점을 여는 동안 원화를 미리 받는다. 미완료 팩은 상점을 거치지 않아도 준비한다.</summary>
    private void PreloadPack()
    {
        if (_packArt == null || (!_packArt.keepWaiting && _packArt.Failed))
        {
            _packArt = new AssetManager.PreloadBatch();
            _packArt.Add<Texture2D>("ForestPackBack", "ForestPackGrove");
        }
    }

    /// <summary>리그를 기다리다 다른 탭을 누른 경우 원화만 보관하고 화면은 전환하지 않는다.</summary>
    private System.Collections.IEnumerator PrepareLeague()
    {
        _loadingLeague = true;
        yield return AssetManager.Instance.LoadResourceAsync<Texture2D>("Texture/UI/Lobby/LeagueArt", _leaguePage.BindArt);
        _loadingLeague = false;
        if (!_leaguePage.ArtReady)
        {
            _wantsLeague = false;
            yield break;
        }
        if (_wantsLeague)
        {
            Select(3);
        }
    }

    /// <summary>상점 또는 재접속에서 같은 팩 화면을 열고 진행 중인 구매를 이어간다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void DrawCard()
    {
        if (!_openingPack)
        {
            StartCoroutine(OpenPack());
        }
    }

    /// <summary>완료된 요청만 사용한다. 로드 도중 상점을 떠나면 미결제 팩을 뒤늦게 열지 않는다.</summary>
    private System.Collections.IEnumerator OpenPack()
    {
        _openingPack = true;
        PreloadPack();
        if (_packArt.keepWaiting)
        {
            yield return _packArt;
        }
        _openingPack = false;
        if (_packArt.Failed)
        {
            _drawCost.text = LocalizationManager.Text("common.prepare_failed");
            yield break;
        }
        if (ServerProgress.Pack == null && (_requested != 0 || _wantsLeague))
        {
            yield break;
        }
        if (_packView == null)
        {
            GameObject popup = AssetManager.Instance.LoadGameObjectFromResources("Prefab/UI/Lobby/ForestPack", transform);
            _packView = popup.GetComponent<ForestPackView>();
        }
        _packView.Open(_field, this);
    }

    /// <summary>팩 획득 확인 뒤 정렬 기준을 유지하고 마지막으로 받은 카드가 보이도록 이동한다.</summary>
    internal void ShowPackCards()
    {
        OpenInventoryCards();
        _selectedTags.Clear();
        _tagInput.SetTextWithoutNotify("");
        _tagScroll.StopMovement();
        _tagScroll.horizontalNormalizedPosition = 0f;
        _revealNewestCard = true;
        Select(1);
    }

    /// <summary>전환 효과의 사용 여부에 맞게 옵션 버튼의 글자와 바탕색을 갱신한다.</summary>
    private void UpdateMotionIndicator()
    {
        _motionLabel.text = _motion ? LocalizationManager.Text("options.on") : LocalizationManager.Text("options.off");
        LagoonUI.Surface(_motionIndicator, _motion ? new Color32(9, 177, 138, 255) : new Color32(137, 173, 175, 255));
        _motionLabel.color = _motion ? Color.white : Ink;
        float knobLeft = _motion ? .57f : .05f;
        float textLeft = _motion ? .04f : .46f;
        _motionKnob.SetAnchors(knobLeft, .1f, knobLeft + .38f, .9f);
        _motionLabel.rectTransform.SetAnchors(textLeft, .06f, textLeft + .5f, .94f);
    }

    /// <summary>전환 효과 사용 여부를 바꾸고 다음 로비 진입에도 적용한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ToggleMotion()
    {
        if (!ServerProgress.CanAct)
        {
            return;
        }
        _motion = !_motion;
        ServerProgress.Send("motion", option: _motion);
        UpdateMotionIndicator();
    }

    /// <summary><paramref name="index"/>를 마지막 요청으로 기억하고 선택 표시를 갱신한다.</summary>
    private void Select(int index)
    {
        _wantsLeague = index == 3;
        if (_wantsLeague && !_leaguePage.ArtReady)
        {
            if (!_loadingLeague)
            {
                StartCoroutine(PrepareLeague());
            }
            return;
        }
        if (index == 0)
        {
            PreloadPack();
        }
        _sortMenu.CloseSortMenu();
        _resourceTip.Hide();
        if (index != 1 && _growthMode != GrowthMode.None)
        {
            EndSelection();
        }
        if (index != 1 && _detailPanel.activeSelf)
        {
            HideCardDetail();
        }
        _requested = index;
        ShowSelectedTab(index);
        if (_current == _target && _current != index)
        {
            Begin();
        }
    }

    /// <summary><paramref name="index"/>에 해당하는 탭은 민트 받침과 짙은 글자로 표시한다.</summary>
    private void ShowSelectedTab(int index)
    {
        for (int i = 0; i < _marks.Length; i++)
        {
            bool selected = i == index;
            _marks[i].enabled = selected;
            _tabLabels[i].color = selected ? Ink : Pearl;
            RectTransform bounds = (RectTransform)_tabIcons[i].transform.parent;
            bounds.SetAnchors(.03f, .34f, .97f, selected ? 1.025f : .90f);
        }
    }

    /// <summary>다음 페이지 내용을 갱신하고 전환 동안 콘텐츠 입력을 막는다.</summary>
    private void Begin()
    {
        _target = _requested;
        RefreshBottomBar();
        _elapsed = 0f;
        _shield.SetActive(true);
        if (_target == MainPage)
        {
            _field.ShowField(true);
        }
        else
        {
            if (_target == 3)
            {
                _field.ShowField(true);
            }
            _pages[_target].gameObject.SetActive(true);
            if (_target < MainPage)
            {
                RefreshCatalog(_target);
            }
            _pages[_target].blocksRaycasts = false;
        }
        if (_current != MainPage)
        {
            _pages[_current].blocksRaycasts = false;
        }
        Slide(0f);
    }

    /// <summary><paramref name="tab"/>에 해당하는 도감 또는 인벤토리 목록을 최신 전장 정보로 갱신한다.</summary>
    private void RefreshCatalog(int tab)
    {
        _shownRosterVersion = _field.Board.RosterVersion;
        if (tab == 1)
        {
            if (!_itemsPanel.activeSelf)
            {
                RefreshInventoryList(true);
            }
            return;
        }
        CatalogPage page = _shop;
        int count = LobbyUnit.Catalog.Count;
        int lastPage = (count - 1) / CardsPerPage;
        page.Previous.interactable = page.Index > 0;
        page.Next.interactable = page.Index < lastPage;
        page.PageNumber.text = $"{page.Index + 1} / {lastPage + 1}";
        int firstIndex = page.Index * CardsPerPage;
        Array.Clear(page.OwnedCounts, 0, page.OwnedCounts.Length);
        page.OwnedKinds.Clear();
        IReadOnlyList<LobbyCard> inventory = _field.Board.Cards;
        for (int i = 0; i < inventory.Count; i++)
        {
            int catalogIndex = inventory[i].Unit.CatalogIndex;
            page.OwnedKinds.Add(catalogIndex);
            int slot = catalogIndex - firstIndex;
            if (slot >= 0 && slot < CardsPerPage)
            {
                page.OwnedCounts[slot]++;
            }
        }
        page.OwnedTotal.text = LocalizationManager.Text("catalog.kinds", page.OwnedKinds.Count);
        for (int slot = 0; slot < CardsPerPage; slot++)
        {
            int index = firstIndex + slot;
            UnitCard card = page.Cards[slot];
            bool occupied = index < count;
            card.Surface.gameObject.SetActive(occupied);
            if (!occupied)
            {
                continue;
            }
            LobbyUnit unit = LobbyUnit.Catalog[index];
            card.TraitInfo.gameObject.SetActive(unit.Trait != Puzzle.Core.UnitTrait.None);
            card.Name.text = LocalizationManager.Text(unit.Name);
            card.BaseStats.text = LocalizationManager.Text("catalog.base_stats", unit.BaseAttack, unit.BaseDefense, unit.BaseHealth);
            card.Value.text = LocalizationManager.Text("catalog.role_wall");
            if (unit.Role == LobbyDefenseBoard.Piece.Trap)
            {
                card.Value.text = LocalizationManager.Text("catalog.role_trap", unit.RechargeSeconds);
            }
            else if (unit.AttackIntervalFrames > 0)
            {
                card.Value.text = LocalizationManager.Text("catalog.attack", LocalizationManager.Text(unit.DistanceTag), unit.AttackIntervalSeconds, AreaLabel(unit));
            }
            BindRangeGrid(unit.Area, card.RoleSurface.rectTransform, card.RangeCells, new Rect(.03f, .1f, .22f, .8f));
            _field.SetPortrait(card.Portrait, unit);
            int copies = page.OwnedCounts[slot];
            bool isOwned = copies > 0;
            card.Ownership.text = isOwned ? LocalizationManager.Text("catalog.owned", copies) : LocalizationManager.Text("catalog.not_owned");
            LagoonUI.Surface(card.Surface, isOwned ? Pearl : new Color32(208, 211, 212, 255));
            LagoonUI.Surface(card.RoleSurface, isOwned ? Mint : new Color32(186, 190, 191, 255));
            if (!isOwned)
            {
                card.Portrait.color = new Color32(0, 0, 0, 100);
            }
        }
    }

    /// <summary>전환을 마친 뒤 가려진 전장 렌더링을 쉬고 마지막 탭 요청을 처리한다.</summary>
    private void Update()
    {
        if (_current == MainPage && _placementGlow != null && _placementGlow.isActiveAndEnabled)
        {
            float brightness = _motion ? .82f + .18f * Mathf.Cos(Time.unscaledTime * 4f) : 1f;
            _placementGlow.canvasRenderer.SetAlpha(brightness);
        }
        LayoutResourceBar();
        if (_savingGrowth)
        {
            CompleteGrowth();
            return;
        }
        RefreshResources();
        RefreshIdleReward();
        if (_current == _target)
        {
            if (_current < MainPage && !_detailPanel.activeSelf && _shownRosterVersion != _field.Board.RosterVersion &&
                (_packView == null || !_packView.gameObject.activeSelf))
            {
                if (_growthMode == GrowthMode.None)
                {
                    RefreshCatalog(_current);
                }
                else
                {
                    RefreshSelection();
                }
            }
            if (_fusionOverlay.gameObject.activeSelf && !_fusionComplete && _fusionGold != _field.Board.Gold)
            {
                RefreshFusionPreview();
            }
            if (_detailPanel.activeSelf)
            {
                UpdateCardDetail();
            }
            return;
        }
        _elapsed += Time.unscaledDeltaTime;
        float t = _motion ? Mathf.Clamp01(_elapsed / .25f) : 1f;
        Slide(Mathf.SmoothStep(0, 1, t));
        if (t < 1f)
        {
            return;
        }
        if (_current != MainPage)
        {
            _pages[_current].gameObject.SetActive(false);
        }
        _current = _target;
        if (_current != MainPage)
        {
            _pages[_current].blocksRaycasts = true;
        }
        _field.ShowField(_current == MainPage || _current == 3);
        _shield.SetActive(_current != MainPage);
        RefreshBottomBar();
        if (_requested != _current)
        {
            Begin();
        }
    }

    /// <summary><paramref name="progress"/>에 맞춰 나가는 패널과 들어오는 패널의 가로 위치만 바꾼다.</summary>
    private void Slide(float progress)
    {
        float distance = _root.rect.width * Mathf.Sign(_target - _current);
        if (_current != MainPage)
        {
            ((RectTransform)_pages[_current].transform).anchoredPosition = Vector2.left * distance * progress;
        }
        if (_target != MainPage)
        {
            ((RectTransform)_pages[_target].transform).anchoredPosition = Vector2.right * distance * (1f - progress);
        }
    }
}
