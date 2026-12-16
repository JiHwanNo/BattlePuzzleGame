using System;

namespace Puzzle.Core
{
    /// <summary>서버 재계산이 기록을 받아들이지 않는 이유다.</summary>
    internal enum BattleVerdict
    {
        /// <summary>재생 결과와 전투 결과가 기록과 모두 일치한다.</summary>
        Valid,
        /// <summary>완주 기록이 아니거나 방어선·사양을 재생할 수 없다.</summary>
        InvalidRecord,
        /// <summary>방어 판정 버전 또는 정찰병 수치가 서버의 게임 데이터와 다르다.</summary>
        UnsupportedRules,
        /// <summary>입력을 재생한 종료 틱 또는 퍼즐 점수가 기록과 다르다.</summary>
        ReplayMismatch,
        /// <summary>기록이 가리키는 상대 기록 또는 상대 방어선이 실제 상대와 다르다.</summary>
        OpponentMismatch,
        /// <summary>재계산한 소환·처치·생존 수 또는 진행 검증값이 기록과 다르다.</summary>
        DefenseMismatch
    }

    /// <summary>한 경기의 두 보드, 피벗과 양쪽 전장을 하나의 틱 순서로 진행하는 Unity 비의존 엔진이다.
    /// 틱마다 내 보드 → 상대 보드 → 내 전장 → 상대 전장 순서를 지키며, 화면은 이 결과를 읽어 그리기만 한다.
    /// 플레이 화면은 내 보드에 실시간 입력을 넣고, 서버는 양쪽 모두 기록으로 재생해 같은 결과를 얻는다.</summary>
    internal sealed class BattleSimulation
    {
        private readonly IPuzzleBoard _playerBoard;
        private readonly Battle.Pivot.BattlePivotSession _playerPivot;
        private readonly ReplayRunner _playerReplay;
        private readonly ReplayRunner _opponent;

        /// <summary>내 방어선에 상대의 매칭으로 정찰병이 들어오는 전장이다. 방어선 대전이 아니면 null이다.</summary>
        internal BattleSummonField PlayerField { get; }
        /// <summary>상대 방어선에 내 매칭으로 정찰병이 들어가는 전장이다. 방어선 대전이 아니면 null이다.</summary>
        internal BattleSummonField OpponentField { get; }
        /// <summary>내 보드가 진행한 논리 틱 수다.</summary>
        internal ulong Frame { get; private set; }

        /// <summary>실시간 입력을 받는 <paramref name="playerBoard"/>와 <paramref name="playerPivot"/>을 <paramref name="opponent"/> 재생과 함께 진행한다.
        /// 상대와 <paramref name="playerDefense"/>, <paramref name="opponentDefense"/>가 모두 있을 때만 <paramref name="rules"/>로 양쪽 전장을 연다.</summary>
        internal BattleSimulation(IPuzzleBoard playerBoard, Battle.Pivot.BattlePivotSession playerPivot, ReplayRunner opponent,
            BattleDefenseSnapshot playerDefense, BattleDefenseSnapshot opponentDefense, BattleDefenseRules rules)
            : this(playerBoard, playerPivot, null, opponent, playerDefense, opponentDefense, rules)
        {
        }

        /// <summary>내 쪽도 기록인 <paramref name="playerReplay"/>로 재생하고 전장은 <paramref name="rules"/>로 연다. 서버 검증과 테스트가 사용한다.</summary>
        internal BattleSimulation(ReplayRunner playerReplay, ReplayRunner opponent,
            BattleDefenseSnapshot playerDefense, BattleDefenseSnapshot opponentDefense, BattleDefenseRules rules)
            : this(playerReplay.Board, null, playerReplay, opponent, playerDefense, opponentDefense, rules)
        {
        }

        /// <summary>내 보드를 <paramref name="playerReplay"/> 또는 실시간 입력으로 진행하도록 구성하고 조건이 맞으면 <paramref name="rules"/>로 전장을 만든다.</summary>
        private BattleSimulation(IPuzzleBoard playerBoard, Battle.Pivot.BattlePivotSession playerPivot, ReplayRunner playerReplay,
            ReplayRunner opponent, BattleDefenseSnapshot playerDefense, BattleDefenseSnapshot opponentDefense, BattleDefenseRules rules)
        {
            if (playerBoard == null)
            {
                throw new ArgumentNullException(nameof(playerBoard));
            }
            _playerBoard = playerBoard;
            _playerPivot = playerPivot;
            _playerReplay = playerReplay;
            _opponent = opponent;
            bool hasBothDefenses = BattleDefenseSnapshot.IsPresent(playerDefense) && BattleDefenseSnapshot.IsPresent(opponentDefense);
            if (opponent != null && hasBothDefenses)
            {
                // 각 전장은 상대편 보드의 매칭 집계로 소환한다.
                PlayerField = new BattleSummonField(playerDefense, opponent.Board.Objective, rules);
                OpponentField = new BattleSummonField(opponentDefense, playerBoard.Objective, rules);
            }
        }

        /// <summary>공통 논리 틱 하나를 진행한다. 내 보드가 끝난 뒤에는 상대 재생만 남은 길이까지 이어간다.</summary>
        internal void Advance()
        {
            ulong frame = Frame;
            bool advancePlayerBoard = _playerBoard.State != BoardState.Finish;
            if (advancePlayerBoard)
            {
                if (_playerReplay != null)
                {
                    _playerReplay.Advance();
                }
                else
                {
                    _playerBoard.FixedUpdate();
                    if (_playerPivot != null)
                    {
                        _playerPivot.AdvanceAfterBoardTick();
                    }
                }
                Frame++;
            }
            if (_opponent != null)
            {
                _opponent.Advance();
            }
            // 두 보드가 같은 틱을 마친 뒤에 전장을 진행해야 양쪽 소환 시점이 입력 순서와 무관하게 고정된다.
            if (PlayerField != null && advancePlayerBoard)
            {
                PlayerField.AdvanceAfterBoardTick(frame);
                OpponentField.AdvanceAfterBoardTick(frame);
            }
        }

