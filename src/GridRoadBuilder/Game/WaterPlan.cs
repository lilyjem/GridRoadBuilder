using System;
using System.Collections.Generic;
using System.Linq;
using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    internal sealed class WaterNetwork
    {
        internal struct Pipe
        {
            internal Vec2 A,B;
            internal ushort Start,End;
        }

        private readonly SpatialCandidates<Pipe> _index = new SpatialCandidates<Pipe>();
        internal NetInfo Info { get; private set; }

        internal WaterNetwork()
        {
            for (uint i = 0; i < PrefabCollection<NetInfo>.LoadedCount(); i++)
            {
                var item = PrefabCollection<NetInfo>.GetLoaded(i);
                if (item == null || !(item.m_netAI is WaterPipeAI) || item.m_class == null ||
                    item.m_class.m_service != ItemClass.Service.Water || item.m_class.m_level != ItemClass.Level.Level1) continue;
                if (Info == null || item.name == "Water Pipe") Info = item;
            }
            var net = Singleton<NetManager>.instance;
            for (int i = 1; i < net.m_segments.m_size; i++)
            {
                var s = net.m_segments.m_buffer[i];
                if ((s.m_flags & NetSegment.Flags.Created) == 0 || s.Info == null ||
                    !(s.Info.m_netAI is WaterPipeAI) || s.Info.m_class.m_service != ItemClass.Service.Water) continue;
                var curve = new RoadCurve(s,net.m_nodes.m_buffer[s.m_startNode],net.m_nodes.m_buffer[s.m_endNode]);
                int n = curve.Samples;
                for (int k = 0; k < n; k++)
                {
                    var a = RoadCurve.XZ(curve.Position((float)k/n));
                    var b = RoadCurve.XZ(curve.Position((float)(k+1)/n));
                    var pipe = new Pipe { A = a, B = b };
                    if (s.Info.m_class.m_level == Info?.m_class.m_level)
                    {
                        if (k == 0) pipe.Start = s.m_startNode;
                        if (k+1 == n) pipe.End = s.m_endNode;
                    }
                    _index.Add(pipe,a,b,0);
                }
            }
        }

        internal List<Pipe> Near(Vec2 a, Vec2 b, float radius) => _index.Query(a,b,radius);

        internal bool Covers(Vec2 p)
        {
            foreach (var existing in Near(p,p,WaterPlan.Radius))
                if (CollisionMath.PointToSegmentDistanceSq(p,existing.A,existing.B) <= WaterPlan.RadiusSquared) return true;
            return false;
        }

        internal bool Overlaps(Vec2 a, Vec2 b)
        {
            Vec2 axis = (b-a).Normalized;
            foreach (var pipe in Near(a,b,2))
            {
                if (Math.Abs(Vec2.Cross(axis,(pipe.B-pipe.A).Normalized)) > .03f ||
                    Math.Abs(Vec2.Cross(axis,pipe.A-a)) > 2) continue;
                float x = Vec2.Dot(pipe.A-a,axis), y = Vec2.Dot(pipe.B-a,axis);
                if (Math.Min(Vec2.Distance(a,b),Math.Max(x,y)) - Math.Max(0,Math.Min(x,y)) > 1) return true;
            }
            return false;
        }
    }

    internal sealed class WaterPlan
    {
        // 一代 WaterPipeAI.GetEffectRadius 使用 90 米，覆盖估算不代表实际水压或污水处理能力。
        internal const float Radius = 90, RadiusSquared = Radius*Radius;
        internal struct Link
        {
            internal Vector3 Start, End;
            internal ushort Existing;
            internal uint BuildIndex;
        }

        internal readonly List<Link> Links = new List<Link>();
        internal readonly List<Vec2> Gaps = new List<Vec2>();
        internal NetInfo Info;
        internal int Cost, NewNodes;
        private int _groups, _connections, _samples;
        internal bool Connected => _groups > 0 && _connections == _groups;
        internal string Error;
        internal string Status => Error ?? string.Format("水管 ₡{0:N2} · 覆盖约 {1:P0} · 缺口 {2} 处\n{3}，实际供水以游戏为准",
            Cost/100m, 1-Gaps.Count/(double)Math.Max(1,_samples), Gaps.Count,
            Links.Count == 0 ? "未新增管线" : Connected ? "已接入原管网" : _connections == 0 ? "未接入原管网" : "部分未接入");

        internal bool Same(WaterPlan other) => other != null && Info == other.Info &&
            Error == other.Error && Cost == other.Cost && Links.SequenceEqual(other.Links);

        private readonly HashSet<Vec2> _uncovered = new HashSet<Vec2>();
        private readonly SpatialCandidates<Vec2> _sampleIndex = new SpatialCandidates<Vec2>();

        internal static WaterPlan Calculate(GridValidationResult result, WaterNetwork water)
        {
            var pipes = new WaterPlan { Info = water.Info };
            if (pipes.Info == null) { pipes.Error = "未找到普通地下水管，请关闭自动铺管或加载水管"; return pipes; }
            var plan = result.EffectivePlan;
            // 均匀采样选区，每个采样方格边长不超过 32 米。
            int nx = (int)Math.Ceiling(plan.LengthMeters/32), nz = (int)Math.Ceiling(plan.WidthMeters/32);
            for (int x = 0; x < nx; x++)
            for (int z = 0; z < nz; z++)
            {
                var p = plan.CornerA + plan.AxisU * ((x+.5f)*plan.LengthMeters/nx) +
                    plan.AxisV * ((z+.5f)*plan.WidthMeters/nz*plan.WidthSign);
                if (!plan.Contains(p)) continue;
                pipes._samples++;
                if (water.Covers(p)) continue;
                pipes._uncovered.Add(p);
                pipes._sampleIndex.Add(p,p,p,0);
            }
            if (pipes._uncovered.Count == 0) return pipes;

            var positions = result.SnappedPositions;
            var graph = new List<int>[positions.Length];
            for (int i = 0; i < plan.Segments.Count; i++)
            {
                if (result.SegmentFlags[i] != SegmentCollisionFlags.None ||
                    result.SegmentElevations[i] != SegmentElevationMode.Ground) continue;
                var edge = plan.Segments[i];
                int a = edge.StartNodeIndex, b = edge.EndNodeIndex;
                if (water.Overlaps(positions[a],positions[b])) continue;
                if (graph[a] == null) graph[a] = new List<int>();
                if (graph[b] == null) graph[b] = new List<int>();
                graph[a].Add(b);
                graph[b].Add(a);
            }

            var visited = new bool[positions.Length];
            var parent = new int[positions.Length];
            var needed = new bool[positions.Length];
            for (int i = 0; i < graph.Length && pipes._uncovered.Count != 0; i++)
                if (!visited[i] && graph[i] != null)
                    pipes.Route(i,water,positions,graph,visited,parent,needed);
            pipes.Gaps.AddRange(pipes._uncovered);
            pipes._sampleIndex.Clear();
            pipes._uncovered.Clear();
            return pipes;
        }

        // 每个连通片从最近可接的旧节点出发。先按路网广度遍历，再从覆盖新地块的末端回溯，去掉无效支路。
        private void Route(int seed, WaterNetwork water, Vec2[] positions, List<int>[] graph,
            bool[] visited, int[] parent, bool[] needed)
        {
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            int root = seed;
            ushort external = 0;
            float best = RadiusSquared;
            var component = new List<int> { seed };
            visited[seed] = true;
            for (int k = 0; k < component.Count; k++)
            {
                int i = component[k];
                var p = positions[i];
                foreach (int j in graph[i])
                    if (!visited[j]) { visited[j] = true; component.Add(j); }
                foreach (var pipe in water.Near(p,p,Radius))
                {
                    FindConnection(i,p,pipe.Start,nodes,ref best,ref root,ref external);
                    FindConnection(i,p,pipe.End,nodes,ref best,ref root,ref external);
                }
            }
            foreach (int i in component) parent[i] = -1;
            parent[root] = root;
            var order = new List<int> { root };
            for (int k = 0; k < order.Count && _uncovered.Count != 0; k++)
            {
                int a = order[k];
                foreach (int b in graph[a])
                {
                    if (parent[b] != -1) continue;
                    parent[b] = a;
                    order.Add(b);
                    foreach (var sample in _sampleIndex.Query(positions[a],positions[b],Radius))
                        if (_uncovered.Contains(sample) &&
                            CollisionMath.PointToSegmentDistanceSq(sample,positions[a],positions[b]) <= RadiusSquared)
                        {
                            needed[b] = true;
                            _uncovered.Remove(sample);
                        }
                }
            }
            for (int k = order.Count-1; k > 0; k--)
                if (needed[order[k]]) needed[parent[order[k]]] = true;
            if (!needed[root]) return;
            _groups++;
            bool shared = external != 0 && best < 1;
            if (external != 0 && !shared && water.Overlaps(positions[root],RoadCurve.XZ(nodes[external].m_position)))
                external = 0;
            if (external != 0) _connections++;
            if (!shared)
            {
                NewNodes++;
                if (external != 0) Add(nodes[external].m_position,Under(positions[root]),external);
            }
            for (int k = 1; k < order.Count; k++)
            {
                int b = order[k], a = parent[b];
                if (!needed[b]) continue;
                bool attach = a == root && shared;
                Add(attach ? nodes[external].m_position : Under(positions[a]),Under(positions[b]),attach ? external : (ushort)0);
                NewNodes++;
            }
        }

        private static void FindConnection(int index, Vec2 p, ushort id, NetNode[] nodes,
            ref float best, ref int root, ref ushort external)
        {
            if (id == 0 || nodes[id].CountSegments() >= 8) return;
            Vec2 b = RoadCurve.XZ(nodes[id].m_position);
            float d = Vec2.DistanceSq(p,b);
            if (d >= best || (d >= 1 && d < 36)) return;
            bool failed = false;
            if (d >= 1 && GridCollisionChecker.OutsideArea(Singleton<GameAreaManager>.instance,p,b,1,ref failed)) return;
            root = index;
            best = d;
            external = id;
        }

        private static Vector3 Under(Vec2 p)
        {
            var pos = new Vector3(p.X,0,p.Z);
            pos.y = Singleton<TerrainManager>.instance.SampleRawHeightSmooth(pos) - 12;
            return pos;
        }

        private void Add(Vector3 a, Vector3 b, ushort external)
        {
            var link = new Link { Start = a, End = b, Existing = external };
            if (external != 0) link.BuildIndex = Singleton<NetManager>.instance.m_nodes.m_buffer[external].m_buildIndex;
            Links.Add(link);
            try
            {
                int cost = Info.m_netAI.GetConstructionCost(a,b,0,0);
                if (cost < 0) throw new InvalidOperationException();
                Cost = checked(Cost + cost);
            }
            catch (Exception) { Error = "无法核算水管费用，请检查水管预设"; }
        }
    }
}
