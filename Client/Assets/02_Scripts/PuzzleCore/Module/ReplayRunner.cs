using System;
using System.Collections.Generic;
using Battle.Pivot;

namespace Puzzle.Core
{
    /// <summary>기록된 시드와 입력을 Unity 없이 논리 틱 순서로 재생하고 종료 틱과 점수를 기록과 대조한다.
    /// 클라이언트의 상대 미리보기와 서버 검증이 같은 코드로 같은 보드 상태를 만든다.</summary>
    internal sealed class ReplayRunner : IDisposable
    {
        private readonly ReplayData _record;
        private int _inputIndex;
        private int _inputEndIndex;

        /// <summary>기록을 재생 중인 보드 모델이다.</summary>
        internal IPuzzleBoard Board { get; }
        /// <summary>기록 당시 규칙으로 보드를 관찰하는 피벗 세션이다. 대전 기록이 아니면 null이다.</summary>
        internal BattlePivotSession Pivot { get; }
        /// <summary>지금까지 진행한 논리 틱 수다. 다음에 주입할 입력의 틱 번호와 같다.</summary>
        internal ulong Frame { get; private set; }
        /// <summary>보드가 종료했거나 기록된 길이만큼 진행해 재생을 마쳤는지 나타낸다.</summary>
        internal bool IsComplete { get; private set; }
        /// <summary>재생을 마친 뒤 종료 틱과 점수가 기록과 일치했는지 나타낸다.</summary>
        internal bool ResultValid { get; private set; }
        /// <summary>아직 주입하지 않은 좌표 입력 또는 입력 종료가 남았는지 나타낸다.</summary>
        internal bool HasPendingInputs => _inputIndex < _record.inputs.Count || _inputEndIndex < _record.inputEnds.Count;

        /// <summary><paramref name="record"/>의 시드와 구형 규칙 여부를 <paramref name="rule"/>, <paramref name="blocks"/>, <paramref name="stage"/>에 입혀 재생용 사양을 만든다.</summary>
        internal static GameSpec BuildSpec(ReplayData record, RuleData rule, List<BlockData> blocks, StageData stage)
        {
            GameSpec spec = new GameSpec
            {
                rule = rule,
                blocks = blocks,
                stageData = stage,
                // 기록된 시드를 적용하여 동일한 난수 시퀀스 재현
                randomSeed = record.randomSeed,
                UseLegacyRandom = record.randomVersion == 0,
                UseLegacyAutomaticCombos = record.comboRuleVersion == 0,
                UseLegacyLinkLayout = !record.restoresBlockedLinks,
                UseLegacyNumericRules = record.numericRuleVersion == 0,
                UseLegacyFinalTickScoring = record.numericRuleVersion < 2,
                UseLegacyOpening = record.numericRuleVersion < 3
            };
            if (record.formatVersion == ReplayData.CurrentFormatVersion)
            {
                spec.mode = record.mode;
                spec.UseRecordedBattleDuration = true;
                spec.rule.timeLimit = record.timeLimit;
            }
            return spec;
        }

        /// <summary><paramref name="record"/>를 <see cref="BuildSpec"/>으로 만든 <paramref name="spec"/>에서 재생할 준비를 한다.
        /// 재생할 수 없으면 null을 반환하고 <paramref name="error"/>에 원인을 적는다.</summary>
        internal static ReplayRunner TryCreate(ReplayData record, GameSpec spec, out string error)
        {
            if (record == null || record.inputs == null || record.inputEnds == null)
            {
                error = "리플레이 입력 데이터가 없습니다.";
                return null;
            }
            if (record.numericRuleVersion < 0 || record.numericRuleVersion > ReplayData.CurrentNumericRuleVersion)
            {
                error = $"지원하지 않는 수치 규칙 버전입니다: {record.numericRuleVersion}";
                return null;
            }
            if (spec == null || !ObjectiveManager.IsValidTimeLimit(spec.rule.timeLimit, spec.UseLegacyNumericRules) ||
                spec.stageData == null || !spec.stageData.HasValidCoordinates())
            {
                error = "제한 시간 또는 스테이지 좌표 범위가 잘못되었습니다.";
                return null;
            }
            IPuzzleBoard board = CreateBoard(spec.rule.puzzleType);
            board.Initialize(spec);
            BattlePivotSession pivot = null;
            if (spec.mode == GameMode.Battle)
            {
                PivotSettings pivotSettings = record.pivotSettings;
                if (pivotSettings == null)
                {
                    pivotSettings = new PivotSettings();
                }
                try
                {
                    pivot = new BattlePivotSession(board, spec.mode, pivotSettings, spec.UseLegacyAutomaticCombos);
                }
                catch (ArgumentOutOfRangeException exception)
                {
                    error = $"피벗 설정 오류: {exception.Message}";
                    return null;
                }
            }
            error = null;
            return new ReplayRunner(record, board, pivot);
        }

