using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static LocalizationManager;

/// <summary>리그와 대결 결과에서 같은 등급 방패와 진행 막대를 사용한다.</summary>
[Serializable]
internal sealed class LeagueBadge
{
    private static readonly string[] Shields = { "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Master", "Champion" };
    public RawImage Icon;
    public TMP_Text Division;

    /// <summary>마감 시 저장한 <paramref name="rank"/>의 영문 티어와 세부 단계를 분리한다.</summary>
    internal void Show(string rank)
    {
        if (string.IsNullOrWhiteSpace(rank))
        {
            Icon.enabled = false;
            Division.text = string.Empty;
            return;
        }
        int space = rank.IndexOf(' ');
        SetShield(Icon, space < 0 ? rank : rank.Substring(0, space));
        Division.text = space < 0 || !Icon.enabled ? string.Empty : rank.Substring(space + 1);
    }

    /// <summary>보상표 순서가 바뀌어도 <paramref name="icon"/>에 원래 티어 <paramref name="name"/>의 그림을 사용한다.</summary>
    internal static void SetShield(RawImage icon, string name)
    {
        int tier = Array.IndexOf(Shields, name);
        if (tier < 0)
        {
            // 예전 계정에는 한글로 저장한 프로필 등급도 있다.
            for (int i = 0; i < Shields.Length; i++)
            {
                if (name == Text(TextLanguage.Korean, "league." + Shields[i].ToLowerInvariant()))
                {
                    tier = i;
                    break;
                }
            }
        }
        icon.enabled = tier >= 0;
        if (tier >= 0)
        {
            Rect rect = icon.uvRect;
            rect.x = (4f + 116f * tier) / 1024f;
            icon.uvRect = rect;
        }
    }

    /// <summary>서버의 <paramref name="points"/>로 방패와 세부 단계를 선택한다.</summary>
    internal void SetPoints(int points)
    {
        LeagueData.Rules rules = ServerProgress.LeagueRules;
        int level = rules.Level(points);
        SetShield(Icon, rules.tiers[rules.TierIndex(level)].name);
        Division.text = !Icon.enabled ? string.Empty : rules.DivisionName(level);
    }

    /// <summary><paramref name="points"/>의 단계 진행률을 <paramref name="fill"/>에 표시하고 <paramref name="promoted"/>일 때 가득 채운다.</summary>
    internal static void Progress(RawImage fill, int points, bool promoted)
    {
        LeagueData.Rules rules = ServerProgress.LeagueRules;
        int level = rules.Level(points);
        bool full = promoted || level == rules.MaxLevel;
        float value = (points - rules.start - level * rules.step) / (float)rules.step;
        fill.rectTransform.localScale = new Vector3(full ? 1f : Mathf.Clamp01(value), 1f, 1f);
        Rect region = fill.uvRect;
        region.y = (559f - (full ? 22f : 0f)) / 1024f;
        fill.uvRect = region;
    }

    /// <summary>서버의 분기 번호 <paramref name="id"/>를 제목에 표시한다.</summary>
    internal static string Season(int id) => Text("league.season", id % 10);
}

/// <summary>프리팹의 고정 문구와 언어 키를 연결한다.</summary>
[Serializable]
internal sealed class LocalizedCaption
{
    public TMP_Text Label;
    public string Key;
}

/// <summary>배틀 리그의 현재 성적, 등급별 보상과 과거 시즌 정산을 표시한다.</summary>
internal sealed class LeaguePage : MonoBehaviour
{
    /// <summary>프리팹 패널 순서와 대응하는 리그 화면이다.</summary>
    private enum Page { Home, Standings, Rewards, History, Final, Claim, Placement }

    /// <summary>등급별 보상표의 한 줄과 현재 등급 강조다.</summary>
    [Serializable]
    private sealed class TierRow
    {
        public GameObject Holder;
        public RawImage Icon;
        public GameObject Glow;
        public TMP_Text Name;
        public TMP_Text Diamonds;
    }

    /// <summary>시즌 기록 목록의 선택 가능한 한 항목이다.</summary>
    [Serializable]
    private sealed class HistoryRow
    {
        public GameObject Root;
        public LeagueBadge Badge;
        public TMP_Text Season;
        public TMP_Text Rank;
        public TMP_Text Stats;
    }

