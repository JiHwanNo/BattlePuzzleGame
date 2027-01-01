using System.Collections.Generic;
using Puzzle.Core;
using Battle.Pivot;
using UnityEngine;
using TMPro;

/// <summary>
/// 상대방의 리플레이 데이터를 기반으로 보드를 자동 재생하는 컨트롤러입니다.
/// 입력 주입과 판정은 <see cref="ReplayRunner"/>가 맡고, 이 컨트롤러는 그 결과를 화면에 그리기만 합니다.
/// </summary>
public class ReplayController : MonoBehaviour
{
    [Header("View References")]
    /// <summary> 리플레이 보드를 그리는 뷰 객체 </summary>
    public PuzzleBoardView replayBoardView;

    [Header("배치 설정")]
    /// <summary> 카메라 뷰포트 기준 리플레이 보드의 축소 비율 (0~1) </summary>
    [Range(0.1f, 0.5f)]
    public float viewScale = 0.3f;

    /// <summary> 화면 가장자리로부터의 여백 (월드 단위) </summary>
    public float margin = 0.3f;

    /// <summary> 기록의 입력을 주입하고 보드와 피벗을 진행하는 Unity 비의존 재생기입니다. </summary>
    private ReplayRunner _runner;

    /// <summary> 재생기가 진행하는 퍼즐 보드 모델이며 화면 표시에만 읽습니다. </summary>
    private IPuzzleBoard _board;

    /// <summary> 재생기가 진행하는 상대 보드의 피벗 세션이며 화면 표시에만 읽습니다. </summary>
    private BattlePivotSession _pivotSession;

    /// <summary> 재생할 리플레이 데이터 </summary>
    private ReplayData _replayData;

    /// <summary> 초기화 완료 여부 </summary>
    private bool _isInitialized = false;
    /// <summary> 기록 불일치를 한 번만 알리기 위한 표시입니다. </summary>
    private bool _completionReported;
    /// <summary> 기록 재생을 끝냈는지 여부입니다. </summary>
    private bool IsReplayComplete => _runner != null && _runner.IsComplete;
    /// <summary> 기록된 종료 틱과 점수가 실제 재생 결과와 일치하는지 여부입니다. </summary>
    private bool IsResultValid => _runner != null && _runner.ResultValid;
    /// <summary> 리플레이 보드의 남은 시간과 재생 상태를 표시합니다. </summary>
    [SerializeField] private TMP_Text _statusText;
    private bool _compactBattlePreview;
    [SerializeField] private BattleReplayPreview _previewPrefab;
    private BattleReplayPreview _battlePreview;
    /// <summary> 리플레이 안내 문구를 결정하는 표시 상태입니다. </summary>
    private enum ReplayStatusState
    {
        /// <summary> 아직 표시하지 않은 상태입니다. </summary>
        None,
        /// <summary> 초기화하지 못한 상태입니다. </summary>
        Failed,
        /// <summary> 입력을 재생 중인 상태입니다. </summary>
        Playing,
        /// <summary> 입력을 모두 소비하고 종료를 기다리는 상태입니다. </summary>
        Waiting,
        /// <summary> 이전 형식의 기록 재생을 마친 상태입니다. </summary>
        LegacyComplete,
        /// <summary> 기록 검증을 통과하고 재생을 마친 상태입니다. </summary>
        Complete,
        /// <summary> 기록된 결과와 재생 결과가 다른 상태입니다. </summary>
        Mismatch
    }

    /// <summary> 마지막으로 표시한 재생 상태입니다. </summary>
    private ReplayStatusState _lastStatusState;
    /// <summary> 마지막으로 표시한 남은 초입니다. </summary>
    private int _lastStatusSeconds;
    /// <summary> 마지막으로 표시한 점수입니다. </summary>
    private int _lastStatusScore;
    /// <summary> 마지막으로 표시한 피벗 백분율이며 -1은 미표시입니다. </summary>
    private int _lastPivotPercent;
    /// <summary> 마지막으로 표시한 피벗 활성 여부입니다. </summary>
    private bool _lastPivotActive;
    /// <summary> 메인 게임에서 공동 틱 진행을 시작할 수 있는지 여부입니다. </summary>
    public bool IsInitialized => _isInitialized;
    /// <summary>초기화된 상대 재생기를 공통 틱을 진행하는 경기 시뮬레이션에 제공합니다.</summary>
    internal ReplayRunner Runner => _runner;
    /// <summary> 종료 점수를 비교할 수 있는 완주 기록인지 여부입니다. </summary>
    public bool HasValidResult => IsReplayComplete && IsResultValid;
    /// <summary> 재생 중인 기록이 현재 플레이어와 동일한 대전 점수 조건인지 확인합니다. </summary>
    /// <param name="settings">플레이어에게 적용된 피벗 설정</param>
    /// <returns>현재 콤보 및 피벗 규칙과 같으면 true</returns>
    public bool HasCompatibleBattleRules(PivotSettings settings)
    {
        if (_replayData == null)
        {
            return false;
        }
        PuzzleType puzzleType = _board switch
        {
            LinkPuzzleBoard => PuzzleType.Link,
            TapMatchPuzzleBoard => PuzzleType.TapMatch,
            _ => PuzzleType.ThreeMatch
        };
        return _replayData.HasCompatibleBattleRules(settings, puzzleType);
    }
    /// <summary> 현재 리플레이 점수입니다. </summary>
    public int CurrentScore
    {
        get
        {
            if (_board == null || _board.Objective == null)
            {
                return 0;
            }
            return _board.Objective.CurrentScore;
        }
    }

