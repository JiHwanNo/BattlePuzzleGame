using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>서버 빌드에 포함된 클라이언트 공용 규칙을 읽어 새 계정과 경기 재검증에 사용한다.</summary>
internal sealed class GameRules : IDisposable
{
    internal static readonly JsonSerializerOptions Fields = new JsonSerializerOptions
    {
        IncludeFields = true,
        IgnoreReadOnlyProperties = true,
        Converters = { new StoredGrantConverter() }
    };

    internal LobbyStageRules Stages { get; }
    /// <summary>서버가 읽은 게임 데이터 XML의 버전 값이며 클라이언트가 보낸 값과 대조한다.</summary>
    internal string DataVersion { get; }
    private readonly string _previousReplayVersion;

    /// <summary>저장된 대전의 <paramref name="version"/>에만 로비 웨이브 판정 변경 전의 동일한 XML도 허용한다.</summary>
    internal bool SupportsReplayVersion(string version) => version == DataVersion || version == _previousReplayVersion;
    private readonly BattleScoreRules _scoring;
    private readonly Dictionary<string, string> _rules = new Dictionary<string, string>();
    private readonly Dictionary<string, string> _fingerprints = new Dictionary<string, string>();
    private readonly string _stage;
    private readonly Lazy<LocalBattleMatches> _matches;
    /// <summary>첫 일반 매칭 때 연습 상대를 한 번 생성하고 서버 세션 동안 재사용한다.</summary>
    internal LocalBattleMatches Matches => _matches.Value;

    /// <summary>매칭이 시작된 경우에만 초기화한 <paramref name="uid"/>의 추첨 순서를 폐기한다.</summary>
    internal void ForgetRotation(string uid)
    {
        if (_matches.IsValueCreated)
        {
            _matches.Value.Forget(uid);
        }
    }
    // UID별 검증본은 용량 한도 안에서만 보관하고 누락되거나 내용이 바뀌면 다시 재생한다.
    private readonly MemoryCache _validatedRecords = new MemoryCache(new MemoryCacheOptions { SizeLimit = 8 * 1024 * 1024 });

    /// <summary>테스트 서버와 Unity에 적용되는 XML과 퍼즐 사양을 한 번 읽는다.</summary>
    public GameRules()
    {
        if (!LobbyUnit.TryInitialize(Read("LobbyUnitCatalog.xml"), out string message) ||
            !LobbyStageRules.TryParse(Read("LobbyStageRules.xml"), out LobbyStageRules stages, out message) ||
            !SpendingCosts.TryParse(Read("SpendingCosts.xml"), out SpendingCosts costs, out message) ||
            !BattleScoreRules.TryParse(Read("BattleScoreRules.xml"), out BattleScoreRules scoring, out message))
        {
            throw new InvalidDataException(message);
        }
        for (int index = 1; index <= stages.StageCount; index++)
        {
            foreach (LobbyStageRules.IdleReward reward in stages.GetStage(index).IdleRewards)
            {
                string? unitKey = reward.UnitKey;
                if (unitKey != null && !LobbyUnit.TryGetById(unitKey, out _))
                {
                    throw new InvalidDataException($"방치형 보상의 카드 ID가 잘못되었습니다. {unitKey}");
                }
            }
        }
        Stages = stages;
        string[] texts = GameDataVersion.Names.Select(name => Read(name + ".xml")).ToArray();
        DataVersion = GameDataVersion.Compute(texts);
        _previousReplayVersion = GameDataVersion.PreviousReplayVersion(texts);
        _scoring = scoring;
        costs.Apply();
        _stage = Read("Stage.json");
        foreach (string key in new[] { "ThreeMatchRule", "LinkMatchRule", "TapMatchRule" })
        {
            string rule = Read(key + ".json");
            _rules.Add(key, rule);
            _fingerprints.Add(key, GameDataVersion.BattleFingerprint(rule, _stage));
        }
        _matches = new Lazy<LocalBattleMatches>(() => new LocalBattleMatches(this, _rules.Keys, _stage, _scoring.Defense));
    }