        /// <summary><paramref name="record"/>를 상대 기록 <paramref name="opponent"/>와 처음부터 다시 진행해 퍼즐 점수와 전투 결과를 대조한다.
        /// 두 사양은 <see cref="ReplayRunner.BuildSpec"/>으로 만들며 첫 기록 도전은 상대 인자를 null로 넘긴다. <paramref name="rules"/>는 서버의 게임 데이터 값이다.
        /// 재계산한 양쪽 전장 결과는 <paramref name="playerField"/>와 <paramref name="opponentField"/>에 돌려준다.</summary>
        internal static BattleVerdict Verify(ReplayData record, GameSpec recordSpec, ReplayData opponent, GameSpec opponentSpec,
            BattleDefenseRules rules, out BattleDefenseResult playerField, out BattleDefenseResult opponentField)
        {
            playerField = default;
            opponentField = default;
            if (record == null || !record.IsCompleteBattleRecord() || record.timeLimit != GameSpec.BattleDurationSeconds)
            {
                return BattleVerdict.InvalidRecord;
            }
            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }
            // 기록이 주장하는 수치는 믿지 않고 서버 데이터의 값과 같을 때만 그 값으로 재계산한다.
            if (!rules.Matches(record))
            {
                return BattleVerdict.UnsupportedRules;
            }
            BattleVerdict pairing = CheckOpponent(record, opponent, out bool expectsFields);
            if (pairing != BattleVerdict.Valid)
            {
                return pairing;
            }

            ReplayRunner playerRunner = ReplayRunner.TryCreate(record, recordSpec, out _);
            ReplayRunner opponentRunner = null;
            if (opponent != null)
            {
                opponentRunner = ReplayRunner.TryCreate(opponent, opponentSpec, out _);
            }
            try
            {
                if (playerRunner == null || (opponent != null && opponentRunner == null))
                {
                    return BattleVerdict.InvalidRecord;
                }
                BattleSimulation simulation = new BattleSimulation(playerRunner, opponentRunner, record.playerDefense, record.opponentDefense, rules);
                // 정상 기록은 정확히 총 틱 수만큼 진행하면 끝난다. 끝나지 않는 기록은 아래 대조에서 걸러진다.
                for (int tick = 0; tick < GameSpec.BattleFrameCount && !playerRunner.IsComplete; tick++)
                {
                    simulation.Advance();
                }
                bool opponentReplayed = opponentRunner == null || (opponentRunner.IsComplete && opponentRunner.ResultValid);
                if (!playerRunner.IsComplete || !playerRunner.ResultValid || !opponentReplayed)
                {
                    return BattleVerdict.ReplayMismatch;
                }
                if (!expectsFields)
                {
                    return BattleVerdict.Valid;
                }
                playerField = simulation.PlayerField.Result;
                opponentField = simulation.OpponentField.Result;
                bool sameOutcome = playerField.Matches(record.playerFieldResult) && opponentField.Matches(record.opponentFieldResult);
                return sameOutcome ? BattleVerdict.Valid : BattleVerdict.DefenseMismatch;
            }
            finally
            {
                if (playerRunner != null)
                {
                    playerRunner.Dispose();
                }
                if (opponentRunner != null)
                {
                    opponentRunner.Dispose();
                }
            }
        }

        /// <summary><paramref name="record"/>가 가리키는 상대와 방어선이 실제 <paramref name="opponent"/>와 같은지 확인하고,
        /// 양쪽 전장 결과가 있어야 하는 경기인지 <paramref name="expectsFields"/>에 알린다.</summary>
        private static BattleVerdict CheckOpponent(ReplayData record, ReplayData opponent, out bool expectsFields)
        {
            expectsFields = false;
            if (opponent == null)
            {
                // 첫 기록 도전은 상대와 전투 결과가 모두 없어야 한다.
                bool claimsOpponent = !string.IsNullOrEmpty(record.opponentInputHash) || record.hasDefenseResult;
                return claimsOpponent ? BattleVerdict.OpponentMismatch : BattleVerdict.Valid;
            }
            if (!opponent.IsCompleteBattleRecord() || opponent.timeLimit != GameSpec.BattleDurationSeconds)
            {
                return BattleVerdict.InvalidRecord;
            }
            bool samePuzzle = opponent.RecordedPuzzleType == record.RecordedPuzzleType &&
                opponent.HasCompatibleBattleRules(record.pivotSettings, record.RecordedPuzzleType);
            bool sameOpponent = record.opponentInputHash == opponent.ComputeInputHash() &&
                BattleDefenseSnapshot.HasSameContent(record.opponentDefense, opponent.playerDefense);
            if (!samePuzzle || !sameOpponent)
            {
                return BattleVerdict.OpponentMismatch;
            }
            bool hasPlayerDefense = BattleDefenseSnapshot.IsPresent(record.playerDefense);
            bool hasOpponentDefense = BattleDefenseSnapshot.IsPresent(record.opponentDefense);
            if ((hasPlayerDefense && !record.playerDefense.IsValid()) || (hasOpponentDefense && !record.opponentDefense.IsValid()))
            {
                return BattleVerdict.InvalidRecord;
            }
            expectsFields = hasPlayerDefense && hasOpponentDefense;
            return record.hasDefenseResult == expectsFields ? BattleVerdict.Valid : BattleVerdict.DefenseMismatch;
        }
    }
}
