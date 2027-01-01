using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>스테이지 팝업에서 미리 고른 퍼즐을 슬롯으로 공개하고 시작한다.</summary>
public class PopupReady : PopupHandler
{
    [SerializeField] private Image _platePrefab;
    [SerializeField] private TMP_Text _titleText;
    [SerializeField] private TMP_Text _startLabel;
    [SerializeField] private TMP_Text _statusText;
    [SerializeField] private TMP_Text _lifeText;
    [SerializeField] private RawImage _reel;
    [SerializeField] private Button _startButton;
    [SerializeField] private Button _closeButton;

    // 이미지의 왼쪽부터 링크, 3매치, 탭 매치 순서입니다.
    private static readonly string[] RulePaths = { "LinkMatchRule", "ThreeMatchRule", "TapMatchRule" };
    private static readonly string[] ModeNames = { "mode.link", "mode.three_match", "mode.tap_match" };

    private Vector2 _previewSize;
    private int _selectedMode;
    private bool _spinning;
    private Coroutine _charging;

    /// <summary>첫 프레임 전에 결과를 정하고 라이프 상태를 표시합니다.</summary>
    private void Awake()
    {
        _startLabel.text = LocalizationManager.Text("ready.start");
        _titleText.text = LocalizationManager.Text("ready.title_stage");
        _statusText.text = LocalizationManager.Text("ready.modes");
        _previewSize = _reel.rectTransform.sizeDelta;
        LagoonUI.Backplate(_platePrefab, _reel.rectTransform, "ReelPlate", new Color32(41, 159, 170, 255), new Vector2(12f, 55f));
        LagoonUI.Backplate(_platePrefab, _lifeText.rectTransform, "LifePlate", new Color32(180, 246, 229, 255), Vector2.zero);
        _selectedMode = UnityEngine.Random.Range(0, RulePaths.Length);
    }

    /// <summary>열린 팝업만 계정의 라이프 변경을 구독한다.</summary>
    private void OnEnable()
    {
        ServerProgress.Approved += RefreshLives;
        RefreshLives();
    }

    /// <summary>닫힌 팝업의 예약과 구독을 해제한다.</summary>
    private void OnDisable()
    {
        ServerProgress.Approved -= RefreshLives;
        if (_charging != null)
        {
            StopCoroutine(_charging);
            _charging = null;
        }
    }

    /// <summary>실제 충전 중에만 다음 표시를 예약한다.</summary>
    private System.Collections.IEnumerator NextSecond()
    {
        yield return new WaitForSecondsRealtime(1f);
        _charging = null;
        RefreshLives();
    }

    /// <summary>라이프와 다음 충전까지 남은 시간을 표시한다.</summary>
    private void RefreshLives()
    {
        ulong lives = ServerProgress.RemainingLives(out int seconds);
        SpendingCosts costs = SpendingCosts.Current;
        if (costs == null)
        {
            _lifeText.text = LocalizationManager.Text("ready.cost_failed");
            _startButton.interactable = false;
            return;
        }
        _lifeText.text = LocalizationManager.Text("ready.lives", lives, PlayerLives.Capacity, costs.PuzzleEntryLives);
        if (seconds > 0)
        {
            if (_charging == null)
            {
                _charging = StartCoroutine(NextSecond());
            }
            _lifeText.text = LocalizationManager.Text("ready.life_refill", _lifeText.text,
                LocalizationManager.Text("ready.next_life", seconds / 60, seconds % 60));
        }
        _startButton.interactable = !_spinning && lives >= costs.PuzzleEntryLives;
    }

    /// <summary>중복 클릭을 막고 미리 선택된 모드의 슬롯 연출을 시작합니다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickStart()
    {
        if (_spinning || _popup.IsAnimating || !_startButton.interactable)
        {
            return;
        }
        _spinning = true;
        _startButton.interactable = false;
        _closeButton.interactable = false;
        StartCoroutine(SpinAndStart());
    }

    /// <summary>릴을 감속해 선택된 칸에 정지한 뒤 데이터를 준비하고 라이프를 사용합니다.</summary>
    private IEnumerator SpinAndStart()
    {
        _statusText.text = LocalizationManager.Text("ready.drawing");
        const float spinSeconds = 3f;
        const float resultSeconds = 2f;
        int steps = RulePaths.Length * 4 + _selectedMode;
        double startedAt = Time.realtimeSinceStartupAsDouble;
        while (Time.realtimeSinceStartupAsDouble - startedAt < spinSeconds)
        {
            float elapsed = (float)(Time.realtimeSinceStartupAsDouble - startedAt);
            float t = Mathf.Clamp01(elapsed / spinSeconds);
            float position = steps * (1f - Mathf.Pow(1f - t, 2f));
            float zoom = Mathf.SmoothStep(0f, 1f, elapsed / 0.28f);
            Vector2 size = Vector2.Lerp(_previewSize, new Vector2(300f, 300f), zoom);
            _reel.rectTransform.sizeDelta = size;
            _reel.uvRect = new Rect(position / RulePaths.Length, 0f, size.x / (size.y * RulePaths.Length), 1f);
            yield return null;
        }
        _reel.rectTransform.sizeDelta = new Vector2(300f, 300f);
        _reel.uvRect = new Rect((float)_selectedMode / RulePaths.Length, 0f, 1f / RulePaths.Length, 1f);
        _statusText.text = LocalizationManager.Text("ready.mode_won", LocalizationManager.Text(ModeNames[_selectedMode]));
        yield return new WaitForSecondsRealtime(resultSeconds);
        while (Main.Instance != null && Main.Instance.IsAppInactive)
        {
            yield return null;
        }

        if (_popup.IsAnimating || Main.Instance == null || Main.Instance.IsMovingScene ||
            StageInjection.Instance == null || !PrepareSelectedGame())
        {
            Debug.LogError("[PopupReady] 게임 진입을 준비하지 못했습니다.");
            RestoreButtons(LocalizationManager.Text("common.prepare_failed"));
            yield break;
        }
        StartPreparedGame();
    }

    /// <summary>준비된 판의 입장을 예약하고 보드를 구성할 게임 씬으로 이동한다.</summary>
    private void StartPreparedGame()
    {
        if (Main.Instance == null || Main.Instance.IsMovingScene)
        {
            return;
        }
        if (!StageInjection.Instance.TryRequestEntry())
        {
            RestoreButtons(LocalizationManager.Text("ready.need_lives"));
            return;
        }
        Main.Instance.MoveScene(SceneEnum.LobbyScene, SceneEnum.GameScene);
    }

    /// <summary>릴에 표시한 규칙 주소로 스테이지를 준비한다.</summary>
    private bool PrepareSelectedGame() => StageInjection.Instance.MakeGameSpec(RulePaths[_selectedMode], "Stage");

    /// <summary>시작 실패 시 선택 결과를 감추고 버튼을 다시 활성화합니다.</summary>
    /// <param name="message">팝업에 표시할 실패 사유입니다.</param>
    private void RestoreButtons(string message)
    {
        _spinning = false;
        _reel.rectTransform.sizeDelta = _previewSize;
        _reel.uvRect = new Rect(0f, 0f, 1f, 1f);
        _statusText.text = message;
        _closeButton.interactable = true;
        RefreshLives();
    }

    /// <summary>추첨 전에는 라이프를 소모하지 않고 팝업을 닫습니다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickClose()
    {
        if (!_spinning)
        {
            ClosePopup();
        }
    }
}
