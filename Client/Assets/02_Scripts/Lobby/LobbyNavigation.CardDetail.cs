using System;
using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>카드 상세의 확대 전환, 능력치와 전투 시연, 배치·회수 입력을 담당한다.</summary>
internal sealed partial class LobbyNavigation
{
    private const float DetailZoomSeconds = .28f;
    private const float DetailPortraitWidth = .52f;
    private const float DetailPortraitHeight = .565f;
    [Header("카드 상세와 시연")]
    [SerializeField] private TMP_Text _combatTitle;
    [SerializeField] private TMP_Text _combatDescription;
    [SerializeField] private RectTransform _detailTags;
    [SerializeField] private RectTransform _rangeGrid;
    [SerializeField] private Image _rangePrefab;
    private readonly List<Image> _rangeCells = new List<Image>();
    [SerializeField] private GameObject _detailPanel;
    [SerializeField] private LobbyCardPortrait _detailPortrait;
    [SerializeField] private RectTransform _detailSafeArea;
    [SerializeField] private RectTransform _overview;
    [SerializeField] private RectTransform _attackPreview;
    [SerializeField] private Button _inspectAttack;
    [SerializeField] private TMP_Text _detailName;
    [SerializeField] private Rect _detailSandTipArea;
    [SerializeField] private TMP_Text _detailSand;
    [SerializeField] private TMP_Text _detailGoldenSand;
    [SerializeField] private Button _detailSandButton;
    [SerializeField] private Button _detailGoldenSandButton;
    [SerializeField] private RawImage[] _detailStars = new RawImage[4];
    [SerializeField] private TMP_Text _detailStatus;
    private int _expandedStat = -1;
    private float _nextPreviewAttack;
    private LobbyCard _detailCard;
    private int _detailCell;
    [SerializeField] private RectTransform _detailStats;
    [SerializeField] private Button _detailRecall;
    [SerializeField] private TMP_Text _detailRecallText;

    private readonly List<InventoryTagView> _detailChips = new List<InventoryTagView>();
    private string _detailFilter;

    [SerializeField] private Button _detailClose;
    private InventoryCardView _inspectedSlot;
    [SerializeField] private RectTransform _detailBounds;
    [SerializeField] private Image _detailShade;
    [SerializeField] private CanvasGroup _detailControls;
    [SerializeField] private TMP_Text _detailGrade;
    [SerializeField] private DetailStatRow[] _detailRows = new DetailStatRow[3];
    private float _detailProgress;
    private bool _detailClosing;

    /// <summary>능력치 행의 합계와 펼침 상태에서 읽을 산출 내역을 보관한다.</summary>
    [System.Serializable]
    private sealed class DetailStatRow
    {
        public RectTransform Rect;
        public RectTransform Summary;
        public TMP_Text Breakdown;
        public TMP_Text Chevron;
        public TMP_Text Total;
    }

    /// <summary>현재 카드 종류에 귀속된 별의 모래 용도를 설명한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ShowCardSandTip()
    {
        _resourceTip.Show(_detailSandButton, _cardSandTipKey, region: _detailSandTipArea);
    }

    /// <summary>현재 카드 종류에 귀속된 모래의 잔액을 표시 형식으로 읽는다.</summary>
    private string DetailSandAmount() => _field.Board.CardPointFor(_detailCard).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>모든 카드에 쓸 수 있는 황금 별의 모래 용도를 설명한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ShowGoldenSandTip()
    {
        _resourceTip.Show(_detailGoldenSandButton, _goldenSandTipKey, region: _detailSandTipArea);
    }

    /// <summary>돋보기로 전환하면 같은 캐릭터의 공격 동작과 해당 장의 사거리 격자를 함께 표시한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenAttackPreview()
    {
        BindCombatDetails(_detailCard);
        BindDetailTags(_detailCard);
        SetAttackPreviewVisible(true);
        _detailClose.Select();
        PlayPreviewAttack();
    }

    /// <summary>현재 유닛의 공격을 처음부터 보여 주고 다음 시연 시각을 예약한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void PlayPreviewAttack()
    {
        _detailPortrait.PlayAttack();
        _nextPreviewAttack = Time.unscaledTime + Mathf.Max(1.5f, _detailCard.Unit.AttackIntervalSeconds);
    }

    /// <summary>공격 시연을 닫고 이전에 펼쳤던 능력치와 돋보기 입력을 복원한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CloseAttackPreview()
    {
        SetAttackPreviewVisible(false);
        _inspectAttack.Select();
    }

