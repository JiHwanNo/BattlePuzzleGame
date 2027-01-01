using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// 게임의 전체적인 흐름과 씬 전환을 관리하는 메인 시스템 클래스입니다.
/// </summary>
public class Main : MonoBehaviour
{
    #region Singleton
    private static Main _instance;
    [SerializeField] private StartupRetry _retryPrefab;

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static Main Instance => _instance;
    #endregion

    /// <summary> SharedScene 이름 상수 </summary>
    private const string SHARED_SCENE_NAME = "SharedScene";

    /// <summary> 현재 활성화된 씬 정보 </summary>
    private SceneEnum _curScene = SceneEnum.TitleScene;

    /// <summary> 씬 전환 중 여부 </summary>
    private bool _isMovingScene;
    private AsyncOperation _openingScene;
    private bool _lobbyDataReady;
    private const double IdentityCheckSeconds = 30d;
    private const string GameDataPack = "GameData";
    private ServiceSettings _serviceSettings;
    private bool _serverMissing;
    private const string GameDataBuildKey = "GameData.BuildGuid";
    // 서버 주소가 없는 환경이 로컬 서버로 새지 않도록 넘기는, 어디로도 연결되지 않는 주소다.
    private const string UnconfiguredServerUrl = "http://server-not-configured.invalid";
    private double _nextIdentityCheck;
    private bool _resumeCheck;
    private bool _checkingAccount;
    private bool InPlayScene => _curScene == SceneEnum.LobbyScene || _curScene == SceneEnum.GameScene;

    /// <summary> 현재 씬 전환이 완료되기를 기다리는 중인지 반환합니다. </summary>
    internal bool IsMovingScene => _isMovingScene;
    /// <summary>이번 로비 진입에서만 다음 연습을 자동으로 준비한다.</summary>
    internal bool ContinueTutorial { get; private set; }

    internal RuntimePlatform BuildPlatform { get; private set; }
    internal string BuildVersion { get; private set; }
    internal string BuildKind { get; private set; }

    private bool _paused;
    private bool _unfocused;
    private bool _quitting;
    private bool IsBackground => _paused || _unfocused || _quitting;
    internal bool IsAppInactive => IsSimulationPaused || ServerProgress.Busy;
    /// <summary>로비 방어 저장 중에는 경과 시간을 누적한다. 읽기 전용 접속 확인은 조작과 전환을 막지 않는다.</summary>
    internal bool IsSimulationPaused => IsBackground || _checkingAccount || _resumeCheck || GameSession.Busy || GameSession.Switching ||
        (ServerProgress.Busy && !ServerProgress.SavingDefense) || ServerProgress.Failed || (InPlayScene && !HasVerifiedAccount);
    private static bool HasVerifiedAccount => UserDataManager.Instance != null && UserDataManager.Instance.Identity.IsVerified;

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

