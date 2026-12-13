using System;
using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    public enum GridZoneMode
    {
        None = 0,
        ResidentialLow = 1,
        ResidentialHigh = 2,
        CommercialLow = 3,
        CommercialHigh = 4,
        Industrial = 5,
        Office = 6,
        MixedOuterComLowInnerResLow = 7,
        MixedOuterComHighInnerResHigh = 8,
        MixedInnerComLowOuterResLow = 9,
        MixedInnerComHighOuterResHigh = 10,
        MixedOuterOfficeInnerResLow = 11,
        MixedOuterOfficeInnerResHigh = 12,
        MixedOuterComLowInnerOffice = 13,
        MixedOuterComHighInnerOffice = 14,
        MixedOuterComLowInnerInd = 15
    }

    public enum SegmentElevationMode
    {
        Ground = 0,
        Elevated = 1,
        Bridge = 2
    }

    public struct ExistingRoadNode
    {
        public ushort NodeId;
        public Vec2 Position;
        public float Height;
        public float HalfWidth;
    }

    public struct ExistingRoadSegment
    {
        public ushort SegmentId;
        public float StartT, EndT;
        public Vec2 StartPos;
        public Vec2 EndPos;
        public float StartHeight;
        public float EndHeight;
        public float HalfWidth;
    }

    public struct ConnectorLink
    {
        public int GridNodeIndex;
        public ushort ExistingNodeId;
        public Vec2 ExistingPosition;
        public float ExistingHeight;
        public float LengthMeters;
        public SegmentElevationMode ElevationMode;
    }

    /// <summary>
    /// Pure automation math for V0.2: optimal zoning spacing, terrain slope adaptation, road node snapping,
    /// and continuous grid extension off existing roads.
    /// </summary>
    public static class GridAutomation
    {
        public const float DefaultBridgeClearanceMeters = 8f;
        public const float DefaultElevatedThresholdMeters = 3.5f;
        public const float DefaultSnapNodeRadiusMeters = 14f;
        public const float DefaultMaxConnectorLengthMeters = 36f;

        /// <summary>
        /// Computes optimal CS1 grid spacing (in 8m cells) so back-to-back 4-cell zoning rows fit without wasted gaps.
        /// Short side = roadWidthCells + 8 (4+4 depth); Long side = roadWidthCells + 16 (4x4 lots x 4).
        /// </summary>
        public static void ComputeOptimalSpacingCells(
            float perimeterHalfWidthMeters,
            float interiorHalfWidthMeters,
            out int spacingXCells,
            out int spacingZCells)
        {
            float pHalf = perimeterHalfWidthMeters > 0f ? perimeterHalfWidthMeters : GridSpec.DefaultRoadHalfWidthMeters;
            float iHalf = interiorHalfWidthMeters > 0f ? interiorHalfWidthMeters : GridSpec.DefaultRoadHalfWidthMeters;

            // Ensure even blocks bordered by a wider perimeter arterial preserve full 4+4 = 8 zoning cells
            float combinedRoadWidth = Math.Max(pHalf, iHalf) + iHalf;
            int roadCells = (int)Math.Ceiling(combinedRoadWidth / GridSpec.CellSizeMeters);

            spacingXCells = GridSpec.ClampSpacing(roadCells + 8);
            spacingZCells = GridSpec.ClampSpacing(roadCells + 16);
        }

        /// <summary>
        /// Smooths node heights to satisfy maxSlopeRatio and water bridge clearance without burying roads below terrain.
        /// Classifies each segment as Ground, Elevated, or Bridge.
        /// </summary>
        public static void AdaptTerrainHeights(
            GridPlan plan,
            float[] rawTerrainHeights,
            float[] waterSurfaceHeights,
            bool[] nodeOverWater,
            bool[] segmentOverWater,
            float maxSlopeRatio,
            float bridgeClearanceMeters,
            float elevatedThresholdMeters,
            out float[] adaptedHeights,
            out SegmentElevationMode[] segmentModes)
        {
            int nodeCount = plan != null ? plan.Nodes.Count : 0;
            int segCount = plan != null ? plan.Segments.Count : 0;

            adaptedHeights = new float[nodeCount];
            segmentModes = new SegmentElevationMode[segCount];

            if (nodeCount == 0 || segCount == 0 || rawTerrainHeights == null || rawTerrainHeights.Length < nodeCount)
            {
                return;
            }

            float[] minHeights = new float[nodeCount];
            for (int i = 0; i < nodeCount; i++)
            {
                float minH = rawTerrainHeights[i];
                if (nodeOverWater != null && i < nodeOverWater.Length && nodeOverWater[i] &&
                    waterSurfaceHeights != null && i < waterSurfaceHeights.Length)
                {
                    float waterClearH = waterSurfaceHeights[i] + bridgeClearanceMeters;
                    if (waterClearH > minH)
                    {
                        minH = waterClearH;
                    }
                }

                minHeights[i] = minH;
                adaptedHeights[i] = minH;
            }

            if (segmentOverWater != null && waterSurfaceHeights != null)
            {
                for (int i = 0; i < segCount; i++)
                {
                    if (i < segmentOverWater.Length && segmentOverWater[i])
                    {
                        GridSegment seg = plan.Segments[i];
                        float waterClear = Math.Max(
                            waterSurfaceHeights[seg.StartNodeIndex],
                            waterSurfaceHeights[seg.EndNodeIndex]) + bridgeClearanceMeters;
                        if (waterClear > adaptedHeights[seg.StartNodeIndex])
                        {
                            adaptedHeights[seg.StartNodeIndex] = waterClear;
                        }
                        if (waterClear > adaptedHeights[seg.EndNodeIndex])
                        {
                            adaptedHeights[seg.EndNodeIndex] = waterClear;
                        }
                    }
                }
            }

            float slopeLimit = maxSlopeRatio > 0.01f ? maxSlopeRatio : 0.15f;
            for (int iter = 0; iter < 24; iter++)
            {
                bool changed = false;
                for (int i = 0; i < segCount; i++)
                {
                    GridSegment seg = plan.Segments[i];
                    int a = seg.StartNodeIndex;
                    int b = seg.EndNodeIndex;
                    float maxDiff = Math.Max(1f, seg.LengthMeters) * slopeLimit;

                    float ha = adaptedHeights[a];
                    float hb = adaptedHeights[b];
                    if (ha - hb > maxDiff + 1e-3f)
                    {
                        adaptedHeights[b] = ha - maxDiff;
                        changed = true;
                    }
                    else if (hb - ha > maxDiff + 1e-3f)
                    {
                        adaptedHeights[a] = hb - maxDiff;
                        changed = true;
                    }
                }

                if (!changed)
                {
                    break;
                }
            }

            for (int i = 0; i < segCount; i++)
            {
                GridSegment seg = plan.Segments[i];
                int a = seg.StartNodeIndex;
                int b = seg.EndNodeIndex;

                bool overWater =
                    (segmentOverWater != null && i < segmentOverWater.Length && segmentOverWater[i]) ||
                    (nodeOverWater != null && a < nodeOverWater.Length && nodeOverWater[a]) ||
                    (nodeOverWater != null && b < nodeOverWater.Length && nodeOverWater[b]);

                float elevA = adaptedHeights[a] - rawTerrainHeights[a];
                float elevB = adaptedHeights[b] - rawTerrainHeights[b];
                float maxElev = Math.Max(elevA, elevB);

                if (overWater)
                {
                    segmentModes[i] = SegmentElevationMode.Bridge;
                }
                else if (maxElev >= elevatedThresholdMeters)
                {
                    segmentModes[i] = SegmentElevationMode.Elevated;
                }
                else
                {
                    segmentModes[i] = SegmentElevationMode.Ground;
                }
            }
        }

        /// <summary>
        /// Finds the closest existing road node within [minDistance, maxDistance]. Returns -1 if none found.
        /// </summary>
        public static int FindNearestExistingNode(
            Vec2 position,
            IList<ExistingRoadNode> existingNodes,
            float minDistance,
            float maxDistance)
        {
            if (existingNodes == null || existingNodes.Count == 0 || maxDistance <= 0f)
            {
                return -1;
            }

            float minSq = minDistance > 0f ? minDistance * minDistance : 0f;
            float bestSq = maxDistance * maxDistance;
            int bestIdx = -1;

            for (int i = 0; i < existingNodes.Count; i++)
            {
                float dSq = Vec2.DistanceSq(position, existingNodes[i].Position);
                if (dSq >= minSq && dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        /// <summary>
        /// Finds the closest point on any existing road segment within maxDistance (or halfWidth + extraMargin).
        /// Returns the segment index, or -1 if none found.
        /// </summary>
        public static int FindClosestSegmentPoint(
            Vec2 target,
            IList<ExistingRoadSegment> existingSegments,
            float extraMarginMeters,
            out Vec2 projectedPoint,
            out float projectedHeight,
            out float normalizedT)
        {
            projectedPoint = target;
            projectedHeight = 0f;
            normalizedT = 0f;

            if (existingSegments == null || existingSegments.Count == 0)
            {
                return -1;
            }

            int bestIdx = -1;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < existingSegments.Count; i++)
            {
                ExistingRoadSegment seg = existingSegments[i];
                Vec2 ab = seg.EndPos - seg.StartPos;
                float lenSq = ab.LengthSq;
                if (lenSq <= 1e-4f)
                {
                    continue;
                }

                float t = Vec2.Dot(target - seg.StartPos, ab) / lenSq;
                if (t < 0f) t = 0f;
                else if (t > 1f) t = 1f;

                Vec2 proj = seg.StartPos + ab * t;
                float distSq = Vec2.DistanceSq(target, proj);
                float limit = seg.HalfWidth + extraMarginMeters;
                if (distSq <= limit * limit && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIdx = i;
                    projectedPoint = proj;
                    projectedHeight = seg.StartHeight + (seg.EndHeight - seg.StartHeight) * t;
                    normalizedT = t;
                }
            }

            return bestIdx;
        }

        /// <summary>
        /// Returns true when a planned segment runs collinearly right along existing road(s) and should be reused
        /// instead of flagged as a collision or rebuilt as a duplicate.
        /// </summary>
        public static bool IsSegmentCoveredByExistingRoad(
            Vec2 p0,
            Vec2 p1,
            IList<ExistingRoadSegment> existingSegments,
            float toleranceMeters = 3.5f)
        {
            if (existingSegments == null || existingSegments.Count == 0)
            {
                return false;
            }

            Vec2 delta = p1 - p0;
            float len = delta.Length;
            if (len <= 1e-3f)
            {
                return false;
            }

            Vec2 dir = delta / len;
            Vec2 mid = Vec2.Lerp(p0, p1, 0.5f);
            Vec2 q1 = Vec2.Lerp(p0, p1, 0.25f);
            Vec2 q3 = Vec2.Lerp(p0, p1, 0.75f);

            return IsPointOnParallelRoad(q1, dir, existingSegments, toleranceMeters) &&
                   IsPointOnParallelRoad(mid, dir, existingSegments, toleranceMeters) &&
                   IsPointOnParallelRoad(q3, dir, existingSegments, toleranceMeters);
        }

        private static bool IsPointOnParallelRoad(
            Vec2 point,
            Vec2 plannedDir,
            IList<ExistingRoadSegment> existingSegments,
            float toleranceMeters)
        {
            for (int i = 0; i < existingSegments.Count; i++)
            {
                ExistingRoadSegment seg = existingSegments[i];
                Vec2 ab = seg.EndPos - seg.StartPos;
                float segLen = ab.Length;
                if (segLen <= 1e-3f)
                {
                    continue;
                }

                // Require roughly parallel alignment (~<= 30 degrees) so perpendicular crossings are not treated as reused
                float align = Math.Abs(Vec2.Dot(plannedDir, ab / segLen));
                if (align < 0.85f)
                {
                    continue;
                }

                float limit = seg.HalfWidth + toleranceMeters;
                if (CollisionMath.PointToSegmentDistanceSq(point, seg.StartPos, seg.EndPos) <= limit * limit)
                {
                    return true;
                }
            }

            return false;
        }

        public const int ZoneModeCount = (int)GridZoneMode.MixedOuterComLowInnerInd + 1;

        /// <summary>
        /// Resolves a potentially mixed GridZoneMode into the concrete single-zone type for a perimeter or interior road segment.
        /// </summary>
        public static GridZoneMode ResolveSegmentZone(GridZoneMode mode, bool isPerimeter)
        {
            switch (mode)
            {
                case GridZoneMode.MixedOuterComLowInnerResLow:
                    return isPerimeter ? GridZoneMode.CommercialLow : GridZoneMode.ResidentialLow;
                case GridZoneMode.MixedOuterComHighInnerResHigh:
                    return isPerimeter ? GridZoneMode.CommercialHigh : GridZoneMode.ResidentialHigh;
                case GridZoneMode.MixedInnerComLowOuterResLow:
                    return isPerimeter ? GridZoneMode.ResidentialLow : GridZoneMode.CommercialLow;
                case GridZoneMode.MixedInnerComHighOuterResHigh:
                    return isPerimeter ? GridZoneMode.ResidentialHigh : GridZoneMode.CommercialHigh;
                case GridZoneMode.MixedOuterOfficeInnerResLow:
                    return isPerimeter ? GridZoneMode.Office : GridZoneMode.ResidentialLow;
                case GridZoneMode.MixedOuterOfficeInnerResHigh:
                    return isPerimeter ? GridZoneMode.Office : GridZoneMode.ResidentialHigh;
                case GridZoneMode.MixedOuterComLowInnerOffice:
                    return isPerimeter ? GridZoneMode.CommercialLow : GridZoneMode.Office;
                case GridZoneMode.MixedOuterComHighInnerOffice:
                    return isPerimeter ? GridZoneMode.CommercialHigh : GridZoneMode.Office;
                case GridZoneMode.MixedOuterComLowInnerInd:
                    return isPerimeter ? GridZoneMode.CommercialLow : GridZoneMode.Industrial;
                default:
                    return mode;
            }
        }

        public static string GetZoneModeLabel(GridZoneMode mode)
        {
            switch (mode)
            {
                case GridZoneMode.ResidentialLow: return "全部: 低密住宅";
                case GridZoneMode.ResidentialHigh: return "全部: 高密住宅";
                case GridZoneMode.CommercialLow: return "全部: 低密商业";
                case GridZoneMode.CommercialHigh: return "全部: 高密商业";
                case GridZoneMode.Industrial: return "全部: 工业区";
                case GridZoneMode.Office: return "全部: 办公区";
                case GridZoneMode.MixedOuterComLowInnerResLow: return "外商内住 (低密)";
                case GridZoneMode.MixedOuterComHighInnerResHigh: return "外商内住 (高密)";
                case GridZoneMode.MixedInnerComLowOuterResLow: return "内商外住 (低密)";
                case GridZoneMode.MixedInnerComHighOuterResHigh: return "内商外住 (高密)";
                case GridZoneMode.MixedOuterOfficeInnerResLow: return "外办内住 (低密)";
                case GridZoneMode.MixedOuterOfficeInnerResHigh: return "外办内住 (高密)";
                case GridZoneMode.MixedOuterComLowInnerOffice: return "外商内办 (低密)";
                case GridZoneMode.MixedOuterComHighInnerOffice: return "外商内办 (高密)";
                case GridZoneMode.MixedOuterComLowInnerInd: return "外商内工 (低密)";
                default: return "关闭 (不分区)";
            }
        }

        public static GridZoneMode ClampZoneMode(int value)
        {
            if (value < 0 || value >= ZoneModeCount)
            {
                return GridZoneMode.None;
            }

            return (GridZoneMode)value;
        }
    }
}
