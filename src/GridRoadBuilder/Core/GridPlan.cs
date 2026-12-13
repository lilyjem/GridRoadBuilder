using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    public sealed class GridNode
    {
        public int Index;
        internal GridNode Copy() => (GridNode)MemberwiseClone();
        public Vec2 Position;
        public bool IntendedEnd;
        public bool IsIntersection;
        public int ColIndex;
        public int RowIndex;
    }

    public sealed class GridSegment
    {
        public int Index;
        public int StartNodeIndex;
        public int EndNodeIndex;
        internal GridSegment Copy() => (GridSegment)MemberwiseClone();
        public bool UnsafeGap;
        public bool IsPerimeter;
        public bool IsCollector;
        internal GridZoneMode? LocalZone;
        internal RoadTier? CustomTier;
        public RoadTier Tier => CustomTier ?? (IsPerimeter ? RoadTier.Arterial : IsCollector ? RoadTier.Collector : RoadTier.Local);
        public int LineIndex;
        public bool IsHorizontal;
        public float LengthMeters;
    }

    /// <summary>
    /// Calculated road grid geometry containing deduplicated nodes and subdivided segments.
    /// </summary>
    public sealed class GridPlan
    {
        public List<GridNode> Nodes { get; private set; } = new List<GridNode>();
        public List<GridSegment> Segments { get; private set; } = new List<GridSegment>();

        internal GridPlan Snapshot()
        {
            var copy = CopyLayout();
            copy.Nodes = Nodes.ConvertAll(n => n.Copy());
            copy.Segments = Segments.ConvertAll(s => s.Copy());
            if (Boundary != null) copy.Boundary = (Vec2[])Boundary.Clone();
            if (EnclosingRoads != null) copy.EnclosingRoads = (ushort[])EnclosingRoads.Clone();
            return copy;
        }

        internal GridPlan CopyLayout()
        {
            var result = (GridPlan)MemberwiseClone();
            result.Nodes = new List<GridNode>(Nodes);
            result.Segments = new List<GridSegment>();
            return result;
        }

        public ZoneMix Mix = ZoneMix.Default;
        public LayoutKind Pattern;
        public float MinJunctionMeters, BranchSpacingMeters, StaggerMeters;
        public bool Pipes;
        public TrafficPattern Traffic;
        public bool Reverse;
        public Vec2 AxisU;
        public Vec2 AxisV;
        public float LengthMeters;
        public float WidthMeters;
        public float WidthSign;
        public float RemainderX, RemainderZ;

        /// <summary>
        /// Number of column road lines (X/U axis divisions).
        /// </summary>
        public int Columns;

        /// <summary>
        /// Number of row road lines (Z/V axis divisions).
        /// </summary>
        public int Rows;
        public int HorizontalRoads, VerticalRoads;

        public float RotationDegrees;
        internal float[] UOffsets, VOffsets;
        internal bool SharedEdge, Transposed;
        internal GridEdges Edges;
        public Vec2[] Boundary;
        internal ushort[] EnclosingRoads;
        internal Vec2 EnclosurePoint = Vec2.Zero;
        public int ShortSegments;
        public Vec2 CornerA;
        public Vec2 CornerB;
        public Vec2 CornerC;
        public Vec2 CornerD;

        public bool IsValid;
        public string InvalidReason;

        public bool Contains(Vec2 point)
        {
            if (Boundary != null) return PolygonGrid.Contains(Boundary,point);
            Vec2 offset = point - CornerA;
            float u = Vec2.Dot(offset, AxisU);
            float v = Vec2.Dot(offset, AxisV) * WidthSign;
            return u >= 0 && u <= LengthMeters && v >= 0 && v <= WidthMeters;
        }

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
