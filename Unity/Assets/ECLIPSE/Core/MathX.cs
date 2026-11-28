// ECLIPSE Core: engine-independent simulation code.
// This folder must never reference UnityEngine. The dedicated server and the
// unit tests compile these exact files, so offline and online play share one ruleset.
//
// Axes (same as Unity): +x east, +y up, +z north. Left-handed.
// Heading h (radians) faces (sin h, 0, cos h); increasing h turns RIGHT (clockwise from above).
// Pitch p > 0 = nose up. Roll r > 0 = right wing down (right bank).
// Unity rotation for (h, p, r): Quaternion.Euler(-p°, h°, -r°).
using System;

namespace Eclipse.Core
{
    [Serializable]
    public struct Vec3 : IEquatable<Vec3>
    {
        public float x, y, z;

        public Vec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

        public static readonly Vec3 Zero = new Vec3(0, 0, 0);
        public static readonly Vec3 Up = new Vec3(0, 1, 0);
        public static readonly Vec3 Forward = new Vec3(0, 0, 1);

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vec3 operator -(Vec3 a) => new Vec3(-a.x, -a.y, -a.z);
        public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.x * s, a.y * s, a.z * s);
        public static Vec3 operator *(float s, Vec3 a) => new Vec3(a.x * s, a.y * s, a.z * s);
        public static Vec3 operator /(Vec3 a, float s) => new Vec3(a.x / s, a.y / s, a.z / s);

        public float Length => MathF.Sqrt(x * x + y * y + z * z);
        public float LengthSq => x * x + y * y + z * z;
        public float Length2D => MathF.Sqrt(x * x + z * z);

        public Vec3 Normalized
        {
            get
            {
                float l = Length;
                return l > 1e-6f ? this / l : Forward;
            }
        }

        public Vec3 Flat => new Vec3(x, 0, z);

        public static float Dot(Vec3 a, Vec3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vec3 Cross(Vec3 a, Vec3 b) =>
            new Vec3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vec3 a, Vec3 b) => (a - b).Length;
        public static float Distance2D(Vec3 a, Vec3 b) => (a - b).Length2D;
        public static Vec3 Lerp(Vec3 a, Vec3 b, float t) => a + (b - a) * t;

        public bool Equals(Vec3 o) => x == o.x && y == o.y && z == o.z;
        public override bool Equals(object obj) => obj is Vec3 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(x, y, z);
        public override string ToString() => $"({x:0.0}, {y:0.0}, {z:0.0})";
    }

    public static class MathX
    {
        public const float Pi = MathF.PI;
        public const float TwoPi = MathF.PI * 2f;
        public const float Deg2Rad = MathF.PI / 180f;
        public const float Rad2Deg = 180f / MathF.PI;
        public const float Gravity = 9.81f;

        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static int ClampIndex(int i, int count) => i < 0 ? 0 : (i >= count ? count - 1 : i);

        /// <summary>Wrap an angle to [-PI, PI).</summary>
        public static float WrapAngle(float a)
        {
            a = (a + Pi) % TwoPi;
            if (a < 0) a += TwoPi;
            return a - Pi;
        }

        public static float LerpAngle(float a, float b, float t) => a + WrapAngle(b - a) * t;

        /// <summary>Move cur toward target by at most maxStep.</summary>
        public static float Approach(float cur, float target, float maxStep)
        {
            if (cur < target) return MathF.Min(cur + maxStep, target);
            return MathF.Max(cur - maxStep, target);
        }

        public static float HeadingOf(Vec3 dir) => MathF.Atan2(dir.x, dir.z);

        public static Vec3 Forward(float heading, float pitch = 0f)
        {
            float cp = MathF.Cos(pitch);
            return new Vec3(MathF.Sin(heading) * cp, MathF.Sin(pitch), MathF.Cos(heading) * cp);
        }

        /// <summary>Right vector on the horizontal plane for a heading.</summary>
        public static Vec3 Right(float heading) => new Vec3(MathF.Cos(heading), 0, -MathF.Sin(heading));

        /// <summary>Compass bearing in degrees [0, 360).</summary>
        public static float CompassDeg(float heading)
        {
            float d = heading * Rad2Deg % 360f;
            return d < 0 ? d + 360f : d;
        }

        /// <summary>Convert a world point into a unit's local horizontal frame (x right, z forward).</summary>
        public static Vec3 ToLocal(Vec3 point, Vec3 origin, float heading)
        {
            Vec3 d = point - origin;
            float s = MathF.Sin(heading), c = MathF.Cos(heading);
            return new Vec3(d.x * c - d.z * s, d.y, d.x * s + d.z * c);
        }

        /// <summary>
        /// Time for a projectile with constant speed to intercept a target moving at constant
        /// velocity. Returns false when no positive solution exists.
        /// </summary>
        public static bool InterceptTime(Vec3 shooter, Vec3 target, Vec3 targetVel, float speed, out float t)
        {
            Vec3 d = target - shooter;
            float a = Vec3.Dot(targetVel, targetVel) - speed * speed;
            float b = 2f * Vec3.Dot(d, targetVel);
            float c = Vec3.Dot(d, d);
            t = 0;
            if (MathF.Abs(a) < 1e-4f)
            {
                if (MathF.Abs(b) < 1e-6f) return false;
                t = -c / b;
                return t > 0;
            }
            float disc = b * b - 4f * a * c;
            if (disc < 0) return false;
            float sq = MathF.Sqrt(disc);
            float t1 = (-b - sq) / (2f * a), t2 = (-b + sq) / (2f * a);
            t = MathF.Min(t1, t2);
            if (t < 0) t = MathF.Max(t1, t2);
            return t > 0;
        }

        /// <summary>
        /// Low-arc launch elevation (radians) for a ballistic shell to cover horizontal distance x
        /// and height difference y. Returns false when out of range.
        /// </summary>
        public static bool BallisticElevation(float speed, float x, float y, out float elevation)
        {
            float v2 = speed * speed;
            float g = Gravity;
            float disc = v2 * v2 - g * (g * x * x + 2f * y * v2);
            elevation = 0;
            if (disc < 0 || x < 1e-3f) return false;
            elevation = MathF.Atan((v2 - MathF.Sqrt(disc)) / (g * x));
            return true;
        }
    }

    /// <summary>Deterministic PRNG (mulberry32) so every peer rolls the same numbers from a seed.</summary>
    public sealed class Rng
    {
        private uint _s;
        public Rng(uint seed) { _s = seed; }

        public float Next()
        {
            unchecked
            {
                _s += 0x6D2B79F5u;
                uint t = _s;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return ((t ^ (t >> 14)) >> 8) / 16777216f;
            }
        }

        public float Range(float lo, float hi) => lo + (hi - lo) * Next();
        public bool Chance(float p) => Next() < p;
    }
}
