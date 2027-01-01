using System;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>현재 연습의 조작 시범을 반복하고 시작 버튼으로만 입장을 요청한다.</summary>
public sealed class PopupTutorial : PopupHandler
{
    [SerializeField] private RectTransform _layout;
    [SerializeField] private TutorialDemoView _demo;
    [SerializeField] private RawImage _clock;
    [SerializeField] private TMP_Text _details;
    [SerializeField] private Button _startButton;
    [SerializeField] private TMP_Text _startLabel;
    private UILayout.Viewport _viewport;
    private Func<string> _enter;
    private bool _startPending;

    /// <summary>연습할 <paramref name="mode"/>를 안내하고 시작 시 제안을 다시 확인할 <paramref name="enter"/>를 저장한다.</summary>
    internal void Present(PuzzleType mode, Func<string> enter)
    {
        _demo.Show(mode, "#DB3840");
        _clock.texture = AssetManager.Instance.LoadAsset<Texture2D>("InventoryClock");
        _details.text = LocalizationManager.Text("tutorial.details", LocalizationManager.Text("match.duration"), LocalizationManager.Text("match.free"));
        _startLabel.text = LocalizationManager.Text("tutorial.start");
        _enter = enter;
    }

    /// <summary>안전 영역 안에 팝업을 맞추고 입력을 기다리는 동안 시범만 재생한다.</summary>
    private void Update()
    {
        if (UILayout.TryUpdate(ref _viewport, ((RectTransform)_details.canvas.rootCanvas.transform).rect.size))
        {
            Rect safe = _viewport.SafeArea;
            float scale = Mathf.Min(1f, safe.width / _layout.sizeDelta.x, safe.height / _layout.sizeDelta.y);
            _layout.localScale = Vector3.one * scale;
            _layout.anchoredPosition = safe.center - _viewport.CanvasSize * .5f;
        }
        if (_startPending)
        {
            if (!CanInteract())
            {
                CancelPendingStart();
                return;
            }
            if (!ServerProgress.SavingDefense)
            {
                StartPractice();
                return;
            }
        }
        if (_enter != null && CanInteract())
        {
            _demo.Tick(Time.unscaledDeltaTime);
        }
    }

    /// <summary>전환 중이거나 다른 팝업에 가려진 상태에서 뒤늦게 처리되는 입력을 막는다.</summary>
    private bool CanInteract() => !_popup.IsAnimating && !Main.Instance.IsSimulationPaused &&
        !Main.Instance.IsMovingScene && ReferenceEquals(DomainManager.Instance.Peek(), _popup);

    /// <summary>첫 입력을 받고 방어선 저장 중에는 완료될 때까지 입장을 보류한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickStart()
    {
        if (_enter == null || _startPending || !CanInteract())
        {
            return;
        }
        _startButton.interactable = false;
        _startPending = ServerProgress.SavingDefense;
        if (!_startPending)
        {
            StartPractice();
        }
    }

    /// <summary>입장 직전 제안을 재검증하고 만료되면 닫고 다시 참여할 수 있도록 안내한다.</summary>
    private void StartPractice()
    {
        _startPending = false;
        Func<string> enter = _enter;
        _enter = null;
        string failure = enter();
        if (failure != null)
        {
            _clock.gameObject.SetActive(false);
            _details.text = LocalizationManager.Text(failure);
        }
    }

    /// <summary>저장 대기 중 앱이 <paramref name="paused"/> 상태로 전환되면 복귀 후 자동 입장하지 않는다.</summary>
    private void OnApplicationPause(bool paused)
    {
        if (paused && _startPending)
        {
            CancelPendingStart();
        }
    }

    /// <summary>대기 중인 시작 요청을 취소하고 다시 입력할 수 있게 한다.</summary>
    private void CancelPendingStart()
    {
        _startPending = false;
        _startButton.interactable = true;
    }

    /// <summary>연습을 시작하지 않고 로비로 돌아간다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickClose()
    {
        if (CanInteract())
        {
            _startPending = false;
            _enter = null;
            ClosePopup();
        }
    }
}
