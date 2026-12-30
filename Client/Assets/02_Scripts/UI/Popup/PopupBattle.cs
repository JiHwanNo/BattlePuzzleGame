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
    internal sealed class MatchResponse
    {
        public string[] records = null;
        public string offerId = null;
        public long expiresUtc = 0;
        public LeagueData league = null;
        [NonSerialized] internal string Uid;
        [NonSerialized] internal ReplayData Replay;
        [NonSerialized] internal GameSpec Battle;

        /// <summary>팝업과 튜토리얼 소개 연출까지 5초의 여유를 더 두고 캐시를 선택한다.</summary>
        internal bool CanStartPresentation => IsReady && expiresUtc > ServerProgress.Now + 35;

        /// <summary>입장 준비 시간까지 유효한 현재 계정의 로비 기록만 사용한다.</summary>
        internal bool IsReady
        {
            get
            {
                LeagueData.Season current = ServerProgress.League?.current;
                if (Battle == null || Uid != UserDataManager.Instance.Profile?.Uid || current == null ||
                    expiresUtc <= ServerProgress.Now + 30 || league?.current == null)
                {
                    return false;
                }
                // 분기 전환 직후에는 새 제안이 기존 로비 상태보다 먼저 도착할 수 있다.
                return league.current.id > current.id || (league.current.id == current.id &&
                    league.current.points == current.points && league.current.placementGames == current.placementGames &&
                    league.current.games == current.games && league.tutorialGames == ServerProgress.League.tutorialGames);
            }
        }

        public OpponentProfile opponent = null;
    }

    /// <summary>상대 프로필 창에 표시할 서버 정보다.</summary>
    [Serializable]
    internal sealed class OpponentProfile
    {
        public string nickname = null;
        public string leagueRank = null;
    }

    /// <summary>로비 프로필과 같은 닉네임·등급 두 줄을 표시한다.</summary>
    [Serializable]
    internal sealed class ProfileView
    {
        public RectTransform Root;
        public TMP_Text Name;
        public TMP_Text Rank;
        internal string Nickname { get; private set; }

        /// <summary><paramref name="name"/>과 <paramref name="rank"/>를 표시하고 빈 등급을 미배치로 안내한다.</summary>
        public void Show(string name, string rank)
        {
            Nickname = name;
            LocalizationManager.ShowNickname(Name, name);
            Rank.text = LeagueData.LocalRank(rank);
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
    internal MatchResponse Match { private get; set; }
    private int _active = -1;
    private bool _searching;
    private float _elapsed;
    private float _nextStep;
    private Vector2 _left;
    private Vector2 _right;

    /// <summary>서버가 정한 상대와 퍼즐 모드를 공개한 뒤 대전에 입장한다.</summary>
    private IEnumerator Start()
    {
        UserProfile me = UserDataManager.Instance.Profile;
        InitializeView(me);
        MatchResponse response = Match;
        while ((_popup.IsAnimating || Main.Instance.IsAppInactive) && !Main.Instance.IsMovingScene)
        {
            yield return null;
        }
        _tray.gameObject.SetActive(true);
        if (!IsCurrent())
        {
            yield break;
        }
        if (ServerProgress.Failed || response == null || !response.IsReady)
        {
            ShowFailure("match.failed");
            yield break;
        }
        LeagueData league = response.league;
        GameSpec battle = response.Battle;
        int index = Array.FindIndex(_modes, mode => mode.Type == battle.rule.puzzleType);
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
        Reveal(response.opponent, me, index);
        yield return new WaitForSecondsRealtime(league.InTutorial ? 4f : 1.5f);
        while (Main.Instance.IsAppInactive && !ServerProgress.Failed)
        {
            yield return null;
        }
        if (!IsCurrent())
        {
            yield break;
        }
        UserProfile current = UserDataManager.Instance.Profile;
        if (ServerProgress.Failed || current == null || me.Uid != current.Uid || !response.IsReady)
        {
            ShowFailure("match.failed");
            yield break;
        }
        if (!league.InTutorial && !LobbyMain.TryAttachPlayerDefense(battle))
        {
            ShowFailure("common.prepare_failed");
            yield break;
        }
        StageInjection stage = StageInjection.Instance;
        stage.SetPreparedBattle(response.Replay, battle, league.InTutorial ? null : _opponent.Nickname,
            league.InTutorial ? null : _opponent.Rank.text, response.offerId);
        if (!stage.TryRequestEntry())
        {
            ShowFailure("ready.need_lives");
            yield break;
        }
        Main.Instance.MoveScene(SceneEnum.LobbyScene, SceneEnum.GameScene);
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

    /// <summary>내 프로필 <paramref name="me"/>와 아직 정해지지 않은 상대를 표시한다.</summary>
    private void InitializeView(UserProfile me)
    {
        _status.text = LocalizationManager.Text("match.choosing");
        _duration.text = LocalizationManager.Text("match.duration");
        bool tutorial = Match?.league?.InTutorial == true;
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

    /// <summary>상대 <paramref name="profile"/>과 <paramref name="index"/> 모드를 공개한다.
    /// 프로필이 없는 구형 단일 계정 서버에서는 기록 소유자인 <paramref name="me"/>를 사용한다.</summary>
    private void Reveal(OpponentProfile profile, UserProfile me, int index)
    {
        _question.gameObject.SetActive(false);
        LeagueData league = Match.league;
        _title.text = MatchTitle(league, "match.found");
        Highlight(index);
        _check.gameObject.SetActive(true);
        if (league.InTutorial)
        {
            _status.text = LocalizationManager.Text("tutorial." + _modes[index].Type.ToString().ToLowerInvariant());
            return;
        }
        _player.Show(me.Nickname, me.LeagueRank);
        if (profile == null || string.IsNullOrWhiteSpace(profile.nickname))
        {
            _opponent.Show(me.Nickname, me.LeagueRank);
        }
        else
        {
            _opponent.Show(profile.nickname, profile.leagueRank);
        }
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
