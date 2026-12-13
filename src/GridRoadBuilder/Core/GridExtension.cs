using System;

namespace GridRoadBuilder.Core
{
    internal sealed class GridExtension
    {
        internal Vec2 A, B;
        internal GridEdges Edge;
        private Vec2 _outward;
        private bool _transposed;
        private float[] _offsets;

        internal static GridExtension Pick(GridPlan last, Vec2 point)
        {
            if (last == null || last.Boundary != null || last.UOffsets == null) return null;
            float best = 20 * 20;
            GridExtension chosen = null;
            for (int i = 0; i < 4; i++)
            {
                var edge = (GridEdges)(1 << i);
                if ((last.Edges & edge) == 0) continue;
                Vec2 a = i == 1 ? last.CornerB : i == 2 ? last.CornerD : last.CornerA;
                Vec2 b = i == 0 ? last.CornerB : i == 3 ? last.CornerD : last.CornerC;
                float d = CollisionMath.PointToSegmentDistanceSq(point,a,b);
                if (d > best) continue;
                best = d;
                bool vertical = (i & 1) != 0;
                chosen = new GridExtension
                {
                    A = a, B = b, Edge = edge,
                    _outward = (vertical ? last.AxisU : last.AxisV * last.WidthSign) * (i == 1 || i == 2 ? 1 : -1),
                    _transposed = last.Transposed ^ vertical,
                    _offsets = vertical ? last.VOffsets : last.UOffsets
                };
            }
            return chosen;
        }

        internal GridSpec Extend(GridSpec settings, Vec2 hover)
        {
            var spec = settings.Copy();
            spec.OriginA = A;
            spec.LengthPointB = B;
            spec.WidthPointC = A + _outward * Math.Max(0, Vec2.Dot(hover-A,_outward));
            spec.QuarterTurns = 0;
            spec.AngleSnapDegrees = 0;
            spec.IncludePerimeter = true;
            spec.Edges |= GridEdges.AB;
            spec.SharedOffsets = _offsets;
            spec.Transposed = _transposed;
            if (_transposed)
            {
                spec.FixedWidth = settings.FixedLength;
                spec.BlocksZ = settings.BlocksX;
                spec.SpacingZCells = settings.SpacingXCells;
                spec.SwapAxes = !settings.SwapAxes;
                spec.MainAlongV = !settings.MainAlongV;
                spec.CollectorEveryColumn = settings.CollectorEveryRow;
                spec.CollectorEveryRow = settings.CollectorEveryColumn;
            }
            spec.FixedLength = 0;
            if (spec.FixedWidth > 0) spec.WidthPointC = A + _outward * spec.FixedWidth;
            return spec;
        }
    }
}
