using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비에서 현재 시즌과 마감 기록을 탐색하고 서버가 확정한 보상을 수령한다.</summary>
internal sealed class LeaguePage : MonoBehaviour
{
    [SerializeField] private TMP_Text _timer;
    [SerializeField] private TMP_Text _season;
    [SerializeField] private TMP_Text _rank;
    [SerializeField] private TMP_Text _details;
    [SerializeField] private TMP_Text _reward;
    [SerializeField] private TMP_Text _primaryLabel;
    [SerializeField] private TMP_Text _historyLabel;
    [SerializeField] private TMP_Text _tableLabel;
    [SerializeField] private Button _history;
    [SerializeField] private Button _primary;
    [SerializeField] private Button _older;
    [SerializeField] private Button _newer;
    [SerializeField] private Image[] _surfaces;
    private LeagueData _shown;
    private int _selected;
    private long _second = -1;
    private bool _table;
    private bool _confirm;
    private bool _canClaim;
    internal Action Join { private get; set; }

    /// <summary>프리팹에서 지정한 색상에 공통 패널과 버튼의 둥근 표면을 적용한다.</summary>
    private void Awake()
    {
        foreach (Image image in _surfaces)
        {
            LagoonUI.Surface(image, image.color);
        }
    }

    /// <summary>다시 열면 새 시즌 성적과 미수령 건수부터 표시한다.</summary>
    private void OnEnable()
    {
        _selected = 0;
        _table = false;
        _confirm = false;
        _second = -1;
        Refresh();
    }

    /// <summary>서버 시각과 응답이 바뀔 때만 표시를 갱신하고 요청 중 중복 수령을 막는다.</summary>
    private void Update()
    {
        if (_shown != ServerProgress.League)
        {
            Refresh();
        }
        _primary.interactable = _canClaim && ServerProgress.CanAct;
        long now = ServerProgress.Now;
        if (_second == now)
        {
            return;
        }
        _second = now;
        long left = Math.Max(0L, ServerProgress.LeagueEndsAtUtc - now);
        _timer.text = left == 0 ? LocalizationManager.Text("lobby.league_pending") :
            LocalizationManager.Text("lobby.league_days", left / 86400, left / 3600 % 24, left / 60 % 60, left % 60);
    }

    /// <summary>프리팹에서 받은 <paramref name="command"/>에 따라 시즌 선택, 보상표 전환 또는 수령 확인을 처리한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void Navigate(string command)
    {
        if (_shown == null || _shown != ServerProgress.League || ServerProgress.LeagueRules == null)
        {
            return;
        }
        int index = SelectedIndex();
        LeagueData.Settlement[] history = _shown.history;
        switch (command)
        {
            case "action":
                if (!_canClaim || !ServerProgress.CanAct)
                {
                    return;
                }
                if (_selected == 0)
                {
                    if (Join != null)
                    {
                        Join();
                    }
                    return;
                }
                if (index < 0 || BlockedCurrency(history[index].reward) != null)
                {
                    Refresh();
                    return;
                }
                if (!_confirm)
                {
                    _confirm = true;
                    Refresh();
                    return;
                }
                ServerProgress.Send("leagueClaim", _selected);
                break;
            case "history":
                if (_selected == 0 && history.Length > 0)
                {
                    int unpaid = Array.FindIndex(history, item => !item.claimed);
                    _selected = history[Math.Max(0, unpaid)].season.id;
                }
                else
                {
                    _selected = 0;
                }
                break;
            case "older":
                if (index >= 0 && index + 1 < history.Length)
                {
                    _selected = history[index + 1].season.id;
                }
                break;
            case "newer":
                _selected = index > 0 ? history[index - 1].season.id : 0;
                break;
            case "table":
                _table = !_table;
                break;
        }
        _confirm = false;
        if (command != "table")
        {
            _table = false;
        }
        Refresh();
    }

    /// <summary>새 정산이 앞에 추가되어도 선택했던 시즌 번호로 찾는다.</summary>
    private int SelectedIndex() => Array.FindIndex(_shown.history, item => item.season.id == _selected);

