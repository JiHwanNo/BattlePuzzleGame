using System;
using System.Collections;
using System.Globalization;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>검증된 대결의 두 프로필을 맞붙이고 퍼즐 점수, 정찰병 감점과 최종 점수 막대를 차례로 공개한다.</summary>
public sealed class BattleResultView : MonoBehaviour
{
    /// <summary>한 항목의 수치 두 개와 강조 테두리, 양방향 막대를 관리한다.</summary>
    [Serializable]
    private sealed class ScoreRow
    {
        public Image Frame;
        public Image Background;
        public BattleScoreBars Bars;
        public TMP_Text Label;
        public TMP_Text Left;
        public TMP_Text Right;
        private int _mine;
        private int _theirs;
        private float _progress = -1f;

        /// <summary><paramref name="key"/> 문구와 양쪽 값 <paramref name="mine"/>, <paramref name="theirs"/>를 설정한다.</summary>
        public void Bind(string key, int mine, int theirs)
        {
            Label.text = LocalizationManager.Text(key);
            _mine = mine;
            _theirs = theirs;
            LagoonUI.Surface(Frame, Frame.color);
            LagoonUI.Surface(Background, Background.color);
        }

        /// <summary><paramref name="progress"/>만큼 숫자와 길이를 함께 바꾸고 <paramref name="focus"/>인 행을 강조한다.</summary>
        public bool Animate(float progress, bool focus)
        {
            Frame.enabled = focus;
            // 진행률은 감소하지 않는다. 1에 가까운 값과 최종값을 구분해 정산 점수를 정확히 표시한다.
            if (_progress >= progress)
            {
                return false;
            }
            _progress = progress;
            Bars.SetValues(_mine, _theirs, progress);
            Left.text = Number(_mine, progress);
            Right.text = Number(_theirs, progress);
            return true;
        }
    }

    private const float RevealTime = 1.42f;
    private const float EndTime = RevealTime + 0.94f;

    [SerializeField] private CanvasGroup _overlay;
    [SerializeField] private RectTransform _layout;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private BattleProfileView _player;
    [SerializeField] private BattleProfileView _opponent;
    [SerializeField] private RectTransform _versus;
    [SerializeField] private TMP_Text _versusLabel;
    [SerializeField] private RectTransform _check;
    [SerializeField] private Image _badge;
    [SerializeField] private Image _tray;
    [SerializeField] private RawImage _modeIcon;
    [SerializeField] private TMP_Text _status;
    [SerializeField] private ScoreRow _puzzle;
    [SerializeField] private ScoreRow _scouts;
    [SerializeField] private ScoreRow _final;
    [SerializeField] private TMP_Text _perScout;
    [SerializeField] private TMP_Text _leftPenalty;
    [SerializeField] private TMP_Text _rightPenalty;
    [SerializeField] private RectTransform _settlement;
    [SerializeField] private RectTransform _coin;
    [SerializeField] private RectTransform[] _flyingCoins;
    [SerializeField] private TMP_Text _roundGold;
    [SerializeField] private TMP_Text _pendingGold;
    [SerializeField] private TMP_Text _retryHint;
    [SerializeField] private CanvasGroup _actions;
    [SerializeField] private TMP_Text _retry;
    [SerializeField] private TMP_Text _lobby;
    [SerializeField] private Image[] _sparks;
    [SerializeField] private BattleVictoryBurst _victoryBurst;
    [SerializeField] private float _verdictSize;
    [SerializeField] private Color _victory;
    [SerializeField] private Color _defeat;
    [SerializeField] private Color _winner;

    [SerializeField] private RectTransform _resultContent;
    [SerializeField] private GameObject _leaguePanel;
    [SerializeField] private LeagueBadge _resultBadge;
    [SerializeField] private TMP_Text _resultRank;
    [SerializeField] private TMP_Text _delta;
    [SerializeField] private RawImage _fill;
    [SerializeField] private TMP_Text _change;
    [SerializeField] private GameObject _promotionButton;
    [SerializeField] private GameObject _promotion;
    [SerializeField] private RectTransform _rays;
    [SerializeField] private TMP_Text _season;
    [SerializeField] private TMP_Text _promoted;
    [SerializeField] private LeagueBadge _before;
    [SerializeField] private LeagueBadge _after;
    [SerializeField] private TMP_Text _fromRank;
    [SerializeField] private TMP_Text _toRank;
    [SerializeField] private TMP_Text _achieved;
    [SerializeField] private LocalizedCaption[] _labels;

