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
    [SerializeField] internal float NumberSpacing;
    private float[] _surfaceDensities;
    private float _referencePixelsPerUnit;

    /// <summary>미리 준비된 원화를 연결하고 <paramref name="timer"/>와 <paramref name="score"/>를 스테이지 공용 표시에서 배틀 위치로 옮긴다.</summary>
    internal void Bind(TMP_Text timer, TMP_Text score)
    {
        Texture2D atlas = AssetManager.Instance.LoadAsset<Texture2D>("LobbyResourceBar");
        foreach (RawImage image in Artwork)
        {
            image.texture = atlas;
        }
        _surfaceDensities = new float[Surfaces.Length];
        for (int i = 0; i < Surfaces.Length; i++)
        {
            Image image = Surfaces[i];
            float multiplier = image.pixelsPerUnitMultiplier;
            LagoonUI.Surface(image, image.color);
            _surfaceDensities[i] = multiplier / image.sprite.pixelsPerUnit;
        }
        // 숫자 글꼴 자체가 굵어 추가 획을 입히면 작은 숫자의 안쪽 공간이 뭉친다.
        timer.fontStyle &= ~FontStyles.Bold;
        score.fontStyle &= ~FontStyles.Bold;
        score.characterSpacing = NumberSpacing;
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

    /// <summary>캔버스의 <paramref name="reference"/>가 바뀌면 시계, 시간 막대와 금빛 테두리의 모서리를 원래 비율로 맞춘다.</summary>
    internal void RefreshSurfaceDensity(float reference)
    {
        if (_referencePixelsPerUnit == reference)
        {
            return;
        }
        _referencePixelsPerUnit = reference;
        for (int i = 0; i < Surfaces.Length; i++)
        {
            Surfaces[i].pixelsPerUnitMultiplier = _surfaceDensities[i] * reference;
        }
    }
}
