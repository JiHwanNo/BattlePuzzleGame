using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>숲속 친구들 상점과 개봉 화면. 결제, 후보 공개, 지급 시점은 서버 응답으로만 전환한다.</summary>
internal sealed partial class ForestPackView : MonoBehaviour
{
    [SerializeField] internal RectTransform Root;
    [SerializeField] internal RectTransform Content;
    [SerializeField] internal RawImage Grove;
    [SerializeField] internal TMP_Text Heading;
    [SerializeField] internal TMP_Text Title;
    [SerializeField] internal GameObject Shop;
    [SerializeField] internal TMP_Text StoreTitle;
    [SerializeField] internal TMP_Text Balance;
    [SerializeField] internal TMP_Text Guide;
    [SerializeField] internal TMP_Text[] Offers;
    [SerializeField] internal TMP_Text[] Prices;
    [SerializeField] internal Button[] Purchases;
    [SerializeField] internal RawImage[] Backs;
    [SerializeField] internal RawImage[] Coins;
    [SerializeField] internal Image[] Panels;
    [SerializeField] internal ForestPackCard[] Choices;
    [SerializeField] internal Button[] Picks;
    [SerializeField] internal ForestPackCard[] Rewards;
    [SerializeField] internal ForestPackCard Feature;
    [SerializeField] internal RawImage[] Sparks;
    [SerializeField] internal CanvasGroup Actions;
    [SerializeField] internal Button MainAction;
    [SerializeField] private Sprite _okSprite;
    [SerializeField] internal TMP_Text ActionLabel;
    [SerializeField] internal Button Fast;
    [SerializeField] internal TMP_Text FastLabel;
    [SerializeField] internal TMP_Text Hint;
    [SerializeField] internal CanvasGroup Controls;

    private static readonly int[] Sizes = { 1, 5, 10 };
    private const float DealScale = 1.08f;
    private LobbyDefenseView _field;
    private LobbyNavigation _navigation;
    private Texture2D _back;
    private Texture2D _front;
    private UILayout.Viewport _viewport;
    [SerializeField] private RectTransform _purchasePrompt;
    [SerializeField] private RectTransform _purchasePanel;
    [SerializeField] private TMP_Text _purchaseTitle;
    [SerializeField] private TMP_Text _purchaseMessage;
    [SerializeField] private TMP_Text _purchaseConfirm;
    [SerializeField] private TMP_Text _purchaseCancel;
    [SerializeField] private Button _cancelButton;
    private LobbyDefenseBoard.Progress _purchaseBoard;
    private int _purchaseCount;
    private ulong _purchasePrice;
    private ulong? _gold;
    private int _freeSlots = -1;
    private bool _locked;
    private bool _summary;
    private bool _awaiting;
    private static ServerProgress.PackState Pack => ServerProgress.Pack;

    /// <summary>상점과 개봉에 필요한 원화를 처음 열 때 한 번만 준비한다.</summary>
    internal void Open(LobbyDefenseView field, LobbyNavigation navigation)
    {
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        if (_field == null)
        {
            _field = field;
            _navigation = navigation;
            AssetManager assets = AssetManager.Instance;
            _back = assets.LoadAsset<Texture2D>("ForestPackBack");
            _front = assets.LoadAsset<Texture2D>("LobbyInventoryCard");
            Grove.texture = assets.LoadAsset<Texture2D>("ForestPackGrove");
            Texture2D resources = assets.LoadAsset<Texture2D>("LobbyResourceBar");
            foreach (RawImage coin in Coins)
            {
                coin.texture = resources;
            }
            foreach (RawImage back in Backs)
            {
                back.texture = _back;
            }
            foreach (Image panel in Panels)
            {
                if (panel.sprite == null)
                {
                    ForestPackEffect.Round(panel, Grove.canvas.referencePixelsPerUnit);
                }
            }
            foreach (RawImage star in Sparks)
            {
                star.texture = field.CardIcons;
                star.uvRect = LobbyDefenseView.CardIconRegion(1);
            }
        }
        Run(Resume());
    }

    /// <summary>미완료 묶음은 재결제 없이 남은 장수부터 이어간다.</summary>
    private IEnumerator Resume()
    {
        if (Pack == null)
        {
            Page("", "");
            StoreTitle.text = LocalizationManager.Text("pack.title");
            Shop.SetActive(true);
            PopupMotion.Play(Shop.transform);
            _gold = null;
            RefreshShop();
            yield break;
        }
        else if (Pack.Won.Length == Pack.Total)
        {
            if (Pack.Total == 1)
            {
                yield return Reveal();
            }
            else
            {
                yield return Results();
            }
        }
        else
        {
            yield return Deal();
        }
    }

    /// <summary>안전 영역 안에서 800×1422 구성의 비율을 유지한다.</summary>
    private void Update()
    {
        if (UILayout.TryUpdate(ref _viewport, Root.rect.size))
        {
            Rect safe = _viewport.SafeArea;
            Content.anchoredPosition = safe.center - Root.rect.size * .5f;
            Content.localScale = Vector3.one * Mathf.Min(safe.width / 800f, safe.height / 1422f);
        }
    }

