using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>인벤토리 정렬 메뉴의 선택과 방향을 보관하고 보이는 기준 행만 재사용한다.</summary>
internal sealed class InventorySortMenu : MonoBehaviour
{
    private const int VisibleRows = 5;
    [SerializeField] private GameObject _overlay;
    [SerializeField] private RectTransform _sortPanel;
    [SerializeField] private RawImage _triggerIcon;
    [SerializeField] private TMP_Text _triggerLabel;
    [SerializeField] private TMP_Text _directionLabel;
    [SerializeField] private ScrollRect _scroll;
    [SerializeField] private InventorySortRow _rowPrefab;
    [SerializeField] private Image[] _surfaces;

    private (string Label, Texture2D Icon, Rect Region, Func<LobbyCard, int> Key)[] _options;
    private InventorySortRow[] _rows;
    private Action _onChanged;
    private int _selected;
    private int _first = -1;

    /// <summary>획득순은 원본 순서를 그대로 이용하므로 비교 키가 필요 없다.</summary>
    internal Func<LobbyCard, int> Key => _options[_selected].Key;
    internal bool Descending { get; private set; }

    /// <summary>별 원화 <paramref name="cardIcons"/>와 정렬 변경 시 목록을 갱신할 <paramref name="onChanged"/>를 한 번 연결한다.</summary>
    internal void Bind(Texture2D cardIcons, Action onChanged)
    {
        _onChanged = onChanged;
        foreach (Image surface in _surfaces)
        {
            LagoonUI.PrepareSurface(surface);
        }
        _triggerIcon.texture = AssetManager.Instance.LoadAsset<Texture2D>("InventorySort");
        _triggerIcon.enabled = _triggerIcon.texture != null;
        Texture2D clock = AssetManager.Instance.LoadAsset<Texture2D>("InventoryClock");
        Texture2D stats = AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardDetailIcons");
        _options = new (string, Texture2D, Rect, Func<LobbyCard, int>)[]
        {
            ("inv.acquired", clock, new Rect(0f, 0f, 1f, 1f), null),
            ("inv.grade", cardIcons, LobbyDefenseView.CardIconRegion(1), card => card.GradeRule.MinBonus),
            ("stat.attack", stats, new Rect(0f, 0f, 1f / 6f, 1f), card => card.TotalAttack),
            ("stat.defense", stats, new Rect(1f / 6f, 0f, 1f / 6f, 1f), card => card.TotalDefense),
            ("stat.health", stats, new Rect(2f / 6f, 0f, 1f / 6f, 1f), card => card.TotalHealth)
        };

        int count = _options.Length;
        _scroll.content.SetAnchors(0f, 1f - (float)count / VisibleRows, 1f, 1f);
        _scroll.vertical = count > VisibleRows;
        _scroll.onValueChanged.AddListener(OnScroll);
        _rows = new InventorySortRow[Mathf.Min(count, VisibleRows + 1)];
        RefreshLabels();
    }

    /// <summary>다시 열 때 선택한 기준이 보이도록 스크롤을 맞춘다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OpenSortMenu()
    {
        PopupMotion.Open(_overlay, _sortPanel);
        int overflow = _options.Length - VisibleRows;
        int first = Mathf.Clamp(_selected - VisibleRows / 2, 0, Mathf.Max(0, overflow));
        if (overflow > 0)
        {
            _scroll.verticalNormalizedPosition = 1f - (float)first / overflow;
        }
        BindRows(first);
    }

    /// <summary>바깥을 누르거나 탭을 떠나면 선택과 방향을 유지한 채 목록만 닫는다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void CloseSortMenu()
    {
        _scroll.StopMovement();
        _overlay.SetActive(false);
    }

    /// <summary>고정된 방향 버튼으로 현재 기준의 순서를 뒤집는다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void ReverseSort() => SelectInventorySort(_selected);

    /// <summary>같은 <paramref name="index"/>를 다시 누르면 방향을 바꾸고 새 기준은 획득순 외에 높은 값부터 표시한다.</summary>
    internal void SelectInventorySort(int index)
    {
        Descending = index == _selected ? !Descending : _options[index].Key != null;
        _selected = index;
        CloseSortMenu();
        RefreshLabels();
        _onChanged();
    }

    /// <summary>기본 폰트에 있는 부등호를 회전해 현재 방향을 두 버튼에 표시한다.</summary>
    private void RefreshLabels()
    {
        string arrow = LocalizationManager.Text(Descending ? "inv.sort_down" : "inv.sort_up");
        string direction = Descending ? "inv.highest" : "inv.lowest";
        if (Key == null)
        {
            direction = Descending ? "inv.newest" : "inv.oldest";
        }
        _triggerLabel.text = LocalizationManager.Text("inv.sort_trigger", LocalizationManager.Text(_options[_selected].Label), arrow);
        _directionLabel.text = LocalizationManager.Text("common.pair_double", arrow, LocalizationManager.Text(direction));
    }

    /// <summary>스크롤 위치 <paramref name="position"/>에서 첫 행이 달라질 때만 데이터 연결을 갱신한다.</summary>
    private void OnScroll(Vector2 position)
    {
        int overflow = _options.Length - VisibleRows;
        int first = Mathf.FloorToInt((1f - Mathf.Clamp01(position.y)) * overflow);
        if (overflow > 0 && _first != first)
        {
            BindRows(first);
        }
    }

    /// <summary><paramref name="first"/>부터 보이는 행과 경계에 걸친 한 행에 해당하는 슬롯을 연결한다.</summary>
    private void BindRows(int first)
    {
        _first = first;
        int start = Mathf.Min(first, _options.Length - _rows.Length);
        for (int i = start; i < start + _rows.Length; i++)
        {
            int slot = i % _rows.Length;
            if (_rows[slot] == null)
            {
                _rows[slot] = Instantiate(_rowPrefab, _scroll.content, false);
                _rows[slot].Initialize(this);
            }
            InventorySortRow row = _rows[slot];
            row.Rect.SetAnchors(0f, 1f - (float)(i + 1) / _options.Length, 1f, 1f - (float)i / _options.Length);
            row.Bind(i, LocalizationManager.Text(_options[i].Label), _options[i].Icon, _options[i].Region, i == _selected);
        }
    }
}
