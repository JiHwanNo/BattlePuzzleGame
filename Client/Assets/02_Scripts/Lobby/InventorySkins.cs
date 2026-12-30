using System;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>인벤토리의 스킨 조합을 미리 보고 서버에서 승인한 소유와 장착 상태만 표시한다.</summary>
internal sealed class InventorySkins : MonoBehaviour
{
    [SerializeField] internal Button Tab;
    [SerializeField] internal GameObject Panel;
    [SerializeField] private PuzzleSkins _styles;
    [SerializeField] private TMP_Text _tabLabel;
    [SerializeField] private Image[] _surfaces;
    [SerializeField] private TMP_Text[] _captions;
    [SerializeField] private Image[] _tabs;
    [SerializeField] private TMP_Text[] _tabLabels;
    [SerializeField] private Image[] _blocks;
    [SerializeField] private Image[] _tiles;
    [SerializeField] private Image[] _samples;
    [SerializeField] private Image[] _shortcuts;
    [SerializeField] private RawImage[] _fields;
    [SerializeField] private RawImage[] _gems;
    [SerializeField] private GameObject[] _ticks;
    [SerializeField] private Image[] _borders;
    [SerializeField] private TMP_Text[] _names;
    [SerializeField] private TMP_Text[] _badges;
    [SerializeField] private TMP_Text[] _menuCounts;
    [SerializeField] private TMP_Text _combination;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Text _count;
    [SerializeField] private TMP_Text _defaultLabel;
    [SerializeField] private Button _apply;
    [SerializeField] private TMP_Text _applyLabel;
    [SerializeField] private GameObject _grid;
    [SerializeField] private GameObject _shade;
    [SerializeField] private RectTransform _menu;
    [SerializeField] private RectTransform _confirm;
    [SerializeField] private TMP_Text _summary;
    [SerializeField] private Button _accept;
    [SerializeField] private TMP_Text _balance;
    private static readonly Color Active = new Color32(6, 105, 117, 255);
    private static readonly Color Mint = new Color32(159, 245, 222, 255);
    private static readonly Color Ink = new Color32(13, 67, 79, 255);
    private static readonly string[] FieldNames = { "skin.brook", "skin.willow", "skin.meadow" };
    private static readonly string[] FieldArt = { "LobbyBrookMeadow", "LobbyWillowMeadow", "LobbyBattleMeadow" };
    private readonly Sprite[] _colors = new Sprite[5];
    private Sprite _square;
    private Action<GameObject> _select;
    private int _category;
    private int _block;
    private int _board;
    private int _field;
    private bool _loading;
    private bool _artReady;
    private int _lastBlock;
    private int _lastBoard;
    private int _quotedBlock;
    private int _quotedBoard;
    private ulong _quotedBalance;
    private ulong _quoted;

    /// <summary>로비의 전환 함수와 공용 다이아 아이콘을 연결하고 고정 문구와 표면을 준비한다.</summary>
    internal void Bind(Action<GameObject> select, RawImage gem)
    {
        _select = select;
        foreach (Image surface in _surfaces)
        {
            LagoonUI.Surface(surface, surface.color);
        }
        foreach (TMP_Text caption in _captions)
        {
            caption.text = LocalizationManager.Text(caption.name);
        }
        foreach (RawImage image in _gems)
        {
            image.texture = gem.texture;
            image.uvRect = gem.uvRect;
        }
        Show(false);
    }

    /// <summary>스킨 탭을 열고 현재 장착한 조합으로 시작한다.</summary>
    [Preserve]
    public void OpenShelf() => _select(Panel);

    /// <summary>카드와 아이템에 맞춰 탭 상태를 바꾸고 새로 열 때만 원화를 요청한다.</summary>
    internal void Show(bool visible)
    {
        Panel.SetActive(visible);
        LagoonUI.Surface(Tab.image, visible ? Active : Mint);
        _tabLabel.color = visible ? Color.white : Ink;
        CloseDialog();
        if (visible)
        {
            _category = 0;
            _field = 0;
            RestorePuzzle();
            if (_artReady)
            {
                Refresh();
            }
            else
            {
                LoadArt();
                if (_loading)
                {
                    Refresh();
                }
            }
        }
    }

    /// <summary>표시 중 서버 승인 및 입력 잠금 변경을 반영한다.</summary>
    private void OnEnable()
    {
        ServerProgress.AvailabilityChanged += Refresh;
        if (Panel.activeSelf && _select != null)
        {
            RestorePuzzle();
            Refresh();
        }
    }

