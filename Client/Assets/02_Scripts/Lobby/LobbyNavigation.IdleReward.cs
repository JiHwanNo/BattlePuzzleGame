using System.Collections.Generic;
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
    [SerializeField] private RectTransform _idleCard;
    [SerializeField] private TMP_Text _idleRewardText;
    [SerializeField] private TMP_Text _idleFeedbackText;
    [SerializeField] private Button _idleClaim;
    private readonly List<UIResourceAmount> _idleItems = new List<UIResourceAmount>();
    private bool _idleClaiming;
    private bool _requestPreview;
    private int _claimNumber;
    private ServerProgress.Grant[] _shownPreview;
    private int _shownIdleWaves = -1;
    private int _shownIdleStage;
    private int _shownIdleSeconds;
    private string _shownIdleLanguage;

    /// <summary>첫 웨이브 적립 또는 첫 클리어 후 아이콘을 표시하고 서버 조회 결과로 팝업과 수령 버튼을 갱신한다.</summary>
    private void RefreshIdleReward()
    {
        LobbyDefenseBoard board = _field.Board;
        if (_idleClaiming && !ServerProgress.Busy && !ServerProgress.Failed)
        {
            _idleClaiming = false;
            if (_claimNumber != ServerProgress.IdleClaims)
            {
                _field.ShowReturnRewards();
                CloseIdleReward();
            }
        }
        bool visible = (board.IdleWaves > 0 || ServerProgress.IdleSince > 0) && !_field.IsPlacing &&
            _current == MainPage && _current == _target && !_detailPanel.activeSelf;
        if (visible != _idleButton.gameObject.activeSelf)
        {
            _idleButton.gameObject.SetActive(visible);
        }
        bool open = _idlePopup.activeSelf;
        if (open && !_idleClaiming && !_requestPreview && _shownPreview != null && _shownIdleWaves >= 0 &&
            (_shownIdleStage != board.IdleStage || _shownIdleWaves / board.IdleWavesPerPayout != board.IdlePayouts))
        {
            _requestPreview = true;
        }
        if (open && _requestPreview && ServerProgress.CanAct)
        {
            _requestPreview = false;
            ServerProgress.Send("idle");
        }
        ServerProgress.Grant[] preview = _requestPreview ? null : ServerProgress.IdlePreview;
        if (open)
        {
            _idleClaim.interactable = preview != null && preview.Length > 0 && !_idleClaiming && ServerProgress.CanAct;
        }
        string language = LocalizationManager.Instance == null ? null : LocalizationManager.Instance.DisplayCode;
        if (_shownPreview == preview && _shownIdleWaves == board.IdleWaves && _shownIdleStage == board.IdleStage &&
            _shownIdleSeconds == board.IdleWaveSeconds && _shownIdleLanguage == language)
        {
            return;
        }
        _shownPreview = preview;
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
        int count = preview == null ? 0 : preview.Length;
        _idleRewardText.text = count == 0 ? LocalizationManager.Text(preview == null ? "idle.checking" : "idle.none") : string.Empty;
        ArrangeRewards(_idleItems, _idleRewardText.rectTransform, count, 3);
        for (int index = 0; index < count; index++)
        {
            ServerProgress.Grant item = preview[index];
            BindResource(_idleItems[index], item.currency.ToAssetType(), item.unitKey);
            _idleItems[index].SetReward(item.amount);
        }
        _idleFeedbackText.text = LocalizationManager.Text("idle.progress", board.IdleWaves, board.IdleWaves % board.IdleWavesPerPayout, board.IdleWavesPerPayout) +
            "\n" + LocalizationManager.Text("idle.rate", board.IdleStage, board.IdleWaveSeconds, board.IdleMaxHours);
    }

    /// <summary><paramref name="parent"/> 안에 <paramref name="pool"/>의 항목 <paramref name="count"/>개를 재사용하고
    /// 한 줄에 최대 <paramref name="columns"/>개씩 가운데로 정렬한다.</summary>
    private void ArrangeRewards(List<UIResourceAmount> pool, RectTransform parent, int count, int columns)
    {
        while (pool.Count < count)
        {
            pool.Add(Instantiate(_rewardPrefab, parent, false));
        }
        int rows = (count + columns - 1) / columns;
        for (int index = 0; index < pool.Count; index++)
        {
            pool[index].gameObject.SetActive(index < count);
            if (index >= count)
            {
                continue;
            }
            int row = index / columns;
            int inRow = Mathf.Min(columns, count - row * columns);
            float center = .5f + (index % columns - (inRow - 1) * .5f) / columns;
            float halfWidth = .46f / columns;
            float top = 1f - (row + .04f) / rows;
            RectTransform rect = (RectTransform)pool[index].transform;
            rect.SetAnchors(center - halfWidth, top - .92f / rows, center + halfWidth, top);
        }
    }

    /// <summary>방치형 보상 팝업을 다른 화면 위에 연다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenIdleReward()
    {
        _resourceTip.Hide();
        JoinPending = false;
        _idlePopup.transform.SetAsLastSibling();
        PopupMotion.Open(_idlePopup, _idleCard);
        _requestPreview = true;
        _shownIdleWaves = -1;
        RefreshIdleReward();
    }

    /// <summary>방치형 보상 팝업을 닫는다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CloseIdleReward()
    {
        _resourceTip.HideWithin(_idlePopup.transform);
        _requestPreview = false;
        _idlePopup.SetActive(false);
    }

    /// <summary>수령 버튼을 누르면 쌓인 보상을 서버에 요청하고 응답을 기다린다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ClaimIdleReward()
    {
        if (!_requestPreview && !_idleClaiming && _field.ClaimIdleReward())
        {
            _claimNumber = ServerProgress.IdleClaims;
            _idleClaiming = true;
            _idleClaim.interactable = false;
        }
    }
}