    /// <summary><paramref name="replayData"/>를 <paramref name="prepared"/>의 규칙 또는 저장된 규칙으로 재생하고,
    /// <paramref name="compactBattlePreview"/>이면 대전용 미리보기와 점수 한 줄을 표시한다.</summary>
    public void Initialize(ReplayData replayData, GameSpec prepared = null, bool compactBattlePreview = false)
    {
        _compactBattlePreview = compactBattlePreview;
        if (_battlePreview != null)
        {
            _battlePreview.Dispose();
            _battlePreview = null;
        }
        if (_runner != null)
        {
            _runner.Dispose();
            _runner = null;
        }
        _board = null;
        _pivotSession = null;
        _replayData = replayData;
        _isInitialized = false;
        _completionReported = false;
        _lastStatusState = ReplayStatusState.None;
        if (_compactBattlePreview && _statusText != null && replayData != null)
        {
            _battlePreview = Instantiate(_previewPrefab, _statusText.transform.parent, false);
            _battlePreview.Initialize(_statusText);
            _statusText.gameObject.SetActive(false);
        }
        if (_compactBattlePreview && (_battlePreview == null || replayBoardView == null))
        {
            Debug.LogError("[ReplayController] 상대 보드 또는 미리보기 표시 영역이 없습니다.");
            return;
        }
        if (replayData == null || replayData.inputs == null || replayData.inputEnds == null)
        {
            Debug.LogError("[ReplayController] 리플레이 입력 데이터가 없습니다.");
            return;
        }

        // 준비된 대전 사양이 있으면 그 규칙을, 없으면 기록의 주소에서 규칙과 스테이지를 복원한다.
        RuleData rule;
        List<BlockData> blocks;
        StageData stageData;
        if (prepared != null)
        {
            rule = prepared.rule;
            blocks = prepared.blocks;
            stageData = prepared.stageData;
        }
        else
        {
            TextAsset ruleAsset = AssetManager.Instance.LoadAsset<TextAsset>(replayData.ruleAddress);
            if (ruleAsset == null)
            {
                Debug.LogError($"[ReplayController] 규칙 에셋 로드 실패: {replayData.ruleAddress}");
                return;
            }
            GameRuleContainer rules = JsonUtility.FromJson<GameRuleContainer>(ruleAsset.text);
            if (rules == null || !StageInjection.TryResolveStage(replayData.stageAddress, replayData.stageJson, out stageData))
            {
                Debug.LogError("[ReplayController] 기록의 규칙 또는 스테이지를 복원하지 못했습니다.");
                return;
            }
            rule = rules.rule;
            blocks = rules.blocks;
        }

        // 시드·구형 규칙 적용과 보드·피벗 생성은 서버 검증과 같은 재생기가 맡는다.
        GameSpec replaySpec = ReplayRunner.BuildSpec(replayData, rule, blocks, stageData);
        if (replaySpec.mode == GameMode.Battle && !replaySpec.HasOnlyBasicBattleBlocks())
        {
            Debug.LogError("[ReplayController] 대전 기록에 기본 블럭 외의 데이터가 있습니다.");
            return;
        }
        _runner = ReplayRunner.TryCreate(replayData, replaySpec, out string error);
        if (_runner == null)
        {
            Debug.LogError($"[ReplayController] {error}");
            return;
        }
        _board = _runner.Board;
        _pivotSession = _runner.Pivot;

        // 뷰에 보드 그리기 (카메라 정렬 스킵, 보드 모양 직접 전달)
        if (replayBoardView != null)
        {
            replayBoardView.InputEnabled = false;
            replayBoardView.skipCameraAlign = true;
            replayBoardView.DrawBoard(_board, replaySpec.rule.boardShape);
            if (_battlePreview != null)
            {
                _battlePreview.ShowBoard(replayBoardView);
            }
            else if (!_compactBattlePreview)
            {
                AlignToTopRight();
            }
        }

        _isInitialized = true;
        int inputCount = _replayData.inputs != null ? _replayData.inputs.Count : 0;
        int inputEndCount = _replayData.inputEnds != null ? _replayData.inputEnds.Count : 0;
        Debug.Log($"[ReplayController] 리플레이 재생 시작 (입력 {inputCount}개, 입력종료 {inputEndCount}개)");
    }

