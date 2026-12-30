using UnityEngine;

namespace Stillwind
{
    /// <summary>The round the whale swims above the island, and how much room its body has anywhere. Pure numbers, so tests can fly it too.</summary>
    public static class SkyWhaleRoute
    {
        // Clockwise seen from above: down over the lake, past the lighthouse, over the sea south of the village, up the west coast, behind the mountain.
        // No bend is tighter than eleven degrees a second.
        static readonly Vector3[] s_Through =
        {
            new Vector3(166f, 118f, 92f), new Vector3(196f, 107f, -62f), new Vector3(150f, 92f, -226f), new Vector3(-30f, 78f, -296f), new Vector3(-226f, 86f, -196f),
            new Vector3(-264f, 104f, 40f), new Vector3(-196f, 122f, 232f), new Vector3(24f, 142f, 366f), new Vector3(214f, 132f, 262f),
        };
        static readonly Vector3[] s_Knots = Knots();
        public static int Count => s_Through.Length;

        // A smooth curve that passes through all points: solve for the control points of a closed cubic B-spline.
        static Vector3[] Knots()
        {
            int n = s_Through.Length;
            var c = (Vector3[])s_Through.Clone();
            for (int pass = 0; pass < 60; pass++)
                for (int i = 0; i < n; i++) c[i] = (6f * s_Through[i] - c[(i + n - 1) % n] - c[(i + 1) % n]) * 0.25f;
            return c;
        }

        static void Around(float u, out Vector3 a, out Vector3 b, out Vector3 c, out Vector3 d, out float t)
        {
            int n = s_Knots.Length;
            u = Mathf.Repeat(u, n);
            int i = Mathf.Min((int)u, n - 1);
            t = u - i;
            a = s_Knots[(i + n - 1) % n]; b = s_Knots[i]; c = s_Knots[(i + 1) % n]; d = s_Knots[(i + 2) % n];
        }

        /// <summary>Place on the round. u runs from 0 to Count and starts over.</summary>
        public static Vector3 At(float u)
        {
            Around(u, out var a, out var b, out var c, out var d, out float t);
            float s = 1f - t, t2 = t * t, t3 = t2 * t;
            return (a * (s * s * s) + b * (3f * t3 - 6f * t2 + 4f) + c * (-3f * t3 + 3f * t2 + 3f * t + 1f) + d * t3) / 6f;
        }

        /// <summary>Metres per unit of u, as a direction.</summary>
        public static Vector3 Slope(float u)
        {
            Around(u, out var a, out var b, out var c, out var d, out float t);
            float s = 1f - t, t2 = t * t;
            return (a * (-3f * s * s) + b * (9f * t2 - 12f * t) + c * (-9f * t2 + 6f * t + 3f) + d * (3f * t2)) / 6f;
        }

        public static float Nearest(Vector3 p)
        {
            float best = float.MaxValue, at = 0f;
            for (float u = 0f; u < Count; u += 0.08f)
            {
                float d = (At(u) - p).sqrMagnitude;
                if (d < best) { best = d; at = u; }
            }
            return at;
        }

        // ---------------------------------------------------------------- the body in the landscape
        // x to its right, y below the top of the back, z toward the head
        static readonly Vector3[] s_Hull = Hull();

        static Vector3[] Hull()
        {
            float[] z = { 44f, 36f, 26f, 16f, 6f, -4f, -14f, -24f, -34f, -46f }, half = { 5f, 12f, 17f, 17.5f, 17f, 15f, 12f, 8f, 5f, 15f }, deep = { 11.5f, 12.5f, 14.5f, 19.5f, 20f, 18.6f, 16f, 12.8f, 9.6f, 8f };
            float[] fx = { 20.5f, 27f, 33.5f, 41f }, fz = { 9f, 5f, -1f, -15f };
            var hull = new Vector3[z.Length * 3 + fx.Length * 2];
            int n = 0;
            for (int i = 0; i < z.Length; i++)
            {
                hull[n++] = new Vector3(0f, -deep[i], z[i]);
                hull[n++] = new Vector3(half[i] * 0.8f, -Mathf.Lerp(8f, deep[i], 0.62f), z[i]);
                hull[n++] = new Vector3(-half[i] * 0.8f, -Mathf.Lerp(8f, deep[i], 0.62f), z[i]);
            }
            for (int i = 0; i < fx.Length; i++) { hull[n++] = new Vector3(fx[i], -19f, fz[i]); hull[n++] = new Vector3(-fx[i], -19f, fz[i]); }
            return hull;
        }

        // Things that stand taller than any tree: x, z, radius, height above the ground.
        static readonly (string place, float radius, float tall)[] s_Tall = { ("windmill", 16f, 25f), ("lighthouse", 12f, 38f), ("giant_tree", 34f, 50f), ("summit", 7f, 8f) };

        // The three floating rocks one can glide to: x, z, height of the tallest thing on them (dress_island.py puts them there).
        static readonly Vector3[] s_Rocks = { new Vector3(142f, 91f, 150f), new Vector3(176f, 81f, 96f), new Vector3(118f, 99f, 206f) };

        static readonly Vector4[] s_Pillars = new Vector4[s_Rocks.Length + s_Tall.Length]; // x, height of the top, z, radius
        static IslandData s_For;

        // Looking places up by name is far too slow for the many thousand questions one flight plan asks.
        static void Survey()
        {
            s_For = Island.Data;
            int n = 0;
            foreach (var r in s_Rocks) s_Pillars[n++] = new Vector4(r.x, r.y, r.z, 9f);
            foreach (var t in s_Tall)
            {
                Vector3 p = Island.HasPlace(t.place) ? Island.Place(t.place) : new Vector3(0f, -1000f, 0f);
                s_Pillars[n++] = new Vector4(p.x, p.y + t.tall, p.z, t.radius);
            }
        }

        /// <summary>The ground or the sea, with the big landmarks and the floating rocks on it. wary makes those that much wider.</summary>
        public static float Ground(float x, float z, float wary = 0f)
        {
            if (!ReferenceEquals(s_For, Island.Data)) Survey();
            float g = Mathf.Max(Island.Height(x, z), 0f);
            for (int i = 0; i < s_Pillars.Length; i++)
            {
                ref readonly Vector4 p = ref s_Pillars[i];
                if (p.y <= g) continue;
                float dx = x - p.x, dz = z - p.z, r = p.w + wary;
                if (dx * dx + dz * dz < r * r) g = p.y;
            }
            return g;
        }

        /// <summary>Metres between the body and whatever is below it, at the tightest spot. Stops looking once it is less than enough.</summary>
        public static float Clearance(Vector3 at, Quaternion turn, float wary = 0f, float enough = float.MinValue)
        {
            float least = float.MaxValue;
            for (int i = 0; i < s_Hull.Length && least >= enough; i++)
            {
                Vector3 p = at + turn * s_Hull[i];
                least = Mathf.Min(least, p.y - Ground(p.x, p.z, wary));
            }
            return least;
        }

        /// <summary>How high the back must be so that the resting body has this much room below.</summary>
        public static float Lowest(float x, float z, float yaw, float room)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            float y = float.MinValue;
            foreach (var h in s_Hull)
            {
                Vector3 p = turn * h;
                y = Mathf.Max(y, Ground(x + p.x, z + p.z, 3f) + room - h.y);
            }
            return y;
        }
    }
}
