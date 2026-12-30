using UnityEngine;

namespace Stillwind
{
    /// <summary>The open sea as a big swimmer sees it: how deep it is, how far a way is free and which way to bend when it is not.</summary>
    public static class SeaRoom
    {
        /// <summary>From here on, measured from the middle of the map, everybody is on the way home.</summary>
        public const float Edge = 378f, End = 446f;
        const float Wide = 0.75f;
        static readonly RaycastHit[] s_Hits = new RaycastHit[24];
        static readonly float[] s_Bends = { 0.35f, 0.7f, 1.1f, 1.6f, 2.1f, 3.1f };

        /// <summary>Metres of water between two waves, below 0 on land. Only for the sea.</summary>
        public static float Depth(float x, float z) => -Island.Height(x, z);

        public static Vector3 Way(float yaw) => new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
        public static float Yaw(Vector3 way) => Mathf.Atan2(way.x, way.z);

        /// <summary>0 over the island's own sea, 1 where it ends.</summary>
        public static float Outside(Vector3 p) => LifeMath.Soft(Edge, End, Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)));

        /// <summary>Deep water here and nearly all around.</summary>
        public static bool Open(Vector3 at, float around, float need)
        {
            if (Depth(at.x, at.z) < need) return false;
            int deep = 0;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = at + Way(i * Mathf.PI * 0.25f) * around;
                if (Depth(p.x, p.z) > need * 0.85f) deep++;
            }
            return deep >= 6;
        }

        /// <summary>Metres one can swim this way before it gets shallower than need, or before something solid that reaches from
        /// under the surface up to "top" above it. Whoever already is in shallower water may go wherever it soon gets better.</summary>
        public static float Free(Vector3 at, float yaw, float reach, float need, float top, Transform but = null)
        {
            Vector3 way = Way(yaw);
            float here = Depth(at.x, at.z) - 0.05f;
            float free = reach, aside = 0.8f;
            for (float m = 1f; m < reach + 1f; m += 1.1f, aside = -aside) // left and right in turn, so that a narrow rock does not slip through
                if (Depth(at.x + way.x * m + way.z * aside, at.z + way.z * m - way.x * aside) < Mathf.Min(need, here + m * 0.12f)) { free = Mathf.Max(m - 1.5f, 0f); break; }
            if (free < 0.5f) return free;
            Vector3 low = new Vector3(at.x, -0.6f, at.z), high = new Vector3(at.x, top, at.z);
            int n = Physics.CapsuleCastNonAlloc(low, high, Wide, way, s_Hits, free, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Transform self = Player.Exists ? Player.Current.Root : null;
            for (int i = 0; i < n; i++)
            {
                float d = s_Hits[i].distance;
                if (d <= 0f || d >= free || s_Hits[i].collider is TerrainCollider) continue;
                Transform t = s_Hits[i].collider.transform;
                if (self != null && t.IsChildOf(self) || but != null && t.IsChildOf(but)) continue;
                free = d;
            }
            return free;
        }

        /// <summary>The way to deeper water.</summary>
        public static Vector3 Down(Vector3 at) =>
            new Vector3(Depth(at.x + 1f, at.z) - Depth(at.x - 1f, at.z), 0f, Depth(at.x, at.z + 1f) - Depth(at.x, at.z - 1f)).normalized;

        /// <summary>The smallest turn away from the wished way that leads through open water. side: the way round that was taken before, 0 for none.</summary>
        public static float Bend(Vector3 at, float yaw, float reach, float need, float top, ref float side, Transform but = null)
        {
            float free = Free(at, yaw, reach, need, top, but);
            if (free >= reach * 0.95f) { side = 0f; return 0f; }
            float best = free, bend = 0f;
            for (int i = 0; i < s_Bends.Length; i++)
                for (int k = 0; k < 2; k++)
                {
                    float s = (side < 0f) == (k == 0) ? -1f : 1f, f = Free(at, yaw + s * s_Bends[i], reach, need, top, but);
                    if (f <= best + 0.5f) continue;
                    best = f; bend = s * s_Bends[i];
                    if (f < reach * 0.95f) continue;
                    // With no way chosen yet the freer side wins.
                    if (side == 0f && k == 0)
                    {
                        float other = Free(at, yaw - s * s_Bends[i], reach, need, top, but);
                        if (other >= reach * 0.95f && Free(at, yaw - s * s_Bends[i], reach * 1.8f, need, top, but) > Free(at, yaw + bend, reach * 1.8f, need, top, but) + 1f) bend = -bend;
                    }
                    side = Mathf.Sign(bend);
                    return bend;
                }
            if (bend != 0f) side = Mathf.Sign(bend);
            return bend;
        }
    }
}
