using System;
using System.Collections;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비에서 양쪽 프로필을 보여주고, 서버가 돌려준 상대 기록과 같은 퍼즐 모드로 입장한다.</summary>
public sealed class PopupBattle : PopupHandler
{
    /// <summary>상대가 남긴 퍼즐별 최신 기록과 공개 프로필이다.</summary>
    [Serializable]
    private sealed class MatchResponse
    {
        public string[] records = null;
        public OpponentProfile opponent = null;
    }

    /// <summary>상대 프로필 창에 표시할 서버 정보다.</summary>
    [Serializable]
    private sealed class OpponentProfile
    {
        public string nickname = null;
        public string leagueRank = null;
    }

    /// <summary>로비 프로필과 같은 닉네임·등급 두 줄을 표시한다.</summary>
    [Serializable]
    private sealed class ProfileView
    {
        public RectTransform Root;
        public TMP_Text Name;
        public TMP_Text Rank;

        /// <summary><paramref name="name"/>과 <paramref name="rank"/>를 표시하고 빈 등급을 미배치로 안내한다.</summary>
        public void Show(string name, string rank)
        {
            Name.text = string.IsNullOrWhiteSpace(name) ? LocalizationManager.Text("lobby.player_default") : name;
            Rank.text = string.IsNullOrWhiteSpace(rank) ? LocalizationManager.Text("lobby.unranked") : rank;
        }
    }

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
    [SerializeField] private ProfileView _player;
    [SerializeField] private ProfileView _opponent;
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

    /// <summary>매칭 응답을 기다리며 모드를 순환하고, 호환 기록의 사양만 게임 씬에 전달한다.</summary>
    private IEnumerator Start()
    {
        UserProfile me = UserDataManager.Instance.Profile;
        InitializeView(me);
        _searching = true;
        MatchResponse response = null;
        yield return NetworkManager.Instance.Get<MatchResponse>("user/replays?match=1", data => response = data,
            error => response = null, destroyCancellationToken);
        // 로컬 응답이 즉시 와도 양쪽 프로필이 등장하고 세 모드를 한 번 보여준다.
        while ((_elapsed < .95f || Main.Instance.IsAppInactive) && !ServerProgress.Failed)
        {
            yield return null;
        }
        _searching = false;
        if (!IsCurrent())
        {
            yield break;
        }
        if (ServerProgress.Failed || response == null || !ReplayStorage.TryLoadLatest(response.records, out ReplayData[] records) ||
            !LobbyMain.PrepareBattle(records, out ReplayData opponent, out GameSpec battle))
        {
            ShowFailure("match.failed");
            yield break;
        }
        int index = Array.FindIndex(_modes, mode => mode.Type == battle.rule.puzzleType);
        if (index < 0)
        {
            ShowFailure("common.prepare_failed");
            yield break;
        }
        Reveal(response.opponent, opponent != null, me, index);
        yield return new WaitForSecondsRealtime(1.5f);
        while (Main.Instance.IsAppInactive && !ServerProgress.Failed)
        {
            yield return null;
        }
        if (!IsCurrent())
        {
            yield break;
        }
        UserProfile current = UserDataManager.Instance.Profile;
        if (ServerProgress.Failed || current == null || me.Uid != current.Uid)
        {
            ShowFailure("match.failed");
            yield break;
        }
        StageInjection stage = StageInjection.Instance;
        stage.SetPreparedBattle(opponent, battle);
        if (!stage.TryRequestPaidEntry())
        {
            ShowFailure("ready.need_lives");
            yield break;
        }
        Main.Instance.MoveScene(SceneEnum.LobbyScene, SceneEnum.GameScene);
    }

    /// <summary>닫기나 씬 이동이 시작된 팝업에서 늦은 응답으로 입장하지 않게 한다.</summary>
    private bool IsCurrent() => !_popup.IsAnimating && ReferenceEquals(DomainManager.Instance.Peek(), _popup) && !Main.Instance.IsMovingScene;

    /// <summary>내 프로필 <paramref name="me"/>와 아직 정해지지 않은 상대를 표시한다.</summary>
    private void InitializeView(UserProfile me)
    {
        _title.text = LocalizationManager.Text("match.title");
        _status.text = LocalizationManager.Text("match.choosing");
        _duration.text = LocalizationManager.Text("match.duration");
        _cost.text = LocalizationManager.Text("match.entry", SpendingCosts.Current.PuzzleEntryLives);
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
        if (UILayout.TryUpdate(ref _viewport, _title.canvas.rootCanvas.scaleFactor))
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

    /// <summary><paramref name="matched"/>에 따라 <paramref name="profile"/> 또는 첫 판을 공개하고 <paramref name="index"/> 모드를 확정한다.
    /// 프로필이 없는 구형 단일 계정 서버에서는 기록 소유자인 <paramref name="me"/>를 사용한다.</summary>
    private void Reveal(OpponentProfile profile, bool matched, UserProfile me, int index)
    {
        _question.gameObject.SetActive(false);
        _title.text = LocalizationManager.Text(matched ? "match.found" : "match.first");
        if (matched)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.nickname))
            {
                _opponent.Show(me.Nickname, me.LeagueRank);
            }
            else
            {
                _opponent.Show(profile.nickname, profile.leagueRank);
            }
        }
        else
        {
            _versus.text = "GO";
            _opponent.Name.text = LocalizationManager.Text("match.solo");
            _opponent.Rank.text = "—";
        }
        Highlight(index);
        _check.gameObject.SetActive(true);
        _status.text = LocalizationManager.Text("match.confirmed", _modes[index].Label.text);
    }

    /// <summary><paramref name="key"/>의 오류를 표시하고 닫아 다시 시도할 수 있게 한다.</summary>
    private void ShowFailure(string key)
    {
        _title.text = LocalizationManager.Text("match.error");
        _status.text = LocalizationManager.Text(key);
        _opponent.Name.text = "—";
        _opponent.Rank.text = "—";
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
