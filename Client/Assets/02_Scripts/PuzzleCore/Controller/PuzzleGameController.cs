using Puzzle.Core;
using System;
using Battle.Pivot;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// 유저의 입력을 감지하고 퍼즐 보드 모델 및 뷰와 통신하여 전체 게임 루프를 제어하는 컨트롤러 클래스입니다.
/// </summary>
public class PuzzleGameController : MonoBehaviour
{
    private static readonly System.Random _roundSeeds = new System.Random();

    [Header("View References")]
    /// <summary> 화면에 보드를 그리는 뷰 객체 </summary>
    public PuzzleBoardView boardView;

    /// <summary> 상대방 리플레이를 재생하는 컨트롤러 </summary>
    public ReplayController replayController;

    [Header("UI References")]
    [SerializeField] private Image _platePrefab;
    [SerializeField] private BattleHudView _hudPrefab;
    [SerializeField] private BattleSummonFieldView _fieldPrefab;
    [SerializeField] private LobbyMeadowImage _tutorialBackground;
    /// <summary> 남은 시간을 표시하는 텍스트 (인스펙터에서 연결) </summary>
    [SerializeField]
    private TMP_Text _timerText;

    /// <summary> 현재 점수를 표시하는 텍스트 (인스펙터에서 연결) </summary>
    [SerializeField]
    private TMP_Text _scoreText;

    /// <summary> 대전 진행 안내와 최종 점수 비교를 표시합니다. </summary>
    [SerializeField] private TMP_Text _resultText;
    [SerializeField] private GameObject _hud;
    /// <summary> 이번 플레이의 종료 규칙입니다. </summary>
    private GameMode _mode;
    /// <summary> 두 보드를 함께 진행한 총 논리 틱 수입니다. </summary>
    private ulong _elapsedFrames;
    /// <summary> 상대 기록이 있는 대전인지 여부입니다. </summary>
    private ReplayData _opponent;
    [SerializeField] private GameObject _resultPanel;
    [SerializeField] private RectTransform _resultContent;
    [SerializeField] private BattleResultView _battleResult;
    [SerializeField] private PopupPause _pause;
    [SerializeField] private TMP_Text _summaryText;
    [SerializeField] private TMP_Text _retryLabel;
    [SerializeField] private TMP_Text _lobbyLabel;
    /// <summary>게임 데이터에서 읽어 이번 경기의 양쪽 전장과 완주 기록에 적용하는 정찰병 수치입니다.</summary>
    private BattleDefenseRules _defenseRules;
    /// <summary>이번 경기에 적용할 게임 데이터의 생존 정찰병 한 마리당 감점이다.</summary>
    private int _scoutSurvivorPenalty;
    private string _playHint;
    private List<ObjectiveData> _objectives;
    private int _lastDestroyed = -1;

    /// <summary> 퍼즐 보드의 핵심 로직을 처리하는 모델 인터페이스 </summary>
    private IPuzzleBoard _board;

    /// <summary> Rule JSON에서 읽어 검증한 대전 피벗 규칙의 실행용 복사본입니다. </summary>
    private PivotSettings _pivotSettings;
    /// <summary> 보드 파괴 통계를 독립 피벗 모듈로 전달합니다. </summary>
    private BattlePivotSession _pivotSession;
    /// <summary> 대전 중 플레이어의 피벗 게이지를 표시합니다. </summary>
    private PivotGaugeView _pivotGaugeView;
    /// <summary>두 보드와 양쪽 전장을 같은 틱 순서로 진행하는 판정 엔진이며 화면은 그 결과만 읽습니다.</summary>
    private BattleSimulation _simulation;
    /// <summary>판정 엔진이 진행하는 내 전장이며 화면 표시와 결과 집계에만 읽습니다.</summary>
    private BattleSummonField _playerField;
    /// <summary>판정 엔진이 진행하는 상대 전장이며 결과 집계에만 읽습니다.</summary>
    private BattleSummonField _opponentField;
    private BattleSummonFieldView _playerFieldView;
    [SerializeField] private JellyPopView _jellyPrefab;
    private BattleHudLayout _battleHud;

    /// <summary> 현재 드래그 중 마지막으로 머문 좌표 (되돌리기 등 경로 재진입 허용을 위해) </summary>
    private GridPos? _lastHoveredPos = null;
    private ButtonControl _activePress;
    private bool _releasedWhilePaused;

    /// <summary> 보드가 정상적으로 초기화되었는지 여부 </summary>
    private bool _isInitialized = false;
    private bool _discardCountdownDelta;
    /// <summary>필수 보드 표시가 준비됐거나 시작 오류를 안내할 수 있으면 공통 로딩을 닫는다.</summary>
    internal bool CanDismissLoadingScreen { get; private set; }

    /// <summary> 캐싱된 메인 카메라 참조 </summary>
    private Camera _mainCamera;

    /// <summary> Physics2D.OverlapPoint 결과를 재사용하기 위한 버퍼 </summary>
    private readonly List<Collider2D> _hitBuffer = new List<Collider2D>(16);