    /// <summary>현재 또는 선택한 시즌 성적과 실제 수령 상태를 표시한다.</summary>
    private void Refresh()
    {
        _shown = ServerProgress.League;
        LeagueData.Rules rules = ServerProgress.LeagueRules;
        _canClaim = false;
        _primary.interactable = false;
        _older.gameObject.SetActive(false);
        _newer.gameObject.SetActive(false);
        if (_shown == null || rules == null || rules.step <= 0 || rules.tiers.Length == 0)
        {
            _history.interactable = false;
            _historyLabel.text = LocalizationManager.Text("league.no_history");
            _tableLabel.text = LocalizationManager.Text("league.table");
            _season.text = LocalizationManager.Text("lobby.league_pending");
            _rank.text = _details.text = _reward.text = _primaryLabel.text = string.Empty;
            return;
        }
        int index = SelectedIndex();
        LeagueData.Settlement[] history = _shown.history;
        LeagueData.Settlement closed = index < 0 ? null : history[index];
        LeagueData.Season season = closed == null ? _shown.current : closed.season;
        int pending = _shown.PendingCount;
        _history.interactable = history.Length > 0;
        _historyLabel.text = closed != null ? LocalizationManager.Text("league.current") :
            LocalizationManager.Text("league.history", pending);
        if (history.Length == 0)
        {
            _historyLabel.text = LocalizationManager.Text("league.no_history");
        }
        _tableLabel.text = LocalizationManager.Text(_table ? "league.back" : "league.table");
        _season.text = LocalizationManager.Text(closed == null ? "league.current_season" : "league.final",
            season.id / 10, season.id % 10);
        _older.gameObject.SetActive(!_table && index >= 0 && index + 1 < history.Length);
        _newer.gameObject.SetActive(!_table && index > 0);
        _primary.gameObject.SetActive(!_table);
        if (_table)
        {
            _rank.text = LocalizationManager.Text("league.table");
            _details.text = RewardTable(rules);
            _reward.text = LocalizationManager.Text("league.eligibility", rules.win, rules.loss);
            return;
        }
        bool first = season.games == 0 && history.Length == 0;
        string rank = closed == null ? rules.Rank(season.points) : LeagueData.LocalRank(closed.rank);
        if (first)
        {
            UserDataManager user = UserDataManager.Instance;
            rank = LeagueData.LocalRank(user == null || user.Profile == null ? null : user.Profile.LeagueRank);
        }
        _rank.text = LocalizationManager.Text("league.score", rank, season.points);
        string peak = closed == null ? rules.Rank(season.peak) : LeagueData.LocalRank(closed.peakRank);
        if (season.games == 0)
        {
            peak = "—";
        }
        int losses = season.games - season.wins - season.draws;
        float rate = season.games > 0 ? 100f * season.wins / season.games : 0f;
        string stats = LocalizationManager.Text("league.stats", season.games, season.wins, season.draws,
            losses, rate, season.best, peak);
        int level = rules.Level(season.points);
        if (closed == null)
        {
            int next = rules.start + (level + 1) * rules.step;
            string progress = level + 1 == rules.tiers.Length * 3 ? LocalizationManager.Text("league.top") :
                LocalizationManager.Text("league.next", rules.Rank(next), next - season.points);
            string guide = LocalizationManager.Text("league.eligibility", rules.win, rules.loss);
            if (history.Length > 0)
            {
                int last = history[0].season.id;
                guide = LocalizationManager.Text("league.placement", last / 10, last % 10,
                    LeagueData.LocalRank(history[0].rank), rules.Rank(season.initial));
            }
            _details.text = progress + "\n\n" + stats + "\n\n" + guide;
            _primaryLabel.text = LocalizationManager.Text("league.join");
        }
        else
        {
            _details.text = stats + "\n\n" + LocalizationManager.Text("league.record", index + 1, history.Length);
            string action = _confirm ? "league.confirm" : "league.claim";
            _primaryLabel.text = LocalizationManager.Text(closed.claimed ? "league.paid" : action);
        }
        LeagueData.Tier tier = closed == null ? rules.tiers[level / 3] : closed.reward;
        _reward.text = LocalizationManager.Text(closed == null ? "league.preview" : "league.reward",
            tier.gold, tier.dia, tier.sand);
        _canClaim = closed == null || !closed.claimed;
        if (closed == null && season.games == 0)
        {
            _reward.text = LocalizationManager.Text("league.qualify");
        }
        else if (closed != null && !closed.claimed)
        {
            string blocked = BlockedCurrency(tier);
            if (blocked != null)
            {
                _confirm = false;
                _canClaim = false;
                _primaryLabel.text = LocalizationManager.Text("board.card_point_cap");
                _details.text += "\n" + LocalizationManager.Text("league.capacity", blocked);
            }
        }
        _primary.interactable = _canClaim && ServerProgress.CanAct;
    }

    /// <summary>서버의 적립 단위로 <paramref name="reward"/>를 전액 받을 수 없는 첫 재화를 찾는다.</summary>
    private static string BlockedCurrency(LeagueData.Tier reward)
    {
        UserDataManager user = UserDataManager.Instance;
        if (user == null || user.Profile == null || ServerProgress.Board == null)
        {
            return null;
        }
        if (user.Profile.TotalGold + reward.gold > int.MaxValue)
        {
            return LocalizationManager.Text("common.gold");
        }
        if (user.Profile.FreeDia > int.MaxValue - reward.dia)
        {
            return LocalizationManager.Text("currency.free_dia");
        }
        if (ServerProgress.Board.AllCardPoint > int.MaxValue - reward.sand)
        {
            return LocalizationManager.Text("currency.all_card_point");
        }
        return null;
    }

    /// <summary>이번 시즌의 <paramref name="rules"/>에서 등급별 보상을 높은 순서로 정리한다.</summary>
    private static string RewardTable(LeagueData.Rules rules)
    {
        StringBuilder rows = new StringBuilder(LocalizationManager.Text("league.columns"));
        for (int i = rules.tiers.Length - 1; i >= 0; i--)
        {
            LeagueData.Tier tier = rules.tiers[i];
            rows.Append('\n').Append(LocalizationManager.Text("league.row", LeagueData.LocalRank(tier.name),
                tier.gold, tier.dia, tier.sand));
        }
        return rows.ToString();
    }
}
