using System;
using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>카드 상세의 확대 전환, 능력치와 전투 시연, 체력 회복 입력을 담당한다.</summary>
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
    /// <summary>아이템 탭에서 회복량별 보유량과 도움말을 연결한다.</summary>
    [Serializable]
    private sealed class PotionItem
    {
        public Button Button;
        public TMP_Text Title;
        public TMP_Text Usage;
    }

    private static readonly int[] PotionPowers = { 10, 30, 50, 100 };
    [SerializeField] private PotionItem[] _potionItems;
    [SerializeField] private Button[] _potionChoices;
    [SerializeField] private TMP_Text[] _potionLabels;
    [SerializeField] private Image _afterHealthFill;
    private int _selectedPotion;
    private readonly int[] _shownPotions = { -1, -1, -1, -1 };
    [SerializeField] private Image _healthTrack;
    [SerializeField] private Image _healthFill;
    [SerializeField] private Image _beforeHealthFill;
    private const float HealDuration = .48f;
    private float _startHealth;
    private float _targetHealth = -1f;
    private double _healStartedAt;
    [SerializeField] private Image _traitPanel;
    [SerializeField] private TMP_Text _traitLabel;
    [SerializeField] private TMP_Text _recoveryTime;
    [SerializeField] private GameObject _treatment;
    [SerializeField] private TMP_Text _healQuestion;
    [SerializeField] private TMP_Text _healChanges;
    [SerializeField] private Button _cancelTreatment;
    [SerializeField] private Button _usePotion;
    private long _lastRecoverySecond = -1;
    private int _expandedStat = -1;
    private float _nextPreviewAttack;
    private LobbyCard _detailCard;
    private int _detailCell;
    [SerializeField] private RectTransform _detailStats;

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

    /// <summary>아이템 탭에서 <paramref name="value"/>번째 물약의 사용처를 표시한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ShowPotionTip(string value)
    {
        if (int.TryParse(value, out int index) && (uint)index < PotionPowers.Length)
        {
            _resourceTip.ShowText(_potionItems[index].Button, LocalizationManager.Text("heal.tip"), index > 0);
        }
    }

    /// <summary>잔액이 바뀐 종류의 아이템 탭과 치료 팝업을 갱신한다.</summary>
    private bool RefreshPotions()
    {
        bool changed = false;
        for (int i = 0; i < PotionPowers.Length; i++)
        {
            int power = PotionPowers[i];
            int count = _field.Board.Save.PotionCount(power);
            if (_shownPotions[i] == count)
            {
                continue;
            }
            PotionItem item = _potionItems[i];
            _shownPotions[i] = count;
            item.Title.text = $"+{power}";
            string stock = LocalizationManager.Text("heal.stock", count);
            item.Usage.text = stock;
            _potionLabels[i].text = $"+{power}\n{stock}";
            changed = true;
        }
        return changed;
    }

    /// <summary>서버 잔액 및 초 단위 체력을 갱신하고 치료한 카드의 목록과 배치 후보를 동기화한다.</summary>
    private void UpdateRecovery()
    {
        long now = ServerProgress.Now;
        bool treating = _treatment.activeSelf;
        bool changed = (treating || _itemsPanel.activeInHierarchy) && RefreshPotions();
        if (treating)
        {
            _usePotion.interactable = CanTreat(now);
        }
        if (_detailCard != null)
        {
            changed |= _targetHealth != (float)_detailCard.HealthAt(now) / _detailCard.TotalHealth;
        }
        if (_lastRecoverySecond == now && !changed)
        {
            return;
        }
        _lastRecoverySecond = now;
        if (_field.Board.FinishRecovery(now) && _field.IsPlacing)
        {
            RefreshPlacementCards();
        }
        if (_detailCard != null)
        {
            if (changed || _recoveryTime.gameObject.activeSelf)
            {
                RefreshHealthDetail();
            }
        }
        else if (_current == 1 && _growthMode == GrowthMode.None)
        {
            if (!_itemsPanel.activeSelf)
            {
                RefreshVisibleStatus(_ownedSlots, now);
            }
        }
        if (_field.IsPlacing)
        {
            RefreshVisibleStatus(_placementSlots, now);
        }
    }

    /// <summary>화면에 남은 <paramref name="slots"/>의 상태 문구를 서버 시각 <paramref name="now"/>로 갱신한다.</summary>
    private static void RefreshVisibleStatus(List<InventoryCardView> slots, long now)
    {
        foreach (InventoryCardView slot in slots)
        {
            if (slot.gameObject.activeInHierarchy && slot.Card != null)
            {
                slot.RefreshStatus(now);
            }
        }
    }

    /// <summary>상세와 치료 확인창에서 테두리 안쪽의 단색 막대 <paramref name="fill"/>만 <paramref name="ratio"/> 비율로 채운다.</summary>
    private static void DisplayHealth(Image fill, float ratio)
    {
        fill.enabled = ratio > 0f;
        fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
    }

    /// <summary>시각 <paramref name="now"/>에 선택한 종류를 사용할 수 있는 부상 카드인지 확인한다.</summary>
    private bool CanTreat(long now) =>
        ServerProgress.CanAct && _detailCard.Unit.Role != LobbyDefenseBoard.Piece.Trap &&
        (_detailCard.Cell >= 0 || _detailCard.RecoveryEndUtc > now) && _detailCard.HealthAt(now) < _detailCard.TotalHealth &&
        _field.Board.Save.PotionCount(PotionPowers[_selectedPotion]) > 0;

    /// <summary>현재 체력과 대기 시간을 표시하고 치료 팝업에는 실제 회복량과 소모 후 잔액을 함께 표시한다.</summary>
    private void RefreshHealthDetail()
    {
        long now = ServerProgress.Now;
        int left = _detailCard.RecoveryLeft(now);
        int hp = _detailCard.HealthAt(now);
        int maximum = _detailCard.TotalHealth;
        bool healing = hp < maximum && _detailCard.Unit.Role != LobbyDefenseBoard.Piece.Trap;
        float ratio = (float)hp / maximum;
        if (ratio != _targetHealth)
        {
            _detailRows[2].Total.text = $"{hp} / {maximum}";
            // 처음 연 장과 피격은 바로 표시하고 같은 장의 체력 증가만 부드럽게 채운다.
            bool animate = _motion && _targetHealth >= 0f && ratio > _targetHealth;
            _startHealth = animate ? _healthFill.rectTransform.anchorMax.x : ratio;
            _targetHealth = ratio;
            _healStartedAt = Time.unscaledTimeAsDouble;
            DisplayHealth(_healthFill, _startHealth);
        }
        if (_recoveryTime.gameObject.activeSelf != (left > 0))
        {
            LayoutDetailStats();
            if (_attackPreview.gameObject.activeSelf)
            {
                BindDetailTags(_detailCard);
            }
            _recoveryTime.gameObject.SetActive(left > 0);
        }
        _usePotion.interactable = CanTreat(now);
        if (_detailCard.Cell < 0)
        {
            _detailStatus.text = LocalizationManager.Text(healing ? "heal.recovering" : "tag.unplaced");
        }
        if (left > 0)
        {
            _recoveryTime.text = LocalizationManager.Text("heal.timer", $"{left / 60:00}:{left % 60:00}");
        }
        if (_treatment.activeSelf)
        {
            int power = PotionPowers[_selectedPotion];
            int count = _field.Board.Save.PotionCount(power);
            int gain = count > 0 ? Mathf.Min(power, maximum - hp) : 0;
            DisplayHealth(_beforeHealthFill, ratio);
            DisplayHealth(_afterHealthFill, (float)(hp + gain) / maximum);
            _healQuestion.text = LocalizationManager.Text("heal.ask", LocalizationManager.Text(_detailCard.Unit.Name), hp, hp + gain, maximum);
            if (hp == maximum)
            {
                _healChanges.text = LocalizationManager.Text("heal.full");
            }
            else if (count == 0)
            {
                _healChanges.text = LocalizationManager.Text("heal.unavailable");
            }
            else
            {
                _healChanges.text = LocalizationManager.Text("heal.count", count, count - 1);
                if (gain < power)
                {
                    _healChanges.text += "\n" + LocalizationManager.Text("heal.surplus", power - gain);
                }
            }
        }
    }

    /// <summary>서버가 확정한 회복량을 현재 표시값부터 <paramref name="now"/>의 경과 시간에 맞춰 채운다.</summary>
    private void AnimateHealth(double now)
    {
        if (_startHealth >= _targetHealth)
        {
            return;
        }
        float progress = _motion ? Mathf.Clamp01((float)(now - _healStartedAt) / HealDuration) : 1f;
        DisplayHealth(_healthFill, Mathf.SmoothStep(_startHealth, _targetHealth, progress));
        if (progress >= 1f)
        {
            _startHealth = _targetHealth;
        }
    }

    /// <summary>도감과 배치 목록에서 <paramref name="source"/>에 연결한 <paramref name="unit"/>의 특성명과 설명을 함께 표시한다.</summary>
    internal void ShowUnitTrait(Button source, LobbyUnit unit)
    {
        if (unit.Trait == UnitTrait.None)
        {
            return;
        }
        string title = LocalizationManager.Text(unit.Name + ".trait");
        _resourceTip.ShowText(source, title + "\n" + LocalizationManager.Text(unit.Name + ".hint"), false);
    }

    /// <summary>선택한 장의 즉시 치료를 확인하고 남는 회복약 수를 미리 보여준다.</summary>
    private void OpenTreatment()
    {
        if (_detailCard == null || _detailClosing || _detailCard.Unit.Role == LobbyDefenseBoard.Piece.Trap)
        {
            return;
        }
        _resourceTip.Hide();
        RefreshPotions();
        _treatment.SetActive(true);
        _selectedPotion = 0;
        for (int i = 0; i < PotionPowers.Length; i++)
        {
            if (_field.Board.Save.PotionCount(PotionPowers[i]) > 0)
            {
                _selectedPotion = i;
                break;
            }
        }
        UpdatePotionSelection();
        _cancelTreatment.Select();
    }

    /// <summary><paramref name="value"/>번째 회복약을 골라 실제 소모 전의 체력과 보유량을 비교한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void SelectPotion(string value)
    {
        if (!_treatment.activeSelf || !int.TryParse(value, out int index) || (uint)index >= PotionPowers.Length)
        {
            return;
        }
        _selectedPotion = index;
        UpdatePotionSelection();
    }

    /// <summary>선택한 물약에 강조색을 적용하고 치료할 수 있는 수치를 계산한다.</summary>
    private void UpdatePotionSelection()
    {
        for (int i = 0; i < _potionChoices.Length; i++)
        {
            LagoonUI.Surface(_potionChoices[i].image, i == _selectedPotion ? Lemon : new Color32(220, 245, 206, 255));
        }
        RefreshHealthDetail();
    }

    /// <summary>회복약을 사용하지 않고 카드로 돌아간다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CancelTreatment()
    {
        _treatment.SetActive(false);
        _detailClose.Select();
    }

    /// <summary>한 장의 치료를 요청하고 잔량과 체력은 서버가 확정한 뒤에 갱신한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ConfirmTreatment()
    {
        if (!_treatment.activeSelf || _detailCard == null || !CanTreat(ServerProgress.Now))
        {
            return;
        }
        int index = _field.Board.Save.Cards.IndexOf(_detailCard);
        CancelTreatment();
        if (index >= 0)
        {
            ServerProgress.Send("heal", index, PotionPowers[_selectedPotion]);
        }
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

    /// <summary>상세 초상을 누르면 특수 동작을, 돋보기 안에서는 공격을 다시 보여 준다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void PlayDetailAction()
    {
        if (_detailClosing || _detailProgress < 1f)
        {
            return;
        }
        if (_attackPreview.gameObject.activeSelf)
        {
            PlayPreviewAttack();
            return;
        }
        _detailPortrait.PlaySpecial(portraitClick: true);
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
        if (_treatment.activeSelf)
        {
            CancelTreatment();
            return;
        }
        if (_attackPreview.gameObject.activeSelf)
        {
            CloseAttackPreview();
            return;
        }
        CloseCardDetail();
    }

    /// <summary><paramref name="stat"/>이 유닛의 체력이면 치료 창을 열고 그 외에는 산출 내역을 펼치거나 접는다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ToggleDetailStat(string stat)
    {
        if (!int.TryParse(stat, out int index) || index < 0 || index >= _detailRows.Length)
        {
            return;
        }
        if (index == (int)LobbyCard.Stat.Health && _detailCard.Unit.Role != LobbyDefenseBoard.Piece.Trap)
        {
            OpenTreatment();
            return;
        }
        _expandedStat = _expandedStat == index ? -1 : index;
        LayoutStatRows();
    }

    /// <summary>펼친 행에 설명 공간을 할당하고 선택한 줄을 제외한 나머지는 합계만 표시한다.</summary>
    private void LayoutStatRows()
    {
        bool expandedStat = _expandedStat >= 0 && _expandedStat < 2;
        for (int i = 0; i < _detailRows.Length; i++)
        {
            DetailStatRow row = _detailRows[i];
            bool expanded = i == _expandedStat;
            if (i == 2)
            {
                row.Rect.SetAnchors(0f, 0f, 1f, expandedStat ? .43f : .55f);
            }
            else
            {
                float split = expandedStat ? (_expandedStat == 0 ? .665f : .335f) : .5f;
                row.Rect.SetAnchors(i == 0 ? 0f : split + .011f, expandedStat ? .475f : .61f,
                    i == 0 ? split - .011f : 1f, 1f);
            }
            row.Summary.anchorMin = new Vector2(0f, expanded ? .594f : 0f);
            row.Breakdown.gameObject.SetActive(expanded);
            row.Chevron.text = expanded ? "−" : "›";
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
        if (stat != LobbyCard.Stat.Health)
        {
            row.Total.text = total.ToString();
        }
        int applied = total - baseValue - growth;
        string breakdown = stat == LobbyCard.Stat.Attack && bonus != applied
            ? LocalizationManager.Text("detail.attack_scaled", baseValue, bonus, applied, growth, total)
            : LocalizationManager.Text("detail.breakdown", baseValue, bonus, growth, total);
        row.Breakdown.text = breakdown + "\n" +
            LocalizationManager.Text("detail.grade_line", LocalizationManager.Text(_detailCard.Grade), GradeBand(_detailCard), _detailCard.BonusTotal, remaining);
    }

    /// <summary>목록의 <paramref name="slot"/>으로 작업할 카드를 선택하거나 일반 목록에서 상세 팝업을 확대한다.</summary>
    internal void InspectCard(InventoryCardView slot)
    {
        if (_detailPanel.activeSelf || !slot.Inspect.interactable)
        {
            return;
        }
        _inventoryScroll.StopMovement();
        if (_growthMode != GrowthMode.None)
        {
            PickGrowthCard(slot.Card);
            return;
        }
        _inspectedSlot = slot;
        _detailCard = slot.Card;
        _targetHealth = -1f;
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
        AnimateHealth(Time.unscaledTimeAsDouble);
        if (_detailCard.Cell != _detailCell)
        {
            BindDetailState();
        }
        if (_attackPreview.gameObject.activeSelf && !_detailClosing && Time.unscaledTime >= _nextPreviewAttack)
        {
            PlayPreviewAttack();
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
        _detailSand.text = LocalizationManager.Text("inv.sand_balance", LocalizationManager.Text(_detailCard.Unit.Name), DetailSandAmount());
        LobbyUnit unit = _detailCard.Unit;
        _detailPortrait.Bind(unit, _field);
        _detailName.text = LocalizationManager.Text(unit.Name);
        _traitPanel.gameObject.SetActive(unit.Trait != UnitTrait.None);
        if (unit.Trait != UnitTrait.None)
        {
            _traitLabel.text = LocalizationManager.Text("trait.caption", LocalizationManager.Text(unit.Name + ".trait")) + "\n" + LocalizationManager.Text(unit.Name + ".hint");
        }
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
        LayoutDetailStats();
        RefreshHealthDetail();
    }

    /// <summary>자연 회복 중일 때만 하단에 남은 시간 한 줄을 비워 둔다.</summary>
    private void LayoutDetailStats()
    {
        Vector2 min = _detailStats.anchorMin;
        float bottom = _detailCard.RecoveryLeft(ServerProgress.Now) > 0 ? .194f : .148f;
        _detailStats.anchorMin = new Vector2(min.x, bottom);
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
        _treatment.SetActive(false);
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
