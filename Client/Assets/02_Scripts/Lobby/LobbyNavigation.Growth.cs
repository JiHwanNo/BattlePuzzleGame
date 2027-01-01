using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>카드 분해·강화·합성의 재료 선택과 미리보기, 확정 처리를 담당한다.</summary>
internal sealed partial class LobbyNavigation
{
    /// <summary>보유 카드 한 장을 눌렀을 때 실행할 동작을 구분한다.</summary>
    private enum GrowthMode
    {
        None,
        Salvage,
        Upgrade,
        Fusion
    }

    [Header("인벤토리 카드 선택")]
    [SerializeField] private RectTransform _inventoryHeader;
    [SerializeField] private RectTransform _selectionHeader;
    [SerializeField] private RawImage _selectionIcon;
    [SerializeField] private TMP_Text _selectionTitle;
    [SerializeField] private TMP_Text _selectionHint;
    [SerializeField] private TMP_Text _selectionBack;
    [SerializeField] private Image _selectionBackFace;
    private GrowthMode _growthMode;
    private bool _savingGrowth;
    private LobbyCard _pendingFusion;
    private int _beforeUpgrade;

    /// <summary>서버의 성공 응답을 받기 전까지 결과와 예측 잔액을 표시하지 않는다.</summary>
    private void WaitForGrowth(int before, LobbyCard fusion)
    {
        _savingGrowth = true;
        _beforeUpgrade = before;
        _pendingFusion = fusion;
        Button confirm = fusion == null ? _growthConfirm : _fusionConfirm;
        confirm.interactable = false;
        TMP_Text label = fusion == null ? _growthConfirmText : _fusionConfirmText;
        label.text = LocalizationManager.Text("growth.sending");
    }

    /// <summary>지연이나 재시도 중에는 기존 미리보기를 유지하고 거절 시 공용 로비 복구를 기다린다.</summary>
    private void CompleteGrowth()
    {
        if (ServerProgress.SavingGrowth || ServerProgress.Failed || ServerProgress.NeedsReload)
        {
            return;
        }
        _savingGrowth = false;
        if (_pendingFusion == null)
        {
            ShowGrowthResult(_beforeUpgrade);
            return;
        }
        ShowFusionResult(_pendingFusion);
        _pendingFusion = null;
    }
    private LobbyCard _growthCard;
    private LobbyCard _fusionPartner;
    private readonly Dictionary<LobbyUnit, int> _fusionCounts = new Dictionary<LobbyUnit, int>();
    private string _originalQuery;
    private float _originalOffset;
    private bool ChoosingPartner => _growthMode == GrowthMode.Fusion && _growthCard != null;

    [Header("분해와 강화")]
    [SerializeField] private LobbyCardPortrait _growthPortrait;
    [SerializeField] private Button[] _statChoices = new Button[3];
    [SerializeField] private TMP_Text[] _statValues = new TMP_Text[3];
    [SerializeField] private RectTransform _growthOverlay;
    [SerializeField] private RectTransform _growthPanel;
    [SerializeField] private TMP_Text _growthTitle;
    [SerializeField] private TMP_Text _growthCardInfo;
    [SerializeField] private RectTransform _salvageMaterials;
    [SerializeField] private UIResourceAmount _salvageCards;
    [SerializeField] private UIResourceAmount _salvageSand;
    [SerializeField] private RectTransform _upgradeMaterials;
    [SerializeField] private UIResourceAmount _upgradeSand;
    [SerializeField] private UIResourceAmount _upgradeGoldenSand;
    [SerializeField] private TMP_Text _growthNote;
    [SerializeField] private TMP_Text _growthConfirmText;
    [SerializeField] private TMP_Text _allCardPointText;
    [SerializeField] private Button _growthConfirm;
    [SerializeField] private Button _allCardPointOption;