    /// <summary> Physics2D.OverlapPoint에 사용할 캐싱된 필터 (매 프레임 할당 방지) </summary>
    private static readonly ContactFilter2D _noFilter = ContactFilter2D.noFilter;

    /// <summary> 타이머 텍스트 갱신 빈도 제어용 (이전 표시된 초 값) </summary>
    private int _lastDisplayedSeconds = -1;

    /// <summary> 점수 텍스트 갱신 빈도 제어용 (이전 표시된 점수 값) </summary>
    private int _lastDisplayedScore = -1;

    /// <summary>씬 소유 팝업에는 사용자 요청을 처리할 동작만 연결한다. 조작 허용 시점은 경기 준비와 분리한다.</summary>
    private void Awake()
    {
        _pause.Initialize(TryPause, ResumePlay, () => boardView.RefreshSkins(), OnClickLobby);
        _battleResult.Initialize(HandleResultRetry, OnClickLobby);
    }

    /// <summary>결과창이 표시한 <paramref name="nextTutorial"/>에 맞춰 다음 연습 또는 같은 상대와의 재도전을 시작한다.</summary>
    private void HandleResultRetry(bool nextTutorial)
    {
        if (nextTutorial)
        {
            ReturnToLobby(true);
            return;
        }
        OnClickRetry();
    }

    /// <summary>게임 진입 시 스테이지를 준비하고 새 시드로 플레이어 보드를 초기화한다.</summary>
    private IEnumerator Start()
    {
        while (Main.Instance == null)
        {
            yield return null;
        }
        yield return Main.Instance.VerifyDirectEntry(SceneEnum.GameScene);
        GameSpec spec = StageInjection.Instance.GetGameSpec();
        if (spec != null && spec.mode == GameMode.Battle)
        {
            // 원화 준비 단계에서 실패하더라도 재시도에 같은 상대를 전달한다.
            _opponent = StageInjection.Instance.GetReplayData();
            AssetManager.PreloadBatch art = new AssetManager.PreloadBatch();
            art.Add<Sprite>("PivotGaugeFrame", "PivotGaugeFill");
            art.Add<Texture2D>("LobbyResourceBar");
            if (_opponent == null && !StageInjection.Instance.IsTutorial)
            {
                ShowStartError(LocalizationManager.Text("game.err_opponent_record"));
                yield break;
            }
            if (_opponent != null)
            {
                art.Add<Shader>("BattleReplayInk");
            }
            else
            {
                LobbyFieldSkin.Preload(art);
                TutorialDemoView.Preload(art);
            }
            if (spec.PlayerDefense != null && spec.OpponentDefense != null)
            {
                LobbyDefenseView.PreloadField(art);
            }
            yield return art;
            if (art.Failed)
            {
                ShowStartError(LocalizationManager.Text("game.err_art"));
                yield break;
            }
        }
        try
        {
            PrepareRound();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            ShowStartError(LocalizationManager.Text("game.err_prepare"));
        }
    }

