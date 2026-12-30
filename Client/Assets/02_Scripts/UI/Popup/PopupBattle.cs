using System;
using System.Collections;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비 프로필과 같은 닉네임·등급 두 줄을 표시한다.</summary>
[Serializable]
internal sealed class BattleProfileView
{
    public RectTransform Root;
    public TMP_Text Name;
    public TMP_Text Rank;

    /// <summary><paramref name="name"/>과 <paramref name="rank"/>를 표시하고 빈 등급을 미배치로 안내한다.</summary>
    public void Show(string name, string rank)
    {
        LocalizationManager.ShowNickname(Name, name);
        Rank.text = LeagueData.LocalRank(rank);
    }
}

/// <summary>양쪽 프로필과 퍼즐 모드를 공개하고 연출이 끝나면 입장을 요청한다.</summary>
public sealed class PopupBattle : PopupHandler
{
    /// <summary>모드 하나의 그림과 이름을 강조하는 프리팹 참조다.</summary>
    [Serializable]
    private sealed class ModeView
    {
        public PuzzleType Type;
        public string LabelKey;
        public CanvasGroup Group;
        public Image Mask;
        public TMP_Text Label;
    }

    [SerializeField] private RectTransform _layout;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Text _versus;
    [SerializeField] private BattleProfileView _player;
    [SerializeField] private BattleProfileView _opponent;
    [SerializeField] private RawImage _question;
    [SerializeField] private Image _tray;
    [SerializeField] private Image _highlight;
    [SerializeField] private RectTransform _check;
    [SerializeField] private Image _checkBadge;
    [SerializeField] private ModeView[] _modes;
    [SerializeField] private TMP_Text _status;
    [SerializeField] private Image _footer;
    [SerializeField] private TMP_Text _duration;
    [SerializeField] private TMP_Text _cost;
    [SerializeField] private RawImage _heart;
    private UILayout.Viewport _viewport;
    private int _active = -1;
    private bool _searching;
    private float _elapsed;
    private float _nextStep;
    private Vector2 _left;
    private Vector2 _right;

    /// <summary>내 프로필 <paramref name="me"/>와 상대 <paramref name="nickname"/>·<paramref name="rank"/>, <paramref name="league"/>와 <paramref name="type"/>을 표시한다.
    /// 팝업이 열린 뒤 <paramref name="valid"/>로 확인하고 연출이 끝나면 <paramref name="enter"/>로 입장을 요청한다.</summary>
    internal void Present(UserProfile me, string nickname, string rank, LeagueData league, PuzzleType type, Func<bool> valid, Func<string> enter)
    {
        InitializeView(me, league.InTutorial);
        StartCoroutine(PlayMatch(nickname, rank, league, type, valid, enter));
    }

    /// <summary>상대 <paramref name="nickname"/>·<paramref name="rank"/>와 <paramref name="league"/>·<paramref name="type"/>에 맞춘 연출이다.
    /// 취소된 팝업은 <paramref name="valid"/> 검사와 <paramref name="enter"/> 요청을 진행하지 않는다.</summary>
    private IEnumerator PlayMatch(string nickname, string rank, LeagueData league, PuzzleType type, Func<bool> valid, Func<string> enter)
    {
        while ((_popup.IsAnimating || Main.Instance.IsAppInactive) && !Main.Instance.IsMovingScene)
        {
            yield return null;
        }
        _tray.gameObject.SetActive(true);
        if (!IsCurrent())
        {
            yield break;
        }
        if (!valid())
        {
            ShowFailure("match.failed");
            yield break;
        }
        int index = Array.FindIndex(_modes, mode => mode.Type == type);
        if (index < 0)
        {
            ShowFailure("common.prepare_failed");
            yield break;
        }
        if (!league.InTutorial)
        {
            _versus.gameObject.SetActive(true);
            _player.Root.gameObject.SetActive(true);
            _opponent.Root.gameObject.SetActive(true);
            _title.text = MatchTitle(league, "match.title");
            _searching = true;
            while ((_elapsed < .95f || Main.Instance.IsAppInactive) && !ServerProgress.Failed)
            {
                yield return null;
            }
            _searching = false;
            if (!IsCurrent())
            {
                yield break;
            }
        }
        Reveal(nickname, rank, league, index);
        yield return new WaitForSecondsRealtime(league.InTutorial ? 4f : 1.5f);
        while (Main.Instance.IsAppInactive && !ServerProgress.Failed)
        {
            yield return null;
        }
        if (!IsCurrent())
        {
            yield break;
        }
        string failure = enter();
        if (failure != null)
        {
            ShowFailure(failure);
        }
    }

    /// <summary>닫기나 씬 이동이 시작된 팝업에서 늦은 응답으로 입장하지 않게 한다.</summary>
    private bool IsCurrent() => !_popup.IsAnimating && ReferenceEquals(DomainManager.Instance.Peek(), _popup) && !Main.Instance.IsMovingScene;

    /// <summary>팝업이 열리는 동안 상대 탐색과 모드 선택을 숨긴다.</summary>
    private void Awake()
    {
        _title.text = LocalizationManager.Text("match.prepare");
        _player.Root.gameObject.SetActive(false);
        _opponent.Root.gameObject.SetActive(false);
        _versus.gameObject.SetActive(false);
        _tray.gameObject.SetActive(false);
    }