    /// <summary>페이지를 나가면 확인창과 구독을 닫는다.</summary>
    private void OnDisable()
    {
        ServerProgress.AvailabilityChanged -= Refresh;
        CloseDialog();
    }

    /// <summary>비동기 요청 중 중복 로드를 막고 실패한 원화는 탭 재진입 때 다시 요청한다.</summary>
    private void LoadArt()
    {
        if (_loading)
        {
            return;
        }
        _loading = true;
        FillField(_fields[1], LobbyFieldSkin.Current.Background);
        FillField(_fields[4], LobbyFieldSkin.Current.Background);
        FillField(_fields[5], LobbyFieldSkin.Current.Background);
        int pending = _colors.Length + 1;
        for (int i = 0; i <= _colors.Length; i++)
        {
            int index = i;
            AssetManager.Instance.LoadAssetAsync(new AssetManager.AssetArguments<Sprite>
            {
                address = index == _colors.Length ? "squareCell" : "Block_100-" + (index + 1),
                successCallback = sprite => Loaded(index, sprite),
                failedCallback = () => Loaded(index, null)
            });
        }

        /// <summary>요청이 모두 끝나면 다섯 색과 공용 타일을 한 번에 표시한다.</summary>
        void Loaded(int index, Sprite sprite)
        {
            if (this == null)
            {
                return;
            }
            if (index == _colors.Length)
            {
                _square = sprite;
            }
            else
            {
                _colors[index] = sprite;
            }
            if (--pending == 0)
            {
                _loading = false;
                _artReady = _square != null && Array.TrueForAll(_colors, color => color != null);
                Refresh();
            }
        }
    }

    /// <summary>등록 전인 배경은 선택해 볼 수 있게 원화만 미리 읽는다.</summary>
    private void LoadFields()
    {
        for (int i = 1; i < FieldArt.Length; i++)
        {
            int index = i;
            if (_fields[index + 1].texture != null)
            {
                continue;
            }
            AssetManager.Instance.LoadAssetAsync(new AssetManager.AssetArguments<Texture2D>
            {
                address = FieldArt[index],
                successCallback = texture => BindField(index, texture),
                failedCallback = () => BindField(index, null)
            });
        }
    }

    /// <summary>배경 원화 응답을 해당 썸네일과 현재 미리보기에만 적용한다.</summary>
    private void BindField(int index, Texture2D texture)
    {
        if (this != null)
        {
            FillField(_fields[index + 1], texture);
            Refresh();
        }
    }

    /// <summary>가로와 세로 원화 모두 비율을 유지하며 전장 중앙을 미리보기 영역에 채운다.</summary>
    private static void FillField(RawImage image, Texture texture)
    {
        image.texture = texture;
        image.enabled = texture != null;
        Rect area = image.rectTransform.rect;
        if (texture == null || area.width <= 0 || area.height <= 0)
        {
            return;
        }
        float ratio = area.width * texture.height / (area.height * texture.width);
        float width = Mathf.Min(1, ratio);
        float height = Mathf.Min(1, 1 / ratio);
        image.uvRect = new Rect((1 - width) / 2, (1 - height) / 2, width, height);
    }

    /// <summary>퍼즐 상태는 마지막 서버 영수증에서만 복원한다.</summary>
    private void RestorePuzzle()
    {
        _block = _lastBlock = ServerProgress.BlockSkin;
        _board = _lastBoard = ServerProgress.BoardSkin;
    }

    /// <summary>바로가기와 전체 목록에서 같은 분류를 연다.</summary>
    [Preserve]
    public void ChooseCategory(string value)
    {
        if (_confirm.gameObject.activeSelf)
        {
            return;
        }
        CloseDialog();
        _category = int.Parse(value);
        if (_category == 2)
        {
            LoadFields();
        }
        Refresh();
    }

    /// <summary>보유 상태와 관계없이 눌러 본 상품을 임시 조합에만 반영한다.</summary>
    [Preserve]
    public void PreviewSkin(string value)
    {
        if (_shade.activeSelf)
        {
            return;
        }
        int index = int.Parse(value);
        switch (_category)
        {
            case 0: _block = index; break;
            case 1: _board = index; break;
            case 2: _field = index; break;
        }
        Refresh();
    }

