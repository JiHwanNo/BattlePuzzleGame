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
    [SerializeField] private TMP_Text _idleWavesText;
    [SerializeField] private TMP_Text _idleNextText;
    [SerializeField] private TMP_Text _idleProgressText;
    [SerializeField] private Image _idleFill;
    [SerializeField] private Image[] _idlePanels;
    [SerializeField] private Image _idleCloseFace;
    [SerializeField] private Image _idleDisabledFace;
    [SerializeField] private UIResourceAmount _idleSand;
    [SerializeField] private TMP_Text _idleSandName;
    [SerializeField] private Button _idleClaim;
    private Sprite _idleCloseSprite;
    private Sprite _idleClaimSprite;
    private readonly List<UIResourceAmount> _idleItems = new List<UIResourceAmount>();
    private bool _idleClaiming;
    private bool _requestPreview;
    private int _claimNumber;
    private ServerProgress.Grant[] _shownPreview;
    private int _shownIdleWaves = -1;
    private int _shownIdleStage;
    private int _shownIdleSeconds;
    private string _shownIdleLanguage;

    /// <summary>팝업 모서리와 두 공용 버튼의 9분할을 준비한다. 다른 화면의 원본 테두리 설정은 유지한다.</summary>
    private void PrepareIdleArtwork()
    {
        float reference = GetComponentInParent<Canvas>(true).referencePixelsPerUnit;
        foreach (Image panel in _idlePanels)
        {
            ForestPackEffect.Round(panel, reference * panel.pixelsPerUnitMultiplier);
        }
        _idleCloseSprite = SliceIdleButton(_idleCloseFace);
        _idleClaimSprite = SliceIdleButton(_idleClaim.image);
    }

    /// <summary>공용 220×96 원화의 반사광과 밑면을 보존하는 둥근 사각형을 <paramref name="face"/>에 연결한다.</summary>
    private static Sprite SliceIdleButton(Image face)
    {
        Sprite source = face.sprite;
        Vector4 border = new Vector4(68f, 48f, 54f, 42f);
        Sprite sliced = Sprite.Create(source.texture, source.rect, Vector2.one * .5f,
            source.pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
        face.sprite = sliced;
        return sliced;
    }

    /// <summary>첫 웨이브 적립 또는 첫 클리어 후 아이콘을 표시하고 서버 조회 결과로 팝업과 수령 버튼을 갱신한다.</summary>
    private void RefreshIdleReward()
    {
        LobbyDefenseBoard board = _field.Board;
        if (_idleClaiming && !ServerProgress.Busy && !ServerProgress.Failed)
        {
            _idleClaiming = false;
            if (_claimNumber != ServerProgress.IdleClaims)
            {
                if (_growthOverlay.gameObject.activeSelf)
                {
                    RefreshGrowthPreview();
                }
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
            SetIdleClaimAvailable(preview != null && preview.Length > 0 && !_idleClaiming && ServerProgress.CanAct);
        }
        string language = LocalizationManager.Instance == null ? null : LocalizationManager.Instance.DisplayCode;
        bool rewardsChanged = _shownPreview != preview || _shownIdleLanguage != language || _shownIdleWaves < 0;
        if (!rewardsChanged && _shownIdleWaves == board.IdleWaves && _shownIdleStage == board.IdleStage &&
            _shownIdleSeconds == board.IdleWaveSeconds)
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
        if (rewardsChanged)
        {
            DisplayIdleRewards(preview);
        }
        int required = board.IdleWavesPerPayout;
        int progress = board.IdleWaves % required;
        _idleWavesText.text = LocalizationManager.Text("idle.waves", board.IdleWaves);
        _idleNextText.text = LocalizationManager.Text("idle.next");
        _idleProgressText.text = LocalizationManager.Text("common.progress_grouped", progress, required);
        _idleFill.rectTransform.SetAnchors(0f, 0f, (float)progress / required, 1f);
        _idleFeedbackText.text = LocalizationManager.Text("idle.rate", board.IdleStage, board.IdleWaveSeconds, board.IdleMaxHours);
    }

    /// <summary>수령 가능 여부 <paramref name="available"/>에 맞춰 입력과 비활성 표면을 함께 전환한다.</summary>
    private void SetIdleClaimAvailable(bool available)
    {
        _idleClaim.interactable = available;
        _idleDisabledFace.enabled = !available;
    }

    /// <summary>서버 예상 지급량 <paramref name="preview"/>이 황금 모래 하나면 이름과 수량을 나란히, 그 외에는 공용 목록으로 표시한다.</summary>
    private void DisplayIdleRewards(ServerProgress.Grant[] preview)
    {
        int count = preview == null ? 0 : preview.Length;
        bool sand = count == 1 && preview[0].currency == RewardType.AllCardPoint;
        if (!sand && _idleSand.gameObject.activeSelf)
        {
            _resourceTip.HideWithin(_idleSand.transform);
        }
        _idleSand.gameObject.SetActive(sand);
        _idleRewardText.text = string.Empty;
        if (count == 0)
        {
            _idleRewardText.text = LocalizationManager.Text(preview == null ? "idle.checking" : "idle.none");
        }
        if (sand)
        {
            BindResource(_idleSand, AssetType.AllCardPoint);
            _idleSand.SetInlineReward(preview[0].amount);
            _idleSandName.text = LocalizationManager.Text("currency.all_card_point");
            count = 0;
        }
        ArrangeRewards(_idleItems, _idleRewardText.rectTransform, count, 3);
        for (int index = 0; index < count; index++)
        {
            ServerProgress.Grant item = preview[index];
            BindResource(_idleItems[index], item.currency.ToAssetType(), item.unitKey);
            _idleItems[index].SetReward(item.amount);
        }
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
            SetIdleClaimAvailable(false);
        }
    }
}