    private Action<bool> _retryRequested;
    private Action _lobbyRequested;
    private UILayout.Viewport _viewport;
    private BattleScore _mine;
    private BattleScore _theirs;
    private string _mode;
    private int _outcome;
    private Vector2 _left;
    private Vector2 _right;
    private Vector2 _buttons;
    private float _time;
    private bool _revealed;
    private string _earnedRank;
    private int _earnedPoints;
    private ulong? _shownRoundGold;
    private ulong? _shownPendingGold;
    private bool _continueTutorial;
    private bool _tutorial;

    /// <summary>결과창에서 재도전·다음 연습 <paramref name="retry"/>과 로비 복귀 <paramref name="lobby"/> 요청을 전달한다.</summary>
    internal void Initialize(Action<bool> retry, Action lobby)
    {
        _retryRequested = retry;
        _lobbyRequested = lobby;
    }

    /// <summary>개인 기록 측정 결과로 <paramref name="type"/>과 <paramref name="score"/>만 표시한다.</summary>
    internal void ShowTutorial(PuzzleType type, int score)
    {
        gameObject.SetActive(true);
        PopupMotion.Play(_resultContent);
        _tutorial = true;
        _revealed = true;
        _time = EndTime;
        _overlay.alpha = 1f;
        _player.Root.gameObject.SetActive(false);
        _opponent.Root.gameObject.SetActive(false);
        _versus.gameObject.SetActive(false);
        _check.gameObject.SetActive(false);
        _puzzle.Label.transform.parent.gameObject.SetActive(false);
        _scouts.Label.transform.parent.gameObject.SetActive(false);
        _final.Label.transform.parent.gameObject.SetActive(false);
        _perScout.gameObject.SetActive(false);
        foreach (Image spark in _sparks)
        {
            spark.gameObject.SetActive(false);
        }
        LagoonUI.Surface(_tray, _tray.color);
        _tray.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 238f);
        _tray.rectTransform.anchoredPosition = Vector2.up * 76f;
        _title.rectTransform.anchoredPosition = Vector2.up * 60f;
        _title.rectTransform.SetAsLastSibling();
        _title.rectTransform.localScale = Vector3.one;
        _title.text = LocalizationManager.Text("tutorial.score", Number(score, 1f));
        _status.rectTransform.anchoredPosition = Vector2.up * 148f;
        BindMode(type);
        _modeIcon.gameObject.SetActive(false);
        _status.text = LocalizationManager.Text("result.checking", _mode);
        _settlement.gameObject.SetActive(false);
        _actions.gameObject.SetActive(false);
        _retry.text = LocalizationManager.Text("result.free_retry");
        _lobby.text = LocalizationManager.Text("result.lobby");
        RefreshLayout();
    }

    /// <summary>내 프로필 <paramref name="me"/>와 상대 닉네임 <paramref name="opponentName"/>, 등급 <paramref name="opponentRank"/>을 표시한다.</summary>
    internal void BindProfiles(UserProfile me, string opponentName, string opponentRank)
    {
        _player.Show(me.Nickname, me.LeagueRank);
        _opponent.Show(opponentName, opponentRank);
    }

    /// <summary><paramref name="type"/> 대결에서 확정된 <paramref name="mine"/>과 <paramref name="theirs"/>를 표시한다.
    /// <paramref name="penalty"/>는 한 마리당 감점이며 방어선이 없는 구형 기록은 음수로 구분한다.</summary>
    internal void Show(PuzzleType type, BattleScore mine, BattleScore theirs, int penalty)
    {
        // 중첩 캔버스가 씬의 픽셀 밀도를 상속한 뒤에 9분할 테두리를 설정한다.
        gameObject.SetActive(true);
        PopupMotion.Play(_resultContent);
        _mine = mine;
        _theirs = theirs;
        _outcome = mine.CompareTo(theirs);
        _left = _player.Root.anchoredPosition;
        _right = _opponent.Root.anchoredPosition;
        _buttons = ((RectTransform)_actions.transform).anchoredPosition;
        BindMode(type);
        _versusLabel.text = LocalizationManager.Text("common.versus");
        _title.text = LocalizationManager.Text("result.counting");
        SetStatus("result.checking");
        _settlement.gameObject.SetActive(false);
        _retry.text = LocalizationManager.Text("result.free_retry");
        _lobby.text = LocalizationManager.Text("result.lobby");
        _puzzle.Bind("result.puzzle", mine.PuzzleScore, theirs.PuzzleScore);
        _scouts.Bind("result.scouts", mine.Survivors, theirs.Survivors);
        _final.Bind("result.total", mine.FinalScore, theirs.FinalScore);
        _perScout.text = penalty < 0 ? LocalizationManager.Text("result.no_defense") : LocalizationManager.Text("result.per_scout", penalty);
        _leftPenalty.gameObject.SetActive(penalty >= 0);
        _rightPenalty.gameObject.SetActive(penalty >= 0);
        LagoonUI.Surface(_tray, _tray.color);
        LagoonUI.Surface(_badge, _badge.color);
        _time = ServerProgress.Motion ? 0f : EndTime;
        RefreshLayout();
        Animate();
    }

    /// <summary>매칭 때 사용한 릴의 <paramref name="type"/> 칸과 모드 이름을 연결한다.</summary>
    private void BindMode(PuzzleType type)
    {
        int index;
        switch (type)
        {
            case PuzzleType.Link:
                _mode = LocalizationManager.Text("mode.link");
                index = 0;
                break;
            case PuzzleType.ThreeMatch:
                _mode = LocalizationManager.Text("mode.three_match");
                index = 1;
                break;
            default:
                _mode = LocalizationManager.Text("mode.tap_match");
                index = 2;
                break;
        }
        _modeIcon.uvRect = new Rect(index / 3f, 0f, 1f / 3f, 1f);
    }

    /// <summary>번역 키 <paramref name="key"/>의 실제 너비에 맞춰 모드 그림을 문구 왼쪽에 둔다.</summary>
    private void SetStatus(string key)
    {
        _status.text = LocalizationManager.Text(key, _mode);
        float width = Mathf.Min(_status.rectTransform.rect.width, _status.preferredWidth);
        Vector2 position = _status.rectTransform.anchoredPosition;
        position.x = -width * 0.5f - 8f;
        _modeIcon.rectTransform.anchoredPosition = position;
    }

    /// <summary>복귀나 계정 확인 중에는 공개 시점을 넘기지 않는다.</summary>
    private void Update()
    {
        RefreshLayout();
        // 결과 연출보다 완주 응답이 늦어도 이번 판의 확정값만 표시한다.
        if (_revealed && !_settlement.gameObject.activeSelf && ServerProgress.CanRetry)
        {
            ShowSettlement();
        }
        if (_promotion.activeSelf && ServerProgress.Motion)
        {
            _rays.Rotate(Vector3.forward, Time.unscaledDeltaTime * 9f);
        }
        if (_time < EndTime && !Main.Instance.IsAppInactive)
        {
            _time = Mathf.Min(EndTime, _time + Time.unscaledDeltaTime);
            Animate();
        }
    }

    /// <summary>완주 적립액과 복귀 지급액을 구분하고 점수 변동이 없는 공식전도 시즌으로 판별한다.</summary>
    private void ShowSettlement()
    {
        ulong reward = ServerProgress.RetryGold;
        _retryHint.text = reward > 0 ? LocalizationManager.Text("result.retry_reward", reward) :
            LocalizationManager.Text("result.retry_none");
        _settlement.gameObject.SetActive(true);
        StartCoroutine(CountGold());

        LeagueData.Change change = ServerProgress.LeagueChange;
        bool ranked = change != null && change.season > 0;
        if (ranked && ServerProgress.LeagueRules != null && ServerProgress.League != null &&
            change.season == ServerProgress.League.current.id)
        {
            if (change.placementGames == 0 || ServerProgress.League.current.placed)
            {
                SetStatus(change.placementGames > 0 ? "result.placed" : "result.ranked");
                ShowLeague(change);
                return;
            }
        }

        // 리그 패널이 없는 결과는 점수표 아래로 보상과 버튼을 함께 올린다.
        _resultContent.anchoredPosition = Vector2.down * 40f;
        _settlement.anchoredPosition = Vector2.down * (_tutorial ? 126f : 292f);
        _buttons = Vector2.down * (_tutorial ? 268f : 434f);
        ((RectTransform)_actions.transform).anchoredPosition = _buttons;
        _modeIcon.gameObject.SetActive(false);
        LeagueData league = ServerProgress.League;
        if (_tutorial && league != null)
        {
            _actions.alpha = 1f;
            _actions.interactable = true;
            _actions.gameObject.SetActive(true);
            _status.text = LocalizationManager.Text("league.tutorial", league.tutorialGames);
            _continueTutorial = league.InTutorial;
            if (_continueTutorial)
            {
                _retry.text = LocalizationManager.Text("tutorial.next");
                _retryHint.text = LocalizationManager.Text("tutorial.cost");
            }
            else
            {
                _status.text = LocalizationManager.Text("tutorial.done");
            }
            return;
        }
        if (ranked && change.placementGames > 0 && league != null)
        {
            _status.text = league.ProgressLabel();
            return;
        }
        _status.text = ranked ? LocalizationManager.Text("league.result", LeagueData.LocalRank(change.rank), change.delta) :
            LocalizationManager.Text(ServerProgress.IsRetry ? "result.rematch" : "league.unranked");
    }

    /// <summary>이번 판 증가분과 누적액을 차례로 세며 동전을 움직인다.</summary>
    private IEnumerator CountGold()
    {
        ulong reward = ServerProgress.RoundGold;
        ulong total = ServerProgress.PendingPuzzleGold;
        if (!ServerProgress.Motion || reward == 0)
        {
            ShowGold(reward, total);
            yield break;
        }

        // 표시만 보간한다. 재도전 전까지 쌓인 금액은 그대로 두고 이번 판 몫만 더한다.
        ulong? lastRound = null;
        ulong? lastTotal = null;
        float elapsed = 0f;
        const float duration = 1.95f;
        while (true)
        {
            float earned = Mathf.SmoothStep(0f, 1f, (elapsed - 0.15f) / 0.75f);
            float received = Mathf.SmoothStep(0f, 1f, (elapsed - 1.05f) / 0.7f);
            ulong round = (ulong)Math.Round(reward * (decimal)earned);
            ulong pending = total - reward + (ulong)Math.Round(reward * (decimal)received);
            if (round != lastRound || pending != lastTotal)
            {
                ShowGold(round, pending);
                lastRound = round;
                lastTotal = pending;
            }
            AnimateCoins(elapsed);
            if (elapsed >= duration)
            {
                yield break;
            }
            yield return null;
            if (!Main.Instance.IsAppInactive)
            {
                elapsed = Mathf.Min(duration, elapsed + Time.unscaledDeltaTime);
            }
        }
    }

    /// <summary>이번 판 <paramref name="round"/>와 로비 지급 예정액 <paramref name="pending"/>을 표시한다.</summary>
    private void ShowGold(ulong round, ulong pending)
    {
        if (round != _shownRoundGold)
        {
            _shownRoundGold = round;
            _roundGold.text = LocalizationManager.Text("result.gold", round);
        }
        if (pending != _shownPendingGold)
        {
            _shownPendingGold = pending;
            _pendingGold.text = LocalizationManager.Text("result.pending", pending);
        }
    }

    /// <summary>정산 시작 후 <paramref name="elapsed"/>초에 맞춰 동전을 날리고 도착한 쪽의 숫자를 강조한다.</summary>
    private void AnimateCoins(float elapsed)
    {
        float earned = Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / 1.05f));
        float received = Mathf.Sin(Mathf.PI * Mathf.Clamp01((elapsed - 1.05f) / 0.9f));
        _coin.localScale = Vector3.one * (1f + 0.24f * earned);
        _roundGold.rectTransform.localScale = Vector3.one * (1f + 0.09f * earned);
        _pendingGold.rectTransform.localScale = Vector3.one * (1f + 0.1f * received);
        _pendingGold.color = Color.Lerp(Color.white, _roundGold.color, received);
        for (int i = 0; i < _flyingCoins.Length; i++)
        {
            RectTransform coin = _flyingCoins[i];
            float t = Mathf.Clamp01((elapsed - 0.62f - i * 0.13f) / 0.54f);
            bool visible = t > 0f && t < 1f;
            if (coin.gameObject.activeSelf != visible)
            {
                coin.gameObject.SetActive(visible);
            }
            if (visible)
            {
                Vector2 path = Vector2.Lerp(_coin.anchoredPosition, _pendingGold.rectTransform.anchoredPosition, t);
                coin.anchoredPosition = path + Vector2.up * (208f * t * (1f - t));
                coin.localScale = Vector3.one * Mathf.Min(1f, 5f * Mathf.Min(t, 1f - t));
            }
        }
    }

    /// <summary>서버에서 확정한 <paramref name="change"/>로 이전 점수와 이번 승급을 표시한다.</summary>
    private void ShowLeague(LeagueData.Change change)
    {
        foreach (LocalizedCaption caption in _labels)
        {
            caption.Label.text = LocalizationManager.Text(caption.Key);
        }
        int points = ServerProgress.League.current.points;
        int previous = points - change.delta;
        _leaguePanel.SetActive(true);
        _delta.text = LocalizationManager.Text("league.delta", change.delta);
        if (change.delta < 0)
        {
            _delta.color = new Color32(255, 162, 138, 255);
        }
        _change.text = LocalizationManager.Text("league.change", previous, points);
        _earnedRank = change.rank;
        _earnedPoints = points;
        _promotionButton.SetActive(change.promoted);
        if (!change.promoted)
        {
            ShowConfirmedRank();
            return;
        }
        LeagueBadge.Progress(_fill, points, true);
        _resultBadge.SetPoints(previous);
        _resultRank.text = ServerProgress.LeagueRules.Rank(previous);
        _actions.gameObject.SetActive(false);
        _season.text = LeagueBadge.Season(change.season);
        _before.SetPoints(previous);
        _after.Show(change.rank);
        _fromRank.text = _resultRank.text;
        _toRank.text = _promoted.text = LeagueData.LocalRank(change.rank);
        _achieved.text = LocalizationManager.Text("league.lp", points);
    }

    /// <summary>승급 확인 <paramref name="command"/>로 축하 화면을 열거나 결과창 조작을 복구한다.</summary>
    [Preserve]
    public void OnClickPromotion(string command)
    {
        bool show = command == "view";
        _resultContent.gameObject.SetActive(!show);
        _promotion.SetActive(show);
        PopupMotion.Play(show ? _promotion.transform : _resultContent);
        _promotionButton.SetActive(false);
        _actions.gameObject.SetActive(!show);
        if (!show)
        {
            ShowConfirmedRank();
        }
    }

    /// <summary>강등과 승급 연출 종료 후에는 이번 판의 확정 등급과 그 단계의 진행률을 함께 표시한다.</summary>
    private void ShowConfirmedRank()
    {
        _resultBadge.Show(_earnedRank);
        _resultRank.text = LeagueData.LocalRank(_earnedRank);
        LeagueBadge.Progress(_fill, _earnedPoints, false);
    }

    /// <summary>세로 화면이 짧을 때도 타이틀과 두 버튼이 안전 영역 안에 들어오게 한다.</summary>
    private void RefreshLayout()
    {
        if (UILayout.TryUpdate(ref _viewport, ((RectTransform)_title.canvas.rootCanvas.transform).rect.size))
        {
            Rect safe = _viewport.SafeArea;
            float scale = Mathf.Min(1f, safe.width / _layout.sizeDelta.x, safe.height / _layout.sizeDelta.y);
            _layout.localScale = Vector3.one * scale;
            _layout.anchoredPosition = safe.center - _viewport.CanvasSize * 0.5f;
        }
    }

    /// <summary>매칭 때와 같은 방향으로 프로필을 움직이고 각 항목을 강조한 뒤 실제 판정을 한 번만 공개한다.</summary>
    private void Animate()
    {
        _overlay.alpha = Mathf.SmoothStep(0f, 1f, _time / 0.24f);
        float offset = Mathf.SmoothStep(180f, 0f, _time / 0.44f);
        _player.Root.anchoredPosition = _left + Vector2.left * offset;
        _opponent.Root.anchoredPosition = _right + Vector2.right * offset;
        _versus.localScale = Vector3.one * Pop((_time - 0.11f) / 0.32f);
        _puzzle.Animate(Mathf.SmoothStep(0f, 1f, (_time - 0.03f) / 0.32f), _time < 0.23f);
        float scouts = Mathf.SmoothStep(0f, 1f, (_time - 0.23f) / 0.36f);
        if (_scouts.Animate(scouts, _time >= 0.23f && _time < 0.46f))
        {
            _scouts.Left.text = LocalizationManager.Text("result.count", _scouts.Left.text);
            _scouts.Right.text = LocalizationManager.Text("result.count", _scouts.Right.text);
            _leftPenalty.text = Penalty(_mine.Penalty, scouts);
            _rightPenalty.text = Penalty(_theirs.Penalty, scouts);
        }
        _final.Animate(Mathf.SmoothStep(0f, 1f, (_time - 0.52f) / (RevealTime - 0.52f)), _time >= 0.46f);
        if (_time < RevealTime)
        {
            return;
        }
        if (!_revealed)
        {
            Reveal();
        }
        float elapsed = _time - RevealTime;
        _title.rectTransform.localScale = Vector3.one * (0.18f + 0.82f * Pop(elapsed / 0.36f));
        _check.localScale = Vector3.one * Pop(elapsed / 0.21f);
        _actions.alpha = Mathf.SmoothStep(0f, 1f, (elapsed - 0.08f) / 0.22f);
        _actions.interactable = _actions.alpha >= 1f;
        ((RectTransform)_actions.transform).anchoredPosition = _buttons + Vector2.down * (47f * (1f - Pop((elapsed - 0.08f) / 0.31f)));
        AnimateSparks(elapsed);
    }

    /// <summary>승패 색과 승자 체크를 정하고 완전 동점에는 체크를 숨긴다.</summary>
    private void Reveal()
    {
        _revealed = true;
        SetStatus("result.mode");
        _title.text = LocalizationManager.Text("game.draw");
        if (_outcome != 0)
        {
            bool won = _outcome > 0;
            _title.text = LocalizationManager.Text(won ? "game.win" : "game.lose");
            Color accent = won ? _victory : _defeat;
            Color highlight = Color.Lerp(accent, Color.white, 0.8f);
            _title.fontSizeMax = _verdictSize;
            _title.color = Color.white;
            _title.enableVertexGradient = true;
            _title.colorGradient = new VertexGradient(highlight, highlight, accent, accent);
            TMP_Text winningScore = won ? _final.Left : _final.Right;
            winningScore.color = _winner;
            _check.anchoredPosition += won ? _left : _right;
            _check.gameObject.SetActive(true);
            if (won && ServerProgress.Motion)
            {
                _victoryBurst.Play();
            }
        }
        _actions.gameObject.SetActive(true);
    }

    /// <summary>결과 제목 주변으로 <paramref name="elapsed"/>초에 해당하는 반짝임을 펼친다.</summary>
    private void AnimateSparks(float elapsed)
    {
        for (int i = 0; i < _sparks.Length; i++)
        {
            Image spark = _sparks[i];
            float t = Mathf.Clamp01((elapsed - i % 3 * 0.043f) / 0.77f);
            float angle = 2f * Mathf.PI * i / _sparks.Length;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.48f);
            spark.rectTransform.anchoredPosition = direction * Mathf.SmoothStep(155f, 302f, t) + Vector2.down * (18f * t * t);
            spark.rectTransform.localScale = Vector3.one * Mathf.Max(0f, Mathf.Sin(Mathf.PI * t));
            spark.color = _title.enableVertexGradient ? _title.colorGradient.bottomLeft : _title.color;
            spark.enabled = t < 1f;
        }
    }

    /// <summary>진행률 <paramref name="t"/>가 끝나기 직전 살짝 커졌다가 원래 크기로 돌아온다.</summary>
    private static float Pop(float t)
    {
        float x = Mathf.Clamp01(t) - 1f;
        return 1f + x * x * (2.7f * x + 1.7f);
    }

    /// <summary><paramref name="value"/>를 <paramref name="progress"/>만큼 표시하고 마지막 프레임에는 정확한 정수를 쓴다.</summary>
    private static string Number(int value, float progress)
    {
        int current = progress >= 1f ? value : (int)Math.Round(value * (double)progress);
        return current.ToString("N0", CultureInfo.InvariantCulture);
    }

    /// <summary><paramref name="value"/>의 <paramref name="progress"/> 시점 감점이 0이면 음수 기호를 생략한다.</summary>
    private static string Penalty(int value, float progress)
    {
        string amount = Number(value, progress);
        return amount == "0" ? amount : LocalizationManager.Text("common.loss", amount);
    }

    /// <summary>표시 중인 버튼의 의미에 따라 다음 연습이나 재도전을 요청한다.</summary>
    [Preserve]
    public void OnClickRetry()
    {
        if (_actions.gameObject.activeInHierarchy && _actions.interactable)
        {
            _retryRequested(_continueTutorial);
        }
    }

    /// <summary>정산을 마치고 로비로 이동한다.</summary>
    [Preserve]
    public void OnClickLobby()
    {
        if (_actions.gameObject.activeInHierarchy && _actions.interactable)
        {
            _lobbyRequested();
        }
    }
}
