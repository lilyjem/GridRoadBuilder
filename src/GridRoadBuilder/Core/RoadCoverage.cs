using System;
using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    // 以规划道路起点为零点，沿中心线计算已有道路覆盖的米数，路面宽度不参与复用。
    public struct RoadCoverage
    {
        public float From, To;
        private ushort _startNode, _endNode, _firstRoad, _lastRoad;
        public bool Disconnected;
        private const float Epsilon = .01f;

        public static List<RoadCoverage> Measure(Vec2 a, Vec2 b, IList<ExistingRoadSegment> roads,
            float tolerance, float startHeight = float.NaN, float endHeight = float.NaN, List<ushort> matched = null,
            List<RoadCoverage> scratch = null)
        {
            var intervals = scratch ?? new List<RoadCoverage>();
            intervals.Clear();
            float length = Vec2.Distance(a, b);
            if (roads == null || length <= Epsilon) return intervals;
            Vec2 axis = (b - a) / length;
            for (int i = 0; i < roads.Count; i++)
            {
                var road = roads[i];
                Vec2 offset = road.StartPos - a, delta = road.EndPos - road.StartPos;
                float x = Vec2.Dot(offset, axis), span = Vec2.Dot(delta, axis);
                if (Math.Abs(span) < Epsilon || span * span < .99f * delta.LengthSq) continue;
                float from = Math.Max(0, Math.Min(x, x + span));
                float to = Math.Min(length, Math.Max(x, x + span));
                if (to - from <= Epsilon) continue;
                float s = (from - x) / span, t = (to - x) / span;
                if (Math.Abs(Vec2.Cross(axis, offset + delta * s)) > tolerance ||
                    Math.Abs(Vec2.Cross(axis, offset + delta * t)) > tolerance) continue;
                if (!float.IsNaN(startHeight))
                {
                    float dh = road.EndHeight - road.StartHeight;
                    float grade = (endHeight - startHeight) / length;
                    if (Math.Abs(road.StartHeight + s * dh - startHeight - from * grade) > 2f ||
                        Math.Abs(road.StartHeight + t * dh - startHeight - to * grade) > 2f) continue;
                }
                matched?.Add(road.SegmentId);
                intervals.Add(new RoadCoverage
                {
                    From = from, To = to,
                    _firstRoad = road.SegmentId, _lastRoad = road.SegmentId,
                    _startNode = span > 0 ? road.StartId : road.EndId,
                    _endNode = span > 0 ? road.EndId : road.StartId
                });
            }

            intervals.Sort((x,y) => x.From.CompareTo(y.From));
            int count = 0;
            for (int i = 0; i < intervals.Count; i++)
            {
                var next = intervals[i];
                if (count == 0 || next.From > intervals[count - 1].To + Epsilon)
                    intervals[count++] = next;
                else if (next.To > intervals[count - 1].To)
                {
                    var merged = intervals[count - 1];
                    if (merged._lastRoad != next._firstRoad && merged._endNode != 0 && merged._endNode != next._startNode)
                        merged.Disconnected = true;
                    merged.To = next.To;
                    merged._lastRoad = next._lastRoad;
                    merged._endNode = next._endNode;
                    intervals[count - 1] = merged;
                }
            }
            intervals.RemoveRange(count, intervals.Count - count);
            return intervals;
        }

        public static bool Full(List<RoadCoverage> intervals, float length)
        {
            return intervals.Count == 1 && !intervals[0].Disconnected && intervals[0].From < Epsilon && intervals[0].To >= length - Epsilon;
        }

        // 将复用边界插入计划，后续吸附、碰撞、计费和施工都处理相同的子段。
        public static GridPlan Subdivide(GridPlan source, SpatialCandidates<ExistingRoadSegment> roads, Func<Vec2, float> height)
        {
            var plan = source.CopyLayout();
            var intervals = new List<RoadCoverage>();
            var cuts = new List<float>();
            foreach (var seg in source.Segments)
            {
                Vec2 a = source.Nodes[seg.StartNodeIndex].Position, b = source.Nodes[seg.EndNodeIndex].Position;
                float length = Vec2.Distance(a, b);
                var nearby = roads.Query(a,b,1.5f);
                if (nearby.Count == 0)
                {
                    var direct = seg.Copy();
                    direct.Index = plan.Segments.Count;
                    plan.Segments.Add(direct);
                    continue;
                }
                var coverage = Measure(a, b, nearby, 1.5f, height(a), height(b), scratch: intervals);
                cuts.Clear();
                float cursor = 0;
                bool unsafeGap = false;
                foreach (var interval in coverage)
                {
                    if (interval.Disconnected) unsafeGap = true;
                    if (interval.From > Epsilon)
                    {
                        if (interval.From - cursor < GridSpec.MinDragLengthMeters) unsafeGap = true;
                        cuts.Add(interval.From);
                    }
                    if (interval.To < length - Epsilon) cuts.Add(interval.To);
                    cursor = interval.To;
                }
                if (cursor > 0 && length - cursor > Epsilon && length - cursor < GridSpec.MinDragLengthMeters)
                    unsafeGap = true;
                if (unsafeGap) cuts.Clear();
                cuts.Add(length);
                int previous = seg.StartNodeIndex;
                foreach (float cut in cuts)
                {
                    int next = seg.EndNodeIndex;
                    if (cut < length)
                    {
                        next = plan.Nodes.Count;
                        plan.Nodes.Add(new GridNode { Index = next, Position = Vec2.Lerp(a,b,cut/length), ColIndex = -1, RowIndex = -1 });
                    }
                    var piece = seg.Copy();
                    piece.Index = plan.Segments.Count;
                    piece.StartNodeIndex = previous;
                    piece.EndNodeIndex = next;
                    piece.LengthMeters = Vec2.Distance(plan.Nodes[previous].Position, plan.Nodes[next].Position);
                    piece.UnsafeGap = unsafeGap;
                    plan.Segments.Add(piece);
                    previous = next;
                }
            }
            return plan;
        }
    }
}
