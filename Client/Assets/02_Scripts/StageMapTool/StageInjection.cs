using UnityEngine;
using Puzzle.Core;

/// <summary>
/// 게임 시작 시 필요한 스테이지 데이터와 규칙 정보를 관리하고 주입하는 클래스입니다.
/// 로비에서 결정된 스테이지 사양을 실제 게임 엔진(Model)에 전달하는 역할을 합니다.
/// </summary>
public class StageInjection
{
    #region Singleton
    private static StageInjection _instance;

    /// <summary>계정을 바꾸면 이전 방어선·상대·입장 제안을 포함한 대전 준비 정보를 비운다.</summary>
    internal static void ResetForAccount() => _instance = null;

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static StageInjection Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new StageInjection();
            }
            return _instance;
        }
    }
    #endregion

    /// <summary> 현재 구성된 게임 전체 사양서 </summary>
    private GameSpec _gameSpec;

    /// <summary> 마지막으로 사용된 규칙 에셋 주소 </summary>
    private string _ruleAddress;

    /// <summary> 마지막으로 사용된 스테이지 에셋 주소 </summary>
    private string _stageAddress;

    /// <summary> 상대방 리플레이 데이터 (null이면 리플레이 없음) </summary>
    private ReplayData _replayData;

    /// <summary>매칭 화면에서 공개한 상대 이름과 등급을 같은 상대와 재도전할 때까지 유지한다.</summary>
    internal string OpponentName { get; private set; }
    /// <summary>상대 프로필에 표시한 리그 등급이다.</summary>
    internal string OpponentRank { get; private set; }

    // 같은 판의 준비 실패 후 재시도에는 비용을 유지하고, 다른 사양이나 무료 재도전으로 넘기지 않는다.
    private GameSpec _pendingEntry;
    /// <summary>이번 신규 입장에만 사용하는 서버 매칭 제안 번호다.</summary>
    private string _offerId;
    private GameSpec _tutorialSpec;
    /// <summary>서버가 지정한 개인 기록 측정 판과 그 재도전만 허용한다.</summary>
    internal bool IsTutorial => _gameSpec != null && _gameSpec == _tutorialSpec;

    /// <summary>로비에서 준비한 판의 입장 비용을 확인하고 보드가 준비될 때 차감하도록 예약한다.</summary>
    internal bool TryRequestEntry()
    {
        SpendingCosts costs = SpendingCosts.Current;
        if (_gameSpec == null || costs == null || ServerProgress.RemainingLives(out _) < costs.EntryLives(IsTutorial))
        {
            return false;
        }
        _pendingEntry = _gameSpec;
        return true;
    }

    /// <summary>로비에서 예약한 판의 상대 <paramref name="opponent"/>를 서버에 보내고 <paramref name="paid"/>로 입장 비용 차감 여부를 전달한다.</summary>
    internal bool TryConfirmBattleEntry(ReplayData opponent, out bool paid)
    {
        paid = false;
        if (_pendingEntry == null || _pendingEntry != _gameSpec)
        {
            _pendingEntry = null;
            if (ServerProgress.CanRetry)
            {
                ServerProgress.Send("retry");
            }
            return true;
        }
        ulong cost = SpendingCosts.Current.EntryLives(IsTutorial);
        if (ServerProgress.RemainingLives(out _) < cost)
        {
            return false;
        }
        paid = cost > 0;
        ServerProgress.Send("enter", opponent: opponent == null ? null : opponent.ComputeInputHash(),
            offerId: _offerId);
        _offerId = null;
        _pendingEntry = null;
        return true;
    }

    /// <summary>
    /// 현재 보관 중인 게임 사양서 객체를 반환합니다.
    /// </summary>
    /// <returns>구성된 GameSpec 객체</returns>
    public GameSpec GetGameSpec()
    {
        return _gameSpec;
    }

    /// <summary>
    /// 지정된 규칙과 스테이지 에셋 주소로부터 데이터를 로드하여 게임 사양서(GameSpec)를 완성합니다.
    /// </summary>
    /// <param name="ruleAddress">Addressable 내 규칙 JSON 에셋 주소</param>
    /// <param name="stageAddress">Addressable 내 스테이지 JSON 에셋 주소</param>
    /// <summary>
    /// 마지막으로 사용된 규칙 에셋 주소를 반환합니다.
    /// </summary>
    /// <returns>규칙 에셋 주소</returns>
    public string GetRuleAddress() => _ruleAddress;

    /// <summary>
    /// 마지막으로 사용된 스테이지 에셋 주소를 반환합니다.
    /// </summary>
    /// <returns>스테이지 에셋 주소</returns>
    public string GetStageAddress() => _stageAddress;

    /// <summary>
    /// 상대방 리플레이 데이터를 설정합니다. GameScene 진입 시 ReplayController가 참조합니다.
    /// </summary>
    /// <param name="replayData">리플레이 데이터 (null이면 리플레이 없음)</param>
    public void SetReplayData(ReplayData replayData)
    {
        _replayData = replayData;
    }

    /// <summary>
    /// 설정된 상대방 리플레이 데이터를 반환합니다.
    /// </summary>
    /// <returns>리플레이 데이터 (없으면 null)</returns>
    public ReplayData GetReplayData()
    {
        return _replayData;
    }

    /// <summary>
    /// 지정된 규칙과 모드별 스테이지 번호로부터 게임 사양서를 완성합니다.
    /// </summary>
    /// <param name="ruleAddress">Addressable 내 규칙 JSON 에셋 주소</param>
    /// <param name="puzzleType">로드할 스테이지의 퍼즐 모드</param>
    /// <param name="stageId">로드할 스테이지 번호</param>
    /// <returns>사양서 생성 성공 여부</returns>
    public bool MakeGameSpec(string ruleAddress, PuzzleType puzzleType, int stageId)
    {
        string stageKey = StageStorage.GetResourceKey(puzzleType, stageId);
        _ruleAddress = ruleAddress;
        _stageAddress = stageKey;
        _gameSpec = new GameSpec();

        if (!TryLoadRule(ruleAddress, _gameSpec))
        {
            _gameSpec = null;
            return false;
        }

        if (!StageStorage.TryLoadStageJson(puzzleType, stageId, out string stageJson))
        {
            Debug.LogError($"[StageInjection] 스테이지 JSON 로드 실패: {stageKey}");
            _gameSpec = null;
            return false;
        }

        if (!TryApplyStageJson(stageKey, stageJson, _gameSpec))
        {
            _gameSpec = null;
            return false;
        }

        return true;
    }

    /// <summary>
    /// 지정된 규칙과 스테이지 에셋 주소로부터 데이터를 로드하여 게임 사양서를 완성합니다.
    /// </summary>
    /// <param name="ruleAddress">Addressable 내 규칙 JSON 에셋 주소</param>
    /// <param name="stageAddress">Addressable 내 스테이지 JSON 에셋 주소</param>
    /// <returns>사양서 생성 성공 여부</returns>
    public bool MakeGameSpec(string ruleAddress, string stageAddress, GameMode mode = GameMode.Stage)
    {
        _ruleAddress = ruleAddress;
        _stageAddress = stageAddress;
        if (!TryBuildRuleSpec(ruleAddress, stageAddress, mode, null, out _gameSpec))
        {
            _gameSpec = null;
            return false;
        }
        _replayData = null;
        return true;
    }

    /// <summary><paramref name="ruleAddress"/>와 <paramref name="stageAddress"/>로 <paramref name="mode"/>의 <paramref name="spec"/>을 만든다.
    /// 상대 <paramref name="record"/>가 있으면 저장된 맵을 사용하고 규칙 지문을 확인한다.</summary>
    internal static bool TryBuildRuleSpec(string ruleAddress, string stageAddress, GameMode mode, ReplayData record, out GameSpec spec)
    {
        spec = new GameSpec { mode = mode };
        string stageJson = record == null ? null : record.stageJson;
        if (string.IsNullOrEmpty(stageJson))
        {
            TextAsset stageAsset = AssetManager.Instance.LoadAsset<TextAsset>(stageAddress);
            if (stageAsset == null)
            {
                Debug.LogError($"[StageInjection] 스테이지 에셋 로드 실패: {stageAddress}");
                spec = null;
                return false;
            }
            stageJson = stageAsset.text;
        }
        if (!TryResolveStage(stageAddress, stageJson, out spec.stageData, requireCells: mode == GameMode.Battle))
        {
            spec = null;
            return false;
        }
        // 1. 규칙(Rule) 데이터 로드 및 파싱
        TextAsset ruleAsset = AssetManager.Instance.LoadAsset<TextAsset>(ruleAddress);
        if (ruleAsset != null)
        {
            GameRuleContainer ruleContainer;
            try
            {
                ruleContainer = JsonUtility.FromJson<GameRuleContainer>(ruleAsset.text);
            }
            catch (System.ArgumentException exception)
            {
                Debug.LogError($"[StageInjection] 규칙 JSON 파싱 실패: {ruleAddress} / {exception.Message}");
                spec = null;
                return false;
            }
            if (ruleContainer == null)
            {
                Debug.LogError($"[StageInjection] 규칙 JSON 파싱 실패: {ruleAddress}");
                spec = null;
                return false;
            }
            if (!ObjectiveManager.IsValidTimeLimit(ruleContainer.rule.timeLimit))
            {
                Debug.LogError($"[StageInjection] 제한 시간 범위가 잘못되었습니다: {ruleAddress} / {ruleContainer.rule.timeLimit}");
                spec = null;
                return false;
            }
            spec.rule = ruleContainer.rule;
            spec.blocks = ruleContainer.blocks;
            spec.pivotSettings = ruleContainer.pivotSettings;
            if (mode == GameMode.Battle)
            {
                if (!spec.HasOnlyBasicBattleBlocks())
                {
                    Debug.LogError($"[StageInjection] 대전에는 기본 블럭만 사용할 수 있습니다: {ruleAddress} / {stageAddress}");
                    spec = null;
                    return false;
                }
                if (spec.pivotSettings == null)
                {
                    Debug.LogError($"[StageInjection] 대전 피벗 설정이 없습니다: {ruleAddress} / pivotSettings");
                    spec = null;
                    return false;
                }
                try
                {
                    spec.pivotSettings = spec.pivotSettings.CopyValidated();
                    spec.RuleFingerprint = GameDataVersion.BattleFingerprint(ruleAsset.text, stageJson);
                    if (record != null && !string.IsNullOrEmpty(record.ruleFingerprint) && record.ruleFingerprint != spec.RuleFingerprint)
                    {
                        // 구형 서버가 보낸 상대의 기존 Unity 지문만 이전 방식으로 확인한다. 새 기록에는 공용 지문을 쓴다.
                        if (record.ruleFingerprint.Length != 32 || record.ruleFingerprint != Hash128.Compute(JsonUtility.ToJson(ruleContainer)).ToString())
                        {
                            spec = null;
                            return false;
                        }
                    }
                }
                catch (System.ArgumentOutOfRangeException exception)
                {
                    Debug.LogError($"[StageInjection] 대전 피벗 설정 오류: {ruleAddress} / {exception.Message}");
                    spec = null;
                    return false;
                }
            }
        }
        else
        {
            Debug.LogError($"[StageInjection] 규칙 에셋 로드 실패: {ruleAddress}");
            spec = null;
            return false;
        }

        return true;
    }

    /// <summary><paramref name="snapshot"/>이 있으면 기록 당시 맵을, 없으면 <paramref name="address"/>의 맵을 읽어 <paramref name="stage"/>에 담는다.</summary>
    /// <remarks><paramref name="requireCells"/>가 참이면 빈 맵으로 대전을 시작하거나 재생할 수 없다.</remarks>
    internal static bool TryResolveStage(string address, string snapshot, out StageData stage, bool requireCells = true)
    {
        stage = null;
        if (string.IsNullOrEmpty(snapshot))
        {
            TextAsset asset = AssetManager.Instance.LoadAsset<TextAsset>(address);
            if (asset == null)
            {
                Debug.LogError($"[StageInjection] 스테이지 에셋 로드 실패: {address}");
                return false;
            }
            snapshot = asset.text;
        }
        try
        {
            stage = JsonUtility.FromJson<StageData>(snapshot);
        }
        catch (System.ArgumentException exception)
        {
            Debug.LogWarning($"[StageInjection] 스테이지를 읽지 못했습니다: {address} / {exception.Message}");
            return false;
        }
        if (stage == null || !stage.HasValidCoordinates() || (requireCells && stage.cells.Count == 0))
        {
            Debug.LogWarning($"[StageInjection] 스테이지 셀 데이터가 잘못되었습니다: {address}");
            stage = null;
            return false;
        }
        return true;
    }

    /// <summary>튜토리얼 <paramref name="mode"/>에 대응하는 퍼즐 규칙 주소를 반환한다.</summary>
    internal static string TutorialRule(PuzzleType mode) => mode switch
    {
        PuzzleType.TapMatch => "TapMatchRule",
        PuzzleType.ThreeMatch => "ThreeMatchRule",
        PuzzleType.Link => "LinkMatchRule",
        _ => null
    };

    /// <summary>선조회 번호 <paramref name="offerId"/>, 상대 <paramref name="opponent"/>와 경기 사양 <paramref name="spec"/>을 게임 씬에 전달한다.
    /// <paramref name="name"/>과 <paramref name="rank"/>는 결과 화면용이며 기록에는 저장하지 않는다.</summary>
    internal void SetPreparedBattle(ReplayData opponent, GameSpec spec, string name, string rank, string offerId)
    {
        _offerId = offerId;
        OpponentName = name;
        OpponentRank = rank;
        _tutorialSpec = opponent == null ? spec : null;
        _ruleAddress = opponent == null ? TutorialRule(spec.rule.puzzleType) : opponent.ruleAddress;
        _stageAddress = opponent == null ? "Stage" : opponent.stageAddress;
        _gameSpec = spec;
        _replayData = opponent;
    }

    /// <summary>
    /// 저장하지 않은 편집 중 스테이지 데이터를 메모리에서 직접 주입해 게임 사양서를 완성합니다.
    /// 맵 툴의 "맵 시작해보기"에서 파일 저장 없이 현재 편집 맵을 즉시 플레이할 때 사용합니다.
    /// </summary>
    /// <param name="ruleAddress">Addressable 내 규칙 JSON 에셋 주소</param>
    /// <param name="stageAddress">이 맵이 저장될/저장된 스테이지 슬롯의 리소스 키(리플레이 재로드용)</param>
    /// <param name="stageData">정규화 완료된 스테이지 데이터(메모리)</param>
    /// <returns>사양서 생성 성공 여부</returns>
    public bool MakeGameSpecFromData(string ruleAddress, string stageAddress, StageData stageData)
    {
        if (stageData == null)
        {
            Debug.LogError("[StageInjection] 주입할 스테이지 데이터가 없습니다.");
            return false;
        }

        _ruleAddress = ruleAddress;
        // 메모리 주입이지만, 리플레이가 동일 슬롯의 맵을 다시 찾을 수 있도록 슬롯 주소를 보관한다.
        _stageAddress = stageAddress;
        _gameSpec = new GameSpec();

        if (!TryLoadRule(ruleAddress, _gameSpec))
        {
            _gameSpec = null;
            return false;
        }

        if (stageData.cells == null || stageData.cells.Count == 0)
        {
            Debug.LogError("[StageInjection] 스테이지 셀 데이터가 비어 있습니다.");
            _gameSpec = null;
            return false;
        }

        _gameSpec.stageData = stageData;
        return true;
    }

    /// <summary>
    /// 규칙 JSON 에셋을 로드하여 게임 사양서에 적용합니다.
    /// </summary>
    /// <param name="ruleAddress">Addressable 내 규칙 JSON 에셋 주소</param>
    /// <param name="gameSpec">규칙 데이터를 적용할 게임 사양서</param>
    /// <returns>규칙 로드 및 파싱 성공 여부</returns>
    private bool TryLoadRule(string ruleAddress, GameSpec gameSpec)
    {
        TextAsset ruleAsset = AssetManager.Instance.LoadAsset<TextAsset>(ruleAddress);
        if (ruleAsset == null)
        {
            Debug.LogError($"[StageInjection] 규칙 에셋 로드 실패: {ruleAddress}");
            return false;
        }

        GameRuleContainer ruleContainer = JsonUtility.FromJson<GameRuleContainer>(ruleAsset.text);
        if (ruleContainer == null)
        {
            Debug.LogError($"[StageInjection] 규칙 JSON 파싱 실패: {ruleAddress}");
            return false;
        }

        gameSpec.rule = ruleContainer.rule;
        gameSpec.blocks = ruleContainer.blocks;
        return true;
    }

    /// <summary>
    /// 기존 Addressable 스테이지 에셋을 로드하여 게임 사양서에 적용합니다.
    /// </summary>
    /// <param name="stageAddress">Addressable 내 스테이지 JSON 에셋 주소</param>
    /// <param name="gameSpec">스테이지 데이터를 적용할 게임 사양서</param>
    /// <returns>스테이지 로드 및 파싱 성공 여부</returns>
    private bool TryLoadLegacyStage(string stageAddress, GameSpec gameSpec)
    {
        TextAsset stageAsset = AssetManager.Instance.LoadAsset<TextAsset>(stageAddress);
        if (stageAsset != null)
        {
            return TryApplyStageJson(stageAddress, stageAsset.text, gameSpec);
        }

        Debug.LogError($"[StageInjection] 스테이지 에셋 로드 실패: {stageAddress}");
        return false;
    }

    /// <summary>
    /// 스테이지 JSON 문자열을 파싱하여 게임 사양서에 적용합니다.
    /// </summary>
    /// <param name="stageKey">로그에 표시할 스테이지 식별자</param>
    /// <param name="stageJson">파싱할 스테이지 JSON 문자열</param>
    /// <param name="gameSpec">스테이지 데이터를 적용할 게임 사양서</param>
    /// <returns>스테이지 파싱 및 검증 성공 여부</returns>
    private bool TryApplyStageJson(string stageKey, string stageJson, GameSpec gameSpec)
    {
        gameSpec.stageData = JsonUtility.FromJson<StageData>(stageJson);
        if (gameSpec.stageData == null)
        {
            Debug.LogError($"[StageInjection] 스테이지 JSON 파싱 실패: {stageKey}");
            return false;
        }

        if (gameSpec.stageData.cells == null || gameSpec.stageData.cells.Count == 0)
        {
            Debug.LogError($"[StageInjection] 스테이지 셀 데이터가 비어 있습니다: {stageKey}");
            return false;
        }

        return true;
    }
}
