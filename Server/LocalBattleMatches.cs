using System.Collections.Concurrent;
using System.Text.Json;
using Battle.Pivot;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>계정별 추첨 순서에 따라 개인 기록이나 공용 CPU 상대를 제공한다.</summary>
internal sealed class LocalBattleMatches
{
    private readonly Dictionary<PuzzleType, string> _practice = new Dictionary<PuzzleType, string>();
    private readonly Dictionary<PuzzleType, Lazy<ReplayData[]>> _placement = new Dictionary<PuzzleType, Lazy<ReplayData[]>>();

    // 첫 추첨 이후 서버가 재시작될 때까지 순서만 보관한다. 유휴 계정의 저장 처리기는 별도로 정리한다.
    private readonly ConcurrentDictionary<string, Rotation> _rotations = new ConcurrentDictionary<string, Rotation>(StringComparer.Ordinal);

    /// <summary>초기화된 <paramref name="uid"/>가 다시 접속하면 새 순서로 시작한다.</summary>
    internal void Forget(string uid) => _rotations.TryRemove(uid, out _);

    /// <summary>한 계정의 잠금 안에서 배치전과 일반 매칭이 함께 사용할 추첨 순서다.</summary>
    private sealed class Rotation
    {
        private PuzzleType[] _order = [];
        private int _next;
        private PuzzleType _last;

        /// <summary>등록된 <paramref name="modes"/>를 한 묶음씩 섞는다. 첫 추첨은 <paramref name="records"/>의 최근 완주 모드를 피한다.</summary>
        internal PuzzleType Next(IEnumerable<PuzzleType> modes, string[] records)
        {
            if (_next == _order.Length)
            {
                if (_order.Length == 0)
                {
                    _order = modes.ToArray();
                }
                if (_last == PuzzleType.None && records.Length > 0)
                {
                    _last = GameRules.Parse(records[0]).RecordedPuzzleType;
                }
                Random.Shared.Shuffle(_order);
                if (_order.Length > 1 && _order[0] == _last)
                {
                    int other = Random.Shared.Next(1, _order.Length);
                    (_order[0], _order[other]) = (_order[other], _order[0]);
                }
                _next = 0;
            }
            _last = _order[_next++];
            return _last;
        }
    }

    /// <summary><paramref name="rules"/>에 등록된 <paramref name="addresses"/>별로 <paramref name="stage"/>에서
    /// <paramref name="defense"/> 규칙을 적용해 검증한 연습 기록을 준비한다.</summary>
    internal LocalBattleMatches(GameRules rules, IEnumerable<string> addresses, string stage, BattleDefenseRules defense)
    {
        LobbyDefenseBoard lobby = new LobbyDefenseBoard(rules.Stages, 1, null);
        int cell = lobby.Entrance + lobby.Width / 2;
        foreach (LobbyCard card in lobby.Save.Cards)
        {
            lobby.PlaceCard(cell++, card);
        }
        BattleDefenseSnapshot field = lobby.CaptureDefense();
        foreach (string address in addresses)
        {
            ReplayData record = CreatePractice(rules, address, stage, field, defense);
            _practice.Add(record.RecordedPuzzleType, JsonSerializer.Serialize(record, GameRules.Fields));
            _placement.Add(record.RecordedPuzzleType, new Lazy<ReplayData[]>(() =>
                [record, CreatePractice(rules, address, stage, field, defense, 2 * GameSpec.LogicFramesPerSecond),
                    CreatePractice(rules, address, stage, field, defense, GameSpec.LogicFramesPerSecond / 2)]));
        }
    }

    /// <summary><paramref name="uid"/> 계정에서 뽑은 모드와 <paramref name="league"/>의 배치 실력으로 목표 점수 <paramref name="target"/>과 CPU를 구한다.</summary>
    internal string DrawPlacement(string uid, BattleLeague league, out int target)
    {
        ReplayData baseline = GameRules.Parse(Draw(uid, [], out _));
        int percent = league.TargetPercent(baseline, GameRules.Parse(_practice[PuzzleType.TapMatch]).finalScore);
        int expected = (int)((long)baseline.finalScore * percent / 100);
        target = expected;
        return ClosestPractice(baseline.RecordedPuzzleType, expected);
    }

    /// <summary><paramref name="mode"/>에서 <paramref name="expected"/>와 가장 가까운 연습 기록을 고른다.</summary>
    private string ClosestPractice(PuzzleType mode, int expected)
    {
        ReplayData[] candidates = _placement[mode].Value;
        ReplayData closest = candidates.MinBy(record => Math.Abs(record.finalScore - expected))!;
        return JsonSerializer.Serialize(closest, GameRules.Fields);
    }

    /// <summary>다른 계정의 기록이 없으면 <paramref name="league"/>의 등급에 맞는 <paramref name="practice"/> 모드 CPU를 선택한다.</summary>
    internal string ForLeague(string practice, BattleLeague league)
    {
        ReplayData baseline = GameRules.Parse(practice);
        int percent = Math.Clamp(75 + 5 * league.Rules.Level(league.Current.Points), 50, 150);
        return ClosestPractice(baseline.RecordedPuzzleType, (int)((long)baseline.finalScore * percent / 100));
    }

