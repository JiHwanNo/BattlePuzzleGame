using System.Text.Json;
using Battle.Pivot;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>단일 테스트 계정에서 세 퍼즐을 차례로 시험할 수 있게 순서를 섞고, 비어 있는 모드의 상대를 제공한다.</summary>
internal sealed class LocalBattleMatches
{
    private readonly Dictionary<PuzzleType, string> _practice = new Dictionary<PuzzleType, string>();
    private readonly PuzzleType[] _order;
    private readonly object _gate = new object();
    private int _next;
    private PuzzleType _last;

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
        }
        _order = _practice.Keys.ToArray();
        _next = _order.Length;
    }

    /// <summary>추첨한 모드의 개인 <paramref name="records"/>를 우선 사용하고 없으면 <paramref name="practice"/>를 표시한다.</summary>
    internal string Draw(string[] records, out bool practice)
    {
        PuzzleType mode;
        lock (_gate)
        {
            if (_next == _order.Length)
            {
                // 첫 묶음은 직전 완주, 이후에는 마지막 공개와 같은 모드로 시작하지 않는다.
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
            mode = _order[_next++];
            _last = mode;
        }
        string? saved = records.FirstOrDefault(text => GameRules.Parse(text).RecordedPuzzleType == mode);
        practice = saved == null;
        return saved ?? _practice[mode];
    }

    /// <summary>추첨을 반복하지 않고 <paramref name="account"/>의 현재 후보 중 <paramref name="hash"/>가 일치하는 상대를 고정한다.</summary>
    internal string? FindOpponent(Account account, string hash)
    {
        if (!account.HasCompletedBattle)
        {
            return null;
        }
        HashSet<PuzzleType> occupied = new HashSet<PuzzleType>();
        foreach (string text in account.Records)
        {
            ReplayData saved = GameRules.Parse(text);
            if (saved.ComputeInputHash() == hash)
            {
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
        BattleDefenseSnapshot field, BattleDefenseRules defense)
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
            defenseRuleVersion = BattleDefenseRules.CurrentVersion,
            ScoutStepFrames = defense.ScoutStepFrames,
            ScoutHealth = defense.ScoutHealth,
            randomSeed = 73
        };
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
            if (frame > 0 && frame % GameSpec.LogicFramesPerSecond == 0 && board.State == BoardState.Waiting)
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
