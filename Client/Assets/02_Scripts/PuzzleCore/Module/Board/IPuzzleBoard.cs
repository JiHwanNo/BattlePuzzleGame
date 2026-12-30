using System.Collections.Generic;

namespace Puzzle.Core
{
    /// <summary>
    /// 보드에서 발생한 상태 변화(매치, 파괴, 이동 등)를 화면(View)에 요청하기 위해 기록하는 값 형식입니다.
    /// </summary>
    public struct BoardViewAction
    {
        /// <summary> 해당 연출이 발생한 보드 로직 프레임 (리플레이용) </summary>
        public uint frame;
        /// <summary> 연출이 보여질 순서 번호 (뷰 연출용) </summary>
        public uint orderIndex;
        /// <summary> 연출의 종류 (파괴, 생성, 이동 등) </summary>
        public ViewType type;
        /// <summary> 주가 되는 좌표 (생성 위치, 파괴 위치 등) </summary>
        public GridPos position;
        /// <summary> 이동 시 목적지 좌표 </summary>
        public GridPos targetPosition;
        /// <summary>같은 생성기에서 아래 칸부터 채우는 순번이다. 첫 블럭은 0이다.</summary>
        internal int spawnIndex;
        /// <summary>주변 칸까지 확장된 매칭인지 표시한다.</summary>
        internal bool expanded;
        /// <summary> 생성하거나 파괴한 블럭으로, 파괴 시점의 폭탄 기믹도 포함합니다. </summary>
        public Block blockData;
        /// <summary>이 파괴의 점수와 콤보. 이동이나 생성에는 사용하지 않는다.</summary>
        internal ObjectiveManager.BlockScore score;

        /// <summary><paramref name="pending"/>이 비면 빈 배열을 공유하고, 연출이 있으면 틱과 순서로 정렬한 목록의 소유권을 넘긴다.</summary>
        internal static IReadOnlyList<BoardViewAction> FetchSorted(ref List<BoardViewAction> pending)
        {
            if (pending.Count == 0)
            {
                return System.Array.Empty<BoardViewAction>();
            }
            List<BoardViewAction> result = new List<BoardViewAction>();
            SwapSorted(ref pending, ref result);
            return result;
        }

        /// <summary>사용이 끝난 <paramref name="buffer"/>를 비워 <paramref name="pending"/>과 교환하고 받은 연출을 정렬한다.</summary>
        internal static void SwapSorted(ref List<BoardViewAction> pending, ref List<BoardViewAction> buffer)
        {
            buffer.Clear();
            if (pending.Count == 0)
            {
                return;
            }
            List<BoardViewAction> actions = pending;
            pending = buffer;
            buffer = actions;
            buffer.Sort((a, b) =>
            {
                int frameOrder = a.frame.CompareTo(b.frame);
                return frameOrder != 0 ? frameOrder : a.orderIndex.CompareTo(b.orderIndex);
            });
        }
    }

    /// <summary>
    /// 퍼즐 보드의 핵심 로직을 정의하는 인터페이스입니다.
    /// 게임 타입(매치3, 육각형, 링크 등)에 따라 다르게 구현될 수 있습니다.
    /// </summary>
    public interface IPuzzleBoard
    {
        /// <summary> 보드의 현재 논리적 상태 </summary>
        BoardState State { get; }

        /// <summary> 게임 내 공용 난수 생성기 </summary>
        PuzzleRandom Random { get; }

        /// <summary> 스테이지 목표 관리자 </summary>
        ObjectiveManager Objective { get; }

        /// <summary> 좌표별 셀 데이터를 저장하는 딕셔너리 </summary>
        Dictionary<GridPos, PuzzleCell> Cells { get; }

        /// <summary> 보드의 가로 너비 </summary>
        int Width { get; }

        /// <summary> 보드의 세로 높이 </summary>
        int Height { get; }

        /// <summary> 게임 사양서를 바탕으로 보드를 초기화합니다. </summary>
        /// <param name="spec">보드 초기화에 사용할 게임 사양</param>
        void Initialize(GameSpec spec);

        /// <summary> 외부에서 입력 좌표를 전달받아 처리 대기열에 추가합니다. </summary>
        /// <param name="input">입력한 격자 좌표</param>
        void Input(GridPos input);

        /// <summary> 입력 종료를 대기열에 추가합니다. 반환값은 등록 성공 여부이며 매칭 결과가 아닙니다. </summary>
        bool InputEnd();

        /// <summary> 고정 프레임 간격으로 논리 프레임 및 결정론적 로직을 업데이트합니다. </summary>
        void FixedUpdate();

        /// <summary> 보드의 로직 처리를 일시 정지하거나 재개합니다. </summary>
        /// <param name="pause">일시정지 요청 여부</param>
        void Pause(bool pause);

        /// <summary> 화면 연출을 위해 발생한 상태 변화를 추가합니다. </summary>
        /// <param name="view">등록할 연출 액션</param>
        /// <param name="customOrder">직접 지정할 연출 순서이며 생략하면 내부 순서를 사용</param>
        public void AddView(BoardViewAction view, uint? customOrder = null);

        /// <summary>발생한 연출을 소비해 읽기 전용 목록으로 반환한다. 연출이 없으면 빈 배열을 공유한다.</summary>
        IReadOnlyList<BoardViewAction> FetchActions();

        /// <summary>이전 내용을 더 사용하지 않는 <paramref name="buffer"/>를 보드에 넘기고 이번 연출을 받는다.</summary>
        void SwapActions(ref List<BoardViewAction> buffer);

        /// <summary> 지금까지 기록된 유저의 모든 조작 내역을 반환합니다. (리플레이용) </summary>
        List<InputRecord> GetRecordedInputs();

        /// <summary> 지금까지 기록된 유저의 모든 입력 종료 내역을 반환합니다. (리플레이용) </summary>
        List<InputEndRecord> GetRecordedInputEnds();

        /// <summary> 지정된 좌표에 해당하는 셀 객체를 가져옵니다. </summary>
        /// <param name="pos">대상 격자 좌표</param>
        PuzzleCell GetCell(GridPos pos);
    }
}
