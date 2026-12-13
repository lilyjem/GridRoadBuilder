using System;
using System.Collections.Generic;
using ColossalFramework;
using GridRoadBuilder.Core;

namespace GridRoadBuilder.Game
{
    internal static class ZoneCells
    {
        internal static ulong Available(ZoneBlock block)
        {
            return block.m_valid & ~(block.m_shared | block.m_occupied1 | block.m_occupied2);
        }

        internal static Vec2 Axis(ZoneBlock block)
        {
            return new Vec2((float)Math.Cos(block.m_angle), (float)Math.Sin(block.m_angle)) * GridSpec.CellSizeMeters;
        }

        internal static Vec2 Center(ZoneBlock block, Vec2 axis, int x, int z)
        {
            return RoadCurve.XZ(block.m_position) + axis * (x - 3.5f) + axis.PerpendicularRight * (z - 3.5f);
        }
    }

    internal sealed class ZonePreview
    {
        internal struct Span
        {
            internal Vec2 From, To;
            internal GridZoneMode Mode;
        }

        private const byte Local = 1, Collector = 2, Arterial = 3, Blocked = 4, Road = 5;
        private readonly GridPlan _plan;
        private readonly int _columns, _rows;
        private readonly Vec2 _v;
        private readonly byte[] _cells;
        internal readonly List<Span> Spans = new List<Span>();
        private byte[] _assigned, _edited;
        internal string Distribution { get; private set; }
        internal GridZoneMode? At(Vec2 point)
        {
            var local = LocalPosition(point);
            int x = (int)Math.Floor(local.X / 8), z = (int)Math.Floor(local.Z / 8);
            if (x < 0 || x >= _columns || z < 0 || z >= _rows) return null;
            int value = _assigned[z * _columns + x];
            return value == 0 ? (GridZoneMode?)null : (GridZoneMode)(value - 1);
        }

        internal int TotalCells, RoadCells, Available, Lots;
        internal int Fragments => Available - Lots * 16;
        internal string Description => string.Format("估算可用 {0} 格 · 碎格 {1} · 4×4 地块 {2}\n占选区 {3:P1} · 道路 {4:P1} · 共 {5} 格",
            Available, Fragments, Lots, Available / (double)Math.Max(TotalCells,1), RoadCells / (double)Math.Max(TotalCells,1), TotalCells);

        private ZonePreview(GridPlan plan)
        {
            _plan = plan;
            _v = plan.AxisV * plan.WidthSign;
            _columns = (int)Math.Floor(plan.LengthMeters / 8f + .0001f);
            _rows = (int)Math.Floor(plan.WidthMeters / 8f + .0001f);
            TotalCells = _columns * _rows;
            _cells = new byte[TotalCells];
        }

        internal static ZonePreview Estimate(GridValidationResult result, GridZoneMode mode)
        {
            var plan = result.EffectivePlan;
            var estimate = new ZonePreview(plan);
            foreach (int i in result.BuildSegments)
            {
                if (result.SegmentElevations[i] != SegmentElevationMode.Ground) continue;
                var edge = plan.Segments[i];
                var info = result.SegmentRoads[i];
                if (info == null) continue;
                byte role = (byte)edge.Tier;
                if (!(info.m_netAI is RoadAI ai) || !ai.m_enableZoning) role = 0;
                estimate.MarkRoad(result.SnappedPositions[edge.StartNodeIndex], result.SnappedPositions[edge.EndNodeIndex],
                    info.m_halfWidth, role, edge.LocalZone);
            }

            var net = Singleton<NetManager>.instance;
            var zm = Singleton<ZoneManager>.instance;
            foreach (var pair in result.ReusedRoads)
            {
                var s = net.m_segments.m_buffer[pair.Key];
                if (s.Info.m_netAI.GetType() != typeof(RoadAI)) continue;
                var curve = new RoadCurve(s, net.m_nodes.m_buffer[s.m_startNode], net.m_nodes.m_buffer[s.m_endNode]);
                int samples = curve.Samples;
                for (int k = 0; k < samples; k++)
                    estimate.MarkRoad(RoadCurve.XZ(curve.Position((float)k/samples)),
                        RoadCurve.XZ(curve.Position((float)(k+1)/samples)), s.Info.m_halfWidth, 0);
                if (zm == null) continue;
                foreach (ushort id in SegmentSnapshot.Blocks(s))
                {
                    if (id == 0) continue;
                    var block = zm.m_blocks.m_buffer[id];
                    if ((block.m_flags & (ZoneBlock.FLAG_CREATED | ZoneBlock.FLAG_DELETED)) != ZoneBlock.FLAG_CREATED) continue;
                    ulong valid = ZoneCells.Available(block);
                    var axis = ZoneCells.Axis(block);
                    for (int z = 0; z < block.RowCount; z++)
                    for (int x = 0; x < ZoneBlock.COLUMN_COUNT; x++)
                    {
                        Vec2 point = ZoneCells.Center(block, axis, x, z);
                        if (!plan.Contains(point)) continue;
                        Vec2 p = estimate.LocalPosition(point);
                        int col = (int)(p.X / 8), row = (int)(p.Z / 8);
                        if (col >= estimate._columns || row >= estimate._rows) continue;
                        int key = row * estimate._columns + col;
                        bool empty = (valid & (1UL << (8*z+x))) != 0 && block.GetZone(x,z) == ItemClass.Zone.Unzoned;
                        estimate._cells[key] = Math.Max(estimate._cells[key], empty ? (byte)pair.Value : Blocked);
                    }
                }
            }
            estimate.Summarize(mode);
            return estimate;
        }

        private Vec2 LocalPosition(Vec2 point)
        {
            var d = point - _plan.CornerA;
            return new Vec2(Vec2.Dot(d, _plan.AxisU), Vec2.Dot(d, _v));
        }