        /// <summary><paramref name="puzzleType"/>에 맞는 빈 보드를 만든다. 알 수 없는 값은 플레이 화면과 같이 3매치로 연다.</summary>
        internal static IPuzzleBoard CreateBoard(PuzzleType puzzleType)
        {
            switch (puzzleType)
            {
                case PuzzleType.Link:
                    return new LinkPuzzleBoard();
                case PuzzleType.TapMatch:
                    return new TapMatchPuzzleBoard();
                default:
                    return new ThreeMatchPuzzleBoard();
            }
        }

        /// <summary>초기화한 <paramref name="board"/>와 <paramref name="pivot"/>에 <paramref name="record"/>의 입력을 0번 틱부터 주입한다.</summary>
        private ReplayRunner(ReplayData record, IPuzzleBoard board, BattlePivotSession pivot)
        {
            _record = record;
            Board = board;
            Pivot = pivot;
        }

        /// <summary>현재 틱까지의 입력을 기록 순서대로 주입하고 보드와 피벗을 한 틱 진행한 뒤 종료 여부를 판정한다.</summary>
        internal void Advance()
        {
            if (IsComplete)
            {
                return;
            }
            InjectInputs();
            Board.FixedUpdate();
            if (Pivot != null)
            {
                Pivot.AdvanceAfterBoardTick();
            }
            Frame++;
            bool hasEndFrame = _record.formatVersion == ReplayData.CurrentFormatVersion;
            if (Board.State == BoardState.Finish || (hasEndFrame && Frame >= _record.frameCount))
            {
                IsComplete = true;
                if (Pivot != null)
                {
                    Pivot.Dispose();
                }
                ResultValid = hasEndFrame && Board.State == BoardState.Finish &&
                    Frame == _record.frameCount && Board.Objective.CurrentScore == _record.finalScore;
            }
        }

        /// <summary>증가 전의 틱 번호까지 기록된 입력을 주입한다. 오래된 기록도 큐를 막지 않도록 지난 틱의 입력을 소비한다.</summary>
        private void InjectInputs()
        {
            while (true)
            {
                bool hasInput = _inputIndex < _record.inputs.Count && _record.inputs[_inputIndex].frame <= Frame;
                bool hasEnd = _inputEndIndex < _record.inputEnds.Count && _record.inputEnds[_inputEndIndex].frame <= Frame;
                if (!hasInput && !hasEnd)
                {
                    break;
                }

                bool inputFirst = hasInput;
                if (hasInput && hasEnd)
                {
                    InputRecord input = _record.inputs[_inputIndex];
                    InputEndRecord end = _record.inputEnds[_inputEndIndex];
                    // 순서 필드가 없는 기존 기록은 동일 프레임의 좌표 입력을 먼저 처리합니다.
                    inputFirst = input.frame < end.frame || (input.frame == end.frame && input.sequence <= end.sequence);
                }

                if (inputFirst)
                {
                    Board.Input(_record.inputs[_inputIndex++].position);
                }
                else
                {
                    Board.InputEnd();
                    _inputEndIndex++;
                }
            }
        }

        /// <summary>보드의 피벗 효과 구독을 정리한다. 여러 번 호출해도 안전하다.</summary>
        public void Dispose()
        {
            if (Pivot != null)
            {
                Pivot.Dispose();
            }
        }
    }
}
