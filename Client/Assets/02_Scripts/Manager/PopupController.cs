using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 각 씬에서 팝업의 생성과 제거를 직접 담당하는 컨트롤러 베이스 클래스.
/// 씬별 팝업 루트 Transform을 보유하며, DomainManager의 요청을 받아 실제 오브젝트를 관리합니다.
/// </summary>
public abstract class PopupController : MonoBehaviour
{
    private readonly Dictionary<string, int> _pendingPopupCounts = new Dictionary<string, int>();
    private ulong _requestVersion;
    /// <summary> 컨트롤러 식별 이름 (씬 이름과 대응) </summary>
    public abstract string ControllerName { get; }

    /// <summary>
    /// 활성화 시 DomainManager에 등록
    /// </summary>
    protected virtual void OnEnable()
    {
        if (DomainManager.Instance != null)
        {
            DomainManager.Instance.Register(this);
        }
    }

    /// <summary>
    /// 비활성화 시 DomainManager에서 해제
    /// </summary>
    protected virtual void OnDisable()
    {
        CancelPendingPopups();
        if (DomainManager.Instance != null)
        {
            DomainManager.Instance.Unregister(this);
        }
    }

    /// <summary>아직 생성되지 않은 팝업을 무효화해 닫힌 화면에 이전 요청이 도착하지 않게 한다.</summary>
    internal void CancelPendingPopups()
    {
        _requestVersion++;
        _pendingPopupCounts.Clear();
    }

    /// <summary><paramref name="popupName"/>을 생성해 <paramref name="onCreated"/>에 전달하고 <paramref name="singleInstance"/>이면 동시에 한 요청만 진행한다.</summary>
    public void CreatePopup(string popupName, Action<PopupBase> onCreated, bool singleInstance = false)
    {
        string address = $"Prefab/UI/Popup/{popupName}";
        _pendingPopupCounts.TryGetValue(address, out int pendingCount);
        if (singleInstance && pendingCount > 0)
        {
            return;
        }
        _pendingPopupCounts[address] = pendingCount + 1;
        ulong version = _requestVersion;

        /// <summary>같은 화면이 현재 요청을 기다리는지 확인한다.</summary>
        bool IsCurrent() => this != null && isActiveAndEnabled && version == _requestVersion;

        /// <summary>완료한 요청 한 건을 빼고 같은 프리팹의 다른 요청은 유지한다.</summary>
        void FinishRequest()
        {
            int remaining = _pendingPopupCounts[address] - 1;
            if (remaining == 0)
            {
                _pendingPopupCounts.Remove(address);
            }
            else
            {
                _pendingPopupCounts[address] = remaining;
            }
        }

        /// <summary>로드에 실패한 요청을 종료해 같은 팝업을 다시 열 수 있게 한다.</summary>
        void OnLoadFailed()
        {
            FinishRequest();
            Debug.LogError($"[{ControllerName}PopupController] 팝업 로드 실패: {popupName} (주소: {address})");
        }

        /// <summary>생성한 <paramref name="instance"/>를 초기화하고 완료를 알린다.</summary>
        void OnPopupLoaded(GameObject instance)
        {
            FinishRequest();
            PopupBase popup = instance.GetComponent<PopupBase>();
            if (popup == null)
            {
                Debug.LogError($"[{ControllerName}PopupController] {address} 루트에 PopupBase가 없습니다.");
                Destroy(instance);
                return;
            }

            popup.SetPopupName(popupName);
            if (onCreated != null)
            {
                onCreated.Invoke(popup);
            }
        }

        AssetManager.Instance.LoadGameObjectFromResourcesAsync(
            new AssetManager.AssetArguments<GameObject>
            {
                address = address,
                successCallback = OnPopupLoaded,
                failedCallback = OnLoadFailed
            },
            transform,
            IsCurrent
        );
    }

    /// <summary>
    /// 팝업의 닫힘 연출을 실행한 뒤 오브젝트를 파괴합니다.
    /// </summary>
    /// <param name="popup">제거할 팝업</param>
    public void DestroyPopup(PopupBase popup)
    {
        if (popup == null || popup.gameObject == null)
        {
            return;
        }

        /// <summary> 닫힘 연출이 끝난 팝업을 파괴합니다. </summary>
        void OnPopupClosed()
        {
            if (popup != null && popup.gameObject != null)
            {
                Destroy(popup.gameObject);
            }
        }

        popup.Close(OnPopupClosed);
    }
}
