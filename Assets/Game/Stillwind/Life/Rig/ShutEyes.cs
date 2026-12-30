using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The animals are modelled with open eyes. This makes the same body with shut ones: eyeball, highlights and lid sink into the head, and the dark rim
    /// closes to a curved line on the fur. Painting the eyeball over left the rim standing round it, and a cat that enjoyed itself stared like an owl.</summary>
    static class ShutEyes
    {
        static readonly Dictionary<Mesh, Mesh> s_Made = new Dictionary<Mesh, Mesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            foreach (Mesh m in s_Made.Values) if (m != null) UnityEngine.Object.Destroy(m);
            s_Made.Clear();
        }

        /// <summary>Null when no rim stands out from the face, so that there is nothing to make a line of: then painting the eye over is enough.</summary>
        public static Mesh Of(Mesh open, Material[] paint, Vector3 above)
        {
            if (open == null || !open.isReadable) return null;
            if (!s_Made.TryGetValue(open, out Mesh shut)) s_Made[open] = shut = Make(open, paint, above);
            return shut;
        }

        static bool Named(string name, string slot) => name.StartsWith(slot, StringComparison.Ordinal);

        sealed class Piece { public readonly List<int> Points = new List<int>(); public readonly HashSet<int> Slots = new HashSet<int>(); public Vector3 Middle; public float Wide; }

        static Mesh Make(Mesh open, Material[] paint, Vector3 above)
        {
            Vector3[] at = open.vertices, up = open.normals;
            int[] root = new int[at.Length];
            for (int i = 0; i < root.Length; i++) root[i] = i;
            int Root(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            var same = new Dictionary<Vector3Int, int>(at.Length); // corners that share a place belong together, whatever their normals say
            for (int i = 0; i < at.Length; i++)
            {
                var key = Vector3Int.RoundToInt(at[i] * 200000f);
                if (same.TryGetValue(key, out int j)) root[Root(i)] = Root(j); else same[key] = i;
            }
            var faces = new int[open.subMeshCount][];
            for (int s = 0; s < faces.Length; s++)
            {
                faces[s] = open.GetTriangles(s);
                for (int k = 0; k < faces[s].Length; k += 3) { root[Root(faces[s][k + 1])] = Root(faces[s][k]); root[Root(faces[s][k + 2])] = Root(faces[s][k]); }
            }
            var pieces = new Dictionary<int, Piece>();
            for (int i = 0; i < at.Length; i++)
            {
                if (!pieces.TryGetValue(Root(i), out Piece p)) pieces[Root(i)] = p = new Piece();
                p.Points.Add(i);
                p.Middle += at[i];
            }
            for (int s = 0; s < faces.Length; s++) for (int k = 0; k < faces[s].Length; k += 3) pieces[Root(faces[s][k])].Slots.Add(s);
            Piece body = null;
            foreach (Piece p in pieces.Values)
            {
                p.Middle /= p.Points.Count;
                foreach (int i in p.Points) p.Wide = Mathf.Max(p.Wide, (at[i] - p.Middle).magnitude);
                if (body == null || p.Points.Count > body.Points.Count) body = p;
            }
            bool Has(Piece p, string slot) { foreach (int s in p.Slots) if (s < paint.Length && paint[s] != null && Named(paint[s].name, slot)) return true; return false; }

            // the eyeballs: they have an iris, or they are the largest dark balls on both sides of the head
            var balls = new List<Piece>();
            foreach (Piece p in pieces.Values) if (p != body && Has(p, "iris")) balls.Add(p);
            if (balls.Count == 0)
                foreach (float side in new[] { -1f, 1f })
                {
                    Piece best = null;
                    foreach (Piece p in pieces.Values)
                        if (p != body && Has(p, "eye_dark") && p.Middle.x * side > p.Wide * 0.3f && p.Points.Count > 20 && (best == null || p.Points.Count > best.Points.Count)) best = p;
                    if (best != null) balls.Add(best);
                }
            if (balls.Count != 2) return null;

            Vector3[] to = (Vector3[])at.Clone(), face = (Vector3[])up.Clone();
            foreach (Piece ball in balls)
            {
                float r = ball.Wide;
                // the face behind the eye, to lay the line on
                var skin = new List<int>();
                int around = -1;
                float closest = float.MaxValue;
                for (int s = 0; s < faces.Length; s++)
                    for (int k = 0; k < faces[s].Length; k += 3)
                    {
                        int a = faces[s][k];
                        if (pieces[Root(a)].Wide < r * 2.6f) continue; // a sheep's face is not the same piece as its wool
                        float near = Mathf.Min((at[a] - ball.Middle).sqrMagnitude, Mathf.Min((at[faces[s][k + 1]] - ball.Middle).sqrMagnitude, (at[faces[s][k + 2]] - ball.Middle).sqrMagnitude));
                        if (near < closest) { closest = near; around = s; }
                        if (near < r * r * 16f) { skin.Add(a); skin.Add(faces[s][k + 1]); skin.Add(faces[s][k + 2]); }
                    }
                // the rim lies right round the ball, has one colour (the lid with its lashes has two) and stands out from the face
                Piece rim = null;
                foreach (Piece p in pieces.Values)
                    if (p != body && p != ball && p.Slots.Count == 1 && !p.Slots.Contains(around) && p.Wide > r * 0.8f && p.Wide < r * 2.2f && (p.Middle - ball.Middle).magnitude < r * 0.9f
                        && (rim == null || p.Points.Count > rim.Points.Count)) rim = p;
                if (rim == null) return null;
                Vector3 look = Vector3.zero;
                foreach (int i in rim.Points) look += up[i];
                look.Normalize();
                Vector3 right = Vector3.Cross(above, look).normalized, high = Vector3.Cross(look, right), c = ball.Middle;
                float rx = 0f, ry = 0f;
                foreach (int i in ball.Points) { rx = Mathf.Max(rx, Mathf.Abs(Vector3.Dot(at[i] - c, right))); ry = Mathf.Max(ry, Mathf.Abs(Vector3.Dot(at[i] - c, high))); }
                float Depth(float x, float y, float other)
                {
                    Vector3 from = c + right * x + high * y + look * (r * 4f);
                    float best = float.MaxValue;
                    for (int k = 0; k < skin.Count; k += 3) if (Meets(from, -look, at[skin[k]], at[skin[k + 1]], at[skin[k + 2]], out float t) && t < best) best = t;
                    return best < r * 7f ? r * 4f - best : other;
                }
                foreach (Piece p in pieces.Values)
                {
                    if (p == body || (p.Middle - c).magnitude > r * 1.3f || p.Wide > r * 2.2f) continue;
                    bool line = p == rim;
                    foreach (int i in p.Points)
                    {
                        Vector3 d = at[i] - c;
                        if (!line) { to[i] = c - look * r * 1.2f; continue; }
                        float x = Vector3.Dot(d, right), y = Vector3.Dot(d, high), z = Vector3.Dot(d, look), u = x / rx, v = y / ry;
                        float lift = z > Depth(x, y, z) ? 0.20f * r : -0.06f * r, k = Mathf.Clamp(u / 1.1f, -1.25f, 1.25f);
                        float arc = -0.22f - 0.48f * (1f - k * k), thick = Mathf.Sign(v) * Mathf.Max(Mathf.Sqrt(u * u + v * v) - 0.78f, 0f) * 0.50f * Mathf.Clamp01(1.5f - Mathf.Abs(k));
                        y = (arc + thick) * ry;
                        to[i] = c + right * x + high * y + look * (Depth(x, y, z) + lift);
                        face[i] = look;
                    }
                }
            }
            Mesh made = UnityEngine.Object.Instantiate(open);
            made.name = open.name + " (eyes shut)";
            made.hideFlags = HideFlags.DontSave;
            made.vertices = to;
            made.normals = face;
            made.UploadMeshData(false);
            return made;
        }

        // a ray against one triangle, from either side
        static bool Meets(Vector3 from, Vector3 way, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e = b - a, f = c - a, p = Vector3.Cross(way, f);
            float det = Vector3.Dot(e, p);
            if (Mathf.Abs(det) < 1e-14f) return false;
            Vector3 s = from - a;
            float u = Vector3.Dot(s, p) / det;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e);
            float v = Vector3.Dot(way, q) / det;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(f, q) / det;
            return t > 0f;
        }
    }
}