    /// <summary>비활성 시작을 서버에 알리고 복귀 때 정산을 확인한다.</summary>
    private void UpdateAwayClock()
    {
        if (_instance == this && IsBackground && InPlayScene && !GameSession.Switching)
        {
            ServerProgress.Pause();
        }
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

    /// <summary><paramref name="preScene"/>에서 <paramref name="nextScene"/>으로 이동하고 승인된 전환에만 <paramref name="continueTutorial"/>을 전달한다.</summary>
    internal void MoveScene(SceneEnum preScene, SceneEnum nextScene, bool continueTutorial = false)
    {
        if (_isMovingScene || _checkingAccount || (InPlayScene && IsAppInactive))
        {
            return;
        }

        _isMovingScene = true;
        StartCoroutine(CoMoveScene(preScene, nextScene, continueTutorial));
    }

    /// <summary><paramref name="pre"/>를 정리하고 <paramref name="next"/>를 연다. <paramref name="continueTutorial"/>은 로비 초기화 중에만 유효하다.</summary>
    private IEnumerator CoMoveScene(SceneEnum pre, SceneEnum next, bool continueTutorial = false)
    {
        ServerProgress.CancelSessionCheck();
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
        if (ServerProgress.NeedsReload && next == SceneEnum.LobbyScene)
        {
            ServerProgress.Clear();
        }
        PoolManager.ClearIfCreated();
        AssetManager.Instance.ReleaseAll();
        if (pre == SceneEnum.LobbyScene)
        {
            // 도감에서 열어 본 캐릭터 원화를 배틀 내내 잡아 두지 않는다.
            yield return AssetManager.Instance.UnloadUnusedResources();
        }
        loading.SetProgress(1f / totalSteps);

        // 첫 로딩 화면을 그린 뒤 카탈로그를 열기 전에 게임 데이터 팩을 받는다.
        if (pre == SceneEnum.TitleScene && next == SceneEnum.LobbyScene)
        {
            yield return SyncGameData(loading.Caption);
        }
        // 서버가 요청마다 게임 데이터 버전을 대조하므로 계정 확인보다 먼저 데이터를 읽는다.
        if (prepareLobby)
        {
            yield return EnsureLobbyData(loading.Caption, completed => loading.SetProgress((1f + completed) / totalSteps));
        }
        if (next == SceneEnum.LobbyScene || next == SceneEnum.GameScene)
        {
            yield return RequireAccount(loading.Caption, next == SceneEnum.LobbyScene);
            if (next == SceneEnum.GameScene && ServerProgress.NeedsReload)
            {
                // 이전 씬을 이미 닫은 상태다. 오래된 제안으로 입장하지 않고 최신 로비부터 다시 연다.
                next = SceneEnum.LobbyScene;
                nextName = next.ToString();
                continueTutorial = false;
                ServerProgress.Clear();
                yield return RequireAccount(loading.Caption, true);
            }
        }
        if (next == SceneEnum.LobbyScene)
        {
            yield return EnsureLobbyArt(loading.Caption);
        }

        // 목적 씬의 로드 진행량을 표시하고, 활성화 후에도 화면 준비를 기다린다.
        string destination = GetSceneLabel(next);
        loading.Caption.text = LocalizationManager.StartupText("loading.scene_load", destination);
        AsyncOperation nextOp = SceneManager.LoadSceneAsync(nextName, LoadSceneMode.Additive);
        _openingScene = nextOp;
        nextOp.allowSceneActivation = false;

        while (nextOp.progress < 0.9f)
        {
            loading.SetProgress((totalSteps - 1 + nextOp.progress) / totalSteps);
            yield return null;
        }

        loading.SetProgress((totalSteps - 1 + 0.9f) / totalSteps);
        loading.Caption.text = LocalizationManager.StartupText("loading.scene_open", destination);
        ContinueTutorial = next == SceneEnum.LobbyScene && continueTutorial;
        nextOp.allowSceneActivation = true;
        yield return nextOp;
        _openingScene = null;
        if (next == SceneEnum.GameScene)
        {
            loading.Caption.text = LocalizationManager.StartupText("loading.puzzle_blocks");
            PuzzleGameController game = FindAnyObjectByType<PuzzleGameController>();
            while (game != null && game.isActiveAndEnabled && !game.CanDismissLoadingScreen)
            {
                yield return null;
            }
        }
        else if (next == SceneEnum.LobbyScene)
        {
            loading.Caption.text = LocalizationManager.StartupText("loading.lobby_field");
            LobbyMain lobby = FindAnyObjectByType<LobbyMain>();
            while (lobby != null && lobby.isActiveAndEnabled && !lobby.CanDismissLoadingScreen)
            {
                yield return null;
            }
        }
        loading.SetProgress(1f);
        loading.Caption.text = LocalizationManager.StartupText("loading.scene_open", destination);
        // 로딩 캔버스가 마지막 게이지와 안내를 한 프레임 그린 뒤 닫는다.
        yield return null;

        // 공용 캔버스가 닫히고 원화를 해제한 후 목적 씬의 조작과 카운트다운을 허용한다.
        loading.Close();
        yield return SceneManager.UnloadSceneAsync(loadingName);
        _curScene = next;
        ContinueTutorial = false;
        _isMovingScene = false;
        ServerProgress.NotifyAvailability();
    }

    /// <summary><paramref name="lobby"/> 진입 확인이 실패하면 <paramref name="status"/>에 재시도를 표시한다.</summary>
    private IEnumerator RequireAccount(TMP_Text status, bool lobby = false)
    {
        while (true)
        {
            _resumeCheck = false;
            yield return LoadTexts();
            status.text = LocalizationManager.StartupText("account.checking");
            while (ServerProgress.Busy || IsBackground)
            {
                yield return null;
            }
            UserDataManager user = UserDataManager.Instance;
            if (user != null)
            {
                yield return user.VerifyProgress(lobby);
                if (HasVerifiedAccount && !ServerProgress.Failed)
                {
                    if (GameSession.TakeExpiryNotice())
                    {
                        status.text = LocalizationManager.StartupText("account.expired");
                        yield return new WaitForSecondsRealtime(4f);
                    }
                    _nextIdentityCheck = Time.realtimeSinceStartupAsDouble + IdentityCheckSeconds;
                    yield break;
                }
            }
            yield return WaitForLobbyRetry(status, GetAccountFailureText());
            if (ServerProgress.NeedsReload)
            {
                if (!lobby)
                {
                    yield break;
                }
                ServerProgress.Clear();
            }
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
        if (!InPlayScene || _isMovingScene || _checkingAccount || IsBackground || GameSession.Busy || GameSession.Switching)
        {
            return;
        }
        if (_resumeCheck || !HasVerifiedAccount || ServerProgress.Failed)
        {
            StartCoroutine(CheckWithLoadingScreen(!HasVerifiedAccount || ServerProgress.Failed));
            return;
        }
        if (ServerProgress.CanAct && Time.realtimeSinceStartupAsDouble >= _nextIdentityCheck)
        {
            _nextIdentityCheck = Time.realtimeSinceStartupAsDouble + IdentityCheckSeconds;
            if (_curScene == SceneEnum.LobbyScene && ServerProgress.LeagueEndsAtUtc > 0 &&
                ServerProgress.Now >= ServerProgress.LeagueEndsAtUtc)
            {
                // 실제 시즌 변경은 진행 저장으로 확정한다. 대전 중에는 완주 요청에서 처리한다.
                ServerProgress.Send("heartbeat");
            }
            else
            {
                ServerProgress.CheckSession();
            }
        }
    }

    /// <summary>세션이 종료되면 진행 중인 계정 확인과 재시도 화면을 중단하고 타이틀부터 다시 준비한다.</summary>
    internal void RestartAccount()
    {
        _isMovingScene = true;
        StopAllCoroutines();
        ServerProgress.CancelSessionCheck();
        StartCoroutine(ReturnToTitle());
    }

    /// <summary>공용 매니저만 유지하고 이전 계정의 화면과 미확인 진행을 정리한다.</summary>
    private IEnumerator ReturnToTitle()
    {
        if (_openingScene != null)
        {
            // 전환 코루틴이 중단해 둔 활성화를 풀어야 다음 언로드가 진행된다.
            _openingScene.allowSceneActivation = true;
            yield return _openingScene;
            _openingScene = null;
        }
        if (DomainManager.Instance != null)
        {
            DomainManager.Instance.CloseAll();
        }
        foreach (SceneEnum current in new[] { SceneEnum.GameScene, SceneEnum.LobbyScene, SceneEnum.LoadingScene, SceneEnum.TitleScene })
        {
            Scene scene = SceneManager.GetSceneByName(current.ToString());
            if (scene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(scene);
            }
        }
        UserDataManager.Instance.ClearAll();
        PoolManager.ClearIfCreated();
        AssetManager.Instance.ReleaseAll();
        _curScene = SceneEnum.TitleScene;
        _checkingAccount = _resumeCheck = ContinueTutorial = false;
        yield return SceneManager.LoadSceneAsync(_curScene.ToString(), LoadSceneMode.Additive);
        _isMovingScene = false;
    }

    /// <summary>서버가 거부한 변경을 다시 보내지 않고, 현재 씬을 닫은 뒤 서버 저장본에서 로비를 연다.</summary>
    private IEnumerator ReloadLobby()
    {
        _isMovingScene = true;
        _checkingAccount = false;
        yield return CoMoveScene(_curScene, SceneEnum.LobbyScene);
    }

    /// <summary>기존 씬을 보존하고 <paramref name="failed"/>가 참이면 재시도부터 안내한다.</summary>
    private IEnumerator CheckWithLoadingScreen(bool failed = false)
    {
        ServerProgress.CancelSessionCheck();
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
            yield return WaitForLobbyRetry(loading.Caption, GetAccountFailureText());
        }
        if (!ServerProgress.NeedsReload)
        {
            // 씬을 직접 열어 아직 게임 데이터를 읽지 않았으면 서버에 보낼 버전부터 준비한다.
            yield return EnsureLobbyData(loading.Caption);
            yield return RequireAccount(loading.Caption);
        }
        loading.Close();
        yield return SceneManager.UnloadSceneAsync(loadingName);
        if (ServerProgress.NeedsReload)
        {
            yield return ReloadLobby();
        }
        _checkingAccount = false;
        ServerProgress.NotifyAvailability();
    }

    /// <summary>진행 복원·게임 데이터 불일치·접속 실패에 맞는 재시도 안내를 고른다.</summary>
    private string GetAccountFailureText()
    {
        if (ServerProgress.NeedsReload && !ServerProgress.DataMismatch)
        {
            return LocalizationManager.StartupText("startup.progress_reload");
        }
        string key = ServerProgress.DataMismatch ? "startup.data_mismatch" : "account.check_failed";
        return LocalizationManager.StartupText(_serverMissing ? "startup.server_missing" : key);
    }

    /// <summary>타이틀이 읽은 접속 <paramref name="settings"/>의 환경별 CDN·서버 주소를 이번 세션에 쓴다.
    /// 타이틀을 거치지 않거나 서버 주소가 비어 있으면 CDN 없이 기본 로컬 서버를 쓴다.</summary>
    internal void Apply(ServiceSettings settings)
    {
        _serviceSettings = settings;
        if (settings == null)
        {
            return;
        }
        string server = settings.ServerBaseUrl;
        AssetManager.Instance.UsesInstalledPacks = settings.UsesCdn;
        Debug.Log($"[시작 환경] 서비스 {settings.Environment} / CDN {(settings.UsesCdn ? settings.CdnBaseUrl : "사용 안 함")} / 서버 {server}");
        // Dev만 주소가 비어 있을 때 기본 로컬 서버를 쓴다. 다른 환경은 로컬 서버로 새지 않게 막고 안내한다.
        _serverMissing = server.Length == 0 && settings.Environment != ServiceEnvironment.Dev;
        if (_serverMissing)
        {
            Debug.LogError($"[시작 환경] {settings.Environment} 환경의 서버 주소가 없습니다. 서비스 설정 에셋을 확인하세요.");
            server = UnconfiguredServerUrl;
        }
        // Dev의 기본 주소를 쓸 때도 첫 조회부터 지정한 테스트 계정으로 요청한다.
        NetworkManager.Instance.Initialize(server, settings.TestUid, settings.UsesGuestLogin);
    }

    /// <summary>콘텐츠 팩을 내려받을 CDN 폴더 주소다. CDN을 쓰지 않는 Dev 빌드는 앱에 포함한 어드레서블을 그대로 쓰므로 빈 문자열이다.</summary>
    private string PackCdnUrl
    {
        get
        {
            return _serviceSettings != null && _serviceSettings.UsesCdn ? _serviceSettings.CdnBaseUrl : string.Empty;
        }
    }

    /// <summary>CDN을 쓰는 빌드에 CDN 주소가 있으면 게임 데이터 팩 최신본을 받고 <paramref name="status"/>에 진행을 표시한다.
    /// 아직 읽지 않은 팩은 바로 교체하고, 이미 읽은 팩은 다음 시작 때 교체한다. 받지 못하면 설치된 팩이나 앱에 포함한 데이터를 쓴다.</summary>
    private IEnumerator SyncGameData(TMP_Text status)
    {
        string baseUrl = PackCdnUrl;
        if (ContentPackDownloader.Platform == null || baseUrl.Length == 0)
        {
            yield break;
        }
        status.text = LocalizationManager.StartupText("startup.check_update");
        System.Action<float> onProgress = progress =>
            status.text = LocalizationManager.StartupText("startup.data_download", Mathf.FloorToInt(progress * 100f));
        bool applyNow = !AssetManager.Instance.HasPack(GameDataPack);
        if (applyNow && PlayerPrefs.GetString(GameDataBuildKey, string.Empty) != Application.buildGUID)
        {
            // 앱을 새로 깔면 이전 앱이 받아 둔 팩이 새 앱에 포함한 데이터를 가리지 않도록 지우고 CDN 최신본만 다시 받는다.
            ContentPackDownloader.Remove(GameDataPack);
            PlayerPrefs.SetString(GameDataBuildKey, Application.buildGUID);
        }
        yield return ContentPackDownloader.Install(baseUrl, GameDataPack, applyNow, onProgress, null);
    }

    /// <summary>목적 씬 <paramref name="scene"/>에 맞는 안내 이름을 반환한다.</summary>
    private static string GetSceneLabel(SceneEnum scene)
    {
        switch (scene)
        {
            case SceneEnum.LobbyScene: return LocalizationManager.StartupText("scene.lobby");
            case SceneEnum.GameScene: return LocalizationManager.StartupText("scene.puzzle");
            case SceneEnum.TitleScene: return LocalizationManager.StartupText("scene.title");
            case SceneEnum.ToolScene: return LocalizationManager.StartupText("scene.stage_editor");
            default: return LocalizationManager.StartupText("scene.next");
        }
    }

    /// <summary>카탈로그와 XML 확인 상태를 <paramref name="status"/>에 표시하고 완료한 단계 수를 <paramref name="onProgress"/>에 전달한다.</summary>
    internal IEnumerator EnsureLobbyData(TMP_Text status, System.Action<int> onProgress = null)
    {
        while (!_lobbyDataReady)
        {
            AssetManager assets = AssetManager.Instance;
            // 이전 앱에서 설치한 문서 팩이 새 문구 키를 가리지 않도록 설치 팩 등록 전에 앱의 문구 표를 읽는다.
            LocalizationManager localization = LocalizationManager.Instance;
            yield return LoadTexts();
            if (!localization.HasTable)
            {
                yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.text_failed"));
                continue;
            }
            status.text = LocalizationManager.StartupText("startup.check_update");
            bool catalogReady = false;
            yield return assets.RefreshCatalogs(success => catalogReady = success);
            if (!catalogReady)
            {
                yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.update_failed"));
                continue;
            }
            if (localization.NeedsFont)
            {
                yield return EnsureLanguageFont(localization.RequestedLanguage, status);
            }
            if (onProgress != null)
            {
                onProgress(1);
            }
            status.text = LocalizationManager.StartupText("startup.loading_costs");
            string costXml = null;
            yield return assets.ReadStartupText(SpendingCosts.Address, text => costXml = text);
            if (!SpendingCosts.TryParse(costXml, out SpendingCosts costs, out string costError))
            {
                Debug.LogError($"[시작 데이터] {SpendingCosts.Address}: {costError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.costs_failed"));
                continue;
            }
            string battleScoreXml = null;
            yield return assets.ReadStartupText(BattleScoreRules.Address, text => battleScoreXml = text);
            if (!BattleScoreRules.TryParse(battleScoreXml, out BattleScoreRules battleScore, out string battleScoreError))
            {
                Debug.LogError($"[시작 데이터] {BattleScoreRules.Address}: {battleScoreError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.battle_rules_failed"));
                continue;
            }
            string lobbyStageXml = null;
            yield return assets.ReadStartupText(LobbyStageRules.Address, text => lobbyStageXml = text);
            if (!LobbyStageRules.TryParse(lobbyStageXml, out LobbyStageRules lobbyStages, out string lobbyStageError))
            {
                Debug.LogError($"[시작 데이터] {LobbyStageRules.Address}: {lobbyStageError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.stage_rules_failed"));
                continue;
            }
            if (onProgress != null)
            {
                onProgress(2);
            }
            status.text = LocalizationManager.StartupText("startup.loading_cards");
            string cardXml = null;
            yield return assets.ReadStartupText(LobbyUnit.CatalogAddress, text => cardXml = text);
            if (!LobbyUnit.TryInitialize(cardXml, out string cardError))
            {
                Debug.LogError($"[시작 데이터] {LobbyUnit.CatalogAddress}: {cardError}");
                yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.cards_failed"));
                continue;
            }

