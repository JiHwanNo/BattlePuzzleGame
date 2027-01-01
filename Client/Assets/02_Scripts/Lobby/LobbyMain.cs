using System;
using Puzzle.Core;
using TMPro;
using UnityEngine;

/// <summary>로비의 리플레이 상대 대전 진입을 담당한다.</summary>
public class LobbyMain : MonoBehaviour
{
    /// <summary>상대가 남긴 퍼즐별 최신 기록과 공개 프로필이다.</summary>
    [Serializable]
    private sealed class MatchResponse
    {
        public string[] records = null;
        public string offerId = null;
        public long expiresUtc = 0;
        public LeagueData league = null;
        [NonSerialized] internal string Uid;
        [NonSerialized] internal ReplayData Replay;
        [NonSerialized] internal GameSpec Battle;

        /// <summary>팝업과 매칭 연출까지 5초의 여유를 더 두고 캐시를 선택한다.</summary>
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
    private sealed class OpponentProfile
    {
        public string nickname = null;
        public string leagueRank = null;
    }

    [SerializeField] private TMP_Text _statusText;
    [SerializeField] private LobbyMainControls _controls;
    [SerializeField] private LobbyNavigation _navigation;
    [SerializeField] private LobbyDefenseView _field;
    private bool _ready;
    private MatchResponse _match;
    private bool _matchFailed;
    private bool _fetchingMatch;
    /// <summary>로비 조작 화면 또는 시작 오류 안내가 표시될 준비를 마쳤는지 반환한다.</summary>
    internal bool CanDismissLoadingScreen { get; private set; }

    /// <summary>로비 전장과 탭을 구성할 때 사용하는 공통 원화를 한 번에 요청한다.</summary>
    internal static AssetManager.PreloadBatch PreloadArt()
    {
        AssetManager.PreloadBatch art = new AssetManager.PreloadBatch();
        LobbyDefenseView.PreloadField(art);
        art.Add<Texture2D>("LobbyTrapSpirits", "LobbyTrapPlate", "LobbyTrapAmbush", "LobbyTrapReady", "LobbyTrapCast", "LobbyTrapRest");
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
        if (ServerProgress.League != null && ServerProgress.League.InTutorial)
        {
            TutorialDemoView.Preload(rules);
        }
        MatchResponse response = null;
        yield return NetworkManager.Instance.Get<MatchResponse>("user/replays?match=1&preview=1",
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
    private static bool PrepareMatch(MatchResponse response)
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
        ulong entryLives = SpendingCosts.Current.EntryLives(ServerProgress.League?.InTutorial == true);
        if (ServerProgress.RemainingLives(out int seconds) < entryLives)
        {
            _statusText.text = LocalizationManager.Text("lobby.need_lives", entryLives, seconds / 60, seconds % 60);
            return;
        }
        if (ServerProgress.Failed || DomainManager.Instance.IsOpen(nameof(PopupBattle)) ||
            DomainManager.Instance.IsOpen(nameof(PopupTutorial)))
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
        MatchResponse prepared = _match;
        UserProfile me = UserDataManager.Instance.Profile;
        // 취소 시 같은 제안을 재사용하되, 늦게 열린 팝업이 새 계정의 경기로 이어지지 않게 한다.
        string popupName = prepared.league.InTutorial ? nameof(PopupTutorial) : nameof(PopupBattle);
        DomainManager.Instance.OpenPopup(popupName, popup => PresentMatch(popup, prepared, me), singleInstance: true);
    }

    /// <summary><paramref name="popup"/>에 <paramref name="me"/>와 <paramref name="offer"/>의 표시 정보와 입장 요청을 연결한다.</summary>
    private static void PresentMatch(PopupBase popup, MatchResponse offer, UserProfile me)
    {
        if (offer.league.InTutorial)
        {
            popup.GetComponent<PopupTutorial>().Present(offer.Battle.rule.puzzleType, () => EnterBattle(offer, null, null));
            return;
        }
        bool fallback = string.IsNullOrWhiteSpace(offer.opponent?.nickname);
        string nickname = fallback ? me.Nickname : offer.opponent.nickname;
        string rank = fallback ? me.LeagueRank : offer.opponent.leagueRank;
        popup.GetComponent<PopupBattle>().Present(me, nickname, rank, offer.league, offer.Battle.rule.puzzleType,
            () => !ServerProgress.Failed && offer.IsReady, () => EnterBattle(offer, nickname, rank));
    }

    /// <summary>입장 직전에 <paramref name="offer"/>와 내 방어선을 다시 확인한다. 실패 시 안내 문구 키를 반환한다.
    /// 대전에서는 팝업에 표시한 상대 <paramref name="nickname"/>과 <paramref name="rank"/>를 보관한다.</summary>
    private static string EnterBattle(MatchResponse offer, string nickname, string rank)
    {
        if (ServerProgress.Failed || !offer.IsReady)
        {
            return "match.failed";
        }
        bool tutorial = offer.league.InTutorial;
        if (!tutorial && !TryAttachPlayerDefense(offer.Battle))
        {
            return "common.prepare_failed";
        }
        StageInjection stage = StageInjection.Instance;
        stage.SetPreparedBattle(offer.Replay, offer.Battle, tutorial ? null : nickname,
            tutorial ? null : LeagueData.LocalRank(rank), offer.offerId);
        if (!stage.TryRequestEntry())
        {
            return "ready.need_lives";
        }
        Main.Instance.MoveScene(SceneEnum.LobbyScene, SceneEnum.GameScene);
        return null;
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
        BattleDefenseSnapshot playerDefense = ServerProgress.Defense?.CaptureDefense();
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