    [SerializeField] private RawImage[] _art;
    [SerializeField] private Image[] _surfaces;
    [SerializeField] private GameObject _unplacedHome;
    [SerializeField] private TMP_Text _unplacedProgress;
    [SerializeField] private TMP_Text _unplacedGuide;
    [SerializeField] private GameObject _unplacedPlayer;
    [SerializeField] private GameObject _unplacedSeason;
    [SerializeField] private RawImage _shade;
    [SerializeField] private RectTransform _layout;
    [SerializeField] private RawImage _rays;
    [SerializeField] private TMP_Text _season;
    [SerializeField] private TMP_Text _timer;
    [SerializeField] private LeagueBadge _current;
    [SerializeField] private TMP_Text _rank;
    [SerializeField] private TMP_Text _record;
    [SerializeField] private TMP_Text _points;
    [SerializeField] private RawImage _fill;
    [SerializeField] private TMP_Text _progress;
    [SerializeField] private TMP_Text _previewDiamonds;
    [SerializeField] private TMP_Text _guide;
    [SerializeField] private TMP_Text _notice;
    [SerializeField] private Button _join;
    [SerializeField] private TMP_Text _rankingSeason;
    [SerializeField] private LeagueBadge _player;
    [SerializeField] private TMP_Text _playerName;
    [SerializeField] private TMP_Text _playerScore;
    [SerializeField] private TMP_Text _stats;
    [SerializeField] private TMP_Text _placement;
    [SerializeField] private TMP_Text _tableSeason;
    [SerializeField] private TierRow[] _tiers;
    [SerializeField] private TMP_Text _historyTitle;
    [SerializeField] private GameObject _historyList;
    [SerializeField] private GameObject _emptyHistory;
    [SerializeField] private HistoryRow[] _rows;
    [SerializeField] private Button _newer;
    [SerializeField] private Button _older;
    [SerializeField] private TMP_Text _finalSeason;
    [SerializeField] private TMP_Text _dates;
    [SerializeField] private LeagueBadge _closed;
    [SerializeField] private TMP_Text _finalRank;
    [SerializeField] private TMP_Text _finalPoints;
    [SerializeField] private TMP_Text _played;
    [SerializeField] private TMP_Text _wins;
    [SerializeField] private TMP_Text _winrate;
    [SerializeField] private TMP_Text _peak;
    [SerializeField] private TMP_Text _claimSeason;
    [SerializeField] private TMP_Text _prizeTitle;
    [SerializeField] private TMP_Text _paymentDiamonds;
    [SerializeField] private TMP_Text _receipt;
    [SerializeField] private TMP_Text _collectLabel;
    [SerializeField] private Button _collect;
    [SerializeField] private Sprite _okSprite;
    [SerializeField] private TMP_Text _startSeason;
    [SerializeField] private TMP_Text _period;
    [SerializeField] private LeagueBadge _before;
    [SerializeField] private LeagueBadge _after;
    [SerializeField] private TMP_Text _fromSeason;
    [SerializeField] private TMP_Text _fromRank;
    [SerializeField] private TMP_Text _toSeason;
    [SerializeField] private TMP_Text _toRank;
    [SerializeField] private RectTransform[] _heroes;
    [SerializeField] private GameObject[] _panels;
    [SerializeField] private LocalizedCaption[] _labels;

    private UILayout.Viewport _viewport;
    private float _popupScale = 1f;
    private LeagueData _shown;
    private Page _page;
    private int _offset;
    private int _selected;
    private long _second;
    private bool _available;
    private bool _hasLives;
    private float _elapsed;
    internal bool ArtReady => _shade.texture != null;

    /// <summary>프리팹에 지정한 금색 테두리와 패널, 버튼에 상점과 같은 모서리와 반사광을 적용한다.</summary>
    private void Awake()
    {
        foreach (Image surface in _surfaces)
        {
            LagoonUI.PrepareSurface(surface);
        }
    }

    /// <summary>첫 리그 탭 진입 때만 공용 원화 <paramref name="atlas"/>를 프리팹의 지정 이미지에 연결한다.</summary>
    internal void BindArt(Texture2D atlas)
    {
        foreach (RawImage image in _art)
        {
            image.texture = atlas;
        }
    }

