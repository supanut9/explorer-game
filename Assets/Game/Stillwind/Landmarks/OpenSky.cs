using UnityEngine;

namespace Stillwind
{
    /// <summary>Finds the nearest place on foot with nothing but sky above it. The whale's breath lifts nobody through a roof, a crag or the crown of a tree.</summary>
    public static class OpenSky
    {
        const float Wide = 3.4f, High = 27f, Ring = 2.5f; // it carries people round and round, three metres from the middle
        const int Rings = 11, Solid = 1;

        /// <summary>False when there is none within some thirty steps. spot is p then.</summary>
        public static bool Find(Vector3 p, out Vector3 spot)
        {
            spot = p;
            if (Above(p)) return true;
            for (int ring = 1; ring <= Rings; ring++)
            {
                int many = 6 + 4 * ring;
                float best = float.MaxValue;
                for (int k = 0; k < many; k++)
                {
                    Vector3 q = p + LandmarkMath.FromYaw(360f * k / many) * (Ring * ring);
                    if (!Reach(p, ref q) || !Above(q)) continue;
                    // of those equally far, the one that needs the least climbing
                    float up = Mathf.Abs(q.y - p.y);
                    if (up >= best) continue;
                    best = up;
                    spot = q;
                }
                if (best < float.MaxValue) return true;
            }
            return false;
        }

        /// <summary>Nothing hangs over this place, as high as the breath carries.</summary>
        public static bool Above(Vector3 p)
        {
            for (int k = 0; k < 8; k++)
            {
                Vector3 q = p + LandmarkMath.FromYaw(45f * k) * Wide;
                if (Island.Ready && Island.Height(q.x, q.z) > p.y + 2.6f) return false; // the foot of a wall
            }
            if (Physics.CheckCapsule(p + Vector3.up * (0.9f + Wide), p + Vector3.up * High, Wide, Solid, QueryTriggerInteraction.Ignore)) return false;
            var trees = Scatter.Trees;
            for (int i = 0; trees != null && i < trees.Count; i++)
            {
                Vector4 t = trees[i];
                float dx = t.x - p.x, dz = t.z - p.z, room = 1.4f + 0.24f * t.w;
                if (dx * dx + dz * dz < room * room && t.y + t.w > p.y + 2f && t.y < p.y + High) return false;
            }
            return true;
        }

        /// <summary>Puts q on the ground there. False when one cannot simply walk over.</summary>
        static bool Reach(Vector3 from, ref Vector3 q)
        {
            float far = LandmarkMath.FlatDistance(from, q), y = from.y;
            int steps = Mathf.CeilToInt(far / 1.25f);
            Vector3 at = from;
            for (int i = 1; i <= steps; i++)
            {
                at = Vector3.Lerp(from, q, i / (float)steps);
                at.y = y + 1.4f;
                if (!Physics.Raycast(at, Vector3.down, out var hit, 2.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.7f) return false;
                at.y = y = hit.point.y;
                if (WaterSurface.Depth(at) > 0.3f) return false;
            }
            q = at;
            return !Physics.Linecast(from + Vector3.up * 1.1f, q + Vector3.up * 1.1f, Solid, QueryTriggerInteraction.Ignore);
        }
    }
}