    [Header("합성")]
    [SerializeField] private RectTransform _fusionOverlay;
    [SerializeField] private RectTransform _fusionPanel;
    [SerializeField] private TMP_Text _fusionTitle;
    [SerializeField] private TMP_Text _fusionSummary;
    [SerializeField] private TMP_Text _fusionSelection;
    [SerializeField] private TMP_Text _fusionOdds;
    [SerializeField] private TMP_Text _fusionNote;
    [SerializeField] private UIResourceAmount _fusionCardCount;
    [SerializeField] private UIResourceAmount _fusionGoldAmount;
    [SerializeField] private TMP_Text[] _fusionFirstColumn = new TMP_Text[4];
    [SerializeField] private TMP_Text[] _fusionSecondColumn = new TMP_Text[4];
    [SerializeField] private LobbyCardPortrait _firstPortrait;
    [SerializeField] private LobbyCardPortrait _secondPortrait;
    [SerializeField] private Button _fusionCancel;
    [SerializeField] private Button _fusionConfirm;
    [SerializeField] private TMP_Text _fusionConfirmText;
    [SerializeField] private TMP_Text _fusionCancelText;
    [SerializeField] private Image _growthHeader;
    [SerializeField] private Image _fusionHeader;
    [SerializeField] private Button _growthCancel;
    [SerializeField] private TMP_Text _growthCancelText;
    [SerializeField] private Sprite _growthOkSprite;
    [SerializeField] private TMP_Text _growthBalanceTitle;
    [SerializeField] private Sprite _growthCreamSprite;
    [SerializeField] private Sprite _growthSelectedSprite;
    [SerializeField] private Sprite _growthWarningSprite;
    [SerializeField] private Sprite _growthDisabledSprite;
    private static readonly Color GrowthInk = new Color32(87, 49, 25, 255);
    private static readonly Color GrowthWarning = new Color32(172, 47, 38, 255);
    private static readonly Color GrowthSuccess = new Color32(10, 100, 84, 255);

    private bool _growthComplete;
    private bool _growthAllowed;
    private bool _fusionAllowed;
    private ulong _fusionGold;
    private int _warningMask;
    private double _warningReadyAt;

    /// <summary>합성 재료 A와 B 또는 분해할 카드가 전장에 남아 있는지 구별한다.</summary>
    private int PlacedMaterials()
    {
        int mask = _growthCard != null && _growthCard.Cell >= 0 ? 1 : 0;
        if (ChoosingPartner && _fusionPartner != null && _fusionPartner.Cell >= 0)
        {
            mask |= 2;
        }
        return mask;
    }

    /// <summary>배치된 장을 소비하기 전에 같은 팝업을 경고 단계로 바꾸고 연속 입력을 차단한다.</summary>
    private bool AwaitPlacementWarning()
    {
        int placed = PlacedMaterials();
        if (placed == 0)
        {
            return false;
        }
        if (_warningMask == placed)
        {
            return Time.unscaledTimeAsDouble < _warningReadyAt;
        }
        _warningMask = placed;
        _warningReadyAt = Time.unscaledTimeAsDouble + .5d;
        RefreshOpenPreview();
        if (ChoosingPartner)
        {
            _fusionCancel.Select();
        }
        else
        {
            _growthCancel.Select();
        }
        return true;
    }
    private bool _fusionComplete;
    private static readonly string[] StatNames = { "stat.attack", "stat.defense", "stat.health" };
    private LobbyCard.Stat _growthStat;
    private bool Salvaging => _growthMode == GrowthMode.Salvage;
    private bool _useAllCardPoint;

    /// <summary>목록에서 분해할 카드 한 장을 고른다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenSalvage() => BeginSelection(GrowthMode.Salvage);

    /// <summary>목록에서 강화할 카드 한 장을 고른다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenUpgrade() => BeginSelection(GrowthMode.Upgrade);

    /// <summary>목록에서 합성에 쓸 두 장을 차례로 고른다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenFusion() => BeginSelection(GrowthMode.Fusion);

    /// <summary>목록 상단을 <paramref name="mode"/>의 선택 안내로 바꾸고 현재 위치에서 선택 가능 여부를 표시한다.</summary>
    private void BeginSelection(GrowthMode mode)
    {
        _resourceTip.Hide();
        _sortMenu.CloseSortMenu();
        _inventoryScroll.StopMovement();
        _warningMask = 0;
        _growthMode = mode;
        _inventoryTabs.SetActive(false);
        _inventoryHeader.gameObject.SetActive(false);
        _selectionHeader.gameObject.SetActive(true);
        _selectionIcon.uvRect = new Rect(((int)mode + 2) / 6f, 0f, 1f / 6f, 1f);
        RefreshSelectionHeader();
        RefreshInventoryList(true);
    }

