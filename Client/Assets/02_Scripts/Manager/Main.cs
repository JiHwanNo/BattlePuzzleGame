using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 게임의 전체적인 흐름과 씬 전환을 관리하는 메인 시스템 클래스입니다.
/// </summary>
public class Main : MonoBehaviour
{
    #region Singleton
    private static Main _instance;

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static Main Instance => _instance;
    #endregion

    /// <summary> SharedScene 이름 상수 </summary>
    private const string SHARED_SCENE_NAME = "SharedScene";

    /// <summary> 현재 활성화된 씬 정보 </summary>
    private SceneEnum _curScene = SceneEnum.TitleScene;

    /// <summary> 씬 전환 중 여부 </summary>
    private bool _isMovingScene;
    private bool _lobbyDataReady;
    private const double IdentityCheckSeconds = 30d;
    private double _nextIdentityCheck;
    private bool _resumeCheck;
    private bool _checkingAccount;
    private bool InPlayScene => _curScene == SceneEnum.LobbyScene || _curScene == SceneEnum.GameScene;

    /// <summary> 현재 씬 전환이 완료되기를 기다리는 중인지 반환합니다. </summary>
    internal bool IsMovingScene => _isMovingScene;

    internal RuntimePlatform BuildPlatform { get; private set; }
    internal string BuildVersion { get; private set; }
    internal string BuildKind { get; private set; }

    private const string AwayClockKey = "Lobby.AwayClock.v1";
    private AwayClock _awayClock;
    private bool _paused;
    private bool _unfocused;
    private bool _quitting;
    private bool IsBackground => _paused || _unfocused || _quitting;
    internal bool IsAppInactive => IsBackground || _checkingAccount || _resumeCheck ||
        (InPlayScene && !HasVerifiedAccount);
    private static bool HasVerifiedAccount => UserDataManager.Instance != null && UserDataManager.Instance.Identity.IsVerified;
    internal long TotalAwaySeconds => _awayClock.TotalSeconds;

    /// <summary>앱 비활성 구간을 UTC 초로 누적한다. 로비 저장본은 이미 정산한 누적값을 따로 기억한다.</summary>
    [System.Serializable]
    internal sealed class AwayClock
    {
        private const long MaxSecondsPerAbsence = 8 * 60 * 60;
        public long SinceUtc;
        public long LastEndUtc;
        public long TotalSeconds;

        /// <summary><paramref name="now"/>에 <paramref name="inactive"/> 상태로 전환해 비활성 구간이 열리거나 닫혔으면 참을 반환한다.</summary>
        internal bool SetInactive(bool inactive, long now)
        {
            if (inactive == (SinceUtc > 0))
            {
                return false;
            }
            if (inactive)
            {
                SinceUtc = System.Math.Max(1L, System.Math.Max(now, LastEndUtc));
                return true;
            }
            // 시계가 뒤로 움직여도 이미 정산한 구간을 다시 세지 않는다.
            LastEndUtc = System.Math.Max(now, SinceUtc);
            long seconds = System.Math.Min(MaxSecondsPerAbsence, LastEndUtc - SinceUtc);
            TotalSeconds += System.Math.Min(seconds, long.MaxValue - TotalSeconds);
            SinceUtc = 0;
            return true;
        }
    }

    /// <summary>
    /// 게임 시작 시 SharedScene을 자동 로드합니다. SharedScene 내 Main 컴포넌트가 함께 생성됩니다.
    /// </summary>
    /// <summary>
    /// 게임 시작 시 SharedScene을 자동 로드합니다.
    /// AfterSceneLoad 시점이므로 SharedScene에서 직접 플레이 시 Main이 이미 생성되어 중복 로드를 방지합니다.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        // SharedScene에서 직접 플레이한 경우 Main.Awake가 이미 실행됨
        if (_instance != null)
        {
            return;
        }

