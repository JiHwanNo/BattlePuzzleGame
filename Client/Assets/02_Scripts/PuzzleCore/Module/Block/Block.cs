using System;
using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>
    /// 셀 위에 놓여 유저가 조작하거나 매치되는 퍼즐 조각 클래스입니다.
    /// 조작 가능 여부(스왑/링크/터치)는 블럭 데이터(inputType)로 판정하고,
    /// 특수 행동은 부착된 기믹(IGimmick)이 담당하므로 블럭은 이 단일 클래스로 통일됩니다.
    /// </summary>
    public class Block : IGimmickHost
    {
        /// <summary> 블럭의 속성 정보를 담고 있는 데이터 객체 </summary>
        protected BlockData _blockData;

        /// <summary> 데이터의 문자열 조작 방식을 파싱한 플래그(게임 로직용 int/enum) </summary>
        private readonly InputType _inputType;

        /// <summary> 이 블럭에 부착된 기믹 목록 (행동은 기믹이 담당) </summary>
        private List<IGimmick> _gimmicks;
        internal bool HasGimmicks => _gimmicks != null && _gimmicks.Count > 0;
        public List<IGimmick> Gimmicks
        {
            get
            {
                if (_gimmicks == null)
                {
                    _gimmicks = new List<IGimmick>(1);
                }
                return _gimmicks;
            }
        }

        /// <summary> 블럭의 현재 논리적 상태 </summary>
        public BlockState State { get; protected set; } = BlockState.Idle;

        /// <summary>논리 상태가 달라진 블럭만 다음 화면 갱신에 포함한다.</summary>
        internal event Action StateChanged;

        /// <summary><paramref name="data"/>에서 직접 조작 방식을 읽어 블럭을 만든다.</summary>
        public Block(BlockData data) : this(data, ParseInputType(data))
        {
        }

        /// <summary><paramref name="data"/>와 보드에서 미리 계산한 <paramref name="inputType"/>으로 블럭을 만든다.</summary>
        internal Block(BlockData data, InputType inputType)
        {
            _blockData = data;
            _inputType = inputType;
        }

        /// <summary><paramref name="data"/>의 조작 방식 문자열 목록을 입력 플래그로 합친다.</summary>
        internal static InputType ParseInputType(BlockData data)
        {
            InputType result = InputType.None;
            if (data != null && data.inputType != null)
            {
                for (int i = 0; i < data.inputType.Count; i++)
                {
                    if (Enum.TryParse(data.inputType[i], true, out InputType flag))
                    {
                        result |= flag;
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// 이 블럭의 조작 방식(스왑/링크/터치 가능 여부) 플래그를 반환합니다.
        /// </summary>
        /// <returns>InputType 플래그</returns>
        public InputType GetInputType() => _inputType;

        /// <summary>
        /// 블럭의 상태를 변경합니다.
        /// </summary>
        /// <param name="newState">새로운 상태</param>
        public virtual void SetState(BlockState newState)
        {
            if (State != newState)
            {
                State = newState;
                StateChanged?.Invoke();
            }
        }

        /// <summary>
        /// 블럭의 고유 아이디를 반환합니다.
        /// </summary>
        /// <returns>블럭 아이디</returns>
        public string GetBlockId()
        {
            if (_blockData == null)
            {
                return null;
            }
            return _blockData.blockId;
        }

        /// <summary>
        /// 매 프레임마다 블럭의 상태를 업데이트합니다.
        /// </summary>
        /// <param name="board">현재 보드 객체</param>
        /// <param name="myPos">블럭의 현재 위치</param>
        internal virtual void Update(IPuzzleBoard board, GridPos myPos)
        {
        }

        /// <summary>
        /// 이 블럭에 기믹을 부착합니다.
        /// </summary>
        /// <param name="gimmick">부착할 기믹</param>
        public void AddGimmick(IGimmick gimmick)
        {
            if (gimmick == null)
            {
                return;
            }

            Gimmicks.Add(gimmick);
            gimmick.OnAttach(this);
        }

        /// <summary>
        /// 이 블럭이 파괴될 때, 부착된 모든 기믹의 파괴 훅을 발화합니다.
        /// </summary>
        /// <param name="board">현재 보드</param>
        /// <param name="myPos">파괴된 위치</param>
        internal void FireDestroyed(IPuzzleBoard board, GridPos myPos)
        {
            if (!HasGimmicks)
            {
                return;
            }
            for (int i = 0; i < _gimmicks.Count; i++)
            {
                _gimmicks[i].OnDestroyed(board, myPos);
            }
        }
    }
}
