using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    public sealed class GridNode
    {
        public int Index;
        public Vec2 Position;
        public bool IsIntersection;
        public int ColIndex;
        public int RowIndex;
    }

    public sealed class GridSegment
    {
        public int Index;
        public int StartNodeIndex;
        public int EndNodeIndex;
        public bool IsPerimeter;
        public bool IsHorizontal;
        public float LengthMeters;
    }

    /// <summary>
    /// Calculated road grid geometry containing deduplicated nodes and subdivided segments.
    /// </summary>
    public sealed class GridPlan
    {
        public readonly List<GridNode> Nodes = new List<GridNode>();
        public readonly List<GridSegment> Segments = new List<GridSegment>();

        public Vec2 AxisU;
        public Vec2 AxisV;
        public float LengthMeters;
        public float WidthMeters;
        public float WidthSign;

        /// <summary>
        /// Number of column road lines (X/U axis divisions).
        /// </summary>
        public int Columns;

        /// <summary>
        /// Number of row road lines (Z/V axis divisions).
        /// </summary>
        public int Rows;

        public float RotationDegrees;
        public Vec2 CornerA;
        public Vec2 CornerB;
        public Vec2 CornerC;
        public Vec2 CornerD;

        public bool IsValid;
        public string InvalidReason;

        public static GridPlan Invalid(string reason)
        {
            return new GridPlan
            {
                IsValid = false,
                InvalidReason = reason ?? "Invalid grid specification"
            };
        }
    }
}
