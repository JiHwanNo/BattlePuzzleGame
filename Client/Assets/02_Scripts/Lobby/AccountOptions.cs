using System;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>옵션의 로그인 제공자와 계정 관리 창을 표시하고 계정 전환 전에 명시적인 확인을 받는다.</summary>
internal sealed class AccountOptions : MonoBehaviour
{
    [SerializeField] private TMP_Text _status;
    [SerializeField] private Image _google;
    [SerializeField] private Image _apple;
    [SerializeField] private GameObject _overlay;
    [SerializeField] private RectTransform _panel;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Text _description;
    [SerializeField] private Button _first;
    [SerializeField] private Button _second;
    [SerializeField] private Button _close;
    [SerializeField] private TMP_Text _firstText;
    [SerializeField] private TMP_Text _secondText;
    [SerializeField] private TMP_Text _closeText;
    [SerializeField] private Sprite _okSprite;

    private static readonly Color Mint = new Color32(147, 235, 207, 255);
    private static readonly Color Sky = new Color32(182, 226, 249, 255);
    private static readonly Color Gold = new Color32(255, 221, 101, 255);
    private static readonly Color Coral = new Color32(255, 163, 139, 255);
    private static readonly Color Gray = new Color32(219, 227, 228, 255);
    private Action _firstAction;
    private Action _secondAction;
    private string _provider;
    private bool _waiting;
    private bool _linking;
    private float _confirmAfter;

    internal bool IsOpen => _overlay.activeInHierarchy;
    private static bool Linked => GameSession.GoogleLinked || GameSession.AppleLinked;
    private static bool CanRecover => (GameSession.GoogleLinked && GameSession.GoogleAvailable) ||
        (GameSession.AppleLinked && GameSession.AppleAvailable);

    /// <summary>옵션으로 돌아왔을 때 계정 상태를 다시 읽는다.</summary>
    private void OnEnable() => Refresh();

    /// <summary>연동한 제공자를 녹색으로 표시하고 로그인 방식을 구분한다.</summary>
    private void Refresh()
    {
        string status = Linked ? "account.linked" : "account.guest";
        _status.text = LocalizationManager.Text(GameSession.Enabled ? status : "account.local");
        LagoonUI.Surface(_google, ProviderColor(GameSession.GoogleLinked, GameSession.GoogleAvailable));
        LagoonUI.Surface(_apple, ProviderColor(GameSession.AppleLinked, GameSession.AppleAvailable));
    }

    /// <summary>연동 여부와 현재 제공자의 사용 가능 여부에 맞는 버튼 색이다.</summary>
    private static Color ProviderColor(bool linked, bool available)
    {
        if (linked)
        {
            return Mint;
        }
        return GameSession.Enabled && available ? Sky : Gray;
    }

    /// <summary>선택한 <paramref name="provider"/>의 연동과 복구, 또는 관리 메뉴를 연다.</summary>
    [Preserve]
    public void OpenAccount(string provider)
    {
        if (IsOpen || GameSession.Busy)
        {
            return;
        }
        _provider = provider;
        PopupMotion.Open(_overlay, _panel);
        if (!GameSession.Enabled)
        {
            Message("account.local_help");
            return;
        }
        if (provider == "manage")
        {
            string hint = Linked ? "account.manage_help" : "account.guest_help";
            if (Linked && !CanRecover)
            {
                hint = "account.no_recovery";
            }
            Show("account.manage", hint);
            Choice(_first, _firstText, "account.logout", CanRecover, Sky);
            Choice(_second, _secondText, "account.delete", true, Coral);
            _firstAction = AskLogout;
            _secondAction = AskDelete;
            return;
        }
        bool google = provider == "google";
        bool available = google ? GameSession.GoogleAvailable : GameSession.AppleAvailable;
        if (!available)
        {
            Message("account.unavailable");
            return;
        }
        bool linked = google ? GameSession.GoogleLinked : GameSession.AppleLinked;
        Show(google ? "account.google" : "account.apple", linked ? "account.already" : "account.choose");
        Choice(_first, _firstText, linked ? "account.linked" : "account.link", !linked, Gold);
        Choice(_second, _secondText, "account.restore", true, Sky);
        _firstAction = Link;
        _secondAction = AskRestore;
    }

    /// <summary>같은 패널에서 안내 문구와 조작을 교체할 때 이전 클릭 동작을 지운다.</summary>
    private void Show(string title, string description, bool notice = false)
    {
        _title.text = LocalizationManager.Text(title);
        _description.text = LocalizationManager.Text(description);
        _firstAction = _secondAction = null;
        _first.gameObject.SetActive(false);
        _second.gameObject.SetActive(false);
        _close.gameObject.SetActive(true);
        LagoonUI.SetDismiss(_close, _closeText, _okSprite, notice);
    }

    /// <summary>선택 버튼의 문구와 활성 상태를 함께 갱신한다.</summary>
    private static void Choice(Button button, TMP_Text text, string key, bool enabled, Color color)
    {
        text.text = LocalizationManager.Text(key);
        button.interactable = enabled;
        LagoonUI.Surface(button.image, enabled ? color : Gray);
        button.gameObject.SetActive(true);
    }