    /// <summary>내 프로필 <paramref name="me"/>와 연습 여부 <paramref name="tutorial"/>에 맞춰 탐색 화면을 준비한다.</summary>
    private void InitializeView(UserProfile me, bool tutorial)
    {
        _status.text = LocalizationManager.Text("match.choosing");
        _duration.text = LocalizationManager.Text("match.duration");
        _heart.gameObject.SetActive(!tutorial);
        _cost.text = tutorial ? LocalizationManager.Text("match.free")
            : LocalizationManager.Text("match.entry", SpendingCosts.Current.PuzzleEntryLives);
        _player.Show(me.Nickname, me.LeagueRank);
        _opponent.Name.text = LocalizationManager.Text("match.searching");
        _opponent.Rank.text = "···";
        _left = _player.Root.anchoredPosition;
        _right = _opponent.Root.anchoredPosition;
        _heart.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyResourceBar");
        _question.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyNavigation");
        LagoonUI.Surface(_tray, _tray.color);
        LagoonUI.Surface(_footer, _footer.color);
        LagoonUI.Surface(_highlight, _highlight.color);
        LagoonUI.Surface(_checkBadge, _checkBadge.color);
        foreach (ModeView mode in _modes)
        {
            mode.Label.text = LocalizationManager.Text(mode.LabelKey);
            LagoonUI.Surface(mode.Mask, Color.white);
        }
        Highlight(ServerProgress.Motion ? 0 : -1);
        _nextStep = .23f;
    }

    /// <summary>안전 영역에 맞춰 배율을 갱신하고 탐색 중에만 프로필과 모드 강조를 움직인다.</summary>
    private void Update()
    {
        if (UILayout.TryUpdate(ref _viewport, ((RectTransform)_title.canvas.rootCanvas.transform).rect.size))
        {
            Rect safe = _viewport.SafeArea;
            float scale = Mathf.Min(1f, safe.width / _layout.sizeDelta.x, safe.height / _layout.sizeDelta.y);
            _layout.localScale = Vector3.one * scale;
            _layout.anchoredPosition = safe.center - _viewport.CanvasSize * .5f;
        }
        if (!_searching || Main.Instance.IsAppInactive)
        {
            return;
        }
        _elapsed += Time.unscaledDeltaTime;
        if (!ServerProgress.Motion)
        {
            return;
        }
        if (_elapsed - Time.unscaledDeltaTime < .44f)
        {
            float offset = Mathf.SmoothStep(180f, 0f, _elapsed / .44f);
            _player.Root.anchoredPosition = _left + Vector2.left * offset;
            _opponent.Root.anchoredPosition = _right + Vector2.right * offset;
        }
        _question.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 9f * Mathf.Sin(_elapsed * 7f));
        if (_elapsed >= _nextStep)
        {
            Highlight((_active + 1) % _modes.Length);
            _nextStep = _elapsed + .23f;
        }
    }

    /// <summary>표시할 <paramref name="index"/>만 밝히고 선택 테두리를 옮긴다.</summary>
    private void Highlight(int index)
    {
        _active = index;
        for (int i = 0; i < _modes.Length; i++)
        {
            _modes[i].Group.alpha = i == index ? 1f : .53f;
        }
        _highlight.gameObject.SetActive(index >= 0);
        if (index < 0)
        {
            return;
        }
        RectTransform target = (RectTransform)_modes[index].Group.transform;
        _highlight.rectTransform.anchoredPosition = target.anchoredPosition;
        _check.anchoredPosition = target.anchoredPosition;
    }

    /// <summary>현재 단계의 판 번호를 표시하고 정규 리그에서는 기본 제목을 쓴다.</summary>
    private static string MatchTitle(LeagueData league, string key)
    {
        if (league.InTutorial)
        {
            return LocalizationManager.Text("league.tutorial", league.tutorialGames + 1);
        }
        if (league.Placing)
        {
            return LocalizationManager.Text("league.placing", league.current.placementGames + 1, league.current.placementTarget);
        }
        return LocalizationManager.Text(key);
    }

    /// <summary>상대 <paramref name="nickname"/>과 <paramref name="rank"/>를 표시하고 <paramref name="league"/> 단계의 <paramref name="index"/> 모드를 공개한다.</summary>
    private void Reveal(string nickname, string rank, LeagueData league, int index)
    {
        _question.gameObject.SetActive(false);
        _title.text = MatchTitle(league, "match.found");
        Highlight(index);
        _check.gameObject.SetActive(true);
        if (league.InTutorial)
        {
            _status.text = LocalizationManager.Text("tutorial." + _modes[index].Type.ToString().ToLowerInvariant());
            return;
        }
        _opponent.Show(nickname, rank);
        _status.text = LocalizationManager.Text("match.confirmed", _modes[index].Label.text);
    }

    /// <summary><paramref name="key"/>의 오류를 표시하고 닫아 다시 시도할 수 있게 한다.</summary>
    private void ShowFailure(string key)
    {
        _title.text = LocalizationManager.Text("match.error");
        _status.text = LocalizationManager.Text(key);
        LocalizationManager.ShowNickname(_opponent.Name, "-");
        _opponent.Rank.text = "-";
        _highlight.gameObject.SetActive(false);
        _check.gameObject.SetActive(false);
    }

    /// <summary>입장 전에 탐색과 결과 대기를 취소한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickClose()
    {
        if (!_popup.IsAnimating && !Main.Instance.IsMovingScene)
        {
            StopAllCoroutines();
            ClosePopup();
        }
    }
}
