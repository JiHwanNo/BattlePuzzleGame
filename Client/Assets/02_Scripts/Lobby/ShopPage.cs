using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Offer = SpendingCosts.ShopOffer;

/// <summary>일반·유료 상점을 표시하고 서버가 승인한 상품만 수령 상태로 바꾼다.</summary>
internal sealed class ShopPage : MonoBehaviour
{
    /// <summary>상품 번호에 대응하는 프리팹의 표시 영역이다.</summary>
    [Serializable]
    private sealed class Slot
    {
        public TMP_Text Name;
        public TMP_Text Quantity;
        public TMP_Text Price;
        public RawImage Icon;
    }

    /// <summary>프리팹의 고정 번역 키를 표시 대상과 연결한다.</summary>
    [Serializable]
    private sealed class Caption
    {
        public TMP_Text Label;
        public string Key;
    }

    [SerializeField] private Image[] _surfaces;
    [SerializeField] private RawImage[] _currencies;
    [SerializeField] private RawImage[] _sand;
    [SerializeField] private RawImage _forestBanner;
    [SerializeField] private RawImage _starterBanner;
    [SerializeField] private RawImage _shopIcon;
    [SerializeField] private Caption[] _captions;
    [SerializeField] private Image[] _tabs;
    [SerializeField] private TMP_Text[] _tabNames;
    [SerializeField] private ScrollRect[] _lists;
    [SerializeField] private TMP_Text _packPrice;
    [SerializeField] private TMP_Text _giftNote;
    [SerializeField] private TMP_Text _giftLabel;
    [SerializeField] private Image _giftButton;
    [SerializeField] private Slot[] _items;
    [SerializeField] private TMP_Text[] _discounts;
    [SerializeField] private Button[] _deals;
    [SerializeField] private GameObject[] _priceIcons;
    [SerializeField] private GameObject _dialog;
    [SerializeField] private RectTransform _purchasePanel;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Text _description;
    [SerializeField] private RawImage _preview;
    [SerializeField] private TMP_Text _total;
    [SerializeField] private TMP_Text _saving;
    [SerializeField] private TMP_Text _balance;
    [SerializeField] private Button _buy;
    [SerializeField] private Button _close;
    [SerializeField] private TMP_Text _closeText;
    [SerializeField] private Sprite _okSprite;
    private Action _draw;
    private int _mask = -1;
    private long _resetUtc;
    private Coroutine _resetTimer;
    private int _selected = -1;
    private int _pending = -1;
    private ulong? _shownBalance;
    private bool _claimRequested;
    private readonly System.Collections.Generic.HashSet<RawImage> _loadingBanners = new System.Collections.Generic.HashSet<RawImage>();

    /// <summary>상점 전용 배너는 해당 화면을 열 때만 요청한다. 탭을 떠나도 로비가 응답을 보관한다.</summary>
    internal void PrepareBanners(MonoBehaviour owner)
    {
        PrepareBanner(owner, _forestBanner, "Texture/UI/Lobby/ShopForest");
        PrepareBanner(owner, _starterBanner, "Texture/UI/Lobby/ShopStarter");
    }

    /// <summary>첫 표시까지 <paramref name="image"/>를 숨기고 <paramref name="owner"/> 수명 안에서 <paramref name="path"/>를 읽는다.</summary>
    private void PrepareBanner(MonoBehaviour owner, RawImage image, string path)
    {
        if (image.texture != null || !_loadingBanners.Add(image))
        {
            return;
        }
        image.enabled = false;
        owner.StartCoroutine(AssetManager.Instance.LoadResourceAsync<Texture2D>(path, texture =>
        {
            _loadingBanners.Remove(image);
            image.texture = texture;
            image.enabled = texture != null;
        }));
    }

