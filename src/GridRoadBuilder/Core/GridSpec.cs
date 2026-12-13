using System;

namespace GridRoadBuilder.Core
{
    public enum GridFit { Free, Whole, Equal }

    /// <summary>
    /// Input specification for a 3-point rectangular road grid.
    /// </summary>
    public sealed class GridSpec
    {
        public const float CellSizeMeters = 8f;
        public const int MinSpacingCells = 4;
        public const int MaxSpacingCells = 40;
        public const int DefaultSpacingXCells = 10;
        public const int DefaultSpacingZCells = 18;
        public const float MaxSegmentLengthMeters = 96f;
        public const float MinDragLengthMeters = 16f;
        public const float DefaultRoadHalfWidthMeters = 8f;

        public Vec2 OriginA;
        public Vec2 LengthPointB;
        public Vec2 WidthPointC;
        public GridFit Fit;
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