    /// <summary><paramref name="visible"/>에 따라 같은 크기의 전신 초상을 공격 때만 위로 옮겨 발과 장비가 명판 위에 보이게 한다.</summary>
    private void SetAttackPreviewVisible(bool visible)
    {
        _resourceTip.Hide();
        RectTransform portrait = (RectTransform)_detailPortrait.transform;
        float bottom = visible ? .275f : .185f;
        float left = (1f - DetailPortraitWidth) * .5f;
        portrait.SetAnchors(left, bottom, 1f - left, bottom + DetailPortraitHeight);
        _overview.gameObject.SetActive(!visible);
        _inspectAttack.gameObject.SetActive(!visible);
        _attackPreview.gameObject.SetActive(visible);
    }

    /// <summary>공격 시연에서는 상세로, 기본 상세에서는 보유 목록으로 돌아간다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void BackFromDetail()
    {
        if (_attackPreview.gameObject.activeSelf)
        {
            CloseAttackPreview();
            return;
        }
        CloseCardDetail();
    }

    /// <summary><paramref name="stat"/>의 산출 내역만 펼치고 같은 행을 다시 누르면 접는다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ToggleDetailStat(string stat)
    {
        if (!int.TryParse(stat, out int index) || index < 0 || index >= _detailRows.Length)
        {
            return;
        }
        _expandedStat = _expandedStat == index ? -1 : index;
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
            row.Rect.SetAnchors(0f, top - height, 1f, top);
            row.Summary.anchorMin = new Vector2(0f, expanded ? .594f : 0f);
            row.Breakdown.gameObject.SetActive(expanded);
            row.Chevron.text = expanded ? "−" : "›";
            top -= height + .02f;
        }
    }

    /// <summary><paramref name="card"/>의 사격·접촉·트랩 발동 조건과 해당 장의 효과를 표시한다.</summary>
    private void BindCombatDetails(LobbyCard card)
    {
        LobbyUnit unit = card.Unit;
        Puzzle.Core.AttackArea area = unit.Area;
        if (unit.Role == LobbyDefenseBoard.Piece.Trap)
        {
            _combatTitle.text = LocalizationManager.Text("combat.trap_title");
            string key = unit.Effect == TrapEffect.Stun ? "combat.trap_desc" : "combat.trap_" + unit.Effect.ToString().ToLowerInvariant();
            _combatDescription.text = LocalizationManager.Text(key, LobbyDefenseBoard.TrapDamage(card),
                LobbyDefenseBoard.TrapPower(card), LobbyDefenseBoard.GetRechargeSeconds(card));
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
        BindRangeGrid(area, _rangeGrid, _rangeCells, new Rect(0f, 0f, 1f, 1f));
    }

    /// <summary><paramref name="parent"/>의 상대 영역 <paramref name="bounds"/>에 <paramref name="cells"/>를 재사용해 <paramref name="area"/>의 실제 공격 칸과 배치 칸을 표시한다.</summary>
    private void BindRangeGrid(AttackArea area, RectTransform parent, List<Image> cells, Rect bounds)
    {
        int diameter = Mathf.Max(3, area.MaxReach * 2 + 1);
        int center = diameter / 2;
        float width = bounds.width / diameter;
        float height = bounds.height / diameter;
        for (int i = 0; i < diameter * diameter; i++)
        {
            if (i == cells.Count)
            {
                cells.Add(Instantiate(_rangePrefab, parent));
            }
            int x = i % diameter;
            int y = i / diameter;
            Image tile = cells[i];
            tile.gameObject.SetActive(true);
            tile.rectTransform.SetAnchors(bounds.x + (x + .07f) * width, bounds.y + (y + .07f) * height,
                bounds.x + (x + .93f) * width, bounds.y + (y + .93f) * height);
            int distance = Mathf.Abs(x - center) + Mathf.Abs(y - center);
            // 격자는 아래에서 위로 쌓이므로 행 차이를 뒤집어 화면 위쪽을 위 방향으로 맞춘다.
            tile.color = area.Contains(x - center, center - y) ? Lagoon : PageBackground;
            if (distance == 0)
            {
                tile.color = Lemon;
            }
        }
        for (int i = diameter * diameter; i < cells.Count; i++)
        {
            cells[i].gameObject.SetActive(false);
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
                _detailChips.Add(CreateChip(_detailTags, true));
            }
            InventoryTagView chip = _detailChips[i];
            chip.Bind(_cardTags[i], false);
            chip.Rect.SetAnchors((i + .013f) / count, 0, (i + .987f) / count, 1);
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
        if (stat == LobbyCard.Stat.Attack && !_field.Board.UsesAttack(_detailCard.Unit))
        {
            remaining = 0;
        }
        row.Total.text = total.ToString();
        row.Breakdown.text = LocalizationManager.Text("detail.breakdown", baseValue, bonus, growth, total) + "\n" +
            LocalizationManager.Text("detail.grade_line", LocalizationManager.Text(_detailCard.Grade), GradeBand(_detailCard), _detailCard.BonusTotal, remaining);
    }

    /// <summary>목록의 <paramref name="slot"/>을 누른 자리에서 같은 보유 카드의 상세 팝업을 확대한다.</summary>
    internal void InspectCard(InventoryCardView slot)
    {
        if (_detailPanel.activeSelf)
        {
            return;
        }
        _inventoryScroll.StopMovement();
        _inspectedSlot = slot;
        _detailCard = slot.Card;
        slot.Visibility.alpha = 0f;
        CanvasGroup inventory = _pages[1];
        inventory.interactable = false;
        inventory.blocksRaycasts = false;
        _detailPanel.SetActive(true);
        SetAttackPreviewVisible(false);
        _expandedStat = -1;
        LayoutStatRows();
        BindDetailState();
        _detailProgress = 0f;
        _detailClosing = false;
        _detailControls.interactable = false;
        ApplyDetailZoom(0f);
        if (!_motion)
        {
            UpdateCardDetail();
        }
    }

    /// <summary>상세 카드와 보유 상태를 동기화하고 확대·축소가 끝나면 상세 또는 목록 입력을 복원한다.</summary>
    private void UpdateCardDetail()
    {
        if (_detailCard.Cell != _detailCell)
        {
            BindDetailState();
        }
        else if (_detailCell >= 0 && _detailRecall.interactable != (_field.Board.Finished && ServerProgress.CanAct))
        {
            RefreshDetailRecall();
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
            HideCardDetail();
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
        _detailSand.text = DetailSandAmount();
        LobbyUnit unit = _detailCard.Unit;
        _detailPortrait.Bind(unit, _field);
        _detailName.text = LocalizationManager.Text(unit.Name);
        _detailGrade.text = LocalizationManager.Text(_detailCard.Grade);
        _detailGrade.color = _detailCard.HasGoldStars ? Lemon : Pearl;
        InventoryCardView.BindGradeStars(_detailStars, _detailCard);
        _detailStatus.text = _detailCell < 0 ? LocalizationManager.Text("tag.unplaced") : LocalizationManager.Text("inv.placed");
        if (_attackPreview.gameObject.activeSelf)
        {
            BindCombatDetails(_detailCard);
            BindDetailTags(_detailCard);
        }
        BindDetailStat(LobbyCard.Stat.Attack, unit.BaseAttack, _detailCard.Attack);
        BindDetailStat(LobbyCard.Stat.Defense, unit.BaseDefense, _detailCard.Defense);
        BindDetailStat(LobbyCard.Stat.Health, unit.BaseHealth, _detailCard.Health);
        RefreshDetailRecall();
        if (_growthOverlay.gameObject.activeSelf)
        {
            RefreshGrowthPreview();
        }
    }

    /// <summary>배치된 카드에만 회수 버튼을 표시하고 남는 공간은 능력치 행에 사용한다.</summary>
    private void RefreshDetailRecall()
    {
        bool placed = _detailCell >= 0;
        _detailRecall.gameObject.SetActive(placed);
        Vector2 min = _detailStats.anchorMin;
        _detailStats.anchorMin = new Vector2(min.x, placed ? .111f : .022f);
        if (!placed)
        {
            return;
        }
        bool finished = _field.Board.Finished;
        _detailRecall.interactable = finished && ServerProgress.CanAct;
        string label = finished ? "inv.recall" : "inv.recall_after";
        if (finished && !ServerProgress.CanAct)
        {
            label = "card.syncing";
        }
        _detailRecallText.text = LocalizationManager.Text(label);
    }

    /// <summary>정비 중 배치된 카드를 회수하고 같은 장의 상세를 갱신한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void RecallDetailCard()
    {
        if (_detailCard != null && _detailCard.Cell >= 0 && _field.RecallCard(_detailCard))
        {
            BindDetailState();
        }
    }

    /// <summary>상세 카드를 인벤토리의 원래 자리로 축소한다.</summary>
    private void CloseCardDetail()
    {
        _resourceTip.Hide();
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
        _resourceTip.Hide();
        _growthOverlay.gameObject.SetActive(false);
        _fusionOverlay.gameObject.SetActive(false);
        _fusionPartners.Clear();
        _detailControls.blocksRaycasts = true;
        _detailPanel.SetActive(false);
        _detailCard = null;
        _inspectedSlot.Visibility.alpha = 1f;
        CanvasGroup inventory = _pages[1];
        inventory.interactable = true;
        inventory.blocksRaycasts = true;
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
}