    /// <summary>계정 변경 결과나 현재 기능을 쓸 수 없는 이유를 표시한다.</summary>
    private void Message(string key) => Show("account.manage", key, true);

    /// <summary>복구할 수 없는 게스트 진행도를 잃을 수 있음을 전환 전에 알린다.</summary>
    private void AskRestore() => Confirm("account.restore", Linked ? "account.switch" : "account.lose_guest", Restore);

    /// <summary>기기에서 계정이 해제되는 시점을 알린다.</summary>
    private void AskLogout() => Confirm("account.logout", "account.logout_confirm", Logout);

    /// <summary>계정과 진행도 삭제는 반드시 별도로 확인한다.</summary>
    private void AskDelete()
    {
        Confirm("account.delete", "account.delete_confirm", Delete);
        if (GameSession.AppleLinked)
        {
            _description.text = LocalizationManager.Text("common.two_lines", _description.text,
                LocalizationManager.Text("account.delete_apple"));
        }
    }

    /// <summary>되돌리기 어려운 작업의 연속 터치를 막고 확인 후 실행할 <paramref name="accept"/>를 지정한다.</summary>
    private void Confirm(string title, string description, Action accept)
    {
        Show(title, description);
        _close.gameObject.SetActive(false);
        Choice(_first, _firstText, "common.cancel", true, Sky);
        Choice(_second, _secondText, title, true, Coral);
        _confirmAfter = Time.unscaledTime + .45f;
        _firstAction = CloseAccount;
        _secondAction = accept;
    }

    /// <summary>왼쪽 작업을 선택한다.</summary>
    [Preserve]
    public void FirstChoice()
    {
        if (IsOpen && _first.IsInteractable() && _firstAction != null)
        {
            _firstAction();
        }
    }

    /// <summary>오른쪽 작업을 선택한다. 확인 화면으로 전환한 직후의 중복 입력은 무시한다.</summary>
    [Preserve]
    public void SecondChoice()
    {
        if (IsOpen && _second.IsInteractable() && _secondAction != null && Time.unscaledTime >= _confirmAfter)
        {
            _secondAction();
        }
    }

    /// <summary>브라우저 인증을 기다리는 중이면 대기를 취소하고, 그 외에는 메뉴를 닫는다.</summary>
    [Preserve]
    public void CloseAccount()
    {
        if (_waiting)
        {
            GameSession.CancelSocial();
            return;
        }
        _confirmAfter = 0;
        _overlay.SetActive(false);
    }

    /// <summary>현재 계정에 제공자 로그인을 추가한다.</summary>
    private void Link() => Social(true);

    /// <summary>확인한 사용자의 기존 계정을 불러온다.</summary>
    private void Restore() => Social(false);

    /// <summary>연동 또는 복구를 시작하고 외부 인증 대기 중에는 취소만 허용한다.</summary>
    private void Social(bool link)
    {
        if (!Ready())
        {
            return;
        }
        _linking = link;
        _waiting = true;
        Show(_provider == "google" ? "account.google" : "account.apple", "account.authorize", true);
        _closeText.text = LocalizationManager.Text("common.cancel");
        GameSession.Social(_provider, link, Completed);
    }

    /// <summary>복구 수단을 다시 확인한 뒤 로그아웃한다.</summary>
    private void Logout()
    {
        if (CanRecover && Ready())
        {
            GameSession.Logout(Completed);
        }
    }

    /// <summary>확인한 계정 삭제를 요청한다.</summary>
    private void Delete()
    {
        if (Ready())
        {
            GameSession.DeleteAccount(Completed);
        }
    }

    /// <summary>미완료 저장이 없을 때만 진행하고 요청 중에는 메뉴 입력을 차단한다.</summary>
    private bool Ready()
    {
        if (!ServerProgress.CanAct || GameSession.Busy)
        {
            Message("account.busy");
            return false;
        }
        Message("account.working");
        _close.gameObject.SetActive(false);
        return true;
    }

    /// <summary>연동 후 상태를 갱신하고, 화면이 전환되는 작업은 재시작까지 입력을 계속 차단한다.</summary>
    private void Completed(string error)
    {
        if (this == null)
        {
            return;
        }
        bool social = _waiting;
        bool link = _linking;
        _waiting = false;
        _linking = false;
        if (error != null)
        {
            Message(error switch
            {
                "conflict" when link => "account.conflict",
                "conflict" when !social => "account.busy",
                "not_linked" => "account.not_linked",
                "no_recovery" => "account.no_recovery",
                "unavailable" => "account.unavailable",
                "cancelled" => "account.cancelled",
                "timeout" => "account.timeout",
                "busy" => "account.busy",
                _ => "account.failed"
            });
        }
        else if (link)
        {
            Refresh();
            Message("account.success");
        }
        else
        {
            Message("account.working");
            _close.gameObject.SetActive(false);
        }
    }
}
