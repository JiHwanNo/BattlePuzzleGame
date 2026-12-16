using System;

namespace Puzzle.Core
{
    /// <summary>기본 공격이 닿는 칸의 모양이다. 저장 형식에 숫자로 남으므로 값을 바꾸지 않는다.</summary>
    public enum AttackShape
    {
        /// <summary>유닛에서 상하좌우 거리의 합이 반경 이내인 칸이다.</summary>
        Diamond = 0,
        /// <summary>좌우·상하 도달 칸 수로 둘러싼 직사각형 내부 전체다.</summary>
        Rect = 1,
        /// <summary>유닛과 같은 행과 같은 열에서 도달 칸 수 이내인 칸이다.</summary>
        Cross = 2
    }

    /// <summary>유닛이 선 칸을 기준으로 기본 공격의 표적을 고를 수 있는 칸을 정한다. 로비와 대전이 같은 판정을 쓴다.</summary>
    public readonly struct AttackArea
    {
        public readonly AttackShape Shape;
        /// <summary>유닛의 왼쪽(입구 쪽)으로 닿는 칸 수다.</summary>
        public readonly int Left;
        /// <summary>유닛의 오른쪽(출구 쪽)으로 닿는 칸 수다.</summary>
        public readonly int Right;
        /// <summary>화면 위쪽(행 번호가 작은 쪽)으로 닿는 칸 수다.</summary>
        public readonly int Up;
        /// <summary>화면 아래쪽(행 번호가 큰 쪽)으로 닿는 칸 수다.</summary>
        public readonly int Down;

        /// <summary><paramref name="shape"/> 모양으로 <paramref name="left"/>·<paramref name="right"/>·<paramref name="up"/>·<paramref name="down"/>칸까지 닿는 범위를 만든다.</summary>
        public AttackArea(AttackShape shape, int left, int right, int up, int down)
        {
            Shape = shape;
            Left = left;
            Right = right;
            Up = up;
            Down = down;
        }

        /// <summary>반경 <paramref name="radius"/>칸의 마름모 범위를 만든다. 셀 모양을 기록하지 않던 방어선의 사거리를 복원할 때도 쓴다.</summary>
        public static AttackArea Diamond(int radius) => new AttackArea(AttackShape.Diamond, radius, radius, radius, radius);

        /// <summary>어느 방향으로도 닿지 않아 기본 공격을 하지 않는 범위인지 나타낸다.</summary>
        public bool IsEmpty => Left == 0 && Right == 0 && Up == 0 && Down == 0;

        /// <summary>네 방향 중 가장 멀리 닿는 칸 수다.</summary>
        public int MaxReach => Math.Max(Math.Max(Left, Right), Math.Max(Up, Down));

        /// <summary>유닛을 포함해 범위가 차지하는 가로 칸 수다.</summary>
        public int Columns => Left + Right + 1;

        /// <summary>유닛을 포함해 범위가 차지하는 세로 칸 수다.</summary>
        public int Rows => Up + Down + 1;

        /// <summary>등록된 모양이고 도달 칸 수가 0 이상 <paramref name="maxReach"/> 이하이며, 마름모는 네 방향 반경이 같은지 확인한다.</summary>
        public bool IsValid(int maxReach)
        {
            if (Shape != AttackShape.Diamond && Shape != AttackShape.Rect && Shape != AttackShape.Cross)
            {
                return false;
            }
            if (Left < 0 || Right < 0 || Up < 0 || Down < 0 || MaxReach > maxReach)
            {
                return false;
            }
            return Shape != AttackShape.Diamond || (Left == Right && Left == Up && Left == Down);
        }

        /// <summary>유닛에서 열로 <paramref name="columnDelta"/>, 행으로 <paramref name="rowDelta"/>만큼 떨어진 칸이 범위 안인지 확인한다.
        /// 오른쪽과 아래쪽이 양수이며 유닛이 선 칸은 범위에서 제외한다.</summary>
        public bool Contains(int columnDelta, int rowDelta)
        {
            if (columnDelta == 0 && rowDelta == 0)
            {
                return false;
            }
            bool inColumns = columnDelta >= -Left && columnDelta <= Right;
            bool inRows = rowDelta >= -Up && rowDelta <= Down;
            switch (Shape)
            {
                case AttackShape.Rect:
                    return inColumns && inRows;
                case AttackShape.Cross:
                    return (rowDelta == 0 && inColumns) || (columnDelta == 0 && inRows);
                default:
                    return Math.Abs(columnDelta) + Math.Abs(rowDelta) <= Left;
            }
        }
    }
}
