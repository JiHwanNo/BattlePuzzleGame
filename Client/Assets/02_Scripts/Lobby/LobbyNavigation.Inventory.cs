using System;
using System.Collections.Generic;
using System.Globalization;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>인벤토리 카드·아이템 전환, 태그 검색과 정렬, 보유·배치 목록의 슬롯 재사용을 담당한다.</summary>
internal sealed partial class LobbyNavigation
{
    private const int InventoryColumns = 3;
    private const float InventoryGap = 12f;
    private const float CardAspect = .75f;
    private readonly List<InventoryCardView> _ownedSlots = new List<InventoryCardView>();
    [Header("인벤토리")]
    [SerializeField] private GameObject _inventoryTabs;
    [SerializeField] private Button _cardsTab;
    [SerializeField] private Button _itemsTab;
    [SerializeField] private TMP_Text _cardsLabel;
    [SerializeField] private TMP_Text _itemsLabel;
    [SerializeField] private GameObject _cardsPanel;
    [SerializeField] private GameObject _itemsPanel;
    [SerializeField] private ScrollRect _sandScroll;
    [SerializeField] private TMP_Text _sandNameTemplate;
    [SerializeField] private TMP_Text _noSand;
    private readonly List<(LobbyUnit Unit, int Amount)> _sandBalances = new List<(LobbyUnit, int)>();
    private readonly List<(UIResourceAmount View, TMP_Text Name)> _sandSlots = new List<(UIResourceAmount, TMP_Text)>();
    private Vector2 _sandSize;
    private int _firstSandRow = -1;
    [SerializeField] private ScrollRect _inventoryScroll;
    [SerializeField] private RectTransform _inventoryViewport;
    [SerializeField] private RectTransform _inventoryContent;
    private Vector2 _inventorySize;
    private int _firstInventoryRow = -1;
    private bool _revealNewestCard;
    private Texture2D _cardFrame;
    [SerializeField] private RawImage _inventoryCountIcon;
    [SerializeField] private TMP_Text _inventoryCount;
    [SerializeField] private Button _sandButton;
    [SerializeField] private TMP_Text _emptyInventory;
    [SerializeField] private TMP_InputField _tagInput;
    [SerializeField] private ScrollRect _tagScroll;
    [SerializeField] private TMP_Text _noTagMatches;
    [SerializeField] private InventorySortMenu _sortMenu;
    private readonly List<string> _selectedTags = new List<string>();
    private readonly List<string> _availableTags = new List<string>();
    private readonly List<string> _cardTags = new List<string>();
    private readonly List<(LobbyCard Card, int Key, int Order)> _filteredCards = new List<(LobbyCard, int, int)>();
    private readonly List<InventoryTagView> _filterChips = new List<InventoryTagView>();

    [Header("배치 목록")]
    [SerializeField] private CanvasGroup _tabInput;
    [SerializeField] private RectTransform _placementBar;
    [SerializeField] private RectTransform _placementSafeArea;
    [SerializeField] private RectTransform _siegePrompt;
    [SerializeField] private InventoryTagView _tagPrefab;
    [SerializeField] private InventoryCardView _inventoryPrefab;
    [SerializeField] private InventoryCardView _placementPrefab;
    [SerializeField] private Button _cancelSiege;
    [SerializeField] private Button _confirmSiege;
    [SerializeField] private TMP_Text _confirmSiegeText;
    [SerializeField] private CanvasGroup _placementControls;
    [SerializeField] private TMP_Text _placementHint;
    private Vector2 _placementViewportSize;
    private float _placementStep;
    private readonly List<LobbyCard> _availableCards = new List<LobbyCard>();
    private readonly List<InventoryCardView> _placementSlots = new List<InventoryCardView>();
    [SerializeField] private ScrollRect _placementScroll;
    [SerializeField] private TMP_Text _emptyPlacement;
    private int _placementVersion = -1;
    private LobbyCard _highlightedCard;
    private Image _placementGlow;

