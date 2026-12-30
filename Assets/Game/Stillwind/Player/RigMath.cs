using UnityEngine;

namespace Stillwind
{
    /// <summary>Small motion maths for bodies, cloth and cameras. Everything here gives the same result at any frame rate.</summary>
    static class RigMath
    {
        /// <summary>How far a line of sight to p passes by an upright person with these feet, in metres. Large when they stand behind p.</summary>
        internal static float Beside(Vector3 eye, Vector3 p, Vector3 feet, float tall)
        {
            Vector3 way = p - eye;
            float x = way.x * way.x + way.z * way.z, t = x > 1e-4f ? ((feet.x - eye.x) * way.x + (feet.z - eye.z) * way.z) / x : 1f;
            if (t < 0f || t > 0.97f) return 10f;
            Vector3 q = eye + way * t;
            float over = Mathf.Max(Mathf.Max(q.y - feet.y - tall, feet.y - q.y), 0f), dx = q.x - feet.x, dz = q.z - feet.z;
            return Mathf.Sqrt(dx * dx + dz * dz + over * over);
        }

        public const float Tau = 6.2831853f;
        const float HalfRad = 0.0087266463f; // degrees to half radians
        const float Ln2 = 0.6931472f;

        // ---- rotations in degrees. Unity is left-handed: +X tips forward, +Y turns right, +Z leans left.
        public static Quaternion X(float a) { a *= HalfRad; return new Quaternion(Mathf.Sin(a), 0f, 0f, Mathf.Cos(a)); }
        public static Quaternion Y(float a) { a *= HalfRad; return new Quaternion(0f, Mathf.Sin(a), 0f, Mathf.Cos(a)); }
        public static Quaternion Z(float a) { a *= HalfRad; return new Quaternion(0f, 0f, Mathf.Sin(a), Mathf.Cos(a)); }

        /// <summary>Turn, then pitch, then lean: the same as Quaternion.Euler(pitch, yaw, roll).</summary>
        public static Quaternion Ypr(float yaw, float pitch, float roll)
        {
            float sx = Mathf.Sin(pitch * HalfRad), cx = Mathf.Cos(pitch * HalfRad);
            float sy = Mathf.Sin(yaw * HalfRad), cy = Mathf.Cos(yaw * HalfRad);
            float sz = Mathf.Sin(roll * HalfRad), cz = Mathf.Cos(roll * HalfRad);
            return new Quaternion(cy * sx * cz + sy * cx * sz, sy * cx * cz - cy * sx * sz, cy * cx * sz - sy * sx * cz, cy * cx * cz + sy * sx * sz);
        }

        /// <summary>Rotation about a unit axis.</summary>
        public static Quaternion About(Vector3 axis, float a)
        {
            a *= HalfRad;
            float s = Mathf.Sin(a);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(a));
        }

        public static Quaternion Inv(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        /// <summary>Axis times angle in radians, the shorter way round.</summary>
        public static Vector3 ToVector(Quaternion q)
        {
            if (q.w < 0f) { q.x = -q.x; q.y = -q.y; q.z = -q.z; q.w = -q.w; }
            float s = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z);
            if (s < 1e-5f) return new Vector3(2f * q.x, 2f * q.y, 2f * q.z);
            float k = 2f * Mathf.Atan2(s, q.w) / s;
            return new Vector3(q.x * k, q.y * k, q.z * k);
        }

        public static Quaternion FromVector(Vector3 v)
        {
            float a = v.magnitude;
            if (a < 1e-5f) return new Quaternion(v.x * 0.5f, v.y * 0.5f, v.z * 0.5f, 1f);
            float s = Mathf.Sin(a * 0.5f) / a;
            return new Quaternion(v.x * s, v.y * s, v.z * s, Mathf.Cos(a * 0.5f));
        }

        // ---- easing
        /// <summary>How far to move toward a goal this frame so that half the way takes halfLife seconds.</summary>
        public static float Ease(float dt, float halfLife) => 1f - Mathf.Exp(-Ln2 * dt / Mathf.Max(halfLife, 1e-4f));
        public static float To(float x, float goal, float halfLife, float dt) => x + (goal - x) * Ease(dt, halfLife);
        public static Vector3 To(Vector3 x, Vector3 goal, float halfLife, float dt) => x + (goal - x) * Ease(dt, halfLife);
        public static float ToAngle(float x, float goal, float halfLife, float dt) => x + Mathf.DeltaAngle(x, goal) * Ease(dt, halfLife);

