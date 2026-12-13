using System;

namespace GridRoadBuilder.Core
{
    [Flags]
    public enum GridEdges { None = 0, AB = 1, BC = 2, CD = 4, DA = 8, All = 15 }

    public enum TrafficPattern { Forward, Alternate, Loop }
    public enum GridFit { Free, Whole, Equal }

    /// <summary>
    /// Input specification for a 3-point rectangular road grid.
    /// </summary>
    public sealed class GridSpec
    {
        public const float CellSizeMeters = 8f;
        public const int MinSpacingCells = 4;
        public const int MaxSpacingCells = 40;
        public const int MinJunctionCells = 6;
        public const int MaxJunctionCells = 20;
        public const int DefaultJunctionCells = 10;
        public const int DefaultBranchCells = 2 * DefaultJunctionCells;
        public const int DefaultSpacingXCells = 10;
        public const int DefaultSpacingZCells = 18;
        public const float MaxSegmentLengthMeters = 96f;
        public const float MinDragLengthMeters = 16f;
        public const float DefaultRoadHalfWidthMeters = 8f;

        internal GridSpec Copy() => (GridSpec)MemberwiseClone();
        internal float[] SharedOffsets;
        internal bool Transposed;
        public Vec2 OriginA;
        public Vec2 LengthPointB;
        public Vec2 WidthPointC;
        public GridFit Fit;
        public ZoneMix Mix = ZoneMix.Default;
        public bool MainAlongV;
        public int Stagger = 32, BranchCells = DefaultBranchCells, JunctionCells = DefaultJunctionCells;
        public LayoutKind Pattern;
        public bool Pipes;
        public TrafficPattern Traffic;
        public bool Reverse;
        public bool AutoSpacing;
        public bool SwapAxes;
        public float PerimeterHalfWidth = DefaultRoadHalfWidthMeters;
        public int CollectorEveryRow, CollectorEveryColumn;
        public float CollectorHalfWidth = DefaultRoadHalfWidthMeters;
        public int LocalAccessEvery = 1;
        public int BlocksX, BlocksZ;
        public int FixedLength, FixedWidth, QuarterTurns;
        public int SpacingXCells = DefaultSpacingXCells;
        public int SpacingZCells = DefaultSpacingZCells;
        public bool IncludePerimeter = true;
        public GridEdges Edges = GridEdges.All;
        public bool HasEdge(bool alongU, bool end)
        {
            GridEdges edge = alongU ? (end ? GridEdges.BC : GridEdges.DA) : (end ? GridEdges.CD : GridEdges.AB);
            return IncludePerimeter && (Edges & edge) != 0;
        }
        public float MaxSegmentLengthMetersLimit = MaxSegmentLengthMeters;
        public float RoadHalfWidthMeters = DefaultRoadHalfWidthMeters;
        public float AngleSnapDegrees;

        public static bool ValidSpan(int metres)
        {
            return metres == 0 || (metres >= MinDragLengthMeters && metres <= 17280);
        }

        public static int ClampSpacing(int cells)
        {
            if (cells < MinSpacingCells)
            {
                return MinSpacingCells;
            }

            if (cells > MaxSpacingCells)
            {
                return MaxSpacingCells;
            }

            return cells;
        }
    }
}