    /// <summary>공유 원화와 가격표를 연결하고 기존 뽑기 동작 <paramref name="draw"/>를 유지한다.</summary>
    internal void Bind(Action draw)
    {
        _draw = draw;
        foreach (Image panel in _surfaces)
        {
            LagoonUI.PrepareSurface(panel);
        }
        foreach (Caption caption in _captions)
        {
            caption.Label.text = LocalizationManager.Text(caption.Key);
        }
        _shopIcon.texture = AssetManager.Instance.LoadResource<Texture2D>("Texture/UI/Lobby/CreamIcons");
        Texture2D currency = AssetManager.Instance.LoadAsset<Texture2D>("LobbyResourceBar");
        Texture2D points = AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardPoints");
        foreach (RawImage icon in _currencies)
        {
            icon.texture = currency;
        }
        foreach (RawImage icon in _sand)
        {
            icon.texture = points;
        }
        _packPrice.text = SpendingCosts.Current.CardDrawGold.ToString(CultureInfo.InvariantCulture);
        for (int id = 1; id <= _items.Length; id++)
        {
            Offer item = SpendingCosts.Current.Shop[id];
            Slot slot = _items[id - 1];
            slot.Name.text = NameOf(item);
            slot.Quantity.text = Contents(item);
            slot.Price.text = Price(item);
            if (item.Original > 0)
            {
                _discounts[id - 1].text = LocalizationManager.Text("shop.discount", item.Discount);
            }
        }
        SwitchTab(0);
        RefreshDaily();
        ScheduleReset();
    }

    /// <summary>상품 <paramref name="item"/>의 기본 이름 또는 묶음 이름을 표시한다.</summary>
    private static string NameOf(Offer item)
    {
        switch (item.Id)
        {
            case 7: return LocalizationManager.Text("shop.healing");
            case 8:
            case 14: return LocalizationManager.Text("shop.growth");
            case 12: return LocalizationManager.Text("shop.starter");
            case 13: return LocalizationManager.Text("shop.adventure");
        }
        if (item.Sand > 0 || item.Coins > 0 || item.Diamonds > 0)
        {
            return LocalizationManager.Text(item.Sand > 0 ? "shop.sand" : item.Coins > 0 ? "shop.gold" : "currency.dia");
        }
        return LocalizationManager.Text("shop.potion", item.Potion10 > 0 ? 10 : item.Potion30 > 0 ? 30 : item.Potion50 > 0 ? 50 : 100);
    }

    /// <summary>상세 확인과 상품 타일에 같은 <paramref name="item"/> 수량을 쓴다.</summary>
    private static string Contents(Offer item)
    {
        string potion = LocalizationManager.Text("shop.potion", 30);
        string sand = LocalizationManager.Text("shop.sand");
        string dia = LocalizationManager.Text("currency.dia");
        switch (item.Id)
        {
            case 7: return LocalizationManager.Text("shop.bundle_lines", potion, item.Potion30, LocalizationManager.Text("shop.potion", 50), item.Potion50);
            case 8: return LocalizationManager.Text("shop.bundle_lines", potion, item.Potion30, sand, item.Sand);
            case 12: return LocalizationManager.Text("shop.bundle_currency", dia, item.Diamonds, LocalizationManager.Text("shop.gold"), item.Coins);
            case 13: return LocalizationManager.Text("shop.bundle_lines", dia, item.Diamonds, potion, item.Potion30);
            case 14: return LocalizationManager.Text("shop.bundle_lines", dia, item.Diamonds, sand, item.Sand);
        }
        decimal count = (decimal)item.Potion10 + item.Potion30 + item.Potion50 + item.Potion100 + item.Sand + item.Coins + item.Diamonds;
        return LocalizationManager.Text("shop.quantity", count);
    }

    /// <summary>원화 상품은 표시가, 할인 상품은 원가와 <paramref name="item"/> 실제 결제액을 보여 준다.</summary>
    private static string Price(Offer item)
    {
        if (item.Currency == "krw")
        {
            return LocalizationManager.Text("shop.krw", item.Price);
        }
        return item.Original == 0 ? item.Price.ToString(CultureInfo.InvariantCulture) :
            LocalizationManager.Text("shop.discount_price", item.Original, item.Price);
    }

    /// <summary>선택한 <paramref name="tab"/>의 맨 위로 이동한다.</summary>
    private void SwitchTab(int tab)
    {
        for (int i = 0; i < _lists.Length; i++)
        {
            bool selected = i == tab;
            _lists[i].gameObject.SetActive(selected);
            LagoonUI.SetTab(_tabs[i], _tabNames[i], selected);
        }
        _lists[tab].StopMovement();
        _lists[tab].verticalNormalizedPosition = 1f;
    }

