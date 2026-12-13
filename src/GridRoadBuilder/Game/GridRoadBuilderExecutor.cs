using System;
using System.Collections.Generic;
using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    /// <summary>
    /// Executes road grid creation, existing-road edge reuse, mid-segment T-junction splits,
    /// auto-connecting, cost deduction, auto-zoning, and undo rollbacks on the simulation thread.
    /// </summary>
    public static class GridRoadBuilderExecutor
    {
        private struct SplitEntry
        {
            public int GridNodeIndex;
            public float T;
            public Vector3 Position;
        }

        public static void BuildGridAsync(
            GridPlan plan,
            GridValidationResult validation,
            NetInfo perimeterRoad,
            NetInfo interiorRoad,
            GridZoneMode zoneMode,
            bool skipConflictingSegments,
            UndoHistory history,
            Action<bool, string> onCompleted)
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

            sim.AddAction(() =>
            {
                var tx = new RoadTransaction();
                bool success = false;
                string message;
                try
                {
                    if (validation == null) throw new InvalidOperationException("缺少建造预览");
                    var checker = new GridCollisionChecker();
                    checker.RefreshSnapshot();
                    var current = checker.Validate(plan, perimeterRoad, interiorRoad,
                        validation.TerrainAdaptation, validation.AutoConnectRoads);
                    if (!validation.SameSelection(current)) throw new InvalidOperationException("现场已变化，请重新预览");
                    if (!skipConflictingSegments && current.HasConflicts) throw new InvalidOperationException(current.SummaryText);
                    if (current.BuildSegments.Count == 0) throw new InvalidOperationException("没有可新建的路段");
                    tx.CheckCapacity(current);
                    Build(tx, plan, current, perimeterRoad, interiorRoad, zoneMode);
                    tx.Commit(current.EstimatedCost, perimeterRoad.m_class);
                    history?.Push(tx.Record);
                    message = "已建造: " + tx.Record.Summary;
                    success = true;
                }
                catch (Exception ex)
                {
                    if (!(ex is InvalidOperationException)) Debug.LogException(ex);
                    message = "建造失败: " + ex.Message;
                    try { tx.Rollback(); }
                    catch (Exception recovery) { message += "，恢复未完成: " + recovery.Message; }
                }
                onCompleted?.Invoke(success, message);
            });
        }

        private static void Build(RoadTransaction tx, GridPlan plan, GridValidationResult selection,
            NetInfo perimeter, NetInfo interior, GridZoneMode zone)
        {
            var nm = Singleton<NetManager>.instance;
            var zm = Singleton<ZoneManager>.instance;
            var roads = new NetInfo[plan.Nodes.Count];
            var resolved = (ushort[])selection.SnappedNodeIds.Clone();
            var types = new List<NetInfo>();
            var outer = new List<bool>();
            var elevations = new List<SegmentElevationMode>();
            foreach (int i in selection.BuildSegments)
            {
                var seg = plan.Segments[i];
                var mode = selection.SegmentElevations[i];
                var info = RoadPrefabCatalog.ResolveEffectiveRoad(seg.IsPerimeter ? perimeter : interior, mode);
                types.Add(info);
                outer.Add(seg.IsPerimeter);
                elevations.Add(mode);
                AssignNodeInfoPriority(roads, seg.StartNodeIndex, info, seg.IsPerimeter, mode);
                AssignNodeInfoPriority(roads, seg.EndNodeIndex, info, seg.IsPerimeter, mode);
            }

            foreach (var split in selection.Splits)
                SplitExistingSegmentForNodes(tx, nm, split.Key, split.Value, plan, selection, resolved);

            for (int i = 0; i < resolved.Length; i++)
            {
                if (!selection.NeedNode[i] || resolved[i] != 0) continue;
                var pos = selection.SnappedPositions[i];
                resolved[i] = tx.Node(roads[i], new Vector3(pos.X, selection.NodeHeights[i], pos.Z));
            }

            var grid = new List<ushort>();
            foreach (int i in selection.BuildSegments)
            {
                var seg = plan.Segments[i];
                grid.Add(tx.Segment(types[grid.Count], resolved[seg.StartNodeIndex], resolved[seg.EndNodeIndex]));
            }
            foreach (var link in selection.AutoConnectors)
                tx.Segment(RoadPrefabCatalog.ResolveEffectiveRoad(perimeter, link.ElevationMode),
                    resolved[link.GridNodeIndex], link.ExistingNodeId);

            int blocks = zone == GridZoneMode.None || zm == null ? 0 :
                ApplyAutoZoning(nm, zm, grid, outer, elevations, zone);
            int connections = tx.Junctions.Count + selection.SnappedNodeCount + selection.AutoConnectors.Count;
            tx.Record.Summary = string.Format("{0}×{1} 网格，{2} 段新路，₡{3:N0}，连路 {4}，分区 {5} 块",
                plan.Columns, plan.Rows, tx.Record.SegmentIds.Count, selection.EstimatedCost / 100, connections, blocks);
        }

        private static void SplitExistingSegmentForNodes(RoadTransaction tx, NetManager nm, ushort existingSegId,
            List<int> gridNodeIndices, GridPlan plan, GridValidationResult validation, ushort[] resolvedNodeIds)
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

            NetInfo origInfo = origSeg.Info;
            Vector3 startPos = nm.m_nodes.m_buffer[origStart].m_position;
            Vector3 endPos = nm.m_nodes.m_buffer[origEnd].m_position;
            Vector3 segVec = endPos - startPos;
            segVec.y = 0f;
            float segLenSq = segVec.sqrMagnitude;
            if (segLenSq < 1e-2f)
            {
                throw new InvalidOperationException("接入目标无效");
            }

            List<SplitEntry> entries = new List<SplitEntry>();
            for (int i = 0; i < gridNodeIndices.Count; i++)
            {
                int gIdx = gridNodeIndices[i];
                Vec2 xz = validation.SnappedPositions != null && gIdx < validation.SnappedPositions.Length
                    ? validation.SnappedPositions[gIdx]
                    : plan.Nodes[gIdx].Position;
                float y = validation.NodeHeights != null && gIdx < validation.NodeHeights.Length
                    ? validation.NodeHeights[gIdx]
                    : startPos.y;
                Vector3 closest = origSeg.GetClosestPosition(new Vector3(xz.X, y, xz.Z));
                Vector3 rel = closest - startPos;
                rel.y = 0f;
                float t = Vector3.Dot(rel, segVec) / segLenSq;
                entries.Add(new SplitEntry
                {
                    GridNodeIndex = gIdx,
                    T = t,
                    Position = closest
                });
            }

            entries.Sort((a, b) => a.T.CompareTo(b.T));

            List<ushort> chainNodes = new List<ushort>();
            chainNodes.Add(origStart);


            for (int i = 0; i < entries.Count; i++)
            {
                SplitEntry e = entries[i];
                if (Vector3.Distance(e.Position, startPos) < 6f)
                {
                    resolvedNodeIds[e.GridNodeIndex] = origStart;
                    continue;
                }
                if (Vector3.Distance(e.Position, endPos) < 6f)
                {
                    resolvedNodeIds[e.GridNodeIndex] = origEnd;
                    continue;
                }

                ushort prevNode = chainNodes[chainNodes.Count - 1];
                Vector3 prevPos = nm.m_nodes.m_buffer[prevNode].m_position;
                if (Vector3.Distance(e.Position, prevPos) < 6f)
                {
                    resolvedNodeIds[e.GridNodeIndex] = prevNode;
                    continue;
                }

                ushort junctionId = tx.Node(origInfo, e.Position, true);
                resolvedNodeIds[e.GridNodeIndex] = junctionId;
                chainNodes.Add(junctionId);
            }

            if (chainNodes.Count == 1) return;
            chainNodes.Add(origEnd);
            tx.Originals.Add(existingSegId, origSeg);
            for (int i = 1; i < chainNodes.Count; i++)
                tx.Segment(origInfo, chainNodes[i - 1], chainNodes[i], true);
        }

        public static void UndoLastAsync(UndoHistory history, Action<int> onCompleted)
        {
            if (history == null)
            {
                if (onCompleted != null)
                {
                    onCompleted(0);
                }
                return;
            }

            GridBuildRecord record;
            if (!history.TryPop(out record) || record == null)
            {
                if (onCompleted != null)
                {
                    onCompleted(0);
                }
                return;
            }

            SimulationManager sim = Singleton<SimulationManager>.instance;
            if (sim == null)
            {
                if (onCompleted != null)
                {
                    onCompleted(0);
                }
                return;
            }

            sim.AddAction(() =>
            {
                int releasedCount = 0;
                try
                {
                    NetManager nm = Singleton<NetManager>.instance;
                    if (nm != null)
                    {
                        for (int i = record.SegmentIds.Count - 1; i >= 0; i--)
                        {
                            ushort segId = record.SegmentIds[i];
                            if (segId != 0 && (nm.m_segments.m_buffer[segId].m_flags & NetSegment.Flags.Created) != 0)
                            {
                                try
                                {
                                    nm.ReleaseSegment(segId, false);
                                    releasedCount++;
                                }
                                catch (Exception ex)
                                {
                                    Debug.LogWarning("[GridRoadBuilder] Failed to release segment " + segId + ": " + ex.Message);
                                }
                            }
                        }

                        for (int i = record.NodeIds.Count - 1; i >= 0; i--)
                        {
                            ushort nodeId = record.NodeIds[i];
                            if (nodeId != 0 && (nm.m_nodes.m_buffer[nodeId].m_flags & NetNode.Flags.Created) != 0)
                            {
                                try
                                {
                                    nm.ReleaseNode(nodeId);
                                    releasedCount++;
                                }
                                catch (Exception ex)
                                {
                                    Debug.LogWarning("[GridRoadBuilder] Failed to release node " + nodeId + ": " + ex.Message);
                                }
                            }
                        }
                    }

                    EconomyManager em = Singleton<EconomyManager>.instance;
                    if (em != null && releasedCount > 0 && record.TotalCost > 0)
                    {
                        em.AddResource(
                            EconomyManager.Resource.RefundAmount,
                            record.TotalCost,
                            ItemClass.Service.Road,
                            ItemClass.SubService.None,
                            ItemClass.Level.Level1);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }

                if (onCompleted != null)
                {
                    onCompleted(releasedCount);
                }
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

            if (elevMode != SegmentElevationMode.Ground || isPerimeter || candidate.m_halfWidth > current.m_halfWidth)
            {
                nodeRoadInfo[nodeIndex] = candidate;
            }
        }

        private static int ApplyAutoZoning(
            NetManager nm,
            ZoneManager zm,
            List<ushort> segmentIds,
            List<bool> isPerimeterList,
            List<SegmentElevationMode> elevList,
            GridZoneMode mode)
        {
            int zonedBlocks = 0;
            HashSet<ushort> visitedBlocks = new HashSet<ushort>();

            for (int i = 0; i < segmentIds.Count; i++)
            {
                if (elevList[i] != SegmentElevationMode.Ground)
                {
                    continue;
                }

                ushort segId = segmentIds[i];
                if (segId == 0 || (nm.m_segments.m_buffer[segId].m_flags & NetSegment.Flags.Created) == 0)
                {
                    continue;
                }

                ItemClass.Zone targetZone = ResolveTargetZone(mode, isPerimeterList[i]);
                if (targetZone == ItemClass.Zone.Unzoned || targetZone == ItemClass.Zone.None)
                {
                    continue;
                }

                NetSegment seg = nm.m_segments.m_buffer[segId];
                zonedBlocks += ZoneSingleBlock(zm, seg.m_blockStartLeft, targetZone, visitedBlocks);
                zonedBlocks += ZoneSingleBlock(zm, seg.m_blockStartRight, targetZone, visitedBlocks);
                zonedBlocks += ZoneSingleBlock(zm, seg.m_blockEndLeft, targetZone, visitedBlocks);
                zonedBlocks += ZoneSingleBlock(zm, seg.m_blockEndRight, targetZone, visitedBlocks);
            }

            return zonedBlocks;
        }

        private static int ZoneSingleBlock(
            ZoneManager zm,
            ushort blockId,
            ItemClass.Zone targetZone,
            HashSet<ushort> visitedBlocks)
        {
            if (blockId == 0 || !visitedBlocks.Add(blockId))
            {
                return 0;
            }

            ZoneBlock block = zm.m_blocks.m_buffer[blockId];
            if ((block.m_flags & ZoneBlock.FLAG_CREATED) == 0)
            {
                return 0;
            }

            int rows = block.RowCount;
            bool changed = false;
            for (int z = 0; z < rows; z++)
            {
                for (int x = 0; x < ZoneBlock.COLUMN_COUNT; x++)
                {
                    if (zm.m_blocks.m_buffer[blockId].SetZone(x, z, targetZone))
                    {
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                zm.m_blocks.m_buffer[blockId].RefreshZoning(blockId);
                return 1;
            }

            return 0;
        }

        private static ItemClass.Zone ResolveTargetZone(GridZoneMode mode, bool isPerimeter)
        {
            GridZoneMode resolved = GridAutomation.ResolveSegmentZone(mode, isPerimeter);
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
