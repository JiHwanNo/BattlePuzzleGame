using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비 메인 버튼과 스테이지 안내를 전장의 상태에 연결한다.</summary>
internal sealed class LobbyMainControls : MonoBehaviour
{
    [SerializeField] internal GameObject Join;
    [SerializeField] internal TMP_Text Title;
    [SerializeField] internal TMP_Text LeagueTime;
    [SerializeField] internal Button Placement;
    [SerializeField] internal TMP_Text PlacementLabel;
    [SerializeField] internal RawImage Shield;
    [SerializeField] internal RectTransform Header;
    [SerializeField] internal TMP_Text Summary;
    [SerializeField] internal TMP_Text WaveLabel;
    [SerializeField] internal TMP_Text WaveTime;
    [SerializeField] internal Button StageButton;
    [SerializeField] internal TMP_Text StageAction;
    [SerializeField] internal Image[] Surfaces;

    private LobbyDefenseView _field;
    private long _shownLeagueSeconds = -1;

    /// <summary>로비 전장과 보상 안내가 <paramref name="canvas"/>에 함께 들어가는 축소율을 반환한다.</summary>
    internal static float FieldScale(Vector2 canvas) => Mathf.Min(1f, Mathf.Min(canvas.x / 780f, canvas.y / 1400f));

    /// <summary>초기화 동안 조작부를 숨기고 오류와 진행 안내는 유지한다.</summary>
    internal void Hide()
    {
        Join.SetActive(false);
        Placement.gameObject.SetActive(false);
        Header.gameObject.SetActive(false);
    }

    /// <summary>배치 버튼으로 전장 카드 선택을 시작한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void BeginPlacement() => _field.BeginPlacement();

    /// <summary>스테이지 진행 버튼으로 다음 시도를 시작한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void StartStage() => _field.StartStage();

    /// <summary>스테이지 표시를 <paramref name="world"/>에 옮기고 현재 전장 <paramref name="field"/>을 연결한다.</summary>
    internal void Bind(Transform world, LobbyDefenseView field)
    {
        _field = field;
        Header.SetParent(world, false);
        Header.gameObject.SetActive(true);
        foreach (Image panel in Surfaces)
        {
            LagoonUI.PrepareSurface(panel);
        }
        Title.text = LocalizationManager.Text("lobby.join");
        Title.outlineColor = Title.color;
        Title.outlineWidth = .20f;
        PlacementLabel.text = LocalizationManager.Text("lobby.placement");
        Shield.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyPlaceIcon");
        RefreshLeagueTime();
    }

    /// <summary>서버 기준 잔여 초가 바뀔 때만 갱신한다. 일정 공백 중에도 기존 대전은 이용할 수 있다.</summary>
    internal void RefreshLeagueTime()
    {
        long seconds = System.Math.Max(0L, ServerProgress.LeagueEndsAtUtc - ServerProgress.Now);
        if (_shownLeagueSeconds == seconds)
        {
            return;
        }
        _shownLeagueSeconds = seconds;
        LeagueData league = ServerProgress.League;
        if (league != null && !league.current.placed)
        {
            LeagueTime.text = league.ProgressLabel();
            return;
        }
        if (seconds == 0)
        {
            LeagueTime.text = LocalizationManager.Text("lobby.league_pending");
            return;
        }
        long days = seconds / 86400;
        long hours = seconds / 3600 % 24;
        long minutes = seconds / 60 % 60;
        LeagueTime.text = days > 0
            ? LocalizationManager.Text("lobby.league_days", days, hours, minutes, seconds % 60)
            : LocalizationManager.Text("lobby.league_hours", hours, minutes, seconds % 60);
    }

    /// <summary><paramref name="board"/>의 웨이브와 남은 시간 또는 종료 사유·최초 보상을 표시하고 결과에 맞는 진행 버튼을 연다.</summary>
    internal void RefreshStageControls(LobbyDefenseBoard board)
    {
        string timer = LocalizationManager.Text("defense.waiting");
        if (board.Cleared)
        {
            timer = LocalizationManager.Text("defense.cleared");
            if (board.Save.AwardedGold > 0)
            {
                timer = LocalizationManager.Text("common.pair_double", timer, LocalizationManager.Text("defense.first_reward", board.Save.AwardedGold));
            }
            if (board.Save.AwardedPotions > 0)
            {
                timer = LocalizationManager.Text("common.pair_double", timer,
                    LocalizationManager.Text("heal.reward", board.Save.AwardedPotions, LobbyUnit.Growth.ClearPotionPower(board.Stage)));
            }
        }
        else if (board.Finished)
        {
            timer = board.Save.Result == LobbyDefenseBoard.StageResult.Breached ? LocalizationManager.Text("defense.breached") : LocalizationManager.Text("defense.timeout");
        }
        else if (board.Started)
        {
            string spawn = board.SpawnsFinished ? LocalizationManager.Text("defense.hold") : LocalizationManager.Text("defense.next_spawn", board.NextSpawn);
            int seconds = board.RemainingTime;
            timer = LocalizationManager.Text("defense.timer", seconds / 60, seconds % 60, spawn);
        }
        StageButton.gameObject.SetActive(board.Finished);
        StageAction.text = board.Cleared ? LocalizationManager.Text("defense.next_stage") : LocalizationManager.Text("defense.retry");
        Summary.text = LocalizationManager.Text("defense.stage", board.Stage);
        WaveLabel.transform.parent.gameObject.SetActive(board.Started);
        if (board.Started)
        {
            WaveLabel.text = board.Finished
                ? LocalizationManager.Text("defense.idle_wave", board.IdleWaves)
                : LocalizationManager.Text("defense.wave", board.Wave, board.WaveCount);
        }
        WaveTime.text = timer;
    }
}