    /// <summary>첫 재료가 있는지에 따라 안내와 취소 버튼의 동작을 구분한다.</summary>
    private void RefreshSelectionHeader()
    {
        (string title, string hint) = _growthMode switch
        {
            GrowthMode.Salvage => ("growth.salvage", "growth.pick_salvage"),
            GrowthMode.Upgrade => ("growth.upgrade", "growth.pick_upgrade"),
            _ when ChoosingPartner => ("fusion.pick_second", "fusion.second_hint"),
            _ => ("fusion.pick_first", "fusion.first_hint")
        };
        _selectionTitle.text = LocalizationManager.Text(title);
        _selectionHint.text = LocalizationManager.Text(hint);
        _selectionBackFace.overrideSprite = ChoosingPartner ? _growthCreamSprite : null;
        _selectionBack.color = ChoosingPartner ? GrowthInk : Color.white;
        _selectionBack.text = LocalizationManager.Text(ChoosingPartner ? "fusion.reselect" : "common.cancel");
    }

    /// <summary>합성할 첫 장을 해제하거나 선택을 끝내고 일반 목록으로 돌아간다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CancelSelection()
    {
        if (_savingGrowth)
        {
            EndSelection();
            return;
        }
        if (ChoosingPartner)
        {
            ClearFusionSelection();
            RefreshSelectionHeader();
            RefreshInventoryList(true);
            return;
        }
        EndSelection();
    }

    /// <summary>합성 상대를 고르기 전의 검색어와 목록 위치를 되돌린다.</summary>
    private void ClearFusionSelection()
    {
        _warningMask = 0;
        _growthCard = null;
        _fusionPartner = null;
        _tagInput.interactable = true;
        _tagInput.SetTextWithoutNotify(_originalQuery);
        _inventoryScroll.StopMovement();
        _inventoryContent.anchoredPosition = new Vector2(0f, _originalOffset);
    }

    /// <summary>거래 완료와 탭 이탈 시 확인 창과 임시 선택을 모두 정리한다.</summary>
    private void EndSelection()
    {
        _savingGrowth = false;
        _pendingFusion = null;
        if (ChoosingPartner)
        {
            ClearFusionSelection();
        }
        _resourceTip.HideWithin(_growthOverlay);
        _growthOverlay.gameObject.SetActive(false);
        _resourceTip.HideWithin(_fusionOverlay);
        _fusionOverlay.gameObject.SetActive(false);
        SetInventoryInput(true);
        _fusionComplete = false;
        _growthComplete = false;
        _warningMask = 0;
        _growthCard = null;
        _growthMode = GrowthMode.None;
        _inventoryTabs.SetActive(true);
        _inventoryHeader.gameObject.SetActive(true);
        _selectionHeader.gameObject.SetActive(false);
        RefreshCatalog(1);
    }

    /// <summary>목록이 바뀌었을 때 선택한 카드가 사라지거나 다른 장으로 바뀐 채 확정되는 일을 막는다.</summary>
    private void RefreshSelection()
    {
        List<LobbyCard> cards = _field.Board.Save.Cards;
        if (_growthCard != null && !_fusionComplete && !_growthComplete)
        {
            bool invalidFirst = !cards.Contains(_growthCard);
            bool invalidSecond = _fusionPartner != null && !cards.Contains(_fusionPartner);
            if (invalidFirst || invalidSecond)
            {
                EndSelection();
                return;
            }
        }
        RefreshCatalog(_current);
        RefreshOpenPreview();
    }

    /// <summary>서버 동기화 상태나 재료가 바뀌면 열린 확인 창만 갱신한다.</summary>
    private void RefreshOpenPreview()
    {
        if (_growthOverlay.gameObject.activeSelf)
        {
            RefreshGrowthPreview();
        }
        if (_fusionOverlay.gameObject.activeSelf && !_fusionComplete)
        {
            RefreshFusionPreview();
        }
    }

    /// <summary>선택한 <paramref name="card"/>로 확인 창을 열거나 합성의 첫 장과 짝이 되는 후보를 모은다.</summary>
    private void PickGrowthCard(LobbyCard card)
    {
        if (_growthOverlay.gameObject.activeSelf || _fusionOverlay.gameObject.activeSelf || !_field.Board.Save.Cards.Contains(card))
        {
            return;
        }
        if (_growthMode != GrowthMode.Fusion)
        {
            _growthCard = card;
            OpenGrowth();
            return;
        }
        if (!_fusionCounts.TryGetValue(card.Unit, out int count) || count < 2)
        {
            return;
        }
        if (!ChoosingPartner)
        {
            _growthCard = card;
            _originalOffset = _inventoryContent.anchoredPosition.y;
            _originalQuery = _tagInput.text;
            _tagInput.interactable = false;
            _tagInput.SetTextWithoutNotify(LocalizationManager.Text(card.Unit.Name));
            _tagScroll.StopMovement();
            _tagScroll.horizontalNormalizedPosition = 0f;
            RefreshSelectionHeader();
            ShowFirstInventoryRow();
            return;
        }
        if (_growthCard == card || _growthCard.Unit != card.Unit)
        {
            return;
        }
        _warningMask = 0;
        _fusionPartner = card;
        ShowFusionPreview();
    }

