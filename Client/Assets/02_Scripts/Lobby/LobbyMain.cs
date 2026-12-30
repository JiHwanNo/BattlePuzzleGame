using Puzzle.Core;
using TMPro;
using UnityEngine;

/// <summary>로비의 리플레이 상대 대전 진입을 담당한다.</summary>
public class LobbyMain : MonoBehaviour
{
    [SerializeField] private TMP_Text _statusText;
    [SerializeField] private LobbyMainControls _controls;
    [SerializeField] private LobbyNavigation _navigation;
    [SerializeField] private LobbyDefenseView _field;
    private bool _ready;
    private PopupBattle.MatchResponse _match;
    private bool _matchFailed;
    private bool _fetchingMatch;
    /// <summary>로비 조작 화면 또는 시작 오류 안내가 표시될 준비를 마쳤는지 반환한다.</summary>
    internal bool CanDismissLoadingScreen { get; private set; }

    /// <summary>로비 전장과 탭을 구성할 때 사용하는 공통 원화를 한 번에 요청한다.</summary>
    internal static AssetManager.PreloadBatch PreloadArt()
    {
        AssetManager.PreloadBatch art = new AssetManager.PreloadBatch();
        LobbyDefenseView.PreloadField(art);
        art.Add<Texture2D>("LobbyPlaceIcon", "LobbyNavigation", "LobbyInventoryCard", "LobbyResourceBar",
            "LobbyCardDetailIcons", "LobbyCardPoints", "InventoryClock", "InventorySort");
        if (ServerProgress.Pack != null)
        {
            art.Add<Texture2D>("ForestPackBack", "ForestPackGrove");
        }
        art.Add<Sprite>("LobbyCardBack");
        return art;
    }

