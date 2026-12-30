using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>팝업 배경을 고정하고 본문만 중앙에서 확대한다. 화면 배율과 모션 설정을 유지한다.</summary>
internal static class PopupMotion
{
    internal const float Duration = .25f;
    private const float StartScale = .72f;

    /// <summary>탭 전환과 카드 상세처럼 진행 시간을 직접 관리하는 화면의 확대 비율이다.</summary>
    internal static float Scale(float progress, float from = StartScale) => Mathf.Lerp(from, 1f, progress);

    /// <summary>일시정지 중에도 재생할 수 있게 호출자가 독립 시간축이나 시퀀스를 선택한다.</summary>
    internal static Tween Expand(Transform panel, float duration, float fit = 1f)
    {
        panel.localScale = Vector3.one * (StartScale * fit);
        return panel.DOScale(fit, duration).SetEase(Ease.InOutSine);
    }

    /// <summary>이미 열린 창의 데이터 갱신에는 연출을 반복하지 않는다.</summary>
    internal static void Open(GameObject overlay, RectTransform panel, float fit = 1f)
    {
        if (overlay.activeSelf)
        {
            return;
        }
        overlay.SetActive(true);
        Play(panel, fit);
    }

    /// <summary>안전 영역이 바뀌면 이전 크기로 돌아가는 트윈을 멈추고 새 크기를 적용한다.</summary>
    internal static void Fit(Transform panel, float fit)
    {
        panel.DOKill();
        panel.localScale = Vector3.one * fit;
    }

    /// <summary>직접 켜는 패널은 이전 연출을 정리하고 모션 옵션을 따른다.</summary>
    internal static void Play(Transform panel, float fit = 1f)
    {
        Fit(panel, fit);
        if (!ServerProgress.Motion)
        {
            return;
        }
        Expand(panel, Duration, fit).SetUpdate(true).SetLink(panel.gameObject, LinkBehaviour.KillOnDisable);
    }
}

/// <summary>
/// 모든 팝업 프리팹에 부착하는 공통 베이스 클래스.
/// 도메인 경로 추적, 공용 열림/닫힘 애니메이션(딤 배경 + 컨텐츠 스케일)을 담당합니다.
/// 개별 팝업 로직은 PopupHandler를 통해 구현합니다.
/// </summary>
public class PopupBase : MonoBehaviour, IDomainNode
{
    #region 팝업 도메인 관련

    /// <summary> 팝업 식별 이름 (도메인 경로 추적에 사용) </summary>
    public string PopupName { get; private set; }

    /// <inheritdoc/>
    public string DomainName => PopupName;

    /// <inheritdoc/>
    public DomainType DomainType => DomainType.Popup;

    #endregion

    /// <summary> 팝업 배경 어둡게 처리할 이미지 </summary>
    [SerializeField]
    private Image _dimBackground;

    /// <summary> 팝업 컨텐츠 패널 (스케일 애니메이션 대상) </summary>
    [SerializeField]
    private RectTransform _contentPanel;

    /// <summary> 열림/닫힘 연출 시간 (초) </summary>
    [SerializeField]
    private float _animationDuration = 0.3f;

    /// <summary> 팝업 열림 완료 시 발생하는 이벤트 </summary>
    public event Action<PopupBase> OnOpened;

    /// <summary> 팝업 닫힘 완료 시 발생하는 이벤트 </summary>
    public event Action<PopupBase> OnClosed;

    /// <summary> 현재 연출 진행 중 여부 </summary>
    public bool IsAnimating { get; private set; }

    /// <summary> 현재 진행 중인 DOTween 시퀀스 </summary>
    private Sequence _currentSequence;

    /// <summary>
    /// 팝업 이름을 설정합니다. DomainManager에서 생성 시 호출됩니다.
    /// </summary>
    /// <param name="popupName">팝업 식별 이름</param>
    public void SetPopupName(string popupName)
    {
        PopupName = popupName;
    }

    /// <summary>
    /// 팝업 열림 처리를 시작합니다. DomainManager에서 호출됩니다.
    /// 공용 애니메이션(딤 페이드인 + 컨텐츠 스케일) 후 OnOpened 이벤트가 발생합니다.
    /// </summary>
    public void Open()
    {
        if (IsAnimating)
        {
            return;
        }

        gameObject.SetActive(true);
        InitializeOpenState();
        if (!ServerProgress.Motion)
        {
            if (_contentPanel != null)
            {
                _contentPanel.localScale = Vector3.one;
            }
            OnOpened?.Invoke(this);
            return;
        }
        StartCoroutine(OpenRoutine());
    }