    /// <summary>확인 창 뒤로 키보드나 터치 입력이 전달되지 않도록 목록과 탭의 입력을 <paramref name="enabled"/>에 맞춘다.</summary>
    private void SetInventoryInput(bool enabled)
    {
        _pages[1].interactable = enabled;
        _pages[1].blocksRaycasts = enabled;
        _tabInput.interactable = enabled;
    }

    /// <summary>직접 고른 두 장의 초상과 비용을 표시하고 취소 버튼에 초점을 둔다.</summary>
    private void ShowFusionPreview()
    {
        LobbyCard card = _fusionPartner;
        SetInventoryInput(false);
        PopupMotion.Open(_fusionOverlay.gameObject, _fusionPanel);
        _fusionTitle.text = LocalizationManager.Text("fusion.title");
        _firstPortrait.Bind(_growthCard.Unit, _field);
        _secondPortrait.Bind(card.Unit, _field);
        SetFusionResultVisible(false);
        // 재료 선택이 유지되는 동안 골드나 배치 상태가 바뀌어도 계승 조합은 같다.
        LobbyCard.FusionPreview preview = LobbyCard.PreviewFusion(_growthCard, card);
        _fusionOdds.text = LocalizationManager.Text("fusion.odds", LocalizationManager.Text(preview.LowestGrade), LocalizationManager.Text(preview.HighestGrade));
        bool canLosePoints = preview.MaxAttackLoss > 0 || preview.MaxDefenseLoss > 0 || preview.MaxHealthLoss > 0;
        _fusionNote.text = canLosePoints
            ? LocalizationManager.Text("fusion.loss", preview.MaxAttackLoss, preview.MaxDefenseLoss, preview.MaxHealthLoss)
            : LocalizationManager.Text("fusion.no_cap_loss");
        _fusionCancelText.text = LocalizationManager.Text("common.cancel");
        RefreshFusionPreview();
        _fusionCancel.Select();
    }

    /// <summary><paramref name="complete"/>면 선택했던 재료 대신 결과와 목록 복귀 버튼을 중앙에 표시한다.</summary>
    private void SetFusionResultVisible(bool complete)
    {
        _fusionComplete = complete;
        _secondPortrait.gameObject.SetActive(!complete);
        _fusionConfirm.gameObject.SetActive(!complete);
        RectTransform cancel = (RectTransform)_fusionCancel.transform;
        cancel.SetAnchors(complete ? .228f : .045f, .039f, complete ? .772f : .413f, .128f);
        _fusionCancel.image.overrideSprite = complete ? _growthCreamSprite : null;
        _fusionCancelText.color = complete ? GrowthInk : Color.white;
        _fusionNote.color = complete ? GrowthSuccess : GrowthWarning;
        _fusionSelection.rectTransform.SetAnchors(complete ? .445f : .407f, .723f, complete ? .825f : .593f, .85f);
    }

