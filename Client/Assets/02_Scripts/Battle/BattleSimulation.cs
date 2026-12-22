using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>서버 재계산이 기록을 받아들이지 않는 이유다.</summary>
    internal enum BattleVerdict
    {
        /// <summary>재생 결과와 전투 결과가 기록과 모두 일치한다.</summary>
        Valid,
        /// <summary>완주 기록이 아니거나 방어선을 재생할 수 없거나 기록의 퍼즐 종류가 서버 사양과 다르다.</summary>
        InvalidRecord,
        /// <summary>판정·득점·난수열 버전이 최신이 아니거나 정찰병 수치·피벗 설정·규칙 지문이 서버의 게임 데이터와 다르다.</summary>
        UnsupportedRules,
        /// <summary>입력을 재생한 종료 틱 또는 퍼즐 점수가 기록과 다르다.</summary>
        ReplayMismatch,
        /// <summary>기록이 가리키는 상대 기록 또는 상대 방어선이 실제 상대와 다르다.</summary>
        OpponentMismatch,
        /// <summary>방어선이 있어야 하는 경기에 방어선이 없거나, 재계산한 소환 기록·처치·생존 수 또는 진행 검증값이 기록과 다르다.</summary>
        DefenseMismatch,
        /// <summary>제출 기록은 재현됐지만 상대 기록이 서버 사양에서 재현되지 않았다. 제출자의 부정이 아니라 무효 경기다.</summary>
        OpponentReplayFailed
    }

    /// <summary>실시간 경기에서 두 보드, 피벗과 양쪽 전장을 하나의 틱 순서로 진행하는 Unity 비의존 엔진이다.
    /// 틱마다 내 보드 → 상대 보드 → 내 전장 → 상대 전장 순서를 지키며, 화면은 이 결과를 읽어 그리기만 한다.
    /// 전장은 틱별 소환 수와 자기 보드의 피벗 상태를 받으므로, 서버는 퍼즐 재생과 방어 재생을 따로 돌려 같은 결과를 얻는다.</summary>
    internal sealed class BattleSimulation
    {
        private readonly IPuzzleBoard _playerBoard;
        private readonly Battle.Pivot.BattlePivotSession _playerPivot;
        private readonly ReplayRunner _playerReplay;
        private readonly ReplayRunner _opponent;
        // 퍼즐과 방어는 이 두 집계기로만 이어진다. 각 보드의 매칭이 상대편 전장의 소환 수가 된다.
        private readonly BattleSummonCounter _playerAttack;
        private readonly BattleSummonCounter _opponentAttack;

        /// <summary>내 방어선에 상대의 매칭으로 정찰병이 들어오는 전장이다. 방어선 대전이 아니면 null이다.</summary>
        internal BattleSummonField PlayerField { get; }
        /// <summary>상대 방어선에 내 매칭으로 정찰병이 들어가는 전장이다. 방어선 대전이 아니면 null이다.</summary>
        internal BattleSummonField OpponentField { get; }
        /// <summary>상대 매칭으로 내 전장에 들어온 소환 기록이다. 방어선 대전이 아니면 null이다.</summary>
        internal BattleSummonTimeline PlayerFieldSummons => _opponentAttack == null ? null : _opponentAttack.Timeline;
        /// <summary>내 매칭으로 상대 전장에 들어간 소환 기록이다. 방어선 대전이 아니면 null이다.</summary>
        internal BattleSummonTimeline OpponentFieldSummons => _playerAttack == null ? null : _playerAttack.Timeline;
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
            : this(playerReplay.Board, playerReplay.Pivot, playerReplay, opponent, playerDefense, opponentDefense, rules)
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
                _playerAttack = new BattleSummonCounter(playerBoard.Objective);
                _opponentAttack = new BattleSummonCounter(opponent.Board.Objective);
                PlayerField = new BattleSummonField(playerDefense, rules);
                OpponentField = new BattleSummonField(opponentDefense, rules);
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
                bool playerPivot = _playerPivot != null && _playerPivot.Mode.IsActive;
                bool opponentPivot = _opponent.Pivot != null && _opponent.Pivot.Mode.IsActive;
                PlayerField.Advance(frame, _opponentAttack.Take(frame, playerPivot), playerPivot);
                OpponentField.Advance(frame, _playerAttack.Take(frame, opponentPivot), opponentPivot);
            }
        }

        /// <summary><paramref name="record"/>를 상대 기록 <paramref name="opponent"/>와 처음부터 다시 진행해 퍼즐 점수와 전투 결과를 대조한다.
        /// 두 사양은 서버의 Rule·Stage로 <see cref="ReplayRunner.BuildSpec"/>을 불러 만들고 Rule의 피벗 설정과 규칙 지문을 담는다.
        /// <paramref name="opponent"/>는 서버가 매칭해 준 상대이며 첫 기록 도전만 null이다. <paramref name="rules"/>는 서버의 게임 데이터 값이고,
        /// <paramref name="requiresPlayerDefense"/>는 제출자 계정에 방어선이 있어 기록에도 있어야 하는지를 알린다.
        /// 재계산한 양쪽 전장 결과는 <paramref name="playerField"/>와 <paramref name="opponentField"/>에 돌려준다.</summary>
        internal static BattleVerdict Verify(ReplayData record, GameSpec recordSpec, ReplayData opponent, GameSpec opponentSpec,
            BattleDefenseRules rules, bool requiresPlayerDefense, out BattleDefenseResult playerField, out BattleDefenseResult opponentField)
        {
            playerField = default;
            opponentField = default;
            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }
            if (record == null || !record.IsCompleteBattleRecord() || record.timeLimit != GameSpec.BattleDurationSeconds ||
                !HasRecordedPuzzle(record, recordSpec))
            {
                return BattleVerdict.InvalidRecord;
            }
            // 기록이 주장하는 버전·수치·피벗은 믿지 않고 서버 데이터와 같을 때만 그 값으로 재계산한다.
            if (!rules.Matches(record) || !IsCurrentSubmission(record, recordSpec))
            {
                return BattleVerdict.UnsupportedRules;
            }
            if (opponent != null && !HasRecordedPuzzle(opponent, opponentSpec))
            {
                return BattleVerdict.InvalidRecord;
            }
            BattleVerdict pairing = CheckOpponent(record, opponent, requiresPlayerDefense, out bool expectsFields);
            if (pairing != BattleVerdict.Valid)
            {
                return pairing;
            }

            ReplayRunner playerRunner = null;
            ReplayRunner opponentRunner = null;
            try
            {
                playerRunner = ReplayRunner.TryCreate(record, recordSpec, out _);
                if (opponent != null)
                {
                    opponentRunner = ReplayRunner.TryCreate(opponent, opponentSpec, out _);
                }
                if (playerRunner == null || (opponent != null && opponentRunner == null))
                {
                    return BattleVerdict.InvalidRecord;
                }
                // 1단계 퍼즐 재생: 두 보드만 진행하며 각 보드의 매칭을 상대편 전장의 소환 기록으로 센다.
                BattleSummonCounter playerAttack = new BattleSummonCounter(playerRunner.Board.Objective);
                BattleSummonCounter opponentAttack = opponentRunner == null ? null : new BattleSummonCounter(opponentRunner.Board.Objective);
                List<BoardViewAction> discarded = new List<BoardViewAction>();
                // 정상 기록은 정확히 총 틱 수만큼 진행하면 끝난다. 끝나지 않는 기록은 아래 대조에서 걸러진다.
                for (ulong frame = 0; frame < GameSpec.BattleFrameCount && !playerRunner.IsComplete; frame++)
                {
                    playerRunner.Advance();
                    // 화면이 없으므로 보드가 쌓는 연출 목록을 틱마다 버려 검증 한 번의 메모리를 일정하게 유지한다.
                    playerRunner.Board.SwapActions(ref discarded);
                    if (opponentRunner != null)
                    {
                        opponentRunner.Advance();
                        if (expectsFields)
                        {
                            opponentAttack.Take(frame, playerRunner.Pivot != null && playerRunner.Pivot.Mode.IsActive);
                            playerAttack.Take(frame, opponentRunner.Pivot != null && opponentRunner.Pivot.Mode.IsActive);
                        }
                        opponentRunner.Board.SwapActions(ref discarded);
                    }
                }
                if (!playerRunner.IsComplete || !playerRunner.ResultValid)
                {
                    return BattleVerdict.ReplayMismatch;
                }
                if (opponentRunner != null && (!opponentRunner.IsComplete || !opponentRunner.ResultValid))
                {
                    return BattleVerdict.OpponentReplayFailed;
                }
                if (!expectsFields)
                {
                    return BattleVerdict.Valid;
                }
                // 2단계 방어 재생: 퍼즐에서 얻은 소환·피벗 기록으로 각 전장을 따로 진행한다.
                playerField = BattleDefenseReplay.Run(record.playerDefense, opponentAttack.Timeline, rules);
                opponentField = BattleDefenseReplay.Run(record.opponentDefense, playerAttack.Timeline, rules);
                bool sameSummons = BattleSummonTimeline.HasSameContent(record.playerFieldSummons, opponentAttack.Timeline) &&
                    BattleSummonTimeline.HasSameContent(record.opponentFieldSummons, playerAttack.Timeline);
                bool sameOutcome = playerField.Matches(record.playerFieldResult) && opponentField.Matches(record.opponentFieldResult);
                return sameSummons && sameOutcome ? BattleVerdict.Valid : BattleVerdict.DefenseMismatch;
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

        /// <summary><paramref name="record"/>의 퍼즐 종류가 서버가 고른 <paramref name="spec"/>의 규칙과 같은지 확인한다.
        /// 다른 퍼즐의 규칙으로 재생한 점수를 기록의 종류로 인정하지 않기 위해서다.</summary>
        private static bool HasRecordedPuzzle(ReplayData record, GameSpec spec) =>
            spec != null && record.RecordedPuzzleType != PuzzleType.None &&
            spec.rule.puzzleType == record.RecordedPuzzleType;

        /// <summary>새로 제출한 <paramref name="record"/>가 최신 득점·콤보·난수열 규칙과 서버 <paramref name="spec"/>의 피벗·규칙 지문으로 플레이됐는지 확인한다.
        /// 구형 규칙은 이미 저장된 상대 기록에만 허용하고 새 제출에는 허용하지 않는다.</summary>
        private static bool IsCurrentSubmission(ReplayData record, GameSpec spec)
        {
            bool currentVersions = record.comboRuleVersion == ReplayData.CurrentComboRuleVersion &&
                record.numericRuleVersion == ReplayData.CurrentNumericRuleVersion &&
                record.randomVersion == PuzzleRandom.CurrentVersion &&
                record.restoresBlockedLinks == (record.RecordedPuzzleType == PuzzleType.Link);
            bool samePivot = spec.pivotSettings != null && spec.pivotSettings.IsValid() && spec.pivotSettings.HasSameRules(record.pivotSettings);
            // 실제 서버는 규칙과 맵의 공용 지문을 지정한다. 별도 데이터 없이 실행하는 모델 검사에서는 생략할 수 있다.
            bool sameRule = string.IsNullOrEmpty(spec.RuleFingerprint) || spec.RuleFingerprint == record.ruleFingerprint;
            return currentVersions && samePivot && sameRule;
        }

        /// <summary><paramref name="record"/>가 가리키는 상대와 방어선이 실제 <paramref name="opponent"/>와 같은지 확인하고,
        /// 양쪽 전장 결과가 있어야 하는 경기인지 <paramref name="expectsFields"/>에 알린다. <paramref name="requiresPlayerDefense"/>이면 내 방어선이 빠진 기록을 거부한다.</summary>
        private static BattleVerdict CheckOpponent(ReplayData record, ReplayData opponent, bool requiresPlayerDefense, out bool expectsFields)
        {
            expectsFields = false;
            bool hasPlayerDefense = BattleDefenseSnapshot.IsPresent(record.playerDefense);
            if (opponent == null)
            {
                // 첫 기록 도전은 상대와 전투 결과가 모두 없어야 한다.
                bool claimsOpponent = !string.IsNullOrEmpty(record.opponentRecordId) ||
                    !string.IsNullOrEmpty(record.opponentInputHash) || record.hasDefenseResult;
                if (claimsOpponent)
                {
                    return BattleVerdict.OpponentMismatch;
                }
                // 이 기록의 방어선은 다음 도전자의 전장이 되므로 전투가 없어도 빠지거나 잘못된 배치를 받지 않는다.
                if (hasPlayerDefense && !record.playerDefense.IsValid())
                {
                    return BattleVerdict.InvalidRecord;
                }
                return (requiresPlayerDefense && !hasPlayerDefense) || HasSummons(record) ? BattleVerdict.DefenseMismatch : BattleVerdict.Valid;
            }
            if (!opponent.IsCompleteBattleRecord() || opponent.timeLimit != GameSpec.BattleDurationSeconds)
            {
                return BattleVerdict.InvalidRecord;
            }
            bool samePuzzle = opponent.RecordedPuzzleType == record.RecordedPuzzleType &&
                opponent.HasCompatibleBattleRules(record.pivotSettings, record.RecordedPuzzleType);
            bool hasOpponentDefense = BattleDefenseSnapshot.IsPresent(record.opponentDefense);
            // 잘못된 배치는 내용 비교와 해시의 정렬이 모호해지므로 비교보다 먼저 거른다.
            if ((hasPlayerDefense && !record.playerDefense.IsValid()) || (hasOpponentDefense && !record.opponentDefense.IsValid()))
            {
                return BattleVerdict.InvalidRecord;
            }
            // ID가 없던 구형 상대에 한해서만 null과 빈 문자열을 같은 값으로 본다.
            bool sameId = string.IsNullOrEmpty(opponent.recordId)
                ? string.IsNullOrEmpty(record.opponentRecordId)
                : record.opponentRecordId == opponent.recordId;
            bool sameOpponent = sameId && record.opponentInputHash == opponent.ComputeInputHash() &&
                BattleDefenseSnapshot.HasSameContent(record.opponentDefense, opponent.playerDefense);
            if (!samePuzzle || !sameOpponent)
            {
                return BattleVerdict.OpponentMismatch;
            }
            if (requiresPlayerDefense && !hasPlayerDefense)
            {
                return BattleVerdict.DefenseMismatch;
            }
            expectsFields = hasPlayerDefense && hasOpponentDefense;
            // 전장이 열리지 않는 경기에 소환 기록이 붙어 있으면 검증되지 않은 값이 방어 리플레이로 흘러가므로 거부한다.
            bool consistent = record.hasDefenseResult == expectsFields && (expectsFields || !HasSummons(record));
            return consistent ? BattleVerdict.Valid : BattleVerdict.DefenseMismatch;
        }

        /// <summary><paramref name="record"/>에 어느 전장이든 소환 기록이 한 건이라도 있는지 확인한다.</summary>
        private static bool HasSummons(ReplayData record) =>
            !BattleSummonTimeline.HasSameContent(record.playerFieldSummons, null) ||
            !BattleSummonTimeline.HasSameContent(record.opponentFieldSummons, null);
    }
}
