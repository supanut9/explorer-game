using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Folds and turns the small meshes of the toys in this folder. Vertex colours follow the model toolkit:
    /// R shade, G tint of the piece, B worn edge, A sway. Texture coordinates are metres.</summary>
    sealed class PlayMesh
    {
        static readonly Dictionary<string, Mesh> s_Made = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, Material> s_Looks = new Dictionary<string, Material>();

        readonly List<Vector3> at = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color> colour = new List<Color>();
        readonly List<List<int>> parts = new List<List<int>> { new List<int>() };

        /// <summary>Paint for whatever is added next.</summary>
        public Color Paint = new Color(1f, 0.5f, 0f, 0f);
        public Matrix4x4 Where = Matrix4x4.identity;

        /// <summary>One mesh per name, made the first time somebody asks.</summary>
        public static Mesh Get(string name, Action<PlayMesh> build)
        {
            if (s_Made.TryGetValue(name, out var mesh) && mesh != null) return mesh;
            var m = new PlayMesh();
            build(m);
            return s_Made[name] = m.Finish(name);
        }

        /// <summary>The next faces get a material of their own.</summary>
        public void NextPart() => parts.Add(new List<int>());

        int Add(Vector3 p, Vector2 t, float shade = 1f)
        {
            at.Add(Where.MultiplyPoint3x4(p));
            uv.Add(t);
            colour.Add(new Color(Paint.r * shade, Paint.g, Paint.b, Paint.a));
            return at.Count - 1;
        }

        void Triangle(int a, int b, int c) { var t = parts[parts.Count - 1]; t.Add(a); t.Add(b); t.Add(c); }

        /// <summary>A flat piece with its own corners, seen from the side where they run clockwise.</summary>
        public void Face(Vector3 a, Vector3 b, Vector3 c, float shade = 1f)
        {
            int i = Add(a, Lay(a, b, c, a), shade), j = Add(b, Lay(a, b, c, b), shade), k = Add(c, Lay(a, b, c, c), shade);
            Triangle(i, j, k);
        }

        public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float shade = 1f)
        {
            int i = Add(a, Lay(a, b, c, a), shade), j = Add(b, Lay(a, b, c, b), shade), k = Add(c, Lay(a, b, c, c), shade), l = Add(d, Lay(a, b, c, d), shade);
            Triangle(i, j, k);
            Triangle(i, k, l);
        }

        /// <summary>A pennant: both sides can be seen, the edge a..b is sewn to its pole and only the tip c moves with the wind.</summary>
        public void Pennant(Vector3 a, Vector3 b, Vector3 c, int along = 5)
        {
            Color was = Paint;
            for (int i = 0; i < along; i++)
            {
                float s = i / (float)along, e = (i + 1f) / along;
                Vector3 p = Vector3.Lerp(a, c, s), q = Vector3.Lerp(b, c, s), r = Vector3.Lerp(b, c, e), t = Vector3.Lerp(a, c, e);
                for (int side = 0; side < 2; side++)
                {
                    int first = at.Count;
                    foreach (var (at2, far) in new[] { (p, s), (q, s), (r, e), (t, e) }) { Paint = new Color(was.r, was.g, was.b, was.a * far * far); Add(at2, Lay(a, b, c, at2), side == 0 ? 1f : 0.9f); }
                    if (side == 0) { Triangle(first, first + 1, first + 2); Triangle(first, first + 2, first + 3); }
                    else { Triangle(first, first + 2, first + 1); Triangle(first, first + 3, first + 2); }
                }
            }
            Paint = was;
        }

        /// <summary>Paper: both sides can be seen, the inner one a little darker.</summary>
        public void Sheet(Vector3 a, Vector3 b, Vector3 c, float inside = 0.8f) { Face(a, b, c); Face(a, c, b, inside); }
        public void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float inside = 0.8f) { Face(a, b, c, d); Face(d, c, b, a, inside); }

        static Vector2 Lay(Vector3 a, Vector3 b, Vector3 c, Vector3 p)
        {
            Vector3 x = (b - a).normalized, n = Vector3.Cross(b - a, c - a).normalized, y = Vector3.Cross(n, x);
            return new Vector2(Vector3.Dot(p - a, x), Vector3.Dot(p - a, y));
        }

        /// <summary>A stuffed cushion with its corners drawn out. Its seam lies in the plane y = 0 (see Seam); a cushion that lies on something is flatter below.</summary>
        public void Cushion(float wide, float above, float below, float deep, int n = 12)
        {
            for (int side = 1; side >= -1; side -= 2)
            {
                int first = at.Count;
                for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    float a = Mathf.Sin((i / (float)n - 0.5f) * Mathf.PI), b = Mathf.Sin((j / (float)n - 0.5f) * Mathf.PI); // closer together where the cloth bends
                    float full = Mathf.Sqrt(Mathf.Max(0f, (1f - Mathf.Pow(Mathf.Abs(a), 2.6f)) * (1f - Mathf.Pow(Mathf.Abs(b), 2.6f))));
                    Vector2 p = Seamed(a, b, wide, deep);
                    Add(new Vector3(p.x, (side > 0 ? above : -below) * full, p.y), p);
                }
                for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int p = first + j * (n + 1) + i, q = p + 1, r = p + n + 1, s = r + 1;
                    if (side > 0) { Triangle(p, r, q); Triangle(q, r, s); } else { Triangle(p, q, r); Triangle(q, s, r); }
                }
            }
        }

        static Vector2 Seamed(float a, float b, float wide, float deep) => new Vector2(a * wide * 0.5f * (1f - 0.1f * (1f - b * b)), b * deep * 0.5f * (1f - 0.1f * (1f - a * a)));

        /// <summary>The line all around such a cushion where its two halves meet.</summary>
        public static Vector3[] Seam(float wide, float deep, int each = 8)
        {
            var line = new Vector3[each * 4];
            for (int k = 0; k < line.Length; k++)
            {
                float t = Mathf.Sin((k % each / (float)each - 0.5f) * Mathf.PI);
                Vector2 p = (k / each) switch { 0 => Seamed(t, -1f, wide, deep), 1 => Seamed(1f, t, wide, deep), 2 => Seamed(-t, 1f, wide, deep), _ => Seamed(-1f, -t, wide, deep) };
                line[k] = new Vector3(p.x, 0f, p.y);
            }
            return line;
        }

        /// <summary>Turned on a lathe around the y axis: each step is radius and height, from the bottom outside to wherever it ends.</summary>
        public void Lathe(int around, params Vector2[] steps)
        {
            int first = at.Count;
            float along = 0f;
            for (int j = 0; j < steps.Length; j++)
            {
                if (j > 0) along += (steps[j] - steps[j - 1]).magnitude;
                for (int i = 0; i <= around; i++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    Add(new Vector3(Mathf.Cos(a) * steps[j].x, steps[j].y, Mathf.Sin(a) * steps[j].x), new Vector2(a * steps[j].x, along));
                }
            }
            for (int j = 0; j < steps.Length - 1; j++)
            for (int i = 0; i < around; i++)
            {
                int a = first + j * (around + 1) + i, b = a + 1, c = a + around + 1, d = c + 1;
                Triangle(a, c, b);
                Triangle(b, c, d);
            }
        }

        /// <summary>A round stick along a line of points.</summary>
        public void Tube(float radius, int around, bool ring, params Vector3[] line)
        {
            int first = at.Count, n = line.Length;
            Vector3 side = Vector3.zero;
            float along = 0f;
            for (int j = 0; j < n; j++)
            {
                Vector3 before = ring ? line[(j + n - 1) % n] : line[Mathf.Max(j - 1, 0)], after = ring ? line[(j + 1) % n] : line[Mathf.Min(j + 1, n - 1)], way = (after - before).normalized;
                if (side == Vector3.zero) side = Vector3.Cross(way, Mathf.Abs(way.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                side = Vector3.ProjectOnPlane(side, way).normalized;
                Vector3 up = Vector3.Cross(way, side);
                if (j > 0) along += (line[j] - line[j - 1]).magnitude;
                for (int i = 0; i <= around; i++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    Add(line[j] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius, new Vector2(a * radius, along));
                }
            }
            for (int j = 0; j < (ring ? n : n - 1); j++)
            for (int i = 0; i < around; i++)
            {
                int k = (j + 1) % n, a = first + j * (around + 1) + i, b = a + 1, c = first + k * (around + 1) + i, d = c + 1;
                Triangle(a, b, c);
                Triangle(b, d, c);
            }
        }

        public static Vector3[] Ring(Vector3 middle, Vector3 right, Vector3 up, int points)
        {
            var line = new Vector3[points];
            for (int i = 0; i < points; i++)
            {
                float a = i * Mathf.PI * 2f / points;
                line[i] = middle + right * Mathf.Cos(a) + up * Mathf.Sin(a);
            }
            return line;
        }

        public Mesh Finish(string name)
        {
            var mesh = new Mesh { name = name };
            if (at.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(at);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colour);
            mesh.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------------------------------------------------------- showing
        /// <summary>A material for one of the shaders in Assets/Art/Shaders/Play. Null, and said once, when the shader is missing.</summary>
        public static Material Look(string shader)
        {
            if (s_Looks.TryGetValue(shader, out var m) && m != null) return m;
            var s = Bank.Shader("Stillwind/Play/" + shader);
            if (s == null)
            {
                if (!s_Looks.ContainsKey(shader)) Debug.LogWarning($"The shader 'Stillwind/Play/{shader}' is missing: rebuild the Bank.");
                s_Looks[shader] = null;
                return null;
            }
            return s_Looks[shader] = new Material(s) { name = shader };
        }

        /// <summary>An object that only shows a mesh, without shadows and probes.</summary>
        public static MeshRenderer Show(string name, Mesh mesh, Material look, Transform parent, bool shadows = false)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = look;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            r.enabled = look != null;
            return r;
        }

        /// <summary>A three-legged stool for whatever is too small to be seen in the grass. Returns the middle of its seat.</summary>
        public static Transform Stool(Transform parent)
        {
            const float high = 0.42f;
            ThingShapes.Draw("stool", Get("Play stool", m =>
            {
                m.Paint = new Color(1f, 0.55f, 0.3f, 0f);
                m.Lathe(20, new Vector2(0f, high - 0.034f), new Vector2(0.205f, high - 0.034f), new Vector2(0.222f, high - 0.022f), new Vector2(0.222f, high - 0.008f), new Vector2(0.21f, high), new Vector2(0f, high));
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f + 0.4f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    m.Paint = new Color(1f, 0.38f + 0.08f * i, 0.3f, 0f);
                    m.Tube(0.019f, 8, false, d * 0.215f + Vector3.down * 0.06f, d * 0.125f + Vector3.up * (high - 0.02f));
                }
            }), ThingShapes.Paint("wood"), parent);
            var solid = parent.gameObject.AddComponent<CapsuleCollider>();
            solid.center = new Vector3(0f, 0.21f, 0f);
            solid.radius = 0.2f;
            solid.height = 0.46f;
            var top = new GameObject("top").transform;
            top.SetParent(parent, false);
            top.localPosition = Vector3.up * high;
            return top;
        }

        /// <summary>Keeps the grass off something small while the player is close enough to see it. Call it every frame.</summary>
        public static void KeepDown(ref float next, Vector3 at, float radius)
        {
            if (Time.time < next && next - Time.time < 1f) return;
            next = Time.time + 0.4f;
            if (Player.Exists && (Player.Current.Position - at).sqrMagnitude < 400f) Fx.Trample(at, radius, 2f);
        }

        /// <summary>count flat cards in one mesh. The shader puts each where its number says: uv is the corner, -1..1, uv1.x the number.</summary>
        public static Mesh Cards(string name, int count, float reach)
        {
            if (s_Made.TryGetValue(name, out var mesh) && mesh != null) return mesh;
            var v = new Vector3[count * 4];
            var c = new Vector2[count * 4];
            var n = new Vector2[count * 4];
            var t = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                int b = i * 4, k = i * 6;
                for (int q = 0; q < 4; q++) { c[b + q] = new Vector2((q & 1) * 2f - 1f, (q >> 1) * 2f - 1f); n[b + q] = new Vector2(i, 0f); }
                t[k] = b; t[k + 1] = b + 2; t[k + 2] = b + 1; t[k + 3] = b + 1; t[k + 4] = b + 2; t[k + 5] = b + 3;
            }
            mesh = new Mesh { name = name, vertices = v, uv = c, uv2 = n, triangles = t, bounds = new Bounds(Vector3.zero, Vector3.one * reach) };
            mesh.UploadMeshData(true);
            return s_Made[name] = mesh;
        }
    }
}
