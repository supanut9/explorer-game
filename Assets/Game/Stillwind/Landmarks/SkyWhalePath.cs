using UnityEngine;

namespace Stillwind
{
    /// <summary>The shortest way from one place and heading to another in two turns of a fixed radius with a straight line between them
    /// (a Dubins path), and a soft change of height on top. Measured in metres along the ground.</summary>
    public sealed class SkyWhalePath
    {
        // straight out, turn, straight, turn, straight in. bend: 1 to the right, -1 to the left, 0 straight ahead.
        readonly float[] piece = new float[5], bend = new float[5];
        Vector3 from;
        float yaw, radius, high, highTo, rise, riseTo;

        public float Length { get; private set; }
        /// <summary>Extra height in the middle, for hills in the way.</summary>
        public float Hump;
        /// <summary>The path ends at rest instead of at speed.</summary>
        public bool Stops;

        /// <summary>way 0..3 picks which way the two turns go. rise and riseTo are metres up per metre forward at both ends. False when that way does not exist.</summary>
        public bool Set(Vector3 start, float startYaw, float outward, Vector3 goal, float goalYaw, float inward, float turnRadius, int way, float rise, float riseTo)
        {
            from = start; yaw = startYaw * Mathf.Deg2Rad; radius = turnRadius;
            high = start.y; highTo = goal.y; this.rise = rise; this.riseTo = riseTo;
            Hump = 0f;
            Vector3 p = start + LandmarkMath.FromYaw(startYaw) * outward, q = goal - LandmarkMath.FromYaw(goalYaw) * inward;
            // In these axes z is the first and x the second coordinate, so headings are plain angles and grow to the right.
            float dx = (q.z - p.z) / radius, dy = (q.x - p.x) / radius, d = Mathf.Sqrt(dx * dx + dy * dy), line = Mathf.Atan2(dy, dx);
            float a = yaw - line, b = goalYaw * Mathf.Deg2Rad - line, sa = Mathf.Sin(a), sb = Mathf.Sin(b), ca = Mathf.Cos(a), cb = Mathf.Cos(b), cab = Mathf.Cos(a - b), pp, k, t, r;
            switch (way)
            {
                case 0: // right, right
                    pp = 2f + d * d - 2f * cab + 2f * d * (sa - sb);
                    if (pp < 0f) return false;
                    k = Mathf.Atan2(cb - ca, d + sa - sb); t = -a + k; r = b - k; pp = Mathf.Sqrt(pp);
                    break;
                case 1: // left, left
                    pp = 2f + d * d - 2f * cab + 2f * d * (sb - sa);
                    if (pp < 0f) return false;
                    k = Mathf.Atan2(ca - cb, d - sa + sb); t = a - k; r = -b + k; pp = Mathf.Sqrt(pp);
                    break;
                case 2: // right, left
                    pp = -2f + d * d + 2f * cab + 2f * d * (sa + sb);
                    if (pp < 0f) return false;
                    pp = Mathf.Sqrt(pp);
                    k = Mathf.Atan2(-ca - cb, d + sa + sb) - Mathf.Atan2(-2f, pp); t = -a + k; r = -b + k;
                    break;
                default: // left, right
                    pp = -2f + d * d + 2f * cab - 2f * d * (sa + sb);
                    if (pp < 0f) return false;
                    pp = Mathf.Sqrt(pp);
                    k = Mathf.Atan2(ca + cb, d - sa - sb) - Mathf.Atan2(2f, pp); t = a - k; r = b - k;
                    break;
            }
            piece[0] = outward; piece[1] = Around(t) * radius; piece[2] = pp * radius; piece[3] = Around(r) * radius; piece[4] = inward;
            bend[1] = way == 0 || way == 2 ? 1f : -1f;
            bend[3] = way == 0 || way == 3 ? 1f : -1f;
            Length = piece[0] + piece[1] + piece[2] + piece[3] + piece[4];
            return true;
        }

        static float Around(float angle)
        {
            angle = Mathf.Repeat(angle, 2f * Mathf.PI);
            return angle > 2f * Mathf.PI - 0.002f ? 0f : angle; // a full circle that is only a rounding error
        }

        /// <summary>Place after s metres, and the way it goes there: one metre along the ground, y is the climb. turning: -1, 0 or 1.</summary>
        public Vector3 At(float s, out Vector3 way, out float turning)
        {
            s = Mathf.Clamp(s, 0f, Length);
            float z = from.z, x = from.x, h = yaw, left = s;
            turning = 0f;
            for (int i = 0; i < piece.Length; i++)
            {
                float go = i == piece.Length - 1 ? left : Mathf.Min(left, piece[i]);
                turning = bend[i];
                if (bend[i] == 0f) { z += Mathf.Cos(h) * go; x += Mathf.Sin(h) * go; }
                else
                {
                    float to = h + bend[i] * go / radius, r = radius * bend[i];
                    z += r * (Mathf.Sin(to) - Mathf.Sin(h));
                    x -= r * (Mathf.Cos(to) - Mathf.Cos(h));
                    h = to;
                }
                left -= go;
                if (left <= 0f) break;
            }
            float t = s / Length, t2 = t * t, t3 = t2 * t, u = 1f - t;
            float y = high * (2f * t3 - 3f * t2 + 1f) + rise * Length * (t3 - 2f * t2 + t) + highTo * (3f * t2 - 2f * t3) + riseTo * Length * (t3 - t2) + Hump * 16f * t2 * u * u;
            float climb = ((high - highTo) * (6f * t2 - 6f * t) + Hump * 32f * t * u * (1f - 2f * t)) / Length + rise * (3f * t2 - 4f * t + 1f) + riseTo * (3f * t2 - 2f * t);
            way = new Vector3(Mathf.Sin(h), climb, Mathf.Cos(h));
            return new Vector3(x, y, z);
        }

        /// <summary>Lifts the middle until the whole body has room below it everywhere. False when even that does not help or the climb gets too steep.</summary>
        public bool Clear(float room, float lean)
        {
            for (int i = 0; i < 6; i++)
            {
                Hump = i == 0 ? 0f : 12f + 18f * i;
                if (Free(room, lean)) return true;
            }
            return false;
        }

        bool Free(float room, float lean)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(Length / 11f), 6, 120);
            for (int i = 1; i <= n; i++)
            {
                // the heavy body follows its course late: first the heading, then the nose, the bank last
                float s = Length * i / n;
                Vector3 p = At(s, out Vector3 way, out _);
                if (Mathf.Abs(way.y) > 0.72f) return false;
                At(s - 10f, out Vector3 faced, out _);
                At(s - 15f, out Vector3 nosed, out _);
                At(s - 24f, out _, out float turning);
                float facing = LandmarkMath.Yaw(faced);
                if (SkyWhaleRoute.Clearance(p, Quaternion.Euler(-Mathf.Atan(nosed.y) * Mathf.Rad2Deg * 0.9f, facing, -turning * lean), 7f, room) < room) return false;
                // where it stops or starts from rest it hangs level
                if ((Stops ? Length * (1f - i / (float)n) : Length * i / n) < 48f && SkyWhaleRoute.Clearance(p, Quaternion.Euler(0f, facing, 0f), 4f, room) < room) return false;
            }
            return true;
        }
    }
}