    internal bool MatchReady { private get; set; }
    internal Action Join { private get; set; }
    internal Action CancelJoin { private get; set; }
    internal bool AtHome => _page == Page.Home;
    internal Action Close { private get; set; }

    /// <summary>다시 열면 현재 시즌을 표시하고 고정 문구의 언어를 갱신한다.</summary>
    private void OnEnable()
    {
        foreach (LocalizedCaption caption in _labels)
        {
            caption.Label.text = Text(caption.Key);
        }
        _offset = _selected = 0;
        _second = -1;
        Open(Page.Home);
    }

    /// <summary>배경은 화면을 채운 채 팝업 본문만 안전 영역의 중앙에서 키운다.</summary>
    internal void SetPopupScale(float visibility)
    {
        _popupScale = PopupMotion.Scale(visibility);
        FitPopup();
    }

    /// <summary>화면 크기가 바뀌어도 현재 전환 비율을 유지한다.</summary>
    private void FitPopup()
    {
        Rect safe = _viewport.SafeArea;
        float fit = Mathf.Min(safe.width / _layout.sizeDelta.x, safe.height / _layout.sizeDelta.y);
        _layout.localScale = Vector3.one * (fit * _popupScale);
    }

    /// <summary>기기의 안전 영역과 서버 응답을 반영하고 정산 연출을 재생한다.</summary>
    private void Update()
    {
        if (UILayout.TryUpdate(ref _viewport, ((RectTransform)transform).rect.size))
        {
            Rect safe = _viewport.SafeArea;
            FitPopup();
            _layout.anchoredPosition = safe.center - _viewport.CanvasSize * 0.5f;
        }
        if (_shown != ServerProgress.League)
        {
            Refresh();
        }
        _join.interactable = MatchReady && _hasLives && !ServerProgress.Failed;
        _collect.interactable = _available && ServerProgress.CanAct;
        if (_rays.gameObject.activeSelf && ServerProgress.Motion)
        {
            _elapsed += Time.unscaledDeltaTime;
            _rays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _elapsed * 9f);
            float t = Mathf.Clamp01(_elapsed / .36f);
            _heroes[_page - Page.Final].localScale = Vector3.one * (1f - Mathf.Cos(t * 4.5f) * (1f - t) * .32f);
        }
        long now = ServerProgress.Now;
        if (_second != now)
        {
            _second = now;
            if (!_hasLives && _page == Page.Home && _shown != null && ServerProgress.LeagueRules != null)
            {
                RefreshEntry(_shown.current, ServerProgress.LeagueRules);
            }
            long left = Math.Max(0L, ServerProgress.LeagueEndsAtUtc - now);
            _timer.text = left == 0 ? Text("lobby.league_pending") :
                Text("lobby.league_days", left / 86400, left / 3600 % 24, left / 60 % 60, left % 60);
        }
    }

    /// <summary>프리팹 버튼의 <paramref name="command"/>에 따라 화면을 바꾸거나 수령을 요청한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void Navigate(string command)
    {
        if (command == "close" && _page == Page.Home)
        {
            if (Close != null)
            {
                Close();
            }
            return;
        }
        if (_shown == null || _shown != ServerProgress.League || ServerProgress.LeagueRules == null)
        {
            return;
        }
        switch (command)
        {
            case "join":
                if (_join.interactable && Join != null)
                {
                    Join();
                }
                break;
            case "ranking":
                Open(Page.Standings);
                break;
            case "table":
                Open(Page.Rewards);
                break;
            case "history":
                if (_page == Page.Home)
                {
                    int first = Array.FindIndex(_shown.history, item => !item.claimed);
                    _offset = Math.Max(0, first) / _rows.Length * _rows.Length;
                }
                Open(Page.History);
                break;
            case "older":
            case "newer":
                _offset += command == "older" ? _rows.Length : -_rows.Length;
                History();
                break;
            case "entry0":
            case "entry1":
            case "entry2":
                int index = _offset + (command == "entry0" ? 0 : command == "entry1" ? 1 : 2);
                if (index < _shown.history.Length)
                {
                    _selected = _shown.history[index].season.id;
                    Open(Page.Final);
                }
                break;
            case "review":
                Open(Page.Claim);
                break;
            case "collect":
                Collect();
                break;
            case "home":
            case "close":
                Open(Page.Home);
                break;
        }
    }

    /// <summary>수령 완료 후에는 최근 참여 등급을 기준으로 이번 배치를 비교한다.</summary>
    private void Collect()
    {
        LeagueData.Settlement closed = Array.Find(_shown.history, item => item.season.id == _selected);
        if (_page != Page.Claim || closed == null || !ServerProgress.CanAct)
        {
            return;
        }
        if (closed.claimed)
        {
            Open(Page.Placement);
        }
        else if (CanReceiveDiamonds(closed.reward.dia))
        {
            ServerProgress.Send("leagueClaim", _selected);
        }
        else
        {
            Refresh();
        }
    }

    /// <summary>선택한 <paramref name="page"/>를 열고 정산 화면의 연출을 초기화한다.</summary>
    private void Open(Page page)
    {
        if (page != Page.Home)
        {
            CancelJoin?.Invoke();
        }
        _page = page;
        for (int i = 0; i < _panels.Length; i++)
        {
            _panels[i].SetActive(i == (int)page);
        }
        _rays.gameObject.SetActive(page >= Page.Final);
        if (page >= Page.Final)
        {
            _heroes[page - Page.Final].localScale = Vector3.one;
            _elapsed = 0f;
        }
        Refresh();
    }

    /// <summary>서버 응답이 교체될 때 시즌 번호를 유지하고 선택한 화면만 갱신한다.</summary>
    private void Refresh()
    {
        _shown = ServerProgress.League;
        LeagueData.Rules rules = ServerProgress.LeagueRules;
        if (_shown == null || rules == null || rules.step <= 0 || rules.tiers.Length == 0)
        {
            _unplacedHome.SetActive(false);
            _rank.gameObject.SetActive(true);
            _record.gameObject.SetActive(false);
            _rank.text = Text("lobby.league_pending");
            _join.interactable = _collect.interactable = false;
            _hasLives = false;
            _available = false;
            return;
        }
        LeagueData.Season season = _shown.current;
        int level = rules.Level(season.points);
        _season.text = _rankingSeason.text = _tableSeason.text = LeagueBadge.Season(season.id);
        switch (_page)
        {
            case Page.Home:
            case Page.Standings:
                Current(season, rules, level);
                break;
            case Page.Rewards:
                RewardTable(rules, season.placed ? rules.TierIndex(level) : -1);
                break;
            case Page.History:
                History();
                break;
            case Page.Placement:
                Placement(_shown.history[0], season, rules);
                break;
            default:
                LeagueData.Settlement closed = Array.Find(_shown.history, item => item.season.id == _selected);
                if (closed == null)
                {
                    Open(Page.History);
                    return;
                }
                Settlement(closed);
                break;
        }
    }

    /// <summary>사용자 <paramref name="season"/>의 공식전 성적과 <paramref name="rules"/>의 현재 <paramref name="level"/> 진행률을 표시한다.</summary>
    private void Current(LeagueData.Season season, LeagueData.Rules rules, int level)
    {
        UserProfile profile = UserDataManager.Instance.Profile;
        _notice.text = _shown.PendingCount > 0 ? Text("common.notice") : string.Empty;
        LocalizationManager.ShowNickname(_playerName, profile.Nickname);
        RefreshEntry(season, rules);
        _unplacedHome.SetActive(!season.placed);
        _unplacedPlayer.SetActive(!season.placed);
        _rank.gameObject.SetActive(season.placed);
        _record.gameObject.SetActive(season.placed);
        if (!season.placed)
        {
            ShowUnplaced(season);
            return;
        }
        string rank = rules.Rank(season.points);
        _current.SetPoints(season.points);
        _player.SetPoints(season.points);
        _record.text = Text("league.short", season.games, Rate(season));
        _rank.text = rank;
        int next = rules.start + (level + 1) * rules.step;
        bool top = level == rules.MaxLevel;
        _points.text = top ? Text("league.lp", season.points) : Text("league.goal", season.points, next);
        LeagueBadge.Progress(_fill, season.points, false);
        _progress.text = top ? Text("league.top") : Text("league.next", rules.Rank(next), next - season.points);
        _previewDiamonds.text = rules.tiers[rules.TierIndex(level)].dia.ToString("N0");
        _playerScore.text = Text("league.score", rank, season.points);
        _stats.text = Text("league.stats", season.games, season.wins, season.draws, season.games - season.wins - season.draws,
            Rate(season), season.best, season.games > 0 ? rules.Rank(season.peak) : Text("lobby.profile_blank"));
        _placement.text = Text("league.initial", rules.Rank(season.initial));
        if (_shown.history.Length > 0)
        {
            LeagueData.Settlement last = _shown.history[0];
            _placement.text = Text("league.placement", last.season.id / 10, last.season.id % 10,
                LeagueData.LocalRank(last.rank), rules.Rank(season.initial));
        }
    }

    /// <summary>등급이 확정되기 전에는 <paramref name="season"/>의 진행 횟수와 다음 단계만 공개한다.</summary>
    private void ShowUnplaced(LeagueData.Season season)
    {
        _current.Show(null);
        _player.Show(null);
        _unplacedProgress.text = _playerScore.text = _shown.ProgressLabel();
        _unplacedGuide.text = _stats.text = Text(_shown.InTutorial ? "tutorial.guide" : "league.placement_guide", season.placementTarget);
        int played = _shown.InTutorial ? _shown.tutorialGames : season.placementGames;
        int total = _shown.InTutorial ? 3 : season.placementTarget;
        _points.text = Text("league.goal", played, total);
        _progress.text = Text("league.remaining", total - played);
        _fill.rectTransform.localScale = new Vector3((float)played / Math.Max(1, total), 1f, 1f);
        _placement.text = _shown.history.Length > 0 ? Text("league.previous", LeagueData.LocalRank(_shown.history[0].rank)) :
            Text("lobby.unranked");
        _previewDiamonds.text = Text("lobby.profile_blank");
    }

    /// <summary>참여에 필요한 라이프가 부족하면 <paramref name="season"/>의 <paramref name="rules"/> 안내 자리에 충전 시간을 표시한다.</summary>
    private void RefreshEntry(LeagueData.Season season, LeagueData.Rules rules)
    {
        ulong cost = SpendingCosts.Current.EntryLives(_shown.InTutorial);
        _hasLives = ServerProgress.RemainingLives(out int seconds) >= cost;
        if (!_hasLives)
        {
            _guide.text = Text("lobby.need_lives", cost, seconds / 60, seconds % 60);
            return;
        }
        if (!season.placed)
        {
            _guide.text = Text(_shown.InTutorial ? "tutorial.before" : "league.auto_join");
            return;
        }
        _guide.text = season.games == 0 ? Text("league.qualify") : Text("league.rules", rules.win, rules.loss);
    }

    /// <summary>보상표는 <paramref name="rules"/>의 금액을 사용하고 <paramref name="current"/> 행을 강조한다.</summary>
    private void RewardTable(LeagueData.Rules rules, int current)
    {
        for (int i = 0; i < _tiers.Length; i++)
        {
            TierRow row = _tiers[i];
            row.Holder.SetActive(i < rules.tiers.Length);
            if (i >= rules.tiers.Length)
            {
                continue;
            }
            row.Glow.SetActive(i == current);
            LeagueBadge.SetShield(row.Icon, rules.tiers[i].name);
            LeagueData.Tier tier = rules.tiers[i];
            row.Name.text = LeagueData.LocalRank(tier.name);
            row.Diamonds.text = tier.dia.ToString("N0");
        }
    }

    /// <summary>기록을 최신순으로 표시하고 남은 항목이 있는 방향에만 이동 버튼을 둔다.</summary>
    private void History()
    {
        LeagueData.Settlement[] history = _shown.history;
        _offset = Mathf.Clamp(_offset, 0, Math.Max(0, history.Length - 1) / _rows.Length * _rows.Length);
        _older.gameObject.SetActive(_offset + _rows.Length < history.Length);
        _newer.gameObject.SetActive(_offset > 0);
        _historyList.SetActive(history.Length > 0);
        _emptyHistory.SetActive(history.Length == 0);
        _historyTitle.text = Text("league.history", _shown.PendingCount);
        for (int i = 0; i < _rows.Length; i++)
        {
            HistoryRow row = _rows[i];
            row.Root.SetActive(_offset + i < history.Length);
            if (!row.Root.activeSelf)
            {
                continue;
            }
            LeagueData.Settlement item = history[_offset + i];
            row.Badge.Show(item.rank);
            row.Season.text = Text("league.state", Text("league.year", item.season.id / 10, item.season.id % 10), Text(item.claimed ? "league.paid" : "league.ready"));
            row.Rank.text = LeagueData.LocalRank(item.rank);
            row.Stats.text = Text("league.short", item.season.games, Rate(item.season));
        }
    }

    /// <summary>마감 당시의 <paramref name="closed"/> 기록과 실제 지급액을 표시한다.</summary>
    private void Settlement(LeagueData.Settlement closed)
    {
        LeagueData.Season season = closed.season;
        _claimSeason.text = _finalSeason.text = LeagueBadge.Season(season.id);
        _dates.text = Period(season.id);
        _closed.Show(closed.rank);
        _finalRank.text = LeagueData.LocalRank(closed.rank);
        _finalPoints.text = Text("league.endpoints", season.points);
        _played.text = Text("league.games", season.games);
        _wins.text = Text("league.victories", season.wins);
        _winrate.text = Text("league.rate", Rate(season));
        _peak.text = Text("league.peak", season.best, LeagueData.LocalRank(closed.peakRank));
        _prizeTitle.text = Text("league.earned", _finalRank.text);
        _paymentDiamonds.text = closed.reward.dia.ToString("N0");
        _available = closed.claimed || CanReceiveDiamonds(closed.reward.dia);
        _receipt.text = closed.claimed ? Text("league.paid") : Text("league.basis");
        _collectLabel.text = Text(closed.claimed ? "league.begin" : "league.confirm");
        _collect.image.overrideSprite = closed.claimed ? _okSprite : null;
        _collectLabel.color = closed.claimed ? LagoonUI.ConfirmInk : new Color32(99, 39, 7, 255);
        if (!_available)
        {
            _receipt.text = Text("league.capacity", Text("currency.free_dia"));
            _collectLabel.text = Text("board.card_point_cap");
        }
        _collect.interactable = _available && ServerProgress.CanAct;
    }

    /// <summary>직전 참여 <paramref name="last"/>와 현재 <paramref name="season"/> 시작점에 적용한 <paramref name="rules"/>를 비교한다.</summary>
    private void Placement(LeagueData.Settlement last, LeagueData.Season season, LeagueData.Rules rules)
    {
        _startSeason.text = LeagueBadge.Season(season.id);
        _toSeason.text = Text("league.year", season.id / 10, season.id % 10);
        _period.text = Period(season.id);
        _before.Show(last.rank);
        _unplacedSeason.SetActive(!season.placed);
        if (season.placed)
        {
            _after.SetPoints(season.initial);
        }
        else
        {
            _after.Show(null);
        }
        _fromSeason.text = Text("league.year", last.season.id / 10, last.season.id % 10);
        _fromRank.text = LeagueData.LocalRank(last.rank);
        _toRank.text = season.placed ? rules.Rank(season.initial) : _shown.ProgressLabel();
    }

    /// <summary>분기 <paramref name="id"/>의 한국 시각 시작일과 마지막 날이다.</summary>
    private static string Period(int id)
    {
        DateTime start = new DateTime(id / 10, (id % 10 - 1) * 3 + 1, 1);
        return Text("league.period", start, start.AddMonths(3).AddDays(-1));
    }

    /// <summary><paramref name="season"/>의 공식전 승률이다.</summary>
    private static float Rate(LeagueData.Season season) => season.games > 0 ? 100f * season.wins / season.games : 0f;

    /// <summary>무료와 유료 다이아 합계에 시즌 보상 <paramref name="amount"/>를 더할 수 있는지 확인한다.</summary>
    private static bool CanReceiveDiamonds(ulong amount)
    {
        UserProfile profile = UserDataManager.Instance.Profile;
        return amount > 0 && profile.TotalDia <= ulong.MaxValue - amount;
    }
}