    /// <summary>두 보드의 논리 모델과 화면을 준비하고 카운트다운이 끝날 때까지 입력을 막는다.</summary>
    private void PrepareRound()
    {
        GameSpec gameSpec = StageInjection.Instance.GetGameSpec();

        if (gameSpec == null || gameSpec.stageData == null)
        {
            // 게임 씬을 직접 실행한 경우에도 로비와 같은 데이터 로드 경로를 사용합니다.
            if (!StageInjection.Instance.MakeGameSpec("ThreeMatchRule", "Stage"))
            {
                ShowStartError(LocalizationManager.Text("game.err_stage"));
                return;
            }
            gameSpec = StageInjection.Instance.GetGameSpec();
        }

        _opponent = StageInjection.Instance.GetReplayData();
        if (boardView == null || _timerText == null || _scoreText == null || _resultText == null || Camera.main == null)
        {
            ShowStartError(LocalizationManager.Text("game.err_view"));
            return;
        }
        boardView.InputEnabled = false;
        boardView.gameObject.SetActive(false);
        if (_opponent != null)
        {
            if (replayController == null || replayController.replayBoardView == null)
            {
                ShowStartError(LocalizationManager.Text("game.err_opponent_view"));
                return;
            }
        }
        if (replayController != null && replayController.replayBoardView != null)
        {
            replayController.replayBoardView.gameObject.SetActive(false);
        }

        // 게임 타입에 따라 적절한 보드 구현체 생성
        switch (gameSpec.rule.puzzleType)
        {
            case PuzzleType.ThreeMatch:
                _board = new ThreeMatchPuzzleBoard();
                break;
            case PuzzleType.Link:
                _board = new LinkPuzzleBoard(); // 링크 전용 보드로 연결
                break;
            case PuzzleType.TapMatch:
                _board = new TapMatchPuzzleBoard();
                break;
            default:
                _board = new ThreeMatchPuzzleBoard();
                break;
        }

        _mode = gameSpec.mode;
        _elapsedFrames = 0;
        gameSpec.randomSeed = _roundSeeds.Next();
        _board.Initialize(gameSpec);

        if (_mode == GameMode.Battle)
        {
            if (gameSpec.pivotSettings == null)
            {
                ShowStartError(LocalizationManager.Text("game.err_pivot"));
                return;
            }
            if (GameDataManager.Instance == null || GameDataManager.Instance.BattleScoreRules == null)
            {
                ShowStartError(LocalizationManager.Text("game.err_score_rules"));
                return;
            }
            _scoutSurvivorPenalty = GameDataManager.Instance.BattleScoreRules.SurvivorPenalty;
            _defenseRules = GameDataManager.Instance.BattleScoreRules.Defense;
            try
            {
                _pivotSettings = gameSpec.pivotSettings.CopyValidated();
            }
            catch (ArgumentOutOfRangeException exception)
            {
                Debug.LogError(exception.Message);
                ShowStartError(LocalizationManager.Text("game.err_pivot_invalid"));
                return;
            }
            _pivotSession = new BattlePivotSession(_board, _mode, _pivotSettings);
        }

        boardView.DrawBoard(_board);
        _mainCamera = Camera.main;

        if (_mode == GameMode.Stage)
        {
            _objectives = gameSpec.rule.objectives;
            _playHint = gameSpec.rule.puzzleType switch
            {
                PuzzleType.Link => LocalizationManager.Text("game.hint_link"),
                PuzzleType.TapMatch => LocalizationManager.Text("game.hint_tap"),
                _ => LocalizationManager.Text("game.hint_match3")
            };
        }
        if (_opponent != null)
        {
            GameSpec prepared = gameSpec.PlayerDefense != null ? gameSpec : null;
            replayController.Initialize(_opponent, prepared, _mode == GameMode.Battle);
            if (!replayController.IsInitialized)
            {
                ShowStartError(LocalizationManager.Text("game.err_opponent_record"));
                return;
            }
            StageInjection.Instance.SetReplayData(null); // 사용 후 초기화
        }
        // 방어선은 배틀에서만 전장을 연다. 상대 기록이나 양쪽 배치가 없으면 엔진이 전장 없이 보드만 진행한다.
        ReplayRunner opponentRunner = _opponent != null ? replayController.Runner : null;
        BattleDefenseSnapshot playerDefense = _mode == GameMode.Battle ? gameSpec.PlayerDefense : null;
        BattleDefenseSnapshot opponentDefense = _mode == GameMode.Battle ? gameSpec.OpponentDefense : null;
        _simulation = new BattleSimulation(_board, _pivotSession, opponentRunner, playerDefense, opponentDefense, _defenseRules);
        _playerField = _simulation.PlayerField;
        _opponentField = _simulation.OpponentField;
        BuildHudSurfaces();
        boardView.Jelly = Instantiate(_jellyPrefab, _hud.transform, false);
        boardView.Jelly.Bind(boardView, _mainCamera, _board, _battleHud != null ? _battleHud.View.ScoreSlot : null);
        UpdateTimerUI();
        UpdateScoreUI();
        _resultText.gameObject.SetActive(false);
        StartCoroutine(WaitForRoundStart());
    }