    /// <summary>
    /// 메인 카메라 기준 우측 상단에 리플레이 보드를 축소 배치합니다.
    /// </summary>
    private void AlignToTopRight()
    {
        Camera cam = Camera.main;
        if (cam == null || _board == null)
        {
            return;
        }

        // 리플레이 보드뷰의 스케일 설정
        replayBoardView.transform.localScale = Vector3.one * viewScale;

        // 카메라 뷰 영역 계산
        float camHeight = cam.orthographicSize * 2f;
        float camWidth = camHeight * cam.aspect;

        // 리플레이 보드의 실제 월드 크기 (축소 적용)
        float boardWorldWidth = _board.Width * replayBoardView.cellSize * viewScale;
        float boardWorldHeight = _board.Height * replayBoardView.cellSize * viewScale;

        // 우측 상단 위치 계산 (카메라 중심 기준)
        float posX = (camWidth / 2f) - (boardWorldWidth / 2f) - margin;
        float posY = (camHeight / 2f) - (boardWorldHeight / 2f) - margin;

        replayBoardView.transform.position = new Vector3(posX, posY, 0f);
    }

    /// <summary>경기 시뮬레이션이 재생기를 한 틱 진행한 뒤 호출해 불일치를 한 번 알리고 보이지 않는 보드의 연출 요청을 비운다.</summary>
    internal void OnFrameAdvanced()
    {
        if (!_isInitialized || _runner == null)
        {
            return;
        }
        if (_runner.IsComplete && !_completionReported)
        {
            _completionReported = true;
            bool hasEndFrame = _replayData.formatVersion == ReplayData.CurrentFormatVersion;
            if (hasEndFrame && !_runner.ResultValid)
            {
                Debug.LogError("[ReplayController] 기록된 종료 틱 또는 점수와 재생 결과가 다릅니다.");
            }
        }
        if (replayBoardView == null && (_runner.IsComplete || _runner.Frame % GameSpec.LogicFramesPerSecond == 0))
        {
            // 퍼즐 뷰가 연결되지 않은 재생에서는 연출 요청을 매초와 종료 시점에 비운다.
            _board.FetchActions();
        }
    }

    /// <summary> 논리 판정과 독립적으로 리플레이 상태를 화면에 표시합니다. </summary>
    private void Update()
    {
        if (_statusText == null)
        {
            return;
        }
        _statusText.gameObject.SetActive(_replayData != null && !_compactBattlePreview);
        if (_replayData == null)
        {
            return;
        }

        if (_compactBattlePreview)
        {
            if (_battlePreview != null)
            {
                _battlePreview.UpdateSafeArea();
                UpdateBattleScore(_battlePreview.Status);
            }
            return;
        }
        UpdateStatusPosition();
        ReplayStatusState statusState;
        int seconds = -1;
        if (!_isInitialized)
        {
            statusState = ReplayStatusState.Failed;
        }
        else if (IsReplayComplete)
        {
            statusState = _replayData.formatVersion == 0 ? ReplayStatusState.LegacyComplete :
                (IsResultValid ? ReplayStatusState.Complete : ReplayStatusState.Mismatch);
        }
        else
        {
            seconds = _board.Objective.RemainingSeconds;
            bool waiting = !_runner.HasPendingInputs;
            statusState = waiting ? ReplayStatusState.Waiting : ReplayStatusState.Playing;
        }
        int score = CurrentScore;
        int pivotPercent = -1;
        bool pivotActive = false;
        if (_isInitialized && !IsReplayComplete && _pivotSession != null && _pivotSession.Mode.IsEnabled)
        {
            PivotMode pivot = _pivotSession.Mode;
            pivotPercent = pivot.GaugePercent;
            pivotActive = pivot.IsActive;
        }
        // 표시값이 같으면 문자열 생성 자체를 건너뛰어 매 렌더 프레임의 할당을 막습니다.
        if (_lastStatusState == statusState && _lastStatusSeconds == seconds && _lastStatusScore == score &&
            _lastPivotPercent == pivotPercent && _lastPivotActive == pivotActive)
        {
            return;
        }
        _lastStatusState = statusState;
        _lastStatusSeconds = seconds;
        _lastStatusScore = score;
        _lastPivotPercent = pivotPercent;
        _lastPivotActive = pivotActive;

        string status;
        switch (statusState)
        {
            case ReplayStatusState.Failed:
                status = LocalizationManager.Text("replay.failed");
                break;
            case ReplayStatusState.LegacyComplete:
                status = LocalizationManager.Text("replay.legacy_done");
                break;
            case ReplayStatusState.Complete:
                status = LocalizationManager.Text("replay.done");
                break;
            case ReplayStatusState.Mismatch:
                status = LocalizationManager.Text("replay.mismatch");
                break;
            default:
                string label = statusState == ReplayStatusState.Waiting ? LocalizationManager.Text("replay.no_input") : LocalizationManager.Text("replay.playing");
                status = LocalizationManager.Text("replay.status_time", label, seconds / 60, seconds % 60);
                break;
        }
        bool needsAttention = statusState == ReplayStatusState.Failed || statusState == ReplayStatusState.Mismatch;
        _statusText.color = needsAttention ? new Color32(255, 222, 132, 255) : new Color32(217, 255, 248, 255);
        string text = LocalizationManager.Text("replay.summary", status, score);
        if (pivotPercent >= 0)
        {
            string pivotState = pivotActive ? LocalizationManager.Text("replay.pivot_mode") : LocalizationManager.Text("replay.pivot_charge");
            text = LocalizationManager.Text("common.two_lines", text,
                LocalizationManager.Text("replay.pivot", pivotState, pivotPercent));
        }
        _statusText.text = text;
    }