    /// <summary>무료 수령 뒤 광고 안내로 바꾸고 일일 할인 상품은 구매한 칸만 잠근다.</summary>
    private void RefreshDaily()
    {
        _mask = ServerProgress.ShopMask;
        bool claimed = (_mask & 1) != 0;
        _giftLabel.text = LocalizationManager.Text(claimed ? "shop.ad" : "shop.free");
        _giftLabel.color = claimed ? new Color32(10, 70, 96, 255) : new Color32(92, 54, 30, 255);
        _giftNote.text = LocalizationManager.Text(claimed ? "shop.ad_note" : "shop.free_note", SpendingCosts.Current.Shop[0].Coins);
        _giftButton.color = claimed ? new Color32(180, 244, 255, 255) : Color.white;
        for (int i = 0; i < _deals.Length; i++)
        {
            Offer item = SpendingCosts.Current.Shop[i + 1];
            bool sold = (_mask & item.DailyBit) != 0;
            _deals[i].interactable = !sold;
            _priceIcons[i].SetActive(!sold);
            _items[i].Price.text = sold ? LocalizationManager.Text("shop.sold") : Price(item);
        }
    }

    /// <summary>프리팹 버튼의 <paramref name="value"/>로 탭, 이동, 수령, 구매를 구분한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void Click(string value)
    {
        if (_pending >= 0)
        {
            return;
        }
        switch (value)
        {
            case "basic": SwitchTab(0); return;
            case "paid": SwitchTab(1); return;
            case "draw": _draw(); return;
            case "top":
            case "more":
                _lists[0].StopMovement();
                _lists[0].verticalNormalizedPosition = value == "top" ? 1f : 0f;
                return;
            case "close": Close(); return;
            case "confirm": Submit(); return;
        }
        if (int.TryParse(value, out int id))
        {
            if (_mask != ServerProgress.ShopMask)
            {
                RefreshDaily();
            }
            _claimRequested = id == 0 && (_mask & 1) == 0;
            Show(id);
            if (_claimRequested)
            {
                Submit();
            }
        }
    }

    /// <summary>상품 <paramref name="id"/>의 구성과 할인액을 표시하고 연결되지 않은 외부 결제는 안내만 한다.</summary>
    private void Show(int id)
    {
        _selected = id;
        Offer item = SpendingCosts.Current.Shop[id];
        bool external = item.Currency == "krw" || (id == 0 && (_mask & 1) != 0);
        RawImage icon = id == 0 ? _currencies[0] : _items[id - 1].Icon;
        _preview.texture = icon.texture;
        _preview.uvRect = icon.uvRect;
        _preview.rectTransform.sizeDelta = new Vector2(icon.rectTransform.rect.width / icon.rectTransform.rect.height * 136f, 136f);
        string contents = Contents(item);
        bool bundle = id is 7 or 8 or 12 or 13 or 14;
        _title.text = bundle ? NameOf(item) : LocalizationManager.Text("common.pair_double", NameOf(item), contents);
        _description.text = bundle ? contents : LocalizationManager.Text(item.Coins > 0 ? "shop.gold_note" :
            item.Sand > 0 ? "shop.sand_note" : item.Diamonds > 0 ? "shop.charge" : "shop.potion_note");
        string unit = LocalizationManager.Text(item.Currency == "dia" ? "currency.dia" : "shop.gold");
        if (id == 0)
        {
            _total.text = LocalizationManager.Text("shop.gift");
        }
        else
        {
            _total.text = item.Currency == "krw" ? Price(item) : LocalizationManager.Text("common.pair_space", Price(item), unit);
        }
        _saving.text = item.Original == 0 ? "" : LocalizationManager.Text("shop.saving_total", item.Discount,
            LocalizationManager.Text("shop.saving", item.Original - item.Price, unit));
        _balance.text = external ? LocalizationManager.Text(id == 0 ? "shop.ad_wait" : "shop.cash_wait") : "";
        _shownBalance = null;
        PopupMotion.Open(_dialog, _purchasePanel);
        ShowConfirm(!external && !_claimRequested);
        if (_claimRequested)
        {
            _total.text = LocalizationManager.Text("shop.sending");
        }
        _close.interactable = true;
        RefreshBalance();
    }

    /// <summary>구매 선택과 전송 전 수령 대기는 닫기, 단독 안내와 처리 결과는 확인으로 표시한다.</summary>
    private void ShowConfirm(bool show)
    {
        _buy.gameObject.SetActive(show);
        LagoonUI.SetDismiss(_close, _closeText, _okSprite, !show && !_claimRequested);
        RectTransform close = (RectTransform)_close.transform;
        float x = ((RectTransform)_buy.transform).anchoredPosition.x;
        close.anchoredPosition = new Vector2(show ? -x : 0f, close.anchoredPosition.y);
    }

