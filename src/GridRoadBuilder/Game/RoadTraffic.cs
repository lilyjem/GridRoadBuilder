using System.Collections.Generic;
using ColossalFramework;
using GridRoadBuilder.Core;

namespace GridRoadBuilder.Game
{
    internal static class RoadTraffic
    {
        // 0 双向，1 沿端点顺序，-1 逆序，2 表示多段复用路方向相互冲突。
        internal static int LaneDirection(NetInfo info)
        {
            // 游戏初始化预设时已根据行车侧写入最终方向。
            if (info == null || info.m_hasForwardVehicleLanes == info.m_hasBackwardVehicleLanes) return 0;
            return info.m_hasForwardVehicleLanes ? 1 : -1;
        }

        internal static bool Invert(NetInfo info, int direction)
        {
            return direction != 0 && LaneDirection(info) == -direction;
        }

        internal static int Planned(GridPlan plan, GridSegment edge, NetInfo info)
        {
            if (LaneDirection(info) == 0) return 0;
            bool backward = false;
            if (plan.Traffic == TrafficPattern.Loop && edge.IsPerimeter)
                backward = edge.IsHorizontal ? edge.LineIndex != 0 : edge.LineIndex == 0;
            else if (plan.Traffic != TrafficPattern.Forward)
                backward = (edge.LineIndex % 2 != 0) ^ !edge.IsHorizontal;
            return backward ^ plan.Reverse ? -1 : 1;
        }

        internal static int Existing(IEnumerable<ushort> ids, Vec2 delta)
        {
            var net = Singleton<NetManager>.instance;
            int direction = 0;
            foreach (ushort id in ids)
            {
                var s = net.m_segments.m_buffer[id];
                int flow = LaneDirection(s.Info);
                if (flow == 0) continue;
                var a = RoadCurve.XZ(net.m_nodes.m_buffer[s.m_startNode].m_position);
                var b = RoadCurve.XZ(net.m_nodes.m_buffer[s.m_endNode].m_position);
                if ((Vec2.Dot(delta, b - a) < 0) ^ ((s.m_flags & NetSegment.Flags.Invert) != 0)) flow = -flow;
                if (direction != 0 && flow != direction) return 2;
                direction = flow;
            }
            return direction;
        }

        // 仅检查预览范围内的可达性，不假设范围外存在可绕行的道路。
        internal static string Describe(GridPlan plan, GridValidationResult result)
        {
            if (!System.Array.Exists(result.Directions, d => d != 0) &&
                !result.AutoConnectors.Exists(c => c.Direction != 0)) return "";
            int count = plan.Nodes.Count, outside = count;
            var next = new List<int>[count + 1];
            var prev = new List<int>[count + 1];
            bool mixed = false;
            for (int i = 0; i < plan.Segments.Count; i++)
            {
                if (result.SegmentFlags[i] != SegmentCollisionFlags.None) continue;
                var s = plan.Segments[i];
                int direction = result.Directions[i];
                if (direction == 2) { mixed = true; continue; }
                if (direction >= 0) Link(next, prev, s.StartNodeIndex, s.EndNodeIndex);
                if (direction <= 0) Link(next, prev, s.EndNodeIndex, s.StartNodeIndex);
            }
            for (int i = 0; i < count; i++)
            {
                if (!result.NeedNode[i]) continue;
                if (result.SplitTargetSegmentIds[i] != 0)
                {
                    Link(next, prev, outside, i);
                    Link(next, prev, i, outside);
                }
                else if (result.SnappedNodeIds[i] != 0)
                {
                    ushort id = result.SnappedNodeIds[i];
                    var net = Singleton<NetManager>.instance;
                    var node = net.m_nodes.m_buffer[id];
                    for (int j = 0; j < 8; j++)
                    {
                        ushort road = node.GetSegment(j);
                        if (road == 0 || result.ReusedRoads.ContainsKey(road)) continue;
                        var seg = net.m_segments.m_buffer[road];
                        int flow = LaneDirection(seg.Info);
                        if ((seg.m_startNode != id) ^ ((seg.m_flags & NetSegment.Flags.Invert) != 0)) flow = -flow;
                        if (flow >= 0) Link(next, prev, i, outside);
                        if (flow <= 0) Link(next, prev, outside, i);
                    }
                }
            }
            foreach (var link in result.AutoConnectors)
            {
                if (link.Direction >= 0) Link(next, prev, link.GridNodeIndex, outside);
                if (link.Direction <= 0) Link(next, prev, outside, link.GridNodeIndex);
            }
            var incoming = Reachable(next, outside);
            var outgoing = Reachable(prev, outside);
            int trapped = 0, unreachable = 0;
            for (int i = 0; i < count; i++)
            {
                if (!plan.Nodes[i].IsIntersection) continue;
                if (incoming[i] && !outgoing[i] || prev[i] != null && next[i] == null) trapped++;
                if (outgoing[i] && !incoming[i] || next[i] != null && prev[i] == null) unreachable++;
            }
            return (mixed ? "复用路单行方向冲突 " : "") + (trapped > 0 ? "只能进入 " + trapped + " 处 " : "") +
                   (unreachable > 0 ? "只能离开 " + unreachable + " 处 " : "");
        }

        private static void Link(List<int>[] next, List<int>[] prev, int a, int b)
        {
            if (next[a] == null) next[a] = new List<int>();
            if (prev[b] == null) prev[b] = new List<int>();
            next[a].Add(b);
            prev[b].Add(a);
        }

        private static bool[] Reachable(List<int>[] graph, int start)
        {
            var visited = new bool[graph.Length];
            var stack = new Stack<int>();
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (visited[i]) continue;
                visited[i] = true;
                if (graph[i] != null) foreach (int neighbor in graph[i]) stack.Push(neighbor);
            }
            return visited;
        }
    }
}