    /// <summary>로비 탭이 열리면 방치형 전장을 표시하고 방어전을 시작하거나 이어간다.</summary>
    private System.Collections.IEnumerator Start()
    {
        // 로비를 직접 실행하면 공유 씬이 임시 카메라를 교체한 뒤 전장을 연결한다.
        _navigation.gameObject.SetActive(false);
        _controls.Hide();
        while (Main.Instance == null || CameraController.MainCamera == null)
        {
            yield return null;
        }
        yield return Main.Instance.VerifyDirectEntry(SceneEnum.LobbyScene);
        Vector2 lobbyPosition = _statusText.rectTransform.anchoredPosition;
        _statusText.rectTransform.anchoredPosition = Vector2.zero;
        yield return Main.Instance.EnsureLobbyData(_statusText);
        StartCoroutine(PrepareMatchOnce());
        if (!Main.Instance.IsMovingScene)
        {
            yield return Main.Instance.EnsureLobbyArt(_statusText);
        }
        _statusText.text = string.Empty;
        _statusText.rectTransform.anchoredPosition = lobbyPosition;
        try
        {
            if (_field.Initialize(_statusText, CameraController.MainCamera, _controls))
            {
                _navigation.Bind(_field, OnClickPlay);
                _ready = true;
                ShowMatchState();
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            _statusText.text = LocalizationManager.Text("lobby.field_failed");
        }
        if (!_ready)
        {
            _controls.Hide();
            _statusText.rectTransform.anchoredPosition = Vector2.zero;
        }
        CanDismissLoadingScreen = true;
        if (Main.Instance.ContinueTutorial)
        {
            while (_ready && !ServerProgress.Failed && !_matchFailed &&
                (Main.Instance.IsMovingScene || Main.Instance.IsAppInactive || _match == null))
            {
                yield return null;
            }
            if (ServerProgress.League != null && ServerProgress.League.InTutorial)
            {
                OnClickPlay();
            }
        }
    }

    /// <summary>로비 진입과 캐시가 없는 참여 요청에서만 다음 한 판을 준비한다. 실패한 조회는 다음 참여로 재시도한다.</summary>
    private System.Collections.IEnumerator PrepareMatchOnce()
    {
        _fetchingMatch = true;
        _matchFailed = false;
        _match = null;
        ShowMatchState();
        UserProfile profile = UserDataManager.Instance.Profile;
        AssetManager.PreloadBatch rules = new AssetManager.PreloadBatch();
        rules.Add<TextAsset>("ThreeMatchRule", "LinkMatchRule", "TapMatchRule", "Stage");
        PopupBattle.MatchResponse response = null;
        yield return NetworkManager.Instance.Get<PopupBattle.MatchResponse>("user/replays?match=1&preview=1",
            data => response = data, error => response = null, destroyCancellationToken);
        if (rules.keepWaiting)
        {
            yield return rules;
        }
        if (!rules.Failed && response?.league?.current != null && !string.IsNullOrEmpty(response.offerId) &&
            profile != null && PrepareMatch(response))
        {
            response.Uid = profile.Uid;
            response.records = null;
            if (response.CanStartPresentation)
            {
                _match = response;
            }
        }
        _matchFailed = _match == null;
        _fetchingMatch = false;
        ShowMatchState();
        if (_navigation.JoinPending && !_matchFailed)
        {
            while (ServerProgress.Busy && !ServerProgress.Failed)
            {
                yield return null;
            }
            if (_navigation.JoinPending && _match.CanStartPresentation && !Main.Instance.IsAppInactive)
            {
                OnClickPlay();
            }
        }
        _navigation.JoinPending = false;
    }

    /// <summary>서버의 <paramref name="response"/>에서 개인 기록 측정은 규칙만, 대전은 상대 리플레이까지 준비한다.</summary>
    private static bool PrepareMatch(PopupBattle.MatchResponse response)
    {
        if (!response.league.InTutorial)
        {
            return ReplayStorage.TryLoadLatest(response.records, out ReplayData[] records) &&
                PrepareBattle(records, out response.Replay, out response.Battle);
        }
        PuzzleType mode = response.league.tutorialMode;
        string rule = StageInjection.TutorialRule(mode);
        if (rule == null || response.records == null || response.records.Length != 0 ||
            !string.IsNullOrEmpty(response.opponent?.nickname) ||
            !StageInjection.TryBuildRuleSpec(rule, "Stage", GameMode.Battle, null, out response.Battle) ||
            response.Battle.rule.puzzleType != mode)
        {
            return false;
        }
        response.Battle.rule.timeLimit = GameSpec.BattleDurationSeconds;
        return true;
    }

    /// <summary>판이 준비되기 전에는 두 참여 경로에 동일한 준비 상태를 표시한다.</summary>
    private void ShowMatchState()
    {
        if (!_ready)
        {
            return;
        }
        _navigation.SetMatchReady(!_fetchingMatch);
        _controls.Title.text = LocalizationManager.Text(_match != null ? "lobby.join" :
            _matchFailed ? "match.retrying" : "match.prepare");
    }

    /// <summary>상대 조회 도중 앱이 비활성화되면 복귀 후 늦은 응답으로 입장하지 않는다.</summary>
    private void OnApplicationPause(bool paused)
    {
        if (paused && _ready)
        {
            _navigation.JoinPending = false;
        }
    }

    /// <summary>방어 저장 중 누른 참여를 한 번만 처리한다. 탭 이동·비활성화로 취소되면 입장하지 않는다.</summary>
    private System.Collections.IEnumerator JoinAfterSave()
    {
        while (_navigation.JoinPending && ServerProgress.SavingDefense)
        {
            yield return null;
        }
        if (_navigation.JoinPending)
        {
            _navigation.JoinPending = false;
            OnClickPlay();
        }
    }

    /// <summary>입장 비용을 확인하고 대전 준비 팝업을 한 번만 연다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickPlay()
    {
        if (!_ready || !_navigation.CanOpenMatch || Main.Instance == null || Main.Instance.IsMovingScene || Main.Instance.IsSimulationPaused)
        {
            return;
        }
        if (ServerProgress.SavingDefense)
        {
            if (!_navigation.JoinPending)
            {
                _navigation.JoinPending = true;
                if (!_fetchingMatch)
                {
                    StartCoroutine(JoinAfterSave());
                }
            }
            return;
        }
        int entryLives = SpendingCosts.Current.EntryLives(ServerProgress.League?.InTutorial == true);
        if (PlayerLives.GetRemaining(out int seconds) < entryLives)
        {
            _statusText.text = LocalizationManager.Text("lobby.need_lives", entryLives, seconds / 60, seconds % 60);
            return;
        }
        if (ServerProgress.Failed || DomainManager.Instance.IsOpen(nameof(PopupBattle)))
        {
            return;
        }
        if (_match?.CanStartPresentation != true)
        {
            _navigation.JoinPending = true;
            if (!_fetchingMatch)
            {
                StartCoroutine(PrepareMatchOnce());
            }
            return;
        }
        PopupBattle.MatchResponse prepared = _match;
        DomainManager.Instance.OpenPopup(nameof(PopupBattle), popup =>
        {
            popup.GetComponent<PopupBattle>().Match = prepared;
            // 취소 시에는 같은 제안을 재사용하고 입장 성공 후 로비가 다시 열릴 때 교체한다.
        }, singleInstance: true);
    }

    /// <summary><paramref name="records"/>에서 최신 호환 <paramref name="opponent"/>와 대전 <paramref name="battle"/>을 찾는다.
    /// 응답이 비었거나 상대를 복원할 수 없으면 입장 전에 실패한다.</summary>
    internal static bool PrepareBattle(ReplayData[] records, out ReplayData opponent, out GameSpec battle)
    {
        opponent = null;
        battle = null;
        foreach (ReplayData candidate in records)
        {
            if (candidate == null || candidate.mode != GameMode.Battle || candidate.timeLimit != GameSpec.BattleDurationSeconds)
            {
                continue;
            }
            if (!TryRestoreBattleSpec(candidate, out GameSpec spec) ||
                candidate.RecordedPuzzleType != spec.rule.puzzleType ||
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
            spec.OpponentDefense = opponentDefense;
            spec.rule.timeLimit = GameSpec.BattleDurationSeconds;
            opponent = candidate;
            battle = spec;
            return true;
        }
        return false;
    }

    /// <summary>팝업 표시 중 바뀐 배치와 카드 체력까지 반영해 입장 직전의 방어선을 <paramref name="battle"/>에 저장한다.</summary>
    internal static bool TryAttachPlayerDefense(GameSpec battle)
    {
        BattleDefenseSnapshot playerDefense = LobbyDefenseView.CaptureBattleDefense();
        if (playerDefense == null || !playerDefense.IsValid())
        {
            Debug.LogError("[LobbyMain] 현재 방어선 배치를 준비하지 못했습니다.");
            return false;
        }
        battle.PlayerDefense = playerDefense;
        return true;
    }

    /// <summary><paramref name="record"/>의 규칙 해시를 확인하고 당시 맵을 복원한 대전 사양을 <paramref name="spec"/>에 반환한다.</summary>
    internal static bool TryRestoreBattleSpec(ReplayData record, out GameSpec spec)
    {
        return StageInjection.TryBuildRuleSpec(record.ruleAddress, record.stageAddress, GameMode.Battle, record, out spec);
    }
}
