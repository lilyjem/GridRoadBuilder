using System;
using System.Collections.Generic;
using System.Linq;
using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    public sealed class GridValidationResult
    {
        public SegmentCollisionFlags[] SegmentFlags;
        public SegmentElevationMode[] SegmentElevations;
        public bool[] SegmentReuseExisting;
        internal readonly Dictionary<ushort, RoadTier> ReusedRoads = new Dictionary<ushort, RoadTier>();
        public float[] RawTerrainHeights;
        public float[] NodeHeights;
        public ushort[] SnappedNodeIds;
        public ushort[] SplitTargetSegmentIds;
        public Vec2[] SnappedPositions;
        internal float[] SplitT;
        internal Vector3[] SplitDirections;
        public readonly List<ConnectorLink> AutoConnectors = new List<ConnectorLink>();
        internal GridPlan SourcePlan, EffectivePlan;
        internal NetInfo CollectorRoad;
        internal NetInfo[] SegmentRoads;
        internal int[] Directions;
        internal ZonePreview Zoning { get; set; }
        public float NodeRadius, ConnectorLength, MaximumSlope, TargetSlope, Clearance;
        public bool TerrainAdaptation;
        public bool AutoConnectRoads;
        public bool[] NeedNode;
        public readonly List<int> BuildSegments = new List<int>();
        public readonly Dictionary<ushort, List<int>> Splits = new Dictionary<ushort, List<int>>();
        private readonly Dictionary<ushort, uint> _nodes = new Dictionary<ushort, uint>();
        private readonly Dictionary<ushort, uint> _segments = new Dictionary<ushort, uint>();

        internal RoadAttachment Attachment(int i)
        {
            return new RoadAttachment { NodeId = SnappedNodeIds[i], SegmentId = SplitTargetSegmentIds[i] };
        }

        internal int FinalizeSelection(GridPlan plan, int[] degree)
        {
            var nm = Singleton<NetManager>.instance;
            foreach (ushort id in ReusedRoads.Keys) _segments[id] = nm.m_segments.m_buffer[id].m_buildIndex;
            NeedNode = new bool[plan.Nodes.Count];
            for (int i = 0; i < plan.Segments.Count; i++)
            {
                if (SegmentFlags[i] != SegmentCollisionFlags.None) continue;
                var seg = plan.Segments[i];
                if (degree != null)
                {
                    degree[seg.StartNodeIndex]++;
                    degree[seg.EndNodeIndex]++;
                }
                if (SegmentReuseExisting[i]) continue;
                BuildSegments.Add(i);
                NeedNode[seg.StartNodeIndex] = NeedNode[seg.EndNodeIndex] = true;
            }

            AutoConnectors.RemoveAll(link => !NeedNode[link.GridNodeIndex]);
            // 短接线仅在两端都会变成路口时剔除，保留接入断头路的机会。
            int skipped = degree == null ? 0 : AutoConnectors.RemoveAll(link =>
                link.LengthMeters < plan.MinJunctionMeters-.01f && degree[link.GridNodeIndex] >= 2 &&
                nm.m_nodes.m_buffer[link.ExistingNodeId].CountSegments() >= 2);
            foreach (var link in AutoConnectors)
                _nodes[link.ExistingNodeId] = nm.m_nodes.m_buffer[link.ExistingNodeId].m_buildIndex;

            SnappedNodeCount = SplitJunctionCount = 0;
            for (int i = 0; i < NeedNode.Length; i++)
            {
                if (!NeedNode[i]) continue;
                ushort node = SnappedNodeIds[i], target = SplitTargetSegmentIds[i];
                if (node != 0)
                {
                    SnappedNodeCount++;
                    _nodes[node] = nm.m_nodes.m_buffer[node].m_buildIndex;
                }
                if (target != 0)
                {
                    if (!Splits.ContainsKey(target)) Splits.Add(target, new List<int>());
                    if (!Splits[target].Any(j => SplitT[j] == SplitT[i])) SplitJunctionCount++;
                    Splits[target].Add(i);
                    _segments[target] = nm.m_segments.m_buffer[target].m_buildIndex;
                }
            }
            return skipped;
        }

        internal bool HasCapacity(NetManager nm)
        {
            return RequiredSegments == 0 || (nm.CheckLimits() &&
                RequiredNodes <= nm.m_nodes.m_size - nm.m_nodes.ItemCount() &&
                RequiredSegments <= nm.m_segments.m_size - nm.m_segments.ItemCount());
        }

        internal GridValidationResult ForReplay()
        {
            var copy = (GridValidationResult)MemberwiseClone();
            copy.SourcePlan = SourcePlan.Snapshot();
            copy.EffectivePlan = null;
            copy.Zoning = null;
            return copy;
        }

        // 撤销还原时游戏可分配新 ID，重放比较几何和接入方式，并按当前城市重新解析引用。
        internal bool SameReplay(GridValidationResult other)
        {
            if (EstimatedCost != other.EstimatedCost || !SegmentRoads.SequenceEqual(other.SegmentRoads) ||
                !SegmentFlags.SequenceEqual(other.SegmentFlags) || !Directions.SequenceEqual(other.Directions) ||
                !SegmentReuseExisting.SequenceEqual(other.SegmentReuseExisting) ||
                !SegmentElevations.SequenceEqual(other.SegmentElevations) || !NodeHeights.SequenceEqual(other.NodeHeights) ||
                !RawTerrainHeights.SequenceEqual(other.RawTerrainHeights) || !SnappedPositions.SequenceEqual(other.SnappedPositions) ||
                !SplitT.SequenceEqual(other.SplitT) || !SplitDirections.SequenceEqual(other.SplitDirections) ||
                AutoConnectors.Count != other.AutoConnectors.Count || (Pipes == null ? other.Pipes != null : !Pipes.Same(other.Pipes)))
                return false;
            for (int i = 0; i < SnappedNodeIds.Length; i++)
                if ((SnappedNodeIds[i] == 0) != (other.SnappedNodeIds[i] == 0) ||
                    (SplitTargetSegmentIds[i] == 0) != (other.SplitTargetSegmentIds[i] == 0)) return false;
            for (int i = 0; i < AutoConnectors.Count; i++)
            {
                var a = AutoConnectors[i];
                var b = other.AutoConnectors[i];
                a.ExistingNodeId = b.ExistingNodeId;
                if (!a.Equals(b)) return false;
            }
            return true;
        }

        internal bool SameSelection(GridValidationResult other)
        {
            return (Pipes == null ? other.Pipes == null : Pipes.Same(other.Pipes)) &&
                EstimatedCost == other.EstimatedCost && SegmentRoads.SequenceEqual(other.SegmentRoads) &&
                Directions.SequenceEqual(other.Directions) &&
                SegmentFlags.SequenceEqual(other.SegmentFlags) && SegmentReuseExisting.SequenceEqual(other.SegmentReuseExisting) &&
                SegmentElevations.SequenceEqual(other.SegmentElevations) && NodeHeights.SequenceEqual(other.NodeHeights) &&
                SnappedNodeIds.SequenceEqual(other.SnappedNodeIds) && SnappedPositions.SequenceEqual(other.SnappedPositions) &&
                SplitT.SequenceEqual(other.SplitT) && SplitDirections.SequenceEqual(other.SplitDirections) &&
                SplitTargetSegmentIds.SequenceEqual(other.SplitTargetSegmentIds) && AutoConnectors.SequenceEqual(other.AutoConnectors) &&
                _nodes.SequenceEqual(other._nodes) && _segments.SequenceEqual(other._segments);
        }

        public int ConflictCount;
        public int ElevatedSegmentCount;
        public int BridgeSegmentCount;
        public int SnappedNodeCount;
        public int SplitJunctionCount;
        public int ReusedSegmentCount;
        internal WaterPlan Pipes;
        public int EstimatedCost;
        private long _weeklyMaintenanceCents;
        private bool _maintenanceUnavailable;

        public decimal? WeeklyMaintenance => _maintenanceUnavailable ? (decimal?)null : _weeklyMaintenanceCents / 100m;
        public string MaintenanceText => WeeklyMaintenance.HasValue
            ? string.Format("预计新增维护 ₡{0:N2}/周", WeeklyMaintenance.Value)
            : "维护费未知（道路未提供有效费率）";

        internal void AddMaintenance(NetInfo road, Vector3 start, Vector3 end)
        {
            if (_maintenanceUnavailable) return;
            try
            {
                int cost = road != null && road.m_netAI != null ? road.m_netAI.GetMaintenanceCost(start, end) : -1;
                if (cost < 0) _maintenanceUnavailable = true;
                // PlayerNetAI.SimulationStep 按路段分 16 次扣款，整周合计向下取整到分。
                else _weeklyMaintenanceCents += cost * 16L / 100;
            }
            catch (Exception) { _maintenanceUnavailable = true; }
        }
        public int RequiredNodes, RequiredSegments;
        public bool CapacityExceeded;
        public bool CanAfford = true;
        private int _areaCount;
        private int[] _areaGrid;
        internal bool AreaConflict;
        internal void CaptureAreas(GameAreaManager areas)
        {
            _areaCount = areas == null ? -1 : areas.m_areaCount;
            _areaGrid = areas == null ? null : (int[])areas.m_areaGrid?.Clone();
        }

        // 解锁地块不会改变路网建造序号。这里只判断是否需要刷新，建造范围仍由游戏判定。
        internal bool AreasChanged
        {
            get
            {
                var areas = Singleton<GameAreaManager>.instance;
                if (areas == null) return _areaCount != -1;
                if (areas.m_areaCount != _areaCount) return true;
                var grid = areas.m_areaGrid;
                if (_areaGrid == null || grid == null) return _areaGrid != grid;
                if (_areaGrid.Length != grid.Length) return true;
                for (int i = 0; i < grid.Length; i++)
                    if (_areaGrid[i] != grid[i]) return true;
                return false;
            }
        }
        internal string BoundaryError;
        internal string CostError;
        internal string BuildError => BoundaryError ?? Pipes?.Error ?? CostError ??
            (CapacityExceeded ? "道路节点或路段容量不足，请缩小范围" : null);
        internal bool[] UnexpectedEnds;
        public string SummaryText = string.Empty;

        public string ConflictNear(Vec2 point, bool block)
        {
            float best = 16f * 16f;
            SegmentCollisionFlags hit = SegmentCollisionFlags.None;
            for (int i = 0; i < SegmentFlags.Length; i++)
            {
                if (SegmentFlags[i] == SegmentCollisionFlags.None) continue;
                var seg = EffectivePlan.Segments[i];
                float d = CollisionMath.PointToSegmentDistanceSq(point,
                    SnappedPositions[seg.StartNodeIndex], SnappedPositions[seg.EndNodeIndex]);
                if (d > best) continue;
                best = d;
                hit = SegmentFlags[i];
            }
            if (hit == SegmentCollisionFlags.None) return null;
            if (BuildError != null) return BuildError;
            var reasons = new List<string>();
            if ((hit & SegmentCollisionFlags.OutOfArea) != 0) reasons.Add("路面触及未解锁区域或地图边界");
            if ((hit & SegmentCollisionFlags.OutsideSelection) != 0) reasons.Add("超出选区");
            if ((hit & SegmentCollisionFlags.MissingElevation) != 0) reasons.Add("不支持桥梁或高架");
            if ((hit & SegmentCollisionFlags.Water) != 0) reasons.Add("水域");
            if ((hit & SegmentCollisionFlags.TooSteep) != 0) reasons.Add("坡度过陡");
            if ((hit & SegmentCollisionFlags.RoadOverlap) != 0) reasons.Add("道路重叠");
            if ((hit & SegmentCollisionFlags.BuildingOverlap) != 0) reasons.Add("建筑冲突");
            if ((hit & SegmentCollisionFlags.UnsafeGap) != 0) reasons.Add("无法安全补建");
            return string.Join("、", reasons.ToArray()) + (block ? " · 阻止整批建造" :
                string.Format(" · 跳过 {0} 段 · ₡{1:N2}", ConflictCount, EstimatedCost / 100m));
        }

        public bool HasConflicts
        {
            get { return ConflictCount > 0; }
        }
    }

    /// <summary>
    /// Pre-build collision, terrain adaptation, auto-connect, continuous road reuse, and cost validator backed by CS1 managers.
    /// </summary>
    public sealed class GridCollisionChecker
    {

        private readonly Dictionary<ushort, RoadCurve> _curves = new Dictionary<ushort, RoadCurve>();
        private readonly HashSet<ushort> _seenRoadNodes = new HashSet<ushort>();
        private readonly List<RoadCoverage> _coverage = new List<RoadCoverage>();
        private readonly SpatialCandidates<int> _layoutJunctions = new SpatialCandidates<int>();
        private readonly ObstacleSpatialIndex _spatialIndex = new ObstacleSpatialIndex();
        private readonly SpatialCandidates<ExistingRoadNode> _existingRoadNodes = new SpatialCandidates<ExistingRoadNode>();
        private readonly SpatialCandidates<ExistingRoadSegment> _existingRoadSegments = new SpatialCandidates<ExistingRoadSegment>();

        private struct TerrainSample
        {
            internal float Ground, Surface;
            internal bool Water;
        }
        private readonly Dictionary<Vec2, TerrainSample> _terrain = new Dictionary<Vec2, TerrainSample>();
        private float[] _surface = new float[0];
        private bool[] _wetNodes = new bool[0], _wetEdges = new bool[0];

        private TerrainSample Sample(TerrainManager tm, Vec2 point)
        {
            if (tm == null) return default(TerrainSample);
            if (_terrain.TryGetValue(point, out var sample)) return sample;
            var pos = new Vector3(point.X, 0, point.Z);
            sample.Ground = tm.SampleRawHeightSmooth(pos);
            sample.Surface = tm.SampleRawHeightSmoothWithWater(pos, false, 0);
            sample.Water = HasWaterAt(tm, point);
            if (_terrain.Count > 32768) _terrain.Clear();
            _terrain[point] = sample;
            return sample;
        }

        private WaterNetwork _water;
        private RoadEnclosure _lastFace;
        internal RoadEnclosure EnclosureAt(Vec2 point)
        {
            if (_lastFace == null || !_lastFace.Click.Equals(point))
            {
                _lastFace = RoadEnclosure.Find(point, _curves);
                _lastFace.Click = point;
            }
            return _lastFace;
        }

        public void InvalidateTerrain() => _terrain.Clear();

        public void RefreshSnapshot()
        {
            _terrain.Clear();
            _water = null;
            _lastFace = null;
            _curves.Clear();
            _seenRoadNodes.Clear();
            _spatialIndex.Clear();
            _existingRoadNodes.Clear();
            _existingRoadSegments.Clear();

            NetManager nm = Singleton<NetManager>.instance;
            if (nm != null)
            {
                for (ushort s = 1; s < nm.m_segments.m_size; s++)
                {
                    NetSegment seg = nm.m_segments.m_buffer[s];
                    if ((seg.m_flags & NetSegment.Flags.Created) == 0)
                    {
                        continue;
                    }

                    if (seg.Info == null || seg.Info.m_class == null)
                    {
                        continue;
                    }

                    if (seg.Info.m_class.m_service != ItemClass.Service.Road)
                    {
                        continue;
                    }

                    ushort startId = seg.m_startNode;
                    ushort endId = seg.m_endNode;
                    if (startId == 0 || endId == 0)
                    {
                        continue;
                    }

                    NetNode startNode = nm.m_nodes.m_buffer[startId];
                    NetNode endNode = nm.m_nodes.m_buffer[endId];
                    bool bothUnderground =
                        (startNode.m_flags & NetNode.Flags.Underground) != 0 &&
                        (endNode.m_flags & NetNode.Flags.Underground) != 0;
                    if (bothUnderground)
                    {
                        continue;
                    }

                    Vec2 p0 = new Vec2(startNode.m_position.x, startNode.m_position.z);
                    Vec2 p1 = new Vec2(endNode.m_position.x, endNode.m_position.z);
                    var curve = new RoadCurve(seg, startNode, endNode);
                    _curves.Add(s, curve);
                    int samples = curve.Samples;
                    var previous = startNode.m_position;
                    for (int j = 1; j <= samples; j++)
                    {
                        float t = (float)j / samples;
                        var next = curve.Position(t);
                        var piece = new ExistingRoadSegment
                        {
                            SegmentId = s, StartId = startId, EndId = endId, StartT = (float)(j - 1) / samples, EndT = t,
                            StartPos = RoadCurve.XZ(previous), EndPos = RoadCurve.XZ(next),
                            StartHeight = previous.y, EndHeight = next.y, HalfWidth = seg.Info.m_halfWidth
                        };
                        _spatialIndex.AddRoadSegment(piece.StartPos, piece.EndPos, piece.HalfWidth, s, startId, endId);
                        _existingRoadSegments.Add(piece, piece.StartPos, piece.EndPos, piece.HalfWidth);
                        previous = next;
                    }

                    if ((startNode.m_flags & NetNode.Flags.Underground) == 0 && _seenRoadNodes.Add(startId))
                    {
                        _existingRoadNodes.Add(new ExistingRoadNode
                        {
                            NodeId = startId,
                            Position = p0,
                            Height = startNode.m_position.y,
                            HalfWidth = seg.Info.m_halfWidth
                        }, p0, p0, 0);
                    }

                    if ((endNode.m_flags & NetNode.Flags.Underground) == 0 && _seenRoadNodes.Add(endId))
                    {
                        _existingRoadNodes.Add(new ExistingRoadNode
                        {
                            NodeId = endId,
                            Position = p1,
                            Height = endNode.m_position.y,
                            HalfWidth = seg.Info.m_halfWidth
                        }, p1, p1, 0);
                    }
                }
            }

            BuildingManager bm = Singleton<BuildingManager>.instance;
            if (bm != null)
            {
                for (ushort b = 1; b < bm.m_buildings.m_size; b++)
                {
                    Building building = bm.m_buildings.m_buffer[b];
                    if ((building.m_flags & Building.Flags.Created) == 0 || building.Info == null)
                    {
                        continue;
                    }

                    float radius = Math.Max(building.Info.m_cellWidth, building.Info.m_cellLength) * 4f;
                    Vec2 center = new Vec2(building.m_position.x, building.m_position.z);
                    _spatialIndex.AddBuilding(center, radius);
                }
            }
        }

        /// <summary>
        /// Snaps cursor world XZ to the nearest existing road node or road centerline so the user can drag a new grid directly off an existing road.
        /// </summary>
        public NetInfo PickRoad(Vec2 point)
        {
            var candidates = _existingRoadSegments.Query(point,point,3);
            int index = GridAutomation.FindClosestSegmentPoint(point,candidates,3,out _,out _,out _);
            if (index < 0) return null;
            var seg = Singleton<NetManager>.instance.m_segments.m_buffer[candidates[index].SegmentId];
            return (seg.m_flags & NetSegment.Flags.Created) != 0 ? seg.Info : null;
        }

        public bool TrySnapCursorToExistingRoad(Vec2 rawXZ, out Vec2 snappedXZ)
        {
            return TrySnapCursorToExistingRoad(rawXZ, out snappedXZ, out _, GridAutomation.DefaultSnapNodeRadiusMeters);
        }

        public bool TrySnapCursorToExistingRoad(Vec2 rawXZ, out Vec2 snappedXZ, out string target, float radius)
        {
            target = null;
            float ground = Sample(Singleton<TerrainManager>.instance,rawXZ).Ground;
            var nodes = _existingRoadNodes.Query(rawXZ, rawXZ, radius);
            int nodeIdx = GridAutomation.FindNearestExistingNode(
                rawXZ,
                nodes,
                0f,
                radius, ground);
            if (nodeIdx >= 0)
            {
                target = "道路节点";
                snappedXZ = nodes[nodeIdx].Position;
                return true;
            }

            Vec2 proj;
            float projH;
            float t;
            var pieces = _existingRoadSegments.Query(rawXZ,rawXZ,4f);
            int segIdx = GridAutomation.FindClosestSegmentPoint(
                rawXZ,
                pieces,
                4f,
                out proj,
                out projH,
                out t, ground);
            if (segIdx >= 0)
            {
                var piece = pieces[segIdx];
                var curve = _curves[piece.SegmentId];
                target = "道路中心线";
                snappedXZ = RoadCurve.XZ(curve.Position(curve.Project(rawXZ, piece.StartT, piece.EndT)));
                return true;
            }

            snappedXZ = rawXZ;
            return false;
        }

        private float WaterLevel(TerrainManager tm, Vec2 start, Vec2 end)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(Vec2.Distance(start,end) / 4f));
            float level = float.NegativeInfinity;
            for (int i = 0; i <= steps; i++)
            {
                var sample = Sample(tm, Vec2.Lerp(start,end,(float)i / steps));
                if (sample.Water) level = Math.Max(level, sample.Surface);
            }
            return level;
        }

        public GridValidationResult Validate(
            GridPlan plan,
            NetInfo perimeterRoad,
            NetInfo interiorRoad,
            bool terrainAdaptation,
            bool autoConnectRoads, float nodeRadius = 14, float connectorLength = 36,
            float maximumSlope = .25f, float targetSlope = .18f, float clearance = 8f, NetInfo collectorRoad = null)
        {
            maximumSlope = Math.Max(.01f, Math.Min(.5f, maximumSlope));
            targetSlope = Math.Max(.01f, Math.Min(maximumSlope, targetSlope));
            clearance = Math.Max(1, Math.Min(64, clearance));
            var result = new GridValidationResult
            {
                TerrainAdaptation = terrainAdaptation, AutoConnectRoads = autoConnectRoads,
                NodeRadius = nodeRadius, ConnectorLength = connectorLength,
                MaximumSlope = maximumSlope, TargetSlope = targetSlope, Clearance = clearance
            };
            if (plan == null || !plan.IsValid)
            {
                result.SegmentFlags = new SegmentCollisionFlags[0];
                result.SegmentElevations = new SegmentElevationMode[0];
                result.SegmentReuseExisting = new bool[0];
                result.RawTerrainHeights = new float[0];
                result.NodeHeights = new float[0];
                result.SnappedNodeIds = new ushort[0];
                result.SplitTargetSegmentIds = new ushort[0];
                result.SnappedPositions = new Vec2[0];
                result.SummaryText = plan != null && !string.IsNullOrEmpty(plan.InvalidReason)
                    ? plan.InvalidReason
                    : "Invalid grid";
                return result;
            }

            if (interiorRoad == null) interiorRoad = perimeterRoad;
            if (perimeterRoad == null) perimeterRoad = interiorRoad;
            result.CollectorRoad = collectorRoad ?? interiorRoad;

            TerrainManager tm = Singleton<TerrainManager>.instance;
            result.SourcePlan = plan;
            string boundaryNote = null;
            if (plan.SharedEdge) result.AutoConnectRoads = autoConnectRoads = true;
            if (plan.EnclosingRoads != null)
            {
                var face = EnclosureAt(plan.EnclosurePoint);
                if (face.Error != null || !face.Segments.SequenceEqual(plan.EnclosingRoads) ||
                    !face.Points.SequenceEqual(plan.Boundary))
                    result.BoundaryError = "围合边界已变化，请重新选择街区";
                else
                {
                    foreach (ushort id in face.Segments) result.ReusedRoads[id] = RoadTier.Arterial;
                    result.ReusedSegmentCount += face.Segments.Length;
                    boundaryNote = face.Note;
                }
                result.AutoConnectRoads = autoConnectRoads = true;
            }
            if (autoConnectRoads && _existingRoadSegments.Count > 0)
                plan = RoadCoverage.Subdivide(plan, _existingRoadSegments,
                    p => Sample(tm,p).Ground);
            result.EffectivePlan = plan;
            int nodeCount = plan.Nodes.Count;
            int segCount = plan.Segments.Count;

            float[] rawHeights = new float[nodeCount];
            if (_surface.Length < nodeCount)
            {
                _surface = new float[nodeCount];
                _wetNodes = new bool[nodeCount];
            }
            if (_wetEdges.Length < segCount) _wetEdges = new bool[segCount];
            var waterHeights = _surface;
            var nodeOverWater = _wetNodes;
            var segOverWater = _wetEdges;

            result.RawTerrainHeights = rawHeights;
            result.NodeHeights = new float[nodeCount];
            for (int i = 0; i < nodeCount; i++)
                result.NodeHeights[i] = Sample(tm,plan.Nodes[i].Position).Ground;

            result.SnappedNodeIds = new ushort[nodeCount];
            result.SplitTargetSegmentIds = new ushort[nodeCount];
            result.SplitT = new float[nodeCount];
            result.SplitDirections = new Vector3[nodeCount];
            result.SnappedPositions = new Vec2[nodeCount];
            for (int i = 0; i < nodeCount; i++)
            {
                result.SnappedPositions[i] = plan.Nodes[i].Position;
            }

            HashSet<ushort> usedExistingNodes = new HashSet<ushort>();
            if (autoConnectRoads && (_existingRoadNodes.Count > 0 || _existingRoadSegments.Count > 0))
            {
                var unconnectedHeights = (float[])result.NodeHeights.Clone();
                // 1) Snap coincident grid nodes to existing road nodes, or project onto mid-segment split junctions
                for (int i = 0; i < nodeCount; i++)
                {
                    Vec2 pos = plan.Nodes[i].Position;
                    var nodes = _existingRoadNodes.Query(pos,pos,nodeRadius);
                    int matchIdx = GridAutomation.FindNearestExistingNode(
                        pos,
                        nodes,
                        0f,
                        nodeRadius, result.NodeHeights[i]);
                    if (matchIdx >= 0)
                    {
                        ExistingRoadNode existing = nodes[matchIdx];
                        if (Math.Abs(existing.Height - result.NodeHeights[i]) <= 4f && usedExistingNodes.Add(existing.NodeId))
                        {
                            result.SnappedNodeIds[i] = existing.NodeId;
                            result.SnappedPositions[i] = existing.Position;
                            result.NodeHeights[i] = existing.Height;
                            result.SnappedNodeCount++;
                            continue;
                        }
                    }

                    Vec2 proj;
                    float projH;
                    float t;
                    var pieces = _existingRoadSegments.Query(pos,pos,3.5f);
                    int segIdx = GridAutomation.FindClosestSegmentPoint(
                        pos,
                        pieces,
                        3.5f,
                        out proj,
                        out projH,
                        out t, result.NodeHeights[i]);
                    if (segIdx >= 0)
                    {
                        var piece = pieces[segIdx];
                        var curve = _curves[piece.SegmentId];
                        t = curve.Project(pos, piece.StartT, piece.EndT);
                        if (t <= 0.001f || t >= 0.999f) continue;
                        var point = curve.Position(t);
                        if (Math.Abs(point.y - result.NodeHeights[i]) > 4f) continue;
                        result.SplitTargetSegmentIds[i] = piece.SegmentId;
                        result.SplitT[i] = t;
                        result.SplitDirections[i] = curve.Heading(t);
                        result.SnappedPositions[i] = RoadCurve.XZ(point);
                        result.NodeHeights[i] = point.y;
                        result.SplitJunctionCount++;
                    }
                }

                // 端点各自吸附时，不能把一条平行支路整体搬到旁边的道路上。
                foreach (var segment in plan.Segments)
                {
                    int a = segment.StartNodeIndex, b = segment.EndNodeIndex;
                    var da = result.SnappedPositions[a] - plan.Nodes[a].Position;
                    var db = result.SnappedPositions[b] - plan.Nodes[b].Position;
                    var axis = (plan.Nodes[b].Position - plan.Nodes[a].Position).Normalized;
                    if (Math.Abs(Vec2.Cross(da, axis)) <= 1.5f || (da - db).LengthSq > 2.25f) continue;
                    if (!GridAutomation.IsSegmentCoveredByExistingRoad(result.SnappedPositions[a],
                        result.SnappedPositions[b], _existingRoadSegments.Query(result.SnappedPositions[a],result.SnappedPositions[b],1.5f),
                        1.5f, _coverage)) continue;
                    foreach (int n in new[] { a, b })
                    {
                        result.SnappedNodeIds[n] = result.SplitTargetSegmentIds[n] = 0;
                        result.SnappedPositions[n] = plan.Nodes[n].Position;
                        result.NodeHeights[n] = unconnectedHeights[n];
                    }
                }
                MergeNearbySplits(result);
            }

            var areas = Singleton<GameAreaManager>.instance;
            result.CaptureAreas(areas);
            bool areaUnavailable = areas == null;
            // 吸附后重新采样，固定接入节点。跨河时只计实际水面，避免使用岸顶高度作为水位。
            var fixedHeights = new float[nodeCount];
            var levels = new float[segCount];
            for (int i = 0; i < nodeCount; i++)
            {
                var sample = Sample(tm,result.SnappedPositions[i]);
                rawHeights[i] = sample.Ground;
                waterHeights[i] = sample.Surface;
                nodeOverWater[i] = sample.Water;
                fixedHeights[i] = result.SnappedNodeIds[i] != 0 || result.SplitTargetSegmentIds[i] != 0
                    ? result.NodeHeights[i] : float.NaN;
            }
            for (int i = 0; i < segCount; i++)
            {
                var seg = plan.Segments[i];
                levels[i] = WaterLevel(tm,result.SnappedPositions[seg.StartNodeIndex],result.SnappedPositions[seg.EndNodeIndex]);
                segOverWater[i] = !float.IsNegativeInfinity(levels[i]);
            }
            if (terrainAdaptation)
                GridAutomation.AdaptTerrainHeights(plan, rawHeights, waterHeights, nodeOverWater, segOverWater,
                    targetSlope, clearance, GridAutomation.DefaultElevatedThresholdMeters,
                    out result.NodeHeights, out result.SegmentElevations, result.SnappedPositions, fixedHeights, levels);
            else result.SegmentElevations = new SegmentElevationMode[segCount];

            if (autoConnectRoads && _existingRoadNodes.Count > 0)
            {
                // 2) For perimeter intersection nodes not snapped or split, look for nearby existing road nodes to connect
                for (int i = 0; i < nodeCount; i++)
                {
                    GridNode node = plan.Nodes[i];
                    if (!node.IsIntersection || result.SnappedNodeIds[i] != 0 || result.SplitTargetSegmentIds[i] != 0)
                    {
                        continue;
                    }

                    bool isPerimeterNode =
                        node.ColIndex == 0 || node.ColIndex == plan.Columns - 1 ||
                        node.RowIndex == 0 || node.RowIndex == plan.Rows - 1;
                    if (!isPerimeterNode)
                    {
                        continue;
                    }

                    var nodes = _existingRoadNodes.Query(node.Position,node.Position,connectorLength);
                    int matchIdx = GridAutomation.FindNearestExistingNode(
                        node.Position,
                        nodes,
                        nodeRadius, connectorLength, result.NodeHeights[i]);
                    if (matchIdx < 0)
                    {
                        continue;
                    }

                    ExistingRoadNode existing = nodes[matchIdx];
                    if (usedExistingNodes.Contains(existing.NodeId) || Math.Abs(existing.Height - result.NodeHeights[i]) > 4f)
                    {
                        continue;
                    }

                    float dist = Vec2.Distance(node.Position, existing.Position);
                    if (dist < 8f)
                    {
                        continue;
                    }

                    float connHalfWidth = perimeterRoad != null ? perimeterRoad.m_halfWidth : GridSpec.DefaultRoadHalfWidthMeters;
                    if (Math.Abs(existing.Height - result.NodeHeights[i]) > maximumSlope * dist) continue;
                    var connMode = SegmentElevationMode.Ground;
                    float level = WaterLevel(tm, node.Position, existing.Position);
                    if (!float.IsNegativeInfinity(level))
                    {
                        if (!terrainAdaptation || !RoadPrefabCatalog.SupportsElevationMode(perimeterRoad, SegmentElevationMode.Bridge))
                            continue;
                        connMode = SegmentElevationMode.Bridge;
                        var bridge = RoadPrefabCatalog.ResolveEffectiveRoad(perimeterRoad, connMode);
                        connHalfWidth = bridge.m_halfWidth;
                        if (Math.Min(result.NodeHeights[i], existing.Height) < level + clearance)
                            continue;
                    }
                    if (OutsideArea(areas, node.Position, existing.Position, connHalfWidth, ref areaUnavailable)) continue;
                    if (_spatialIndex.CheckSegmentCollision(node.Position, existing.Position, connHalfWidth,
                        end: new RoadAttachment { NodeId = existing.NodeId }) != SegmentCollisionFlags.None) continue;

                    usedExistingNodes.Add(existing.NodeId);
                    result.AutoConnectors.Add(new ConnectorLink
                    {
                        GridNodeIndex = i,
                        ExistingNodeId = existing.NodeId,
                        ExistingPosition = existing.Position,
                        ExistingHeight = existing.Height,
                        LengthMeters = dist,
                        ElevationMode = connMode
                    });
                }
            }

            result.SegmentFlags = new SegmentCollisionFlags[segCount];
            result.SegmentReuseExisting = new bool[segCount];

            result.SegmentRoads = new NetInfo[segCount];
            result.Directions = new int[segCount];
            int outOfAreaCount = 0, outsideSelection = 0;
            int unsafeGapCount = 0;
            int unsupported = 0;
            int waterCount = 0;
            int steepCount = 0;
            int roadOverlapCount = 0;
            int buildingOverlapCount = 0;
            long? totalCost = 0;

            var matched = new List<ushort>();
            for (int i = 0; i < segCount; i++)
            {
                matched.Clear();
                GridSegment seg = plan.Segments[i];
                Vec2 p0 = result.SnappedPositions[seg.StartNodeIndex];
                Vec2 p1 = result.SnappedPositions[seg.EndNodeIndex];

                // If auto-connect is ON and this planned segment lies directly along an existing road,
                // reuse the existing road instead of flagging a RoadOverlap collision or rebuilding a duplicate.
                if (plan.Boundary != null && !PolygonGrid.Covers(plan.Boundary,p0,p1,plan.EnclosingRoads == null ? .02f : .75f))
                {
                    result.SegmentFlags[i] = SegmentCollisionFlags.OutsideSelection;
                    outsideSelection++;
                    result.ConflictCount++;
                    continue;
                }
                if (seg.UnsafeGap)
                {
                    result.SegmentFlags[i] = SegmentCollisionFlags.UnsafeGap;
                    unsafeGapCount++;
                    result.ConflictCount++;
                    continue;
                }
                var nearby = autoConnectRoads ? _existingRoadSegments.Query(p0,p1,1.5f) : null;
                if (nearby != null && nearby.Count > 0 && RoadCoverage.Full(RoadCoverage.Measure(p0, p1, nearby, 1.5f,
                    result.NodeHeights[seg.StartNodeIndex], result.NodeHeights[seg.EndNodeIndex], matched, _coverage), Vec2.Distance(p0, p1)))
                {
                    foreach (ushort id in matched)
                        if (!result.ReusedRoads.TryGetValue(id, out var tier) || tier < seg.Tier) result.ReusedRoads[id] = seg.Tier;
                    result.Directions[i] = RoadTraffic.Existing(matched, p1 - p0);
                    result.SegmentReuseExisting[i] = true;
                    result.SegmentFlags[i] = SegmentCollisionFlags.None;
                    result.ReusedSegmentCount++;
                    continue;
                }

                NetInfo baseRoad = seg.Tier == RoadTier.Arterial ? perimeterRoad : seg.Tier == RoadTier.Collector ? result.CollectorRoad : interiorRoad;
                SegmentElevationMode elevMode = result.SegmentElevations[i];
                bool canElevate = terrainAdaptation && RoadPrefabCatalog.SupportsElevationMode(baseRoad, elevMode);

                NetInfo effectiveRoad = RoadPrefabCatalog.ResolveEffectiveRoad(baseRoad, elevMode);
                result.SegmentRoads[i] = effectiveRoad;
                result.Directions[i] = RoadTraffic.Planned(plan, seg, effectiveRoad);
                float halfWidth = effectiveRoad != null ? effectiveRoad.m_halfWidth : GridSpec.DefaultRoadHalfWidthMeters;

                SegmentCollisionFlags flags = SegmentCollisionFlags.None;

                if (OutsideArea(areas, p0, p1, halfWidth, ref areaUnavailable))
                {
                    flags |= SegmentCollisionFlags.OutOfArea;
                    outOfAreaCount++;
                }

                if (elevMode != SegmentElevationMode.Ground && !canElevate)
                {
                    flags |= SegmentCollisionFlags.MissingElevation;
                    unsupported++;
                }
                if (segOverWater[i] && (!canElevate || elevMode != SegmentElevationMode.Bridge ||
                    Math.Min(result.NodeHeights[seg.StartNodeIndex],result.NodeHeights[seg.EndNodeIndex]) < levels[i] + clearance - .001f))
                {
                    flags |= SegmentCollisionFlags.Water;
                    waterCount++;
                }

                float h0 = result.NodeHeights[seg.StartNodeIndex];
                float h1 = result.NodeHeights[seg.EndNodeIndex];
                float horizLen = Math.Max(1f, Vec2.Distance(p0, p1));
                if (Math.Abs(h1 - h0) / horizLen > maximumSlope + .00001f)
                {
                    flags |= SegmentCollisionFlags.TooSteep;
                    steepCount++;
                }

                SegmentCollisionFlags obstacleFlags = _spatialIndex.CheckSegmentCollision(p0, p1, halfWidth,
                    start: result.Attachment(seg.StartNodeIndex), end: result.Attachment(seg.EndNodeIndex));
                if ((obstacleFlags & SegmentCollisionFlags.RoadOverlap) != 0)
                {
                    flags |= SegmentCollisionFlags.RoadOverlap;
                    roadOverlapCount++;
                }

                if ((obstacleFlags & SegmentCollisionFlags.BuildingOverlap) != 0)
                {
                    flags |= SegmentCollisionFlags.BuildingOverlap;
                    buildingOverlapCount++;
                }

                result.SegmentFlags[i] = flags;
                if (flags != SegmentCollisionFlags.None)
                {
                    result.ConflictCount++;
                }
                else
                {
                    if (elevMode == SegmentElevationMode.Bridge) result.BridgeSegmentCount++;
                    else if (elevMode == SegmentElevationMode.Elevated) result.ElevatedSegmentCount++;

                    var from = new Vector3(p0.X, h0, p0.Z);
                    var to = new Vector3(p1.X, h1, p1.Z);
                    result.AddMaintenance(effectiveRoad, from, to);
                    totalCost += EstimateSegmentCost(effectiveRoad, from, to,
                        h0 - rawHeights[seg.StartNodeIndex],
                        h1 - rawHeights[seg.EndNodeIndex]);
                }
            }

            var degree = plan.Pattern == LayoutKind.Cross ? null : new int[nodeCount];
            int closeLinks = result.FinalizeSelection(plan,degree);
            for (int i = 0; i < nodeCount; i++)
                if (result.NeedNode[i] && result.SnappedNodeIds[i] == 0 && result.SplitTargetSegmentIds[i] == 0)
                    result.RequiredNodes++;
            result.RequiredNodes += result.SplitJunctionCount;
            result.RequiredSegments = result.BuildSegments.Count + result.AutoConnectors.Count +
                                      result.SplitJunctionCount + result.Splits.Count;
            if (plan.Pipes)
            {
                if (_water == null) _water = new WaterNetwork();
                result.Pipes = WaterPlan.Calculate(result,_water);
                result.RequiredNodes += result.Pipes.NewNodes;
                result.RequiredSegments += result.Pipes.Links.Count;
                totalCost += result.Pipes.Cost;
            }
            result.CapacityExceeded = !result.HasCapacity(Singleton<NetManager>.instance);
            // 只有能实际连接的支路才参与预览和计费。
            for (int i = 0; i < result.AutoConnectors.Count; i++)
            {
                ConnectorLink link = result.AutoConnectors[i];
                NetInfo connRoad = RoadPrefabCatalog.ResolveEffectiveRoad(perimeterRoad, link.ElevationMode);
                if (RoadTraffic.LaneDirection(connRoad) != 0)
                {
                    link.Direction = plan.Reverse ^ (plan.Traffic != TrafficPattern.Forward && i % 2 != 0) ? -1 : 1;
                    result.AutoConnectors[i] = link;
                }
                Vec2 pA = result.SnappedPositions[link.GridNodeIndex];
                float hA = result.NodeHeights[link.GridNodeIndex];
                float rawA = rawHeights[link.GridNodeIndex];
                var from = new Vector3(pA.X, hA, pA.Z);
                var to = new Vector3(link.ExistingPosition.X, link.ExistingHeight, link.ExistingPosition.Z);
                result.AddMaintenance(connRoad, from, to);
                totalCost += EstimateSegmentCost(connRoad, from, to, hA - rawA, 0f);
            }

            if (!totalCost.HasValue) result.CostError = "无法获取有效道路造价，请更换道路类型";
            else if (totalCost > int.MaxValue) result.CostError = "建造总价超限，请缩小范围";
            else result.EstimatedCost = (int)totalCost.Value;

            EconomyManager em = Singleton<EconomyManager>.instance;
            if (em != null && result.EstimatedCost > 0)
            {
                result.CanAfford = em.PeekResource(EconomyManager.Resource.Construction, result.EstimatedCost) >= result.EstimatedCost;
            }
            else
            {
                result.CanAfford = true;
            }

            int buildableCount = result.BuildSegments.Count;
            if (result.ConflictCount == 0)
            {
                List<string> extras = new List<string>();
                if (result.ReusedSegmentCount > 0)
                {
                    extras.Add("复用已有路:" + result.ReusedSegmentCount);
                }
                int connTotal = result.SnappedNodeCount + result.SplitJunctionCount + result.AutoConnectors.Count;
                if (connTotal > 0)
                {
                    extras.Add("自动连路:" + connTotal);
                }
                if (result.BridgeSegmentCount > 0)
                {
                    extras.Add("桥梁:" + result.BridgeSegmentCount);
                }
                if (result.ElevatedSegmentCount > 0)
                {
                    extras.Add("高架:" + result.ElevatedSegmentCount);
                }

                string suffix = extras.Count > 0 ? " | " + string.Join(", ", extras.ToArray()) : string.Empty;
                result.SummaryText = "可建造 (" + buildableCount + " 新段" + suffix + ")";
            }
            else
            {
                List<string> reasons = new List<string>();
                if (outsideSelection > 0) reasons.Add("吸附后超出选区 " + outsideSelection);
                if (unsupported > 0) reasons.Add("道路无桥梁或高架预设:" + unsupported);
                if (unsafeGapCount > 0) reasons.Add("缺口过短或端点未连通，无法安全补建:" + unsafeGapCount);
                if (roadOverlapCount > 0) reasons.Add("道路重叠:" + roadOverlapCount);
                if (buildingOverlapCount > 0) reasons.Add("建筑冲突:" + buildingOverlapCount);
                if (waterCount > 0) reasons.Add("水域:" + waterCount);
                if (steepCount > 0) reasons.Add("坡度过陡:" + steepCount);
                if (!areaUnavailable && outOfAreaCount > 0) reasons.Add("路面触及未解锁区域或地图边界 " + outOfAreaCount + " 段");
                result.SummaryText = "发现 " + result.ConflictCount + " 处碰撞 (" + string.Join(", ", reasons.ToArray()) + ")";
            }

            if (plan.SharedEdge)
            {
                for (int i = 0; i < plan.Segments.Count; i++)
                {
                    var edge = plan.Segments[i];
                    if (edge.IsHorizontal && edge.LineIndex == 0 && !result.SegmentReuseExisting[i])
                        result.BoundaryError = "共享边不完整，请重新选择已建道路";
                }
            }
            if (plan.EnclosingRoads != null && result.BoundaryError == null)
            {
                var roads = new HashSet<ushort>(plan.EnclosingRoads);
                var endpoints = new HashSet<ushort>();
                foreach (ushort id in roads)
                {
                    var edge = Singleton<NetManager>.instance.m_segments.m_buffer[id];
                    endpoints.Add(edge.m_startNode);
                    endpoints.Add(edge.m_endNode);
                }
                bool connected = false;
                for (int i = 0; i < result.NeedNode.Length; i++)
                    if (result.NeedNode[i] && (roads.Contains(result.SplitTargetSegmentIds[i]) ||
                        endpoints.Contains(result.SnappedNodeIds[i]))) { connected = true; break; }
                if (!connected) result.BoundaryError = "没有可用的外围接入口，请调整角度或间距";
            }
            if (plan.Pattern != LayoutKind.Cross)
            {
                if (closeLinks > 0) result.SummaryText = "接路过近，略过 " + closeLinks + " 条连接线 · " + result.SummaryText;
                for (int i = 0; i < segCount; i++)
                {
                    if (result.SegmentFlags[i] != SegmentCollisionFlags.None) continue;
                    var edge = plan.Segments[i];
                    if (result.Directions[i] != 0 && !result.SegmentReuseExisting[i] &&
                        (!edge.IsPerimeter || plan.Traffic != TrafficPattern.Loop))
                        result.BoundaryError = "此布局内部需双向道路，外围单行道请选择外围循环";
                }
                foreach (var connection in result.AutoConnectors) degree[connection.GridNodeIndex]++;
                if (result.BoundaryError == null && plan.MinJunctionMeters > 0 &&
                    result.SnappedNodeCount + result.SplitJunctionCount + result.AutoConnectors.Count > 0)
                    CheckJunctionSpacing(plan, result, degree);
                result.UnexpectedEnds = new bool[nodeCount];
                int intended = 0, broken = 0;
                for (int i = 0; i < nodeCount; i++)
                {
                    if (degree[i] != 1 || result.SnappedNodeIds[i] != 0 || result.SplitTargetSegmentIds[i] != 0) continue;
                    if (plan.Nodes[i].IntendedEnd) intended++;
                    else { broken++; result.UnexpectedEnds[i] = true; }
                }
                if (intended > 0) result.SummaryText += " · 预期尽头 " + intended;
                if (broken > 0) result.SummaryText = "意外断路 " + broken + " · " + result.SummaryText;
            }
            if (boundaryNote != null) result.SummaryText = boundaryNote + " · " + result.SummaryText;
            if (result.BoundaryError != null) result.SummaryText = result.BoundaryError;
            if (plan.ShortSegments > 0) result.SummaryText = "已略过过短路段 " + plan.ShortSegments + " 段 · " + result.SummaryText;
            result.SummaryText = RoadTraffic.Describe(plan, result) + result.SummaryText;
            result.AreaConflict = areaUnavailable || outOfAreaCount > 0;
            if (areaUnavailable)
                result.SummaryText = result.BoundaryError = "无法确认可建造范围，请检查地图与区域模组";
            result.SummaryText += GridConnectivity.Describe(plan, result.SegmentFlags, result.SegmentReuseExisting,
                result.SnappedNodeIds, result.SplitTargetSegmentIds, result.SnappedPositions, result.AutoConnectors);
            if (result.CostError != null) result.SummaryText = result.CostError;
            return result;
        }

        private void CheckJunctionSpacing(GridPlan plan, GridValidationResult result, int[] degree)
        {
            // 已有路段的连接数由游戏提供，不能把复用部分再算一次。直路上的分段节点不算路口。
            var connected = (int[])degree.Clone();
            for (int i = 0; i < plan.Segments.Count; i++)
            {
                if (!result.SegmentReuseExisting[i]) continue;
                var edge = plan.Segments[i];
                connected[edge.StartNodeIndex]--;
                connected[edge.EndNodeIndex]--;
            }
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            float limit = plan.MinJunctionMeters - .01f;
            _layoutJunctions.Clear();
            for (int i = 0; i < connected.Length; i++)
            {
                ushort existing = result.SnappedNodeIds[i];
                ushort split = result.SplitTargetSegmentIds[i];
                if (existing != 0) connected[i] += nodes[existing].CountSegments();
                else if (split != 0) connected[i] += 2;
                if (Math.Max(degree[i],connected[i]) < 3) continue;
                var p = result.SnappedPositions[i];
                foreach (int other in _layoutJunctions.Query(p,p,limit))
                {
                    if (!result.NeedNode[i] && !result.NeedNode[other]) continue;
                    var q = result.SnappedPositions[other];
                    if (split != 0 && split == result.SplitTargetSegmentIds[other] && p.Equals(q)) continue;
                    if (Vec2.DistanceSq(p,q) >= limit*limit) continue;
                    result.BoundaryError = string.Format("接路后路口间距 {0:0.#} 米，低于 {1:0} 米。请调整选区或关闭自动连路",
                        Vec2.Distance(p,q),plan.MinJunctionMeters);
                    return;
                }
                _layoutJunctions.Add(i,p,p,0);
            }
        }

        private static void MergeNearbySplits(GridValidationResult result)
        {
            if (result.SplitJunctionCount < 2) return;
            var groups = Enumerable.Range(0, result.SplitTargetSegmentIds.Length)
                .Where(i => result.SplitTargetSegmentIds[i] != 0)
                .GroupBy(i => result.SplitTargetSegmentIds[i]);
            foreach (var group in groups)
            {
                int previous = -1;
                foreach (var i in group.OrderBy(index => result.SplitT[index]))
                {
                    if (previous >= 0)
                    {
                        float dh = result.NodeHeights[i] - result.NodeHeights[previous];
                        if (Vec2.DistanceSq(result.SnappedPositions[i], result.SnappedPositions[previous]) + dh * dh < 36f)
                        {
                            result.SnappedPositions[i] = result.SnappedPositions[previous];
                            result.NodeHeights[i] = result.NodeHeights[previous];
                            result.SplitDirections[i] = result.SplitDirections[previous];
                            result.SplitT[i] = result.SplitT[previous];
                            continue;
                        }
                    }
                    previous = i;
                }
            }
        }

        private static int? EstimateSegmentCost(
            NetInfo roadInfo,
            Vector3 startPos,
            Vector3 endPos,
            float startElevation,
            float endElevation)
        {
            if (roadInfo == null || roadInfo.m_netAI == null)
            {
                return null;
            }

            try
            {
                int cost = roadInfo.m_netAI.GetConstructionCost(startPos, endPos, startElevation, endElevation);
                return cost >= 0 ? cost : (int?)null;
            }
            catch
            {
                return null;
            }
        }

        // 让游戏及已安装的区域模组判定整段路面，避免假定地图地块数量或原点。
        internal static bool OutsideArea(GameAreaManager areas, Vec2 a, Vec2 b, float halfWidth, ref bool unavailable)
        {
            if (unavailable) return true;
            var side = (b - a).Normalized.PerpendicularLeft * halfWidth;
            var quad = new ColossalFramework.Math.Quad2
            {
                a = new Vector2(a.X - side.X, a.Z - side.Z),
                b = new Vector2(a.X + side.X, a.Z + side.Z),
                c = new Vector2(b.X + side.X, b.Z + side.Z),
                d = new Vector2(b.X - side.X, b.Z - side.Z)
            };
            try { return areas.QuadOutOfArea(quad); }
            catch (Exception)
            {
                unavailable = true;
                return true;
            }
        }

        private static bool HasWaterAt(TerrainManager tm, Vec2 p)
        {
            return tm.HasWater(new Vector2(p.X, p.Z));
        }
    }
}