    /// <summary><paramref name="uid"/> 계정에서 뽑은 모드의 개인 <paramref name="records"/>를 우선 사용하고 없으면 <paramref name="practice"/>를 표시한다.</summary>
    internal string Draw(string uid, string[] records, out bool practice)
    {
        Rotation rotation = _rotations.GetOrAdd(uid, static _ => new Rotation());
        PuzzleType mode = rotation.Next(_practice.Keys, records);
        string? saved = records.FirstOrDefault(text => GameRules.Parse(text).RecordedPuzzleType == mode);
        practice = saved == null;
        return saved ?? _practice[mode];
    }

    /// <summary>추첨을 반복하지 않고 <paramref name="account"/>의 현재 후보 중 <paramref name="hash"/>가 일치하는 상대와 공식전 여부 <paramref name="ranked"/>를 고정한다.</summary>
    internal string? FindOpponent(Account account, string hash, out bool ranked)
    {
        ranked = false;
        HashSet<PuzzleType> occupied = new HashSet<PuzzleType>();
        foreach (string text in account.Records)
        {
            ReplayData saved = GameRules.Parse(text);
            if (saved.ComputeInputHash() == hash)
            {
                ranked = true;
                return text;
            }
            occupied.Add(saved.RecordedPuzzleType);
        }
        foreach (KeyValuePair<PuzzleType, string> pair in _practice)
        {
            if (!occupied.Contains(pair.Key) && GameRules.Parse(pair.Value).ComputeInputHash() == hash)
            {
                return pair.Value;
            }
        }
        return null;
    }

    /// <summary><paramref name="rules"/>에서 <paramref name="address"/>와 <paramref name="stage"/>에 맞는 보드를 완주한다.
    /// 시작 배치 <paramref name="field"/>와 전투 규칙 <paramref name="defense"/>를 포함해 서버 판정기로 다시 검사한다.</summary>
    private static ReplayData CreatePractice(GameRules rules, string address, string stage,
        BattleDefenseSnapshot field, BattleDefenseRules defense, int interval = GameSpec.LogicFramesPerSecond)
    {
        ReplayData record = new ReplayData
        {
            formatVersion = ReplayData.CurrentFormatVersion,
            comboRuleVersion = ReplayData.CurrentComboRuleVersion,
            numericRuleVersion = ReplayData.CurrentNumericRuleVersion,
            randomVersion = PuzzleRandom.CurrentVersion,
            mode = GameMode.Battle,
            timeLimit = GameSpec.BattleDurationSeconds,
            frameCount = GameSpec.BattleFrameCount,
            ruleAddress = address,
            stageAddress = "Stage",
            stageJson = stage,
            playerDefense = field,
            randomSeed = 73
        };
        defense.WriteTo(record);
        record.puzzleType = record.RecordedPuzzleType;
        record.restoresBlockedLinks = record.puzzleType == PuzzleType.Link;
        GameSpec spec = rules.Build(record);
        record.ruleFingerprint = spec.RuleFingerprint;
        record.pivotSettings = spec.pivotSettings;
        IPuzzleBoard board = ReplayRunner.CreateBoard(record.puzzleType);
        board.Initialize(spec);
        using BattlePivotSession pivot = new BattlePivotSession(board, spec.mode, spec.pivotSettings);
        BattleSimulation simulation = new BattleSimulation(board, pivot, null, field, null, defense);
        List<BoardViewAction> discarded = new List<BoardViewAction>();
        for (int frame = 0; frame < GameSpec.BattleFrameCount; frame++)
        {
            if (frame > 0 && frame % interval == 0 && board.State == BoardState.Waiting)
            {
                PlayMove(board);
            }
            simulation.Advance();
            board.SwapActions(ref discarded);
        }
        record.inputs = board.GetRecordedInputs();
        record.inputEnds = board.GetRecordedInputEnds();
        record.finalScore = board.Objective.CurrentScore;
        record.recordId = record.ComputeInputHash();
        BattleVerdict verdict = BattleSimulation.Verify(record, rules.Build(record), null, null, defense, true, out _, out _);
        if (verdict != BattleVerdict.Valid || record.finalScore <= 0)
        {
            throw new InvalidDataException($"연습 상대 재생 오류 {address} {verdict}");
        }
        return record;
    }

    /// <summary><paramref name="board"/>의 수 탐색을 재사용해 실제 입력과 해제를 순서대로 보낸다.</summary>
    private static void PlayMove(IPuzzleBoard board)
    {
        switch (board)
        {
            case ThreeMatchPuzzleBoard three when three.TryFindSwap(out GridPos from, out GridPos to):
                board.Input(from);
                board.Input(to);
                break;
            case LinkPuzzleBoard link when link.TryFindLink(true, out PuzzleCell center, out PuzzleCell first, out PuzzleCell second):
                board.Input(first.Position);
                board.Input(center.Position);
                board.Input(second.Position);
                break;
            case TapMatchPuzzleBoard tap when tap.TryFindTap(out GridPos position):
                board.Input(position);
                break;
            default:
                return;
        }
        board.InputEnd();
    }
}
