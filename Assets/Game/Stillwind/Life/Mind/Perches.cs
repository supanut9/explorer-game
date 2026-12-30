using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Places where a bird can sit: treetops, and posts, roofs and railings found by feeling the scene from above.
    /// The search is spread over the first seconds of the game.</summary>
    public static class Perches
    {
        public struct Perch { public Vector3 At; public float Above, Checked; public bool Tree; public int Taken; }

        static readonly List<Perch> s_All = new List<Perch>(256);
        struct Field { public Vector3 Centre; public float Half, Step; public int Room; }
        static readonly List<Field> s_Fields = new List<Field>();
        static int s_Field, s_Cell;

        public static int Count => s_All.Count;
        public static Vector3 At(int i) => s_All[i].At;
        public static bool IsTree(int i) => s_All[i].Tree;
        public static bool IsFree(int i) => s_All[i].Taken == 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear() { s_All.Clear(); s_Fields.Clear(); s_Field = s_Cell = 0; }

        /// <summary>Adds a spot by hand, for example the top of a post.</summary>
        public static void Add(Vector3 at, bool tree = false)
        {
            for (int i = 0; i < s_All.Count; i++) if ((s_All[i].At - at).sqrMagnitude < 0.36f) return;
            s_All.Add(new Perch { At = at, Tree = tree, Above = at.y - Habitat.Level(at.x, at.z, Domain.LandAndWater) });
        }

        /// <summary>Lists the treetops around a place. Every bird sits a little inside the crown.</summary>
        public static void AddTrees(Vector3 centre, float reach, int most)
        {
            var trees = Scatter.Trees;
            for (int i = 0, n = 0; i < trees.Count && n < most; i++)
            {
                Vector4 t = trees[i];
                float dx = t.x - centre.x, dz = t.z - centre.z;
                if (dx * dx + dz * dz > reach * reach || t.w < 2.5f) continue;
                int kind = i < Scatter.TreeKinds.Count ? Scatter.TreeKinds[i] : 0;
                Add(new Vector3(t.x, t.y + t.w * (kind == 3 ? 0.985f : kind == 4 ? 0.9f : 0.955f), t.z), true);
                n++;
            }
        }

        /// <summary>Feel out a square of the scene from above later on. Keeps at most so many spots, spread over the square.</summary>
        public static void Survey(Vector3 centre, float half, float step, int most) => s_Fields.Add(new Field { Centre = centre, Half = half, Step = step, Room = most });

        /// <summary>Does a few rays of the survey. Returns false when everything has been felt.</summary>
        public static bool SurveyStep(int rays)
        {
            while (rays > 0 && s_Field < s_Fields.Count)
            {
                var f = s_Fields[s_Field];
                int side = Mathf.CeilToInt(f.Half * 2f / f.Step), total = side * side;
                if (s_Cell >= total || f.Room <= 0) { s_Field++; s_Cell = 0; continue; }
                int cell = (int)((long)s_Cell * 7919 % total);      // here and there, so the spots do not all end up in one corner
                float x = f.Centre.x - f.Half + (cell % side + 0.5f) * f.Step, z = f.Centre.z - f.Half + (cell / side + 0.5f) * f.Step;
                s_Cell++;
                rays--;
                if (!Top(x, z, f.Centre.y, out Vector3 top)) continue;
                // Climb to the highest point close by: from the deck to the post, from the roof to its ridge.
                for (int ring = 0; ring < 2; ring++)
                {
                    Vector3 best = top;
                    float reach = ring == 0 ? 0.55f : 0.22f;
                    for (int i = 0; i < 6; i++, rays--)
                    {
                        float a = i * Mathf.PI / 3f + ring;
                        if (Top(top.x + Mathf.Cos(a) * reach, top.z + Mathf.Sin(a) * reach, f.Centre.y, out Vector3 p) && p.y > best.y + 0.05f) best = p;
                    }
                    top = best;
                }
                int before = s_All.Count;
                Add(top);
                if (s_All.Count == before) continue;
                f.Room--;
                s_Fields[s_Field] = f;
            }
            return s_Field < s_Fields.Count;
        }

        // Something solid, level enough to stand on and clearly above the ground or the water.
        static bool Top(float x, float z, float around, out Vector3 top)
        {
            top = default;
            float ground = Habitat.Level(x, z, Domain.LandAndWater), from = Mathf.Max(ground, around) + 34f;
            if (!Physics.Raycast(new Vector3(x, from, z), Vector3.down, out var hit, from - ground, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            if (hit.normal.y < 0.75f || hit.point.y < ground + 0.32f || !Habitat.Stands(hit.collider)) return false;     // not on a boat or on somebody's hat
            top = hit.point;
            return true;
        }

        // A post or a bench may be gone by now, or a gate has been opened. Asked when somebody wants to go there, never for treetops.
        static bool Still(int i)
        {
            var p = s_All[i];
            if (p.Tree || Senses.Now - p.Checked < 20f && p.Checked > 0f) return true;
            if (!Physics.Raycast(p.At + Vector3.up * 0.3f, Vector3.down, 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            p.Checked = Senses.Now;
            s_All[i] = p;
            return true;
        }

        /// <summary>Picks a free perch. Prefers near ones, away from the player.</summary>
        /// <param name="tree">True for treetops only, false for posts and roofs only, null for any.</param>
        public static int Choose(Vector3 from, float reach, bool? tree, float clear, ref Unity.Mathematics.Random rng)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < s_All.Count; i++)
            {
                var p = s_All[i];
                if (p.Taken > 0 || p.Above < 0.9f || (tree.HasValue && p.Tree != tree.Value)) continue;
                float d = (p.At - from).sqrMagnitude;
                if (d > reach * reach || d < 1f || Senses.Distance(p.At) < clear) continue;
                float score = Mathf.Sqrt(d) + rng.NextFloat(0f, reach * 0.8f);
                if (score < bestScore && Still(i)) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>A bench, crate or wall a cat can jump onto and lie down on. Prefers sunny ones.</summary>
        public static int ChooseLow(Vector3 from, float reach, ref Unity.Mathematics.Random rng)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < s_All.Count; i++)
            {
                var p = s_All[i];
                if (p.Taken > 0 || p.Tree || p.Above > 1.35f) continue;
                float d = (p.At - from).sqrMagnitude;
                if (d > reach * reach || d < 1f) continue;
                float score = Mathf.Sqrt(d) + rng.NextFloat(0f, reach);
                if (score - reach * 0.5f >= bestScore || !Roomy(p.At)) continue;
                if (Habitat.Sunny(p.At)) score -= reach * 0.5f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        // Wide enough to lie on: the same height a hand's breadth to every side, and room above.
        static bool Roomy(Vector3 at)
        {
            if (Physics.Raycast(at + Vector3.up * 0.05f, Vector3.up, 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            int level = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = at + new Vector3(i == 0 ? 0.16f : i == 1 ? -0.16f : 0f, 0.3f, i == 2 ? 0.16f : i == 3 ? -0.16f : 0f);
                if (Physics.Raycast(p, Vector3.down, out var hit, 0.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.point.y - at.y) < 0.09f) level++;
            }
            return level >= 3;
        }

        public static void Take(int i) { if (i < 0) return; var p = s_All[i]; p.Taken++; s_All[i] = p; }
        public static void Leave(ref int i) { if (i < 0) return; var p = s_All[i]; p.Taken--; s_All[i] = p; i = -1; }
    }
}