    /// <summary>양쪽 원화와 공통 로딩이 끝나면 입장을 확정하고 화면에 표시되는 3·2·1이 끝난 뒤 첫 틱을 허용한다.</summary>
    private IEnumerator WaitForRoundStart()
    {
        yield return boardView.WaitForBoardArt();
        if (boardView.PreparationError != null)
        {
            ShowStartError(boardView.PreparationError);
            yield break;
        }
        if (_opponent != null)
        {
            PuzzleBoardView other = replayController.replayBoardView;
            yield return other.WaitForBoardArt();
            if (other.PreparationError != null)
            {
                ShowStartError(other.PreparationError);
                yield break;
            }
            other.gameObject.SetActive(true);
        }
        boardView.gameObject.SetActive(true);
        CanDismissLoadingScreen = true;
        while (Main.Instance != null && (Main.Instance.IsMovingScene || Main.Instance.IsAppInactive))
        {
            yield return null;
        }
        if (!StageInjection.Instance.TryConfirmBattleEntry(_opponent, out bool paid))
        {
            ShowStartError(LocalizationManager.Text("game.err_lives"));
            yield break;
        }
        while (Main.Instance.IsAppInactive)
        {
            yield return null;
        }
        TMP_Text countdown = Instantiate(_resultText, _resultText.transform.parent, false);
        countdown.name = "BattleStartCountdown";
        if (StageInjection.Instance.IsTutorial)
        {
            _battleHud.View.Tutorial.Show(StageInjection.Instance.GetGameSpec().rule.puzzleType);
        }
        RectTransform rect = countdown.rectTransform;
        Vector2 center = new Vector2(0.5f, _playerField == null ? 0.5f : 0.3f);
        rect.anchorMin = rect.anchorMax = center;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(158f, 148f);
        countdown.alignment = TextAlignmentOptions.Center;
        countdown.margin = Vector4.zero;
        countdown.fontStyle = FontStyles.Bold;
        countdown.enableAutoSizing = false;
        countdown.fontSize = 94f;
        countdown.color = Color.white;
        countdown.raycastTarget = false;
        GameObject plate = LagoonUI.Backplate(_platePrefab, rect, "CountdownPlate", new Color32(12, 83, 92, 235), Vector2.zero).gameObject;
        countdown.gameObject.SetActive(true);
        for (int digit = 3; digit >= 1; digit--)
        {
            countdown.SetText(LocalizationManager.Text("common.number"), digit);
            float remaining = 1f;
            while (remaining > 0f)
            {
                yield return null;
                if (!_discardCountdownDelta && (Main.Instance == null || !Main.Instance.IsAppInactive))
                {
                    remaining -= Time.unscaledDeltaTime;
                }
                _discardCountdownDelta = false;
                if (_battleHud != null)
                {
                    _battleHud.RefreshLayout();
                    _pivotGaugeView.Refresh(0f);
                }
            }
        }
        countdown.gameObject.SetActive(false);
        plate.SetActive(false);
        Destroy(countdown.gameObject);
        Destroy(plate);
        if (_mode == GameMode.Stage)
        {
            _resultText.gameObject.SetActive(true);
            UpdatePlayHint();
        }
        _isInitialized = true;

        // 뷰가 이번 틱의 연출을 수집한 뒤에 확인한다. 카운트다운이나 연쇄 중 누른 손은 떼고 다시 눌러야 한다.
        while (_board.State != BoardState.Finish)
        {
            yield return null;
            if (_board.State == BoardState.Waiting && !boardView.IsAnimating && !IsPointerHeld() &&
                (Main.Instance == null || !Main.Instance.IsAppInactive))
            {
                _pause.Bind(StageInjection.Instance.GetGameSpec(), boardView.Shape == BoardShape.Hexagon,
                    _playerField == null ? null : _scoutSurvivorPenalty, paid);
                boardView.InputEnabled = true;
                yield break;
            }
        }
    }

    /// <summary>진행 중인 조작 경로를 유지한 채 새 보드 입력을 차단한다.</summary>
    private bool TryPause()
    {
        if (!_isInitialized || !boardView.InputEnabled || _board.State == BoardState.Finish || Main.Instance.IsMovingScene)
        {
            return false;
        }
        _releasedWhilePaused = false;
        SetBoardsPaused(true);
        return true;
    }

    /// <summary>정지 중 실제로 손을 뗀 경우에만 다음 논리 틱에 해제를 전달한다. 계속 누른 손은 이전 경로를 이어 간다.</summary>
    private void ResumePlay()
    {
        if (_releasedWhilePaused || HasReleasedPointer())
        {
            EndPointer();
        }
        _releasedWhilePaused = false;
        SetBoardsPaused(false);
    }

    /// <summary><paramref name="paused"/>에 맞춰 두 보드의 연출을 함께 멈추거나 재개한다. 입력은 내 보드만 받는다.</summary>
    private void SetBoardsPaused(bool paused)
    {
        boardView.InputEnabled = !paused;
        boardView.SetPresentationPaused(paused);
        boardView.Jelly.PauseSound(paused);
        if (_opponent != null && replayController != null && replayController.replayBoardView != null)
        {
            replayController.replayBoardView.SetPresentationPaused(paused);
        }
    }

    /// <summary><paramref name="paused"/>가 바뀐 경계 프레임의 실제 경과 시간을 카운트에서 제외한다.</summary>
    private void OnApplicationPause(bool paused) => _discardCountdownDelta = true;

    /// <summary><paramref name="focused"/>가 바뀐 데스크톱 프레임에서 백그라운드 시간을 제외한다.</summary>
    private void OnApplicationFocus(bool focused)
    {
        if (!Application.isMobilePlatform)
        {
            _discardCountdownDelta = true;
        }
    }

    /// <summary>배틀에는 방어 전장과 보드 위 시간·피벗·점수 줄을 배치하고 개별 스테이지에는 목표 배지를 표시한다.</summary>
    private void BuildHudSurfaces()
    {
        if (_mode == GameMode.Battle && boardView != null && _mainCamera != null &&
            _timerText != null && _scoreText != null && _resultText != null)
        {
            _battleHud = new BattleHudLayout(_hudPrefab, _fieldPrefab, _timerText, _scoreText, _resultText,
                boardView, _mainCamera, _playerField != null, _opponent != null, _tutorialBackground, _pause.TriggerRightEdge);
            _pivotGaugeView = new PivotGaugeView(_battleHud.View, _pivotSession.Mode);
            if (_playerField != null)
            {
                _playerFieldView = _battleHud.Field;
                _playerFieldView.Initialize(_timerText, _playerField);
                replayController.AttachBattlePreview(_playerFieldView.PreviewHost);
            }
            return;
        }
        if (_resultText != null)
        {
            LagoonUI.Backplate(_platePrefab, _resultText.rectTransform, "HintPlate", new Color32(12, 94, 108, 255), Vector2.zero);
        }
        if (_timerText != null)
        {
            LagoonUI.Backplate(_platePrefab, _timerText.rectTransform, "TimePlate", new Color32(166, 247, 237, 255), Vector2.zero);
        }
        if (_scoreText != null)
        {
            LagoonUI.Backplate(_platePrefab, _scoreText.rectTransform, "ScorePlate", new Color32(255, 221, 113, 255), Vector2.zero);
        }
    }

