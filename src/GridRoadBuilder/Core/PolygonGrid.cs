using System;
using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    internal sealed class PolygonDraft
    {
        internal readonly List<Vec2> Points = new List<Vec2>();
        internal bool Closed { get; private set; }
        internal string Error { get; private set; }
        internal void Add(Vec2 p)
        {
            if (Closed) return;
            if (Points.Count > 0 && Vec2.Distance(p, Points[Points.Count-1]) < 1)
            {
                Error = "顶点过近";
                return;
            }
            Points.Add(p);
            Error = null;
        }
        internal bool Close()
        {
            Error = PolygonGrid.Validate(Points);
            return Closed = Error == null;
        }
        internal void Undo()
        {
            if (Closed) Closed = false;
            else if (Points.Count != 0) Points.RemoveAt(Points.Count-1);
            Error = null;
        }
        internal void Clear() { Points.Clear(); Closed = false; Error = null; }
    }

    internal static class PolygonGrid
    {
        private const float Epsilon = .02f;

        internal static string Validate(IList<Vec2> points)
        {
            if (points == null || points.Count < 3) return "至少需要三个不同顶点";
            int n = points.Count;
            double area = 0;
            for (int i = 0; i < n; i++)
            {
                Vec2 a = points[i], b = points[(i+1)%n], c = points[(i+2)%n];
                if (Vec2.Distance(a,b) < .1f) return "存在重合顶点";
                if (Math.Abs(Vec2.Cross(b-a,c-b)) < .001f && Vec2.Dot(b-a,c-b) < 0)
                    return "边界重叠或折返";
                area += Vec2.Cross(a-points[0], b-points[0]);
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    if (CollisionMath.SegmentsIntersect(a,b,points[j],points[(j+1)%n])) return "选区自交，请回退顶点";
                }
            }
            return Math.Abs(area) < 1 ? "选区面积过小" : null;
        }

        internal static bool Contains(IList<Vec2> ring, Vec2 p, bool boundary = true, float tolerance = Epsilon)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                Vec2 a = ring[j], b = ring[i];
                if (CollisionMath.PointToSegmentDistanceSq(p,a,b) <= tolerance * tolerance) return boundary;
                if ((a.Z > p.Z) != (b.Z > p.Z) && p.X < a.X + (b.X-a.X)*(p.Z-a.Z)/(b.Z-a.Z))
                    inside = !inside;
            }
            return inside;
        }

        internal static bool Covers(IList<Vec2> ring, Vec2 a, Vec2 b, float tolerance = Epsilon)
        {
            if (!Contains(ring,a,true,tolerance) || !Contains(ring,b,true,tolerance)) return false;
            // 检查与每条边相交后的完整区间，避免吸附后的路段跨过细小凹口。
            var cuts = new List<float> { 0, 1 };
            for (int i = 0; i < ring.Count; i++)
            {
                Vec2 c = ring[i], d = ring[(i+1)%ring.Count];
                float denom = Vec2.Cross(b-a,d-c);
                if (Math.Abs(denom) < .00001f) continue;
                float t = Vec2.Cross(c-a,d-c) / denom;
                float u = Vec2.Cross(c-a,b-a) / denom;
                if (t > 0 && t < 1 && u >= -.00001f && u <= 1.00001f) cuts.Add(t);
            }
            cuts.Sort();
            for (int i = 1; i < cuts.Count; i++)
                if (!Contains(ring, Vec2.Lerp(a,b,(cuts[i-1]+cuts[i])*.5f),true,tolerance)) return false;
            return true;
        }

        internal static GridPlan Calculate(GridSpec settings, IList<Vec2> points, float degrees)
        {
            string error = Validate(points);
            if (error != null) return GridPlan.Invalid(error);
            double angle = degrees * Math.PI / 180;
            var u = new Vec2((float)Math.Cos(angle),(float)Math.Sin(angle));
            var v = u.PerpendicularLeft;
            float left = float.MaxValue, bottom = float.MaxValue, right = float.MinValue, top = float.MinValue;
            foreach (Vec2 p in points)
            {
                float x = Vec2.Dot(p,u), z = Vec2.Dot(p,v);
                left = Math.Min(left,x);
                right = Math.Max(right,x);
                bottom = Math.Min(bottom,z);
                top = Math.Max(top,z);
            }
            float length = right-left, width = top-bottom;
            if (Math.Min(length,width) < GridSpec.MinDragLengthMeters) return GridPlan.Invalid("选区过窄，无法生成路网");
            var spec = settings.Copy();
            spec.FixedWidth = spec.FixedLength = 0;
            spec.IncludePerimeter = false;
            if (spec.Fit == GridFit.Whole) spec.Fit = GridFit.Free;
            var xs = GridLayoutCalculator.AxisOffsets(spec,true,length);
            var zs = GridLayoutCalculator.AxisOffsets(spec,false,width);
            if (xs.Count < 2 || zs.Count < 2 || (long)xs.Count*zs.Count > 40000)
                return GridPlan.Invalid("选区过大或间距过小");
            var origin = u*left + v*bottom;
            var plan = new GridPlan
            {
                Boundary = new List<Vec2>(points).ToArray(), AxisU = u, AxisV = v, WidthSign = 1,
                RotationDegrees = degrees, LengthMeters = length, WidthMeters = width, Columns = xs.Count, Rows = zs.Count,
                CornerA = origin, CornerB = origin+u*length, CornerC = origin+u*length+v*width, CornerD = origin+v*width,
                Pipes = spec.Pipes, Traffic = spec.Traffic, Reverse = spec.Reverse, Mix = spec.Mix
            };
            var ids = new Dictionary<Vec2,int>();
            EmitLines(plan,spec,true,xs,zs,ids);
            EmitLines(plan,spec,false,zs,xs,ids);
            if (plan.Segments.Count == 0)
                return GridPlan.Invalid("选区内没有足够长的路段，请减小间距或调整方向");
            plan.IsValid = true;
            return plan;
        }

        private static int Node(GridPlan plan, Dictionary<Vec2,int> ids, Vec2 point)
        {
            if (ids.TryGetValue(point,out int id)) return id;
            id = plan.Nodes.Count;
            ids.Add(point,id);
            plan.Nodes.Add(new GridNode { Index = id, Position = point, IsIntersection = true, ColIndex = -1, RowIndex = -1 });
            return id;
        }

        private static void EmitLines(GridPlan plan, GridSpec spec, bool horizontal, List<float> along,
            List<float> across, Dictionary<Vec2,int> ids)
        {
            var u = horizontal ? plan.AxisU : plan.AxisV;
            var v = horizontal ? plan.AxisV : plan.AxisU;
            int period = horizontal ? spec.CollectorEveryRow : spec.CollectorEveryColumn;
            float limit = spec.MaxSegmentLengthMetersLimit > 0 ? spec.MaxSegmentLengthMetersLimit : GridSpec.MaxSegmentLengthMeters;
            var boundary = plan.Boundary;
            for (int line = 1; line < across.Count - 1; line++)
            {
                float offset = across[line];
                var cuts = new List<float>(along);
                for (int i = 0; i < boundary.Length; i++)
                {
                    Vec2 a = boundary[i] - plan.CornerA, b = boundary[(i+1)%boundary.Length] - plan.CornerA;
                    float h0 = Vec2.Dot(a,v)-offset, h1 = Vec2.Dot(b,v)-offset;
                    if (Math.Abs(h0) < Epsilon) cuts.Add(Vec2.Dot(a,u));
                    if (h0*h1 < 0) cuts.Add(Vec2.Dot(Vec2.Lerp(a,b,h0/(h0-h1)),u));
                }
                // 统一落在交点附近的浮点坐标，让两个方向及边界共用一个路口。
                for (int i = along.Count; i < cuts.Count; i++)
                {
                    int at = along.BinarySearch(cuts[i]);
                    if (at >= 0) continue;
                    at = ~at;
                    if (at < along.Count && Math.Abs(along[at]-cuts[i]) < Epsilon) cuts[i] = along[at];
                    else if (at > 0 && Math.Abs(along[at-1]-cuts[i]) < Epsilon) cuts[i] = along[at-1];
                }
                cuts.Sort();
                int first = plan.Segments.Count;
                for (int k = 1; k < cuts.Count; k++)
                {
                    float from = cuts[k-1], to = cuts[k];
                    if (to-from < Epsilon) continue;
                    Vec2 mid = plan.CornerA + u*((from+to)*.5f) + v*offset;
                    if (!Contains(boundary,mid,false)) continue;
                    if (to-from < GridSpec.MinDragLengthMeters - .001f) { plan.ShortSegments++; continue; }
                    int a = Node(plan,ids,Position(plan,horizontal,from,offset));
                    int b = Node(plan,ids,Position(plan,horizontal,to,offset));
                    GridLayoutCalculator.EmitSubdividedSegment(plan,a,b,false,horizontal,limit);
                }
                if (plan.Segments.Count == first) continue;
                if (horizontal) plan.HorizontalRoads++;
                else plan.VerticalRoads++;
                for (int k = first; k < plan.Segments.Count; k++)
                {
                    plan.Segments[k].LineIndex = line;
                    plan.Segments[k].IsCollector = period > 0 && line % period == 0;
                }
            }
        }

        private static Vec2 Position(GridPlan plan, bool horizontal, float t, float offset)
        {
            return plan.CornerA + plan.AxisU * (horizontal ? t : offset) + plan.AxisV * (horizontal ? offset : t);
        }
    }
}
