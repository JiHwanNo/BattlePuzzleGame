using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>보유 카드의 그림과 실제 능력치를 조합하고 인벤토리에서 같은 카드를 크게 살펴보게 한다.</summary>
internal sealed partial class LobbyNavigation
{
    private const int InventoryColumns = 3;
    private const float InventoryGap = 12f;
    private const float CardAspect = .75f;
    private readonly List<OwnedSlot> _ownedSlots = new List<OwnedSlot>();
    private ScrollRect _inventoryScroll;
    private RectTransform _inventoryViewport;
    private RectTransform _inventoryContent;
    private Vector2 _inventorySize;
    private int _firstInventoryRow = -1;
    private bool _revealNewestCard;
    private const float DetailZoomSeconds = .28f;
    private const float DetailPortraitWidth = .52f;
    private const float DetailPortraitHeight = .565f;
    private Texture2D _cardFrame;
    private TMP_Text _inventoryTitle;
    private TMP_Text _emptyInventory;
    private TMP_InputField _tagInput;
    private ScrollRect _tagScroll;
    private TMP_Text _noTagMatches;
    private readonly List<string> _selectedTags = new List<string>();
    private readonly List<string> _availableTags = new List<string>();
    private readonly List<string> _cardTags = new List<string>();
    private readonly List<LobbyCard> _filteredCards = new List<LobbyCard>();
    private readonly List<TagChip> _filterChips = new List<TagChip>();
    private readonly List<TagChip> _detailChips = new List<TagChip>();
    private string _detailFilter;
    private TMP_Text _combatTitle;
    private TMP_Text _combatDescription;
    private RectTransform _detailTags;
    private RectTransform _rangeGrid;
    private readonly List<Image> _rangeCells = new List<Image>();
    private GameObject _detailPanel;
    private LobbyCardPortrait _detailPortrait;
    private RectTransform _detailSafeArea;
    private RectTransform _overview;
    private RectTransform _attackPreview;
    private Button _inspectAttack;
    private Texture2D _detailIcons;
    private TMP_Text _detailName;
    private readonly RawImage[] _detailStars = new RawImage[3];
    private TMP_Text _detailStatus;
    private int _expandedStat = -1;
    private float _nextPreviewAttack;
    private LobbyCard _detailCard;
    private int _detailCell;
    private Button _detailPlace;
    private TMP_Text _detailPlaceText;
    private RectTransform _growthOverlay;
    private RectTransform _growthPanel;
    private TMP_Text _growthTitle;
    private TMP_Text _growthCardInfo;
    private TMP_Text _growthPreview;
    private RectTransform _salvageMaterials;
    private TMP_Text _growthMaterials;
    private RectTransform _upgradeMaterials;
    private TMP_Text _cardPointBalance;
    private TMP_Text _allCardPointBalance;
    private TMP_Text _growthNote;
    private TMP_Text _growthConfirmText;
    private TMP_Text _allCardPointText;
    private Button _growthConfirm;
    private Button _allCardPointOption;
    private RectTransform _fusionOverlay;
    private TMP_Text _fusionTitle;
    private TMP_Text _fusionSummary;
    private TMP_Text _fusionSelection;
    private TMP_Text _fusionOdds;
    private TMP_Text _fusionNote;
    private TMP_Text _fusionCost;
    private readonly TMP_Text[] _fusionFirstColumn = new TMP_Text[4];
    private readonly TMP_Text[] _fusionSecondColumn = new TMP_Text[4];
    private Button _fusionPrevious;
    private Button _fusionNext;
    private Button _fusionCancel;
    private Button _fusionConfirm;
    private TMP_Text _fusionCancelText;
    private readonly List<LobbyCard> _fusionPartners = new List<LobbyCard>();
    private int _fusionIndex;
    private int _fusionRosterVersion;
    private int _fusionGold;
    private bool _fusionComplete;
    private readonly Button[] _statChoices = new Button[3];
    private static readonly string[] StatNames = { "stat.attack", "stat.defense", "stat.health" };
    private LobbyCard.Stat _growthStat;
    private bool _salvaging;
    private bool _useAllCardPoint;
    private Button _detailClose;
    private OwnedSlot _inspectedSlot;
    private RectTransform _detailBounds;
    private Image _detailShade;
    private CanvasGroup _detailControls;
    private TMP_Text _detailGrade;
    private readonly DetailStatRow[] _detailRows = new DetailStatRow[3];
    private float _detailProgress;
    private bool _detailClosing;
    private bool _placeOnClose;
    private CanvasGroup _tabInput;
    private RectTransform _placementBar;
    private RectTransform _placementSafeArea;
    private RectTransform _siegePrompt;
    private Button _cancelSiege;
    private CanvasGroup _placementControls;
    private TMP_Text _placementHint;
    private Vector2 _placementViewportSize;
    private float _placementStep;
    private readonly List<LobbyCard> _availableCards = new List<LobbyCard>();
    private readonly List<PlacementSlot> _placementSlots = new List<PlacementSlot>();
    private ScrollRect _placementScroll;
    private TMP_Text _emptyPlacement;
    private int _placementVersion = -1;
    private LobbyCard _highlightedCard;
    private Image _placementGlow;

    /// <summary>가로 목록에서 재사용할 카드 그림과 선택 테두리를 보관한다.</summary>
    private sealed class PlacementSlot
    {
        public RectTransform Rect;
        public Image Border;
        public InventoryArt Art;
        public LobbyCard Card;
    }

    /// <summary>하단 탭과 교대할 전체 너비의 배치 패널에 안내, 완료 버튼과 가로 카드 목록을 만든다.</summary>
    private void BuildPlacementInventory()
    {
        _placementBar = JellyPanel("PlacementMode", _root, 0, 0, 1, 0, Lagoon);
        _placementBar.pivot = new Vector2(.5f, 0);
        _placementSafeArea = Box("SafeArea", _placementBar, 0, 0, 1, 1);
        _placementControls = _placementSafeArea.gameObject.AddComponent<CanvasGroup>();
        RectTransform strip = Box("PlacementGuide", _placementSafeArea, 0, .80f, 1, 1);
        _placementHint = Label(strip, "", .025f, .08f, .78f, .92f, 25);
        _placementHint.color = Pearl;
        RectTransform doneArea = JellyPanel(LocalizationManager.Text("common.done"), strip, .80f, .08f, .98f, .92f, Lemon);
        Button done = doneArea.gameObject.AddComponent<Button>();
        done.targetGraphic = doneArea.GetComponent<Image>();
        TMP_Text doneLabel = Label(doneArea, LocalizationManager.Text("common.done"), .06f, .08f, .94f, .92f, 27);
        doneLabel.color = Ink;
        doneLabel.fontStyle = FontStyles.Bold;
        done.onClick.AddListener(_field.CancelPlacement);
        RectTransform tray = Box("PlacementInventory", _placementSafeArea, 0, 0, 1, .80f);
        RectTransform viewport = Panel("Viewport", tray, .012f, .015f, .988f, .985f, Color.clear);
        viewport.gameObject.AddComponent<RectMask2D>();
        _placementScroll = tray.gameObject.AddComponent<ScrollRect>();
        _placementScroll.viewport = viewport;
        _placementScroll.content = Box("Cards", viewport, 0, 0, 0, 1);
        _placementScroll.content.pivot = new Vector2(0, .5f);
        _placementScroll.horizontal = true;
        _placementScroll.vertical = false;
        _placementScroll.movementType = ScrollRect.MovementType.Clamped;
        _placementScroll.scrollSensitivity = 48f;
        _placementScroll.onValueChanged.AddListener(position => BindPlacementSlots(false));
        _emptyPlacement = Label(tray, LocalizationManager.Text("inv.no_unplaced"), .05f, .25f, .95f, .75f, 28);
        _emptyPlacement.color = Pearl;
    }

    /// <summary><paramref name="safe"/> 안에 목록을 배치하고 <paramref name="canvas"/>의 중앙 기준으로 <paramref name="pageTop"/>까지 남은 영역을 전장에 전달한다.</summary>
    private void LayoutPlacementArea(Rect safe, Vector2 canvas, float pageTop)
    {
        float barHeight = safe.yMin + Mathf.Min(safe.width * .44f, safe.height * .25f);
        _placementBar.sizeDelta = new Vector2(0f, barHeight);
        _placementSafeArea.offsetMin = safe.min;
        _placementSafeArea.offsetMax = new Vector2(safe.xMax - canvas.x, 0f);
        float gap = Mathf.Min(safe.width, safe.height) * .018f;
        Rect bounds = Rect.MinMaxRect(safe.xMin + gap, barHeight + gap, safe.xMax - gap, pageTop - gap);
        bounds.center -= canvas * .5f;
        _field.SetPlacementBounds(bounds);
    }

    /// <summary>배치 중인 메인 화면에서 하단 탭을 카드 목록으로 교체하고 선택 안내를 갱신한다.</summary>
    private void RefreshBottomBar()
    {
        bool placing = _field.IsPlacing && _current == MainPage && _target == MainPage;
        _tabInput.gameObject.SetActive(!placing);
        _placementBar.gameObject.SetActive(placing);
        ShowSiegeConfirmation(placing && _field.AwaitingSiegeConfirmation);
        if (placing)
        {
            _placementHint.text = _field.GetPlacementHint();
            RefreshPlacementCards();
        }
    }

