using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>검색 목록과 카드 상세에서 재사용하는 태그 한 개의 표시와 입력을 보관한다.</summary>
internal sealed class InventoryTagView : MonoBehaviour
{
    [SerializeField] internal RectTransform Rect;
    [SerializeField] internal Image Surface;
    [SerializeField] internal TMP_Text Text;
    private LobbyNavigation _navigation;
    private bool _detail;
    private string _tag;

    /// <summary><paramref name="navigation"/>과 상세 화면 여부 <paramref name="detail"/>를 슬롯마다 한 번 설정한다.</summary>
    internal void Initialize(LobbyNavigation navigation, bool detail)
    {
        _navigation = navigation;
        _detail = detail;
    }

    /// <summary>슬롯을 재사용해도 현재 표시 중인 태그를 전달한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickTag() => _navigation.SelectTag(_tag, _detail);

    /// <summary>현재 <paramref name="tag"/>와 <paramref name="selected"/> 상태에 맞게 선택 색과 문구를 갱신한다.</summary>
    internal void Bind(string tag, bool selected)
    {
        _tag = tag;
        gameObject.SetActive(true);
        Surface.color = selected ? new Color32(255, 219, 124, 255) : Color.white;
        Text.color = selected ? new Color32(100, 53, 9, 255) : new Color32(136, 80, 29, 255);
        Text.text = selected ? LocalizationManager.Text("inv.tag_selected", tag) : LocalizationManager.Text("inv.tag", tag);
    }
}