    /// <summary>
    /// 매 프레임 입력 신호를 감지하고 보드 상태를 업데이트합니다.
    /// </summary>
    private void Update()
    {
        if (!_isInitialized || _board == null)
        {
            return;
        }
        if (_pause.BlocksInput)
        {
            // 스크롤이나 계속하기를 누르기 전 원래 손을 뗐는지만 기억하고 보드에는 아무것도 전달하지 않는다.
            if (_pause.IsOpen && HasReleasedPointer())
            {
                _releasedWhilePaused = true;
            }
            return;
        }

        bool inactive = Main.Instance != null && Main.Instance.IsSimulationPaused;
        if (_board.State != BoardState.Finish)
        {
            // 첫 조작 프레임의 짧은 탭도 감지하도록 입력 허용 전부터 버튼 변화를 읽는다.
            UpdatePointer(inactive || !boardView.InputEnabled);
        }
        // 고정 틱 뒤에 계정 확인이 시작되어도 이미 확정된 점수와 피벗을 같은 프레임에 표시한다.
        if (_battleHud != null)
        {
            _battleHud.RefreshLayout();
        }

        // UI 갱신
        UpdateTimerUI();
        UpdateScoreUI();
        bool pivotActive = _pivotSession != null && _pivotSession.Mode.IsActive;
        if (_pivotSession != null && boardView != null)
        {
            boardView.SetPivotBorderVisible(pivotActive);
        }
        if (_battleHud != null)
        {
            _battleHud.RefreshEffects(pivotActive);
        }
        if (_pivotGaugeView != null)
        {
            _pivotGaugeView.Refresh(boardView.PivotPulse);
        }
        if (inactive)
        {
            return;
        }
        if (StageInjection.Instance.IsTutorial)
        {
            _battleHud.View.Tutorial.Tick(Time.deltaTime);
        }
        boardView.Jelly.Tick(_board.Objective, pivotActive, Time.deltaTime);
        if (_playerFieldView != null)
        {
            _playerFieldView.Refresh();
        }

        if (_board.State == BoardState.Finish)
        {
            _pause.HideTrigger();
            if (StageInjection.Instance.IsTutorial)
            {
                _battleHud.View.Tutorial.Hide();
            }
            boardView.Jelly.gameObject.SetActive(false);
            _isInitialized = false;
            if (_board is ThreeMatchPuzzleBoard threeMatch && threeMatch.HasUnresolvableCascade)
            {
                ShowStartError(LocalizationManager.Text("game.err_loop"));
                return;
            }
            if (_board.Objective.HasNoMoves)
            {
                ShowRoundResult(LocalizationManager.Text("game.err_no_moves"));
                return;
            }
            StartCoroutine(ConfirmRoundResult());
            return;
        }
        if (_mode == GameMode.Stage)
        {
            UpdatePlayHint();
        }
    }

    /// <summary>완주 시 계정을 다시 확인한 뒤에만 정산 시간과 기록을 저장하고 결과를 표시한다.</summary>
    private IEnumerator ConfirmRoundResult()
    {
        _resultText.text = LocalizationManager.Text("game.checking_account");
        _resultText.gameObject.SetActive(true);
        yield return UserDataManager.Instance.VerifyIdentity();
        // 조회 실패와 앱 복귀 처리는 공용 로딩의 재시도 경로가 담당한다.
        while (Main.Instance.IsAppInactive)
        {
            yield return null;
        }
        if (_mode != GameMode.Battle)
        {
            string stage = _board.Objective.IsAllObjectivesCleared() ? "game.stage_clear" : "game.time_up";
            ShowRoundResult(LocalizationManager.Text("game.result_stage", LocalizationManager.Text(stage), _board.Objective.CurrentScore));
            yield break;
        }
        bool saveFailed = ServerProgress.RoundActive && !SaveReplay();
        while (Main.Instance.IsAppInactive)
        {
            yield return null;
        }
        ShowBattleResult(saveFailed);
    }

    /// <summary>
    /// 고정 프레임 간격으로 논리 프레임을 업데이트합니다.
    /// </summary>
    private void FixedUpdate()
    {
        if (!_isInitialized || _board == null || _simulation == null || _pause.IsOpen || (Main.Instance != null && Main.Instance.IsSimulationPaused))
        {
            return;
        }

        // 입력 주입, 두 보드, 피벗과 양쪽 전장의 틱 순서는 서버 검증과 같은 엔진이 정한다.
        _simulation.Advance();
        _elapsedFrames = _simulation.Frame;
        if (_opponent != null && replayController != null)
        {
            replayController.OnFrameAdvanced();
        }
    }

