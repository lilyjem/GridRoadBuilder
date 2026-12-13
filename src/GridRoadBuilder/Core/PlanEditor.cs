using System;
using System.Collections.Generic;
using System.Linq;

namespace GridRoadBuilder.Core
{
    // 编辑副本与预览前的计划分离。整个过程不接触城市对象。
    internal sealed class PlanEditor
    {
        internal GridPlan Plan { get; private set; }
        internal PlanEditor(GridPlan source)
        {
            Plan = source.CopyLayout();
            foreach (var s in source.Segments) Plan.Segments.Add(s.Copy());
        }

        private int Find(Vec2 hit)
        {
            float best = 16*16;
            int found = -1;
            foreach (var s in Plan.Segments)
            {
                float distance = CollisionMath.PointToSegmentDistanceSq(hit,Plan.Nodes[s.StartNodeIndex].Position,
                    Plan.Nodes[s.EndNodeIndex].Position);
                if (distance >= best) continue;
                found = s.Index;
                best = distance;
            }
            return found;
        }

        internal int CornerAt(Vec2 hit)
        {
            var corners = new[] { Plan.CornerA,Plan.CornerB,Plan.CornerC,Plan.CornerD };
            float best = 20 * 20;
            int found = -1;
            for (int i = 0; i < 4; i++)
            {
                float d = Vec2.DistanceSq(hit,corners[i]);
                if (d < best) { found = i; best = d; }
            }
            return found;
        }

        internal bool DeleteAt(Vec2 hit)
        {
            int index = Find(hit);
            if (index < 0 || Plan.Segments.Count <= 1) return false;
            var edge = Plan.Segments[index];
            if (Plan.SharedEdge && edge.IsHorizontal && edge.LineIndex == 0) return false;
            return Transform(Plan.CornerA,Plan.AxisU,Plan.LengthMeters,Plan.WidthMeters,index);
        }

        internal bool ReplaceAt(Vec2 hit, RoadTier tier)
        {
            int index = Find(hit);
            if (index < 0) return false;
            Plan.Segments[index].CustomTier = tier;
            return true;
        }

        internal bool ZoneAt(Vec2 hit, GridZoneMode? mode)
        {
            int index = Find(hit);
            if (index < 0) return false;
            Plan.Segments[index].LocalZone = mode;
            return true;
        }

        internal bool Move(Vec2 offset)
        {
            return Transform(Plan.CornerA + offset,Plan.AxisU,Plan.LengthMeters,Plan.WidthMeters);
        }

        internal bool Rotate(float degrees)
        {
            double angle = degrees*Math.PI/180;
            Vec2 u = Plan.AxisU*(float)Math.Cos(angle) + Plan.AxisV*(float)Math.Sin(angle);
            Vec2 center = (Plan.CornerA+Plan.CornerC)*.5f;
            return Transform(center - u*(Plan.LengthMeters*.5f) - u.PerpendicularLeft*(Plan.WidthSign*Plan.WidthMeters*.5f),
                u, Plan.LengthMeters, Plan.WidthMeters);
        }

        internal bool DragCorner(int corner, Vec2 point)
        {
            if (corner < 0 || corner > 3) return false;
            var u = Plan.AxisU;
            var v = Plan.AxisV * Plan.WidthSign;
            bool left = corner == 0 || corner == 3;
            bool bottom = corner < 2;
            Vec2 fixedPoint = new[] { Plan.CornerC,Plan.CornerD,Plan.CornerA,Plan.CornerB }[corner];
            float length = Vec2.Dot(point-fixedPoint,u) * (left ? -1 : 1);
            float width = Vec2.Dot(point-fixedPoint,v) * (bottom ? -1 : 1);
            return Transform(fixedPoint - u*(left ? length : 0) - v*(bottom ? width : 0),u,length,width);
        }

        private bool Transform(Vec2 origin, Vec2 u, float length, float width, int remove = -1)
        {
            if (remove < 0 && (Plan.SharedEdge || Plan.EnclosingRoads != null)) return false;
            if (length < 16 || width < 16 || length > 17280 || width > 17280) return false;
            var src = Plan;
            var result = src.CopyLayout();
            var v = u.PerpendicularLeft * src.WidthSign;
            float sx = length/src.LengthMeters, sz = width/src.WidthMeters;
            Func<Vec2,Vec2> transform = p => origin + u*(Vec2.Dot(p-src.CornerA,src.AxisU)*sx) +
                v*(Vec2.Dot(p-src.CornerA,src.AxisV)*sz*src.WidthSign);
            result.AxisU = u;
            result.AxisV = u.PerpendicularLeft;
            result.LengthMeters = length;
            result.WidthMeters = width;
            result.CornerA = origin;
            result.CornerB = origin+u*length;
            result.CornerC = result.CornerB+v*width;
            result.CornerD = origin+v*width;
            result.RotationDegrees = ((float)(Math.Atan2(u.Z,u.X)*180/Math.PI)+360)%360;
            if (src.Boundary != null && remove < 0) result.Boundary = Array.ConvertAll(src.Boundary,p=>transform(p));
            if (src.UOffsets != null) result.UOffsets = Array.ConvertAll(src.UOffsets,d=>d*sx);
            if (src.VOffsets != null) result.VOffsets = Array.ConvertAll(src.VOffsets,d=>d*sz);
            result.Nodes.Clear();
            var map = new Dictionary<int,int>();
            foreach (var s in src.Segments)
            {
                if (s.Index == remove) continue;
                foreach (int key in new[] { s.StartNodeIndex, s.EndNodeIndex })
                {
                    if (map.ContainsKey(key)) continue;
                    var node = src.Nodes[key].Copy();
                    node.Index = result.Nodes.Count;
                    if (remove < 0) node.Position = transform(node.Position);
                    map.Add(key,node.Index);
                    result.Nodes.Add(node);
                }
                int a = map[s.StartNodeIndex], b = map[s.EndNodeIndex];
                float distance = Vec2.Distance(result.Nodes[a].Position,result.Nodes[b].Position);
                if (distance < 15.99f && remove < 0) return false;
                int first = result.Segments.Count;
                GridLayoutCalculator.EmitSubdividedSegment(result,a,b,s.IsPerimeter,s.IsHorizontal,GridSpec.MaxSegmentLengthMeters);
                for (int j = first; j < result.Segments.Count; j++)
                {
                    var part = result.Segments[j];
                    part.IsCollector = s.IsCollector;
                    part.LineIndex = s.LineIndex;
                    part.CustomTier = s.CustomTier;
                    part.LocalZone = s.LocalZone;
                }
            }
            result.HorizontalRoads = result.Segments.Where(s=>s.IsHorizontal).Select(s=>s.LineIndex).Distinct().Count();
            result.VerticalRoads = result.Segments.Where(s=>!s.IsHorizontal).Select(s=>s.LineIndex).Distinct().Count();
            Plan = result;
            return true;
        }
    }
}
