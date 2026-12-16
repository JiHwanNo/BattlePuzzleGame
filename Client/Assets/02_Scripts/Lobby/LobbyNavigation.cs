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
    private const int MainPage = 2;
    private static readonly string[] Names = { "nav.shop", "nav.inventory", "nav.main", "nav.pending", "nav.options" };
    private const int CardsPerPage = 6;
    private static readonly Color Ink = new Color32(13, 67, 79, 255);
    private static readonly Color Lagoon = new Color32(6, 105, 117, 255);
    private static readonly Color Mint = new Color32(159, 245, 222, 255);
    private static readonly Color PageBackground = new Color32(218, 246, 238, 255);
    private static readonly Color Pearl = new Color32(253, 255, 240, 255);
    private static readonly Color Lemon = new Color32(255, 226, 91, 255);
    private readonly RectTransform[] _pages = new RectTransform[5];
    private readonly RectTransform[] _pageTops = new RectTransform[5];
    private readonly Image[] _marks = new Image[5];
    private readonly TMP_Text[] _tabLabels = new TMP_Text[5];
    private readonly CatalogPage _shop = new CatalogPage();
    private int _barGold = -1;
    private int _barLives = -1;
    private UserDataManager _user;
    private double _nextLifeCheck;
    private TMP_Text _lifeAmount;
    private TMP_Text _goldAmount;
    private RectTransform _returnReward;
    private Sprite _cardPointSprite;
    private Sprite _allCardPointSprite;
    private readonly TMP_Text[] _rewardLabels = new TMP_Text[2];
    private readonly Image[] _rewardIcons = new Image[2];
    private double _hideReturnRewardAt;
    private readonly Queue<(AssetType Type, string Text)> _rewardMessages = new Queue<(AssetType, string)>();
    private TMP_Text _gemAmount;
    private TMP_Text _profileName;
    private TMP_Text _profileInitial;
    private RectTransform _resourceBar;
    private Rect _resourceSafeArea;
    private Vector2Int _resourceScreenSize;
    private Vector2 _resourceCanvasSize;
    private int _shownRosterVersion = -1;
    private TMP_Text _motionLabel;
    private Image _motionIndicator;
    private Button _draw;
    private TMP_FontAsset _font;
    private Texture2D _icons;
    private LobbyDefenseView _field;
    private RectTransform _root;
    private GameObject _shield;
    private int _current = MainPage;
    private int _target = MainPage;
    private int _requested = MainPage;
    private float _elapsed;
    private bool _motion;

    /// <summary>상점 도감 한 칸에 종류별 초상과 이름, 보유 수량, 기본 능력치와 역할을 표시한다.</summary>
    private sealed class UnitCard
    {
        public Image Surface;
        public Image RoleSurface;
        public RawImage Portrait;
        public TMP_Text Ownership;
        public TMP_Text Name;
        public TMP_Text BaseStats;
        public TMP_Text Value;
    }

    /// <summary>상점 도감의 현재 페이지와 여섯 개의 표시 슬롯을 보관한다.</summary>
    private sealed class CatalogPage
    {
        public readonly UnitCard[] Cards = new UnitCard[CardsPerPage];
        public readonly int[] OwnedCounts = new int[CardsPerPage];
        public int Index;
        public TMP_Text PageNumber;
        public Button Previous;
        public Button Next;
    }

    /// <summary><paramref name="status"/>의 캔버스에 탭을 배치하고 <paramref name="field"/>를 메인으로 연결한다.</summary>
    internal static void Create(TMP_Text status, LobbyDefenseView field)
    {
        RectTransform root = Box("LobbyNavigation", status.canvas.rootCanvas.transform, 0, 0, 1, 1);
        root.SetSiblingIndex(status.transform.parent.GetSiblingIndex() + 1);
        LobbyNavigation nav = root.gameObject.AddComponent<LobbyNavigation>();
        nav._root = root;
        nav._font = status.font;
        nav._field = field;
        nav._icons = AssetManager.Instance.LoadAsset<Texture2D>("LobbyNavigation");
        nav._cardFrame = AssetManager.Instance.LoadAsset<Texture2D>("LobbyInventoryCard");
        nav.CreatePointSprites(AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardPoints"));
        nav._motion = ServerProgress.Motion;
        nav.Build();
        field.ReturnRewardsReceived += nav.ShowReturnReward;
        field.ShowReturnRewards();
        field.PlacementChanged += nav.RefreshBottomBar;
        nav.RefreshBottomBar();
    }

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

    /// <summary>지급한 <paramref name="puzzleGold"/>와 <paramref name="rewards"/>를 골드 잔액 아래에 표시한다.</summary>
    private void ShowReturnReward(int puzzleGold, ServerProgress.Grant[] rewards)
    {
        if (puzzleGold > 0)
        {
            _rewardMessages.Enqueue((AssetType.FreeGold, LocalizationManager.Text("lobby.reward_puzzle", puzzleGold)));
        }
        foreach (ServerProgress.Grant grant in rewards)
        {
            string name = grant.currency switch
            {
                RewardType.FreeGold => LocalizationManager.Text("currency.free_gold"),
                RewardType.PaidGold => LocalizationManager.Text("currency.paid_gold"),
                RewardType.FreeDia => LocalizationManager.Text("currency.free_dia"),
                RewardType.PaidDia => LocalizationManager.Text("currency.paid_dia"),
                RewardType.Lives => LocalizationManager.Text("currency.life"),
                RewardType.AllCardPoint => LocalizationManager.Text("currency.all_card_point"),
                RewardType.CardPoint => LocalizationManager.Text("currency.card_point"),
                _ => LocalizationManager.Text("lobby.reward_idle")
            };
            if (grant.currency == RewardType.CardPoint && LobbyUnit.TryGetById(grant.unitKey, out LobbyUnit unit))
            {
                name = LocalizationManager.Text(unit.Name) + " " + LocalizationManager.Text("currency.card_point");
            }
            _rewardMessages.Enqueue((grant.currency.ToAssetType(), LocalizationManager.Text("lobby.reward_idle") + $"  {name} +{grant.amount:N0}"));
        }
        if (!_returnReward.gameObject.activeSelf)
        {
            ShowRewardPage();
        }
        RefreshResources();
        if (_growthOverlay != null && _growthOverlay.gameObject.activeSelf && _detailCard != null)
        {
            RefreshGrowthPreview();
        }
    }

    /// <summary>서로 다른 재화가 한 줄에 겹치지 않도록 한 번에 두 항목까지 순서대로 표시한다.</summary>
    private void ShowRewardPage()
    {
        if (_rewardMessages.Count == 0)
        {
            _returnReward.gameObject.SetActive(false);
            return;
        }
        int rows = Math.Min(_rewardMessages.Count, _rewardLabels.Length);
        for (int i = 0; i < _rewardLabels.Length; i++)
        {
            TMP_Text label = _rewardLabels[i];
            Image icon = _rewardIcons[i];
            label.gameObject.SetActive(i < rows);
            if (i >= rows)
            {
                icon.gameObject.SetActive(false);
                continue;
            }
            (AssetType type, string text) = _rewardMessages.Dequeue();
            float bottom = rows == 1 ? .07f : .50f - i * .46f;
            float top = rows == 1 ? .93f : bottom + .46f;
            RectTransform slot = icon.rectTransform;
            slot.anchorMin = new Vector2(.022f, bottom);
            slot.anchorMax = new Vector2(rows == 1 ? .15f : .10f, top);
            bool shown = BindPointIcon(icon, type);
            label.rectTransform.anchorMin = new Vector2(shown ? slot.anchorMax.x + .01f : .025f, bottom);
            label.rectTransform.anchorMax = new Vector2(.975f, top);
            label.text = text;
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

    /// <summary><paramref name="type"/>에 맞는 별 모래더미를 <paramref name="icon"/>에 표시하며 그림이 없으면 문구만 남긴다.</summary>
    private bool BindPointIcon(Image icon, AssetType type)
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
        return icon.sprite != null;
    }

    /// <summary>페이지와 탭 바를 한 번 생성하고 첫 선택을 메인으로 표시한다.</summary>
    private void Build()
    {
        _shield = Panel("InputShield", _root, 0, 0, 1, 1, Color.clear).gameObject;
        _shield.SetActive(false);
        RectTransform bar = JellyPanel("TabBar", _root, 0, 0, 1, .10f, Lagoon);
        _tabInput = bar.gameObject.AddComponent<CanvasGroup>();
        for (int i = 0; i < Names.Length; i++)
        {
            if (i != MainPage)
            {
                _pages[i] = BuildPage(i);
                _pages[i].gameObject.SetActive(false);
            }
            int index = i;
            RectTransform tab = Panel("Tab" + i, bar, i / 5f, 0, (i + 1) / 5f, 1, Color.clear);
            _marks[i] = JellyPanel("Selected", tab, .035f, .035f, .965f, .985f, Mint).GetComponent<Image>();
            _marks[i].raycastTarget = false;
            Button button = tab.gameObject.AddComponent<Button>();
            button.targetGraphic = Icon(tab, i, .645f, .59f);
            button.onClick.AddListener(() => Select(index));
            _tabLabels[i] = Label(tab, LocalizationManager.Text(Names[i]), .035f, .055f, .965f, .32f, 26);
            _tabLabels[i].fontStyle = FontStyles.Bold;
        }
        ShowSelectedTab(MainPage);
        bar.SetAsLastSibling();
        BuildPlacementInventory();
        BuildResourceBar();
        BuildCardDetail();
        LayoutResourceBar();
    }

    /// <summary>모든 탭 위에 독립된 재화 캡슐 세 개를 표시하고 입력은 아래 화면에 전달한다.</summary>
    private void BuildResourceBar()
    {
        _resourceBar = Box("ResourceBar", _root, 0, 1, 1, 1);
        _resourceBar.pivot = new Vector2(.5f, 1);
        CanvasGroup group = _resourceBar.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        Texture2D atlas = AssetManager.Instance.LoadAsset<Texture2D>("LobbyResourceBar");
        _lifeAmount = ResourceAmount(atlas, "Life", LocalizationManager.Text("currency.life"), 0);
        _goldAmount = ResourceAmount(atlas, "Gold", LocalizationManager.Text("common.gold"), 1);
        _gemAmount = ResourceAmount(atlas, "Gem", LocalizationManager.Text("currency.gem"), 2);
        BuildProfile();
        _user = UserDataManager.Instance;
        if (_user != null)
        {
            _user.ProfileChanged += RefreshProfile;
            RefreshProfile(_user.Profile);
        }
        _returnReward = JellyPanel("ReturnReward", _resourceBar, .38f, -.95f, .994f, -.09f, Ink);
        for (int i = 0; i < _rewardLabels.Length; i++)
        {
            _rewardIcons[i] = Box("RewardIcon", _returnReward, 0, 0, 1, 1).gameObject.AddComponent<Image>();
            TMP_Text label = Label(_returnReward, string.Empty, .025f, .04f, .975f, .96f, 24);
            label.color = Lemon;
            label.fontStyle = FontStyles.Bold;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            _rewardLabels[i] = label;
        }
        _returnReward.gameObject.SetActive(false);
        BuildIdleReward();
        RefreshResources();
    }

    /// <summary><paramref name="atlas"/>의 <paramref name="column"/>번째 메달과 <paramref name="name"/> 잔량을 만들며, 원화가 없으면 <paramref name="caption"/>을 표시한다.</summary>
    private TMP_Text ResourceAmount(Texture2D atlas, string name, string caption, int column)
    {
        // D안의 666폭 기준 원본 치수로 메달과 캡슐이 겹치는 위치를 유지한다.
        float left = (column * 222f + 4f) / 666f;
        RectTransform capsule = Box(name + "Capsule", _resourceBar, left + 17f / 666f, .087f, left + 214f / 666f, .913f);
        RectTransform medal = Box(name + "Medal", _resourceBar, left, .027f, left + 63f / 666f, .973f);
        if (atlas != null)
        {
            float row = (2 - column) / 3f;
            ResourceArt(capsule, atlas, new Rect(0, row, .75f, 1f / 3f));
            ResourceArt(medal, atlas, new Rect(.75f, row, .25f, 1f / 3f));
        }
        else
        {
            Image backing = capsule.gameObject.AddComponent<Image>();
            LagoonUI.Surface(backing, Lagoon);
            backing.raycastTarget = false;
            TMP_Text title = Label(medal, caption, .19f, 0, 1, 1, 22);
            title.color = Mint;
        }

        TMP_Text amount = Label(_resourceBar, "—", left + 65f / 666f, .197f, left + 201f / 666f, .833f, 35);
        amount.name = name + "Amount";
        TMP_FontAsset numberFont = TMP_Settings.defaultFontAsset;
        if (numberFont != null)
        {
            amount.font = numberFont;
        }
        amount.color = new Color32(255, 246, 217, 255);
        amount.fontStyle = FontStyles.Bold;
        amount.fontSizeMin = 4;
        amount.textWrappingMode = TextWrappingModes.NoWrap;
        return amount;
    }

    /// <summary>재화 줄 아래 왼쪽에 닉네임 첫 글자와 계정 이름을 배치한다.</summary>
    private void BuildProfile()
    {
        RectTransform profile = JellyPanel("UserProfile", _resourceBar, .006f, -.95f, .36f, -.09f, Ink);
        RectTransform portrait = JellyPanel("Monogram", profile, .025f, .12f, .215f, .88f, Mint);
        _profileInitial = Label(portrait, LocalizationManager.Text("lobby.profile_blank"), .08f, .06f, .92f, .94f, 33);
        _profileInitial.richText = false;
        _profileInitial.fontStyle = FontStyles.Bold;
        _profileName = Label(profile, LocalizationManager.Text("lobby.player_default"), .25f, .10f, .96f, .90f, 28);
        _profileName.richText = false;
        _profileName.alignment = TextAlignmentOptions.Left;
        _profileName.textWrappingMode = TextWrappingModes.NoWrap;
        _profileName.overflowMode = TextOverflowModes.Ellipsis;
        _profileName.fontStyle = FontStyles.Bold;
        _profileName.color = Pearl;
    }

    /// <summary>서버가 확정한 <paramref name="profile"/>의 닉네임과 잼을 함께 표시한다.</summary>
    private void RefreshProfile(UserProfile profile)
    {
        string nickname = profile == null ? null : profile.Nickname;
        bool named = !string.IsNullOrWhiteSpace(nickname);
        _profileName.text = named ? nickname : LocalizationManager.Text("lobby.player_default");
        _profileInitial.text = named ? StringInfo.GetNextTextElement(nickname) : LocalizationManager.Text("lobby.profile_blank");
        _gemAmount.text = profile == null ? "—" : profile.TotalDia.ToString("N0", CultureInfo.InvariantCulture);
    }

    /// <summary><paramref name="target"/>에 <paramref name="atlas"/>의 <paramref name="region"/>을 입력을 받지 않는 원화로 표시한다.</summary>
    private static void ResourceArt(RectTransform target, Texture2D atlas, Rect region)
    {
        RawImage art = target.gameObject.AddComponent<RawImage>();
        art.texture = atlas;
        art.uvRect = region;
        art.raycastTarget = false;
    }

    /// <summary>화면 안전 영역의 너비에 맞춰 메달을 정사각형으로 유지하고, 그 아래에 탭 페이지 공간을 확보한다.</summary>
    private void LayoutResourceBar()
    {
        Rect safe = Screen.safeArea;
        Vector2Int screen = new Vector2Int(Screen.width, Screen.height);
        Vector2 canvas = _root.rect.size;
        if (screen.x <= 0 || screen.y <= 0 || canvas.x <= 0f || canvas.y <= 0f)
        {
            return;
        }
        if (safe.width <= 0f || safe.height <= 0f)
        {
            safe = new Rect(0, 0, screen.x, screen.y);
        }
        if (_resourceScreenSize == screen && _resourceSafeArea == safe && _resourceCanvasSize == canvas)
        {
            return;
        }
        _resourceScreenSize = screen;
        _resourceSafeArea = safe;
        _resourceCanvasSize = canvas;
        _detailSafeArea.anchorMin = new Vector2(safe.xMin / screen.x, safe.yMin / screen.y);
        _detailSafeArea.anchorMax = new Vector2(safe.xMax / screen.x, safe.yMax / screen.y);

        float safeWidth = canvas.x * safe.width / screen.x;
        float safeHeight = canvas.y * safe.height / screen.y;
        float width = Mathf.Min(safeWidth * .924f, safeHeight * .72f);
        float height = width * .10f;
        float topMargin = height * .40f;
        Vector2 top = new Vector2(safe.center.x / screen.x, safe.yMax / screen.y);
        _resourceBar.anchorMin = top;
        _resourceBar.anchorMax = top;
        _resourceBar.sizeDelta = new Vector2(width, height);
        _resourceBar.anchoredPosition = new Vector2(0, -topMargin);

        float pageTop = top.y - (topMargin + height * 2.16f) / canvas.y;
        Rect safeCanvas = new Rect(safe.x * canvas.x / screen.x, safe.y * canvas.y / screen.y, safeWidth, safeHeight);
        LayoutPlacementArea(safeCanvas, canvas, pageTop * canvas.y);
        for (int i = 0; i < _pages.Length; i++)
        {
            if (_pages[i] != null)
            {
                _pages[i].anchorMax = new Vector2(1f, pageTop);
                _pageTops[i].sizeDelta = new Vector2(0, canvas.y * (1f - pageTop));
            }
        }
    }

    /// <summary>로컬 보상·소비를 반영하고, 저장된 라이프 충전 시각은 초당 한 번만 확인한다.</summary>
    private void RefreshResources()
    {
        int gold = _field.Board.Gold;
        if (gold != _barGold)
        {
            _barGold = gold;
            _goldAmount.text = gold.ToString("N0", CultureInfo.InvariantCulture);
            _draw.interactable = gold >= SpendingCosts.Current.CardDrawGold;
        }

        double now = Time.unscaledTimeAsDouble;
        if (_returnReward.gameObject.activeSelf && now >= _hideReturnRewardAt)
        {
            ShowRewardPage();
        }
        if (now >= _nextLifeCheck)
        {
            _nextLifeCheck = now + 1d;
            int lives = PlayerLives.GetRemaining(out _);
            if (lives != _barLives)
            {
                _barLives = lives;
                _lifeAmount.text = $"{lives}/{PlayerLives.Capacity}";
            }
        }
    }

    /// <summary><paramref name="index"/> 페이지에 표제와 실제 배치·보유 정보 또는 옵션을 구성한다.</summary>
    private RectTransform BuildPage(int index)
    {
        RectTransform page = Panel("Page" + index, _root, 0, .10f, 1, 1, PageBackground);
        page.gameObject.AddComponent<CanvasGroup>();
        RectTransform top = Panel("TopBackground", page, 0, 1, 1, 1, PageBackground);
        top.pivot = new Vector2(.5f, 0);
        top.GetComponent<Image>().raycastTarget = false;
        _pageTops[index] = top;
        RectTransform banner = JellyPanel("Header", page, .035f, .795f, .965f, .977f, Lagoon);
        RectTransform emblem = Box("Emblem", banner, .055f, .09f, .34f, .91f);
        Icon(emblem, index, .5f, .88f);
        TMP_Text title = Label(banner, LocalizationManager.Text(Names[index]), .38f, .18f, .94f, .82f, 54);
        title.color = Pearl;
        title.fontStyle = FontStyles.Bold;
        title.alignment = TextAlignmentOptions.Left;
        if (index == 0)
        {
            BuildShop(page);
        }
        else if (index == 1)
        {
            BuildInventoryList(page);
        }
        else if (index == 3)
        {
            RectTransform notice = JellyPanel("Pending", page, .12f, .61f, .88f, .735f, Pearl);
            Label(notice, LocalizationManager.Text("lobby.coming_soon"), .08f, .12f, .92f, .88f, 36);
        }
        else
        {
            RectTransform row = JellyPanel("Motion", page, .055f, .615f, .945f, .745f, Pearl);
            TMP_Text setting = Label(row, LocalizationManager.Text("options.motion"), .055f, .15f, .675f, .85f, 30);
            setting.alignment = TextAlignmentOptions.Left;
            RectTransform indicator = JellyPanel("State", row, .695f, .23f, .955f, .77f, Mint);
            _motionIndicator = indicator.GetComponent<Image>();
            _motionLabel = Label(indicator, "", .07f, .06f, .93f, .94f, 28);
            _motionLabel.fontStyle = FontStyles.Bold;
            UpdateMotionIndicator();
            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = row.GetComponent<Image>();
            button.onClick.AddListener(ToggleMotion);
        }
        return page;
    }

    /// <summary><paramref name="parent"/>에 상점 도감과 카드 뽑기, 페이지 이동 버튼을 구성한다.</summary>
    private void BuildShop(RectTransform parent)
    {
        CatalogPage page = _shop;
        _draw = CardButton(parent, "Draw", LocalizationManager.Text("catalog.draw", SpendingCosts.Current.CardDrawGold),
            Rect.MinMaxRect(.235f, .71f, .765f, .779f), 26, Lemon);
        _draw.onClick.AddListener(DrawCard);
        for (int i = 0; i < CardsPerPage; i++)
        {
            float left = .045f + .31f * (i % 3);
            float bottom = .464f - .272f * (i / 3);
            RectTransform rect = JellyPanel("Unit" + i, parent, left, bottom, left + .289f, bottom + .234f, Pearl);
            UnitCard card = new UnitCard();
            card.Surface = rect.GetComponent<Image>();
            page.Cards[i] = card;
            card.Portrait = Square(rect, .70f, .32f);
            card.Ownership = Label(rect, "", .035f, .857f, .965f, .98f, 19);
            card.Ownership.fontStyle = FontStyles.Bold;
            card.Name = Label(rect, "", .025f, .38f, .975f, .54f, 26);
            card.Name.fontStyle = FontStyles.Bold;
            card.BaseStats = Label(rect, "", .025f, .225f, .975f, .375f, 18);
            card.BaseStats.fontSizeMin = 8;
            RectTransform role = JellyPanel("Role", rect, .13f, .045f, .87f, .205f, Mint);
            card.RoleSurface = role.GetComponent<Image>();
            card.Value = Label(role, "", .035f, .08f, .965f, .92f, 22);
            card.Name.fontSizeMin = 8;
            card.Value.fontSizeMin = 8;
        }
        page.Previous = CatalogButton(parent, LocalizationManager.Text("common.previous"), .08f, () => TurnPage(-1));
        page.Next = CatalogButton(parent, LocalizationManager.Text("common.next"), .69f, () => TurnPage(1));
        page.PageNumber = Label(parent, "", .34f, .065f, .66f, .15f, 27);
    }

    /// <summary><paramref name="parent"/>의 <paramref name="left"/> 위치에 <paramref name="caption"/>을 표시하고 <paramref name="click"/>을 연결한다.</summary>
    private Button CatalogButton(RectTransform parent, string caption, float left, UnityEngine.Events.UnityAction click)
    {
        Button button = CardButton(parent, caption, caption, new Rect(left, .065f, .23f, .085f), 26, Mint);
        button.onClick.AddListener(click);
        return button;
    }

    /// <summary>상점 도감에서 <paramref name="offset"/>만큼 페이지를 이동한다.</summary>
    private void TurnPage(int offset)
    {
        int lastPage = (LobbyUnit.Catalog.Count - 1) / CardsPerPage;
        _shop.Index = Mathf.Clamp(_shop.Index + offset, 0, lastPage);
        RefreshCatalog(0);
    }

    /// <summary>뽑기에 성공하면 인벤토리를 열고 새로 획득한 카드까지 스크롤한다.</summary>
    private void DrawCard()
    {
        LobbyCard drawn = _field.DrawCard();
        if (drawn == null)
        {
            return;
        }
        _selectedTags.Clear();
        _tagInput.SetTextWithoutNotify("");
        _tagScroll.StopMovement();
        _tagScroll.horizontalNormalizedPosition = 0f;
        _revealNewestCard = true;
        Select(1);
    }

    /// <summary>선택한 <paramref name="card"/>가 아직 배치되지 않았으면 전장으로 연결한다.</summary>
    private void Place(LobbyCard card)
    {
        if (card.Cell >= 0)
        {
            return;
        }
        _field.SelectCard(card);
        Select(MainPage);
    }

    /// <summary>전환 효과의 사용 여부에 맞게 옵션 버튼의 글자와 바탕색을 갱신한다.</summary>
    private void UpdateMotionIndicator()
    {
        _motionLabel.text = _motion ? LocalizationManager.Text("options.on") : LocalizationManager.Text("options.off");
        LagoonUI.Surface(_motionIndicator, _motion ? Mint : PageBackground);
    }

    /// <summary>전환 효과 사용 여부를 바꾸고 다음 로비 진입에도 적용한다.</summary>
    private void ToggleMotion()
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
            _pages[_target].gameObject.SetActive(true);
            if (_target < MainPage)
            {
                RefreshCatalog(_target);
            }
            _pages[_target].GetComponent<CanvasGroup>().blocksRaycasts = false;
        }
        if (_current != MainPage)
        {
            _pages[_current].GetComponent<CanvasGroup>().blocksRaycasts = false;
        }
        Slide(0f);
    }

    /// <summary><paramref name="tab"/>에 해당하는 도감 또는 보유 카드 목록을 최신 전장 정보로 갱신한다.</summary>
    private void RefreshCatalog(int tab)
    {
        _shownRosterVersion = _field.Board.RosterVersion;
        if (tab == 1)
        {
            RefreshInventoryList(true);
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
        IReadOnlyList<LobbyCard> inventory = _field.Board.Cards;
        for (int i = 0; i < inventory.Count; i++)
        {
            int slot = inventory[i].Unit.CatalogIndex - firstIndex;
            if (slot >= 0 && slot < CardsPerPage)
            {
                page.OwnedCounts[slot]++;
            }
        }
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
            card.Name.text = LocalizationManager.Text(unit.Name);
            card.BaseStats.text = LocalizationManager.Text("catalog.base_stats", unit.BaseAttack, unit.BaseDefense, unit.BaseHealth);
            card.Value.text = LocalizationManager.Text("catalog.role_wall");
            if (unit.Role == LobbyDefenseBoard.Piece.Trap)
            {
                card.Value.text = LocalizationManager.Text("catalog.role_trap");
            }
            else if (unit.Role == LobbyDefenseBoard.Piece.Trap)
            {
                card.Value.text = LocalizationManager.Text("common.pair", LocalizationManager.Text(unit.DistanceTag), AreaLabel(unit));
            }
            _field.SetPortrait(card.Portrait, unit);
            int copies = page.OwnedCounts[slot];
            bool isOwned = copies > 0;
            card.Ownership.text = isOwned ? LocalizationManager.Text("catalog.owned", copies) : LocalizationManager.Text("catalog.not_owned");
            LagoonUI.Surface(card.Surface, isOwned ? Pearl : new Color32(208, 211, 212, 255));
            LagoonUI.Surface(card.RoleSurface, isOwned ? Mint : new Color32(186, 190, 191, 255));
            card.Portrait.color = isOwned ? Color.white : new Color32(0, 0, 0, 100);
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
        RefreshResources();
        RefreshIdleReward();
        if (_current == _target)
        {
            if (_current < MainPage && !_detailPanel.activeSelf && _shownRosterVersion != _field.Board.RosterVersion)
            {
                RefreshCatalog(_current);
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
            _pages[_current].GetComponent<CanvasGroup>().blocksRaycasts = true;
        }
        _field.ShowField(_current == MainPage);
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
            _pages[_current].anchoredPosition = Vector2.left * distance * progress;
        }
        if (_target != MainPage)
        {
            _pages[_target].anchoredPosition = Vector2.right * distance * (1f - progress);
        }
    }

    /// <summary><paramref name="parent"/> 안의 지정한 앵커 범위에 <paramref name="name"/> 영역을 만든다.</summary>
    private static RectTransform Box(string name, Transform parent, float left, float bottom, float right, float top)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    /// <summary><paramref name="parent"/>의 지정 범위에 <paramref name="color"/> 배경을 추가한다.</summary>
    private static RectTransform Panel(string name, Transform parent, float left, float bottom, float right, float top, Color color)
    {
        RectTransform rect = Box(name, parent, left, bottom, right, top);
        rect.gameObject.AddComponent<Image>().color = color;
        return rect;
    }

    /// <summary><paramref name="parent"/>의 지정 앵커 안에 <paramref name="name"/> 젤리 패널을 만들고 <paramref name="color"/>로 물들인다.</summary>
    private static RectTransform JellyPanel(string name, Transform parent, float left, float bottom, float right, float top, Color color)
    {
        RectTransform rect = Box(name, parent, left, bottom, right, top);
        LagoonUI.Surface(rect.gameObject.AddComponent<Image>(), color);
        return rect;
    }

    /// <summary><paramref name="parent"/>의 지정 범위에 <paramref name="value"/>를 <paramref name="size"/> 이하로 표시한다.</summary>
    private TMP_Text Label(Transform parent, string value, float left, float bottom, float right, float top, int size)
    {
        TMP_Text label = Box("Label", parent, left, bottom, right, top).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = _font;
        label.color = Ink;
        label.text = value;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12;
        label.fontSizeMax = size;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    /// <summary><paramref name="parent"/> 중앙에 <paramref name="height"/> 비율 정사각형을 <paramref name="center"/> 높이로 배치한다.</summary>
    private static RawImage Square(Transform parent, float center, float height)
    {
        RectTransform bounds = Box("Art", parent, .03f, center - height / 2f, .97f, center + height / 2f);
        RectTransform rect = Box("Icon", bounds, 0, 0, 1, 1);
        AspectRatioFitter fit = rect.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectRatio = 1f;
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        RawImage icon = rect.gameObject.AddComponent<RawImage>();
        icon.raycastTarget = false;
        return icon;
    }

    /// <summary><paramref name="parent"/>의 <paramref name="center"/> 위치에 <paramref name="index"/> 탭 원화를 <paramref name="height"/> 높이로 배치한다.</summary>
    private RawImage Icon(RectTransform parent, int index, float center, float height)
    {
        RawImage icon = Square(parent, center, height);
        icon.texture = _icons;
        icon.uvRect = new Rect(index / 5f, 0, .2f, 1);
        return icon;
    }
}
