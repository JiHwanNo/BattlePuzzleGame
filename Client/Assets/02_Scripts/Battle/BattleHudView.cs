using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>배틀 전용 정보 줄의 고정 그래픽과 텍스트 위치를 프리팹에 보관한다.</summary>
internal sealed class BattleHudView : MonoBehaviour
{
    [SerializeField] internal TutorialBackdrop TutorialPrefab;
    [SerializeField] internal RectTransform Row;
    [SerializeField] internal RectTransform TimePlate;
    [SerializeField] internal RectTransform ScoreSlot;
    [SerializeField] internal RectTransform Track;
    [SerializeField] internal RectTransform Pivot;
    [SerializeField] internal Image TimeGlow;
    [SerializeField] internal Image PivotGlow;
    [SerializeField] internal Image ScoreGlow;
    [SerializeField] internal Image Fill;
    [SerializeField] internal Image PivotFrame;
    [SerializeField] internal Image PivotFill;
    [SerializeField] internal RawImage[] Artwork;
    [SerializeField] internal Image[] Surfaces;

    /// <summary>미리 준비된 원화를 연결하고 <paramref name="timer"/>와 <paramref name="score"/>를 스테이지 공용 표시에서 배틀 위치로 옮긴다.</summary>
    internal void Bind(TMP_Text timer, TMP_Text score)
    {
        Texture2D atlas = AssetManager.Instance.LoadAsset<Texture2D>("LobbyResourceBar");
        foreach (RawImage image in Artwork)
        {
            image.texture = atlas;
        }
        foreach (Image image in Surfaces)
        {
            float multiplier = image.pixelsPerUnitMultiplier;
            LagoonUI.Surface(image, image.color);
            image.pixelsPerUnitMultiplier *= multiplier;
        }
        Fill.sprite = AssetManager.Instance.LoadAsset<Sprite>("PivotGaugeFill");
        PivotFill.sprite = Fill.sprite;
        PivotFrame.sprite = AssetManager.Instance.LoadAsset<Sprite>("PivotGaugeFrame");
        timer.rectTransform.SetParent(TimePlate, false);
        timer.rectTransform.SetSiblingIndex(Track.GetSiblingIndex());
        RectTransform number = score.rectTransform;
        number.SetParent(ScoreSlot, false);
        number.anchorMin = Vector2.zero;
        number.anchorMax = Vector2.one;
        number.pivot = new Vector2(.5f, .5f);
        number.offsetMin = number.offsetMax = Vector2.zero;
    }
}