    /// <summary>안전 영역에 목록을 배치하고 <paramref name="pageTop"/>까지 남은 영역을 전장에 전달한다.</summary>
    private void LayoutPlacementArea(float pageTop)
    {
        Rect safe = _layout.SafeArea;
        float barHeight = safe.yMin + Mathf.Min(safe.width * .44f, safe.height * .25f);
        _placementBar.sizeDelta = new Vector2(0f, barHeight);
        _layout.FitBottom(_placementSafeArea);
        float gap = Mathf.Min(safe.width, safe.height) * .018f;
        Rect bounds = Rect.MinMaxRect(safe.xMin + gap, barHeight + gap, safe.xMax - gap, pageTop - gap);
        bounds.center -= _layout.CanvasSize * .5f;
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
            _placementSlots.Add(CreateSlot(_placementScroll.content, true));
        }
        for (int i = count; i < _placementSlots.Count; i++)
        {
            _placementSlots[i].Rect.gameObject.SetActive(false);
        }
        // 스크롤로 한 칸 이동하면 새로 들어온 카드의 초상만 교체한다.
        for (int i = 0; i < count; i++)
        {
            int index = first + i;
            InventoryCardView slot = _placementSlots[index % count];
            slot.Rect.gameObject.SetActive(true);
            LobbyCard card = _availableCards[index];
            float height = _placementViewportSize.y * .94f;
            slot.Rect.SetFrame(new Vector2((index + .5f) * _placementStep, 0), new Vector2(height * CardAspect, height));
            if (refresh || slot.Card != card)
            {
                _resourceTip.HideWithin(slot.Rect);
                slot.Bind(_field, card);
                slot.TraitInfo.gameObject.SetActive(card.Unit.Trait != Puzzle.Core.UnitTrait.None);
            }
            slot.Inspect.interactable = card.RecoveryLeft(ServerProgress.Now) == 0;
            slot.Border.enabled = card == _highlightedCard;
            if (slot.Border.enabled)
            {
                _placementGlow = slot.Border;
            }
        }
    }

    /// <summary>태그와 정렬을 그대로 두고 카드 목록으로 돌아온다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenInventoryCards() => SelectInventoryPanel(false);

    /// <summary>보유한 회복약과 공용·카드별 모래를 확인한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenInventoryItems() => SelectInventoryPanel(true);

    /// <summary><paramref name="items"/>에 따라 보이는 목록만 교체하고 각 목록의 스크롤 위치를 유지한다.</summary>
    private void SelectInventoryPanel(bool items)
    {
        if (_growthMode != GrowthMode.None || _itemsPanel.activeSelf == items)
        {
            return;
        }
        _resourceTip.Hide();
        _sortMenu.CloseSortMenu();
        _inventoryScroll.StopMovement();
        _tagScroll.StopMovement();
        _sandScroll.StopMovement();
        _tagInput.DeactivateInputField();
        _cardsPanel.SetActive(!items);
        _itemsPanel.SetActive(items);
        LagoonUI.Surface(_cardsTab.image, items ? Mint : Lagoon);
        LagoonUI.Surface(_itemsTab.image, items ? Lagoon : Mint);
        _cardsLabel.color = items ? Ink : Pearl;
        _itemsLabel.color = items ? Pearl : Ink;
        if (_pages[1].gameObject.activeInHierarchy)
        {
            RefreshCatalog(1);
        }
    }

    /// <summary>아이템 탭의 황금 별의 모래 용도를 표시한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ShowSandTip() => _resourceTip.Show(_sandButton, _goldenSandTipKey);

    /// <summary>카드를 모두 분해했더라도 잔액이 있는 종류는 저장된 카드 키로 찾아 표시한다.</summary>
    private void RefreshSandBalances()
    {
        int count = 0;
        bool changed = false;
        foreach (LobbyDefenseBoard.CardPointBalance balance in _field.Board.Save.CardPoints)
        {
            if (balance.Amount <= 0 || !LobbyUnit.TryGetById(balance.UnitKey, out LobbyUnit unit))
            {
                continue;
            }
            if (count == _sandBalances.Count)
            {
                _sandBalances.Add((unit, balance.Amount));
                changed = true;
            }
            else if (_sandBalances[count].Unit != unit || _sandBalances[count].Amount != balance.Amount)
            {
                _sandBalances[count] = (unit, balance.Amount);
                changed = true;
            }
            count++;
        }
        if (count < _sandBalances.Count)
        {
            _sandBalances.RemoveRange(count, _sandBalances.Count - count);
            changed = true;
        }
        _noSand.gameObject.SetActive(count == 0);
        _sandScroll.gameObject.SetActive(count > 0);
        RefreshSandRows(changed);
    }

    /// <summary>스크롤 창에 걸치는 행만 재사용하고 <paramref name="refresh"/>일 때는 같은 자리의 잔액도 교체한다.</summary>
    private void RefreshSandRows(bool refresh)
    {
        Vector2 size = _sandScroll.viewport.rect.size;
        if (size.x <= 0f || size.y <= 0f)
        {
            _firstSandRow = -1;
            return;
        }
        RectTransform content = _sandScroll.content;
        float step = size.x / InventoryColumns * .87f;
        int rows = (_sandBalances.Count + InventoryColumns - 1) / InventoryColumns;
        int visible = Mathf.CeilToInt(size.y / step) + 1;
        if (refresh || size != _sandSize)
        {
            _sandSize = size;
            float height = Mathf.Max(size.y, rows * step);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(content.anchoredPosition.y, 0f, height - size.y));
            refresh = true;
        }
        int topRow = Mathf.FloorToInt(content.anchoredPosition.y / step);
        int first = Mathf.Clamp(topRow, 0, Mathf.Max(0, rows - visible));
        if (!refresh && first == _firstSandRow)
        {
            return;
        }
        _firstSandRow = first;
        int poolSize = Mathf.Min(visible * InventoryColumns, _sandBalances.Count);
        while (_sandSlots.Count < poolSize)
        {
            UIResourceAmount view = Instantiate(_rewardPrefab, content, false);
            TMP_Text label = Instantiate(_sandNameTemplate, view.transform, false);
            label.gameObject.SetActive(true);
            _sandSlots.Add((view, label));
        }
        _resourceTip.HideWithin(content);
        float rowHeight = step / content.rect.height;
        for (int i = 0; i < _sandSlots.Count; i++)
        {
            (UIResourceAmount view, TMP_Text label) = _sandSlots[i];
            int index = first * InventoryColumns + i;
            bool show = i < poolSize && index < _sandBalances.Count;
            view.gameObject.SetActive(show);
            if (!show)
            {
                continue;
            }
            (LobbyUnit unit, int amount) = _sandBalances[index];
            int column = index % InventoryColumns;
            float top = 1f - index / InventoryColumns * rowHeight;
            RectTransform rect = (RectTransform)view.transform;
            rect.SetAnchors((column + .05f) / InventoryColumns, top - .72f * rowHeight,
                (column + .95f) / InventoryColumns, top - .025f * rowHeight);
            BindResource(view, AssetType.CardPoint, unit.Key);
            view.SetBalance(amount);
            label.text = LocalizationManager.Text(unit.Name);
        }
    }

    /// <summary><paramref name="query"/>가 바뀌면 일치하는 태그의 첫 칩부터 표시한다.</summary>
    private void OnTagQueryChanged(string query)
    {
        RefreshTagChips(query);
        _tagScroll.StopMovement();
        _tagScroll.horizontalNormalizedPosition = 0f;
    }

    /// <summary>선택한 모든 태그와 일치하는 카드만 정렬한다. 서버 거래와 전장 배치가 참조하는 원본 순서는 유지한다.</summary>
    private void FilterOwnedCards()
    {
        _filteredCards.Clear();
        _availableTags.Clear();
        _unplacedCounts.Clear();
        Func<LobbyCard, int> keyFor = _sortMenu.Key;
        foreach (LobbyCard card in _field.Board.Cards)
        {
            if (_growthMode == GrowthMode.Fusion && card.Cell < 0)
            {
                _unplacedCounts.TryGetValue(card.Unit, out int count);
                _unplacedCounts[card.Unit] = count + 1;
            }
            bool matches = ChoosingPartner ? card.Unit == _growthCard.Unit && card.Cell < 0 : MatchesInventoryTags(card);
            if (matches)
            {
                int key = keyFor == null ? _filteredCards.Count : keyFor(card);
                _filteredCards.Add((card, key, _filteredCards.Count));
            }
        }
        if (keyFor == null)
        {
            if (_sortMenu.Descending)
            {
                _filteredCards.Reverse();
            }
        }
        else
        {
            _filteredCards.Sort(CompareInventoryCards);
        }
        RefreshTagChips(_tagInput.text);
    }

    /// <summary><paramref name="card"/>에서 검색 가능한 태그를 수집하고 선택한 태그가 모두 있는지 확인한다.</summary>
    private bool MatchesInventoryTags(LobbyCard card)
    {
        FillTags(card, _cardTags);
        foreach (string tag in _cardTags)
        {
            if (!_availableTags.Contains(tag))
            {
                _availableTags.Add(tag);
            }
        }
        foreach (string selected in _selectedTags)
        {
            if (!_cardTags.Contains(selected))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary><paramref name="left"/>와 <paramref name="right"/>의 값이 같으면 정렬 방향과 무관하게 먼저 얻은 카드를 앞에 둔다.</summary>
    private int CompareInventoryCards((LobbyCard Card, int Key, int Order) left, (LobbyCard Card, int Key, int Order) right)
    {
        int comparison = left.Key.CompareTo(right.Key);
        if (comparison == 0)
        {
            return left.Order.CompareTo(right.Order);
        }
        return _sortMenu.Descending ? -comparison : comparison;
    }

    /// <summary>선택한 칩을 앞에 두고 <paramref name="query"/>에 맞는 보유 태그 또는 기본 상태·분류 칩을 이어 붙인다.</summary>
    private void RefreshTagChips(string query)
    {
        string term = query.Replace("#", "").Replace(" ", "").Trim();
        int count = 0;
        float offset = 0f;
        if (ChoosingPartner)
        {
            ShowFilterChip(LocalizationManager.Text(_growthCard.Unit.Name), true, count++, ref offset);
            ShowFilterChip(LocalizationManager.Text("tag.unplaced"), false, count++, ref offset);
        }
        else
        {
            foreach (string selected in _selectedTags)
            {
                if (term.Length == 0 || selected.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ShowFilterChip(selected, true, count++, ref offset);
                }
            }
            foreach (string tag in _availableTags)
            {
                bool recommended = tag == LocalizationManager.Text("tag.unplaced") || tag == LocalizationManager.Text("tag.placed") || tag == LocalizationManager.Text("tag.unit") || tag == LocalizationManager.Text("tag.facility") ||
                    tag == LocalizationManager.Text("tag.injured");
                bool matches = term.Length == 0 ? recommended : tag.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                if (matches && !_selectedTags.Contains(tag))
                {
                    ShowFilterChip(tag, false, count++, ref offset);
                }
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
            _filterChips.Add(CreateChip(_tagScroll.content, false));
        }
        InventoryTagView chip = _filterChips[index];
        chip.Bind(tag, selected);
        float width = Mathf.Max(84f, chip.Text.GetPreferredValues(chip.Text.text).x + 36f);
        chip.Rect.SetAnchors(0, .03f, 0, .97f);
        chip.Rect.pivot = new Vector2(0, .5f);
        chip.Rect.SetFrame(new Vector2(offset, 0), new Vector2(width, 0));
        offset += width + 9f;
    }

    /// <summary><paramref name="parent"/>에서 재사용할 칩의 클릭을 <paramref name="detail"/>에 따라 상세 또는 목록으로 연결한다.</summary>
    private InventoryTagView CreateChip(RectTransform parent, bool detail)
    {
        InventoryTagView chip = Instantiate(_tagPrefab, parent);
        chip.Initialize(this, detail);
        return chip;
    }

    /// <summary><paramref name="tag"/> 칩을 목록에서는 전환하고 <paramref name="detail"/>에서 눌렀으면 상세가 닫힌 뒤 필터에 추가한다.</summary>
    internal void SelectTag(string tag, bool detail)
    {
        if (detail)
        {
            _detailFilter = tag;
            CloseCardDetail();
            return;
        }
        if (ChoosingPartner)
        {
            CancelSelection();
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
        ShowFirstInventoryRow();
    }

    /// <summary>태그나 정렬을 변경하면 이전 스크롤의 관성을 없애고 첫 줄부터 새 목록을 보여준다.</summary>
    private void ShowFirstInventoryRow()
    {
        _inventoryScroll.StopMovement();
        _inventoryContent.anchoredPosition = Vector2.zero;
        RefreshInventoryList(true);
    }

    /// <summary>팩 확인 후 태그가 해제된 목록에서 마지막으로 얻은 카드의 표시 행을 찾는다.</summary>
    private int NewestInventoryRow()
    {
        int newest = _filteredCards.Count - 1;
        for (int i = newest; i >= 0; i--)
        {
            if (_filteredCards[i].Order == newest)
            {
                return i / InventoryColumns;
            }
        }
        return 0;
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
            _inventoryCount.text = count.ToString(CultureInfo.InvariantCulture);
            _emptyInventory.gameObject.SetActive(count == 0);
            float contentHeight = Mathf.Max(size.y, rows * step + InventoryGap);
            _inventoryContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
            float bottom = contentHeight - size.y;
            float offset = Mathf.Clamp(_inventoryContent.anchoredPosition.y, 0f, bottom);
            if (_revealNewestCard)
            {
                _inventoryScroll.StopMovement();
                offset = Mathf.Min(bottom, NewestInventoryRow() * step);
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
            _ownedSlots.Add(CreateSlot(_inventoryContent, false));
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
            InventoryCardView slot = _ownedSlots[index % poolSize];
            slot.Rect.gameObject.SetActive(index < count);
            if (index < count)
            {
                LobbyCard owned = _filteredCards[index].Card;
                if (refresh || layoutChanged || slot.Card != owned)
                {
                    BindInventorySlot(slot, owned, index, width);
                }
            }
        }
    }

    /// <summary><paramref name="slot"/>을 <paramref name="index"/> 위치에 <paramref name="width"/> 너비로 배치하고 <paramref name="owned"/>의 보유 정보를 표시한다.</summary>
    private void BindInventorySlot(InventoryCardView slot, LobbyCard owned, int index, float width)
    {
        int column = index % InventoryColumns;
        int row = index / InventoryColumns;
        float height = width / CardAspect;
        slot.Rect.SetFrame(new Vector2(InventoryGap + column * (width + InventoryGap), -InventoryGap - row * (height + InventoryGap)), new Vector2(width, height));
        slot.Bind(_field, owned);
        bool selected = ChoosingPartner && owned == _growthCard;
        string unavailable = SelectionRestriction(owned);
        slot.Inspect.interactable = unavailable == null && !selected;
        slot.InspectIcon.gameObject.SetActive(_growthMode == GrowthMode.None);
        slot.Border.enabled = selected;
        slot.Visibility.alpha = unavailable == null ? 1f : .68f;
        if (unavailable != null)
        {
            slot.Action.text = LocalizationManager.Text(unavailable);
        }
        else if (selected)
        {
            slot.Action.text = LocalizationManager.Text("fusion.selected");
        }
        bool inspecting = owned == _detailCard;
        if (inspecting)
        {
            slot.Visibility.alpha = 0f;
            _inspectedSlot = slot;
        }
    }

    /// <summary>목록의 <paramref name="card"/>를 재료로 고를 수 없는 경우 카드에 표시할 짧은 사유를 구한다.</summary>
    private string SelectionRestriction(LobbyCard card)
    {
        if (_growthMode == GrowthMode.Upgrade)
        {
            int limit = card.GrowthLimit;
            bool canAttack = card.AttackGrowth < limit && _field.Board.UsesAttack(card.Unit);
            return canAttack || card.DefenseGrowth < limit || card.HealthGrowth < limit ? null : "growth.full";
        }
        if (_growthMode == GrowthMode.Fusion)
        {
            if (card.Cell >= 0)
            {
                return "inv.placed";
            }
            return _unplacedCounts.TryGetValue(card.Unit, out int count) && count >= 2 ? null : "fusion.no_partner";
        }
        if (Salvaging)
        {
            return _field.Board.SalvageRestriction(card) switch
            {
                "board.recall_before_salvage" => "inv.placed",
                "board.last_card" => "growth.last_card",
                "board.card_point_cap" => "growth.full",
                _ => null
            };
        }
        return null;
    }

    /// <summary>슬롯이 부족할 때만 <paramref name="parent"/>에 공용 카드를 추가하고 <paramref name="placement"/>에 맞는 프리팹을 선택한다.</summary>
    private InventoryCardView CreateSlot(RectTransform parent, bool placement)
    {
        InventoryCardView slot = Instantiate(placement ? _placementPrefab : _inventoryPrefab, parent);
        slot.Initialize(this, _cardFrame, _field.CardIcons);
        return slot;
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
            if (unit.Area.Columns == 2 && unit.Area.Rows == 2 && unit.Area.Left == 1)
            {
                shape = unit.Area.Up == 1 ? "unit.shape_upper_left" : "unit.shape_lower_left";
            }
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
        if (card.RecoveryLeft(ServerProgress.Now) > 0)
        {
            tags.Add(LocalizationManager.Text("tag.injured"));
        }
        tags.Add(LocalizationManager.Text(card.Cell < 0 ? "tag.unplaced" : "tag.placed"));
    }
}