            // 모든 표가 유효해진 같은 프레임에만 세션을 연다.
            costs.Apply();
            GameDataManager.Instance.Apply(battleScore);
            GameDataManager.Instance.Apply(lobbyStages);
            GameDataManager.Instance.Apply(GameDataVersion.Compute(new[] { battleScoreXml, lobbyStageXml, cardXml, costXml }));
            _lobbyDataReady = true;
            if (onProgress != null)
            {
                onProgress(3);
            }
            status.text = LocalizationManager.StartupText("startup.data_ready");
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

    /// <summary><paramref name="language"/>의 폰트 팩을 준비한다. 시작 중에는 <paramref name="status"/>에 진행과 재시도를 표시하고
    /// 닉네임 전용 요청은 화면을 막지 않고 한 번만 시도한다.</summary>
    internal IEnumerator EnsureLanguageFont(LocalizationTable.Language language, TMP_Text status)
    {
        AssetManager assets = AssetManager.Instance;
        System.Action<float> onProgress = null;
        if (status != null)
        {
            onProgress = progress => status.text = LocalizationManager.StartupText("startup.font_download", Mathf.FloorToInt(progress * 100f));
        }
        string baseUrl = PackCdnUrl;
        bool canDownload = ContentPackDownloader.Platform != null && baseUrl.Length > 0;
        bool hadPack = assets.HasPack(language.FontPack);
        // 기기에 팩이 없으면 받아서 읽을 때까지 로딩을 넘기지 않는다.
        while (canDownload && !assets.HasPack(language.FontPack))
        {
            bool installed = false;
            yield return ContentPackDownloader.Install(baseUrl, language.FontPack, true, onProgress, success => installed = success, forceDownload: true);
            if (installed)
            {
                // 방금 설치한 팩의 카탈로그를 읽어 폰트 주소를 찾을 수 있게 한다.
                yield return assets.RefreshCatalogs(success => installed = success);
            }
            if (!installed || !assets.HasPack(language.FontPack))
            {
                if (status == null)
                {
                    yield break;
                }
                yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.font_failed"));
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
        LocalizationManager.Instance.AttachFont(language, font);
    }

    /// <summary>로비 전장과 메뉴 원화를 미리 읽고 <paramref name="status"/>에 진행 상태와 재시도를 표시한다.</summary>
    internal IEnumerator EnsureLobbyArt(TMP_Text status)
    {
        while (true)
        {
            status.text = LocalizationManager.StartupText("startup.preparing_lobby");
            AssetManager.PreloadBatch art = LobbyMain.PreloadArt();
            yield return art;
            if (!art.Failed)
            {
                yield break;
            }
            yield return WaitForLobbyRetry(status, LocalizationManager.StartupText("startup.art_failed"));
        }
    }

    /// <summary><paramref name="status"/>에 <paramref name="message"/>를 표시하고 같은 화면의 다시 시도 버튼 입력을 기다린다.</summary>
    private IEnumerator WaitForLobbyRetry(TMP_Text status, string message)
    {
        status.text = message;
        StartupRetry retry = Instantiate(_retryPrefab, status.transform.parent);
        retry.Show(status);
        yield return new WaitUntil(() => retry.Requested);
        retry.gameObject.SetActive(false);
        Destroy(retry.gameObject);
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