    /// <summary>전투 보상 또는 서버 거래로 변한 골드와 수집 여유만 동기화한다.</summary>
    internal void RefreshStock()
    {
        if (isActiveAndEnabled && Shop.activeSelf && (_gold != _field.Board.Gold || _freeSlots != _field.Board.FreeCardSlots))
        {
            RefreshShop();
        }
    }

    /// <summary>골드와 빈칸이 묶음 전체에 충분할 때만 구매를 허용하고 공간이 부족하면 남은 칸을 안내한다.</summary>
    private void RefreshShop()
    {
        _gold = _field.Board.Gold;
        _freeSlots = _field.Board.FreeCardSlots;
        Balance.text = _gold.Value.ToString("N0");
        for (int i = 0; i < Sizes.Length; i++)
        {
            bool valid = SpendingCosts.Current.TryGetDrawCost(Sizes[i], out ulong cost);
            Offers[i].text = LocalizationManager.Text("pack.buy", Sizes[i]);
            Prices[i].text = valid ? cost.ToString("N0") : LocalizationManager.Text("lobby.profile_blank");
            Purchases[i].interactable = valid && cost <= _gold && Sizes[i] <= _freeSlots;
        }
        if (_freeSlots == 0)
        {
            Guide.text = LocalizationManager.Text("pack.full", _field.Board.CardInventoryLimit);
        }
        else if (_freeSlots < Sizes[Sizes.Length - 1] && Purchases[0].interactable)
        {
            Guide.text = LocalizationManager.Text("pack.space", _freeSlots);
        }
        else
        {
            Guide.text = LocalizationManager.Text(Purchases[0].interactable ? "pack.guide" : "pack.poor");
        }
    }

    /// <summary>구매 전 상점만 닫을 수 있다.</summary>
    [Preserve]
    public void Close()
    {
        if (!_locked && Pack == null)
        {
            CancelPurchase();
            gameObject.SetActive(false);
        }
    }

    /// <summary>버튼의 수량 <paramref name="value"/>에 해당하는 총액을 결제 전에 보여 준다.</summary>
    [Preserve]
    public void Buy(string value)
    {
        if (_locked || _purchaseCount != 0 || Pack != null || !Shop.activeSelf ||
            !int.TryParse(value, out int count) || !SpendingCosts.Current.TryGetDrawCost(count, out ulong cost) ||
            cost > _field.Board.Gold || count > _field.Board.FreeCardSlots)
        {
            return;
        }
        _purchaseBoard = ServerProgress.Board;
        _purchaseCount = count;
        _purchasePrice = cost;
        _purchaseTitle.text = LocalizationManager.Text("pack.title");
        _purchaseMessage.text = LocalizationManager.Text("pack.ask", count, cost);
        _purchaseConfirm.text = LocalizationManager.Text("pack.purchase");
        _purchaseCancel.text = LocalizationManager.Text("common.cancel");
        Controls.interactable = false;
        PopupMotion.Open(_purchasePrompt.gameObject, _purchasePanel);
        _cancelButton.Select();
    }

    /// <summary>구매 의사를 철회하고 결제 없이 상점으로 돌아간다.</summary>
    [Preserve]
    public void CancelPurchase()
    {
        _purchaseCount = 0;
        _purchaseBoard = null;
        _purchasePrompt.gameObject.SetActive(false);
        Controls.interactable = !_locked;
    }

    /// <summary>같은 계정과 가격을 확인하고 대기 중인 주문을 한 번만 보낸다.</summary>
    [Preserve]
    public void ConfirmPurchase()
    {
        if (_locked || _purchaseCount == 0)
        {
            return;
        }
        int count = _purchaseCount;
        bool sameBoard = _purchaseBoard == ServerProgress.Board;
        CancelPurchase();
        if (sameBoard && Pack == null && Shop.activeSelf)
        {
            Run(Submit("packBuy", count));
        }
    }

    /// <summary>실제 후보 정보는 서버 응답에서만 받는다.</summary>
    [Preserve]
    public void Pick(string value)
    {
        if (!_locked && Pack != null && int.TryParse(value, out int index) &&
            (uint)index < 5 && Picks[index].interactable)
        {
            Run(Submit("packPick", index));
        }
    }

    /// <summary>현재 팩을 포함하여 남은 후보를 서버에서 자동 선택한다.</summary>
    [Preserve]
    public void Skip()
    {
        if (!_locked && Pack != null && Pack.Total > 1 && Pack.Won.Length < Pack.Total)
        {
            Run(Submit("packSkip", 0));
        }
    }

    /// <summary>강조 연출 확인, 다음 팩, 결과 모음 또는 인벤토리로 이동한다.</summary>
    [Preserve]
    public void Next()
    {
        if (_awaiting)
        {
            _awaiting = false;
        }
        else if (!_locked && Pack != null)
        {
            if (_summary || Pack.Total == 1)
            {
                Run(Submit("packDone", 0));
            }
            else
            {
                Run(Pack.Won.Length == Pack.Total ? Results() : Deal());
            }
        }
    }