    /// <summary>두 재료의 현재 능력치·강화량과 가능한 등급, 강화 손실, 비용을 확인 화면에 표시한다.</summary>
    private void RefreshFusionPreview()
    {
        LobbyDefenseBoard board = _field.Board;
        _fusionGold = board.Gold;
        ulong cost = SpendingCosts.Current.CardFusionGold;
        _fusionCardCount.SetBalance(board.Cards.Count, _fusionGold >= cost ? -1 : 0);
        _fusionGoldAmount.SetBalance(_fusionGold, -(decimal)cost);
        BindFusionMaterial(_fusionFirstColumn, _growthCard, LocalizationManager.Text("fusion.slot_a"));
        LobbyCard partner = _fusionPartner;
        _fusionSelection.text = LocalizationManager.Text("common.plus");
        BindFusionMaterial(_fusionSecondColumn, partner, LocalizationManager.Text("fusion.slot_b"));
        string restriction = board.FusionRestriction(_growthCard, partner);
        _fusionAllowed = restriction == null;
        _fusionConfirm.interactable = _fusionAllowed && ServerProgress.CanAct;
        if (_warningMask != PlacedMaterials() || restriction != null)
        {
            _warningMask = 0;
        }
        string name = LocalizationManager.Text(partner.Unit.Name);
        SetGrowthHeader(_fusionHeader, _fusionTitle, _fusionSummary, _warningMask != 0);
        _fusionConfirm.image.overrideSprite = _fusionAllowed ? null : _growthDisabledSprite;
        _fusionTitle.text = LocalizationManager.Text(_warningMask == 0 ? "fusion.title" : "growth.placed_warning");
        if (_warningMask != 0)
        {
            string slot = _warningMask switch { 1 => "fusion.slot_a", 2 => "fusion.slot_b", _ => "fusion.both_slots" };
            string material = LocalizationManager.Text(slot);
            _fusionSummary.text = LocalizationManager.Text("fusion.placed_warning", material, board.CardPointFor(partner));
        }
        else
        {
            _fusionSummary.text = LocalizationManager.Text("fusion.summary", name, board.CardPointFor(partner));
        }
        string confirm = _warningMask == 0 ? "fusion.confirm" : "fusion.consume";
        _fusionConfirmText.text = LocalizationManager.Text(restriction == null ? confirm : restriction);
    }

    /// <summary><paramref name="column"/>에 재료 <paramref name="name"/>인 <paramref name="card"/>의 보유 순서와 최종값·강화량을 표시한다.</summary>
    private void BindFusionMaterial(TMP_Text[] column, LobbyCard card, string name)
    {
        int position = _field.Board.Save.Cards.IndexOf(card) + 1;
        column[0].text = LocalizationManager.Text("fusion.material", name, position, LocalizationManager.Text(card.Grade),
            LocalizationManager.Text(card.Cell >= 0 ? "inv.placed" : "tag.unplaced"));
        for (int i = 1; i < column.Length; i++)
        {
            LobbyCard.Stat stat = (LobbyCard.Stat)(i - 1);
            column[i].text = LocalizationManager.Text("fusion.stat_value", card.TotalStat(stat), card.GrowthPoints(stat));
        }
    }

    /// <summary>두 재료로 한 번만 합성하고 결과 카드의 확정된 등급과 능력치, 남은 골드를 보여준다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ConfirmFusion()
    {
        if (_savingGrowth || _fusionComplete || !_fusionOverlay.gameObject.activeSelf || !_fusionConfirm.interactable)
        {
            return;
        }
        if (AwaitPlacementWarning())
        {
            return;
        }
        LobbyCard result = _field.FuseCards(_growthCard, _fusionPartner, _warningMask != 0);
        if (result == null)
        {
            RefreshFusionPreview();
            return;
        }
        WaitForGrowth(0, result);
    }

    /// <summary>서버에서 확정한 합성 카드 <paramref name="result"/>와 잔액을 표시한다.</summary>
    private void ShowFusionResult(LobbyCard result)
    {
        _fusionPartner = null;
        SetFusionResultVisible(true);
        SetGrowthHeader(_fusionHeader, _fusionTitle, _fusionSummary, false);
        _fusionTitle.text = LocalizationManager.Text("fusion.result_title");
        _fusionSummary.text = LocalizationManager.Text("fusion.balance", LocalizationManager.Text(result.Unit.Name),
            LocalizationManager.Text(result.Grade), _field.Board.CardPointFor(result));
        _fusionSelection.text = LocalizationManager.Text("fusion.obtained");
        _fusionFirstColumn[0].text = LocalizationManager.Text("fusion.final_stats");
        _fusionSecondColumn[0].text = LocalizationManager.Text("fusion.inherited");
        for (int i = 1; i < _fusionFirstColumn.Length; i++)
        {
            LobbyCard.Stat stat = (LobbyCard.Stat)(i - 1);
            _fusionFirstColumn[i].text = result.TotalStat(stat).ToString();
            _fusionSecondColumn[i].text = LocalizationManager.Text("common.gain", result.GrowthPoints(stat));
        }
        _fusionOdds.text = LocalizationManager.Text("fusion.bonus_total", result.BonusTotal, LocalizationManager.Text(result.Grade));
        _fusionNote.text = LocalizationManager.Text("fusion.result_note");
        _fusionCardCount.SetBalance(_field.Board.Cards.Count);
        _fusionGoldAmount.SetBalance(_field.Board.Gold);
        RefreshResources();
        _fusionCancelText.text = LocalizationManager.Text("fusion.to_list");
        _fusionCancel.Select();
    }