        SceneManager.LoadScene(SHARED_SCENE_NAME, LoadSceneMode.Additive);
    }

    /// <summary>
    /// 싱글톤 인스턴스 등록 및 중복 방지, Active Scene 설정
    /// </summary>
    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        ReadBuildEnvironment();
        _instance = this;
        LoadAwayClock();
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSharedSceneLoaded;
        RemoveDuplicateEventSystems();

        // SharedScene의 Awake 시점에 이미 로드되어 있던 씬들의 중복 컴포넌트를 즉시 제거
        // (OnSharedSceneLoaded보다 먼저 실행되어 EventSystem 중복 경고를 방지)
        CleanupAllLoadedScenes();
    }


    /// <summary>실행 중인 앱의 플랫폼·버전·빌드 종류를 읽어 이번 세션에 보관한다.</summary>
    private void ReadBuildEnvironment()
    {
        BuildPlatform = Application.platform;
        BuildVersion = Application.version;
        if (Application.isEditor)
        {
            BuildKind = "Editor";
        }
        else
        {
            BuildKind = Debug.isDebugBuild ? "Development" : "Release";
        }
        Debug.Log($"[시작 환경] {BuildKind} / {BuildPlatform} / {BuildVersion}");
    }

    /// <summary>
    /// SharedScene 로드 완료 시 Active Scene으로 설정합니다.
    /// </summary>
    /// <param name="scene">로드된 씬</param>
    /// <param name="mode">씬 로드 모드</param>
    private void OnSharedSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == SHARED_SCENE_NAME)
        {
            SceneManager.SetActiveScene(scene);
            SceneManager.sceneLoaded -= OnSharedSceneLoaded;
        }
    }

    /// <summary>
    /// 현재 로드된 모든 씬을 순회하며 SharedScene이 아닌 씬의 중복 컴포넌트를 제거합니다.
    /// SharedScene 초기 로드 시 이미 존재하던 씬(예: 에디터에서 TitleScene 직접 플레이)을 정리하기 위해 사용됩니다.
    /// </summary>
    private void CleanupAllLoadedScenes()
    {
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(s);
            if (loadedScene.name == SHARED_SCENE_NAME || loadedScene.name == "DontDestroyOnLoad")
            {
                continue;
            }

            CleanupDuplicateComponents(loadedScene);
        }
    }

    /// <summary>
    /// 씬 로드 시 중복 EventSystem을 제거합니다.
    /// </summary>
    private void RemoveDuplicateEventSystems()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    /// <summary>
    /// Main 오브젝트 파괴 시 이벤트 구독을 해제합니다.
    /// </summary>
    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    /// <summary>이전 실행의 비활성 구간을 앱 시작 시 닫아 로비 로딩 시간을 제외한다.</summary>
    private void LoadAwayClock()
    {
        if (PlayerPrefs.HasKey(AwayClockKey))
        {
            try
            {
                _awayClock = JsonUtility.FromJson<AwayClock>(PlayerPrefs.GetString(AwayClockKey));
            }
            catch (System.ArgumentException exception)
            {
                Debug.LogWarning($"[로비] 방치 시간 기록을 읽지 못했습니다. {exception.Message}");
            }
        }
        if (_awayClock == null || _awayClock.TotalSeconds < 0 || _awayClock.SinceUtc < 0 || _awayClock.LastEndUtc < 0)
        {
            _awayClock = new AwayClock();
        }
        UpdateAwayClock();
    }

    /// <summary>활성 상태가 바뀌면 누적 비활성 시간과 현재 방어 진행을 저장한다.</summary>
    private void UpdateAwayClock()
    {
        if (_instance != this || _awayClock == null ||
            !_awayClock.SetInactive(IsBackground, System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
        {
            return;
        }
        PlayerPrefs.SetString(AwayClockKey, JsonUtility.ToJson(_awayClock));
        LobbyDefenseView.SaveProgress();
    }

    /// <summary><paramref name="paused"/>로 앱의 일시 정지와 복귀를 기록한다.</summary>
    private void OnApplicationPause(bool paused)
    {
        _paused = paused;
        if (paused && InPlayScene)
        {
            _resumeCheck = true;
        }
        UpdateAwayClock();
    }

    /// <summary>데스크톱은 <paramref name="focused"/>로 창 비활성을 감지하고 모바일은 일시 정지 신호를 사용한다.</summary>
    private void OnApplicationFocus(bool focused)
    {
        if (!Application.isMobilePlatform)
        {
            _unfocused = !focused;
            if (!focused && InPlayScene)
            {
                _resumeCheck = true;
            }
            UpdateAwayClock();
        }
    }

    /// <summary>앱 종료 시 비활성 구간을 시작하고 플레이어의 2D Animation 기본 본 버퍼를 해제한다.</summary>
    private void OnApplicationQuit()
    {
        _quitting = true;
        UpdateAwayClock();
#if !UNITY_EDITOR
        // 13.0.6은 스프라이트 스킨이 없어도 버퍼를 만들지만 GPU 변형 시스템이 있어야 정리한다.
        System.Type deformation = System.Type.GetType("UnityEngine.U2D.Animation.GpuDeformationSystem, Unity.2D.Animation.Runtime");
        if (deformation == null)
        {
            return;
        }
        System.Reflection.MethodInfo release = deformation.GetMethod("ClearFallbackBuffer",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        if (release != null)
        {
            release.Invoke(null, null);
        }
#endif
    }

    /// <summary>
    /// 씬이 로드될 때마다 해당 씬 내 중복 컴포넌트를 제거합니다.
    /// SharedScene과 DontDestroyOnLoad에 포함된 것은 유지합니다.
    /// </summary>
    /// <param name="scene">로드된 씬</param>
    /// <param name="mode">씬 로드 모드</param>
    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
    {
        if (scene.name == SHARED_SCENE_NAME || scene.name == "DontDestroyOnLoad")
        {
            return;
        }

        CleanupDuplicateComponents(scene);
    }

    /// <summary>
    /// 대상 씬의 루트 오브젝트에서 중복 EventSystem, InputSystemUIInputModule, AudioListener를 제거합니다.
    /// SharedScene에만 이 컴포넌트들이 유지되도록 보장합니다.
    /// Destroy()는 프레임 끝에 실행되므로, 컴포넌트를 즉시 비활성화하여 중복 감지 경고를 방지합니다.
    /// </summary>
    /// <param name="scene">정리할 대상 씬</param>
    private void CleanupDuplicateComponents(Scene scene)
    {
        GameObject[] rootObjects = scene.GetRootGameObjects();
        for (int i = 0; i < rootObjects.Length; i++)
        {
            EventSystem es = rootObjects[i].GetComponentInChildren<EventSystem>(true);
            if (es != null)
            {
                es.enabled = false;
                es.gameObject.SetActive(false);
                Destroy(es.gameObject);
                continue;
            }

            InputSystemUIInputModule inputModule = rootObjects[i].GetComponentInChildren<InputSystemUIInputModule>(true);
            if (inputModule != null)
            {
                inputModule.enabled = false;
                inputModule.gameObject.SetActive(false);
                Destroy(inputModule.gameObject);
            }

            AudioListener al = rootObjects[i].GetComponentInChildren<AudioListener>(true);
            if (al != null)
            {
                al.enabled = false;
                Destroy(al.gameObject);
            }
        }
    }

    /// <summary>공용 로딩 화면을 거쳐 <paramref name="preScene"/>에서 <paramref name="nextScene"/>으로 이동한다.</summary>
    internal void MoveScene(SceneEnum preScene, SceneEnum nextScene)
    {
        if (_isMovingScene || _checkingAccount || (InPlayScene && IsAppInactive))
        {
            return;
        }

        _isMovingScene = true;
        StartCoroutine(CoMoveScene(preScene, nextScene));
    }

    /// <summary>이전 씬 <paramref name="pre"/>를 정리하고 다음 씬 <paramref name="next"/>가 활성화될 때까지 작업과 진행률을 표시한다.</summary>
    private IEnumerator CoMoveScene(SceneEnum pre, SceneEnum next)
    {
        string loadingName = SceneEnum.LoadingScene.ToString();
        string nextName = next.ToString();
        if (!Application.CanStreamedLevelBeLoaded(loadingName) || !Application.CanStreamedLevelBeLoaded(nextName))
        {
            Debug.LogError($"[씬 전환] {loadingName} 또는 {nextName} 씬을 불러올 수 없습니다.");
            _isMovingScene = false;
            yield break;
        }
        yield return SceneManager.LoadSceneAsync(loadingName, LoadSceneMode.Additive);
        LoadingScreen loading = FindAnyObjectByType<LoadingScreen>();
        if (loading == null)
        {
            Debug.LogError("[씬 전환] 로딩 화면의 LoadingScreen을 찾을 수 없습니다.");
            yield return SceneManager.UnloadSceneAsync(loadingName);
            _isMovingScene = false;
            yield break;
        }
        // 첫 로딩 화면이 그려진 뒤 이전 화면의 팝업과 탭을 정리한다.
        yield return null;
        if (DomainManager.Instance != null)
        {
            DomainManager.Instance.CloseAll();
        }
        bool prepareLobby = next == SceneEnum.LobbyScene && !_lobbyDataReady;
        // 이전 씬 정리와 목적 씬 로드를 한 단계씩, 첫 로비의 카탈로그와 XML 두 개를 각각 한 단계로 센다.
        int totalSteps = prepareLobby ? 5 : 2;

        // 이전 씬과 풀의 인스턴스를 정리한 뒤 원본 에셋을 해제한다.
        if (pre != SceneEnum.None)
        {
            AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(pre.ToString());
            yield return unloadOp;
        }
        PoolManager.ClearIfCreated();
        AssetManager.Instance.ReleaseAll();
        if (pre == SceneEnum.LobbyScene)
        {
            // 도감에서 열어 본 캐릭터 원화를 배틀 내내 잡아 두지 않는다.
            yield return AssetManager.Instance.UnloadUnusedResources();
        }
        loading.SetProgress(1f / totalSteps);

        if (next == SceneEnum.LobbyScene || next == SceneEnum.GameScene)
        {
            yield return RequireAccount(loading.Caption);
        }
        if (prepareLobby)
        {
            yield return EnsureLobbyData(loading.Caption, completed => loading.SetProgress((1f + completed) / totalSteps));
        }
        if (next == SceneEnum.LobbyScene)
        {
            yield return EnsureLobbyArt(loading.Caption);
        }

        // 목적 씬의 로드 진행량을 표시하고, 활성화 후에도 화면 준비를 기다린다.
        string destination = GetSceneLabel(next);
        loading.Caption.text = LocalizationManager.Text(TextLanguage.English, "loading.scene_load", destination);
        AsyncOperation nextOp = SceneManager.LoadSceneAsync(nextName, LoadSceneMode.Additive);
        nextOp.allowSceneActivation = false;

        while (nextOp.progress < 0.9f)
        {
            loading.SetProgress((totalSteps - 1 + nextOp.progress) / totalSteps);
            yield return null;
        }

        loading.SetProgress((totalSteps - 1 + 0.9f) / totalSteps);
        loading.Caption.text = LocalizationManager.Text(TextLanguage.English, "loading.scene_open", destination);
        nextOp.allowSceneActivation = true;
        yield return nextOp;
        if (next == SceneEnum.GameScene)
        {
            loading.Caption.text = LocalizationManager.Text(TextLanguage.English, "loading.puzzle_blocks");
            PuzzleGameController game = FindAnyObjectByType<PuzzleGameController>();
            while (game != null && game.isActiveAndEnabled && !game.CanDismissLoadingScreen)
            {
                yield return null;
            }
        }
        else if (next == SceneEnum.LobbyScene)
        {
            loading.Caption.text = LocalizationManager.Text(TextLanguage.English, "loading.lobby_field");
            LobbyMain lobby = FindAnyObjectByType<LobbyMain>();
            while (lobby != null && lobby.isActiveAndEnabled && !lobby.CanDismissLoadingScreen)
            {
                yield return null;
            }
        }
        loading.SetProgress(1f);
        loading.Caption.text = LocalizationManager.Text(TextLanguage.English, "loading.scene_open", destination);
        // 로딩 캔버스가 마지막 게이지와 안내를 한 프레임 그린 뒤 닫는다.
        yield return null;

        // 공용 캔버스가 닫히고 원화를 해제한 후 목적 씬의 조작과 카운트다운을 허용한다.
        loading.Close();
        yield return SceneManager.UnloadSceneAsync(loadingName);
        _curScene = next;
        _isMovingScene = false;
    }

    /// <summary>조회 실패 시 <paramref name="status"/> 아래에 재시도를 표시하고 서버가 확인될 때까지 대기한다.</summary>
    private IEnumerator RequireAccount(TMP_Text status)
    {
        while (true)
        {
            _resumeCheck = false;
            yield return LoadTexts();
            status.text = LocalizationManager.Text(TextLanguage.English, "account.checking");
            while (ServerProgress.Busy || IsBackground)
            {
                yield return null;
            }
            UserDataManager user = UserDataManager.Instance;
            if (user != null)
            {
                yield return user.VerifyIdentity();
                if (HasVerifiedAccount)
                {
                    _nextIdentityCheck = Time.realtimeSinceStartupAsDouble + IdentityCheckSeconds;
                    yield break;
                }
            }
            yield return WaitForLobbyRetry(status, "서버에서 유저 정보를 확인하지 못했습니다.");
        }
    }

    /// <summary>로비나 게임 <paramref name="scene"/>을 직접 열어도 동일한 서버 확인을 거친다.</summary>
    internal IEnumerator VerifyDirectEntry(SceneEnum scene)
    {
        if (!_isMovingScene)
        {
            yield return CheckWithLoadingScreen();
            _curScene = scene;
        }
    }

    /// <summary>진행 중에는 주기적으로 갱신하고, 실패 또는 앱 복귀 시에는 확인 전까지 진행을 멈춘다.</summary>
    private void Update()
    {
        if (!InPlayScene || _isMovingScene || _checkingAccount || IsBackground)
        {
            return;
        }
        if (_resumeCheck || !HasVerifiedAccount)
        {
            StartCoroutine(CheckWithLoadingScreen(!HasVerifiedAccount));
            return;
        }
        if (Time.realtimeSinceStartupAsDouble >= _nextIdentityCheck)
        {
            _nextIdentityCheck = Time.realtimeSinceStartupAsDouble + IdentityCheckSeconds;
            UserDataManager.Instance.LoadIdentity(null, null, true);
        }
    }

    /// <summary>기존 씬을 보존하고 <paramref name="failed"/>가 참이면 재시도부터 안내한다.</summary>
    private IEnumerator CheckWithLoadingScreen(bool failed = false)
    {
        _checkingAccount = true;
        string loadingName = SceneEnum.LoadingScene.ToString();
        yield return SceneManager.LoadSceneAsync(loadingName, LoadSceneMode.Additive);
        LoadingScreen loading = FindAnyObjectByType<LoadingScreen>();
        if (failed)
        {
            if (ServerProgress.DataMismatch)
            {
                // 이번 세션에 읽은 데이터는 바꿀 수 없으므로 새 팩은 받아만 두고 다시 시작하도록 안내한다.
                yield return SyncGameData(loading.Caption);
            }
            string message = ServerProgress.NeedsReload && !ServerProgress.DataMismatch ?
                LocalizationManager.Text(TextLanguage.English, "startup.progress_reload") : GetAccountFailureText();
            yield return WaitForLobbyRetry(loading.Caption, message);
        }
        yield return RequireAccount(loading.Caption);
        loading.Close();
        yield return SceneManager.UnloadSceneAsync(loadingName);
        _checkingAccount = false;
    }

    /// <summary>계정 확인 실패가 게임 데이터 불일치 때문인지에 따라 재시도 화면의 안내 문구를 고른다.</summary>
    private static string GetAccountFailureText()
    {
        string key = ServerProgress.DataMismatch ? "startup.data_mismatch" : "account.check_failed";
        return LocalizationManager.Text(TextLanguage.English, key);
    }

    /// <summary>게임 데이터 팩의 CDN 주소가 있으면 최신 팩을 받아 <paramref name="status"/>에 진행을 표시한다.
    /// 아직 읽지 않은 팩은 바로 교체하고, 이미 읽은 팩은 다음 시작 때 교체한다. 받지 못하면 설치된 팩이나 앱에 포함한 데이터를 쓴다.</summary>
    private IEnumerator SyncGameData(TMP_Text status)
    {
        string baseUrl = LocalizationManager.Instance.DataBaseUrl;
        if (ContentPackDownloader.Platform == null || baseUrl.Length == 0)
        {
            yield break;
        }
        bool applyNow = !AssetManager.Instance.HasPack(GameDataPack);
        yield return ContentPackDownloader.Install(baseUrl, GameDataPack, applyNow,
            progress => status.text = LocalizationManager.Text(TextLanguage.English, "startup.data_download", Mathf.FloorToInt(progress * 100f)), null);
    }

    /// <summary>목적 씬 <paramref name="scene"/>에 맞는 안내 이름을 반환한다.</summary>
    private static string GetSceneLabel(SceneEnum scene)
    {
        switch (scene)
        {
            case SceneEnum.LobbyScene: return LocalizationManager.Text(TextLanguage.English, "scene.lobby");
            case SceneEnum.GameScene: return LocalizationManager.Text(TextLanguage.English, "scene.puzzle");
            case SceneEnum.TitleScene: return LocalizationManager.Text(TextLanguage.English, "scene.title");
            case SceneEnum.ToolScene: return LocalizationManager.Text(TextLanguage.English, "scene.stage_editor");
            default: return LocalizationManager.Text(TextLanguage.English, "scene.next");
        }
    }

    /// <summary>카탈로그와 XML 확인 상태를 <paramref name="status"/>에 표시하고 완료한 단계 수를 <paramref name="onProgress"/>에 전달한다.</summary>
    internal IEnumerator EnsureLobbyData(TMP_Text status, System.Action<int> onProgress = null)
    {
        while (!_lobbyDataReady)
        {
            status.text = "게임 데이터 업데이트 확인 중…";
            AssetManager assets = AssetManager.Instance;
            LocalizationManager localization = LocalizationManager.Instance;
            yield return LoadTexts();
            if (!localization.HasTable)
            {
                // 문구 표가 없으면 어떤 언어도 고를 수 없어 기본 폰트로 그릴 수 있는 영문으로만 안내한다.
                yield return WaitForLobbyRetry(status, "Could not read the text data.");
                continue;
            }
            status.text = LocalizationManager.Text(TextLanguage.English, "startup.check_update");
            // 카탈로그를 열기 전에 받아야 이번 세션부터 서버와 같은 게임 데이터를 읽는다.
            yield return SyncGameData(status);
            bool catalogReady = false;
            yield return assets.RefreshCatalogs(success => catalogReady = success);
            if (!catalogReady)
            {
                yield return WaitForLobbyRetry(status, LocalizationManager.Text(TextLanguage.English, "startup.update_failed"));
                continue;
            }
            yield return EnsureLanguageFont(status);
            if (onProgress != null)
            {
                onProgress(1);
            }
            status.text = LocalizationManager.Text(TextLanguage.English, "startup.loading_costs");
            string costXml = null;
            yield return assets.ReadStartupText(SpendingCosts.Address, text => costXml = text);
            if (!SpendingCosts.TryParse(costXml, out SpendingCosts costs, out string costError))
            {
                Debug.LogError($"[시작 데이터] {SpendingCosts.Address}: {costError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.Text(TextLanguage.English, "startup.costs_failed"));
                continue;
            }
            string battleScoreXml = null;
            yield return assets.ReadStartupText(BattleScoreRules.Address, text => battleScoreXml = text);
            if (!BattleScoreRules.TryParse(battleScoreXml, out BattleScoreRules battleScore, out string battleScoreError))
            {
                Debug.LogError($"[시작 데이터] {BattleScoreRules.Address}: {battleScoreError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.Text(TextLanguage.English, "startup.battle_rules_failed"));
                continue;
            }
            string lobbyStageXml = null;
            yield return assets.ReadStartupText(LobbyStageRules.Address, text => lobbyStageXml = text);
            if (!LobbyStageRules.TryParse(lobbyStageXml, out LobbyStageRules lobbyStages, out string lobbyStageError))
            {
                Debug.LogError($"[시작 데이터] {LobbyStageRules.Address}: {lobbyStageError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.Text(TextLanguage.English, "startup.stage_rules_failed"));
                continue;
            }
            if (onProgress != null)
            {
                onProgress(2);
            }
            status.text = LocalizationManager.Text(TextLanguage.English, "startup.loading_cards");
            string cardXml = null;
            yield return assets.ReadStartupText(LobbyUnit.CatalogAddress, text => cardXml = text);
            if (!LobbyUnit.TryInitialize(cardXml, out string cardError))
            {
                Debug.LogError($"[시작 데이터] {LobbyUnit.CatalogAddress}: {cardError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.Text(TextLanguage.English, "startup.cards_failed"));
                continue;
            }

            // 모든 표가 유효해진 같은 프레임에만 세션을 연다.
            costs.Apply();
            GameDataManager.Instance.Apply(battleScore);
            _lobbyDataReady = true;
            if (onProgress != null)
            {
                onProgress(3);
            }
            status.text = LocalizationManager.Text(TextLanguage.English, "startup.data_ready");
        }
    }

    /// <summary>문구 표를 아직 읽지 않았으면 한 번 읽어 적용한다. 실패하면 기록만 남기고 호출자가 다시 시도한다.</summary>
    private IEnumerator LoadTexts()
    {
        LocalizationManager localization = LocalizationManager.Instance;
        if (localization.HasTable)
        {
            yield break;
        }
        string textXml = null;
        yield return AssetManager.Instance.ReadStartupText(LocalizationTable.Address, text => textXml = text);
        if (!LocalizationTable.TryParse(textXml, out LocalizationTable texts, out string textError))
        {
            Debug.LogError($"[시작 데이터] {LocalizationTable.Address}: {textError}");
            yield break;
        }
        localization.Apply(texts);
    }

    /// <summary>선택 언어에 폰트 팩이 필요하면 기기에 있는지 확인하고, 없으면 CDN에서 받아 설치할 때까지 <paramref name="status"/>에 진행과 재시도를 표시하며 기다린다.
    /// CDN 주소가 없거나 팩을 쓰지 않는 플랫폼에서는 읽을 수 있는 폰트만 연결하고 넘어간다.</summary>
    private IEnumerator EnsureLanguageFont(TMP_Text status)
    {
        LocalizationManager localization = LocalizationManager.Instance;
        if (!localization.NeedsFont)
        {
            yield break;
        }
        AssetManager assets = AssetManager.Instance;
        LocalizationTable.Language language = localization.RequestedLanguage;
        string baseUrl = localization.FontBaseUrl;
        bool canDownload = ContentPackDownloader.Platform != null && baseUrl.Length > 0;
        bool hadPack = assets.HasPack(language.FontPack);
        // 기기에 팩이 없으면 받아서 읽을 때까지 로딩을 넘기지 않는다.
        while (canDownload && !assets.HasPack(language.FontPack))
        {
            bool installed = false;
            yield return ContentPackDownloader.Install(baseUrl, language.FontPack, true,
                progress => status.text = LocalizationManager.Text(TextLanguage.English, "startup.font_download", Mathf.FloorToInt(progress * 100f)),
                success => installed = success);
            if (installed)
            {
                // 방금 설치한 팩의 카탈로그를 읽어 폰트 주소를 찾을 수 있게 한다.
                yield return assets.RefreshCatalogs(success => installed = success);
            }
            if (!installed || !assets.HasPack(language.FontPack))
            {
                yield return WaitForLobbyRetry(status, LocalizationManager.Text(TextLanguage.English, "startup.font_failed"));
            }
        }
        if (canDownload && hadPack)
        {
            // 이미 읽은 팩은 세션 중에 바꾸지 않으므로 새 판은 받아만 두고 다음 시작 때 교체한다.
            StartCoroutine(ContentPackDownloader.Install(baseUrl, language.FontPack, false, null, null));
        }

        bool loaded = false;
        TMP_FontAsset font = null;
        assets.MarkPersistent(language.FontAddress);
        assets.LoadAssetAsync(new AssetManager.AssetArguments<TMP_FontAsset>
        {
            address = language.FontAddress,
            successCallback = asset => { font = asset; loaded = true; },
            failedCallback = () => loaded = true
        });
        yield return new WaitUntil(() => loaded);
        if (font == null)
        {
            Debug.LogWarning($"[언어] {language.Code} 폰트를 준비하지 못해 기본 언어로 표시합니다.");
            yield break;
        }
        localization.AttachFont(font);
    }

    /// <summary>로비 전장과 메뉴 원화를 미리 읽고 <paramref name="status"/>에 진행 상태와 재시도를 표시한다.</summary>
    internal IEnumerator EnsureLobbyArt(TMP_Text status)
    {
        while (true)
        {
            status.text = LocalizationManager.Text(TextLanguage.English, "startup.preparing_lobby");
            AssetManager.PreloadBatch art = LobbyMain.PreloadArt();
            yield return art;
            if (!art.Failed)
            {
                yield break;
            }
            yield return WaitForLobbyRetry(status, LocalizationManager.Text(TextLanguage.English, "startup.art_failed"));
        }
    }

    /// <summary><paramref name="status"/>에 <paramref name="message"/>를 표시하고 같은 화면의 다시 시도 버튼 입력을 기다린다.</summary>
    private IEnumerator WaitForLobbyRetry(TMP_Text status, string message)
    {
        status.text = message;
        Canvas canvas = status.canvas;
        if (canvas.GetComponent<GraphicRaycaster>() == null)
        {
            canvas.gameObject.AddComponent<GraphicRaycaster>();
        }
        GameObject control = new GameObject("StartupRetry", typeof(RectTransform), typeof(Image), typeof(Button));
        control.layer = status.gameObject.layer;
        RectTransform rect = (RectTransform)control.transform;
        rect.SetParent(status.transform.parent, false);
        Vector2 center = (status.rectTransform.anchorMin + status.rectTransform.anchorMax) * 0.5f;
        rect.anchorMin = center;
        rect.anchorMax = center;
        float retryOffset = status.GetComponentInParent<LoadingScreen>() != null ? 104f : -84f;
        rect.anchoredPosition = status.rectTransform.anchoredPosition + new Vector2(0f, retryOffset);
        rect.sizeDelta = new Vector2(280f, 76f);
        Image surface = control.GetComponent<Image>();
        LagoonUI.Surface(surface, new Color32(22, 126, 133, 255));

        TMP_Text label = Instantiate(status, rect, false);
        label.name = "Label";
        label.text = LocalizationManager.Instance.HasTable ? LocalizationManager.Text(TextLanguage.English, "startup.retry") : "Retry";
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
        label.raycastTarget = false;
        Button retry = control.GetComponent<Button>();
        retry.targetGraphic = surface;
        bool requested = false;
        retry.onClick.AddListener(() => requested = true);
        retry.Select();
        yield return new WaitUntil(() => requested);
        control.SetActive(false);
        Destroy(control);
    }

}

/// <summary>
/// 게임 내에서 사용하는 씬의 종류를 정의합니다.
/// </summary>
public enum SceneEnum
{
    None,
    TitleScene,
    LoadingScene,
    LobbyScene,
    GameScene,
    ToolScene,
}
