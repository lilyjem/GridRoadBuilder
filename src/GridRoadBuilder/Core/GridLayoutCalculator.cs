using System;
using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    /// <summary>
    /// Computes rotated, subdivided rectangular road grid plans from 3 user points.
    /// </summary>
    public static class GridLayoutCalculator
    {
        /// <summary>
        /// Snaps the heading of A -> rawB to the nearest multiple of angleSnapDegrees while preserving length.
        /// </summary>
        public static Vec2 SnapDirectionEndpoint(Vec2 originA, Vec2 rawB, float angleSnapDegrees)
        {
            Vec2 delta = rawB - originA;
            float len = delta.Length;
            if (angleSnapDegrees <= 0f || len <= 1e-4f)
            {
                return rawB;
            }

            double rawAngle = Math.Atan2(delta.Z, delta.X);
            double stepRad = angleSnapDegrees * (Math.PI / 180.0);
            double snappedAngle = Math.Round(rawAngle / stepRad) * stepRad;

            return new Vec2(
                originA.X + (float)(Math.Cos(snappedAngle) * len),
                originA.Z + (float)(Math.Sin(snappedAngle) * len));
        }

        public static GridPlan Calculate(GridSpec spec)
        {
            if (spec == null)
            {
                return GridPlan.Invalid("Grid specification is null");
            }

            if (!GridSpec.ValidSpan(spec.FixedLength) || !GridSpec.ValidSpan(spec.FixedWidth))
                return GridPlan.Invalid("请输入 16–17280 米，或填 0 跟随鼠标");
            Vec2 pointA = spec.OriginA;
            Vec2 pointB = SnapDirectionEndpoint(pointA, spec.LengthPointB, spec.AngleSnapDegrees);
            Vec2 deltaU = pointB - pointA;
            float length = deltaU.Length;
            if (length < GridSpec.MinDragLengthMeters)
            {
                return GridPlan.Invalid("基线长度至少需要 16 米");
            }

            Vec2 axisU = deltaU / length;
            Vec2 axisV = axisU.PerpendicularLeft;

            float signedWidth = Vec2.Dot(spec.WidthPointC - pointA, axisV);
            float widthSign = signedWidth >= 0f ? 1f : -1f;
            float width = spec.FixedWidth > 0 ? spec.FixedWidth : Math.Abs(signedWidth);
            for (int i = 0; i < (spec.QuarterTurns & 3); i++) axisU = axisU.PerpendicularLeft;
            axisV = axisU.PerpendicularLeft;
            if (width < GridSpec.MinDragLengthMeters)
            {
                return GridPlan.Invalid("网格宽度至少需要 16 米");
            }

            Vec2 signedAxisV = axisV * widthSign;
            float maxSegLen = spec.MaxSegmentLengthMetersLimit > 0f
                ? spec.MaxSegmentLengthMetersLimit
                : GridSpec.MaxSegmentLengthMeters;

            var uOffsets = spec.SharedOffsets == null ? AxisOffsets(spec, true, length) : new List<float>(spec.SharedOffsets);
            var vOffsets = AxisOffsets(spec, false, width);
            if (uOffsets.Count < 2 || vOffsets.Count < 2)
                return GridPlan.Invalid("均分后每个街区至少需要 16 米，请减少行列数");
            length = uOffsets[uOffsets.Count - 1];
            width = vOffsets[vOffsets.Count - 1];

            int colCount = uOffsets.Count;
            int rowCount = vOffsets.Count;
            if (colCount * (long)rowCount > 40000)
                return GridPlan.Invalid("街区过多，请缩小范围或增大间距");

            double rotDeg = Math.Atan2(axisU.Z, axisU.X) * (180.0 / Math.PI);
            rotDeg = ((rotDeg % 360.0) + 360.0) % 360.0;
            if (rotDeg >= 360.0)
            {
                rotDeg = 0.0;
            }

            GridPlan plan = new GridPlan
            {
                UOffsets = uOffsets.ToArray(), VOffsets = vOffsets.ToArray(),
                Transposed = spec.Transposed, SharedEdge = spec.SharedOffsets != null,
                Edges = spec.IncludePerimeter ? spec.Edges : GridEdges.None,
                Pattern = spec.Pattern, Mix = spec.Mix,
                Pipes = spec.Pipes, Traffic = spec.Traffic, Reverse = spec.Reverse,
                AxisU = axisU,
                AxisV = axisV,
                LengthMeters = length,
                WidthMeters = width,
                WidthSign = widthSign,
                RemainderX = Remainder(spec, true, uOffsets),
                RemainderZ = Remainder(spec, false, vOffsets),
                Columns = colCount,
                Rows = rowCount,
                RotationDegrees = (float)rotDeg,
                CornerA = pointA,
                CornerB = pointA + axisU * length,
                CornerC = pointA + axisU * length + signedAxisV * width,
                CornerD = pointA + signedAxisV * width
            };

            if (spec.Pattern != LayoutKind.Cross) return new BranchLayout(plan,spec).Build();

            int[,] intersectionIds = new int[colCount, rowCount];
            for (int c = 0; c < colCount; c++)
            {
                for (int r = 0; r < rowCount; r++)
                {
                    intersectionIds[c, r] = -1;
                }
            }

            for (int axis = 0; axis < 2; axis++)
            {
                bool horizontal = axis == 0;
                int lastLine = (horizontal ? rowCount : colCount) - 1;
                int blocks = (horizontal ? colCount : rowCount) - 1;
                int period = horizontal ? spec.CollectorEveryRow : spec.CollectorEveryColumn;
                int local = 0;
                for (int line = 0; line <= lastLine; line++)
                {
                    bool outer = line == 0 || line == lastLine;
                    if (outer && !spec.HasEdge(!horizontal, line == lastLine)) continue;
                    bool collector = !outer && period > 0 && line % period == 0;
                    if (!outer && !collector) local++;
                    bool limit = !outer && !collector && spec.IncludePerimeter &&
                        spec.LocalAccessEvery > 1 && local % spec.LocalAccessEvery != 0;
                    int firstSegment = plan.Segments.Count;
                    for (int step = 0; step < blocks; step++)
                    {
                        if (limit && ((step == 0 && spec.HasEdge(horizontal, false)) ||
                                      (step == blocks - 1 && spec.HasEdge(horizontal, true)))) continue;
                        int c = horizontal ? step : line;
                        int r = horizontal ? line : step;
                        int n0 = GetOrCreateIntersectionNode(plan, intersectionIds, pointA, axisU, signedAxisV, uOffsets, vOffsets, c, r);
                        int n1 = GetOrCreateIntersectionNode(plan, intersectionIds, pointA, axisU, signedAxisV, uOffsets, vOffsets,
                            c + (horizontal ? 1 : 0), r + (horizontal ? 0 : 1));
                        EmitSubdividedSegment(plan, n0, n1, outer, horizontal, maxSegLen);
                    }
                    if (plan.Segments.Count == firstSegment) continue;
                    if (horizontal) plan.HorizontalRoads++;
                    else plan.VerticalRoads++;
                    for (int i = firstSegment; i < plan.Segments.Count; i++)
                    {
                        plan.Segments[i].LineIndex = line;
                        plan.Segments[i].IsCollector = collector;
                    }
                }
            }

            if (plan.Segments.Count == 0)
            {
                return GridPlan.Invalid("当前选区没有可生成的道路，请开启外围道路或扩大选区");
            }

            plan.IsValid = true;
            return plan;
        }

        public static float PreviewWidth(GridSpec spec)
        {
            float width = Vec2.Dot(spec.WidthPointC - spec.OriginA, (spec.LengthPointB - spec.OriginA).Normalized.PerpendicularLeft);
            if (spec.FixedWidth > 0) return width < 0 ? -spec.FixedWidth : spec.FixedWidth;
            if (spec.Fit != GridFit.Whole || Math.Abs(width) < GridSpec.MinDragLengthMeters) return width;
            return Math.Sign(width) * Offset(spec, false, NearestCount(spec, false, Math.Abs(width)), true);
        }

        // 内部次干道占用左右两个半宽。终点是边界时，即使序号恰好整除也不算次干道。
        private static float Offset(GridSpec spec, bool alongU, int index, bool end)
        {
            float distance = index * Step(spec, alongU);
            if (!spec.AutoSpacing) return distance;
            float edge = spec.PerimeterHalfWidth - spec.RoadHalfWidthMeters;
            if (spec.HasEdge(alongU, false)) distance += edge;
            if (end && spec.HasEdge(alongU, true)) distance += edge;
            int period = alongU ? spec.CollectorEveryColumn : spec.CollectorEveryRow;
            if (period > 0)
            {
                int halves = 2 * ((index - 1) / period);
                if (!end && index % period == 0) halves++;
                distance += halves * (spec.CollectorHalfWidth - spec.RoadHalfWidthMeters);
            }
            return distance;
        }

        private static int NearestCount(GridSpec spec, bool alongU, float span)
        {
            int lower = 1, upper = 2;
            while (Offset(spec, alongU, upper, true) < span && upper < 32768) upper *= 2;
            while (upper - lower > 1)
            {
                int mid = (lower + upper) / 2;
                if (Offset(spec, alongU, mid, true) <= span) lower = mid;
                else upper = mid;
            }
            return span - Offset(spec, alongU, lower, true) + .0001f >= Offset(spec, alongU, upper, true) - span ? upper : lower;
        }

        private static float Step(GridSpec spec, bool horizontal)
        {
            if (!spec.AutoSpacing)
                return GridSpec.ClampSpacing(horizontal ? spec.SpacingXCells : spec.SpacingZCells) * GridSpec.CellSizeMeters;
            float clearCells = horizontal != spec.SwapAxes ? 8f : 16f;
            return clearCells * GridSpec.CellSizeMeters + 2 * spec.RoadHalfWidthMeters;
        }

        private static float Remainder(GridSpec spec, bool horizontal, List<float> offsets)
        {
            if (!spec.AutoSpacing) return 0;
            int n = offsets.Count - 1;
            return offsets[n] - Offset(spec, horizontal, n, true);
        }

        public static List<float> AxisOffsets(GridSpec spec, bool horizontal, float totalSpan)
        {
            int fixedSpan = horizontal ? spec.FixedLength : spec.FixedWidth;
            if (fixedSpan > 0) totalSpan = fixedSpan;
            if (spec.Fit == GridFit.Equal || (spec.Fit == GridFit.Whole && fixedSpan == 0))
            {
                int count = horizontal ? spec.BlocksX : spec.BlocksZ;
                if (count <= 0 || spec.Fit == GridFit.Whole)
                    count = NearestCount(spec, horizontal, totalSpan);
                if (spec.Fit == GridFit.Whole) totalSpan = Offset(spec, horizontal, count, true);
                if (totalSpan + .001f < count * GridSpec.MinDragLengthMeters) return new List<float>();
                var divisions = new List<float>(count + 1);
                divisions.Add(0);
                for (int i = 1; i < count; i++)
                    divisions.Add(spec.Fit == GridFit.Whole ? Offset(spec, horizontal, i, false) : totalSpan * i / count);
                divisions.Add(totalSpan);
                return divisions;
            }
            List<float> offsets = new List<float>();
            offsets.Add(0f);

            for (int k = 1; ; k++)
            {
                float pos = Offset(spec, horizontal, k, false);
                float lastBlock = Offset(spec, horizontal, k + 1, true) - pos;
                float minSliver = Math.Max(GridSpec.MinDragLengthMeters, lastBlock * .45f);
                if (pos > totalSpan - minSliver)
                {
                    break;
                }

                offsets.Add(pos);
            }

            offsets.Add(totalSpan);
            return offsets;
        }

        private static int GetOrCreateIntersectionNode(
            GridPlan plan,
            int[,] intersectionIds,
            Vec2 originA,
            Vec2 axisU,
            Vec2 signedAxisV,
            List<float> uOffsets,
            List<float> vOffsets,
            int col,
            int row)
        {
            int existing = intersectionIds[col, row];
            if (existing >= 0)
            {
                return existing;
            }

            Vec2 pos = originA + axisU * uOffsets[col] + signedAxisV * vOffsets[row];
            int idx = plan.Nodes.Count;
            plan.Nodes.Add(new GridNode
            {
                Index = idx,
                Position = pos,
                IsIntersection = true,
                ColIndex = col,
                RowIndex = row
            });
            intersectionIds[col, row] = idx;
            return idx;
        }

        internal static void EmitSubdividedSegment(
            GridPlan plan,
            int startNodeIndex,
            int endNodeIndex,
            bool isPerimeter,
            bool isHorizontal,
            float maxSegmentLength)
        {
            Vec2 p0 = plan.Nodes[startNodeIndex].Position;
            Vec2 p1 = plan.Nodes[endNodeIndex].Position;
            float dist = Vec2.Distance(p0, p1);
            if (dist <= 1e-3f)
            {
                return;
            }

            if (maxSegmentLength <= 0f || dist <= maxSegmentLength)
            {
                AddSegment(plan, startNodeIndex, endNodeIndex, isPerimeter, isHorizontal, dist);
                return;
            }

            int subdivisions = (int)Math.Ceiling(dist / maxSegmentLength);
            int prevIdx = startNodeIndex;
            for (int s = 1; s < subdivisions; s++)
            {
                float t = (float)s / subdivisions;
                Vec2 midPos = Vec2.Lerp(p0, p1, t);
                int midIdx = plan.Nodes.Count;
                plan.Nodes.Add(new GridNode
                {
                    Index = midIdx,
                    Position = midPos,
                    IsIntersection = false,
                    ColIndex = -1,
                    RowIndex = -1
                });

                float segLen = Vec2.Distance(plan.Nodes[prevIdx].Position, midPos);
                AddSegment(plan, prevIdx, midIdx, isPerimeter, isHorizontal, segLen);
                prevIdx = midIdx;
            }

            float finalLen = Vec2.Distance(plan.Nodes[prevIdx].Position, p1);
            AddSegment(plan, prevIdx, endNodeIndex, isPerimeter, isHorizontal, finalLen);
        }

        private static void AddSegment(
            GridPlan plan,
            int startNodeIndex,
            int endNodeIndex,
            bool isPerimeter,
            bool isHorizontal,
            float lengthMeters)
        {
            int idx = plan.Segments.Count;
            plan.Segments.Add(new GridSegment
            {
                Index = idx,
                StartNodeIndex = startNodeIndex,
                EndNodeIndex = endNodeIndex,
                IsPerimeter = isPerimeter,
                IsHorizontal = isHorizontal,
                LengthMeters = lengthMeters
            });
        }
    }
}
