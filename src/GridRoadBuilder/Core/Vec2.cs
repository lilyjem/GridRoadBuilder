using System;
using System.Globalization;

namespace GridRoadBuilder.Core
{
    /// <summary>
    /// Immutable 2D horizontal-plane vector (X, Z) in meters for Cities: Skylines world space.
    /// </summary>
    public struct Vec2 : IEquatable<Vec2>
    {
        public static readonly Vec2 Zero = new Vec2(0f, 0f);

        public readonly float X;
        public readonly float Z;

        public Vec2(float x, float z)
        {
            X = x;
            Z = z;
        }

        public float LengthSq
        {
            get { return X * X + Z * Z; }
        }

        public float Length
        {
            get { return (float)Math.Sqrt(X * X + Z * Z); }
        }

        public Vec2 Normalized
        {
            get
            {
                float len = Length;
                if (len <= 1e-6f)
                {
                    return Zero;
                }

                float inv = 1f / len;
                return new Vec2(X * inv, Z * inv);
            }
        }

        /// <summary>
        /// Unit vector rotated 90 degrees counter-clockwise in the XZ plane.
        /// </summary>
        public Vec2 PerpendicularLeft
        {
            get { return new Vec2(-Z, X); }
        }

        /// <summary>
        /// Unit vector rotated 90 degrees clockwise in the XZ plane.
        /// </summary>
        public Vec2 PerpendicularRight
        {
            get { return new Vec2(Z, -X); }
        }

        public static Vec2 operator +(Vec2 a, Vec2 b)
        {
            return new Vec2(a.X + b.X, a.Z + b.Z);
        }

        public static Vec2 operator -(Vec2 a, Vec2 b)
        {
            return new Vec2(a.X - b.X, a.Z - b.Z);
        }

        public static Vec2 operator -(Vec2 v)
        {
            return new Vec2(-v.X, -v.Z);
        }

        public static Vec2 operator *(Vec2 v, float scalar)
        {
            return new Vec2(v.X * scalar, v.Z * scalar);
        }

        public static Vec2 operator *(float scalar, Vec2 v)
        {
            return new Vec2(v.X * scalar, v.Z * scalar);
        }

        public static Vec2 operator /(Vec2 v, float scalar)
        {
            float inv = 1f / scalar;
            return new Vec2(v.X * inv, v.Z * inv);
        }

        public static float Dot(Vec2 a, Vec2 b)
        {
            return a.X * b.X + a.Z * b.Z;
        }

        public static float Cross(Vec2 a, Vec2 b)
        {
            return a.X * b.Z - a.Z * b.X;
        }

        public static float DistanceSq(Vec2 a, Vec2 b)
        {
            float dx = a.X - b.X;
            float dz = a.Z - b.Z;
            return dx * dx + dz * dz;
        }

        public static float Distance(Vec2 a, Vec2 b)
        {
            return (float)Math.Sqrt(DistanceSq(a, b));
        }

        public static Vec2 Lerp(Vec2 a, Vec2 b, float t)
        {
            return new Vec2(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);
        }

        public bool Equals(Vec2 other)
        {
            return X.Equals(other.X) && Z.Equals(other.Z);
        }

        public override bool Equals(object obj)
        {
            return obj is Vec2 && Equals((Vec2)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (X.GetHashCode() * 397) ^ Z.GetHashCode();
            }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F2}, {1:F2})", X, Z);
        }
    }
}
