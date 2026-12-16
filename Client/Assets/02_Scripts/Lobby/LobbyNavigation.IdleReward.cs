using System.Collections.Generic;
using System.Text;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>처치한 웨이브로 쌓인 방치형 보상의 메인 화면 아이콘과 안내·수령 팝업이다.</summary>
internal sealed partial class LobbyNavigation
{
    [SerializeField] private Button _idleButton;
    [SerializeField] private TMP_Text _idleBadge;
    [SerializeField] private GameObject _idlePopup;
    [SerializeField] private TMP_Text _idleRewardText;
    [SerializeField] private TMP_Text _idleFeedbackText;
    [SerializeField] private Button _idleClaim;
    private bool _idleClaiming;
    private int _shownIdleWaves = -1;
    private int _shownIdleStage;
    private int _shownIdleSeconds;
    private string _shownIdleLanguage;

    /// <summary>쌓인 웨이브가 생기면 메인 화면에 아이콘을 띄우고, 열린 팝업의 보상·진행 문구와 수령 가능 여부를 맞춘다.</summary>
    private void RefreshIdleReward()
    {
        LobbyDefenseBoard board = _field.Board;
        if (_idleClaiming && !ServerProgress.Busy)
        {
            // 서버가 적립을 확정하면 받은 재화를 상단 알림으로 보여 주고 팝업을 닫는다.
            _idleClaiming = false;
            _field.ShowReturnRewards();
            CloseIdleReward();
        }
        bool visible = board.IdleWaves > 0 && !_field.IsPlacing && _current == MainPage && _current == _target && !_detailPanel.activeSelf;
        if (visible != _idleButton.gameObject.activeSelf)
        {
            _idleButton.gameObject.SetActive(visible);
        }
        bool open = _idlePopup.activeSelf;
        if (open)
        {
            // 통신 대기만 끝난 경우에는 문구를 다시 만들지 않고 수령 버튼만 복구한다.
            _idleClaim.interactable = board.IdlePayouts > 0 && !_idleClaiming && ServerProgress.CanAct;
        }
        string language = LocalizationManager.Instance == null ? null : LocalizationManager.Instance.DisplayCode;
        if (_shownIdleWaves == board.IdleWaves && _shownIdleStage == board.IdleStage &&
            _shownIdleSeconds == board.IdleWaveSeconds && _shownIdleLanguage == language)
        {
            return;
        }
        _shownIdleWaves = board.IdleWaves;
        _shownIdleStage = board.IdleStage;
        _shownIdleSeconds = board.IdleWaveSeconds;
        _shownIdleLanguage = language;
        _idleBadge.text = board.IdlePayouts > 0 ? LocalizationManager.Text("idle.badge_ready", board.IdlePayouts)
            : LocalizationManager.Text("idle.badge_progress", board.IdleWaves, board.IdleWavesPerPayout);
        if (!open)
        {
            return;
        }
        int payouts = board.IdlePayouts;
        StringBuilder rewards = new StringBuilder();
        IReadOnlyList<LobbyStageRules.IdleReward> table = board.IdleRewards;
        for (int index = 0; index < table.Count && payouts > 0; index++)
        {
            rewards.Append(index > 0 ? "\n" : string.Empty)
                .Append(LocalizationManager.Text("idle.reward_line", GetIdleRewardName(table[index].Currency.ToAssetType()), (long)table[index].Amount * payouts));
        }
        _idleRewardText.text = payouts > 0 ? rewards.ToString() : LocalizationManager.Text("idle.none");
        _idleFeedbackText.text = LocalizationManager.Text("idle.progress", board.IdleWaves, board.IdleWaves % board.IdleWavesPerPayout, board.IdleWavesPerPayout) +
            "\n" + LocalizationManager.Text("idle.rate", board.IdleStage, board.IdleWaveSeconds, board.IdleMaxHours);
    }

    /// <summary>보상 <paramref name="type"/>을 팝업에 적을 재화 이름으로 바꾼다.</summary>
    private static string GetIdleRewardName(AssetType type)
    {
        switch (type)
        {
            case AssetType.FreeGold:
            case AssetType.PaidGold: return LocalizationManager.Text("common.gold");
            case AssetType.FreeDia:
            case AssetType.PaidDia: return LocalizationManager.Text("currency.dia");
            case AssetType.Life: return LocalizationManager.Text("currency.life");
            case AssetType.CardPoint: return LocalizationManager.Text("currency.card_point");
            default: return LocalizationManager.Text("currency.all_card_point");
        }
    }

    /// <summary>방치형 보상 팝업을 다른 화면 위에 연다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenIdleReward()
    {
        _idlePopup.transform.SetAsLastSibling();
        _idlePopup.SetActive(true);
        _shownIdleWaves = -1;
        RefreshIdleReward();
    }

    /// <summary>방치형 보상 팝업을 닫는다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CloseIdleReward()
    {
        _idlePopup.SetActive(false);
    }

    /// <summary>수령 버튼을 누르면 쌓인 보상을 서버에 요청하고 응답을 기다린다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ClaimIdleReward()
    {
        if (_field.ClaimIdleReward())
        {
            _idleClaiming = true;
            _idleClaim.interactable = false;
        }
    }
}
