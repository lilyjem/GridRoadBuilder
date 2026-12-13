using System;
using System.Collections.Generic;
using System.Linq;
using ColossalFramework;
using GridRoadBuilder.Core;

namespace GridRoadBuilder.Game
{
    internal sealed class RoadEnclosure
    {
        internal Vec2[] Points;
        internal ushort[] Segments;
        internal Vec2 Click;
        internal float Angle;
        internal string Error, Note;
        private float _area;

        internal bool SameBoundary(Vec2[] previous)
        {
            if (Error != null || Points.Length != previous.Length) return false;
            int offset = Array.IndexOf(Points,previous[0]);
            if (offset < 0) return false;
            for (int i = 0; i < previous.Length; i++)
                if (!previous[i].Equals(Points[(i+offset)%Points.Length])) return false;
            return true;
        }

        internal GridPlan Fill(GridSpec spec, float degrees)
        {
            if (Error != null) return GridPlan.Invalid(Error);
            var grid = PolygonGrid.Calculate(spec, Points, degrees);
            grid.EnclosingRoads = Segments;
            grid.EnclosurePoint = Click;
            return grid;
        }

        private sealed class Arc
        {
            internal ushort Road, To;
            internal bool Reverse, Visited;
            internal Arc Twin;
            internal double Bearing;
        }

        private static Arc Add(Dictionary<ushort,List<Arc>> graph, ushort id, ushort from, ushort to,
            bool reverse, Vec2 direction)
        {
            var arc = new Arc { Road = id, To = to, Reverse = reverse,
                Bearing = Math.Atan2(direction.Z,direction.X) };
            if (!graph.TryGetValue(from, out var list)) graph.Add(from, list = new List<Arc>());
            list.Add(arc);
            return arc;
        }

        internal static RoadEnclosure Find(Vec2 click, Dictionary<ushort,RoadCurve> curves)
        {
            var net = Singleton<NetManager>.instance;
            var terrain = Singleton<TerrainManager>.instance;
            var graph = new Dictionary<ushort,List<Arc>>();
            bool layered = false;
            foreach (var pair in curves)
            {
                var edge = net.m_segments.m_buffer[pair.Key];
                if ((edge.m_flags & NetSegment.Flags.Created) == 0 || edge.Info == null) continue;
                var a = net.m_nodes.m_buffer[edge.m_startNode];
                var b = net.m_nodes.m_buffer[edge.m_endNode];
                var curve = pair.Value;
                if (!(edge.Info.m_netAI is RoadAI) || ((a.m_flags|b.m_flags)&NetNode.Flags.Underground)!=0 ||
                    (terrain != null && (Math.Abs(a.m_position.y-terrain.SampleRawHeightSmooth(a.m_position)) > 4 ||
                                         Math.Abs(b.m_position.y-terrain.SampleRawHeightSmooth(b.m_position)) > 4)))
                {
                    if (CollisionMath.PointToSegmentDistanceSq(click,RoadCurve.XZ(a.m_position),RoadCurve.XZ(b.m_position)) < 1024*1024)
                        layered = true;
                    continue;
                }

                var f = Add(graph,pair.Key,edge.m_startNode,edge.m_endNode,false,
                    RoadCurve.XZ(curve.Position(.01f)-a.m_position));
                var r = Add(graph,pair.Key,edge.m_endNode,edge.m_startNode,true,
                    RoadCurve.XZ(curve.Position(.99f)-b.m_position));
                f.Twin = r;
                r.Twin = f;
            }
            foreach (var list in graph.Values) list.Sort((a,b) => a.Bearing.CompareTo(b.Bearing));

            // 从每条有向边沿左侧面走一圈，按真实节点相连，几何交叉本身不算路口。
            var faces = new List<RoadEnclosure>();
            foreach (var list in graph.Values)
            foreach (var first in list)
            {
                if (first.Visited) continue;
                var ring = new List<Arc>();
                Arc arc = first;
                while (!arc.Visited)
                {
                    arc.Visited = true;
                    if (ring.Count > 0 && ring[ring.Count-1] == arc.Twin) ring.RemoveAt(ring.Count-1);
                    else ring.Add(arc);
                    var exits = graph[arc.To];
                    arc = exits[(exits.IndexOf(arc.Twin) + exits.Count - 1) % exits.Count];
                }
                if (arc != first) continue;
                int lo = 0, hi = ring.Count - 1;
                while (lo < hi && ring[lo] == ring[hi].Twin) { lo++; hi--; }
                if (hi-lo < 1) continue;
                var points = new List<Vec2>();
                var ids = new List<ushort>();
                float longest = 0, angle = 0;
                for (int i = lo; i <= hi; i++)
                {
                    var item = ring[i];
                    var curve = curves[item.Road];
                    var delta = RoadCurve.XZ(curve.Position(1)-curve.Position(0));
                    if (delta.LengthSq > longest)
                    {
                        longest = delta.LengthSq;
                        angle = ((float)(Math.Atan2(delta.Z,delta.X)*180/Math.PI) + 180) % 180;
                    }
                    ids.Add(item.Road);
                    int samples = curve.Samples;
                    for (int j = 0; j < samples; j++)
                    {
                        float t = (float)j / samples;
                        points.Add(RoadCurve.XZ(curve.Position(item.Reverse ? 1-t : t)));
                    }
                }
                float area = 0;
                for (int i = 2; i < points.Count; i++)
                    area += Vec2.Cross(points[i-1]-points[0],points[i]-points[0]);
                if (area <= 1) continue;
                faces.Add(new RoadEnclosure { Click = click, Segments = ids.ToArray(), Points = points.ToArray(),
                    Angle = angle, _area = area });
            }

            var found = faces.Where(f=>PolygonGrid.Contains(f.Points,click,false)).OrderBy(f=>f._area).ToList();
            if (found.Count == 0)
                return new RoadEnclosure { Error = "未找到封闭的同层道路，请检查开口或点击区域内部" +
                    (layered ? "，已排除高架及跨层路段" : "") };
            var face = found[0];
            if (PolygonGrid.Validate(face.Points) != null || faces.Any(f=>f != face &&
                f._area < face._area && PolygonGrid.Contains(face.Points,f.Points[0],false)))
                return new RoadEnclosure { Error = "存在嵌套或相交边界，无法确定填充范围，请选择内层街区" };
            face.Note = (found.Count > 1 ? "嵌套区域，已选最内层 · " : "") +
                (layered ? "已排除附近高架及跨层道路 · " : "") + "复用边路 " + face.Segments.Length + " 段";
            return face;
        }
    }
}
