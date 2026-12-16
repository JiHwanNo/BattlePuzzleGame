using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>외부 콘텐츠를 읽기 전에도 재시도를 받을 수 있는 내장 버튼이다.</summary>
internal sealed class StartupRetry : MonoBehaviour
{
    [SerializeField] private Button _retry;
    [SerializeField] private TMP_Text _label;

    internal bool Requested { get; private set; }

    /// <summary>현재 화면의 안내 문구 <paramref name="status"/>를 기준으로 위치와 글꼴을 맞춘다.</summary>
    internal void Show(TMP_Text status)
    {
        RectTransform rect = (RectTransform)transform;
        RectTransform anchor = status.rectTransform;
        rect.anchorMin = rect.anchorMax = (anchor.anchorMin + anchor.anchorMax) * .5f;
        float offset = status.GetComponentInParent<LoadingScreen>() != null ? 104f : -84f;
        rect.anchoredPosition = anchor.anchoredPosition + Vector2.up * offset;
        Image surface = _retry.image;
        LagoonUI.Surface(surface, surface.color);
        _label.font = status.font;
        _label.fontSize = status.fontSize;
        _label.color = status.color;
        if (LocalizationManager.Instance.HasTable)
        {
            _label.text = LocalizationManager.Text(TextLanguage.English, "startup.retry");
        }
        _retry.Select();
    }

    /// <summary>대기 중인 초기화 단계에 재시도 입력을 알린다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickRetry() => Requested = true;
}