    /// <summary>전투 보상으로 구매 가능 여부가 바뀌면 확인 창의 잔액과 확정 버튼을 갱신한다.</summary>
    private void RefreshBalance()
    {
        if (!_buy.gameObject.activeSelf)
        {
            return;
        }
        Offer item = SpendingCosts.Current.Shop[_selected];
        ulong balance = item.Currency == "dia" ? UserDataManager.Instance.Profile.TotalDia : ServerProgress.Board.Gold;
        if (_shownBalance != balance && _selected != 0)
        {
            _shownBalance = balance;
            string unit = LocalizationManager.Text(item.Currency == "dia" ? "currency.dia" : "shop.gold");
            _balance.text = LocalizationManager.Text(balance >= item.Price ? "shop.balance" : "shop.short",
                balance >= item.Price ? balance - item.Price : item.Price - balance, unit);
        }
        _buy.interactable = balance >= item.Price && ServerProgress.CanAct;
    }

    /// <summary>서버 응답을 기다리는 동안에는 확정 버튼으로 중복 구매할 수 없다.</summary>
    private void Submit()
    {
        if (_resetUtc > 0 && ServerProgress.Now >= _resetUtc)
        {
            RefreshState();
            return;
        }
        RefreshBalance();
        if (!ServerProgress.CanAct || _mask != ServerProgress.ShopMask ||
            (!_claimRequested && (!_buy.gameObject.activeSelf || !_buy.interactable)))
        {
            return;
        }
        _claimRequested = false;
        _pending = ServerProgress.ShopReceipts;
        ShowConfirm(false);
        _close.interactable = false;
        _total.text = LocalizationManager.Text("shop.sending");
        ServerProgress.Send("shop", _selected, SpendingCosts.ShopDay(ServerProgress.Now));
    }

    /// <summary>상점을 열 때 놓친 영업일과 잔액을 확인한다.</summary>
    private void OnEnable()
    {
        if (_draw != null)
        {
            RefreshState();
        }
    }

    /// <summary>서버 시각으로 다음 한국 자정을 한 번 예약한다.</summary>
    private void ScheduleReset()
    {
        long reset = ServerProgress.ShopResetUtc;
        if (!isActiveAndEnabled || (_resetTimer != null && _resetUtc == reset))
        {
            return;
        }
        if (_resetTimer != null)
        {
            StopCoroutine(_resetTimer);
        }
        _resetUtc = reset;
        _resetTimer = StartCoroutine(WaitForReset());
    }

    /// <summary>자정에 열려 있던 이전 상품의 확인창을 닫고 당일 구매 가능 여부를 반영한다.</summary>
    private System.Collections.IEnumerator WaitForReset()
    {
        yield return new WaitForSecondsRealtime(Math.Max(1L, _resetUtc - ServerProgress.Now));
        _resetTimer = null;
        RefreshState();
    }

    /// <summary>구매·잔액 변경·복귀와 영업일 경계에만 저장된 상품 상태를 대조한다.</summary>
    internal void RefreshState()
    {
        if (isActiveAndEnabled && _resetUtc != 0 && ServerProgress.Now >= _resetUtc && _pending < 0)
        {
            Close();
        }
        ScheduleReset();
        if (_mask != ServerProgress.ShopMask)
        {
            RefreshDaily();
        }
        if (_pending >= 0 && _pending != ServerProgress.ShopReceipts)
        {
            _pending = -1;
            _close.interactable = true;
            _total.text = LocalizationManager.Text(_selected == 0 ? "shop.received" : "shop.completed");
            _balance.text = "";
        }
        if (_dialog.activeSelf && _pending < 0)
        {
            if (_claimRequested)
            {
                Submit();
            }
            else
            {
                RefreshBalance();
            }
        }
    }

    /// <summary>서버에 보내기 전인 무료 수령 대기도 함께 취소한다.</summary>
    private void Close()
    {
        _claimRequested = false;
        _dialog.SetActive(false);
    }

    /// <summary>상점에서 나갈 때 미확정 구매 창을 닫는다.</summary>
    private void OnDisable()
    {
        if (_resetTimer != null)
        {
            StopCoroutine(_resetTimer);
            _resetTimer = null;
        }
        Close();
    }
}
