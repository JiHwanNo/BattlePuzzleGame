using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>개봉 후보, 획득 목록, 강조 화면에 같은 카드 프리팹을 사용한다.</summary>
internal sealed class ForestPackCard : MonoBehaviour
{
    [SerializeField] internal RectTransform Rect;
    [SerializeField] internal RawImage Frame;
    [SerializeField] internal LobbyCardPortrait Portrait;
    [SerializeField] internal TMP_Text Label;
    [SerializeField] internal RawImage[] Stars;
    [SerializeField] internal CanvasGroup Visibility;

    /// <summary>뒷면에는 카드 정보가 표시되지 않도록 가리고 기존 배우는 다음 공개까지 보관한다.</summary>
    internal void Back(Texture2D back)
    {
        Frame.texture = back;
        Label.gameObject.SetActive(false);
        Portrait.gameObject.SetActive(false);
        foreach (RawImage star in Stars)
        {
            star.gameObject.SetActive(false);
        }
    }

    /// <summary>기존 인벤토리와 같은 앞면, 캐릭터, 별 등급을 보여 준다.</summary>
    internal void Show(LobbyCard card, LobbyDefenseView field, Texture2D frame)
    {
        Frame.texture = frame;
        Label.gameObject.SetActive(true);
        Label.text = LocalizationManager.Text(card.Unit.Name);
        Portrait.gameObject.SetActive(true);
        Portrait.Bind(card.Unit, field);
        InventoryCardView.BindGradeStars(Stars, card);
        for (int i = 0; i < card.StarCount; i++)
        {
            Stars[i].texture = field.CardIcons;
            Stars[i].rectTransform.anchoredPosition = new Vector2((i - (card.StarCount - 1) * .5f) * 34f, -107f);
        }
    }

    /// <summary>기준 해상도의 중심 좌표로 이동하고 앞뒤 전환에 쓸 크기를 초기화한다.</summary>
    internal void Place(Vector2 position, float scale)
    {
        Rect.anchoredPosition = position;
        Rect.localRotation = Quaternion.identity;
        Rect.localScale = Vector3.one * scale;
        Visibility.alpha = 1f;
        gameObject.SetActive(true);
    }
}