    /// <summary>검증한 경기만 막대로 비교한다. <paramref name="saveFailed"/>이면 결과에 기록 저장 실패를 함께 알린다.</summary>
    private void ShowBattleResult(bool saveFailed)
    {
        int score = _board.Objective.CurrentScore;
        if (StageInjection.Instance.IsTutorial)
        {
            if (saveFailed)
            {
                ShowRoundResult(WithSaveWarning(LocalizationManager.Text("tutorial.score", score)));
                return;
            }
            _resultText.gameObject.SetActive(false);
            _battleResult.ShowTutorial(StageInjection.Instance.GetGameSpec().rule.puzzleType, score);
            SetBoardsPaused(true);
            return;
        }
        if (_opponent == null || replayController == null || !replayController.HasValidResult ||
            !replayController.HasCompatibleBattleRules(_pivotSettings))
        {
            string summary = LocalizationManager.Text("game.result_unverified", score);
            ShowRoundResult(saveFailed ? WithSaveWarning(summary) : summary);
            return;
        }

        bool hasDefense = _playerField != null && _opponentField != null;
        BattleScore mine = new BattleScore(score, hasDefense ? _playerField.SurvivorCount : 0, _scoutSurvivorPenalty);
        BattleScore theirs = new BattleScore(replayController.CurrentScore, hasDefense ? _opponentField.SurvivorCount : 0, _scoutSurvivorPenalty);
        if (saveFailed)
        {
            int outcome = mine.CompareTo(theirs);
            string verdict = outcome == 0 ? "game.draw" : "game.lose";
            if (outcome > 0)
            {
                verdict = "game.win";
            }
            string summary = LocalizationManager.Text("game.result_scores", LocalizationManager.Text(verdict),
                mine.FinalScore, theirs.FinalScore);
            ShowRoundResult(WithSaveWarning(summary));
            return;
        }

        // 저장 확인 중에는 두 보드의 남은 연출을 계속 보여 준다.
        _resultText.gameObject.SetActive(false);
        _battleResult.BindProfiles(UserDataManager.Instance.Profile, StageInjection.Instance.OpponentName, StageInjection.Instance.OpponentRank);
        _battleResult.Show(_opponent.RecordedPuzzleType, mine, theirs, hasDefense ? _scoutSurvivorPenalty : -1);
        boardView.InputEnabled = false;
        boardView.FreezePresentation();
        boardView.Jelly.PauseSound(true);
        replayController.FreezeRoundPreview();
    }

    /// <summary>저장 요청을 만들지 못했을 때 결과 <paramref name="summary"/>에 안내를 덧붙인다.</summary>
    private static string WithSaveWarning(string summary) =>
        LocalizationManager.Text("common.two_lines", summary, LocalizationManager.Text("game.replay_save_failed"));

    /// <summary>같은 맵과 상대 기록으로 게임 씬에 다시 진입해 새 판을 시작한다.</summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickRetry()
    {
        if (Main.Instance.IsMovingScene)
        {
            return;
        }
        StageInjection.Instance.SetReplayData(_opponent);
        Main.Instance.MoveScene(SceneEnum.GameScene, SceneEnum.GameScene);
    }

    /// <summary> 결과 확인을 끝내고 로비로 돌아갑니다. </summary>
    [UnityEngine.Scripting.Preserve]
    public void OnClickLobby() => ReturnToLobby(false);

    /// <summary>이번 로비 이동에서만 <paramref name="continueTutorial"/>에 따라 다음 연습을 준비한다.</summary>
    internal void ReturnToLobby(bool continueTutorial)
    {
        Main.Instance.MoveScene(SceneEnum.GameScene, SceneEnum.LobbyScene, continueTutorial);
    }

    /// <summary> 초기화에 실패하면 다시 시도하거나 로비로 돌아갈 수 있도록 안내합니다. </summary>
    /// <param name="message">실패한 항목을 설명하는 메시지</param>
    private void ShowStartError(string message)
    {
        CanDismissLoadingScreen = true;
        Debug.LogError($"[PuzzleGameController] {message}");
        ShowRoundResult(message);
    }

    /// <summary>플레이 안내와 배지를 함께 숨기고 <paramref name="message"/>와 재도전·복귀 버튼을 결과 카드에 표시합니다.</summary>
    private void ShowRoundResult(string message)
    {
        if (replayController != null)
        {
            replayController.HideRoundPreview();
        }
        if (_hud != null)
        {
            _hud.SetActive(false);
        }
        RectTransform resultCard = LagoonUI.Backplate(_platePrefab, _summaryText.rectTransform, "ResultCard",
            new Color32(188, 252, 235, 255), new Vector2(38f, 130f)).rectTransform;
        resultCard.anchoredPosition = Vector2.zero;
        _retryLabel.text = LocalizationManager.Text("game.retry");
        _lobbyLabel.text = LocalizationManager.Text("result.lobby");
        _summaryText.text = message;
        PopupMotion.Open(_resultPanel, _resultContent);
        if (boardView != null)
        {
            boardView.InputEnabled = false;
            boardView.FreezePresentation();
        }
    }

