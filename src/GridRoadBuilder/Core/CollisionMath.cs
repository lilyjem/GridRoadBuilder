using System;
using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    [Flags]
    public enum SegmentCollisionFlags
    {
        None = 0,
        OutOfArea = 1,
        Water = 2,
        TooSteep = 4,
        RoadOverlap = 8,
        BuildingOverlap = 16,
        UnsafeGap = 32,
        MissingElevation = 64,
        OutsideSelection = 128
    }

    public struct RoadAttachment
    {
        public ushort NodeId;
        public ushort SegmentId;

        public bool Matches(SegmentObstacle road)
        {
            return (SegmentId != 0 && SegmentId == road.SegmentId) ||
                   (NodeId != 0 && (NodeId == road.StartId || NodeId == road.EndId));
        }
    }

    public struct SegmentObstacle
    {
        public ushort SegmentId, StartId, EndId;
        public Vec2 A;
        public Vec2 B;
        public float HalfWidth;
    }

    public struct CircleObstacle
    {
        public Vec2 Center;
        public float Radius;
    }

    public static class CollisionMath
    {
        private const float CollinearEpsilon = 1e-4f;

        public static float PointToSegmentDistanceSq(Vec2 p, Vec2 a, Vec2 b)
        {
            Vec2 ab = b - a;
            float lenSq = ab.LengthSq;
            if (lenSq <= 1e-8f)
            {
                return Vec2.DistanceSq(p, a);
            }

            float t = Vec2.Dot(p - a, ab) / lenSq;
            if (t < 0f)
            {
                t = 0f;
            }
            else if (t > 1f)
            {
                t = 1f;
            }

            Vec2 proj = a + ab * t;
            return Vec2.DistanceSq(p, proj);
        }

        public static bool SegmentsIntersect(Vec2 a1, Vec2 a2, Vec2 b1, Vec2 b2)
        {
            if (Math.Max(a1.X, a2.X) < Math.Min(b1.X, b2.X) - CollinearEpsilon ||
                Math.Max(b1.X, b2.X) < Math.Min(a1.X, a2.X) - CollinearEpsilon ||
                Math.Max(a1.Z, a2.Z) < Math.Min(b1.Z, b2.Z) - CollinearEpsilon ||
                Math.Max(b1.Z, b2.Z) < Math.Min(a1.Z, a2.Z) - CollinearEpsilon)
            {
                return false;
            }

            float d1 = Vec2.Cross(b2 - b1, a1 - b1);
            float d2 = Vec2.Cross(b2 - b1, a2 - b1);
            float d3 = Vec2.Cross(a2 - a1, b1 - a1);
            float d4 = Vec2.Cross(a2 - a1, b2 - a1);

            if (((d1 > CollinearEpsilon && d2 < -CollinearEpsilon) || (d1 < -CollinearEpsilon && d2 > CollinearEpsilon)) &&
                ((d3 > CollinearEpsilon && d4 < -CollinearEpsilon) || (d3 < -CollinearEpsilon && d4 > CollinearEpsilon)))
            {
                return true;
            }

            if (Math.Abs(d1) <= CollinearEpsilon && OnSegment(b1, b2, a1)) return true;
            if (Math.Abs(d2) <= CollinearEpsilon && OnSegment(b1, b2, a2)) return true;
            if (Math.Abs(d3) <= CollinearEpsilon && OnSegment(a1, a2, b1)) return true;
            if (Math.Abs(d4) <= CollinearEpsilon && OnSegment(a1, a2, b2)) return true;

            return false;
        }

        public static float SegmentToSegmentDistanceSq(Vec2 a1, Vec2 a2, Vec2 b1, Vec2 b2)
        {
            if (SegmentsIntersect(a1, a2, b1, b2))
            {
                return 0f;
            }

            float d0 = PointToSegmentDistanceSq(a1, b1, b2);
            float d1 = PointToSegmentDistanceSq(a2, b1, b2);
            float d2 = PointToSegmentDistanceSq(b1, a1, a2);
            float d3 = PointToSegmentDistanceSq(b2, a1, a2);

            return Math.Min(Math.Min(d0, d1), Math.Min(d2, d3));
        }

        private static bool OnSegment(Vec2 p, Vec2 q, Vec2 r)
        {
            return r.X <= Math.Max(p.X, q.X) + CollinearEpsilon &&
                   r.X >= Math.Min(p.X, q.X) - CollinearEpsilon &&
                   r.Z <= Math.Max(p.Z, q.Z) + CollinearEpsilon &&
                   r.Z >= Math.Min(p.Z, q.Z) - CollinearEpsilon;
        }
    }

    /// <summary>
    /// Spatial hash index for fast collision detection against existing roads and buildings.
    /// </summary>
    public sealed class ObstacleSpatialIndex
    {
        public const float CellSize = 64f;

        private readonly List<SegmentObstacle> _roads = new List<SegmentObstacle>();
        private readonly List<int> _roadVisitStamp = new List<int>();
        private readonly List<CircleObstacle> _buildings = new List<CircleObstacle>();
        private readonly List<int> _buildingVisitStamp = new List<int>();

        private readonly Dictionary<long, List<int>> _roadGrid = new Dictionary<long, List<int>>();
        private readonly Dictionary<long, List<int>> _buildingGrid = new Dictionary<long, List<int>>();
        private int _queryStamp;

        public int RoadCount
        {
            get { return _roads.Count; }
        }

        public int BuildingCount
        {
            get { return _buildings.Count; }
        }

        public void Clear()
        {
            _roads.Clear();
            _roadVisitStamp.Clear();
            _buildings.Clear();
            _buildingVisitStamp.Clear();
            _roadGrid.Clear();
            _buildingGrid.Clear();
            _queryStamp = 0;
        }

        public void AddRoadSegment(Vec2 a, Vec2 b, float halfWidth, ushort segmentId = 0, ushort startId = 0, ushort endId = 0)
        {
            int idx = _roads.Count;
            _roads.Add(new SegmentObstacle
            {
                SegmentId = segmentId, StartId = startId, EndId = endId,
                A = a,
                B = b,
                HalfWidth = Math.Max(0f, halfWidth)
            });
            _roadVisitStamp.Add(0);

            float pad = Math.Max(0f, halfWidth);
            int minX = ToCell(Math.Min(a.X, b.X) - pad);
            int maxX = ToCell(Math.Max(a.X, b.X) + pad);
            int minZ = ToCell(Math.Min(a.Z, b.Z) - pad);
            int maxZ = ToCell(Math.Max(a.Z, b.Z) + pad);

            for (int cx = minX; cx <= maxX; cx++)
            {
                for (int cz = minZ; cz <= maxZ; cz++)
                {
                    InsertIndex(_roadGrid, PackKey(cx, cz), idx);
                }
            }
        }

        public void AddBuilding(Vec2 center, float radius)
        {
            int idx = _buildings.Count;
            float r = Math.Max(0f, radius);
            _buildings.Add(new CircleObstacle
            {
                Center = center,
                Radius = r
            });
            _buildingVisitStamp.Add(0);

            int minX = ToCell(center.X - r);
            int maxX = ToCell(center.X + r);
            int minZ = ToCell(center.Z - r);
            int maxZ = ToCell(center.Z + r);

            for (int cx = minX; cx <= maxX; cx++)
            {
                for (int cz = minZ; cz <= maxZ; cz++)
                {
                    InsertIndex(_buildingGrid, PackKey(cx, cz), idx);
                }
            }
        }

        public SegmentCollisionFlags CheckSegmentCollision(
            Vec2 p0,
            Vec2 p1,
            float roadHalfWidth,
            float clearanceMargin = 0.5f,
            RoadAttachment start = default(RoadAttachment),
            RoadAttachment end = default(RoadAttachment))
        {
            SegmentCollisionFlags flags = SegmentCollisionFlags.None;
            if (_roads.Count == 0 && _buildings.Count == 0)
            {
                return flags;
            }

            _queryStamp++;
            if (_queryStamp == int.MaxValue)
            {
                for (int i = 0; i < _roadVisitStamp.Count; i++) _roadVisitStamp[i] = 0;
                for (int i = 0; i < _buildingVisitStamp.Count; i++) _buildingVisitStamp[i] = 0;
                _queryStamp = 1;
            }

            float queryPad = Math.Max(0f, roadHalfWidth) + clearanceMargin + 32f;
            int minX = ToCell(Math.Min(p0.X, p1.X) - queryPad);
            int maxX = ToCell(Math.Max(p0.X, p1.X) + queryPad);
            int minZ = ToCell(Math.Min(p0.Z, p1.Z) - queryPad);
            int maxZ = ToCell(Math.Max(p0.Z, p1.Z) + queryPad);

            for (int cx = minX; cx <= maxX; cx++)
            {
                for (int cz = minZ; cz <= maxZ; cz++)
                {
                    long key = PackKey(cx, cz);

                    List<int> roadIndices;
                    if ((flags & SegmentCollisionFlags.RoadOverlap) == 0 &&
                        _roadGrid.TryGetValue(key, out roadIndices))
                    {
                        for (int i = 0; i < roadIndices.Count; i++)
                        {
                            int rIdx = roadIndices[i];
                            if (_roadVisitStamp[rIdx] == _queryStamp)
                            {
                                continue;
                            }

                            _roadVisitStamp[rIdx] = _queryStamp;
                            SegmentObstacle obs = _roads[rIdx];
                            float threshold = roadHalfWidth + obs.HalfWidth + clearanceMargin;
                            if (CollisionMath.SegmentToSegmentDistanceSq(p0, p1, obs.A, obs.B) < threshold * threshold &&
                                !LegalJunction(p0, p1, obs, start, end, threshold))
                            {
                                flags |= SegmentCollisionFlags.RoadOverlap;
                                break;
                            }
                        }
                    }

                    List<int> buildingIndices;
                    if ((flags & SegmentCollisionFlags.BuildingOverlap) == 0 &&
                        _buildingGrid.TryGetValue(key, out buildingIndices))
                    {
                        for (int i = 0; i < buildingIndices.Count; i++)
                        {
                            int bIdx = buildingIndices[i];
                            if (_buildingVisitStamp[bIdx] == _queryStamp)
                            {
                                continue;
                            }

                            _buildingVisitStamp[bIdx] = _queryStamp;
                            CircleObstacle obs = _buildings[bIdx];
                            float threshold = roadHalfWidth + obs.Radius + clearanceMargin;
                            if (CollisionMath.PointToSegmentDistanceSq(obs.Center, p0, p1) < threshold * threshold)
                            {
                                flags |= SegmentCollisionFlags.BuildingOverlap;
                                break;
                            }
                        }
                    }

                    if ((flags & (SegmentCollisionFlags.RoadOverlap | SegmentCollisionFlags.BuildingOverlap)) ==
                        (SegmentCollisionFlags.RoadOverlap | SegmentCollisionFlags.BuildingOverlap))
                    {
                        return flags;
                    }
                }
            }

            return flags;
        }

        // 只裁剪当前目标道路对应的检查范围。其他道路和建筑始终检查完整中心线。
        private static bool LegalJunction(Vec2 p0, Vec2 p1, SegmentObstacle road,
            RoadAttachment start, RoadAttachment end, float clearance)
        {
            bool atStart = start.Matches(road), atEnd = end.Matches(road);
            if (!atStart && !atEnd) return false;
            float length = Vec2.Distance(p0, p1);
            if (length <= clearance) return false;
            Vec2 direction = (p1 - p0) / length;
            Vec2 axis = (road.B - road.A).Normalized;
            float sin = Math.Abs(Vec2.Cross(direction, axis));
            float trimStart = atStart ? Trim(road, p0, direction, sin, clearance) : 0;
            float trimEnd = atEnd ? Trim(road, p1, -direction, sin, clearance) : 0;
            if (trimStart + trimEnd >= length) return false;
            return CollisionMath.SegmentToSegmentDistanceSq(p0 + direction * trimStart,
                p1 - direction * trimEnd, road.A, road.B) >= clearance * clearance;
        }

        private static float Trim(SegmentObstacle road, Vec2 origin, Vec2 direction, float sin, float clearance)
        {
            // 从既有道路端点向外延长时，只需要越过端点的圆形范围。
            if (Vec2.Dot(road.A - origin, direction) <= .001f && Vec2.Dot(road.B - origin, direction) <= .001f)
                return clearance + .05f;
            if (sin < .001f) return 0;
            return (clearance + .25f) / sin;
        }

        private static int ToCell(float coord)
        {
            return (int)Math.Floor(coord / CellSize);
        }

        private static long PackKey(int cx, int cz)
        {
            unchecked
            {
                return (((long)cx) << 32) | (uint)cz;
            }
        }

        private static void InsertIndex(Dictionary<long, List<int>> grid, long key, int index)
        {
            List<int> list;
            if (!grid.TryGetValue(key, out list))
            {
                list = new List<int>();
                grid[key] = list;
            }

            list.Add(index);
        }
    }
}
