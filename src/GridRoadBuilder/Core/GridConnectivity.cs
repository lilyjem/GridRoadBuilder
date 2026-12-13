using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    internal static class GridConnectivity
    {
        private static int Root(int[] parent, int node)
        {
            while (parent[node] != node)
            {
                parent[node] = parent[parent[node]];
                node = parent[node];
            }
            return node;
        }

        // 包含复用边，不包含跳过的边。外部接入点单独统计，不把互不相通的内部片区合并。
        internal static string Describe(GridPlan plan, SegmentCollisionFlags[] conflicts, bool[] reused,
            ushort[] snapped, ushort[] splits, Vec2[] positions, IList<ConnectorLink> connectors)
        {
            int[] parent = new int[plan.Nodes.Count];
            var junctions = new Dictionary<Vec2, int>();
            for (int i = 0; i < parent.Length; i++)
            {
                parent[i] = i;
                if (splits[i] == 0) continue;
                if (junctions.TryGetValue(positions[i], out int other) && splits[i] == splits[other]) parent[i] = other;
                else junctions[positions[i]] = i;
            }
            for (int i = 0; i < plan.Segments.Count; i++)
            {
                if (conflicts[i] != SegmentCollisionFlags.None) continue;
                var edge = plan.Segments[i];
                parent[Root(parent, edge.StartNodeIndex)] = Root(parent, edge.EndNodeIndex);
            }
            var components = new HashSet<int>();
            var connected = new HashSet<int>();
            for (int i = 0; i < plan.Segments.Count; i++)
            {
                if (conflicts[i] != SegmentCollisionFlags.None) continue;
                var edge = plan.Segments[i];
                int a = edge.StartNodeIndex, b = edge.EndNodeIndex;
                int root = Root(parent, a);
                components.Add(root);
                if (reused[i] || snapped[a] != 0 || snapped[b] != 0 || splits[a] != 0 || splits[b] != 0)
                    connected.Add(root);
            }
            foreach (var link in connectors) connected.Add(Root(parent, link.GridNodeIndex));
            string summary = components.Count > 1 ? " · 内部断开 " + components.Count + " 片" : "";
            int isolated = components.Count - connected.Count;
            if (isolated > 0) summary += " · " + isolated + " 片未连接外部路网";
            return summary;
        }
    }
}