    /// <summary> 조작법과 현재 목표 진행도를 보드에 맞춰 표시합니다. </summary>
    private void UpdatePlayHint()
    {
        ObjectiveManager objective = _board.Objective;
        if (_resultText == null)
        {
            return;
        }
        if (_lastDestroyed == objective.TotalDestroyedBlocks)
        {
            return;
        }
        _lastDestroyed = objective.TotalDestroyedBlocks;
        StringBuilder hint = new StringBuilder(_playHint);
        if (_objectives != null)
        {
            foreach (ObjectiveData target in _objectives)
            {
                if (target.type == ObjectiveType.Score)
                {
                    hint.AppendLine();
                    hint.Append(LocalizationManager.Text("game.goal_score", Math.Min(objective.CurrentScore, target.count), target.count));
                }
                else if (target.type == ObjectiveType.CollectBlock)
                {
                    string name = target.targetId == "100-1" ? LocalizationManager.Text("game.block_red") : LocalizationManager.Text("game.block_id", target.targetId);
                    hint.AppendLine();
                    hint.Append(LocalizationManager.Text("game.goal_block", name,
                        Math.Min(objective.GetCollectedCount(target.targetId), target.count), target.count));
                }
            }
        }
        _resultText.text = hint.ToString();
    }

    /// <summary>배틀 시간 게이지에는 남은 틱 비율을 적용하고 숫자는 표시할 초가 바뀔 때 갱신한다.</summary>
    private void UpdateTimerUI()
    {
        if (_timerText == null || _board.Objective == null)
        {
            return;
        }

        int seconds = _board.Objective.RemainingSeconds;
        if (seconds < 0)
        {
            seconds = 0;
        }

        bool ending = _playerField != null && _elapsedFrames >= BattleSummonField.StopFrame;
        if (_battleHud != null)
        {
            _battleHud.SetTime(_board.Objective.RemainingTime / _board.Objective.TotalLimitTime, ending);
        }
        if (seconds != _lastDisplayedSeconds)
        {
            _lastDisplayedSeconds = seconds;
            int min = seconds / 60;
            int sec = seconds % 60;
            if (_battleHud == null)
            {
                _timerText.SetText(LocalizationManager.Text("game.timer"), min, sec);
            }
            else if (ending)
            {
                _timerText.SetText(LocalizationManager.Text("game.summon_end"), seconds);
            }
            else
            {
                _timerText.SetText(LocalizationManager.Text("battle.clock"), min, sec);
            }
        }
    }

    /// <summary>
    /// 현재 점수를 UI 텍스트에 반영합니다. 값이 변경될 때만 갱신합니다.
    /// </summary>
    private void UpdateScoreUI()
    {
        if (_scoreText == null || _board.Objective == null)
        {
            return;
        }

        int score = _board.Objective.CurrentScore;
        if (score != _lastDisplayedScore)
        {
            if (_battleHud != null && _lastDisplayedScore >= 0 && score > _lastDisplayedScore)
            {
                _battleHud.PlayScorePulse();
            }
            _lastDisplayedScore = score;
            string format = LocalizationManager.Text(_battleHud == null ? "game.score_label" : "common.number");
            _scoreText.SetText(format, score);
        }
    }

    /// <summary>
    /// 현재 화면 클릭 또는 터치가 유지되고 있는지 확인합니다.
    /// </summary>
    private bool IsPointerHeld()
    {
        if (Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            return true;
        }

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
        {
            return true;
        }
        return false;
    }

    /// <summary>처음 조작한 장치가 분리됐거나 그 장치에서 손을 뗀 시점을 확인한다.</summary>
    private bool HasReleasedPointer() =>
        _activePress != null && (!_activePress.device.added || !_activePress.isPressed || _activePress.wasReleasedThisFrame);

    /// <summary><paramref name="inactive"/> 동안 새 조작을 막되 이미 받은 좌표의 해제는 다음 논리 틱에 전달한다.</summary>
    private void UpdatePointer(bool inactive)
    {
        TouchControl touch = Touchscreen.current == null ? null : Touchscreen.current.primaryTouch;
        Mouse mouse = Mouse.current;
        bool touchDown = touch != null && touch.press.wasPressedThisFrame;
        bool mouseDown = mouse != null && mouse.leftButton.wasPressedThisFrame;

        // 앱이 멈춘 동안 해제 프레임 자체를 놓친 경우도 이전 조작을 먼저 끝낸다.
        if (HasReleasedPointer())
        {
            EndPointer();
        }
        if (inactive)
        {
            return;
        }
        if (_activePress == null)
        {
            if (touchDown && !_pause.ContainsTrigger(touch.position.ReadValue()))
            {
                _activePress = touch.press;
            }
            else if (!touchDown && mouseDown && !_pause.ContainsTrigger(mouse.position.ReadValue()))
            {
                _activePress = mouse.leftButton;
            }
            else
            {
                return;
            }
        }

        // 한 렌더 프레임 안에서 눌렀다 떼더라도 눌린 장치의 좌표를 해제보다 먼저 보낸다.
        if (_activePress.device is Touchscreen screen)
        {
            SelectBlock(screen.primaryTouch.position.ReadValue());
        }
        else if (_activePress.device is Mouse activeMouse)
        {
            SelectBlock(activeMouse.position.ReadValue());
        }
        if (!_activePress.isPressed)
        {
            EndPointer();
        }
    }