        private Vec2 Center(int col, int row)
        {
            return _plan.CornerA + _plan.AxisU * (col * 8 + 4) + _v * (row * 8 + 4);
        }

        // 按选区坐标系投影至 8 米地格，沿地面道路两侧最多各取四格。道路优先于地块。
        private void MarkRoad(Vec2 start, Vec2 end, float halfWidth, byte role, GridZoneMode? local = null)
        {
            Vec2 a = LocalPosition(start), b = LocalPosition(end);
            float length = Vec2.Distance(a,b);
            if (length < .01f) return;
            Vec2 axis = (b - a) / length;
            float reach = halfWidth + (role == 0 ? 0 : 32);
            int left = Math.Max(0, (int)((Math.Min(a.X,b.X) - reach) / 8));
            int right = Math.Min(_columns - 1, (int)((Math.Max(a.X,b.X) + reach) / 8));
            int top = Math.Max(0, (int)((Math.Min(a.Z,b.Z) - reach) / 8));
            int bottom = Math.Min(_rows - 1, (int)((Math.Max(a.Z,b.Z) + reach) / 8));
            for (int z = top; z <= bottom; z++)
            for (int x = left; x <= right; x++)
            {
                var d = new Vec2(x * 8 + 4, z * 8 + 4) - a;
                float along = Vec2.Dot(d,axis);
                if (along < -.001f || along > length + .001f) continue;
                float distance = Math.Abs(Vec2.Dot(d,axis.PerpendicularLeft));
                if (distance >= reach - .001f) continue;
                int key = z * _columns + x;
                if (local.HasValue && role > 0)
                {
                    if (_edited == null) _edited = new byte[_cells.Length];
                    _edited[key] = (byte)(1 + (int)local.Value);
                }
                _cells[key] = Math.Max(_cells[key], distance < halfWidth - .001f ? Road : role);
            }
        }

        private void Summarize(GridZoneMode mode)
        {
            var allocation = new ZoneAllocation();
            var zones = new byte[_cells.Length];
            for (int i = 0; i < _cells.Length; i++)
            {
                if (_plan.Boundary != null)
                {
                    Vec2 p = Center(i % _columns, i / _columns);
                    var u = _plan.AxisU * 4;
                    var v = _v * 4;
                    if (!_plan.Contains(p) || !_plan.Contains(p-u-v) || !_plan.Contains(p+u-v) ||
                        !_plan.Contains(p+u+v) || !_plan.Contains(p-u+v))
                    {
                        TotalCells--;
                        continue;
                    }
                }
                if (_cells[i] == Road) RoadCells++;
                if (_cells[i] < Local || _cells[i] > Arterial) continue;
                Available++;
                var zone = mode == GridZoneMode.ByRoad ? ZoneMix.ByRoad((RoadTier)_cells[i]) :
                    GridAutomation.ResolveSegmentZone(mode, _cells[i] == Arterial);
                if (_edited != null && _edited[i] != 0) zone = (GridZoneMode)(_edited[i] - 1);
                if (mode == GridZoneMode.ByRoad) allocation.Add(zone, 1);
                zones[i] = (byte)(1 + (int)zone);
            }

            _assigned = (byte[])zones.Clone();
            if (mode == GridZoneMode.ByRoad) Distribution = allocation.Summary;
            if (mode == GridZoneMode.Proportional && !_plan.Mix.Valid)
            {
                Distribution = "比例合计必须为 100%";
                return;
            }
            for (int z = 0; z + 4 <= _rows; z++)
            for (int x = 0; x + 4 <= _columns; x++)
            {
                int key = z * _columns + x;
                if (zones[key] == 0) continue;
                bool fits = true;
                for (int r = 0; r < 4 && fits; r++)
                for (int c = 0; c < 4; c++)
                    if (zones[key + r * _columns + c] != zones[key]) { fits = false; break; }
                if (!fits) continue;
                if (mode == GridZoneMode.Proportional)
                {
                    var choice = allocation.Next(_plan.Mix, 16);
                    allocation.Add(choice, 16);
                    for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 4; c++)
                        _assigned[key + r * _columns + c] = (byte)(1 + (int)choice);
                }
                for (int r = 0; r < 4; r++) Array.Clear(zones, key + r * _columns, 4);
                Lots++;
                x += 3;
            }
            if (mode == GridZoneMode.Proportional)
            {
                for (int i = 0; i < zones.Length; i++)
                {
                    if (zones[i] == 0) continue;
                    int size = 1;
                    while (size < 4 && i % _columns + size < _columns && zones[i + size] != 0) size++;
                    var choice = allocation.Next(_plan.Mix, size);
                    allocation.Add(choice, size);
                    for (int j = 0; j < size; j++) _assigned[i+j] = (byte)(1 + (int)choice);
                    i += size - 1;
                }
                Distribution = allocation.Summary;
            }
            if (_edited != null)
                for (int i = 0; i < _assigned.Length; i++)
                    if (_assigned[i] != 0 && _edited[i] != 0) _assigned[i] = _edited[i];
            zones = _assigned;
            // 相同用途的横向连续格合并为一次绘制。完整地块按行贪心放置，不重复占格。
            for (int z = 0; z < _rows; z++)
            for (int x = 0; x < _columns; x++)
            {
                int i = z * _columns + x;
                if (zones[i] == 0) continue;
                int first = x;
                while (x + 1 < _columns && zones[i] == zones[z * _columns + x + 1]) x++;
                Spans.Add(new Span { From = Center(first,z) - _plan.AxisU * .5f,
                    To = Center(x,z) + _plan.AxisU * .5f, Mode = (GridZoneMode)(zones[i] - 1) });
            }
        }
    }
}