    /// <summary>현재 분류의 기본값 또는 장착 상태를 미리 본다.</summary>
    [Preserve]
    public void ResetPreview(string mode)
    {
        if (_shade.activeSelf)
        {
            return;
        }
        if (_category == 2)
        {
            _field = 0;
        }
        else if (mode == "default")
        {
            _block = _board = 0;
        }
        else
        {
            RestorePuzzle();
        }
        Refresh();
    }

    /// <summary>지금 볼 수 있는 모든 분류와 이후 추가할 항목을 표시한다.</summary>
    [Preserve]
    public void AllSkins() => OpenDialog(_menu);

    /// <summary>활성 대화상자 하나만 표시하고 공용 열림 효과를 재생한다.</summary>
    private void OpenDialog(RectTransform dialog)
    {
        if (_shade.activeSelf)
        {
            return;
        }
        _shade.SetActive(true);
        dialog.gameObject.SetActive(true);
        PopupMotion.Play(dialog);
    }

    /// <summary>구매를 취소해도 미리보기와 실제 잔액은 유지한다.</summary>
    [Preserve]
    public void CloseDialog()
    {
        _shade.SetActive(false);
        _menu.gameObject.SetActive(false);
        _confirm.gameObject.SetActive(false);
    }

    /// <summary>현재 잔액과 미보유 상품의 가격을 다시 확인한다.</summary>
    private bool CanEquip(out ulong price)
    {
        price = 0;
        return _category != 2 && ServerProgress.SupportsSkins &&
            (_block != ServerProgress.BlockSkin || _board != ServerProgress.BoardSkin) &&
            SkinCatalog.Quote(ServerProgress.OwnedSkins, _block, _board, out price) && price <= Balance &&
            _artReady && ServerProgress.CanAct;
    }

    private static ulong Balance => (ulong)ServerProgress.GetBalance(AssetType.FreeDia) + (ulong)ServerProgress.GetBalance(AssetType.PaidDia);

    /// <summary>보유 조합은 바로 장착하고 미보유 상품은 가격과 전후 잔액을 보여 준다.</summary>
    [Preserve]
    public void ApplySkin()
    {
        if (_shade.activeSelf || !CanEquip(out _quoted))
        {
            return;
        }
        if (_quoted == 0)
        {
            ServerProgress.Send("skin", _block, _board);
            return;
        }
        _quotedBlock = _block;
        _quotedBoard = _board;
        _quotedBalance = Balance;
        _summary.text = LocalizationManager.Text("skin.confirm", _combination.text, _quoted);
        _balance.text = LocalizationManager.Text("skin.balance", _quotedBalance, _quotedBalance - _quoted);
        OpenDialog(_confirm);
    }

    /// <summary>확인창이 열렸을 때의 견적이 여전히 유효해야 구매를 전송한다.</summary>
    [Preserve]
    public void BuySkin()
    {
        if (!_confirm.gameObject.activeSelf || !CanEquip(out ulong price))
        {
            return;
        }
        CloseDialog();
        if (price != 0 && price == _quoted && _quotedBalance == Balance && _block == _quotedBlock && _board == _quotedBoard)
        {
            ServerProgress.Send("skin", _quotedBlock, _quotedBoard, true, skinPrice: _quoted);
        }
    }

    /// <summary>공유 원화와 미리보기 재질을 연결한다.</summary>
    private static void Paint(Image image, Sprite sprite, Material finish)
    {
        image.enabled = sprite != null;
        image.sprite = sprite;
        image.material = finish;
    }

    /// <summary>분류별 보유 수를 계산한다.</summary>
    private static string Count(int category)
    {
        int count = 0;
        for (int i = 0; i < SkinCatalog.Count; i++)
        {
            if (SkinCatalog.Cost(ServerProgress.OwnedSkins, category == 0, i) == 0)
            {
                count++;
            }
        }
        return LocalizationManager.Text("skin.count", count, SkinCatalog.Count);
    }