    /// <summary>
    /// 팝업 닫힘 처리를 시작합니다. DomainManager에서 호출됩니다.
    /// 공용 애니메이션(컨텐츠 스케일 축소 + 딤 페이드아웃) 후 OnClosed 이벤트가 발생합니다.
    /// </summary>
    /// <param name="onComplete">닫힘 연출 완료 후 호출되는 콜백 (오브젝트 파괴 등)</param>
    public void Close(Action onComplete = null)
    {
        if (IsAnimating)
        {
            return;
        }

        if (!ServerProgress.Motion)
        {
            OnClosed?.Invoke(this);
            onComplete?.Invoke();
            return;
        }
        StartCoroutine(CloseRoutine(onComplete));
    }

    /// <summary>
    /// 팝업 닫기를 요청합니다. PopupHandler에서 호출됩니다.
    /// DomainManager를 통해 도메인 경로를 정리하고 닫힘 연출을 수행합니다.
    /// </summary>
    public void RequestClose()
    {
        DomainManager.Instance.Close(PopupName);
    }

    /// <summary>
    /// 최상위 도메인을 닫고 이전 상태로 돌아갑니다. PopupHandler에서 호출됩니다.
    /// </summary>
    public void RequestBack()
    {
        DomainManager.Instance.Back();
    }

    /// <summary>
    /// 오브젝트 파괴 시 진행 중인 DOTween 시퀀스를 정리합니다.
    /// </summary>
    private void OnDestroy()
    {
        if (_currentSequence != null)
        {
            _currentSequence.Kill();
        }
        OnOpened = null;
        OnClosed = null;
    }

    /// <summary>
    /// 열림 연출 시작 전 초기 상태를 설정합니다.
    /// 모션을 끈 경우 처음부터 딤 배경을 표시합니다.
    /// </summary>
    private void InitializeOpenState()
    {
        if (_dimBackground != null)
        {
            Color color = _dimBackground.color;
            color.a = ServerProgress.Motion ? 0f : .5f;
            _dimBackground.color = color;
        }
    }

    /// <summary>
    /// 열림 연출 코루틴. 딤 페이드인 + 컨텐츠 스케일 팝 연출을 수행합니다.
    /// </summary>
    /// <returns>코루틴 열거자</returns>
    private IEnumerator OpenRoutine()
    {
        IsAnimating = true;

        _currentSequence = DOTween.Sequence().SetUpdate(true);

        if (_dimBackground != null)
        {
            _currentSequence.Join(_dimBackground.DOFade(0.5f, _animationDuration));
        }

        if (_contentPanel != null)
        {
            _currentSequence.Join(PopupMotion.Expand(_contentPanel, _animationDuration));
        }

        yield return _currentSequence.WaitForCompletion();

        _currentSequence = null;
        IsAnimating = false;
        if (OnOpened != null)
        {
            OnOpened.Invoke(this);
        }
    }

    /// <summary>
    /// 닫힘 연출 코루틴. 컨텐츠 스케일 축소 + 딤 페이드아웃 연출을 수행합니다.
    /// </summary>
    /// <param name="onComplete">연출 완료 후 호출되는 콜백</param>
    /// <returns>코루틴 열거자</returns>
    private IEnumerator CloseRoutine(Action onComplete)
    {
        IsAnimating = true;

        _currentSequence = DOTween.Sequence().SetUpdate(true);

        if (_contentPanel != null)
        {
            _currentSequence.Join(_contentPanel.DOScale(Vector3.zero, _animationDuration).SetEase(Ease.InBack));
        }

        if (_dimBackground != null)
        {
            _currentSequence.Join(_dimBackground.DOFade(0f, _animationDuration));
        }

        yield return _currentSequence.WaitForCompletion();

        _currentSequence = null;
        IsAnimating = false;
        if (OnClosed != null)
        {
            OnClosed.Invoke(this);
        }
        if (onComplete != null)
        {
            onComplete.Invoke();
        }
    }
}
