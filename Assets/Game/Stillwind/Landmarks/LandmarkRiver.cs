using UnityEngine;

namespace Stillwind
{
    /// <summary>The river as a line to travel along, in metres from the dam, and how far the first water has come.</summary>
    internal sealed class LandmarkRiver
    {
        const float Steep = 0.3f;
        readonly Vector3[] at;
        readonly float[] s;

        public readonly float Length, Lip, Foot;

        public static LandmarkRiver Find()
        {
            var r = Island.Ready ? Island.Data.river : null;
            return r != null && r.Length > 2 ? new LandmarkRiver(r) : null;
        }

        LandmarkRiver(IslandData.RiverPoint[] r)
        {
            at = new Vector3[r.Length];
            s = new float[r.Length];
            for (int i = 0; i < r.Length; i++)
            {
                at[i] = new Vector3(r[i].x, r[i].y, r[i].z);
                if (i > 0) s[i] = s[i - 1] + LandmarkMath.FlatDistance(at[i], at[i - 1]);
            }
            Length = s[r.Length - 1];
            Vector3 fall = Island.HasPlace("waterfall") ? Island.Place("waterfall") : at[r.Length / 6];
            int lip = -1, foot = -1;
            for (int i = 0; i < r.Length - 1; i++)
            {
                if (LandmarkMath.FlatDistance(at[i], fall) > 22f || (at[i].y - at[i + 1].y) / Mathf.Max(s[i + 1] - s[i], 0.01f) < Steep) continue;
                if (lip < 0) lip = i;
                foot = i + 1;
            }
            Lip = lip < 0 ? Near(fall) : s[lip];
            Foot = foot < 0 ? Lip + 3f : s[foot];
        }

        /// <summary>The full river's surface, so many metres from the dam.</summary>
        public Vector3 At(float metres)
        {
            metres = Mathf.Clamp(metres, 0f, Length);
            int i = 0;
            while (i < s.Length - 2 && s[i + 1] < metres) i++;
            return Vector3.Lerp(at[i], at[i + 1], Mathf.InverseLerp(s[i], s[i + 1], metres));
        }

        /// <summary>Which way the water runs there, level.</summary>
        public Vector3 Along(float metres) => LandmarkMath.Flat(At(metres + 1.5f) - At(metres - 1.5f)).normalized;

        /// <summary>Metres from the dam of the closest point on the river.</summary>
        public float Near(Vector3 p)
        {
            float best = float.MaxValue, found = 0f;
            for (int i = 0; i < at.Length - 1; i++)
            {
                Vector3 a = LandmarkMath.Flat(at[i]), d = LandmarkMath.Flat(at[i + 1]) - a;
                float t = Mathf.Clamp01(Vector3.Dot(LandmarkMath.Flat(p) - a, d) / Mathf.Max(d.sqrMagnitude, 1e-5f)), far = LandmarkMath.FlatDistance(a + d * t, p);
                if (far >= best) continue;
                best = far;
                found = Mathf.Lerp(s[i], s[i + 1], t);
            }
            return found;
        }

        /// <summary>Where the first water is, some seconds after the river began to fill. The same sums as the water you see.</summary>
        public float Front(float seconds) => Mathf.Min(RiverCourse.FrontAt(seconds, Lip, Lip, Length), Length);
    }
}
