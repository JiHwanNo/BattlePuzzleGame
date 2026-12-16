using System;
using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>카드 분해·강화·합성의 재료 선택과 미리보기, 확정 처리를 담당한다.</summary>
internal sealed partial class LobbyNavigation
{
    [Header("분해와 강화")]
    [SerializeField] private RectTransform _growthOverlay;
    [SerializeField] private RectTransform _growthPanel;
    [SerializeField] private TMP_Text _growthTitle;
    [SerializeField] private TMP_Text _growthCardInfo;
    [SerializeField] private TMP_Text _growthPreview;
    [SerializeField] private RectTransform _salvageMaterials;
    [SerializeField] private TMP_Text _growthMaterials;
    [SerializeField] private RectTransform _upgradeMaterials;
    [SerializeField] private TMP_Text _cardPointBalance;
    [SerializeField] private TMP_Text _allCardPointBalance;
    [SerializeField] private TMP_Text _growthNote;
    [SerializeField] private TMP_Text _growthConfirmText;
    [SerializeField] private TMP_Text _allCardPointText;
    [SerializeField] private Button _growthConfirm;
    [SerializeField] private Button _allCardPointOption;

    [Header("합성")]
    [SerializeField] private RectTransform _fusionOverlay;
    [SerializeField] private TMP_Text _fusionTitle;
    [SerializeField] private TMP_Text _fusionSummary;
    [SerializeField] private TMP_Text _fusionSelection;
    [SerializeField] private TMP_Text _fusionOdds;
    [SerializeField] private TMP_Text _fusionNote;
    [SerializeField] private TMP_Text _fusionCost;
    [SerializeField] private TMP_Text[] _fusionFirstColumn = new TMP_Text[4];
    [SerializeField] private TMP_Text[] _fusionSecondColumn = new TMP_Text[4];
    [SerializeField] private Button _fusionPrevious;
    [SerializeField] private Button _fusionNext;
    [SerializeField] private Button _fusionCancel;
    [SerializeField] private Button _fusionConfirm;
    [SerializeField] private TMP_Text _fusionConfirmText;
    [SerializeField] private TMP_Text _fusionCancelText;
    private readonly List<LobbyCard> _fusionPartners = new List<LobbyCard>();
    private int _fusionIndex;
    private int _fusionRosterVersion;
    private int _fusionGold;
    private bool _fusionComplete;
    [SerializeField] private Button[] _statChoices = new Button[3];
    private static readonly string[] StatNames = { "stat.attack", "stat.defense", "stat.health" };
    private LobbyCard.Stat _growthStat;
    private bool _salvaging;
    private bool _useAllCardPoint;

    /// <summary>선택한 장을 첫 재료로 두고 같은 종류의 미배치 카드 중 첫 상대를 보여준다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenFusion()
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
    [UnityEngine.Scripting.Preserve]
    public void ChangeFusionPartner(string offset)
    {
        if (!int.TryParse(offset, out int step))
        {
            return;
        }
        _fusionIndex = Mathf.Clamp(_fusionIndex + step, 0, _fusionPartners.Count - 1);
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
        _fusionConfirm.interactable = restriction == null && ServerProgress.CanAct;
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
    [UnityEngine.Scripting.Preserve]
    public void ConfirmFusion()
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
    [UnityEngine.Scripting.Preserve]
    public void CloseFusion()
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

    /// <summary>선택한 카드의 분해 결과를 미리 본다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenSalvage() => OpenGrowth(true);

    /// <summary>선택한 카드의 강화 비용과 결과를 미리 본다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenUpgrade() => OpenGrowth(false);

    /// <summary><paramref name="salvage"/>에 따라 선택한 장의 분해 또는 강화 미리보기를 연다.</summary>
    private void OpenGrowth(bool salvage)
    {
        _salvaging = salvage;
        _salvageMaterials.gameObject.SetActive(salvage);
        _upgradeMaterials.gameObject.SetActive(!salvage);
        _useAllCardPoint = false;
        _growthStat = _field.Board.UsesAttack(_detailCard.Unit) ? LobbyCard.Stat.Attack : LobbyCard.Stat.Defense;
        _detailControls.interactable = false;
        _detailControls.blocksRaycasts = false;
        _growthOverlay.gameObject.SetActive(true);
        _growthPanel.SetAnchors(.06f, salvage ? .27f : .18f, .94f, salvage ? .73f : .82f);
        RefreshGrowthPreview();
    }

    /// <summary>강화 대상을 <paramref name="stat"/>으로 바꾸고 비용과 전투 값을 갱신한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ChooseGrowthStat(string stat)
    {
        if (!int.TryParse(stat, out int index) || index < 0 || index >= _statChoices.Length)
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
            _statChoices[i].interactable = i != (int)LobbyCard.Stat.Attack || board.UsesAttack(card.Unit);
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
            _growthConfirmText.text = LocalizationManager.Text(ServerProgress.CanAct ? "growth.salvage_confirm" : "card.syncing");
            _growthConfirm.interactable = restriction == null && ServerProgress.CanAct;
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
        if (!board.UsesAttack(card.Unit))
        {
            _growthNote.text = LocalizationManager.Text("board.no_attack") + "\n" + _growthNote.text;
        }
        _growthConfirmText.text = blocked == null ? LocalizationManager.Text("growth.upgrade_confirm") : LocalizationManager.Text(blocked, allCardPointName).TrimEnd('.');
        _growthConfirm.interactable = blocked == null && ServerProgress.CanAct;
        if (blocked == null && !ServerProgress.CanAct)
        {
            _growthConfirmText.text = LocalizationManager.Text("card.syncing");
        }
    }

    /// <summary>성장 화면을 닫고 원래 카드 상세에 입력을 돌려준다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CloseGrowth()
    {
        _growthOverlay.gameObject.SetActive(false);
        _detailControls.interactable = true;
        _detailControls.blocksRaycasts = true;
        _detailClose.Select();
    }

    /// <summary>현재 상태를 다시 검사하고 확정한 분해 또는 강화의 결과를 목록과 상세에 반영한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ConfirmGrowth()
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
}