    /// <summary><paramref name="status"/>에 대전 중 상대 점수를 한 줄로 표시하고, 재생이나 결과 비교가 실패하면 원인을 표시한다.</summary>
    private void UpdateBattleScore(TMP_Text status)
    {
        ReplayStatusState state = ReplayStatusState.Playing;
        if (!_isInitialized)
        {
            state = ReplayStatusState.Failed;
        }
        else if (IsReplayComplete && !IsResultValid)
        {
            state = ReplayStatusState.Mismatch;
        }
        int score = CurrentScore;
        if (_lastStatusState == state && _lastStatusScore == score)
        {
            return;
        }
        _lastStatusState = state;
        _lastStatusScore = score;
        if (state == ReplayStatusState.Playing)
        {
            status.color = new Color32(189, 194, 195, 255);
            status.text = LocalizationManager.Text("replay.opponent_score", score);
        }
        else
        {
            status.color = new Color32(255, 222, 132, 255);
            status.text = state == ReplayStatusState.Failed ? LocalizationManager.Text("replay.play_failed") : LocalizationManager.Text("replay.opponent_mismatch");
        }
    }

    /// <summary>대전 상대의 컬러 퍼즐 미리보기를 전장 최상단의 <paramref name="host"/>에 연결한다.</summary>
    internal void AttachBattlePreview(RectTransform host)
    {
        if (_battlePreview != null && host != null)
        {
            _battlePreview.Attach(host);
        }
    }

    /// <summary>결과창이 열린 뒤 상대 화면과 점수 표시를 마지막 상태로 고정한다.</summary>
    internal void FreezeRoundPreview()
    {
        if (replayBoardView != null)
        {
            replayBoardView.FreezePresentation();
        }
        if (_battlePreview != null)
        {
            UpdateBattleScore(_battlePreview.Status);
            _battlePreview.Freeze();
        }
        enabled = false;
    }

    /// <summary>완료 또는 준비 실패한 경기의 상대 보드와 전용 렌더링 카메라를 정리한다.</summary>
    internal void HideRoundPreview()
    {
        if (_battlePreview != null)
        {
            _battlePreview.Dispose();
            _battlePreview = null;
        }
        if (replayBoardView != null)
        {
            replayBoardView.gameObject.SetActive(false);
        }
    }

    /// <summary> 컨트롤러 제거 시 상대 보드의 피벗 효과 구독을 정리합니다. </summary>
    private void OnDestroy()
    {
        if (_battlePreview != null)
        {
            _battlePreview.Dispose();
        }
        if (_runner != null)
        {
            _runner.Dispose();
        }
    }

    /// <summary> 화면 비율에 관계없이 상태 텍스트를 작은 보드 바로 아래에 배치합니다. </summary>
    private void UpdateStatusPosition()
    {
        if (_board == null || replayBoardView == null || Camera.main == null)
        {
            return;
        }
        RectTransform parent = _statusText.rectTransform.parent as RectTransform;
        Canvas canvas = _statusText.canvas;
        if (parent == null || canvas == null)
        {
            return;
        }
        float halfHeight = (_board.Height + 0.5f) * replayBoardView.cellSize * viewScale * 0.5f;
        Vector3 world = replayBoardView.transform.position - Vector3.up * (halfHeight + margin);
        Vector2 screen = Camera.main.WorldToScreenPoint(world);
        Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCamera, out Vector2 local))
        {
            RectTransform status = _statusText.rectTransform;
            float halfWidth = status.rect.width * 0.5f;
            float x = Mathf.Clamp(local.x, parent.rect.xMin + halfWidth, parent.rect.xMax - halfWidth);
            status.localPosition = new Vector3(x, local.y - 6f, 0f);
        }
    }

}