        /// <summary>0 at a, 1 at b, smooth at both ends. b may be smaller than a.</summary>
        public static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        public static float Smooth01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>How much of a body there is to draw for a lens so near: 0 inside of it, 1 at a polite distance. A photographer may go right up to a face.</summary>
        public static float Polite(float metres) => Game.Mode == GameMode.Photo ? Smooth(0.18f, 0.42f, metres) : Smooth(0.42f, 1.05f, metres);

        /// <summary>The smaller of two numbers with a rounded corner of size k, so limits never pop.</summary>
        public static float SoftMin(float a, float b, float k)
        {
            float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k;
            return Mathf.Min(a, b) - h * h * k * 0.25f;
        }

        // ---- springs
        /// <summary>Critically damped: quick, never overshoots.</summary>
        public static void Follow(ref float x, ref float v, float goal, float halfLife, float dt)
        {
            float y = 2f * Ln2 / Mathf.Max(halfLife, 1e-4f), j0 = x - goal, j1 = v + j0 * y, e = Mathf.Exp(-y * dt);
            x = e * (j0 + j1 * dt) + goal;
            v = e * (v - j1 * y * dt);
        }

        public static void Follow(ref Vector3 x, ref Vector3 v, Vector3 goal, float halfLife, float dt)
        {
            float y = 2f * Ln2 / Mathf.Max(halfLife, 1e-4f), e = Mathf.Exp(-y * dt);
            Vector3 j0 = x - goal, j1 = v + j0 * y;
            x = (j0 + j1 * dt) * e + goal;
            v = (v - j1 * (y * dt)) * e;
        }

        /// <summary>Critically damped fall back to zero.</summary>
        public static void Fade(ref Vector3 x, ref Vector3 v, float halfLife, float dt)
        {
            float y = 2f * Ln2 / Mathf.Max(halfLife, 1e-4f), e = Mathf.Exp(-y * dt);
            Vector3 j1 = v + x * y;
            x = (x + j1 * dt) * e;
            v = (v - j1 * (y * dt)) * e;
        }

        /// <summary>Lively spring: speed omega in radians a second, damping below 1 overshoots.</summary>
        public static void Spring(ref float x, ref float v, float goal, float omega, float damping, float dt)
        {
            float z = Mathf.Min(damping, 0.999f), wd = omega * Mathf.Sqrt(1f - z * z), zw = z * omega;
            float e = Mathf.Exp(-zw * dt), c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt) / wd, j = x - goal;
            x = goal + e * (j * c + (v + zw * j) * s);
            v = e * (v * c - (zw * v + omega * omega * j) * s);
        }

        public static void Spring(ref Vector3 x, ref Vector3 v, Vector3 goal, float omega, float damping, float dt)
        {
            float z = Mathf.Min(damping, 0.999f), wd = omega * Mathf.Sqrt(1f - z * z), zw = z * omega;
            float e = Mathf.Exp(-zw * dt), c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt) / wd;
            Vector3 j = x - goal;
            x = goal + (j * c + (v + j * zw) * s) * e;
            v = (v * c - (v * zw + j * (omega * omega)) * s) * e;
        }

        /// <summary>Slow, never repeating drift between about -1 and 1.</summary>
        public static float Drift(float t, float seed) => 0.55f * Mathf.Sin(t + seed) + 0.30f * Mathf.Sin(t * 1.73f + seed * 2.3f) + 0.15f * Mathf.Sin(t * 3.11f + seed * 5.1f);

        // ---- vectors
        public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        public static float Yaw(Vector3 dir) => Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        public static Vector3 Heading(float yaw) { yaw *= Mathf.Deg2Rad; return new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)); }
        public static Vector3 Mirror(Vector3 v, float side) => new Vector3(v.x * side, v.y, v.z);
        /// <summary>v without its part along the unit vector n, as a unit vector; spare when nothing is left.</summary>
        public static Vector3 Square(Vector3 v, Vector3 n, Vector3 spare)
        {
            v -= n * Vector3.Dot(v, n);
            float m = v.sqrMagnitude;
            return m > 1e-8f ? v * (1f / Mathf.Sqrt(m)) : spare;
        }
    }
}
