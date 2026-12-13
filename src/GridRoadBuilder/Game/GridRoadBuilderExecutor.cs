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
                try
                {
                    NetManager nm = Singleton<NetManager>.instance;
                    TerrainManager tm = Singleton<TerrainManager>.instance;
                    EconomyManager em = Singleton<EconomyManager>.instance;
                    ZoneManager zm = Singleton<ZoneManager>.instance;
                    if (nm == null || tm == null)
                    {
                        if (onCompleted != null)
                        {
                            onCompleted(false, "NetManager or TerrainManager unavailable");
                        }
                        return;
                    }

                    bool[] includeSegment = new bool[plan.Segments.Count];
                    bool[] needNode = new bool[plan.Nodes.Count];
                    NetInfo[] nodeRoadInfo = new NetInfo[plan.Nodes.Count];
                    int plannedCount = 0;

                    for (int i = 0; i < plan.Segments.Count; i++)
                    {
                        bool reuseExisting = validation != null &&
                                             validation.SegmentReuseExisting != null &&
                                             i < validation.SegmentReuseExisting.Length &&
                                             validation.SegmentReuseExisting[i];
                        if (reuseExisting)
                        {
                            continue;
                        }

                        bool hasConflict = validation != null &&
                                           validation.SegmentFlags != null &&
                                           i < validation.SegmentFlags.Length &&
                                           validation.SegmentFlags[i] != SegmentCollisionFlags.None;

                        if (hasConflict && skipConflictingSegments)
                        {
                            continue;
                        }

                        includeSegment[i] = true;
                        GridSegment seg = plan.Segments[i];
                        needNode[seg.StartNodeIndex] = true;
                        needNode[seg.EndNodeIndex] = true;

                        SegmentElevationMode elevMode = GetElevationMode(validation, i);
                        NetInfo segInfo = RoadPrefabCatalog.ResolveEffectiveRoad(
                            seg.IsPerimeter ? perimeterRoad : interiorRoad,
                            elevMode);
                        AssignNodeInfoPriority(nodeRoadInfo, seg.StartNodeIndex, segInfo, seg.IsPerimeter, elevMode);
                        AssignNodeInfoPriority(nodeRoadInfo, seg.EndNodeIndex, segInfo, seg.IsPerimeter, elevMode);

                        plannedCount++;
                    }

                    if (plannedCount == 0)
                    {
                        if (onCompleted != null)
                        {
                            onCompleted(false, "没有可新建的路段（全部重合或存在碰撞）");
                        }
                        return;
                    }

                    int totalCost = validation != null ? Math.Max(0, validation.EstimatedCost) : 0;
                    if (em != null && totalCost > 0)
                    {
                        int available = em.PeekResource(EconomyManager.Resource.Construction, totalCost);
                        if (available < totalCost)
                        {
                            if (onCompleted != null)
                            {
                                onCompleted(false, string.Format("资金不足，需要 ₡{0:N0}", totalCost / 100));
                            }
                            return;
                        }

                        em.FetchResource(EconomyManager.Resource.Construction, totalCost, perimeterRoad.m_class);
                    }

                    GridBuildRecord record = new GridBuildRecord
                    {
                        TotalCost = totalCost
                    };
                    ushort[] resolvedNodeIds = new ushort[plan.Nodes.Count];
                    List<ushort> nodesToUpdate = new List<ushort>();

                    // 1) Process mid-segment splits on existing roads so perpendicular grid roads form real T-junctions
                    int splitBuilt = 0;
                    if (validation != null && validation.SplitTargetSegmentIds != null)
                    {
                        Dictionary<ushort, List<int>> splitsBySeg = new Dictionary<ushort, List<int>>();
                        for (int i = 0; i < plan.Nodes.Count; i++)
                        {
                            if (!needNode[i]) continue;
                            ushort targetSeg = i < validation.SplitTargetSegmentIds.Length ? validation.SplitTargetSegmentIds[i] : (ushort)0;
                            if (targetSeg == 0) continue;

                            List<int> list;
                            if (!splitsBySeg.TryGetValue(targetSeg, out list))
                            {
                                list = new List<int>();
                                splitsBySeg[targetSeg] = list;
                            }
                            list.Add(i);
                        }

                        foreach (KeyValuePair<ushort, List<int>> kv in splitsBySeg)
                        {
                            splitBuilt += SplitExistingSegmentForNodes(
                                nm,
                                sim,
                                kv.Key,
                                kv.Value,
                                plan,
                                validation,
                                resolvedNodeIds,
                                nodesToUpdate);
                        }
                    }

                    // 2) Resolve snapped existing nodes or create new grid nodes
                    for (int i = 0; i < plan.Nodes.Count; i++)
                    {
                        if (!needNode[i] || resolvedNodeIds[i] != 0)
                        {
                            continue;
                        }

                        ushort snappedId = validation != null &&
                                           validation.SnappedNodeIds != null &&
                                           i < validation.SnappedNodeIds.Length
                            ? validation.SnappedNodeIds[i]
                            : (ushort)0;

                        if (snappedId != 0 && (nm.m_nodes.m_buffer[snappedId].m_flags & NetNode.Flags.Created) != 0)
                        {
                            resolvedNodeIds[i] = snappedId;
                            nodesToUpdate.Add(snappedId);
                            continue;
                        }

                        Vec2 xz = validation != null && validation.SnappedPositions != null && i < validation.SnappedPositions.Length
                            ? validation.SnappedPositions[i]
                            : plan.Nodes[i].Position;
                        Vector3 pos = new Vector3(xz.X, 0f, xz.Z);
                        pos.y = validation != null && validation.NodeHeights != null && i < validation.NodeHeights.Length
                            ? validation.NodeHeights[i]
                            : tm.SampleRawHeightSmooth(pos);

                        NetInfo nInfo = nodeRoadInfo[i] ?? interiorRoad;
                        ushort nodeId;
                        if (nm.CreateNode(out nodeId, ref sim.m_randomizer, nInfo, pos, sim.m_currentBuildIndex++))
                        {
                            resolvedNodeIds[i] = nodeId;
                            record.NodeIds.Add(nodeId);
                            nodesToUpdate.Add(nodeId);
                        }
                    }

                    // 3) Create new grid segments
                    List<ushort> createdGridSegments = new List<ushort>();
                    List<bool> createdSegmentIsPerimeter = new List<bool>();
                    List<SegmentElevationMode> createdSegmentElevation = new List<SegmentElevationMode>();

                    for (int i = 0; i < plan.Segments.Count; i++)
                    {
                        if (!includeSegment[i])
                        {
                            continue;
                        }

                        GridSegment seg = plan.Segments[i];
                        ushort nA = resolvedNodeIds[seg.StartNodeIndex];
                        ushort nB = resolvedNodeIds[seg.EndNodeIndex];
                        if (nA == 0 || nB == 0 || nA == nB)
                        {
                            continue;
                        }

                        Vector3 posA = nm.m_nodes.m_buffer[nA].m_position;
                        Vector3 posB = nm.m_nodes.m_buffer[nB].m_position;
                        Vector3 dir = posB - posA;
                        dir.y = 0f;
                        if (dir.sqrMagnitude < 1e-4f)
                        {
                            continue;
                        }
                        dir.Normalize();

                        SegmentElevationMode elevMode = GetElevationMode(validation, i);
                        NetInfo segInfo = RoadPrefabCatalog.ResolveEffectiveRoad(
                            seg.IsPerimeter ? perimeterRoad : interiorRoad,
                            elevMode);

                        ushort segId;
                        if (nm.CreateSegment(out segId, ref sim.m_randomizer, segInfo, nA, nB, dir, -dir, sim.m_currentBuildIndex++, 0, false))
                        {
                            record.SegmentIds.Add(segId);
                            createdGridSegments.Add(segId);
                            createdSegmentIsPerimeter.Add(seg.IsPerimeter);
                            createdSegmentElevation.Add(elevMode);
                            nm.UpdateSegment(segId);
                        }
                    }

                    // 4) Build auto-connect stubs to nearby existing road nodes
                    int connectorBuilt = 0;
                    if (validation != null && validation.AutoConnectors != null)
                    {
                        for (int i = 0; i < validation.AutoConnectors.Count; i++)
                        {
                            ConnectorLink link = validation.AutoConnectors[i];
                            ushort nA = link.GridNodeIndex >= 0 && link.GridNodeIndex < resolvedNodeIds.Length
                                ? resolvedNodeIds[link.GridNodeIndex]
                                : (ushort)0;
                            ushort nB = link.ExistingNodeId;
                            if (nA == 0 || nB == 0 || nA == nB)
                            {
                                continue;
                            }

                            if ((nm.m_nodes.m_buffer[nB].m_flags & NetNode.Flags.Created) == 0)
                            {
                                continue;
                            }

                            Vector3 posA = nm.m_nodes.m_buffer[nA].m_position;
                            Vector3 posB = nm.m_nodes.m_buffer[nB].m_position;
                            Vector3 dir = posB - posA;
                            dir.y = 0f;
                            if (dir.sqrMagnitude < 1e-4f)
                            {
                                continue;
                            }
                            dir.Normalize();

                            NetInfo connInfo = RoadPrefabCatalog.ResolveEffectiveRoad(perimeterRoad, link.ElevationMode);
                            ushort connSegId;
                            if (nm.CreateSegment(out connSegId, ref sim.m_randomizer, connInfo, nA, nB, dir, -dir, sim.m_currentBuildIndex++, 0, false))
                            {
                                record.SegmentIds.Add(connSegId);
                                nm.UpdateSegment(connSegId);
                                nodesToUpdate.Add(nB);
                                connectorBuilt++;
                            }
                        }
                    }

                    for (int i = 0; i < nodesToUpdate.Count; i++)
                    {
                        ushort nodeId = nodesToUpdate[i];
                        if (nodeId != 0 && (nm.m_nodes.m_buffer[nodeId].m_flags & NetNode.Flags.Created) != 0)
                        {
                            nm.UpdateNode(nodeId);
                        }
                    }

                    // 5) Apply automatic zoning to created ground segments
                    int zonedBlocks = 0;
                    if (zoneMode != GridZoneMode.None && zm != null)
                    {
                        zonedBlocks = ApplyAutoZoning(nm, zm, createdGridSegments, createdSegmentIsPerimeter, createdSegmentElevation, zoneMode);
                    }

                    List<string> details = new List<string>();
                    details.Add(record.SegmentIds.Count + " 段新路");
                    if (totalCost > 0) details.Add(string.Format("₡{0:N0}", totalCost / 100));
                    int totalConn = connectorBuilt + splitBuilt + (validation != null ? validation.SnappedNodeCount : 0);
                    if (totalConn > 0) details.Add("连路 " + totalConn);
                    if (zonedBlocks > 0) details.Add("分区 " + zonedBlocks + " 块");

                    record.Summary = string.Format(
                        "{0}x{1} 网格 ({2})",
                        plan.Columns,
                        plan.Rows,
                        string.Join(", ", details.ToArray()));

                    if (history != null)
                    {
                        history.Push(record);
                    }

                    if (onCompleted != null)
                    {
                        onCompleted(true, "已建造: " + record.Summary);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    if (onCompleted != null)
                    {
                        onCompleted(false, "建造失败: " + ex.Message);
                    }
                }
            });
        }

        private static int SplitExistingSegmentForNodes(
            NetManager nm,
            SimulationManager sim,
            ushort existingSegId,
            List<int> gridNodeIndices,
            GridPlan plan,
            GridValidationResult validation,
            ushort[] resolvedNodeIds,
            List<ushort> nodesToUpdate)
        {
            if (existingSegId == 0 || gridNodeIndices == null || gridNodeIndices.Count == 0)
            {
                return 0;
            }

            NetSegment origSeg = nm.m_segments.m_buffer[existingSegId];
            if ((origSeg.m_flags & NetSegment.Flags.Created) == 0 || origSeg.Info == null)
            {
                return 0;
            }

            ushort origStart = origSeg.m_startNode;
            ushort origEnd = origSeg.m_endNode;
            if (origStart == 0 || origEnd == 0)
            {
                return 0;
            }

            NetInfo origInfo = origSeg.Info;
            Vector3 startPos = nm.m_nodes.m_buffer[origStart].m_position;
            Vector3 endPos = nm.m_nodes.m_buffer[origEnd].m_position;
            Vector3 segVec = endPos - startPos;
            segVec.y = 0f;
            float segLenSq = segVec.sqrMagnitude;
            if (segLenSq < 1e-2f)
            {
                return 0;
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
            int createdJunctions = 0;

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

                ushort junctionId;
                if (nm.CreateNode(out junctionId, ref sim.m_randomizer, origInfo, e.Position, sim.m_currentBuildIndex++))
                {
                    // Do not add junctionId to record.NodeIds so Undo never breaks the pre-existing road
                    resolvedNodeIds[e.GridNodeIndex] = junctionId;
                    chainNodes.Add(junctionId);
                    nodesToUpdate.Add(junctionId);
                    createdJunctions++;
                }
            }

            if (createdJunctions == 0)
            {
                return 0;
            }

            chainNodes.Add(origEnd);
            nodesToUpdate.Add(origStart);
            nodesToUpdate.Add(origEnd);

            // Replace the single existing segment with sub-segments through the new junction nodes
            nm.ReleaseSegment(existingSegId, true);

            for (int i = 0; i < chainNodes.Count - 1; i++)
            {
                ushort nA = chainNodes[i];
                ushort nB = chainNodes[i + 1];
                Vector3 pA = nm.m_nodes.m_buffer[nA].m_position;
                Vector3 pB = nm.m_nodes.m_buffer[nB].m_position;
                Vector3 dir = pB - pA;
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-4f)
                {
                    continue;
                }
                dir.Normalize();

                ushort subSegId;
                if (nm.CreateSegment(out subSegId, ref sim.m_randomizer, origInfo, nA, nB, dir, -dir, sim.m_currentBuildIndex++, 0, false))
                {
                    nm.UpdateSegment(subSegId);
                }
            }

            return createdJunctions;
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

        private static SegmentElevationMode GetElevationMode(GridValidationResult validation, int segIndex)
        {
            if (validation != null &&
                validation.SegmentElevations != null &&
                segIndex >= 0 &&
                segIndex < validation.SegmentElevations.Length)
            {
                return validation.SegmentElevations[segIndex];
            }

            return SegmentElevationMode.Ground;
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
