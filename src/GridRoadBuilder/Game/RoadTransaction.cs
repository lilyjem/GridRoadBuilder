using System;
using System.Collections.Generic;
using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    // 在模拟线程暂存新增对象。替换段全部建立后才移除原路。
    internal sealed class RoadTransaction
    {
        private readonly SimulationManager _sim = Singleton<SimulationManager>.instance;
        private readonly NetManager _net = Singleton<NetManager>.instance;
        private readonly EconomyManager _economy = Singleton<EconomyManager>.instance;
        internal readonly RoadBuildRecord Record = new RoadBuildRecord();
        internal List<ushort> Junctions => Record.Junctions;
        internal List<ushort> Replacements => Record.Replacements;
        internal Dictionary<ushort, SegmentSnapshot> Originals => Record.Originals;

        private readonly Dictionary<ushort, uint> _segmentBuilds = new Dictionary<ushort, uint>();
        private readonly Dictionary<ushort, uint> _nodeBuilds = new Dictionary<ushort, uint>();

        internal void CheckCapacity(GridValidationResult selection)
        {
            if (!selection.HasCapacity(_net))
                throw new InvalidOperationException("道路节点或路段容量不足，请缩小范围");
            RequireFunds(selection.EstimatedCost);
        }

        private void RequireFunds(int cost)
        {
            if (cost > 0 && (_economy == null || _economy.PeekResource(EconomyManager.Resource.Construction, cost) < cost))
                throw new InvalidOperationException(string.Format("资金不足，需要 ₡{0:N2}", cost / 100m));
        }

        internal ushort Node(NetInfo info, Vector3 position, bool junction = false)
        {
            ushort id = 0;
            uint buildIndex = _sim.m_currentBuildIndex++;
            try
            {
                if (!_net.CreateNode(out id, ref _sim.m_randomizer, info, position, buildIndex))
                    throw new InvalidOperationException("创建节点失败");
                return id;
            }
            finally
            {
                if (id != 0)
                {
                    _nodeBuilds[id] = buildIndex;
                    (junction ? Junctions : Record.NodeIds).Add(id);
                }
            }
        }

        internal ushort RoadNode(NetInfo info, Vector3 point, float terrain, SegmentSnapshot original = null)
        {
            ushort id = Node(info, point, original != null);
            var nodes = _net.m_nodes.m_buffer;
            bool split = original != null;
            if (split)
                nodes[id].m_flags |= nodes[original.Road.m_startNode].m_flags &
                    nodes[original.Road.m_endNode].m_flags & NetNode.Flags.Original;

            // CreateNode 只设置世界坐标，原版道路工具还会单独记录离地高度与贴地状态。
            float elevation = point.y - terrain;
            if (info.m_netAI.IsUnderground())
            {
                nodes[id].m_flags |= NetNode.Flags.Underground;
                nodes[id].m_elevation = split
                    ? (byte)((nodes[original.Road.m_startNode].m_elevation + nodes[original.Road.m_endNode].m_elevation) / 2)
                    : (byte)Math.Min(255, Math.Max(0, Math.Round(-elevation)));
            }
            else if (info.m_netAI.IsOverground() && (split || elevation > .1f))
                nodes[id].m_elevation = (byte)Math.Min(255, Math.Max(1, Math.Round(elevation)));
            else
                nodes[id].m_flags |= NetNode.Flags.OnGround;
            return id;
        }

        internal ushort Segment(NetInfo info, ushort a, ushort b, SegmentSnapshot original = null,
            Vector3 start = default(Vector3), Vector3 end = default(Vector3), bool invert = false)
        {
            if (a == 0 || b == 0 || a == b) throw new InvalidOperationException("道路端点无效");
            Vector3 dir = _net.m_nodes.m_buffer[b].m_position - _net.m_nodes.m_buffer[a].m_position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) throw new InvalidOperationException("道路端点重合");
            dir.Normalize();
            ushort id = 0;
            uint buildIndex = _sim.m_currentBuildIndex++;
            try
            {
                if (!_net.CheckLimits()) throw new InvalidOperationException("路网容量不足");
                bool created = original != null
                    ? original.Create(_net, _sim, out id, a, b, start, end, buildIndex, 0)
                    : _net.CreateSegment(out id, ref _sim.m_randomizer, info, a, b, dir, -dir, buildIndex, 0, invert);
                if (!created)
                    throw new InvalidOperationException("创建路段失败");
                return id;
            }
            finally
            {
                // 游戏可能在写回 ID 后初始化车道时抛出异常。
                if (id != 0)
                {
                    _segmentBuilds[id] = buildIndex;
                    (original != null ? Replacements : Record.SegmentIds).Add(id);
                }
            }
        }

        internal void Commit(int total, ItemClass roadClass, WaterPlan pipes)
        {
            // 分批期间城市会继续支出。原版 FetchResource 即使返回零也可能已扣除请求额。
            RequireFunds(total);
            int cost = total - (pipes?.Cost ?? 0);
            if (cost > 0)
            {
                Record.TotalCost = _economy.FetchResource(EconomyManager.Resource.Construction, cost, roadClass);
                if (Record.TotalCost != cost) throw new InvalidOperationException("扣款不足");
            }
            if (pipes != null && pipes.Cost > 0)
            {
                if (cost > 0) RequireFunds(pipes.Cost);
                Record.PipeCost = _economy.FetchResource(EconomyManager.Resource.Construction, pipes.Cost, pipes.Info.m_class);
                Record.TotalCost += Record.PipeCost;
                if (Record.PipeCost != pipes.Cost) throw new InvalidOperationException("水管扣款不足");
            }
            foreach (var original in Originals) _net.ReleaseSegment(original.Key, true);
        }

        internal void Rollback()
        {
            var errors = new List<string>();
            foreach (var edit in Record.ZoneEdits) Attempt(edit.Restore, errors);
            foreach (var ids in new[] { Record.SegmentIds, Replacements })
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    ushort id = ids[i];
                    if (_net.m_segments.m_buffer[id].m_buildIndex == _segmentBuilds[id] &&
                        (_net.m_segments.m_buffer[id].m_flags & NetSegment.Flags.Created) != 0)
                        Attempt(() => _net.ReleaseSegment(id, true), errors);
                }
            foreach (var entry in Originals)
            {
                if ((_net.m_segments.m_buffer[entry.Key].m_flags & NetSegment.Flags.Created) != 0) continue;
                Attempt(() => entry.Value.Restore(_net, _sim), errors);
            }
            foreach (var ids in new[] { Record.NodeIds, Junctions })
                foreach (ushort id in ids)
                {
                    var node = _net.m_nodes.m_buffer[id];
                    if (node.m_buildIndex == _nodeBuilds[id] && (node.m_flags & NetNode.Flags.Created) != 0 && node.CountSegments() == 0)
                        Attempt(() => _net.ReleaseNode(id), errors);
                }
            if (Record.TotalCost > 0)
                Attempt(() => Record.RefundFailedBuild(_economy), errors);
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("，", errors.ToArray()));
        }

        private static void Attempt(Action action, List<string> errors)
        {
            try { action(); }
            catch (Exception ex) { Debug.LogException(ex); errors.Add(ex.Message); }
        }
    }
}
