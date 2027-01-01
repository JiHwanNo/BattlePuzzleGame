using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>인벤토리와 배치 목록에서 재사용하는 카드 한 장의 표시와 선택 입력을 담당한다.</summary>
internal sealed class InventoryCardView : MonoBehaviour
{
    [SerializeField] internal RectTransform Rect;
    [SerializeField] internal RectTransform Face;
    [SerializeField] internal CanvasGroup Visibility;
    [SerializeField] internal Button Inspect;
    [SerializeField] internal Button TraitInfo;
    [SerializeField] private TMP_Text _infoLabel;
    [SerializeField] internal Image Border;
    [SerializeField] internal Image Badge;
    [SerializeField] internal RawImage InspectIcon;
    [SerializeField] internal RawImage Frame;
    [SerializeField] internal LobbyCardPortrait Portrait;
    [SerializeField] internal RawImage[] Stars;
    [SerializeField] internal TMP_Text Grade;
    [SerializeField] internal TMP_Text CardName;
    [SerializeField] internal TMP_Text Stats;
    [SerializeField] internal TMP_Text Bonus;
    [SerializeField] internal TMP_Text Action;

    private string _shownState;
    private LobbyNavigation _navigation;
    private LobbyDefenseView _field;
    internal LobbyCard Card { get; private set; }

    /// <summary>인벤토리에서 현재 슬롯의 카드를 선택하거나 상세 화면을 연다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickInspect() => _navigation.InspectCard(this);

    /// <summary>배치 카드 선택을 유지하고 특성 설명을 연다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickTrait() => _navigation.ShowUnitTrait(TraitInfo, Card.Unit);

    /// <summary>배치 카드에서 현재 슬롯의 카드를 선택한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickPlace() => _field.SelectCard(Card);

    /// <summary><paramref name="navigation"/>과 공용 <paramref name="frame"/>과 <paramref name="icons"/> 원화를 연결한다.</summary>
    internal void Initialize(LobbyNavigation navigation, Texture2D frame, Texture2D icons)
    {
        _navigation = navigation;
        _infoLabel.text = LocalizationManager.Text("common.info");
        Frame.texture = frame;
        if (frame == null)
        {
            Frame.color = new Color32(6, 105, 117, 255);
        }
        LagoonUI.Surface(TraitInfo.image, TraitInfo.image.color);
        LagoonUI.Surface(Badge, Badge.color);
        LagoonUI.Surface(Border, Border.color);
        InspectIcon.texture = icons;
        InspectIcon.enabled &= icons != null;
        foreach (RawImage star in Stars)
        {
            star.texture = icons;
            star.enabled = icons != null;
        }
    }

    /// <summary><paramref name="field"/>의 배우와 <paramref name="owned"/>의 현재 능력치로 슬롯을 갱신한다.</summary>
    internal void Bind(LobbyDefenseView field, LobbyCard owned)
    {
        _field = field;
        Card = owned;
        Portrait.Bind(owned.Unit, field, useFrame: !_navigation.MotionEnabled);
        CardName.text = LocalizationManager.Text(owned.Unit.Name);
        Stats.text = LocalizationManager.Text("inv.card_stats", owned.TotalAttack, owned.TotalDefense);
        Bonus.text = LocalizationManager.Text("inv.bonus", owned.BonusTotal);
        Grade.text = LocalizationManager.Text(owned.Grade);
        Grade.color = owned.HasGoldStars ? new Color32(255, 226, 91, 255) : new Color32(253, 255, 240, 255);
        BindGradeStars(Stars, owned);
        _shownState = null;
        RefreshStatus();
    }

    /// <summary>배치·부상 상태가 바뀔 때만 문구를 갱신한다.</summary>
    internal void RefreshStatus()
    {
        string state = Card.Cell < 0 ? "tag.unplaced" : "inv.placed";
        if (Card.NeedsTreatment)
        {
            state = Card.RemainingHealth == 0 ? "heal.down" : "heal.recovering";
        }
        if (_shownState != state)
        {
            _shownState = state;
            Action.text = LocalizationManager.Text(state);
        }
    }

    /// <summary><paramref name="stars"/>에 <paramref name="owned"/>의 등급과 일치하는 수의 은별 또는 금별을 표시한다.</summary>
    internal static void BindGradeStars(RawImage[] stars, LobbyCard owned)
    {
        int starCount = owned.StarCount;
        Rect starRegion = LobbyDefenseView.CardIconRegion(owned.HasGoldStars ? 1 : 0);
        for (int i = 0; i < stars.Length; i++)
        {
            stars[i].uvRect = starRegion;
            stars[i].gameObject.SetActive(i < starCount);
        }
    }
}
