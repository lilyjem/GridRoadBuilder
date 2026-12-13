using System;
using System.Collections.Generic;
using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    // 一个模拟线程操作内暂存新增对象。替换段全部建立后才移除原路。
    internal sealed class RoadBuildRecord : GridBuildRecord
    {
        internal readonly List<ushort> Junctions = new List<ushort>();
        internal readonly List<ushort> Replacements = new List<ushort>();
        internal readonly Dictionary<ushort, NetSegment> Originals = new Dictionary<ushort, NetSegment>();
    }

    internal sealed class RoadTransaction
    {
        private readonly SimulationManager _sim = Singleton<SimulationManager>.instance;
        private readonly NetManager _net = Singleton<NetManager>.instance;
        private readonly EconomyManager _economy = Singleton<EconomyManager>.instance;
        internal readonly RoadBuildRecord Record = new RoadBuildRecord();
        internal List<ushort> Junctions => Record.Junctions;
        internal List<ushort> Replacements => Record.Replacements;
        internal Dictionary<ushort, NetSegment> Originals => Record.Originals;

        internal void CheckCapacity(GridValidationResult selection)
        {
            int nodes = 0;
            for (int i = 0; i < selection.NeedNode.Length; i++)
                if (selection.NeedNode[i] && selection.SnappedNodeIds[i] == 0) nodes++;
            int segments = selection.BuildSegments.Count + selection.AutoConnectors.Count +
                           selection.SplitJunctionCount + selection.Splits.Count;
            if (!_net.CheckLimits() || nodes > _net.m_nodes.m_size - _net.m_nodes.ItemCount() ||
                segments > _net.m_segments.m_size - _net.m_segments.ItemCount())
                throw new InvalidOperationException("道路节点或路段容量不足，请缩小范围");
            int cost = selection.EstimatedCost;
            if (cost > 0 && (_economy == null || _economy.PeekResource(EconomyManager.Resource.Construction, cost) < cost))
                throw new InvalidOperationException(string.Format("资金不足，需要 ₡{0:N0}", cost / 100));
        }

        internal ushort Node(NetInfo info, Vector3 position, bool junction = false)
        {
            ushort id = 0;
            try
            {
                if (!_net.CreateNode(out id, ref _sim.m_randomizer, info, position, _sim.m_currentBuildIndex++))
                    throw new InvalidOperationException("创建节点失败");
                return id;
            }
            finally
            {
                if (id != 0) (junction ? Junctions : Record.NodeIds).Add(id);
            }
        }

        internal ushort Segment(NetInfo info, ushort a, ushort b, bool replacement = false,
            Vector3 start = default(Vector3), Vector3 end = default(Vector3), bool invert = false)
        {
            if (a == 0 || b == 0 || a == b) throw new InvalidOperationException("道路端点无效");
            Vector3 dir = _net.m_nodes.m_buffer[b].m_position - _net.m_nodes.m_buffer[a].m_position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) throw new InvalidOperationException("道路端点重合");
            dir.Normalize();
            ushort id = 0;
            try
            {
                if (!_net.CheckLimits() || !_net.CreateSegment(out id, ref _sim.m_randomizer, info, a, b,
                    replacement ? start : dir, replacement ? end : -dir, _sim.m_currentBuildIndex++, 0, invert))
                    throw new InvalidOperationException("创建路段失败");
                return id;
            }
            finally
            {
                // 游戏可能在写回 ID 后初始化车道时抛出异常。
                if (id != 0) (replacement ? Replacements : Record.SegmentIds).Add(id);
            }
        }

        internal void Commit(int cost, ItemClass roadClass)
        {
            if (cost > 0)
            {
                Record.TotalCost = _economy.FetchResource(EconomyManager.Resource.Construction, cost, roadClass);
                if (Record.TotalCost != cost) throw new InvalidOperationException("扣款不足");
            }
            foreach (var original in Originals) _net.ReleaseSegment(original.Key, true);
        }

        internal void Rollback()
        {
            var errors = new List<string>();
            foreach (var ids in new[] { Record.SegmentIds, Replacements })
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    ushort id = ids[i];
                    if ((_net.m_segments.m_buffer[id].m_flags & NetSegment.Flags.Created) != 0)
                        Attempt(() => _net.ReleaseSegment(id, true), errors);
                }
            foreach (var entry in Originals)
            {
                var seg = entry.Value;
                if ((_net.m_segments.m_buffer[entry.Key].m_flags & NetSegment.Flags.Created) != 0) continue;
                Attempt(() =>
                {
                    if (!_net.CreateSegment(out ushort id, ref _sim.m_randomizer, seg.Info, seg.m_startNode, seg.m_endNode,
                        seg.m_startDirection, seg.m_endDirection, seg.m_buildIndex, seg.m_modifiedIndex,
                        (seg.m_flags & NetSegment.Flags.Invert) != 0))
                        throw new InvalidOperationException("无法恢复原路");
                }, errors);
            }
            foreach (var ids in new[] { Record.NodeIds, Junctions })
                foreach (ushort id in ids)
                {
                    var node = _net.m_nodes.m_buffer[id];
                    if ((node.m_flags & NetNode.Flags.Created) != 0 && node.CountSegments() == 0)
                        Attempt(() => _net.ReleaseNode(id), errors);
                }
            if (Record.TotalCost > 0)
                Attempt(() => _economy.AddResource(EconomyManager.Resource.RefundAmount, Record.TotalCost,
                    ItemClass.Service.Road, ItemClass.SubService.None, ItemClass.Level.Level1), errors);
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("，", errors.ToArray()));
        }

        private static void Attempt(Action action, List<string> errors)
        {
            try { action(); }
            catch (Exception ex) { Debug.LogException(ex); errors.Add(ex.Message); }
        }
    }
}
