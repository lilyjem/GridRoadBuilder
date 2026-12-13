using System;
using System.Collections.Generic;
using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    public sealed class BuildControl
    {
        public volatile bool Cancelled;
        public Action<int, int> Progress;
        public Action<Action> NextFrame;
    }

    /// <summary>
    /// Executes road grid creation, existing-road edge reuse, mid-segment T-junction splits,
    /// auto-connecting, cost deduction, auto-zoning, and undo rollbacks on the simulation thread.
    /// </summary>
    public static class GridRoadBuilderExecutor
    {
        public static void BuildGridAsync(
            GridPlan plan,
            GridValidationResult validation,
            NetInfo perimeterRoad,
            NetInfo interiorRoad,
            GridZoneMode zoneMode,
            bool skipConflictingSegments,
            UndoHistory history,
            Action<bool, string> onCompleted,
            bool zoneOutside = false, BuildControl control = null)
        {
            if (history != null && history.Busy) { onCompleted?.Invoke(false,"正在处理历史记录"); return; }
            RunBuild(plan,validation,perimeterRoad,interiorRoad,zoneMode,skipConflictingSegments,history,onCompleted,
                zoneOutside,control,false);
        }

        public static void RedoLastAsync(UndoHistory history, Action<bool,string> completed, BuildControl control = null)
        {
            var entry = history?.BeginRedo();
            var record = entry as RoadBuildRecord;
            if (record?.Replay == null || record.Perimeter == null || record.Interior == null)
            {
                if (entry != null) history.FinishRedo(null);
                completed?.Invoke(false,"没有可重做的方案或道路资源已卸载");
                return;
            }
            RunBuild(record.Replay.SourcePlan, record.Replay, record.Perimeter, record.Interior, record.ZoneMode,
                record.SkipConflicts, history, (ok,msg) =>
                {
                    if (!ok) history.FinishRedo(null);
                    completed?.Invoke(ok,msg);
                },record.ZoneOutside,control,true);
        }

        private static void RunBuild(GridPlan plan, GridValidationResult validation, NetInfo perimeterRoad,
            NetInfo interiorRoad, GridZoneMode zoneMode, bool skipConflictingSegments, UndoHistory history,
            Action<bool,string> onCompleted, bool zoneOutside, BuildControl control, bool replay)
        {
            if (interiorRoad == null) interiorRoad = perimeterRoad;
            if (perimeterRoad == null) perimeterRoad = interiorRoad;

            if (plan == null || !plan.IsValid || perimeterRoad == null)
            {
                if (onCompleted != null)
                {
                    onCompleted(false, "无效的网格或道路类型 / Invalid grid or road type");
                }
                return;
            }

            SimulationManager sim = Singleton<SimulationManager>.instance;
            if (sim == null)
            {
                if (onCompleted != null)
                {
                    onCompleted(false, "SimulationManager unavailable");
                }
                return;
            }

            int generation = history?.Generation ?? 0;
            RoadTransaction tx = null;
            IEnumerator<int> steps = null;
            int total = 0;
            uint buildIndex = 0;
            Action advance = null;
            advance = () =>
            {
                bool success = false;
                string message;
                try
                {
                    if ((history != null && history.Generation != generation) || (control != null && control.Cancelled)) throw new OperationCanceledException();
                    if (steps == null)
                    {
                        tx = new RoadTransaction();
                        if (validation == null) throw new InvalidOperationException("缺少建造预览");
                        var checker = new GridCollisionChecker();
                        checker.RefreshSnapshot();
                        var source = validation.SourcePlan;
                        if (replay && source.EnclosingRoads != null)
                        {
                            var face = checker.EnclosureAt(source.EnclosurePoint);
                            if (!face.SameBoundary(source.Boundary)) throw new InvalidOperationException("围合边界已变化");
                            source = source.Snapshot();
                            source.EnclosingRoads = face.Segments;
                            source.Boundary = face.Points;
                        }
                        var current = checker.Validate(source, perimeterRoad, interiorRoad,
                            validation.TerrainAdaptation, validation.AutoConnectRoads, validation.NodeRadius, validation.ConnectorLength,
                            validation.MaximumSlope, validation.TargetSlope, validation.Clearance, validation.CollectorRoad);
                        if (current.BuildError != null || validation.BuildError != null)
                            throw new InvalidOperationException(current.BuildError ?? validation.BuildError);
                        if (replay ? !validation.SameReplay(current) : !validation.SameSelection(current))
                            throw new InvalidOperationException("现场已变化，请重新预览");
                        if (!skipConflictingSegments && current.HasConflicts) throw new InvalidOperationException(current.SummaryText);
                        if (current.BuildSegments.Count == 0 && (current.Pipes?.Links.Count ?? 0) == 0 && (zoneMode == GridZoneMode.None || current.ReusedRoads.Count == 0))
                            throw new InvalidOperationException("没有可新建的路段");
                        if (zoneMode == GridZoneMode.Proportional && !current.EffectivePlan.Mix.Valid)
                            throw new InvalidOperationException("分区比例合计必须为 100%");
                        if (zoneMode == GridZoneMode.Proportional || zoneMode == GridZoneMode.ByRoad)
                            current.Zoning = ZonePreview.Estimate(current, zoneMode);
                        tx.CheckCapacity(current);
                        total = current.BuildSegments.Count + current.AutoConnectors.Count + (current.Pipes?.Links.Count ?? 0);
                        steps = Build(tx, current.EffectivePlan, current, perimeterRoad, zoneMode, zoneOutside);
                    }
                    else if (sim.m_currentBuildIndex != buildIndex)
                        throw new InvalidOperationException("分批建造期间城市发生变化，请重新预览");

                    while (steps.MoveNext())
                    {
                        if (control == null || control.NextFrame == null) continue;
                        buildIndex = sim.m_currentBuildIndex;
                        control.Progress?.Invoke(steps.Current, total);
                        control.NextFrame(() => sim.AddAction(advance));
                        return;
                    }
                    if (tx.Record.ChangeCount == 0) throw new InvalidOperationException("没有可填充的分区");
                    control?.Progress?.Invoke(total, total);
                    if (history != null)
                    {
                        tx.Record.Replay = validation.ForReplay();
                        tx.Record.Perimeter = perimeterRoad;
                        tx.Record.Interior = interiorRoad;
                        tx.Record.ZoneMode = zoneMode;
                        tx.Record.SkipConflicts = skipConflictingSegments;
                        tx.Record.ZoneOutside = zoneOutside;
                        if (replay) history.FinishRedo(tx.Record);
                        else history.Push(tx.Record);
                    }
                    message = "已建造: " + tx.Record.Summary;
                    success = true;
                }
                catch (Exception ex)
                {
                    if (!(ex is InvalidOperationException) && !(ex is OperationCanceledException)) Debug.LogException(ex);
                    message = ex is OperationCanceledException ? "已取消建造" : "建造失败: " + ex.Message;
                    try { tx?.Rollback(); }
                    catch (Exception recovery) { message += "，恢复未完成: " + recovery.Message; }
                }
                steps?.Dispose();
                onCompleted?.Invoke(success, message);
            };
            sim.AddAction(advance);
        }

        private static IEnumerator<int> Build(RoadTransaction tx, GridPlan plan, GridValidationResult selection,
            NetInfo perimeter, GridZoneMode zone, bool zoneOutside)
        {
            var nm = Singleton<NetManager>.instance;
            var zm = Singleton<ZoneManager>.instance;
            var roads = new NetInfo[plan.Nodes.Count];
            var resolved = (ushort[])selection.SnappedNodeIds.Clone();
            var types = new List<NetInfo>();
            var tiers = new List<RoadTier>();
            var elevations = new List<SegmentElevationMode>();
            foreach (int i in selection.BuildSegments)
            {
                var seg = plan.Segments[i];
                var mode = selection.SegmentElevations[i];
                var info = selection.SegmentRoads[i];
                types.Add(info);
                tiers.Add(seg.Tier);
                elevations.Add(mode);
                AssignNodeInfoPriority(roads, seg.StartNodeIndex, info, seg.IsPerimeter, mode);
                AssignNodeInfoPriority(roads, seg.EndNodeIndex, info, seg.IsPerimeter, mode);
            }

            foreach (var split in selection.Splits)
                SplitExistingSegmentForNodes(tx, nm, split.Key, split.Value, selection, resolved);

            const int batchSize = 32;
            int total = selection.BuildSegments.Count + selection.AutoConnectors.Count + (selection.Pipes?.Links.Count ?? 0);
            var grid = new List<ushort>();
            foreach (int i in selection.BuildSegments)
            {
                var seg = plan.Segments[i];
                foreach (int node in new[] { seg.StartNodeIndex, seg.EndNodeIndex })
                {
                    if (resolved[node] != 0) continue;
                    var pos = selection.SnappedPositions[node];
                    resolved[node] = tx.RoadNode(roads[node], new Vector3(pos.X, selection.NodeHeights[node], pos.Z),
                        selection.RawTerrainHeights[node]);
                }
                var info = types[grid.Count];
                grid.Add(tx.Segment(info, resolved[seg.StartNodeIndex], resolved[seg.EndNodeIndex],
                    invert: RoadTraffic.Invert(info, selection.Directions[i])));
                if (grid.Count % batchSize == 0 && grid.Count < total) yield return grid.Count;
            }
            foreach (var link in selection.AutoConnectors)
            {
                var info = RoadPrefabCatalog.ResolveEffectiveRoad(perimeter, link.ElevationMode);
                tx.Segment(info, resolved[link.GridNodeIndex], link.ExistingNodeId,
                    invert: RoadTraffic.Invert(info, link.Direction));
                int completed = tx.Record.SegmentIds.Count;
                if (completed % batchSize == 0 && completed < total) yield return completed;
            }

            int roadCount = tx.Record.SegmentIds.Count;
            if (selection.Pipes != null)
            {
                var nodes = new Dictionary<Vec2,ushort>();
                foreach (var pipe in selection.Pipes.Links)
                {
                    ushort from = pipe.Existing;
                    if (from == 0) from = PipeNode(tx, selection.Pipes.Info, pipe.Start, nodes);
                    ushort to = PipeNode(tx, selection.Pipes.Info, pipe.End, nodes);
                    tx.Segment(selection.Pipes.Info,from,to);
                    int completed = tx.Record.SegmentIds.Count;
                    if (completed % batchSize == 0 && completed < total) yield return completed;
                }
            }
            tx.Commit(selection.EstimatedCost, perimeter.m_class, selection.Pipes);
            var allocation = new ZoneAllocation();
            bool zoneRequested = zone != GridZoneMode.None || plan.Segments.Exists(s => s.LocalZone.HasValue);
            if (zm != null && (zoneRequested || tx.Replacements.Count > 0))
                PrepareZoneBlocks(nm, zm, tx.Record, roadCount);
            int cells = zm == null || !zoneRequested ? 0 :
                ApplyAutoZoning(nm, zm, grid, tiers, elevations, zone, plan, selection, tx.Record, zoneOutside, allocation);
            tx.Record.Capture(nm);
            int connections = tx.Junctions.Count + selection.SnappedNodeCount + selection.AutoConnectors.Count;
            tx.Record.Summary = string.Format("{0}×{1} 网格，{2} 段新路，₡{3:N2}，连路 {4}，实际分区 {5} 格",
                plan.Columns, plan.Rows, roadCount, selection.EstimatedCost / 100m, connections, cells);
            if (selection.Pipes != null) tx.Record.Summary += "\n" + selection.Pipes.Status;
            if (zone == GridZoneMode.Proportional || zone == GridZoneMode.ByRoad)
                tx.Record.Summary += "\n实际 " + allocation.Summary;
        }

        private static ushort PipeNode(RoadTransaction tx, NetInfo info, Vector3 p, Dictionary<Vec2,ushort> nodes)
        {
            Vec2 key = RoadCurve.XZ(p);
            if (nodes.TryGetValue(key,out ushort id)) return id;
            id = tx.Node(info,p);
            Singleton<NetManager>.instance.m_nodes.m_buffer[id].m_flags |= NetNode.Flags.Underground;
            nodes.Add(key,id);
            return id;
        }

        private static void SplitExistingSegmentForNodes(RoadTransaction tx, NetManager nm, ushort existingSegId,
            List<int> gridNodeIndices, GridValidationResult validation, ushort[] resolvedNodeIds)
        {
            NetSegment origSeg = nm.m_segments.m_buffer[existingSegId];
            if ((origSeg.m_flags & NetSegment.Flags.Created) == 0 || origSeg.Info == null)
            {
                throw new InvalidOperationException("接入目标无效");
            }

            ushort origStart = origSeg.m_startNode;
            ushort origEnd = origSeg.m_endNode;
            if (origStart == 0 || origEnd == 0)
            {
                throw new InvalidOperationException("接入目标无效");
            }

            gridNodeIndices.Sort((a, b) => validation.SplitT[a].CompareTo(validation.SplitT[b]));
            var original = new SegmentSnapshot(existingSegId,origSeg);
            int firstReplacement = tx.Replacements.Count;
            ushort previous = origStart;
            var direction = origSeg.m_startDirection;
            foreach (int index in gridNodeIndices)
            {
                var xz = validation.SnappedPositions[index];
                var point = new Vector3(xz.X, validation.NodeHeights[index], xz.Z);
                if (Vector3.Distance(point, nm.m_nodes.m_buffer[previous].m_position) < 6f)
                {
                    resolvedNodeIds[index] = previous;
                    continue;
                }
                if (Vector3.Distance(point, nm.m_nodes.m_buffer[origEnd].m_position) < 6f)
                {
                    resolvedNodeIds[index] = origEnd;
                    continue;
                }

                ushort junction = tx.RoadNode(origSeg.Info, point, validation.RawTerrainHeights[index], original);
                resolvedNodeIds[index] = junction;
                var tangent = validation.SplitDirections[index];
                tx.Segment(origSeg.Info, previous, junction, original, direction, -tangent);
                previous = junction;
                direction = tangent;
            }
            if (previous == origStart) return;
            tx.Segment(origSeg.Info, previous, origEnd, original, direction, origSeg.m_endDirection);
            tx.Originals.Add(existingSegId, original);
            if (validation.ReusedRoads.TryGetValue(existingSegId, out RoadTier tier))
            {
                validation.ReusedRoads.Remove(existingSegId);
                for (int i = firstReplacement; i < tx.Replacements.Count; i++)
                    validation.ReusedRoads[tx.Replacements[i]] = tier;
            }
        }

        public static void UndoLastAsync(UndoHistory history, Action<int> onCompleted, Action<string> error = null)
        {
            var sim = Singleton<SimulationManager>.instance;
            if (sim == null || history == null || !history.BeginUndo())
            {
                onCompleted?.Invoke(0);
                return;
            }
            int generation = history.Generation;
            sim.AddAction(() =>
            {
                if (history.Generation != generation) { onCompleted?.Invoke(0); return; }
                int count = 0;
                string reason = null;
                try
                {
                    var record = history.Peek() as RoadBuildRecord;
                    if (record == null) throw new InvalidOperationException("找不到原始建造记录");
                    record.Undo(history, sim);
                    count = record.ChangeCount;
                }
                catch (Exception ex)
                {
                    reason = ex.Message;
                    Debug.LogWarning("[GridRoadBuilder] 撤销未完成 " + reason);
                }
                finally { history.FinishUndo(count > 0); }
                if (reason != null) error?.Invoke(reason);
                onCompleted?.Invoke(count);
            });
        }

        private static void AssignNodeInfoPriority(
            NetInfo[] nodeRoadInfo,
            int nodeIndex,
            NetInfo candidate,
            bool isPerimeter,
            SegmentElevationMode elevMode)
        {
            if (candidate == null) return;
            NetInfo current = nodeRoadInfo[nodeIndex];
            if (current == null)
            {
                nodeRoadInfo[nodeIndex] = candidate;
                return;
            }

            if (current.m_netAI.IsOverground() && !candidate.m_netAI.IsOverground()) return;
            if (elevMode != SegmentElevationMode.Ground || isPerimeter || candidate.m_halfWidth > current.m_halfWidth)
            {
                nodeRoadInfo[nodeIndex] = candidate;
            }
        }

        private static void PrepareZoneBlocks(NetManager nm, ZoneManager zm, RoadBuildRecord record, int roadCount)
        {
            // 原路释放后，游戏会在 CalculateBlock2 从缓存迁移重叠格。先迁移，再填空格、记录撤销快照。
            var ids = new HashSet<ushort>();
            foreach (var segment in record.Replacements)
                ids.UnionWith(SegmentSnapshot.Blocks(nm.m_segments.m_buffer[segment]));
            for (int i = 0; i < roadCount; i++)
                ids.UnionWith(SegmentSnapshot.Blocks(nm.m_segments.m_buffer[record.SegmentIds[i]]));
            ids.Remove(0);
            var blocks = zm.m_blocks.m_buffer;
            foreach (var id in ids) blocks[id].CalculateBlock1(id);
            foreach (var id in ids) blocks[id].CalculateBlock2(id);
            foreach (var id in ids) blocks[id].CalculateBlock3(id);
        }

        private static int ApplyAutoZoning(NetManager nm, ZoneManager zm, List<ushort> grid,
            List<RoadTier> tiers, List<SegmentElevationMode> elevations, GridZoneMode mode,
            GridPlan plan, GridValidationResult selection, RoadBuildRecord record, bool zoneOutside, ZoneAllocation allocation)
        {
            var targets = new Dictionary<ushort, RoadTier>();
            var edited = new Dictionary<ushort, GridZoneMode>();
            var existing = new HashSet<ushort>();
            var outside = new HashSet<ushort>();
            foreach (var pair in selection.ReusedRoads)
            {
                NetSegment road = nm.m_segments.m_buffer[pair.Key];
                if (road.Info.m_netAI.GetType() != typeof(RoadAI)) continue;
                foreach (var id in SegmentSnapshot.Blocks(road))
                {
                    if (id == 0) continue;
                    targets[id] = pair.Value;
                    if (!record.Replacements.Contains(pair.Key)) existing.Add(id);
                }
            }
            for (int i = 0; i < grid.Count; i++)
            {
                if (elevations[i] != SegmentElevationMode.Ground) continue;
                foreach (var id in SegmentSnapshot.Blocks(nm.m_segments.m_buffer[grid[i]]))
                {
                    if (id == 0) continue;
                    if (!targets.TryGetValue(id, out var tier) || tier < tiers[i]) targets[id] = tiers[i];
                    var edge = plan.Segments[selection.BuildSegments[i]];
                    if (edge.LocalZone.HasValue) edited[id] = edge.LocalZone.Value;
                    if (zoneOutside && edge.IsPerimeter) outside.Add(id);
                }
            }

            var blocks = zm.m_blocks.m_buffer;
            int changed = 0;
            foreach (var pair in targets)
            {
                ushort id = pair.Key;
                var block = blocks[id];
                if ((block.m_flags & (ZoneBlock.FLAG_CREATED | ZoneBlock.FLAG_DELETED)) != ZoneBlock.FLAG_CREATED) continue;
                ulong available = ZoneCells.Available(block);
                Vec2 axis = ZoneCells.Axis(block);
                bool dirty = false;
                GridZoneMode? fallback = null;
                var assigned = mode == GridZoneMode.ByRoad ? ZoneMix.ByRoad(pair.Value) :
                    GridAutomation.ResolveSegmentZone(mode, pair.Value == RoadTier.Arterial);
                for (int z = 0; z < block.RowCount; z++)
                for (int x = 0; x < ZoneBlock.COLUMN_COUNT; x++)
                {
                    if ((available & (1UL << (8 * z + x))) == 0 || block.GetZone(x,z) != ItemClass.Zone.Unzoned) continue;
                    var point = ZoneCells.Center(block, axis, x, z);
                    if (!outside.Contains(id) && !plan.Contains(point)) continue;
                    var zone = mode == GridZoneMode.ByRoad ? selection.Zoning.At(point) ?? assigned : assigned;
                    if (mode == GridZoneMode.Proportional)
                    {
                        var expected = selection.Zoning.At(point);
                        if (!expected.HasValue && !fallback.HasValue)
                            fallback = allocation.Next(plan.Mix, 1);
                        zone = expected ?? fallback.Value;
                    }
                    if (edited.TryGetValue(id, out var localZone)) zone = localZone;
                    if (zone == GridZoneMode.None)
                    {
                        allocation.Add(zone, 1);
                        continue;
                    }
                    var value = ResolveTargetZone(zone);
                    if (!blocks[id].SetZone(x,z,value)) continue;
                    allocation.Add(zone, 1);
                    if (existing.Contains(id))
                        record.ZoneEdits.Add(new ZoneEdit(id, block, x, z, value));
                    changed++;
                    dirty = true;
                }
                if (dirty)
                {
                    blocks[id].RefreshZoning(id);
                }
            }
            return changed;
        }

        private static ItemClass.Zone ResolveTargetZone(GridZoneMode resolved)
        {
            switch (resolved)
            {
                case GridZoneMode.ResidentialLow: return ItemClass.Zone.ResidentialLow;
                case GridZoneMode.ResidentialHigh: return ItemClass.Zone.ResidentialHigh;
                case GridZoneMode.CommercialLow: return ItemClass.Zone.CommercialLow;
                case GridZoneMode.CommercialHigh: return ItemClass.Zone.CommercialHigh;
                case GridZoneMode.Industrial: return ItemClass.Zone.Industrial;
                case GridZoneMode.Office: return ItemClass.Zone.Office;
                default:
                    return ItemClass.Zone.Unzoned;
            }
        }
    }
}
