using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Grass and flowers on the whale's back: one mesh for every bone that carries it, so the meadow bends with the body.</summary>
    internal sealed class SkyWhaleMeadow
    {
        sealed class Patch
        {
            public readonly List<Vector3> At = new List<Vector3>(), Up = new List<Vector3>(), Root = new List<Vector3>();
            public readonly List<Color32> Paint = new List<Color32>();
            public readonly List<Vector2> Bend = new List<Vector2>();
            public readonly List<int> Faces = new List<int>();
        }

        static readonly int Flow_ = Shader.PropertyToID("_Flow"), Grow_ = Shader.PropertyToID("_Grow"), Shine_ = Shader.PropertyToID("_Shine");
        const float Near = 70f, Far = 170f;     // metres from the camera: full height, and gone
        const float Blades = 40f, Flowers = 7f; // on a square metre, flowers only where they stand together
        /// <summary>How far single tufts climb down over the skin, in metres.</summary>
        public const float Fringe = 2.4f;
        static readonly Color s_Low = new Color(0.155f, 0.265f, 0.050f), s_High = new Color(0.37f, 0.53f, 0.135f), s_Dry = new Color(0.60f, 0.58f, 0.22f);
        static readonly Color[] s_Petals = { new Color(0.96f, 0.95f, 0.90f), new Color(0.98f, 0.80f, 0.20f), new Color(0.93f, 0.50f, 0.66f), new Color(0.38f, 0.31f, 0.88f), new Color(0.90f, 0.26f, 0.20f) };

        readonly float full, gone, reach, thickness, breadth;
        readonly Material look;
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<MeshRenderer> shown = new List<MeshRenderer>();
        readonly Dictionary<Transform, Patch> patches = new Dictionary<Transform, Patch>();
        readonly List<GameObject> planted = new List<GameObject>();
        readonly System.Random dice;
        /// <summary>Tops of some of the flowers, in the axes of the resting body. Butterflies ask for them.</summary>
        public readonly List<Vector3> Tops = new List<Vector3>();
        int flowers;
        float gusts;

        /// <summary>thickness: how much of the usual number of blades. full and gone: metres from the camera to its nearest end, reach: from its middle to that end.</summary>
        public SkyWhaleMeadow(int seed = 4711, float thickness = 1f, float breadth = 1f, float full = Near, float gone = Far, float reach = 34f)
        {
            dice = new System.Random(seed);
            this.thickness = thickness; this.breadth = breadth; this.full = full; this.gone = gone; this.reach = reach;
            look = LandmarkFx.Make("Meadow");
        }

        float Any(float from, float to) => from + (to - from) * (float)dice.NextDouble();

        /// <summary>Sows one face of the back. The points are in the axes that carrier will have when Grow is called. from: how far each of them
        /// lies inside the border of the moss, less than 0 on the bare skin. There the grass gets short and thin and hangs down.</summary>
        public void Sow(Transform carrier, Vector3 a, Vector3 b, Vector3 c, Vector3 from)
        {
            if (look == null) return;
            Vector3 up = Vector3.Cross(b - a, c - a);
            float area = up.magnitude * 0.5f;
            if (area < 1e-4f) return;
            up /= area * 2f;
            if (up.y < -0.05f || Mathf.Max(from.x, Mathf.Max(from.y, from.z)) < -Fringe) return;
            if (!patches.TryGetValue(carrier, out var p)) patches[carrier] = p = new Patch();
            float steep = Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0.15f, 0.7f, up.y));
            for (float n = area * Blades * thickness * steep + (float)dice.NextDouble(); n >= 1f; n -= 1f)
            {
                Vector3 at = Spot(a, b, c, from, out float inside);
                float ragged = inside + 1.6f * (Clump(at, 0.55f) - 0.5f) + 0.8f * (Clump(at + Vector3.one * 17f, 1.7f) - 0.5f);
                float thick = ragged > 0f ? Mathf.Lerp(0.5f, 1f, ragged / 2f) : 0.42f * Mathf.Clamp01(1f + ragged / Fringe);
                float air = Slit(at);
                if (air < 0.62f) continue; // nothing grows where it breathes
                if (air < 1.6f) ragged = Mathf.Min(ragged, (air - 1.6f) * 1.6f);
                if ((float)dice.NextDouble() < thick) Blade(p, at, up, Mathf.Clamp(ragged, -Fringe, 3f));
            }
            Vector3 middle = (a + b + c) / 3f;
            float drift = Drift(middle), lone = 0.035f;
            for (float n = area * Flowers * Mathf.Lerp(thickness, 1f, 0.4f) * steep * Mathf.Max(drift, lone) + (float)dice.NextDouble(); n >= 1f; n -= 1f)
            {
                Vector3 at = Spot(a, b, c, from, out float inside);
                if (inside > 0.7f && Slit(at) > 1.1f) Flower(p, at, up);
            }
        }

        Vector3 Spot(Vector3 a, Vector3 b, Vector3 c, Vector3 from, out float inside)
        {
            float u = (float)dice.NextDouble(), v = (float)dice.NextDouble();
            if (u + v > 1f) { u = 1f - u; v = 1f - v; }
            inside = from.x + (from.y - from.x) * u + (from.z - from.x) * v;
            return a + (b - a) * u + (c - a) * v;
        }

        /// <summary>1 where flowers stand together.</summary>
        static float Drift(Vector3 at) => Mathf.InverseLerp(0.53f, 0.68f, Clump(at + Vector3.one * 5f, 0.13f));
        static int Kind(Vector3 at, float stray) => Mathf.Clamp((int)((Clump(at + Vector3.one * 33f, 0.055f) * 1.7f - 0.35f) * s_Petals.Length + stray), 0, s_Petals.Length - 1);

        /// <summary>What the flowers here look like from far away: their colour, and how much of it.</summary>
        public static Vector4 Haze(Vector3 at, float inside)
        {
            Color c = s_Petals[Kind(at, 0f)];
            return new Vector4(c.r, c.g, c.b, Drift(at) * Mathf.Clamp01(inside - 0.7f));
        }

        static readonly Vector2[] s_Slit = { new Vector2(0.42f, 27.95f), new Vector2(0.66f, 27.05f), new Vector2(1.10f, 26.10f), new Vector2(1.85f, 25.35f) };

        /// <summary>Metres to the nearest of the two slits it breathes through (the path in whale.py).</summary>
        static float Slit(Vector3 at)
        {
            var p = new Vector2(Mathf.Abs(at.x), at.z);
            float best = 99f;
            for (int i = 1; i < s_Slit.Length; i++)
            {
                Vector2 b = s_Slit[i] - s_Slit[i - 1], a = p - s_Slit[i - 1];
                best = Mathf.Min(best, (a - b * Mathf.Clamp01(Vector2.Dot(a, b) / b.sqrMagnitude)).magnitude);
            }
            return best;
        }

        static float Clump(Vector3 p, float often) => Mathf.PerlinNoise(p.x * often + 40.3f, p.z * often + 71.9f);

        void Blade(Patch p, Vector3 root, Vector3 up, float inside)
        {
            float lush = Clump(root, 0.09f), border = Mathf.InverseLerp(-Fringe, 2.6f, inside), tall = Any(0.16f, 0.34f) * (0.65f + 0.9f * lush) * Mathf.Lerp(0.55f, 1.05f, border), wide = Any(0.026f, 0.047f) * breadth, turn = Any(0f, 2f * Mathf.PI), phase = (float)dice.NextDouble();
            Vector3 side = Vector3.Cross(up, new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn))).normalized, tip = Vector3.Cross(side, up) * (tall * Any(0.15f, 0.55f));
            tip += Vector3.down * (tall * 1.1f * Mathf.Clamp01(1f - up.y) * Any(0.5f, 1f)); // on the flanks it hangs
            Color high = Color.Lerp(s_High, s_Dry, Mathf.Clamp01(1.3f * Clump(root + Vector3.one * 90f, 0.13f) - 0.35f)) * Any(0.82f, 1.12f) * Mathf.Lerp(0.72f, 1f, border);
            int k = p.At.Count;
            Add(p, root - side * wide * 0.5f, root, up, s_Low, 0f, tall, phase);
            Add(p, root + side * wide * 0.5f, root, up, s_Low, 0f, tall, phase);
            Vector3 mid = root + up * tall * 0.58f + tip * 0.35f;
            Color half = Color.Lerp(s_Low, high, 0.55f);
            Add(p, mid - side * wide * 0.36f, root, up, half, 0.58f, tall, phase);
            Add(p, mid + side * wide * 0.36f, root, up, half, 0.58f, tall, phase);
            Add(p, root + up * tall + tip, root, up, high, 1f, tall, phase);
            Face(p, k, 0, 1, 2); Face(p, k, 2, 1, 3); Face(p, k, 2, 3, 4);
        }

        void Flower(Patch p, Vector3 root, Vector3 up)
        {
            float tall = Any(0.24f, 0.46f), size = Any(0.060f, 0.105f), turn = Any(0f, 2f * Mathf.PI), phase = (float)dice.NextDouble();
            int kind = Kind(root, Any(-0.35f, 0.35f));
            Color petal = s_Petals[kind] * Any(0.88f, 1.06f), stem = new Color(0.16f, 0.28f, 0.06f);
            Vector3 x = Vector3.Cross(up, new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn))).normalized, z = Vector3.Cross(x, up);
            if (kind == 3) tall *= 1.35f;
            Vector3 top = root + up * tall;
            if (flowers++ % 9 == 0 && Mathf.Abs(root.x) < 12f) Tops.Add(top + up * 0.05f);
            int k = p.At.Count;
            Add(p, root - x * 0.010f, root, up, stem, 0f, tall, phase);
            Add(p, root + x * 0.010f, root, up, stem, 0f, tall, phase);
            Add(p, top, root, up, stem, 1f, tall, phase);
            Face(p, k, 0, 1, 2);
            if (kind == 3)
            {
                // small bells in a spiral around the stem, the lowest are open the widest
                for (int i = 0; i < 9; i++)
                {
                    float t = 0.46f + 0.065f * i, a = turn + i * 2.4f, r = Mathf.Lerp(0.050f, 0.016f, i / 8f);
                    Vector3 on = root + up * tall * t, out_ = Ring(x, z, a), wide = Ring(x, z, a + Mathf.PI * 0.5f) * r * 0.42f;
                    Color c = petal * Mathf.Lerp(0.8f, 1.2f, i / 8f);
                    k = p.At.Count;
                    Add(p, on + up * r * 0.35f, root, up, petal * 0.5f, t, tall, phase + 2f);
                    Add(p, on + out_ * r * 0.62f - wide, root, up, c, t, tall, phase + 2f);
                    Add(p, on + out_ * r * 0.62f + wide, root, up, c, t, tall, phase + 2f);
                    Add(p, on + out_ * r - up * r * 0.5f, root, up, c, t, tall, phase + 2f);
                    Face(p, k, 0, 1, 2); Face(p, k, 1, 3, 2);
                }
                return;
            }
            // a shallow cup of five blunt petals around a yellow button
            const int n = 5;
            k = p.At.Count;
            Add(p, top, root, up, petal * 0.55f, 1f, tall, phase + 2f);
            for (int i = 0; i < n; i++)
            {
                float a = i * 2f * Mathf.PI / n;
                Add(p, top + Ring(x, z, a - 0.30f) * size * 0.94f + up * size * 0.34f, root, up, petal, 1f, tall, phase + 2f);
                Add(p, top + Ring(x, z, a + 0.30f) * size * 0.94f + up * size * 0.30f, root, up, petal, 1f, tall, phase + 2f);
                Add(p, top + Ring(x, z, a + Mathf.PI / n) * size * 0.40f + up * size * 0.08f, root, up, petal * 0.78f, 1f, tall, phase + 2f);
            }
            for (int i = 0; i < n * 3; i++) Face(p, k, 0, 1 + i, 1 + (i + 1) % (n * 3));
            k = p.At.Count;
            Color button = kind == 1 ? new Color(0.62f, 0.30f, 0.08f) : new Color(0.98f, 0.74f, 0.18f);
            for (int i = 0; i < 3; i++) Add(p, top + Ring(x, z, i * 2.0944f) * size * 0.34f + up * size * 0.24f, root, up, button, 1f, tall, phase + 2f);
            Face(p, k, 0, 1, 2);
        }

        static Vector3 Ring(Vector3 x, Vector3 z, float a) => x * Mathf.Cos(a) + z * Mathf.Sin(a);

        static void Add(Patch p, Vector3 at, Vector3 root, Vector3 up, Color c, float t, float tall, float phase)
        {
            c.a = t;
            p.At.Add(at); p.Root.Add(root); p.Up.Add(up); p.Paint.Add(c); p.Bend.Add(new Vector2(tall, phase));
        }

        static void Face(Patch p, int k, int a, int b, int c) { p.Faces.Add(k + a); p.Faces.Add(k + b); p.Faces.Add(k + c); }

        /// <summary>Everything is sown. axes: where the points were measured.</summary>
        public void Grow(Transform axes)
        {
            foreach (var pair in patches)
            {
                var p = pair.Value;
                var m = new Mesh { name = "Meadow of the whale", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(p.At); m.SetNormals(p.Up); m.SetColors(p.Paint); m.SetUVs(0, p.Root); m.SetUVs(1, p.Bend);
                m.SetTriangles(p.Faces, 0);
                m.RecalculateBounds();
                m.UploadMeshData(true);
                meshes.Add(m);
                var go = new GameObject("Meadow");
                go.transform.SetPositionAndRotation(axes.position, axes.rotation);
                go.transform.SetParent(pair.Key, true);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = look;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.enabled = false;
                shown.Add(r);
                planted.Add(go);
            }
            patches.Clear();
        }

        /// <summary>How much of the whale's own light runs through it at night.</summary>
        public float Shine { set { if (look != null) look.SetFloat(Shine_, value); } }

        /// <summary>visible: nothing covers the back. flow: the wind it feels, in metres a second. left: how much of its height it still has.</summary>
        public void Tick(Vector3 middle, bool visible, Vector3 flow, float left = 1f)
        {
            if (look == null) return;
            Vector3 eye = SkySystem.View();
            // the back is long, so measure to its nearest end
            float far = Mathf.Max(0f, Vector3.Distance(eye, middle) - reach), grow = visible ? Mathf.InverseLerp(gone, full, far) * left : 0f;
            bool on = grow > 0.02f;
            foreach (var r in shown) if (r != null && r.enabled != on) r.enabled = on;
            if (!on) return;
            look.SetFloat(Grow_, grow);
            // added up bit by bit: running time times a speed that changes would make the gusts jump
            gusts = Mathf.Repeat(gusts + Time.deltaTime * 0.11f * Mathf.Clamp01(flow.magnitude / 8f), 1f);
            look.SetVector(Flow_, new Vector4(flow.x, flow.y, flow.z, gusts));
        }

        public void Dispose()
        {
            foreach (var m in meshes) if (m != null) Object.Destroy(m);
            meshes.Clear();
            shown.Clear();
            foreach (var g in planted) if (g != null) Object.Destroy(g);
            planted.Clear();
            if (look != null) Object.Destroy(look);
        }
    }
}
