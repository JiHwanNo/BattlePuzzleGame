using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>정렬 기준 한 행의 아이콘과 선택 표시를 갱신하고 현재 기준으로 입력을 전달한다.</summary>
internal sealed class InventorySortRow : MonoBehaviour
{
    [SerializeField] internal RectTransform Rect;
    [SerializeField] private RawImage _icon;
    [SerializeField] private TMP_Text _label;
    [SerializeField] private Image _selection;
    private InventorySortMenu _menu;
    private int _index;

    /// <summary>행을 생성할 때 소속 <paramref name="menu"/>와 선택 배경을 준비한다.</summary>
    internal void Initialize(InventorySortMenu menu)
    {
        _menu = menu;
        LagoonUI.Surface(_selection, _selection.color);
    }

    /// <summary><paramref name="index"/>의 <paramref name="label"/>과 <paramref name="icon"/>의 <paramref name="region"/>을 표시하고
    /// <paramref name="selected"/>에 따라 배경과 체크를 함께 전환한다.</summary>
    internal void Bind(int index, string label, Texture2D icon, Rect region, bool selected)
    {
        _index = index;
        _label.text = label;
        _icon.texture = icon;
        _icon.uvRect = region;
        _icon.enabled = icon != null;
        _selection.gameObject.SetActive(selected);
    }

    /// <summary>재사용한 행이 현재 가리키는 정렬 기준을 적용한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickSort() => _menu.SelectInventorySort(_index);
}
