using Puzzle.Core;
using TMPro;
using UnityEngine;

/// <summary>로비의 첫 기록 튜토리얼과 리플레이 상대 대전 진입을 담당한다.</summary>
public class LobbyMain : MonoBehaviour
{
    [SerializeField] private TMP_Text _statusText;
    [SerializeField] private LobbyDefenseBoard.StagePlan[] _defenseStages = LobbyDefenseBoard.DefaultStages();
    private static bool _checkedLegacyReplays;
    private bool _ready;
    /// <summary>로비 조작 화면 또는 시작 오류 안내가 표시될 준비를 마쳤는지 반환한다.</summary>
    internal bool CanDismissLoadingScreen { get; private set; }

    /// <summary>새 플레이 세션의 첫 로비에서 이전 파일을 한 번 확인하도록 초기화한다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetReplayMigration() => _checkedLegacyReplays = false;

    /// <summary>로비 전장과 탭을 구성할 때 사용하는 공통 원화를 한 번에 요청한다.</summary>
    internal static AssetManager.PreloadBatch PreloadArt()
    {
        AssetManager.PreloadBatch art = new AssetManager.PreloadBatch();
        art.Add<Texture2D>("LobbyTerrain", "LobbyArcher8Way", "LobbyCardIcons", "LobbyWillowMeadow",
            "LobbyRaiders", "LobbyPlaceIcon", "LobbyNavigation", "LobbyInventoryCard", "LobbyResourceBar",
            "LobbyCardDetailIcons");
        art.Add<Sprite>("LobbyCardBack");
        return art;
    }

    /// <summary>로비 탭이 열리면 방치형 전장을 표시하고 방어전을 시작하거나 이어간다.</summary>
    private System.Collections.IEnumerator Start()
    {
        // 로비를 직접 실행하면 공유 씬이 임시 카메라를 교체한 뒤 전장을 연결한다.
        Transform playButton = _statusText.transform.parent.Find("PlayButton");
        playButton.gameObject.SetActive(false);
        while (Main.Instance == null || CameraController.MainCamera == null)
        {
            yield return null;
        }
        yield return Main.Instance.VerifyDirectEntry(SceneEnum.LobbyScene);
        Vector2 lobbyPosition = _statusText.rectTransform.anchoredPosition;
        _statusText.rectTransform.anchoredPosition = Vector2.zero;
        yield return Main.Instance.EnsureLobbyData(_statusText);
        if (!Main.Instance.IsMovingScene)
        {
            yield return Main.Instance.EnsureLobbyArt(_statusText);
        }
        if (!_checkedLegacyReplays)
        {
            _statusText.text = "이전 대전 기록을 정리하는 중…";
            yield return ReplayStorage.MigrateLegacyRecords();
            _checkedLegacyReplays = true;
        }
        _statusText.text = string.Empty;
        _statusText.rectTransform.anchoredPosition = lobbyPosition;
        try
        {
            LobbyDefenseView field = LobbyDefenseView.Create(_statusText, CameraController.MainCamera, _defenseStages);
            if (field != null)
            {
                LobbyNavigation.Create(_statusText, field);
                _ready = true;
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            _statusText.text = LocalizationManager.Text("lobby.field_failed");
        }
        if (!_ready)
        {
            _statusText.rectTransform.anchoredPosition = Vector2.zero;
        }
        CanDismissLoadingScreen = true;
    }

    /// <summary>호환 기록을 찾아 튜토리얼 또는 상대 대전을 준비하고 게임 씬으로 이동한다.</summary>
    public void OnClickPlay()
    {
        if (!_ready || Main.Instance == null || Main.Instance.IsMovingScene || Main.Instance.IsAppInactive)
        {
            return;
        }
        long now = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int entryLives = SpendingCosts.Current.PuzzleEntryLives;
        if (PlayerLives.GetRemaining(now, out int seconds) < entryLives)
        {
            _statusText.text = LocalizationManager.Text("lobby.need_lives", entryLives, seconds / 60, seconds % 60);
            return;
        }
        if (!PrepareBattle(null))
        {
            _statusText.text = LocalizationManager.Text("common.prepare_failed");
            return;
        }
        if (StageInjection.Instance.TryRequestPaidEntry())
        {
            Main.Instance.MoveScene(SceneEnum.LobbyScene, SceneEnum.GameScene);
        }
    }

    /// <summary><paramref name="ruleAddress"/> 규칙 또는 null이면 모든 규칙의 최신 호환 기록을 찾고, 없으면 첫 기록을 준비한다.</summary>
    internal static bool PrepareBattle(string ruleAddress)
    {
        BattleDefenseSnapshot playerDefense = LobbyDefenseView.CaptureBattleDefense();
        if (playerDefense == null || !playerDefense.IsValid())
        {
            Debug.LogError("[LobbyMain] 현재 방어선 배치를 준비하지 못했습니다.");
            return false;
        }
        bool readable = ReplayStorage.TryLoadLatest(out ReplayData[] records);
        if (!readable && ruleAddress == null)
        {
            return false;
        }
        foreach (ReplayData candidate in records)
        {
            if (candidate == null || (ruleAddress != null && candidate.ruleAddress != ruleAddress) ||
                candidate.mode != GameMode.Battle || candidate.timeLimit != GameSpec.BattleDurationSeconds)
            {
                continue;
            }
            if (!TryRestoreBattleSpec(candidate, out GameSpec spec) ||
                !candidate.HasCompatibleBattleRules(spec.pivotSettings, spec.rule.puzzleType))
            {
                continue;
            }
            BattleDefenseSnapshot opponentDefense = candidate.playerDefense;
            // Unity는 구형 기록의 비어 있는 직렬화 객체를 버전 0으로 복원할 수 있다.
            if (opponentDefense != null && opponentDefense.Version == 0)
            {
                opponentDefense = null;
            }
            if (opponentDefense != null && !opponentDefense.IsValid())
            {
                continue;
            }
            spec.PlayerDefense = playerDefense;
            spec.OpponentDefense = opponentDefense;
            spec.rule.timeLimit = GameSpec.BattleDurationSeconds;
            StageInjection.Instance.SetPreparedBattle(candidate, spec);
            return true;
        }
        if (ruleAddress == null)
        {
            ruleAddress = "TapMatchRule";
        }
        if (!StageInjection.Instance.MakeGameSpec(ruleAddress, "Stage", GameMode.Battle))
        {
            Debug.LogError("[LobbyMain] 첫 대전용 데이터를 준비하지 못했습니다.");
            return false;
        }
        GameSpec first = StageInjection.Instance.GetGameSpec();
        first.PlayerDefense = playerDefense;
        first.rule.timeLimit = GameSpec.BattleDurationSeconds;
        return true;
    }

    /// <summary><paramref name="record"/>의 규칙 해시를 확인하고 당시 맵을 복원한 대전 사양을 <paramref name="spec"/>에 반환한다.</summary>
    internal static bool TryRestoreBattleSpec(ReplayData record, out GameSpec spec)
    {
        if (!StageInjection.TryBuildRuleSpec(record.ruleAddress, GameMode.Battle, out spec))
        {
            return false;
        }
        if (!string.IsNullOrEmpty(record.ruleFingerprint) && record.ruleFingerprint != spec.RuleFingerprint)
        {
            return false;
        }
        return StageInjection.TryResolveStage(record.stageAddress, record.stageJson, out spec.stageData);
    }
}