    /// <summary><paramref name="visible"/>에 따라 새 봉쇄 배치의 확인창을 열거나 닫고 배치 도구의 입력을 전환한다.</summary>
    private void ShowSiegeConfirmation(bool visible)
    {
        if (_siegePrompt == null)
        {
            if (!visible)
            {
                return;
            }
            _siegePrompt = Panel("SiegePlacementConfirmation", _root, 0, 0, 1, 1, new Color(.015f, .10f, .12f, .76f));
            RectTransform sheet = JellyPanel("Sheet", _siegePrompt, .09f, .36f, .91f, .64f, Pearl);
            Label(sheet, LocalizationManager.Text("siege.title"), .06f, .66f, .94f, .92f, 38).fontStyle = FontStyles.Bold;
            Label(sheet, LocalizationManager.Text("siege.body"), .07f, .39f, .93f, .67f, 26);
            _cancelSiege = CardButton(sheet, "Cancel", LocalizationManager.Text("common.cancel"), new Rect(.06f, .10f, .41f, .23f), 27, Mint);
            Button confirm = CardButton(sheet, "Confirm", LocalizationManager.Text("common.place"), new Rect(.53f, .10f, .41f, .23f), 27, Lemon);
            _cancelSiege.onClick.AddListener(() => _field.ResolveSiegePlacement(false));
            confirm.onClick.AddListener(() => _field.ResolveSiegePlacement(true));
            _cancelSiege.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirm };
            confirm.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = _cancelSiege };
            _siegePrompt.gameObject.SetActive(false);
        }
        if (_siegePrompt.gameObject.activeSelf == visible)
        {
            return;
        }
        _placementControls.interactable = !visible;
        _placementControls.blocksRaycasts = !visible;
        _siegePrompt.gameObject.SetActive(visible);
        if (visible)
        {
            _siegePrompt.SetAsLastSibling();
            _cancelSiege.Select();
        }
    }

    /// <summary>미배치 카드와 화면 크기에 맞춰 카드 폭을 정하고 선택한 카드가 보이도록 스크롤한다.</summary>
    private void RefreshPlacementCards()
    {
        LobbyCard selected = _field.SelectedCard;
        bool rosterChanged = _placementVersion != _field.Board.RosterVersion;
        Vector2 viewport = _placementScroll.viewport.rect.size;
        if (viewport.x <= 0f || viewport.y <= 0f || (!rosterChanged && selected == _highlightedCard && viewport == _placementViewportSize))
        {
            return;
        }
        bool resized = viewport != _placementViewportSize;
        float firstCard = _placementStep > 0f ? -_placementScroll.content.anchoredPosition.x / _placementStep : 0f;
        _placementViewportSize = viewport;
        float cardWidth = viewport.y * .94f * CardAspect;
        _placementStep = cardWidth + Mathf.Min(12f, cardWidth * .08f);
        if (rosterChanged)
        {
            _placementVersion = _field.Board.RosterVersion;
            _availableCards.Clear();
            foreach (LobbyCard card in _field.Board.Cards)
            {
                if (card.Cell < 0)
                {
                    _availableCards.Add(card);
                }
            }
        }
        float width = viewport.x;
        RectTransform content = _placementScroll.content;
        float extent = Mathf.Max(width, _availableCards.Count * _placementStep);
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, extent);
        float offset = Mathf.Clamp(firstCard * _placementStep, 0f, extent - width);
        if (selected != null && (selected != _highlightedCard || resized))
        {
            int index = _availableCards.IndexOf(selected);
            if (index >= 0)
            {
                offset = Mathf.Clamp(offset, (index + 1) * _placementStep - width, index * _placementStep);
            }
        }
        _placementScroll.StopMovement();
        content.anchoredPosition = new Vector2(-offset, 0f);
        _highlightedCard = selected;
        _emptyPlacement.gameObject.SetActive(_availableCards.Count == 0);
        BindPlacementSlots(rosterChanged);
    }

    /// <summary>보이는 카드만 슬롯에 연결하고 <paramref name="refresh"/>면 같은 카드의 능력치도 다시 표시한다.</summary>
    private void BindPlacementSlots(bool refresh)
    {
        _placementGlow = null;
        if (_placementStep <= 0f)
        {
            return;
        }
        int visible = Mathf.CeilToInt(_placementScroll.viewport.rect.width / _placementStep) + 1;
        int count = Mathf.Min(visible, _availableCards.Count);
        int first = Mathf.Clamp(Mathf.FloorToInt(-_placementScroll.content.anchoredPosition.x / _placementStep), 0, _availableCards.Count - count);
        while (_placementSlots.Count < count)
        {
            _placementSlots.Add(BuildPlacementSlot());
        }
        for (int i = count; i < _placementSlots.Count; i++)
        {
            _placementSlots[i].Rect.gameObject.SetActive(false);
        }
        // 스크롤로 한 칸 이동하면 새로 들어온 카드의 초상만 교체한다.
        for (int i = 0; i < count; i++)
        {
            int index = first + i;
            PlacementSlot slot = _placementSlots[index % count];
            slot.Rect.gameObject.SetActive(true);
            LobbyCard card = _availableCards[index];
            float height = _placementViewportSize.y * .94f;
            slot.Rect.sizeDelta = new Vector2(height * CardAspect, height);
            slot.Rect.anchoredPosition = new Vector2((index + .5f) * _placementStep, 0);
            if (refresh || slot.Card != card)
            {
                slot.Card = card;
                BindOwnedArt(slot.Art, card);
            }
            slot.Border.enabled = card == _highlightedCard;
            if (slot.Border.enabled)
            {
                _placementGlow = slot.Border;
            }
        }
    }

    /// <summary>공용 카드 원화 뒤에 밝은 금색 테두리와 번짐을 넣고 클릭을 전장 선택으로 연결한다.</summary>
    private PlacementSlot BuildPlacementSlot()
    {
        PlacementSlot slot = new PlacementSlot();
        slot.Rect = Panel("PlacementCard", _placementScroll.content, 0, .5f, 0, .5f, Color.clear);
        Button button = slot.Rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener(() => _field.SelectCard(slot.Card));
        slot.Border = JellyPanel("GoldBorder", slot.Rect, 0, 0, 1, 1, new Color32(255, 210, 55, 255)).GetComponent<Image>();
        slot.Border.raycastTarget = false;
        Outline glow = slot.Border.gameObject.AddComponent<Outline>();
        glow.effectColor = new Color32(255, 177, 27, 155);
        glow.effectDistance = new Vector2(3f, 3f);
        slot.Art = BuildOwnedArt(Box("Face", slot.Rect, .035f, .026f, .965f, .974f));
        return slot;
    }

    /// <summary>한 보유 카드의 초상, 등급, 이름, 능력치와 배치 상태를 표시한다.</summary>
    private sealed class InventoryArt
    {
        public LobbyCardPortrait Portrait;
        public readonly RawImage[] Stars = new RawImage[3];
        public TMP_Text Grade;
        public TMP_Text Name;
        public TMP_Text Stats;
        public TMP_Text Bonus;
        public TMP_Text Action;
    }

    /// <summary>능력치 행의 합계와 펼침 상태에서 읽을 산출 내역을 보관한다.</summary>
    private sealed class DetailStatRow
    {
        public RectTransform Rect;
        public RectTransform Summary;
        public TMP_Text Breakdown;
        public TMP_Text Chevron;
        public TMP_Text Total;
    }

    /// <summary>스크롤할 때 보이는 카드 한 장에 재사용하는 그림과 상세 보기 입력을 보관한다.</summary>
    private sealed class OwnedSlot
    {
        public RectTransform Rect;
        public InventoryArt Art;
        public Button Inspect;
        public CanvasGroup Visibility;
        public LobbyCard Card;
    }

    /// <summary>재사용할 태그 칩의 입력 영역과 현재 연결한 태그를 보관한다.</summary>
    private sealed class TagChip
    {
        public string Tag;
        public RectTransform Rect;
        public Image Surface;
        public TMP_Text Text;
    }

    /// <summary><paramref name="page"/> 안에 보유 카드 수와 손가락·휠로 움직이는 세로 목록을 만든다.</summary>
    private void BuildInventoryList(RectTransform page)
    {
        _inventoryTitle = Label(page, LocalizationManager.Text("inv.owned_title"), .05f, .715f, .42f, .775f, 27);
        _inventoryTitle.alignment = TextAlignmentOptions.Left;
        _inventoryTitle.fontStyle = FontStyles.Bold;
        BuildTagSearch(page);
        RectTransform scrollArea = Box("InventoryScroll", page, .035f, .018f, .98f, .626f);
        _inventoryScroll = scrollArea.gameObject.AddComponent<ScrollRect>();
        _inventoryViewport = Panel("Viewport", scrollArea, 0, 0, .962f, 1, Color.clear);
        _inventoryViewport.gameObject.AddComponent<RectMask2D>();
        _inventoryContent = Box("Content", _inventoryViewport, 0, 1, 1, 1);
        _inventoryContent.pivot = new Vector2(.5f, 1f);
        _inventoryScroll.viewport = _inventoryViewport;
        _inventoryScroll.content = _inventoryContent;
        _inventoryScroll.horizontal = false;
        _inventoryScroll.vertical = true;
        _inventoryScroll.movementType = ScrollRect.MovementType.Clamped;
        _inventoryScroll.scrollSensitivity = 42f;
        RectTransform rail = JellyPanel("Scrollbar", scrollArea, .973f, 0, 1, 1, Mint);
        RectTransform handle = JellyPanel("Handle", rail, 0, 0, 1, 1, Lagoon);
        Scrollbar scrollbar = rail.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = handle;
        scrollbar.targetGraphic = handle.GetComponent<Image>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        _inventoryScroll.verticalScrollbar = scrollbar;
        _inventoryScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        _inventoryScroll.onValueChanged.AddListener(position => RefreshInventoryList(false));
        _emptyInventory = Label(_inventoryViewport, LocalizationManager.Text("inv.no_match"), .04f, .64f, .96f, .84f, 26);
        _emptyInventory.gameObject.SetActive(false);
    }

    /// <summary><paramref name="page"/>에 검색어 입력과 가로로 스크롤하는 선택·추천 태그 칩을 구성한다.</summary>
    private void BuildTagSearch(RectTransform page)
    {
        RectTransform input = JellyPanel("TagSearch", page, .43f, .712f, .947f, .78f, Pearl);
        input.gameObject.SetActive(false);
        RectTransform area = Box("TextArea", input, .06f, .06f, .94f, .94f);
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text hint = Label(area, LocalizationManager.Text("inv.tag_search"), 0, 0, 1, 1, 24);
        hint.alignment = TextAlignmentOptions.MidlineLeft;
        hint.color = Lagoon;
        TMP_Text entry = Label(area, "", 0, 0, 1, 1, 24);
        entry.alignment = TextAlignmentOptions.MidlineLeft;
        entry.richText = false;
        entry.textWrappingMode = TextWrappingModes.NoWrap;
        _tagInput = input.gameObject.AddComponent<TMP_InputField>();
        _tagInput.targetGraphic = input.GetComponent<Image>();
        _tagInput.textViewport = area;
        _tagInput.textComponent = entry;
        _tagInput.placeholder = hint;
        _tagInput.pointSize = 26;
        _tagInput.lineType = TMP_InputField.LineType.SingleLine;
        _tagInput.onValueChanged.AddListener(OnTagQueryChanged);
        input.gameObject.SetActive(true);

        RectTransform strip = Panel("TagChips", page, .05f, .638f, .947f, .703f, Color.clear);
        strip.gameObject.AddComponent<RectMask2D>();
        _tagScroll = strip.gameObject.AddComponent<ScrollRect>();
        _tagScroll.horizontal = true;
        _tagScroll.vertical = false;
        _tagScroll.movementType = ScrollRect.MovementType.Clamped;
        _tagScroll.viewport = strip;
        _tagScroll.content = Box("Chips", strip, 0, 0, 0, 1);
        _tagScroll.content.pivot = new Vector2(0, .5f);
        _noTagMatches = Label(strip, LocalizationManager.Text("inv.no_tag"), 0, 0, 1, 1, 21);
        _noTagMatches.alignment = TextAlignmentOptions.Left;
    }

    /// <summary><paramref name="query"/>가 바뀌면 일치하는 태그의 첫 칩부터 표시한다.</summary>
    private void OnTagQueryChanged(string query)
    {
        RefreshTagChips(query);
        _tagScroll.StopMovement();
        _tagScroll.horizontalNormalizedPosition = 0f;
    }

    /// <summary>획득 순서를 따라 선택한 모든 태그와 일치하는 카드와 보유 목록의 검색 후보를 갱신한다.</summary>
    private void FilterOwnedCards()
    {
        _filteredCards.Clear();
        _availableTags.Clear();
        foreach (LobbyCard card in _field.Board.Cards)
        {
            FillTags(card, _cardTags);
            foreach (string tag in _cardTags)
            {
                if (!_availableTags.Contains(tag))
                {
                    _availableTags.Add(tag);
                }
            }
            bool matches = true;
            foreach (string selected in _selectedTags)
            {
                if (!_cardTags.Contains(selected))
                {
                    matches = false;
                    break;
                }
            }
            if (matches)
            {
                _filteredCards.Add(card);
            }
        }
        RefreshTagChips(_tagInput.text);
    }

    /// <summary>선택한 칩을 앞에 두고 <paramref name="query"/>에 맞는 보유 태그 또는 기본 상태·분류 칩을 이어 붙인다.</summary>
    private void RefreshTagChips(string query)
    {
        string term = query.Replace("#", "").Replace(" ", "").Trim();
        int count = 0;
        float offset = 0f;
        foreach (string selected in _selectedTags)
        {
            if (term.Length == 0 || selected.IndexOf(term, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ShowFilterChip(selected, true, count++, ref offset);
            }
        }
        foreach (string tag in _availableTags)
        {
            bool recommended = tag == LocalizationManager.Text("tag.unplaced") || tag == LocalizationManager.Text("tag.placed") || tag == LocalizationManager.Text("tag.unit") || tag == LocalizationManager.Text("tag.facility");
            bool matches = term.Length == 0 ? recommended : tag.IndexOf(term, System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (matches && !_selectedTags.Contains(tag))
            {
                ShowFilterChip(tag, false, count++, ref offset);
            }
        }
        for (int i = count; i < _filterChips.Count; i++)
        {
            _filterChips[i].Rect.gameObject.SetActive(false);
        }
        bool empty = term.Length > 0 && count == 0;
        _noTagMatches.gameObject.SetActive(empty);
        _tagScroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, offset);
    }

    /// <summary><paramref name="index"/>번째 칩에 <paramref name="tag"/>와 <paramref name="selected"/> 상태를 적용하고 다음 <paramref name="offset"/>을 구한다.</summary>
    private void ShowFilterChip(string tag, bool selected, int index, ref float offset)
    {
        if (index == _filterChips.Count)
        {
            _filterChips.Add(BuildTagChip(_tagScroll.content, false));
        }
        TagChip chip = _filterChips[index];
        BindTagChip(chip, tag, selected);
        float width = Mathf.Max(84f, chip.Text.GetPreferredValues(chip.Text.text).x + 36f);
        chip.Rect.anchorMin = new Vector2(0, .03f);
        chip.Rect.anchorMax = new Vector2(0, .97f);
        chip.Rect.pivot = new Vector2(0, .5f);
        chip.Rect.sizeDelta = new Vector2(width, 0);
        chip.Rect.anchoredPosition = new Vector2(offset, 0);
        offset += width + 9f;
    }

    /// <summary><paramref name="parent"/>에 칩을 만들고 <paramref name="detail"/>에 따라 상세 또는 목록 검색으로 입력을 연결한다.</summary>
    private TagChip BuildTagChip(RectTransform parent, bool detail)
    {
        TagChip chip = new TagChip();
        chip.Rect = JellyPanel("Tag", parent, 0, 0, 1, 1, Mint);
        chip.Surface = chip.Rect.GetComponent<Image>();
        chip.Text = Label(chip.Rect, "", .04f, .08f, .96f, .92f, 22);
        chip.Text.fontSize = 22;
        chip.Text.textWrappingMode = TextWrappingModes.NoWrap;
        Button button = chip.Rect.gameObject.AddComponent<Button>();
        button.targetGraphic = chip.Surface;
        button.onClick.AddListener(() => SelectTag(chip.Tag, detail));
        return chip;
    }

    /// <summary><paramref name="chip"/>에 <paramref name="tag"/>를 표시하고 <paramref name="selected"/>면 선택 색과 해제 표시를 적용한다.</summary>
    private static void BindTagChip(TagChip chip, string tag, bool selected)
    {
        chip.Tag = tag;
        chip.Rect.gameObject.SetActive(true);
        LagoonUI.Surface(chip.Surface, selected ? Lagoon : Mint);
        chip.Text.color = selected ? Pearl : Ink;
        chip.Text.text = selected ? LocalizationManager.Text("inv.tag_selected", tag) : $"#{tag}";
    }

    /// <summary><paramref name="tag"/> 칩을 목록에서는 전환하고 <paramref name="detail"/>에서 눌렀으면 상세가 닫힌 뒤 필터에 추가한다.</summary>
    private void SelectTag(string tag, bool detail)
    {
        if (detail)
        {
            _detailFilter = tag;
            CloseCardDetail(false);
            return;
        }
        if (!_selectedTags.Remove(tag))
        {
            _selectedTags.Add(tag);
        }
        ApplyInventoryFilter();
    }

    /// <summary>새 검색 조건에 맞춰 입력을 비우고 첫 번째 결과와 선택 칩부터 표시한다.</summary>
    private void ApplyInventoryFilter()
    {
        _tagInput.SetTextWithoutNotify("");
        _tagScroll.StopMovement();
        _tagScroll.horizontalNormalizedPosition = 0f;
        _inventoryScroll.StopMovement();
        _inventoryContent.anchoredPosition = Vector2.zero;
        RefreshInventoryList(true);
    }

    /// <summary>첫 표시 행을 계산하고 <paramref name="refresh"/>면 카드의 보유 정보와 목록 높이도 갱신한다.</summary>
    private void RefreshInventoryList(bool refresh)
    {
        if (refresh)
        {
            FilterOwnedCards();
        }
        Vector2 size = _inventoryViewport.rect.size;
        float width = (size.x - (InventoryColumns + 1) * InventoryGap) / InventoryColumns;
        if (width <= 0f || size.y <= 0f)
        {
            // 레이아웃이 잡히기 전에 바뀐 목록도 다음 스크롤 갱신에서 처음부터 그린다.
            _inventorySize = Vector2.zero;
            return;
        }
        int count = _filteredCards.Count;
        int rows = Mathf.CeilToInt((float)count / InventoryColumns);
        float height = width / CardAspect;
        float step = height + InventoryGap;
        bool layoutChanged = size != _inventorySize;
        if (refresh || layoutChanged)
        {
            _inventorySize = size;
            _inventoryTitle.text = _selectedTags.Count == 0 ? LocalizationManager.Text("inv.owned_count", count) : LocalizationManager.Text("inv.search_count", count);
            _emptyInventory.gameObject.SetActive(count == 0);
            float contentHeight = Mathf.Max(size.y, rows * step + InventoryGap);
            _inventoryContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
            float bottom = contentHeight - size.y;
            float offset = Mathf.Clamp(_inventoryContent.anchoredPosition.y, 0f, bottom);
            if (_revealNewestCard)
            {
                _inventoryScroll.StopMovement();
                offset = bottom;
                _revealNewestCard = false;
            }
            _inventoryContent.anchoredPosition = new Vector2(0f, offset);
        }

        int poolRows = Mathf.Min(rows, Mathf.CeilToInt(size.y / step) + 1);
        int first = Mathf.FloorToInt((_inventoryContent.anchoredPosition.y - InventoryGap) / step);
        first = Mathf.Clamp(first, 0, rows - poolRows);
        if (!refresh && !layoutChanged && first == _firstInventoryRow)
        {
            return;
        }
        _firstInventoryRow = first;
        int poolSize = Mathf.Min(count, poolRows * InventoryColumns);
        while (_ownedSlots.Count < poolSize)
        {
            _ownedSlots.Add(BuildOwnedSlot(_ownedSlots.Count));
        }
        for (int i = poolSize; i < _ownedSlots.Count; i++)
        {
            _ownedSlots[i].Rect.gameObject.SetActive(false);
        }
        // 줄 번호에 따라 슬롯을 순환시켜 한 줄 스크롤할 때 화면에 남은 배우와 애니메이션을 유지한다.
        int firstIndex = first * InventoryColumns;
        for (int i = 0; i < poolSize; i++)
        {
            int index = firstIndex + i;
            OwnedSlot slot = _ownedSlots[index % poolSize];
            slot.Rect.gameObject.SetActive(index < count);
            if (index < count)
            {
                LobbyCard owned = _filteredCards[index];
                if (refresh || layoutChanged || slot.Card != owned)
                {
                    BindInventorySlot(slot, owned, index, width);
                }
            }
        }
    }

    /// <summary><paramref name="slot"/>을 <paramref name="index"/> 위치에 <paramref name="width"/> 너비로 배치하고 <paramref name="owned"/>의 보유 정보를 표시한다.</summary>
    private void BindInventorySlot(OwnedSlot slot, LobbyCard owned, int index, float width)
    {
        int column = index % InventoryColumns;
        int row = index / InventoryColumns;
        float height = width / CardAspect;
        slot.Card = owned;
        slot.Rect.sizeDelta = new Vector2(width, height);
        slot.Rect.anchoredPosition = new Vector2(InventoryGap + column * (width + InventoryGap), -InventoryGap - row * (height + InventoryGap));
        BindOwnedArt(slot.Art, owned);
        bool inspecting = owned == _detailCard;
        slot.Visibility.alpha = inspecting ? 0f : 1f;
        if (inspecting)
        {
            _inspectedSlot = slot;
        }
    }

    /// <summary><paramref name="index"/>번째 재사용 슬롯의 입력을 현재 연결된 보유 카드에 전달한다.</summary>
    private OwnedSlot BuildOwnedSlot(int index)
    {
        OwnedSlot slot = new OwnedSlot();
        slot.Rect = Panel("Unit" + index, _inventoryContent, 0, 1, 0, 1, Color.clear);
        slot.Rect.pivot = new Vector2(0, 1);
        slot.Visibility = slot.Rect.gameObject.AddComponent<CanvasGroup>();
        slot.Inspect = slot.Rect.gameObject.AddComponent<Button>();
        slot.Inspect.targetGraphic = slot.Rect.GetComponent<Image>();
        slot.Inspect.onClick.AddListener(() => InspectCard(slot));
        RectTransform face = FitCard("Face", slot.Rect);
        slot.Art = BuildOwnedArt(face);
        CardIcon(Box("InspectIcon", face, .805f, .834f, .95f, .943f), 2);
        return slot;
    }

    /// <summary><paramref name="parent"/>에 <paramref name="name"/>의 세로형 카드를 중앙 정렬하고 원화 비율을 유지한다.</summary>
    private static RectTransform FitCard(string name, RectTransform parent)
    {
        RectTransform face = Box(name, parent, 0, 0, 1, 1);
        AspectRatioFitter fit = face.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectRatio = CardAspect;
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        return face;
    }

    /// <summary><paramref name="face"/>에 목록용 카드의 공용 프레임, 초상과 능력치 표시를 배치한다.</summary>
    private InventoryArt BuildOwnedArt(RectTransform face)
    {
        RawImage frame = face.gameObject.AddComponent<RawImage>();
        frame.texture = _cardFrame;
        frame.raycastTarget = false;
        if (_cardFrame == null)
        {
            frame.color = Lagoon;
        }
        RectTransform window = Box("PortraitWindow", face, .09f, .39f, .91f, .835f);
        RectTransform square = Box("Character", window, 0, 0, 1, 1);
        AspectRatioFitter fit = square.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectRatio = 1f;
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

        InventoryArt art = new InventoryArt();
        art.Portrait = square.gameObject.AddComponent<LobbyCardPortrait>();
        RectTransform grade = JellyPanel("Grade", face, .055f, .845f, .715f, .949f, Lagoon);
        grade.GetComponent<Image>().raycastTarget = false;
        RectTransform stars = Box("Stars", grade, .04f, .13f, .47f, .87f);
        for (int i = 0; i < art.Stars.Length; i++)
        {
            RectTransform star = Box("Star" + (i + 1), stars, i / 3f, 0, (i + 1) / 3f, 1);
            art.Stars[i] = CardIcon(star, 0);
        }
        art.Grade = Label(grade, "", .48f, .075f, .96f, .93f, 21);
        art.Grade.fontStyle = FontStyles.Bold;
        art.Grade.fontSizeMin = 9;
        art.Grade.textWrappingMode = TextWrappingModes.NoWrap;
        art.Name = Label(face, "", .075f, .246f, .925f, .354f, 30);
        art.Name.fontStyle = FontStyles.Bold;
        art.Name.color = Pearl;
        art.Name.textWrappingMode = TextWrappingModes.NoWrap;
        art.Stats = Label(face, "", .06f, .14f, .94f, .242f, 23);
        art.Stats.color = PageBackground;
        art.Stats.fontSizeMin = 10;
        art.Stats.textWrappingMode = TextWrappingModes.NoWrap;
        art.Bonus = Label(face, "", .075f, .051f, .61f, .144f, 18);
        art.Bonus.color = Lemon;
        art.Bonus.fontSizeMin = 9;
        art.Bonus.textWrappingMode = TextWrappingModes.NoWrap;
        art.Action = Label(face, "", .61f, .051f, .927f, .144f, 17);
        art.Action.color = Mint;
        art.Action.fontSizeMin = 9;
        art.Action.textWrappingMode = TextWrappingModes.NoWrap;
        return art;
    }

    /// <summary><paramref name="art"/>를 <paramref name="owned"/>에 연결해 카드에 저장된 등급, 능력치와 배치 상태를 표시한다.</summary>
    private void BindOwnedArt(InventoryArt art, LobbyCard owned)
    {
        art.Portrait.Bind(owned.Unit, _field);
        art.Name.text = LocalizationManager.Text(owned.Unit.Name);
        art.Stats.text = LocalizationManager.Text("inv.card_stats", owned.TotalAttack, owned.TotalDefense, owned.TotalHealth);
        art.Bonus.text = LocalizationManager.Text("inv.bonus", owned.BonusTotal);
        art.Grade.text = LocalizationManager.Text(owned.Grade);
        art.Grade.color = owned.HasGoldStars ? Lemon : Pearl;
        BindGradeStars(art.Stars, owned);
        art.Action.text = owned.Cell < 0 ? LocalizationManager.Text("tag.unplaced") : LocalizationManager.Text("inv.placed");
    }

    /// <summary><paramref name="stars"/>에 <paramref name="owned"/>의 등급과 일치하는 수의 은별 또는 금별을 표시한다.</summary>
    private static void BindGradeStars(RawImage[] stars, LobbyCard owned)
    {
        int starCount = owned.StarCount;
        Rect starRegion = LobbyDefenseView.CardIconRegion(owned.HasGoldStars ? 1 : 0);
        for (int i = 0; i < stars.Length; i++)
        {
            stars[i].uvRect = starRegion;
            stars[i].gameObject.SetActive(i < starCount);
        }
    }

    /// <summary><paramref name="rect"/>에 아틀라스의 <paramref name="index"/>번째 아이콘을 표시하고 입력은 카드에 전달한다.</summary>
    private RawImage CardIcon(RectTransform rect, int index)
    {
        RawImage icon = rect.gameObject.AddComponent<RawImage>();
        icon.texture = _field.CardIcons;
        icon.uvRect = LobbyDefenseView.CardIconRegion(index);
        icon.raycastTarget = false;
        icon.enabled = icon.texture != null;
        return icon;
    }

    /// <summary><paramref name="parent"/>의 <paramref name="area"/>에 <paramref name="name"/> 버튼을 만들고 <paramref name="caption"/>을 <paramref name="size"/> 크기로 <paramref name="color"/> 바탕에 표시한다.</summary>
    private Button CardButton(Transform parent, string name, string caption, Rect area, int size, Color color)
    {
        RectTransform rect = JellyPanel(name, parent, area.xMin, area.yMin, area.xMax, area.yMax, color);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        Label(rect, caption, .06f, .08f, .94f, .92f, size).fontStyle = FontStyles.Bold;
        return button;
    }

    /// <summary>캐릭터를 중앙에 크게 두고 능력치 목록과 공격 미리보기를 오가는 카드 상세를 만든다.</summary>
    private void BuildCardDetail()
    {
        RectTransform overlay = Panel("CardDetail", _root, 0, 0, 1, 1, Color.clear);
        _detailPanel = overlay.gameObject;
        _detailShade = overlay.GetComponent<Image>();
        _detailSafeArea = Box("SafeArea", overlay, 0, 0, 1, 1);
        _detailBounds = JellyPanel("DetailCard", _detailSafeArea, .025f, .016f, .975f, .984f, PageBackground);
        _detailIcons = AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardDetailIcons");
        BuildDetailHero();
        RectTransform controls = Box("Controls", _detailBounds, 0, 0, 1, 1);
        _detailControls = controls.gameObject.AddComponent<CanvasGroup>();
        RectTransform back = JellyPanel("Close", controls, .04f, .895f, .155f, .97f, Pearl);
        Image backIcon = Box("Icon", back, .12f, .11f, .88f, .89f).gameObject.AddComponent<Image>();
        backIcon.sprite = AssetManager.Instance.LoadAsset<Sprite>("LobbyCardBack");
        backIcon.preserveAspect = true;
        backIcon.raycastTarget = false;
        _detailClose = back.gameObject.AddComponent<Button>();
        _detailClose.targetGraphic = back.GetComponent<Image>();
        _detailClose.onClick.AddListener(BackFromDetail);
        RectTransform lens = JellyPanel("InspectAttack", controls, .845f, .895f, .96f, .97f, Pearl);
        RawImage lensIcon = Square(lens, .5f, .84f);
        lensIcon.texture = _field.CardIcons;
        lensIcon.uvRect = LobbyDefenseView.CardIconRegion(2);
        _inspectAttack = lens.gameObject.AddComponent<Button>();
        _inspectAttack.targetGraphic = lens.GetComponent<Image>();
        _inspectAttack.onClick.AddListener(OpenAttackPreview);

        _overview = Box("Overview", controls, 0, 0, 1, 1);
        BuildDetailStats(_overview);
        BuildGrowthButton("Salvage", LocalizationManager.Text("growth.salvage"), 3, .035f).onClick.AddListener(() => OpenGrowth(true));
        BuildGrowthButton("Upgrade", LocalizationManager.Text("growth.upgrade"), 4, .35f).onClick.AddListener(() => OpenGrowth(false));
        BuildGrowthButton("Fuse", LocalizationManager.Text("fusion.fuse"), 5, .665f).onClick.AddListener(OpenFusion);
        _detailPlace = CardButton(_overview, "Place", LocalizationManager.Text("common.place"), new Rect(.035f, .022f, .93f, .075f), 36, Lemon);
        _detailPlaceText = _detailPlace.GetComponentInChildren<TMP_Text>();
        _detailPlace.onClick.AddListener(ChangeCardPlacement);

        _attackPreview = Box("AttackPreview", controls, 0, 0, 1, 1);
        BuildCombatDetails(_attackPreview);
        _detailTags = Box("DetailTags", _attackPreview, .05f, .135f, .95f, .181f);
        Button previewBack = CardButton(_attackPreview, "PreviewBack", LocalizationManager.Text("inv.back_to_detail"), new Rect(.035f, .025f, .445f, .081f), 30, Pearl);
        previewBack.onClick.AddListener(CloseAttackPreview);
        Button replay = CardButton(_attackPreview, "ReplayAttack", LocalizationManager.Text("inv.replay"), new Rect(.50f, .025f, .465f, .081f), 30, Lemon);
        replay.onClick.AddListener(PlayPreviewAttack);
        _attackPreview.gameObject.SetActive(false);
        BuildGrowthOverlay(_detailSafeArea);
        BuildFusionOverlay(_detailSafeArea);
        _detailPanel.SetActive(false);
    }

    /// <summary>숲 프레임의 배경 위에 전신 초상을 놓고 이름과 등급은 그 아래 명판에 둔다.</summary>
    private void BuildDetailHero()
    {
        RectTransform frame = JellyPanel("Hero", _detailBounds, .019f, .478f, .981f, .989f, Mint);
        RawImage forest = Box("Forest", frame, .012f, .16f, .988f, .985f).gameObject.AddComponent<RawImage>();
        forest.texture = _cardFrame;
        forest.uvRect = new Rect(.043f, .41f, .914f, .55f);
        forest.raycastTarget = false;
        _detailPortrait = Box("Character", frame, 0f, 0f, 1f, 1f).gameObject.AddComponent<LobbyCardPortrait>();
        RectTransform plate = JellyPanel("Nameplate", frame, .012f, .014f, .988f, .162f, Lagoon);
        _detailName = Label(plate, "", .043f, .13f, .455f, .88f, 42);
        _detailName.alignment = TextAlignmentOptions.Left;
        _detailName.fontStyle = FontStyles.Bold;
        _detailName.color = Pearl;
        RectTransform stars = Box("GradeStars", plate, .465f, .17f, .619f, .83f);
        for (int i = 0; i < _detailStars.Length; i++)
        {
            RawImage star = Square(Box("Star", stars, i / 3f, 0f, (i + 1) / 3f, 1f), .5f, .95f);
            star.texture = _field.CardIcons;
            _detailStars[i] = star;
        }
        _detailGrade = Label(plate, "", .625f, .15f, .76f, .85f, 26);
        _detailGrade.alignment = TextAlignmentOptions.Left;
        _detailGrade.color = Pearl;
        RectTransform status = JellyPanel("PlacementStatus", plate, .77f, .18f, .97f, .82f, Mint);
        _detailStatus = Label(status, "", .04f, .07f, .96f, .93f, 23);
    }

    /// <summary><paramref name="parent"/>의 가로 여섯 칸 아틀라스에서 <paramref name="index"/>번 그림을 정사각형으로 배치한다.</summary>
    private void DetailIcon(RectTransform parent, int index)
    {
        RawImage icon = Square(parent, .5f, .95f);
        icon.texture = _detailIcons;
        icon.uvRect = new Rect(index / 6f, 0f, 1f / 6f, 1f);
        icon.enabled = _detailIcons != null;
    }

    /// <summary><paramref name="left"/> 위치에 <paramref name="name"/> 버튼을 만들고 <paramref name="icon"/> 그림과 <paramref name="caption"/>을 배치한다.</summary>
    private Button BuildGrowthButton(string name, string caption, int icon, float left)
    {
        RectTransform tile = JellyPanel(name, _overview, left, .111f, left + .30f, .184f, Mint);
        DetailIcon(Box("Icon", tile, .045f, .10f, .475f, .90f), icon);
        Label(tile, caption, .49f, .09f, .93f, .91f, 28).fontStyle = FontStyles.Bold;
        Button button = tile.gameObject.AddComponent<Button>();
        button.targetGraphic = tile.GetComponent<Image>();
        return button;
    }

    /// <summary>돋보기로 전환하면 같은 캐릭터의 공격 동작과 해당 장의 사거리 격자를 함께 표시한다.</summary>
    private void OpenAttackPreview()
    {
        BindCombatDetails(_detailCard);
        BindDetailTags(_detailCard);
        SetAttackPreviewVisible(true);
        _detailClose.Select();
        PlayPreviewAttack();
    }

    /// <summary>현재 유닛의 공격을 처음부터 보여 주고 다음 시연 시각을 예약한다.</summary>
    private void PlayPreviewAttack()
    {
        _detailPortrait.PlayAttack();
        _nextPreviewAttack = Time.unscaledTime + Mathf.Max(1.5f, _detailCard.Unit.AttackIntervalSeconds);
    }

    /// <summary>공격 시연을 닫고 이전에 펼쳤던 능력치와 돋보기 입력을 복원한다.</summary>
    private void CloseAttackPreview()
    {
        SetAttackPreviewVisible(false);
        _inspectAttack.Select();
    }

    /// <summary><paramref name="visible"/>에 따라 같은 크기의 전신 초상을 공격 때만 위로 옮겨 발과 장비가 명판 위에 보이게 한다.</summary>
    private void SetAttackPreviewVisible(bool visible)
    {
        RectTransform portrait = (RectTransform)_detailPortrait.transform;
        float bottom = visible ? .275f : .185f;
        float left = (1f - DetailPortraitWidth) * .5f;
        portrait.anchorMin = new Vector2(left, bottom);
        portrait.anchorMax = new Vector2(1f - left, bottom + DetailPortraitHeight);
        _overview.gameObject.SetActive(!visible);
        _inspectAttack.gameObject.SetActive(!visible);
        _attackPreview.gameObject.SetActive(visible);
    }

    /// <summary>공격 시연에서는 상세로, 기본 상세에서는 보유 목록으로 돌아간다.</summary>
    private void BackFromDetail()
    {
        if (_attackPreview.gameObject.activeSelf)
        {
            CloseAttackPreview();
            return;
        }
        CloseCardDetail(false);
    }

    /// <summary><paramref name="parent"/>의 카드 상세 위에 합성 재료 선택, 결과 비교와 확정 버튼을 배치한다.</summary>
    private void BuildFusionOverlay(RectTransform parent)
    {
        _fusionOverlay = Panel("Fusion", parent, 0, 0, 1, 1, new Color(.015f, .10f, .12f, .76f));
        RectTransform sheet = JellyPanel("Sheet", _fusionOverlay, .045f, .14f, .955f, .86f, Pearl);
        RectTransform header = JellyPanel("Header", sheet, .025f, .835f, .975f, .977f, Lagoon);
        _fusionTitle = Label(header, "", .035f, .44f, .965f, .95f, 37);
        _fusionTitle.color = Pearl;
        _fusionTitle.fontStyle = FontStyles.Bold;
        _fusionSummary = Label(header, "", .03f, .06f, .97f, .46f, 23);
        _fusionSummary.color = Mint;
        _fusionPrevious = CardButton(sheet, "Previous", LocalizationManager.Text("common.previous"), new Rect(.055f, .735f, .17f, .073f), 23, Mint);
        _fusionPrevious.onClick.AddListener(() => ChangeFusionPartner(-1));
        _fusionNext = CardButton(sheet, "Next", LocalizationManager.Text("common.next"), new Rect(.775f, .735f, .17f, .073f), 23, Mint);
        _fusionNext.onClick.AddListener(() => ChangeFusionPartner(1));
        _fusionSelection = Label(sheet, "", .23f, .735f, .77f, .808f, 26);
        RectTransform table = JellyPanel("Materials", sheet, .04f, .40f, .96f, .715f, PageBackground);
        for (int i = 0; i < _fusionFirstColumn.Length; i++)
        {
            float bottom = .747f - i * .229f;
            string row = LocalizationManager.Text("stat.header");
            if (i > 0)
            {
                row = LocalizationManager.Text(StatNames[i - 1]);
            }
            Label(table, row, .02f, bottom, .22f, bottom + .20f, 24);
            _fusionFirstColumn[i] = Label(table, "", .23f, bottom, .585f, bottom + .20f, 24);
            _fusionSecondColumn[i] = Label(table, "", .59f, bottom, .98f, bottom + .20f, 24);
        }
        _fusionFirstColumn[0].fontStyle = FontStyles.Bold;
        _fusionSecondColumn[0].fontStyle = FontStyles.Bold;
        _fusionOdds = Label(sheet, "", .045f, .299f, .955f, .395f, 26);
        _fusionNote = Label(sheet, "", .045f, .217f, .955f, .298f, 22);
        _fusionCost = Label(sheet, "", .045f, .145f, .955f, .216f, 27);
        _fusionCost.fontStyle = FontStyles.Bold;
        _fusionCancel = CardButton(sheet, "Cancel", LocalizationManager.Text("common.cancel"), new Rect(.055f, .028f, .39f, .10f), 26, Mint);
        _fusionCancel.onClick.AddListener(CloseFusion);
        _fusionCancelText = _fusionCancel.GetComponentInChildren<TMP_Text>();
        _fusionConfirm = CardButton(sheet, "Confirm", LocalizationManager.Text("fusion.confirm"), new Rect(.47f, .028f, .475f, .10f), 27, Lemon);
        _fusionConfirm.onClick.AddListener(ConfirmFusion);
        _fusionOverlay.gameObject.SetActive(false);
    }

    /// <summary>선택한 장을 첫 재료로 두고 같은 종류의 미배치 카드 중 첫 상대를 보여준다.</summary>
    private void OpenFusion()
    {
        _fusionComplete = false;
        _fusionPartners.Clear();
        _fusionIndex = 0;
        _detailControls.interactable = false;
        _detailControls.blocksRaycasts = false;
        _fusionOverlay.gameObject.SetActive(true);
        _fusionTitle.text = LocalizationManager.Text("fusion.title");
        _fusionSummary.text = LocalizationManager.Text("fusion.summary", LocalizationManager.Text(_detailCard.Unit.Name));
        _fusionPrevious.gameObject.SetActive(true);
        _fusionNext.gameObject.SetActive(true);
        _fusionConfirm.gameObject.SetActive(true);
        _fusionCancelText.text = LocalizationManager.Text("common.cancel");
        RefreshFusionPartners();
        _fusionCancel.Select();
    }

    /// <summary>배치 중이거나 다른 종류인 장을 제외하고, 현재 고른 상대가 남아 있으면 선택을 유지한다.</summary>
    private void RefreshFusionPartners()
    {
        LobbyCard selected = null;
        if (_fusionPartners.Count > 0)
        {
            selected = _fusionPartners[_fusionIndex];
        }
        _fusionPartners.Clear();
        LobbyDefenseBoard board = _field.Board;
        _fusionRosterVersion = board.RosterVersion;
        _fusionIndex = 0;
        for (int i = 0; i < board.Cards.Count; i++)
        {
            LobbyCard owned = board.Cards[i];
            if (owned != _detailCard && owned.Unit == _detailCard.Unit && owned.Cell < 0)
            {
                if (owned == selected)
                {
                    _fusionIndex = _fusionPartners.Count;
                }
                _fusionPartners.Add(owned);
            }
        }
        RefreshFusionPreview();
    }

    /// <summary>후보 중 <paramref name="offset"/>만큼 앞뒤의 상대 장으로 이동해 미리보기를 갱신한다.</summary>
    private void ChangeFusionPartner(int offset)
    {
        _fusionIndex = Mathf.Clamp(_fusionIndex + offset, 0, _fusionPartners.Count - 1);
        RefreshFusionPreview();
    }

    /// <summary>두 재료의 현재 능력치·강화량과 가능한 등급, 강화 손실, 비용을 확인 화면에 표시한다.</summary>
    private void RefreshFusionPreview()
    {
        LobbyDefenseBoard board = _field.Board;
        _fusionGold = board.Gold;
        int cost = SpendingCosts.Current.CardFusionGold;
        _fusionCost.text = LocalizationManager.Text("fusion.cost", cost, _fusionGold);
        if (_fusionGold >= cost)
        {
            _fusionCost.text += " " + LocalizationManager.Text("fusion.cost_after", _fusionGold - cost);
        }
        BindFusionMaterial(_fusionFirstColumn, _detailCard, "A");
        _fusionPrevious.interactable = _fusionIndex > 0;
        _fusionNext.interactable = _fusionIndex + 1 < _fusionPartners.Count;
        if (_fusionPartners.Count == 0)
        {
            _fusionSelection.text = LocalizationManager.Text("fusion.no_partner");
            _fusionSecondColumn[0].text = LocalizationManager.Text("fusion.material_b");
            for (int i = 1; i < _fusionSecondColumn.Length; i++)
            {
                _fusionSecondColumn[i].text = "—";
            }
            _fusionOdds.text = LocalizationManager.Text("fusion.need_partner");
            _fusionNote.text = _detailCard.Cell < 0 ? "" : LocalizationManager.Text("fusion.placed_note");
            _fusionConfirm.interactable = false;
            return;
        }
        LobbyCard partner = _fusionPartners[_fusionIndex];
        _fusionSelection.text = LocalizationManager.Text("fusion.select", _fusionIndex + 1, _fusionPartners.Count);
        BindFusionMaterial(_fusionSecondColumn, partner, "B");
        LobbyCard.FusionPreview preview = LobbyCard.PreviewFusion(_detailCard, partner);
        _fusionOdds.text = LocalizationManager.Text("fusion.odds", LocalizationManager.Text(preview.LowestGrade), LocalizationManager.Text(preview.HighestGrade));
        _fusionNote.text = LocalizationManager.Text("fusion.loss", preview.MaxAttackLoss, preview.MaxDefenseLoss, preview.MaxHealthLoss);
        string restriction = board.FusionRestriction(_detailCard, partner);
        _fusionConfirm.interactable = restriction == null;
        if (restriction != null)
        {
            _fusionCost.text += "\n" + LocalizationManager.Text(restriction);
        }
    }

    /// <summary><paramref name="column"/>에 재료 <paramref name="name"/>인 <paramref name="card"/>의 보유 순서와 최종값·강화량을 표시한다.</summary>
    private void BindFusionMaterial(TMP_Text[] column, LobbyCard card, string name)
    {
        int position = _field.Board.Save.Cards.IndexOf(card) + 1;
        column[0].text = LocalizationManager.Text("fusion.material", name, position, LocalizationManager.Text(card.Grade));
        for (int i = 1; i < column.Length; i++)
        {
            LobbyCard.Stat stat = (LobbyCard.Stat)(i - 1);
            column[i].text = LocalizationManager.Text("fusion.stat_value", card.TotalStat(stat), card.GrowthPoints(stat));
        }
    }

    /// <summary>두 재료로 한 번만 합성하고 결과 카드의 확정된 등급과 능력치, 남은 골드를 보여준다.</summary>
    private void ConfirmFusion()
    {
        if (_fusionComplete || !_fusionOverlay.gameObject.activeSelf || !_fusionConfirm.interactable)
        {
            return;
        }
        LobbyCard result = _field.FuseCards(_detailCard, _fusionPartners[_fusionIndex]);
        if (result == null)
        {
            RefreshFusionPartners();
            return;
        }
        _fusionComplete = true;
        _detailCard = result;
        BindDetailState();
        _fusionTitle.text = LocalizationManager.Text("fusion.result_title");
        _fusionSummary.text = LocalizationManager.Text("common.pair", LocalizationManager.Text(result.Unit.Name), LocalizationManager.Text(result.Grade));
        _fusionPrevious.gameObject.SetActive(false);
        _fusionNext.gameObject.SetActive(false);
        _fusionSelection.text = LocalizationManager.Text("fusion.obtained");
        _fusionFirstColumn[0].text = LocalizationManager.Text("fusion.final_stats");
        _fusionSecondColumn[0].text = LocalizationManager.Text("fusion.inherited");
        for (int i = 1; i < _fusionFirstColumn.Length; i++)
        {
            LobbyCard.Stat stat = (LobbyCard.Stat)(i - 1);
            _fusionFirstColumn[i].text = result.TotalStat(stat).ToString();
            _fusionSecondColumn[i].text = $"+{result.GrowthPoints(stat)}";
        }
        _fusionOdds.text = LocalizationManager.Text("fusion.bonus_total", result.BonusTotal, LocalizationManager.Text(result.Grade));
        _fusionNote.text = "";
        _fusionCost.text = LocalizationManager.Text("fusion.gold_left", _field.Board.Gold);
        _fusionConfirm.gameObject.SetActive(false);
        _fusionCancelText.text = LocalizationManager.Text("fusion.to_list");
        _fusionCancel.Select();
    }

    /// <summary>합성 미리보기를 취소하면 상세로, 확정한 결과를 닫으면 갱신된 보유 목록으로 돌아간다.</summary>
    private void CloseFusion()
    {
        _fusionOverlay.gameObject.SetActive(false);
        _detailControls.interactable = true;
        _detailControls.blocksRaycasts = true;
        if (_fusionComplete)
        {
            HideCardDetail();
            RefreshCatalog(1);
            return;
        }
        _detailClose.Select();
    }

    /// <summary><paramref name="parent"/> 위에 상세 입력을 가리는 분해·강화 확인 화면을 만든다.</summary>
    private void BuildGrowthOverlay(RectTransform parent)
    {
        _growthOverlay = Panel("Growth", parent, 0, 0, 1, 1, new Color(.015f, .10f, .12f, .76f));
        _growthPanel = JellyPanel("Sheet", _growthOverlay, .06f, .20f, .94f, .80f, Pearl);
        RectTransform header = JellyPanel("Header", _growthPanel, .025f, .76f, .975f, .975f, Lagoon);
        _growthTitle = Label(header, "", .06f, .46f, .94f, .92f, 39);
        _growthTitle.color = Pearl;
        _growthTitle.fontStyle = FontStyles.Bold;
        _growthCardInfo = Label(header, "", .04f, .06f, .96f, .45f, 23);
        _growthCardInfo.color = Mint;
        for (int i = 0; i < _statChoices.Length; i++)
        {
            LobbyCard.Stat stat = (LobbyCard.Stat)i;
            Button choice = CardButton(_growthPanel, stat.ToString(), LocalizationManager.Text(StatNames[i]), new Rect(.055f + i * .30f, .655f, .285f, .083f), 25, Mint);
            choice.onClick.AddListener(() => ChooseGrowthStat(stat));
            _statChoices[i] = choice;
        }
        _growthPreview = Label(_growthPanel, "", .065f, .503f, .935f, .638f, 34);
        _growthPreview.fontStyle = FontStyles.Bold;
        _salvageMaterials = Box("SalvageMaterials", _growthPanel, .09f, .35f, .91f, .499f);
        Image salvage = Box("CardPoint", _salvageMaterials, .025f, .1f, .19f, .9f).gameObject.AddComponent<Image>();
        bool shown = BindPointIcon(salvage, AssetType.CardPoint);
        _growthMaterials = Label(_salvageMaterials, "", shown ? .19f : 0, 0, 1, 1, 24);
        _upgradeMaterials = Box("UpgradeMaterials", _growthPanel, .05f, .35f, .95f, .50f);
        Label(_upgradeMaterials, LocalizationManager.Text("growth.cost", SpendingCosts.Current.CardUpgradePoint), 0, .70f, 1, 1, 22);
        _cardPointBalance = BuildPointBalance(AssetType.CardPoint, 0, .49f);
        _allCardPointBalance = BuildPointBalance(AssetType.AllCardPoint, .51f, 1);
        _allCardPointOption = CardButton(_growthPanel, "AllCardPoint", "", new Rect(.16f, .267f, .68f, .077f), 22, Mint);
        _allCardPointText = _allCardPointOption.GetComponentInChildren<TMP_Text>();
        _allCardPointOption.onClick.AddListener(ToggleAllCardPoint);
        _growthNote = Label(_growthPanel, "", .065f, .155f, .935f, .259f, 20);
        Button cancel = CardButton(_growthPanel, "Cancel", LocalizationManager.Text("common.back"), new Rect(.055f, .035f, .39f, .105f), 26, Mint);
        cancel.onClick.AddListener(CloseGrowth);
        _growthConfirm = CardButton(_growthPanel, "Confirm", "", new Rect(.47f, .035f, .475f, .105f), 27, Lemon);
        _growthConfirmText = _growthConfirm.GetComponentInChildren<TMP_Text>();
        _growthConfirm.onClick.AddListener(ConfirmGrowth);
        _growthOverlay.gameObject.SetActive(false);
    }

    /// <summary>강화 재료 <paramref name="type"/>의 아이콘과 잔액을 <paramref name="left"/>부터 <paramref name="right"/> 사이에 나란히 둔다.</summary>
    private TMP_Text BuildPointBalance(AssetType type, float left, float right)
    {
        Color tint = type == AssetType.CardPoint ? PageBackground : new Color32(255, 239, 191, 255);
        RectTransform panel = JellyPanel(type.ToString(), _upgradeMaterials, left, .04f, right, .68f, tint);
        Image icon = Box("Point", panel, .02f, .05f, .29f, .95f).gameObject.AddComponent<Image>();
        bool shown = BindPointIcon(icon, type);
        TMP_Text balance = Label(panel, "", shown ? .29f : .04f, .035f, .96f, .965f, 23);
        balance.textWrappingMode = TextWrappingModes.NoWrap;
        return balance;
    }

    /// <summary><paramref name="salvage"/>에 따라 선택한 장의 분해 또는 강화 미리보기를 연다.</summary>
    private void OpenGrowth(bool salvage)
    {
        _salvaging = salvage;
        _salvageMaterials.gameObject.SetActive(salvage);
        _upgradeMaterials.gameObject.SetActive(!salvage);
        _useAllCardPoint = false;
        _growthStat = LobbyCard.Stat.Attack;
        _detailControls.interactable = false;
        _detailControls.blocksRaycasts = false;
        _growthOverlay.gameObject.SetActive(true);
        _growthPanel.anchorMin = new Vector2(.06f, salvage ? .27f : .18f);
        _growthPanel.anchorMax = new Vector2(.94f, salvage ? .73f : .82f);
        RefreshGrowthPreview();
    }

    /// <summary>강화 대상을 <paramref name="stat"/>으로 바꾸고 비용과 전투 값을 갱신한다.</summary>
    private void ChooseGrowthStat(LobbyCard.Stat stat)
    {
        _growthStat = stat;
        RefreshGrowthPreview();
    }

    /// <summary>카드별 재료의 부족분을 공용 재료로 보충할지 전환한다.</summary>
    private void ToggleAllCardPoint()
    {
        _useAllCardPoint = !_useAllCardPoint;
        RefreshGrowthPreview();
    }

    /// <summary>선택한 장과 재료의 현재 잔액을 기준으로 확정 결과와 불가 사유를 표시한다.</summary>
    private void RefreshGrowthPreview()
    {
        LobbyCard card = _detailCard;
        LobbyDefenseBoard board = _field.Board;
        int normal = board.CardPointFor(card);
        _growthTitle.text = LocalizationManager.Text(_salvaging ? "growth.title_salvage" : "growth.title_upgrade", LocalizationManager.Text(card.Unit.Name));
        _growthCardInfo.text = LocalizationManager.Text("common.pair_wide", LocalizationManager.Text(card.Grade), LocalizationManager.Text("unit.stats", card.TotalAttack, card.TotalDefense, card.TotalHealth));
        for (int i = 0; i < _statChoices.Length; i++)
        {
            _statChoices[i].gameObject.SetActive(!_salvaging);
            LagoonUI.Surface((Image)_statChoices[i].targetGraphic, i == (int)_growthStat ? Lemon : Mint);
        }
        _allCardPointOption.gameObject.SetActive(!_salvaging && normal < SpendingCosts.Current.CardUpgradePoint);
        if (_salvaging)
        {
            string restriction = board.SalvageRestriction(card);
            _growthPreview.text = LocalizationManager.Text("growth.salvage_gain", LocalizationManager.Text(card.Unit.Name), card.SalvageCardPoint);
            _growthMaterials.text = LocalizationManager.Text("growth.salvage_change", normal, (long)normal + card.SalvageCardPoint, board.Cards.Count, board.Cards.Count - 1);
            _growthNote.text = LocalizationManager.Text(restriction == null ? "growth.salvage_note" : restriction);
            if (restriction != null)
            {
                _growthPreview.text = LocalizationManager.Text("growth.cannot_salvage");
                _growthMaterials.text = LocalizationManager.Text("growth.salvage_blocked", normal, board.Cards.Count);
            }
            _growthConfirmText.text = LocalizationManager.Text("growth.salvage_confirm");
            _growthConfirm.interactable = restriction == null;
            return;
        }
        int total = card.TotalStat(_growthStat);
        int points = card.GrowthPoints(_growthStat);
        int remaining = System.Math.Max(0, card.GrowthLimit - points);
        string statName = LocalizationManager.Text(StatNames[(int)_growthStat]);
        _growthPreview.text = remaining > 0 ? LocalizationManager.Text("growth.preview", statName, total, total + 1) : LocalizationManager.Text("growth.preview_max", statName, total);
        _growthPreview.text += "\n" + LocalizationManager.Text("growth.progress", points, card.GrowthLimit, remaining);
        string blocked = board.QuoteUpgrade(card, _growthStat, _useAllCardPoint, out int regularCost, out int allCardPointCost);
        int allCardPoint = board.Save.AllCardPoint;
        string allCardPointName = LocalizationManager.Text("currency.all_card_point");
        string cardPointName = LocalizationManager.Text("currency.card_point");
        _cardPointBalance.text = blocked == null
            ? LocalizationManager.Text("growth.materials_after", cardPointName, normal, normal - regularCost)
            : LocalizationManager.Text("growth.materials", cardPointName, normal);
        _allCardPointBalance.text = blocked == null
            ? LocalizationManager.Text("growth.materials_after", allCardPointName, allCardPoint, allCardPoint - allCardPointCost)
            : LocalizationManager.Text("growth.materials", allCardPointName, allCardPoint);
        _allCardPointText.text = LocalizationManager.Text(_useAllCardPoint ? "growth.all_card_point_off" : "growth.all_card_point_on", allCardPointName);
        _allCardPointOption.interactable = remaining > 0 && allCardPoint > 0;
        _growthNote.text = LocalizationManager.Text("growth.note");
        _growthConfirmText.text = blocked == null ? LocalizationManager.Text("growth.upgrade_confirm") : LocalizationManager.Text(blocked, allCardPointName).TrimEnd('.');
        _growthConfirm.interactable = blocked == null;
    }

    /// <summary>성장 화면을 닫고 원래 카드 상세에 입력을 돌려준다.</summary>
    private void CloseGrowth()
    {
        _growthOverlay.gameObject.SetActive(false);
        _detailControls.interactable = true;
        _detailControls.blocksRaycasts = true;
        _detailClose.Select();
    }

    /// <summary>현재 상태를 다시 검사하고 확정한 분해 또는 강화의 결과를 목록과 상세에 반영한다.</summary>
    private void ConfirmGrowth()
    {
        if (!_growthOverlay.gameObject.activeSelf || !_growthConfirm.interactable)
        {
            return;
        }
        if (_salvaging)
        {
            if (_field.SalvageCard(_detailCard))
            {
                CloseGrowth();
                HideCardDetail();
                RefreshCatalog(1);
                return;
            }
        }
        else if (_field.UpgradeCard(_detailCard, _growthStat, _useAllCardPoint))
        {
            CloseGrowth();
            BindDetailState();
            return;
        }
        RefreshGrowthPreview();
    }

    /// <summary><paramref name="controls"/>에 공격력·방어력·체력의 아이콘과 합계를 세로 목록으로 구성한다.</summary>
    private void BuildDetailStats(RectTransform controls)
    {
        RectTransform panel = Box("CardStats", controls, .035f, .198f, .965f, .465f);
        for (int i = 0; i < _detailRows.Length; i++)
        {
            LobbyCard.Stat stat = (LobbyCard.Stat)i;
            DetailStatRow row = new DetailStatRow();
            row.Rect = JellyPanel(stat.ToString(), panel, 0, 0, 1, 1, Pearl);
            row.Summary = Box("Summary", row.Rect, 0, 0, 1, 1);
            DetailIcon(Box("Icon", row.Summary, .026f, .12f, .15f, .88f), i);
            TMP_Text name = Label(row.Summary, LocalizationManager.Text(StatNames[i]), .175f, .09f, .54f, .91f, 33);
            name.fontStyle = FontStyles.Bold;
            name.alignment = TextAlignmentOptions.Left;
            row.Total = Label(row.Summary, "", .57f, .08f, .854f, .92f, 41);
            row.Total.alignment = TextAlignmentOptions.Right;
            row.Total.fontStyle = FontStyles.Bold;
            row.Chevron = Label(row.Summary, "", .88f, .09f, .965f, .91f, 33);
            row.Chevron.color = Lagoon;
            row.Breakdown = Label(row.Rect, "", .064f, .035f, .955f, .59f, 23);
            row.Breakdown.name = "Breakdown";
            row.Breakdown.alignment = TextAlignmentOptions.Left;
            row.Breakdown.color = Lagoon;
            Button toggle = row.Rect.gameObject.AddComponent<Button>();
            toggle.targetGraphic = row.Rect.GetComponent<Image>();
            toggle.onClick.AddListener(() => ToggleDetailStat(stat));
            _detailRows[i] = row;
        }
        LayoutStatRows();
    }

    /// <summary><paramref name="stat"/>의 산출 내역만 펼치고 같은 행을 다시 누르면 접는다.</summary>
    private void ToggleDetailStat(LobbyCard.Stat stat)
    {
        _expandedStat = _expandedStat == (int)stat ? -1 : (int)stat;
        LayoutStatRows();
    }

    /// <summary>펼친 행에 설명 공간을 할당하고 선택한 줄을 제외한 나머지는 합계만 표시한다.</summary>
    private void LayoutStatRows()
    {
        float top = 1f;
        for (int i = 0; i < _detailRows.Length; i++)
        {
            DetailStatRow row = _detailRows[i];
            bool expanded = i == _expandedStat;
            float height = .32f;
            if (_expandedStat >= 0)
            {
                height = expanded ? .504f : .228f;
            }
            row.Rect.anchorMin = new Vector2(0f, top - height);
            row.Rect.anchorMax = new Vector2(1f, top);
            row.Summary.anchorMin = new Vector2(0f, expanded ? .594f : 0f);
            row.Breakdown.gameObject.SetActive(expanded);
            row.Chevron.text = expanded ? "−" : "›";
            top -= height + .02f;
        }
    }

    /// <summary><paramref name="controls"/>에 캐릭터와 동시에 볼 수 있는 공격·발동 범위와 색상 범례를 놓는다.</summary>
    private void BuildCombatDetails(RectTransform controls)
    {
        RectTransform panel = JellyPanel("CombatDetails", controls, .035f, .20f, .965f, .465f, Pearl);
        RectTransform bounds = Box("GridBounds", panel, .03f, .14f, .446f, .91f);
        _rangeGrid = Box("RangeGrid", bounds, 0, 0, 1, 1);
        AspectRatioFitter aspect = _rangeGrid.gameObject.AddComponent<AspectRatioFitter>();
        aspect.aspectRatio = 1f;
        aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        _combatTitle = Label(panel, "", .48f, .63f, .968f, .88f, 31);
        _combatTitle.alignment = TextAlignmentOptions.Left;
        _combatTitle.fontStyle = FontStyles.Bold;
        _combatDescription = Label(panel, "", .48f, .29f, .968f, .62f, 23);
        _combatDescription.alignment = TextAlignmentOptions.Left;
        TMP_Text legend = Label(panel, LocalizationManager.Text("combat.legend"), .48f, .085f, .965f, .24f, 21);
        legend.alignment = TextAlignmentOptions.Left;
    }

    /// <summary><paramref name="card"/>의 사격·접촉·트랩 발동 조건과 해당 장의 효과를 표시한다.</summary>
    private void BindCombatDetails(LobbyCard card)
    {
        LobbyUnit unit = card.Unit;
        Puzzle.Core.AttackArea area = unit.Area;
        if (unit.Role == LobbyDefenseBoard.Piece.Trap)
        {
            _combatTitle.text = LocalizationManager.Text("combat.trap_title");
            _combatDescription.text = LocalizationManager.Text("combat.trap_desc", card.TotalAttack, LobbyDefenseBoard.GetStunSeconds(card), LobbyDefenseBoard.GetRechargeSeconds(card));
        }
        else if (unit.AttackIntervalFrames > 0)
        {
            _combatTitle.text = LocalizationManager.Text("combat.attack_title", AreaLabel(unit));
            _combatDescription.text = LocalizationManager.Text("combat.attack_desc", unit.AttackIntervalSeconds, card.TotalAttack);
        }
        else
        {
            _combatTitle.text = LocalizationManager.Text("combat.contact_title");
            int reflect = (int)((long)card.TotalAttack * GameDataManager.Instance.LobbyStageRules.ReflectPercent / 100);
            _combatDescription.text = reflect > 0
                ? LocalizationManager.Text("combat.reflect_desc", reflect)
                : LocalizationManager.Text("combat.block_desc");
        }
        int diameter = Mathf.Max(3, area.MaxReach * 2 + 1);
        int center = diameter / 2;
        for (int i = 0; i < diameter * diameter; i++)
        {
            if (i == _rangeCells.Count)
            {
                Image cell = Panel("Cell", _rangeGrid, 0, 0, 1, 1, Mint).GetComponent<Image>();
                cell.raycastTarget = false;
                _rangeCells.Add(cell);
            }
            int x = i % diameter;
            int y = i / diameter;
            Image tile = _rangeCells[i];
            tile.gameObject.SetActive(true);
            tile.rectTransform.anchorMin = new Vector2((x + .07f) / diameter, (y + .07f) / diameter);
            tile.rectTransform.anchorMax = new Vector2((x + .93f) / diameter, (y + .93f) / diameter);
            int distance = Mathf.Abs(x - center) + Mathf.Abs(y - center);
            // 격자는 아래에서 위로 쌓이므로 행 차이를 뒤집어 화면 위쪽을 위 방향으로 맞춘다.
            tile.color = area.Contains(x - center, center - y) ? Lagoon : PageBackground;
            if (distance == 0)
            {
                tile.color = Lemon;
            }
        }
        for (int i = diameter * diameter; i < _rangeCells.Count; i++)
        {
            _rangeCells[i].gameObject.SetActive(false);
        }
    }

    /// <summary><paramref name="card"/>의 태그를 상세에 표시해 같은 태그를 가진 보유 카드를 바로 찾게 한다.</summary>
    private void BindDetailTags(LobbyCard card)
    {
        FillTags(card, _cardTags);
        int count = _cardTags.Count;
        for (int i = 0; i < count; i++)
        {
            if (i == _detailChips.Count)
            {
                _detailChips.Add(BuildTagChip(_detailTags, true));
            }
            TagChip chip = _detailChips[i];
            BindTagChip(chip, _cardTags[i], false);
            chip.Rect.anchorMin = new Vector2((i + .013f) / count, 0);
            chip.Rect.anchorMax = new Vector2((i + .987f) / count, 1);
        }
        for (int i = count; i < _detailChips.Count; i++)
        {
            _detailChips[i].Rect.gameObject.SetActive(false);
        }
    }

    /// <summary><paramref name="stat"/> 행에 <paramref name="baseValue"/>와 <paramref name="bonus"/>, 강화 및 실제 전투 합계를 표시한다.</summary>
    private void BindDetailStat(LobbyCard.Stat stat, int baseValue, int bonus)
    {
        DetailStatRow row = _detailRows[(int)stat];
        int growth = _detailCard.GrowthPoints(stat);
        int total = _detailCard.TotalStat(stat);
        int remaining = Mathf.Max(0, _detailCard.GrowthLimit - growth);
        row.Total.text = total.ToString();
        row.Breakdown.text = LocalizationManager.Text("detail.breakdown", baseValue, bonus, growth, total) + "\n" +
            LocalizationManager.Text("detail.grade_line", LocalizationManager.Text(_detailCard.Grade), GradeBand(_detailCard), _detailCard.BonusTotal, remaining);
    }

    /// <summary>목록의 <paramref name="slot"/>을 누른 자리에서 같은 보유 카드의 상세 팝업을 확대한다.</summary>
    private void InspectCard(OwnedSlot slot)
    {
        if (_detailPanel.activeSelf)
        {
            return;
        }
        _inventoryScroll.StopMovement();
        _inspectedSlot = slot;
        _detailCard = slot.Card;
        slot.Visibility.alpha = 0f;
        CanvasGroup inventory = _pages[1].GetComponent<CanvasGroup>();
        inventory.interactable = false;
        inventory.blocksRaycasts = false;
        _tabInput.interactable = false;
        _detailPanel.SetActive(true);
        SetAttackPreviewVisible(false);
        _expandedStat = -1;
        LayoutStatRows();
        BindDetailState();
        _detailProgress = 0f;
        _detailClosing = false;
        _placeOnClose = false;
        _detailControls.interactable = false;
        ApplyDetailZoom(0f);
        if (!_motion)
        {
            UpdateCardDetail();
        }
    }

    /// <summary>상세 카드와 보유 상태를 동기화하고 확대·축소가 끝난 시점에 입력 또는 배치 동작을 연결한다.</summary>
    private void UpdateCardDetail()
    {
        bool canChangePlacement = _detailCard.Cell < 0 || _field.Board.Finished;
        if (_detailCard.Cell != _detailCell || _detailPlace.interactable != canChangePlacement)
        {
            BindDetailState();
        }
        if (_attackPreview.gameObject.activeSelf && !_detailClosing && Time.unscaledTime >= _nextPreviewAttack)
        {
            PlayPreviewAttack();
        }
        if (_fusionOverlay.gameObject.activeSelf && !_fusionComplete)
        {
            if (_fusionRosterVersion != _field.Board.RosterVersion)
            {
                RefreshFusionPartners();
            }
            else if (_fusionGold != _field.Board.Gold)
            {
                RefreshFusionPreview();
            }
        }
        float target = _detailClosing ? 0f : 1f;
        if (!_detailClosing && _detailProgress == 1f)
        {
            return;
        }
        _detailProgress = _motion ? Mathf.MoveTowards(_detailProgress, target, Time.unscaledDeltaTime / DetailZoomSeconds) : target;
        ApplyDetailZoom(Mathf.SmoothStep(0f, 1f, _detailProgress));
        if (_detailProgress != target)
        {
            return;
        }
        if (_detailClosing)
        {
            LobbyCard selected = _detailCard;
            bool place = _placeOnClose;
            HideCardDetail();
            if (place)
            {
                Place(selected);
            }
            return;
        }
        _detailControls.interactable = true;
        _detailClose.Select();
        _detailPortrait.PlaySpecial();
    }

    /// <summary><paramref name="amount"/>에 맞춰 목록 카드의 화면상 중심과 너비에서 상세 크기까지 보간한다.</summary>
    private void ApplyDetailZoom(float amount)
    {
        RectTransform overlay = _detailSafeArea;
        RectTransform source = _inspectedSlot.Rect;
        Vector2 sourceCenter = overlay.InverseTransformPoint(source.TransformPoint(source.rect.center));
        Vector2 centerAnchor = (_detailBounds.anchorMin + _detailBounds.anchorMax) * .5f;
        Vector2 endCenter = overlay.rect.min + Vector2.Scale(overlay.rect.size, centerAnchor);
        float sourceWidth = overlay.InverseTransformVector(source.TransformVector(Vector3.right * source.rect.width)).magnitude;
        float endWidth = _detailBounds.rect.width;
        float scale = endWidth > 0f ? sourceWidth / endWidth : 1f;
        _detailBounds.anchoredPosition = Vector2.Lerp(sourceCenter - endCenter, Vector2.zero, amount);
        _detailBounds.localScale = Vector3.one * Mathf.Lerp(scale, 1f, amount);
        _detailShade.color = new Color(.02f, .16f, .19f, .82f * amount);
        _detailControls.alpha = Mathf.InverseLerp(.46f, 1f, amount);
    }

    /// <summary>상세 화면에 선택 카드의 등급 구간, 보너스 합계, 기본·보너스·최종 능력치와 배치 상태를 표시한다.</summary>
    private void BindDetailState()
    {
        _detailCell = _detailCard.Cell;
        LobbyUnit unit = _detailCard.Unit;
        _detailPortrait.Bind(unit, _field);
        _detailName.text = LocalizationManager.Text(unit.Name);
        _detailGrade.text = LocalizationManager.Text(_detailCard.Grade);
        _detailGrade.color = _detailCard.HasGoldStars ? Lemon : Pearl;
        BindGradeStars(_detailStars, _detailCard);
        _detailStatus.text = _detailCell < 0 ? LocalizationManager.Text("tag.unplaced") : LocalizationManager.Text("inv.placed");
        if (_attackPreview.gameObject.activeSelf)
        {
            BindCombatDetails(_detailCard);
            BindDetailTags(_detailCard);
        }
        BindDetailStat(LobbyCard.Stat.Attack, unit.BaseAttack, _detailCard.Attack);
        BindDetailStat(LobbyCard.Stat.Defense, unit.BaseDefense, _detailCard.Defense);
        BindDetailStat(LobbyCard.Stat.Health, unit.BaseHealth, _detailCard.Health);
        _detailPlace.interactable = _detailCell < 0 || _field.Board.Finished;
        _detailPlaceText.text = LocalizationManager.Text("common.place");
        if (_detailCell >= 0)
        {
            _detailPlaceText.text = _field.Board.Finished ? LocalizationManager.Text("inv.recall") : LocalizationManager.Text("inv.recall_after");
        }
        if (_growthOverlay.gameObject.activeSelf)
        {
            RefreshGrowthPreview();
        }
    }

    /// <summary>상세에서 미배치 카드는 전장 배치로 연결하고 배치된 카드는 회수 후 같은 장의 상세를 갱신한다.</summary>
    private void ChangeCardPlacement()
    {
        if (_detailCell < 0)
        {
            CloseCardDetail(true);
            return;
        }
        if (_field.RecallCard(_detailCard))
        {
            BindDetailState();
        }
    }

    /// <summary>카드를 원래 자리로 축소한 뒤 <paramref name="place"/>가 참이면 전장 배치로 연결한다.</summary>
    private void CloseCardDetail(bool place)
    {
        _placeOnClose = place;
        _detailClosing = true;
        _detailControls.interactable = false;
        if (!_motion)
        {
            UpdateCardDetail();
        }
    }

    /// <summary>팝업을 닫고 같은 스크롤 위치의 카드와 목록 입력을 복원한다.</summary>
    private void HideCardDetail()
    {
        _growthOverlay.gameObject.SetActive(false);
        _fusionOverlay.gameObject.SetActive(false);
        _fusionPartners.Clear();
        _detailControls.blocksRaycasts = true;
        _detailPanel.SetActive(false);
        _detailCard = null;
        _inspectedSlot.Visibility.alpha = 1f;
        CanvasGroup inventory = _pages[1].GetComponent<CanvasGroup>();
        inventory.interactable = true;
        inventory.blocksRaycasts = true;
        _tabInput.interactable = true;
        _inspectedSlot.Inspect.Select();
        if (_detailFilter != null)
        {
            if (!_selectedTags.Contains(_detailFilter))
            {
                _selectedTags.Add(_detailFilter);
            }
            _detailFilter = null;
            ApplyInventoryFilter();
        }
    }

    /// <summary>도감과 카드 상세에 표시할 <paramref name="unit"/>의 공격 범위 모양과 가로×세로 칸 수를 만든다.</summary>
    private static string AreaLabel(LobbyUnit unit)
    {
        string shape = "unit.shape_diamond";
        if (unit.Area.Shape == Puzzle.Core.AttackShape.Cross)
        {
            shape = "unit.shape_cross";
        }
        else if (unit.Area.Shape == Puzzle.Core.AttackShape.Rect)
        {
            shape = unit.Area.Columns == unit.Area.Rows ? "unit.shape_square" : "unit.shape_rect";
        }
        return LocalizationManager.Text("unit.area", LocalizationManager.Text(shape), unit.Area.Columns, unit.Area.Rows);
    }

    /// <summary><paramref name="card"/>의 등급이 차지하는 뽑기 보너스 범위를 만든다. 현재 뽑기 상한을 넘은 카드는 시작점만 표시한다.</summary>
    private static string GradeBand(LobbyCard card)
    {
        LobbyUnit.GradeRule rule = card.GradeRule;
        if (card.BonusTotal > rule.BandEnd)
        {
            return LocalizationManager.Text("unit.band_over", rule.MinBonus);
        }
        if (rule.MinBonus == rule.BandEnd)
        {
            return LocalizationManager.Text("unit.band_single", rule.MinBonus);
        }
        return LocalizationManager.Text("unit.band_range", rule.MinBonus, rule.BandEnd);
    }

    /// <summary><paramref name="tags"/>에 <paramref name="card"/>의 종류·분류·전투 거리·등급·배치 상태를 표시 순서로 채운다.</summary>
    private static void FillTags(LobbyCard card, List<string> tags)
    {
        tags.Clear();
        tags.Add(LocalizationManager.Text(card.Unit.Name).Replace(" ", string.Empty));
        if (card.Unit.Role == LobbyDefenseBoard.Piece.Trap)
        {
            tags.Add(LocalizationManager.Text("tag.facility"));
        }
        else
        {
            tags.Add(LocalizationManager.Text("tag.unit"));
            tags.Add(LocalizationManager.Text(card.Unit.DistanceTag).Replace(" ", string.Empty));
        }
        tags.Add(LocalizationManager.Text(card.Grade).Replace(" ", string.Empty));
        tags.Add(LocalizationManager.Text(card.Cell < 0 ? "tag.unplaced" : "tag.placed"));
    }
}
