using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>재화 아이콘과 함께 보유량이나 지급량을 표시하고 누르면 공용 말풍선으로 용도를 안내한다.</summary>
internal sealed class UIResourceAmount : MonoBehaviour
{
    [SerializeField] private Button _button;
    [SerializeField] private Image _surface;
    [SerializeField] private RawImage _icon;
    [SerializeField] private TMP_Text _amount;
    [SerializeField] private TMP_Text _delta;
    [SerializeField] private TMP_Text _caption;
    [SerializeField] private string _captionKey;
    [SerializeField] private bool _horizontal;
    [SerializeField, Range(.01f, 1f)] private float _tipHeightRatio = .11f;
    private UIResourceTooltip _tip;
    private string _descriptionKey;
    private string _unitNameKey;
    private static readonly Color Ink = new Color32(13, 67, 79, 255);
    private static readonly Color Debit = new Color32(166, 48, 45, 255);
    private static readonly Color Credit = new Color32(0, 106, 75, 255);

    /// <summary><paramref name="atlas"/>의 <paramref name="region"/>과 배경 <paramref name="tint"/>를 표시하고 <paramref name="tip"/>에 쓸
    /// <paramref name="descriptionKey"/>와 전용 재료의 카드 이름 키 <paramref name="unitNameKey"/>를 연결한다.</summary>
    internal void Bind(UIResourceTooltip tip, Texture atlas, Rect region, Color tint, string descriptionKey, string unitNameKey = null)
    {
        if (_tip != null)
        {
            _tip.HideWithin(transform);
        }
        _tip = tip;
        _descriptionKey = descriptionKey;
        _unitNameKey = unitNameKey;
        _icon.texture = atlas;
        _icon.uvRect = region;
        _icon.enabled = atlas != null;
        if (string.IsNullOrEmpty(_captionKey))
        {
            LagoonUI.Surface(_surface, tint);
        }
        else
        {
            _caption.gameObject.SetActive(true);
            _caption.text = LocalizationManager.Text(_captionKey);
        }
    }

    /// <summary>지급 알림에는 받은 수량 <paramref name="amount"/>만 표시한다.</summary>
    internal void SetReward(ulong amount)
    {
        _delta.gameObject.SetActive(false);
        _amount.color = Ink;
        _amount.text = LocalizationManager.Text("common.gain_grouped", amount);
    }

    /// <summary>팝업의 보상 칸 안에서는 아이콘 터치 영역을 유지하고 <paramref name="amount"/>를 이름 옆에 표시한다.</summary>
    internal void SetInlineReward(ulong amount)
    {
        _surface.color = Color.clear;
        _delta.gameObject.SetActive(false);
        _amount.text = LocalizationManager.Text("common.quantity", amount);
    }

    /// <summary>보유량 <paramref name="balance"/>과 증감량 <paramref name="delta"/>로 거래 전후를 표시한다. 부족하면 보유량과 필요량을 나란히 둔다.</summary>
    internal void SetBalance(decimal balance, decimal delta = 0)
    {
        bool shortfall = balance + delta < 0;
        bool showDelta = delta != 0 && !shortfall;
        _delta.gameObject.SetActive(showDelta);
        if (_horizontal)
        {
            RectTransform caption = _caption.rectTransform;
            float right = showDelta ? _delta.rectTransform.anchorMin.x : _amount.rectTransform.anchorMax.x;
            caption.SetAnchors(_amount.rectTransform.anchorMin.x, caption.anchorMin.y, right, caption.anchorMax.y);
        }
        _amount.color = shortfall ? Debit : Ink;
        if (shortfall)
        {
            _amount.text = LocalizationManager.Text("common.progress_grouped", balance, -delta);
            return;
        }
        if (delta == 0)
        {
            _amount.text = balance.ToString("N0");
            return;
        }
        _delta.color = delta > 0 ? Credit : Debit;
        _delta.text = LocalizationManager.Text("common.signed", delta);
        _amount.text = LocalizationManager.Text("growth.next", balance.ToString("N0"), (balance + delta).ToString("N0"));
    }

    /// <summary>거래 선택은 유지하고 이 아이콘의 용도만 안내한다. 아래쪽 보충과 확정 버튼을 가리지 않도록 위쪽을 우선한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ShowDescription()
    {
        string description = _unitNameKey == null
            ? LocalizationManager.Text(_descriptionKey)
            : LocalizationManager.Text(_descriptionKey, LocalizationManager.Text(_unitNameKey));
        _tip.ShowText(_button, description, true, heightRatio: _tipHeightRatio);
    }
}