    /// <summary>전달한 좌표가 있을 때만 종료 입력을 한 번 등록한다.</summary>
    private void EndPointer()
    {
        if (_lastHoveredPos.HasValue)
        {
            _board.InputEnd();
        }
        _lastHoveredPos = null;
        _activePress = null;
    }

    /// <summary>화면 좌표 <paramref name="screenPosition"/> 아래에서 새로 진입한 내 블럭만 선택한다.</summary>
    private void SelectBlock(Vector2 screenPosition)
    {
        if (!boardView.InputEnabled || boardView.IsAnimating)
        {
            return;
        }
        if (_mainCamera == null)
        {
            _mainCamera = Camera.main;
            if (_mainCamera == null)
            {
                return;
            }
        }
        Vector2 worldPosition = _mainCamera.ScreenToWorldPoint(screenPosition);
        int hitCount = Physics2D.OverlapPoint(worldPosition, _noFilter, _hitBuffer);
        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = _hitBuffer[i];
            if (!hit.TryGetComponent(out PuzzleBlockCollider blockCollider))
            {
                continue;
            }
            PuzzleBlockView view = blockCollider.BlockView;
            if (view == null || !view.isActiveAndEnabled || view.BoardView != boardView || view.GridPos == _lastHoveredPos)
            {
                continue;
            }
            _lastHoveredPos = view.GridPos;
            _board.Input(view.GridPos);
            view.PlayClickAnimation();
            break;
        }
    }

    /// <summary>완주한 대전의 입력과 실제 보드 시드를 해당 퍼즐의 최신 기록에 저장한다.</summary>
    private bool SaveReplay()
    {
        if (_mode != GameMode.Battle || _board.State != BoardState.Finish)
        {
            return false;
        }
        GameSpec spec = StageInjection.Instance.GetGameSpec();
        if (spec == null)
        {
            Debug.LogError("[PuzzleGameController] GameSpec이 null이므로 리플레이를 저장할 수 없습니다.");
            return false;
        }

        ReplayData replayData = new ReplayData
        {
            formatVersion = ReplayData.CurrentFormatVersion,
            comboRuleVersion = ReplayData.CurrentComboRuleVersion,
            restoresBlockedLinks = spec.rule.puzzleType == PuzzleType.Link && !spec.UseLegacyLinkLayout,
            numericRuleVersion = ReplayData.CurrentNumericRuleVersion,
            mode = _mode,
            timeLimit = _board.Objective.TotalLimitTime,
            frameCount = _elapsedFrames,
            finalScore = _board.Objective.CurrentScore,
            puzzleType = spec.rule.puzzleType,
            ruleAddress = StageInjection.Instance.GetRuleAddress(),
            stageAddress = StageInjection.Instance.GetStageAddress(),
            stageJson = JsonUtility.ToJson(spec.stageData),
            ruleFingerprint = spec.RuleFingerprint,
            playerDefense = spec.PlayerDefense,
            opponentDefense = spec.OpponentDefense,
            recordId = Guid.NewGuid().ToString("N"),
            randomSeed = _board.Random.Seed,
            randomVersion = PuzzleRandom.CurrentVersion,
            inputs = _board.GetRecordedInputs(),
            inputEnds = _board.GetRecordedInputEnds(),
            recordedAt = DateTime.Now.ToString("o")
        };
        _defenseRules.WriteTo(replayData);

        if (_pivotSettings != null)
        {
            replayData.pivotSettings = _pivotSettings.CopyValidated();
        }
        if (_opponent != null)
        {
            // 서버가 같은 상대 기록으로 내 전장을 다시 계산할 수 있도록 상대를 내용 해시로 지정한다.
            replayData.opponentRecordId = _opponent.recordId;
            replayData.opponentInputHash = _opponent.ComputeInputHash();
        }
        if (_playerField != null)
        {
            replayData.hasDefenseResult = true;
            replayData.playerFieldResult = _playerField.Result;
            replayData.opponentFieldResult = _opponentField.Result;
            replayData.playerFieldSummons = _simulation.PlayerFieldSummons;
            replayData.opponentFieldSummons = _simulation.OpponentFieldSummons;
        }
        ServerProgress.Send("finish", replay: JsonUtility.ToJson(replayData));
        return true;
    }

    /// <summary> 컨트롤러가 생성한 피벗 표시를 정리합니다. </summary>
    private void OnDestroy()
    {
        if (_pivotSession != null)
        {
            _pivotSession.Dispose();
        }
        if (_pivotGaugeView != null)
        {
            _pivotGaugeView.Dispose();
        }
        if (_playerFieldView != null)
        {
            Destroy(_playerFieldView.gameObject);
        }
    }
}