    /// <summary>미리보기 취소 시 첫 재료를 유지하고, 결과를 닫을 때 일반 목록을 복원한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CloseFusion()
    {
        if (_savingGrowth)
        {
            EndSelection();
            return;
        }
        _resourceTip.HideWithin(_fusionOverlay);
        _fusionOverlay.gameObject.SetActive(false);
        SetInventoryInput(true);
        _fusionPartner = null;
        if (_fusionComplete)
        {
            EndSelection();
        }
    }

    /// <summary>고른 장의 분해 또는 강화 미리보기를 연다.</summary>
    private void OpenGrowth()
    {
        SetGrowthResultVisible(false);
        _salvageMaterials.gameObject.SetActive(Salvaging);
        _upgradeMaterials.gameObject.SetActive(!Salvaging);
        foreach (Button choice in _statChoices)
        {
            choice.gameObject.SetActive(!Salvaging);
        }
        _useAllCardPoint = false;
        _growthStat = _field.Board.UsesAttack(_growthCard.Unit) ? LobbyCard.Stat.Attack : LobbyCard.Stat.Defense;
        SetInventoryInput(false);
        PopupMotion.Open(_growthOverlay.gameObject, _growthPanel);
        _growthCancel.Select();
        _growthPortrait.Bind(_growthCard.Unit, _field);
        RefreshGrowthPreview();
    }

    /// <summary>강화 대상을 <paramref name="stat"/>으로 바꾸고 비용과 전투 값을 갱신한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ChooseGrowthStat(string stat)
    {
        if (_savingGrowth || !_growthOverlay.gameObject.activeSelf || Salvaging || !int.TryParse(stat, out int index) || index < 0 || index >= _statChoices.Length)
        {
            return;
        }
        if (!_statChoices[index].interactable)
        {
            return;
        }
        _growthStat = (LobbyCard.Stat)index;
        RefreshGrowthPreview();
    }

    /// <summary>카드별 재료의 부족분을 공용 재료로 보충할지 전환한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ToggleAllCardPoint()
    {
        if (_savingGrowth || !_allCardPointOption.IsInteractable() || !_allCardPointOption.isActiveAndEnabled)
        {
            return;
        }
        _useAllCardPoint = !_useAllCardPoint;
        RefreshGrowthPreview();
    }

    /// <summary>선택한 장과 재료의 현재 잔액을 기준으로 확정 결과와 불가 사유를 표시한다.</summary>
    private void RefreshGrowthPreview()
    {
        if (_growthComplete)
        {
            return;
        }
        LobbyCard card = _growthCard;
        LobbyDefenseBoard board = _field.Board;
        ulong normal = board.CardPointFor(card);
        _growthTitle.text = LocalizationManager.Text(Salvaging ? "growth.title_salvage" : "growth.title_upgrade", LocalizationManager.Text(card.Unit.Name));
        _growthCardInfo.text = LocalizationManager.Text("common.pair_wide", LocalizationManager.Text(card.Grade), LocalizationManager.Text("unit.stats", card.TotalAttack, card.TotalDefense, card.TotalHealth));
        _growthBalanceTitle.text = LocalizationManager.Text("growth.sand", LocalizationManager.Text(card.Unit.Name));
        _growthCardInfo.text = LocalizationManager.Text("common.pair_triple", _growthCardInfo.text,
            LocalizationManager.Text(card.Cell >= 0 ? "inv.placed" : "tag.unplaced"));
        _allCardPointOption.gameObject.SetActive(!Salvaging && normal < SpendingCosts.Current.CardUpgradePoint);
        if (Salvaging)
        {
            string restriction = board.SalvageRestriction(card);
            _salvageCards.SetBalance(board.Cards.Count, restriction == null ? -1 : 0);
            _salvageSand.SetBalance(normal, restriction == null ? card.SalvageCardPoint : 0);
            _growthNote.text = LocalizationManager.Text(restriction == null ? "growth.salvage_note" : restriction);
            if (_warningMask != PlacedMaterials() || restriction != null)
            {
                _warningMask = 0;
            }
            if (_warningMask != 0)
            {
                _growthTitle.text = LocalizationManager.Text("growth.placed_warning");
                _growthNote.text = LocalizationManager.Text("growth.salvage_warning", LocalizationManager.Text(card.Unit.Name));
            }
            SetGrowthHeader(_growthHeader, _growthTitle, _growthCardInfo, _warningMask != 0);
            _growthConfirmText.text = LocalizationManager.Text(_warningMask == 0 ? "growth.salvage_confirm" : "growth.consume");
            _growthAllowed = restriction == null;
            _growthConfirm.image.overrideSprite = _growthAllowed ? null : _growthDisabledSprite;
            _growthConfirm.interactable = _growthAllowed && ServerProgress.CanAct;
            return;
        }
        RefreshUpgradePreview(card, normal);
    }