    /// <summary>빌드에 포함된 고정 규칙 <paramref name="name"/>을 읽는다.</summary>
    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Rules", name));

    /// <summary>문자열 <paramref name="json"/>에서 완주한 퍼즐 기록을 검사한다.</summary>
    internal static ReplayData Parse(string json)
    {
        ReplayData? record = JsonSerializer.Deserialize<ReplayData>(json, Fields);
        if (record == null || !record.IsCompleteBattleRecord() || record.frameCount != GameSpec.BattleFrameCount ||
            record.RecordedPuzzleType == PuzzleType.None || record.inputs.Count > 90000 || record.inputEnds.Count > 90000)
        {
            throw new InvalidDataException("기록 형식 오류");
        }
        return record;
    }

    /// <summary>기록 <paramref name="record"/>에 들어 있는 임의의 규칙 대신 서버의 대전 사양을 사용한다.</summary>
    internal GameSpec Build(ReplayData record)
    {
        if (!_rules.TryGetValue(record.ruleAddress, out string? rule) || record.stageAddress != "Stage")
        {
            throw new InvalidDataException("등록되지 않은 규칙");
        }
        GameRuleContainer data = JsonSerializer.Deserialize<GameRuleContainer>(rule, Fields)!;
        StageData stage = JsonSerializer.Deserialize<StageData>(_stage, Fields)!;
        GameSpec spec = ReplayRunner.BuildSpec(record, data.rule, data.blocks, stage);
        if (!spec.HasOnlyBasicBattleBlocks())
        {
            throw new InvalidDataException($"대전에는 기본 블럭만 사용할 수 있습니다. {record.ruleAddress}");
        }
        spec.pivotSettings = data.pivotSettings.CopyValidated();
        spec.RuleFingerprint = _fingerprints[record.ruleAddress];
        return spec;
    }

    /// <summary>계정 <paramref name="uid"/>의 <paramref name="records"/> 중 현재 서버 맵으로 재현되는 기록만 상대 후보로 돌려준다.</summary>
    internal string[] CompatibleRecords(string uid, string[] records)
    {
        if (records.Length == 0)
        {
            return records;
        }
        if (_validatedRecords.TryGetValue(uid, out string[]? cached) && cached != null && records.SequenceEqual(cached))
        {
            return records;
        }
        string[] validated = ValidateRecords(records);
        long bytes = 512L + 2L * uid.Length;
        foreach (string text in validated)
        {
            bytes += 2L * text.Length;
        }
        _validatedRecords.Set(uid, validated, new MemoryCacheEntryOptions
        {
            Size = bytes,
            SlidingExpiration = TimeSpan.FromMinutes(10)
        });
        return validated;
    }

    /// <summary>서버 종료 시 계정별 검증 기록 캐시를 반환한다.</summary>
    public void Dispose() => _validatedRecords.Dispose();