    /// <summary>입력 직후 잠그고 한 번에 한 동작만 실행한다.</summary>
    private void Run(IEnumerator action)
    {
        _locked = true;
        Controls.interactable = false;
        StartCoroutine(Execute(action));
    }

    /// <summary>서버 처리와 표시가 모두 끝난 뒤 다음 입력을 받는다.</summary>
    private IEnumerator Execute(IEnumerator action)
    {
        yield return action;
        _locked = false;
        Controls.interactable = true;
    }

    /// <summary>방어 진행 요청과 겹치지 않게 기다리고, 연결 오류는 공용 재시도 흐름이 복구한다.</summary>
    private IEnumerator Submit(string kind, int value)
    {
        ServerProgress.PackState expected = Pack;
        LobbyDefenseBoard.Progress board = ServerProgress.Board;
        int before = expected == null ? 0 : expected.Won.Length;
        while (ServerProgress.Busy)
        {
            yield return null;
        }
        if (!ServerProgress.CanAct || board != ServerProgress.Board || expected != Pack ||
            (Pack != null && before != Pack.Won.Length))
        {
            yield break;
        }
        if (kind == "packBuy" && (!SpendingCosts.Current.TryGetDrawCost(value, out ulong cost) ||
            cost != _purchasePrice || board.Gold < cost || value > _field.Board.FreeCardSlots))
        {
            RefreshShop();
            yield break;
        }
        ServerProgress.Send(kind, value, before);
        while (ServerProgress.Busy || ServerProgress.Failed)
        {
            yield return null;
        }
        if (kind == "packDone" && Pack == null)
        {
            _locked = false;
            Controls.interactable = true;
            gameObject.SetActive(false);
            _navigation.ShowPackCards();
            yield break;
        }
        if (kind == "packBuy" || Pack == null || Pack.Won.Length <= before)
        {
            yield return Resume();
            yield break;
        }
        if (kind == "packSkip")
        {
            yield return AutoOpen(before);
            for (int i = before; i < Pack.Total; i++)
            {
                if (Pack.Won[i].StarCount == 4)
                {
                    bool more = System.Array.FindIndex(Pack.Won, i + 1, card => card.StarCount == 4) >= 0;
                    yield return Spotlight(Pack.Won[i], more ? "pack.another" : "pack.summary");
                }
            }
            yield return Results();
        }
        else
        {
            if (Pack.Won[before].StarCount == 4)
            {
                yield return Spotlight(Pack.Won[before], "pack.reveal");
            }
            yield return Reveal();
        }
    }

    /// <summary>단계가 바뀌면 이전 카드와 입력 영역을 숨기고 머리말과 제목을 교체한다.</summary>
    private void Page(string heading, string title)
    {
        Heading.text = heading;
        Title.text = title;
        Title.alpha = 1f;
        _summary = false;
        Shop.SetActive(false);
        MainAction.gameObject.SetActive(false);
        Fast.gameObject.SetActive(false);
        Feature.gameObject.SetActive(false);
        Hint.text = "";
        Actions.alpha = 1f;
        foreach (Button pick in Picks)
        {
            pick.gameObject.SetActive(false);
        }
        foreach (ForestPackCard card in Choices)
        {
            card.gameObject.SetActive(false);
        }
        foreach (ForestPackCard card in Rewards)
        {
            card.gameObject.SetActive(false);
        }
    }

    /// <summary>팩의 현재 순번을 머리말로 쓰고 바로 아래에 다음 행동을 안내한다.</summary>
    private void Opening(int index)
    {
        Page(LocalizationManager.Text("pack.count", index, Pack.Total), LocalizationManager.Text("pack.choose"));
    }

    /// <summary>다음 동작과 자동 개봉을 나란히 표시하고 하나만 쓸 때는 가운데에 놓는다.</summary>
    private void Buttons(string next, bool skip)
    {
        bool both = next != null && skip;
        MainAction.gameObject.SetActive(next != null);
        Fast.gameObject.SetActive(skip);
        if (next != null)
        {
            MainAction.transform.localScale = Vector3.one;
            bool confirm = next == "pack.confirm";
            MainAction.image.overrideSprite = confirm ? _okSprite : null;
            ActionLabel.color = confirm ? LagoonUI.ConfirmInk : new Color32(92, 54, 30, 255);
            ActionLabel.text = LocalizationManager.Text(next);
            ((RectTransform)MainAction.transform).SetFrame(new Vector2(both ? 149 : 0, -518),
                new Vector2(both ? 361 : 522, 99));
        }
        if (skip)
        {
            Fast.transform.localScale = Vector3.one;
            FastLabel.fontSizeMax = both ? 29f : 33f;
            FastLabel.text = LocalizationManager.Text("pack.skip");
            ((RectTransform)Fast.transform).SetFrame(new Vector2(both ? -188 : 0, -518),
                new Vector2(both ? 278 : 375, 99));
            Hint.text = LocalizationManager.Text("pack.auto", Pack.Total - Pack.Won.Length);
        }
    }
}