    /// <summary><paramref name="card"/>의 능력치별 성장 상태와 일반 모래 <paramref name="normal"/>개를 기준으로 이번 한 점의 지출을 표시한다.</summary>
    private void RefreshUpgradePreview(LobbyCard card, ulong normal)
    {
        LobbyDefenseBoard board = _field.Board;
        for (int i = 0; i < _statChoices.Length; i++)
        {
            LobbyCard.Stat stat = (LobbyCard.Stat)i;
            bool selected = stat == _growthStat;
            int total = card.TotalStat(stat);
            int points = card.GrowthPoints(stat);
            _statChoices[i].interactable = stat != LobbyCard.Stat.Attack || board.UsesAttack(card.Unit);
            _statChoices[i].image.overrideSprite = selected ? _growthSelectedSprite : null;
            string value = selected && points < card.GrowthLimit ? LocalizationManager.Text("growth.next", total, total + 1) : total.ToString();
            _statValues[i].text = LocalizationManager.Text("growth.row", value, points, card.GrowthLimit);
        }
        int remaining = card.GrowthLimit - card.GrowthPoints(_growthStat);
        if (normal >= SpendingCosts.Current.CardUpgradePoint || remaining <= 0)
        {
            _useAllCardPoint = false;
        }
        string blocked = board.QuoteUpgrade(card, _growthStat, _useAllCardPoint, out ulong regularCost, out ulong allCardPointCost);
        ulong allCardPoint = board.Save.AllCardPoint;
        _upgradeSand.SetBalance(normal, blocked == null || regularCost > normal ? -(decimal)regularCost : 0);
        _upgradeGoldenSand.SetBalance(allCardPoint, -(decimal)allCardPointCost);
        ulong price = SpendingCosts.Current.CardUpgradePoint;
        ulong shortage = price > normal ? price - normal : 0;
        _allCardPointText.text = _useAllCardPoint ? LocalizationManager.Text("growth.all_card_point_off") : LocalizationManager.Text("growth.all_card_point_on", shortage);
        _allCardPointOption.interactable = remaining > 0 && allCardPoint > 0;
        _allCardPointOption.image.overrideSprite = !_allCardPointOption.interactable
            ? _growthDisabledSprite
            : _useAllCardPoint ? _growthSelectedSprite : null;
        _growthNote.text = LocalizationManager.Text("growth.note");
        if (!board.UsesAttack(card.Unit))
        {
            _growthNote.text = LocalizationManager.Text("common.two_lines", LocalizationManager.Text("board.no_attack"), _growthNote.text);
        }
        string statName = LocalizationManager.Text(StatNames[(int)_growthStat]);
        _growthConfirmText.text = blocked == null
            ? LocalizationManager.Text("growth.upgrade_confirm", statName)
            : LocalizationManager.Text(blocked).TrimEnd('.');
        _growthAllowed = blocked == null;
        _growthConfirm.image.overrideSprite = _growthAllowed ? null : _growthDisabledSprite;
        _growthConfirm.interactable = _growthAllowed && ServerProgress.CanAct;
    }

    /// <summary>확인 창을 닫고 같은 작업에서 다른 장을 고를 수 있게 한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CloseGrowth()
    {
        if (_savingGrowth)
        {
            EndSelection();
            return;
        }
        if (_growthComplete)
        {
            EndSelection();
            return;
        }
        _resourceTip.HideWithin(_growthOverlay);
        _growthOverlay.gameObject.SetActive(false);
        SetInventoryInput(true);
        _warningMask = 0;
        _growthCard = null;
    }

