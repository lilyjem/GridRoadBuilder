using System;
using System.Collections.Generic;
using System.Linq;
using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    internal sealed class SegmentSnapshot
    {
        internal readonly NetSegment Road;
        private const NetSegment.Flags2 ZoneMask = NetSegment.Flags2.ZoneNone | NetSegment.Flags2.ZoneBoth;
        private const NetSegment.Flags EndpointMask = NetSegment.Flags.YieldStart | NetSegment.Flags.YieldEnd;
        private readonly NetInfo _info;
        private readonly TreeInfo _trees;
        private readonly string _customName;
        private readonly ZoneBlock[] _zones;

        internal SegmentSnapshot(ushort id, NetSegment road)
        {
            Road = road;
            _info = road.Info;
            _trees = road.TreeInfo;
            _customName = CustomName(id,road);
            _zones = Blocks(road).Select(Block).ToArray();
        }

        private static string CustomName(ushort id, NetSegment road)
        {
            if ((road.m_flags & NetSegment.Flags.CustomName) == 0) return null;
            return Singleton<InstanceManager>.instance.GetName(new InstanceID { NetSegment = id });
        }

        internal static ushort[] Blocks(NetSegment s)
        {
            return new[] { s.m_blockStartLeft, s.m_blockStartRight, s.m_blockEndLeft, s.m_blockEndRight };
        }

        private static ZoneBlock Block(ushort id)
        {
            return id == 0 ? default(ZoneBlock) : Singleton<ZoneManager>.instance.m_blocks.m_buffer[id];
        }

        internal bool Matches(ushort id, NetSegment current)
        {
            if ((current.m_flags & NetSegment.Flags.Created) == 0 || current.m_buildIndex != Road.m_buildIndex ||
                current.m_modifiedIndex != Road.m_modifiedIndex || current.Info != _info ||
                current.m_startNode != Road.m_startNode || current.m_endNode != Road.m_endNode ||
                (current.m_flags2 & ZoneMask) != (Road.m_flags2 & ZoneMask) ||
                (current.m_flags & EndpointMask) != (Road.m_flags & EndpointMask) ||
                current.TreeInfo != _trees || CustomName(id,current) != _customName ||
                (current.m_flags & NetSegment.Flags.Invert) != (Road.m_flags & NetSegment.Flags.Invert) ||
                (current.m_startDirection - Road.m_startDirection).sqrMagnitude > .0001f ||
                (current.m_endDirection - Road.m_endDirection).sqrMagnitude > .0001f) return false;
            var ids = Blocks(current);
            for (int i = 0; i < ids.Length; i++)
            {
                var block = Block(ids[i]);
                if (block.m_zone1 != _zones[i].m_zone1 || block.m_zone2 != _zones[i].m_zone2) return false;
            }
            return true;
        }

        internal bool Create(NetManager net, SimulationManager sim, out ushort id, ushort a, ushort b,
            Vector3 start, Vector3 end, uint build, uint modified)
        {
            // RoadAI 在 CreateSegment 内按工具当前的分区开关创建地块，事后改标记无法补回缺少的一侧。
            var previous = NetTool.m_zoneGridFlags;
            var zoning = Road.m_flags2 & ZoneMask;
            try
            {
                NetTool.m_zoneGridFlags = zoning == 0 ? NetSegment.Flags2.ZoneBoth : zoning;
                if (!net.CreateSegment(out id, ref sim.m_randomizer, _info, _trees, a, b, start, end,
                    build, modified, (Road.m_flags & NetSegment.Flags.Invert) != 0)) return false;
            }
            finally { NetTool.m_zoneGridFlags = previous; }

            var segments = net.m_segments.m_buffer;
            var inherited = NetSegment.Flags.Original;
            if (a == Road.m_startNode) inherited |= NetSegment.Flags.YieldStart;
            if (b == Road.m_endNode) inherited |= NetSegment.Flags.YieldEnd;
            segments[id].m_flags |= Road.m_flags & inherited;
            segments[id].m_nameSeed = Road.m_nameSeed;
            segments[id].m_condition = Road.m_condition;
            segments[id].m_wetness = Road.m_wetness;
            if (_customName != null)
            {
                segments[id].m_flags |= NetSegment.Flags.CustomName;
                Singleton<InstanceManager>.instance.SetName(new InstanceID { NetSegment = id }, _customName);
            }
            return true;
        }

        internal ushort Restore(NetManager net, SimulationManager sim)
        {
            ushort id = 0;
            try
            {
                if (!Create(net, sim, out id, Road.m_startNode, Road.m_endNode,
                    Road.m_startDirection, Road.m_endDirection, Road.m_buildIndex, Road.m_modifiedIndex))
                    throw new InvalidOperationException("没有足够的路段容量或端点连接位来恢复原路");
                net.m_segments.m_buffer[id].m_flags2 = Road.m_flags2;
                var ids = Blocks(net.m_segments.m_buffer[id]);
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] == 0)
                    {
                        if (_zones[i].m_zone1 != 0 || _zones[i].m_zone2 != 0)
                            throw new InvalidOperationException("无法还原原路分区");
                        continue;
                    }
                    var blocks = Singleton<ZoneManager>.instance.m_blocks.m_buffer;
                    blocks[ids[i]].m_zone1 = _zones[i].m_zone1;
                    blocks[ids[i]].m_zone2 = _zones[i].m_zone2;
                    blocks[ids[i]].RefreshZoning(ids[i]);
                }
                net.UpdateSegment(id);
                return id;
            }
            catch
            {
                if (id != 0 && (net.m_segments.m_buffer[id].m_flags & NetSegment.Flags.Created) != 0)
                    net.ReleaseSegment(id, true);
                throw;
            }
        }
    }

    internal sealed class ZoneEdit
    {
        private readonly ushort _id, _segment;
        private readonly int _x, _z;
        private readonly uint _build;
        private readonly ItemClass.Zone _zone;
        private bool _restored;

        internal ZoneEdit(ushort id, ZoneBlock before, int x, int z, ItemClass.Zone zone)
        {
            _id = id;
            _segment = before.m_segment;
            _build = before.m_buildIndex;
            _x = x;
            _z = z;
            _zone = zone;
        }

        internal void Validate()
        {
            if (_restored) return;
            var block = Singleton<ZoneManager>.instance.m_blocks.m_buffer[_id];
            if (block.m_buildIndex != _build || block.m_segment != _segment || block.GetZone(_x, _z) != _zone)
                throw new InvalidOperationException("复用道路的分区已被修改");
        }

        internal void Restore()
        {
            if (_restored) return;
            Validate();
            var blocks = Singleton<ZoneManager>.instance.m_blocks.m_buffer;
            blocks[_id].SetZone(_x, _z, ItemClass.Zone.Unzoned);
            _restored = true;
            blocks[_id].RefreshZoning(_id);
        }
    }

    internal sealed class RoadBuildRecord : GridBuildRecord
    {
        public override int ChangeCount => base.ChangeCount + ZoneEdits.Count;
        internal readonly List<ZoneEdit> ZoneEdits = new List<ZoneEdit>();
        internal readonly List<ushort> Junctions = new List<ushort>();
        internal readonly List<ushort> Replacements = new List<ushort>();
        internal readonly Dictionary<ushort, SegmentSnapshot> Originals = new Dictionary<ushort, SegmentSnapshot>();
        private readonly Dictionary<ushort, SegmentSnapshot> _created = new Dictionary<ushort, SegmentSnapshot>();
        private readonly Dictionary<ushort, NetNode> _nodes = new Dictionary<ushort, NetNode>();
        private readonly Dictionary<ushort, ushort> _restored = new Dictionary<ushort, ushort>();
        internal GridValidationResult Replay;
        internal NetInfo Perimeter, Interior;
        internal GridZoneMode ZoneMode;
        internal bool SkipConflicts, ZoneOutside;
        internal int PipeCost;
        private int _refunded, _pipeRefunded;
        private readonly HashSet<ushort> _removedNodes = new HashSet<ushort>();

        internal void Capture(NetManager net)
        {
            foreach (var id in SegmentIds.Concat(Replacements))
            {
                var seg = net.m_segments.m_buffer[id];
                _created.Add(id, new SegmentSnapshot(id,seg));
                _nodes[seg.m_startNode] = net.m_nodes.m_buffer[seg.m_startNode];
                _nodes[seg.m_endNode] = net.m_nodes.m_buffer[seg.m_endNode];
            }
        }

        // 还原原路时游戏可能分配新 ID。仅更新属于同一次创建的早期历史。
        internal override void Remap(ushort oldId, ushort newId, uint buildIndex)
        {
            if (!_created.TryGetValue(oldId, out var snapshot) || snapshot.Road.m_buildIndex != buildIndex) return;
            _created.Remove(oldId);
            _created.Add(newId, snapshot);
            foreach (var ids in new[] { SegmentIds, Replacements })
            {
                int index = ids.IndexOf(oldId);
                if (index >= 0) ids[index] = newId;
            }
        }

        private void ValidateUndo(NetManager net)
        {
            foreach (var edit in ZoneEdits) edit.Validate();
            foreach (var item in _created)
                if (!item.Value.Matches(item.Key,net.m_segments.m_buffer[item.Key]))
                    throw new InvalidOperationException("路段或分区已更改，保留现状");
            foreach (var restored in _restored)
                if (!Originals[restored.Key].Matches(restored.Value,net.m_segments.m_buffer[restored.Value]))
                    throw new InvalidOperationException("已恢复的路段发生变化");
            foreach (var item in _nodes)
            {
                if (_removedNodes.Contains(item.Key)) continue;
                var node = net.m_nodes.m_buffer[item.Key];
                if ((node.m_flags & NetNode.Flags.Created) == 0 || node.m_buildIndex != item.Value.m_buildIndex ||
                    (node.m_position - item.Value.m_position).sqrMagnitude > .0001f)
                    throw new InvalidOperationException("道路端点已变化，保留现状");
            }
            foreach (var id in NodeIds.Concat(Junctions))
            {
                if (_removedNodes.Contains(id)) continue;
                var node = net.m_nodes.m_buffer[id];
                for (int i = 0; i < 8; i++)
                {
                    ushort segment = node.GetSegment(i);
                    if (segment != 0 && !_created.ContainsKey(segment))
                        throw new InvalidOperationException("节点上有后来接入的道路，保留现状");
                }
            }
        }

        internal void Undo(UndoHistory history, SimulationManager sim)
        {
            var net = Singleton<NetManager>.instance;
            var economy = Singleton<EconomyManager>.instance;
            if (net == null || (TotalCost > 0 && economy == null))
                throw new InvalidOperationException("路网或资金系统不可用");
            ValidateUndo(net);
            // 先把所有原路接好，再移除本次新建内容。失败时保留进度，重试不重复建路或退款。
            var staged = new Dictionary<ushort, ushort>();
            try
            {
                foreach (var entry in Originals)
                    if (!_restored.ContainsKey(entry.Key)) staged.Add(entry.Key, entry.Value.Restore(net, sim));
            }
            catch
            {
                foreach (var id in staged.Values) net.ReleaseSegment(id, true);
                throw;
            }
            foreach (var item in staged) _restored.Add(item.Key, item.Value);
            foreach (var edit in ZoneEdits) edit.Restore();
            foreach (var id in _created.Keys.ToArray())
            {
                try { net.ReleaseSegment(id, true); }
                finally
                {
                    if ((net.m_segments.m_buffer[id].m_flags & NetSegment.Flags.Created) == 0) _created.Remove(id);
                }
            }
            if (_created.Count > 0) throw new InvalidOperationException("部分路段仍在使用中");
            foreach (var id in NodeIds.Concat(Junctions))
            {
                if (_removedNodes.Contains(id)) continue;
                if (net.m_nodes.m_buffer[id].CountSegments() != 0) throw new InvalidOperationException("节点仍有连接");
                try { net.ReleaseNode(id); }
                finally
                {
                    if ((net.m_nodes.m_buffer[id].m_flags & NetNode.Flags.Created) == 0) _removedNodes.Add(id);
                }
                if (!_removedNodes.Contains(id)) throw new InvalidOperationException("节点未移除");
            }
            foreach (var pair in _restored) history.Remap(pair.Key, pair.Value, Originals[pair.Key].Road.m_buildIndex);
            if (RefundBalance(economy) > 0)
                throw new InvalidOperationException("退款尚未完成，请再次撤销以退回余额");
        }

        internal void RefundFailedBuild(EconomyManager economy)
        {
            // 失败建造不在撤销栈里。仅在确实收到部分退款时重试，并限制单帧调用次数。
            int remaining = TotalCost;
            for (int attempt = 0; attempt < 32; attempt++)
            {
                int before = remaining;
                remaining = RefundBalance(economy);
                if (remaining == 0) return;
                if (remaining >= before) break;
            }
            throw new InvalidOperationException(string.Format("资金系统仍有 ₡{0:N2} 未退回，请核对余额", remaining / 100m));
        }

        private int RefundBalance(EconomyManager economy)
        {
            int roads = TotalCost - PipeCost;
            if (roads > _refunded)
                _refunded += economy.AddResource(EconomyManager.Resource.RefundAmount, roads - _refunded,
                    ItemClass.Service.Road, ItemClass.SubService.None, ItemClass.Level.Level1);
            if (PipeCost > _pipeRefunded)
                _pipeRefunded += economy.AddResource(EconomyManager.Resource.RefundAmount, PipeCost - _pipeRefunded,
                    ItemClass.Service.Water, ItemClass.SubService.None, ItemClass.Level.Level1);
            return TotalCost - _refunded - _pipeRefunded;
        }
    }
}