    /// <summary>원격 후보도 계정 전용 캐시를 읽거나 교체하지 않고 독립적으로 재생한다.</summary>
    internal string[] ValidateRecords(string[] records)
    {
        List<string> compatible = new List<string>();
        HashSet<PuzzleType> modes = new HashSet<PuzzleType>();
        foreach (string text in records)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }
                ReplayData record = Parse(text);
                GameSpec spec = Build(record);
                bool legacy = string.IsNullOrEmpty(record.ruleFingerprint) ||
                    (record.ruleFingerprint.Length == 32 && record.ruleFingerprint.All(Uri.IsHexDigit));
                if ((!legacy && record.ruleFingerprint != spec.RuleFingerprint) ||
                    record.RecordedPuzzleType != spec.rule.puzzleType ||
                    !record.HasCompatibleBattleRules(spec.pivotSettings, spec.rule.puzzleType) ||
                    (BattleDefenseSnapshot.IsPresent(record.playerDefense) && !record.playerDefense.IsValid()))
                {
                    continue;
                }
                using ReplayRunner? runner = ReplayRunner.TryCreate(record, spec, out _);
                if (runner == null)
                {
                    continue;
                }
                while (!runner.IsComplete)
                {
                    runner.Advance();
                }
                if (runner.ResultValid && !runner.HasPendingInputs && modes.Add(record.RecordedPuzzleType))
                {
                    record.stageJson = _stage;
                    record.ruleFingerprint = spec.RuleFingerprint;
                    compatible.Add(JsonSerializer.Serialize(record, Fields));
                }
            }
            catch (Exception error) when (error is InvalidDataException or JsonException or ArgumentException)
            {
                // 이관할 수 없는 기록 하나 때문에 다른 모드와 카드까지 막지 않는다.
                continue;
            }
        }
        return compatible.ToArray();
    }

    /// <summary><paramref name="account"/>의 상대와 <paramref name="board"/>의 방어선으로 <paramref name="json"/>을 재생하고 최신 기록과 점수를 확정한다.</summary>
    internal (string id, int score, int? opponentScore, int outcome) Verify(Account account, LobbyDefenseBoard board, string json)
    {
        ReplayData record = Parse(json);
        ReplayData? opponent = account.Opponent == null ? null : Parse(account.Opponent);
        bool tutorial = account.TutorialRound;
        if (tutorial && (opponent != null || BattleDefenseSnapshot.IsPresent(record.playerDefense) ||
            BattleDefenseSnapshot.IsPresent(record.opponentDefense) ||
            (account.RoundRule == null && record.RecordedPuzzleType != account.League!.TutorialMode)))
        {
            throw new InvalidDataException("튜토리얼은 지정한 모드에서 혼자 플레이해야 합니다.");
        }
        if (string.IsNullOrWhiteSpace(record.recordId) ||
            (account.RoundRule != null && account.RoundRule != record.ruleAddress) ||
            (!tutorial && !BattleDefenseSnapshot.HasSameContent(record.playerDefense, board.CaptureDefense())) ||
            account.Events.Any(entry => entry.RecordId == record.recordId))
        {
            throw new InvalidDataException("방어선 또는 기록 식별자가 일치하지 않습니다.");
        }
        List<string> retained = new List<string>();
        foreach (string text in account.Records)
        {
            ReplayData previous = Parse(text);
            if (previous.recordId == record.recordId)
            {
                throw new InvalidDataException("이미 저장된 기록입니다.");
            }
            if (previous.RecordedPuzzleType != record.RecordedPuzzleType)
            {
                retained.Add(text);
            }
        }
        GameSpec spec = Build(record);
        GameSpec? other = opponent == null ? null : Build(opponent);
        BattleVerdict verdict = BattleSimulation.Verify(record, spec, opponent, other, _scoring.Defense, !tutorial,
            out BattleDefenseResult player, out BattleDefenseResult rival);
        if (verdict != BattleVerdict.Valid)
        {
            throw new InvalidDataException(verdict.ToString());
        }
        account.RoundRule = record.ruleAddress;
        if (tutorial)
        {
            // 방어선이 없는 개인 점수는 대전 상대 목록에 넣지 않는다.
            return (record.recordId, record.finalScore, null, 0);
        }
        // 다음 대전에서 클라이언트가 읽는 맵도 실제 판정에 사용한 서버 데이터로 고정한다.
        record.stageJson = _stage;
        string validated = JsonSerializer.Serialize(record, Fields);
        account.Records = retained.Prepend(validated).ToArray();
        BattleScore mine = new BattleScore(record.finalScore, player.Survivors, _scoring.SurvivorPenalty);
        if (opponent == null)
        {
            return (record.recordId, mine.FinalScore, null, 0);
        }
        BattleScore theirs = new BattleScore(opponent.finalScore, rival.Survivors, _scoring.SurvivorPenalty);
        return (record.recordId, mine.FinalScore, theirs.FinalScore, mine.CompareTo(theirs));
    }
}