    /// <summary>미리보기와 완료 여부 <paramref name="complete"/>에 따라 재료와 하단 버튼을 배치한다.</summary>
    private void SetGrowthResultVisible(bool complete)
    {
        _growthComplete = complete;
        bool compact = complete || Salvaging;
        _growthPanel.SetAnchors(.055f, compact ? .226f : .105f, .945f, compact ? .774f : .895f);
        _growthHeader.rectTransform.SetAnchors(.045f, compact ? .775f : .791f, .955f, .965f);
        _growthBalanceTitle.rectTransform.SetAnchors(.05f, compact ? .65f : .44f, .95f, compact ? .768f : .518f);
        _upgradeMaterials.SetAnchors(0f, complete ? .309f : .28f, 1f, complete ? .642f : .437f);
        _growthNote.rectTransform.SetAnchors(.045f, compact ? .158f : .14f, .955f, compact ? .304f : .205f);
        _growthNote.fontSizeMax = compact ? 28 : 24;
        _growthNote.color = complete ? GrowthSuccess : Salvaging ? GrowthWarning : GrowthInk;
        _growthConfirm.gameObject.SetActive(!complete);
        float top = compact ? .157f : .128f;
        ((RectTransform)_growthConfirm.transform).SetAnchors(.438f, .039f, .955f, top);
        ((RectTransform)_growthCancel.transform).SetAnchors(complete ? .228f : .045f, .039f, complete ? .772f : .413f, top);
        LagoonUI.SetDismiss(_growthCancel, _growthCancelText, _growthOkSprite, complete, "common.cancel");
        SetGrowthHeader(_growthHeader, _growthTitle, _growthCardInfo, false);
    }

    /// <summary>배치 해제 경고 <paramref name="warning"/>에 맞춰 <paramref name="header"/> 원화와
    /// <paramref name="title"/>, <paramref name="summary"/>의 글자색을 함께 전환한다.</summary>
    private void SetGrowthHeader(Image header, TMP_Text title, TMP_Text summary, bool warning)
    {
        header.overrideSprite = warning ? _growthWarningSprite : null;
        title.color = warning ? Color.white : GrowthInk;
        summary.color = title.color;
    }

    /// <summary>처리한 카드와 능력치의 이전 값 <paramref name="before"/> 및 실제 재료 잔액을 표시한다.</summary>
    private void ShowGrowthResult(int before)
    {
        SetGrowthResultVisible(true);
        foreach (Button choice in _statChoices)
        {
            choice.gameObject.SetActive(false);
        }
        _allCardPointOption.gameObject.SetActive(false);
        LobbyDefenseBoard board = _field.Board;
        _growthTitle.text = LocalizationManager.Text(Salvaging ? "growth.salvaged" : "growth.upgraded");
        _growthCardInfo.text = LocalizationManager.Text(_growthCard.Unit.Name);
        if (Salvaging)
        {
            _salvageCards.SetBalance(board.Cards.Count);
            _salvageSand.SetBalance(board.CardPointFor(_growthCard));
            _growthNote.text = LocalizationManager.Text("growth.received", _growthCard.SalvageCardPoint);
        }
        else
        {
            _upgradeSand.SetBalance(board.CardPointFor(_growthCard));
            _upgradeGoldenSand.SetBalance(board.Save.AllCardPoint);
            _growthNote.text = LocalizationManager.Text("common.pair_triple", LocalizationManager.Text(StatNames[(int)_growthStat]),
                LocalizationManager.Text("growth.next", before, _growthCard.TotalStat(_growthStat)));
        }
        _growthCancel.Select();
        RefreshResources();
    }

    /// <summary>배치 경고와 확정 입력을 구별하고 성공한 거래 한 건의 결과를 표시한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ConfirmGrowth()
    {
        if (_savingGrowth || _growthComplete || !_growthOverlay.gameObject.activeSelf || !_growthConfirm.interactable)
        {
            return;
        }
        if (Salvaging)
        {
            if (AwaitPlacementWarning())
            {
                return;
            }
            if (_field.SalvageCard(_growthCard, _warningMask != 0))
            {
                WaitForGrowth(0, null);
                return;
            }
        }
        else
        {
            int before = _growthCard.TotalStat(_growthStat);
            if (_field.UpgradeCard(_growthCard, _growthStat, _useAllCardPoint))
            {
                WaitForGrowth(before, null);
                return;
            }
        }
        RefreshGrowthPreview();
    }
}
