using System;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.Game
{
    // 游戏用端点和端点方向重建三次曲线。预览定位和拆分必须使用同一组控制点。
    internal struct RoadCurve
    {
        private Vector3 a, b, c, d;

        public RoadCurve(NetSegment road, NetNode start, NetNode end)
        {
            a = start.m_position;
            d = end.m_position;
            NetSegment.CalculateMiddlePoints(a, road.m_startDirection, d, road.m_endDirection,
                (start.m_flags & NetNode.Flags.Middle) != 0, (end.m_flags & NetNode.Flags.Middle) != 0, out b, out c);
        }

        public int Samples
        {
            get
            {
                Vec2 p = XZ(a), q = XZ(d);
                if (CollisionMath.PointToSegmentDistanceSq(XZ(b), p, q) < 0.01f &&
                    CollisionMath.PointToSegmentDistanceSq(XZ(c), p, q) < 0.01f) return 1;
                return 16;
            }
        }

        public static Vec2 XZ(Vector3 p) => new Vec2(p.x, p.z);

        public Vector3 Position(float t)
        {
            float u = 1 - t;
            return a * (u*u*u) + b * (3*u*u*t) + c * (3*u*t*t) + d * (t*t*t);
        }

        public Vector3 Heading(float t)
        {
            float u = 1 - t;
            var dir = (b - a) * (u*u) + (c - b) * (2*u*t) + (d - c) * (t*t);
            dir.y = 0;
            if (dir.sqrMagnitude < 1e-6f) throw new InvalidOperationException("道路切线无效");
            dir.Normalize();
            return dir;
        }

        // 先由折线索引定位曲线区间，再在区间内细化最近点，避免发夹弯选错分支。
        public float Project(Vec2 point, float lo, float hi)
        {
            for (int i = 0; i < 28; i++)
            {
                float s = lo + (hi-lo)/3f, t = hi - (hi-lo)/3f;
                if (Vec2.DistanceSq(point, XZ(Position(s))) < Vec2.DistanceSq(point, XZ(Position(t)))) hi = t;
                else lo = s;
            }
            return (lo + hi) * .5f;
        }
    }
}