    /// <summary>현재 분류의 세 상품에서 장착 중, 보유, 구매 가격과 준비 중 상태를 구분한다.</summary>
    private void DrawChoice(int i, int selected, int equipped)
    {
        bool field = _category == 2;
        bool block = _category == 0;
        PuzzleSkins.Style style = _styles.At(block, i);
        _names[i].text = LocalizationManager.Text(field ? FieldNames[i] : style.Key);
        _ticks[i].SetActive(selected == i);
        _borders[i].enabled = selected == i;
        _fields[i + 1].gameObject.SetActive(field);
        _fields[i + 1].enabled = _fields[i + 1].texture != null;
        for (int j = 0; j < 3; j++)
        {
            Image sample = _samples[i * 3 + j];
            Paint(sample, block ? _colors[j == 2 ? 4 : j] : _square, style.Finish);
            sample.gameObject.SetActive(!field);
        }
        ulong price = SkinCatalog.Cost(ServerProgress.OwnedSkins, block, i);
        bool sale = !field && price > 0;
        _gems[i].enabled = sale;
        if (sale)
        {
            _badges[i].text = "     " + price;
        }
        else
        {
            string key = field ? "skin.soon" : "skin.owned";
            _badges[i].text = LocalizationManager.Text(i == equipped ? "skin.active" : key);
        }
    }

    /// <summary>표시할 조합, 원화, 잔액 및 승인 상태를 한 번에 갱신한다.</summary>
    private void Refresh()
    {
        if (!Panel.activeInHierarchy || _select == null)
        {
            return;
        }
        if (_lastBlock != ServerProgress.BlockSkin || _lastBoard != ServerProgress.BoardSkin)
        {
            if (_block == _lastBlock && _board == _lastBoard)
            {
                RestorePuzzle();
            }
            _lastBlock = ServerProgress.BlockSkin;
            _lastBoard = ServerProgress.BoardSkin;
        }
        bool field = _category == 2;
        for (int i = 0; i < _tabs.Length; i++)
        {
            LagoonUI.Surface(_tabs[i], _category == i ? Active : Mint);
            _tabLabels[i].color = _category == i ? Color.white : Ink;
        }
        _grid.SetActive(!field);
        _fields[0].gameObject.SetActive(field);
        FillField(_fields[0], _fields[_field + 1].texture);
        Paint(_shortcuts[0], _colors[0], null);
        Paint(_shortcuts[1], _square, null);
        Paint(_shortcuts[2], _colors[0], null);
        Paint(_shortcuts[3], _square, null);
        PuzzleSkins.Style block = _styles.At(true, _block);
        PuzzleSkins.Style board = _styles.At(false, _board);
        for (int i = 0; i < _blocks.Length; i++)
        {
            Paint(_blocks[i], _colors[(i + 2 * (i / 5)) % 5], block.Finish);
            Paint(_tiles[i], _square, board.Finish);
        }
        _combination.text = field ? LocalizationManager.Text(FieldNames[_field]) :
            LocalizationManager.Text(block.Key) + " + " + LocalizationManager.Text(board.Key);
        _title.text = LocalizationManager.Text(_menuCounts[_category].name);
        _menuCounts[0].text = Count(0);
        _menuCounts[1].text = Count(1);
        _menuCounts[2].text = LocalizationManager.Text("skin.count", 1, FieldNames.Length);
        _count.text = _menuCounts[_category].text;
        int selected = _category == 0 ? _block : _board;
        int equipped = _category == 0 ? ServerProgress.BlockSkin : ServerProgress.BoardSkin;
        for (int i = 0; i < _names.Length; i++)
        {
            DrawChoice(i, field ? _field : selected, field ? 0 : equipped);
        }
        _defaultLabel.text = LocalizationManager.Text(field ? "skin.default" : "skin.defaults");
        bool allowed = CanEquip(out ulong price);
        if (_confirm.gameObject.activeSelf && (price != _quoted || _quotedBalance != Balance ||
            _block != _quotedBlock || _board != _quotedBoard))
        {
            CloseDialog();
        }
        _apply.interactable = allowed;
        _accept.interactable = allowed && price > 0;
        string action = "skin.active";
        if (field && _field != 0 || !field && !ServerProgress.SupportsSkins)
        {
            action = "skin.soon";
        }
        else if (!field && (_block != ServerProgress.BlockSkin || _board != ServerProgress.BoardSkin))
        {
            action = price == 0 ? "skin.equip" : "skin.buy";
            if (price > Balance)
            {
                action = "skin.short";
            }
        }
        _applyLabel.text = LocalizationManager.Text(action, price);
        LagoonUI.Surface(_apply.image, allowed ? new Color32(255, 222, 98, 255) : new Color32(221, 237, 228, 255));
    }
}
