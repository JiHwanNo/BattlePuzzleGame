using System.Collections.Generic;
using System.Text;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>처치한 웨이브로 쌓인 방치형 보상의 메인 화면 아이콘과 안내·수령 팝업이다.</summary>
internal sealed partial class LobbyNavigation
{
    private Button _idleButton;
    private TMP_Text _idleBadge;
    private GameObject _idlePopup;
    private TMP_Text _idleRewardText;
    private TMP_Text _idleFeedbackText;
    private Button _idleClaim;
    private bool _idleClaiming;
    private int _shownIdleWaves = -1;

    /// <summary>메인 화면 왼쪽의 방치형 보상 아이콘과, 누르면 뜨는 안내 팝업을 숨긴 채로 만든다.</summary>
    private void BuildIdleReward()
    {
        RectTransform icon = JellyPanel("IdleReward", _root, .02f, .70f, .17f, .78f, Lemon);
        _idleButton = icon.gameObject.AddComponent<Button>();
        _idleButton.targetGraphic = icon.GetComponent<Image>();
        _idleButton.onClick.AddListener(OpenIdleReward);
        Image art = Box("Icon", icon, .10f, .30f, .90f, .96f).gameObject.AddComponent<Image>();
        bool shown = BindPointIcon(art, AssetType.AllCardPoint);
        _idleBadge = Label(icon, string.Empty, .04f, .04f, .96f, shown ? .34f : .96f, 22);
        _idleBadge.fontStyle = FontStyles.Bold;
        icon.gameObject.SetActive(false);

        RectTransform shade = Panel("IdleRewardPopup", _root, 0, 0, 1, 1, new Color(0f, 0f, 0f, .62f));
        _idlePopup = shade.gameObject;
        RectTransform card = JellyPanel("Card", shade, .08f, .30f, .92f, .70f, PageBackground);
        Label(card, LocalizationManager.Text("lobby.reward_idle"), .06f, .80f, .94f, .96f, 34).fontStyle = FontStyles.Bold;
        _idleRewardText = Label(card, string.Empty, .06f, .52f, .94f, .80f, 30);
        _idleRewardText.fontStyle = FontStyles.Bold;
        _idleFeedbackText = Label(card, string.Empty, .06f, .26f, .94f, .52f, 22);
        _idleClaim = CardButton(card, "Claim", LocalizationManager.Text("idle.claim"), Rect.MinMaxRect(.52f, .05f, .94f, .23f), 28, Lemon);
        _idleClaim.onClick.AddListener(ClaimIdleReward);
        Button close = CardButton(card, "Close", LocalizationManager.Text("idle.close"), Rect.MinMaxRect(.06f, .05f, .48f, .23f), 28, Mint);
        close.onClick.AddListener(CloseIdleReward);
        _idlePopup.SetActive(false);
    }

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
        bool visible = board.IdleWaves > 0 && _current == MainPage && _current == _target && !_detailPanel.activeSelf;
        if (visible != _idleButton.gameObject.activeSelf)
        {
            _idleButton.gameObject.SetActive(visible);
        }
        if (_shownIdleWaves == board.IdleWaves && !_idlePopup.activeSelf)
        {
            return;
        }
        _shownIdleWaves = board.IdleWaves;
        _idleBadge.text = board.IdlePayouts > 0 ? LocalizationManager.Text("idle.badge_ready", board.IdlePayouts)
            : LocalizationManager.Text("idle.badge_progress", board.IdleWaves, board.IdleWavesPerPayout);
        if (!_idlePopup.activeSelf)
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
        _idleClaim.interactable = payouts > 0 && !_idleClaiming && ServerProgress.CanAct;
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
    private void OpenIdleReward()
    {
        _idlePopup.transform.SetAsLastSibling();
        _idlePopup.SetActive(true);
        RefreshIdleReward();
    }

    /// <summary>방치형 보상 팝업을 닫는다.</summary>
    private void CloseIdleReward()
    {
        _idlePopup.SetActive(false);
    }

    /// <summary>수령 버튼을 누르면 쌓인 보상을 서버에 요청하고 응답을 기다린다.</summary>
    private void ClaimIdleReward()
    {
        if (_field.ClaimIdleReward())
        {
            _idleClaiming = true;
            _idleClaim.interactable = false;
        }
    }
}
