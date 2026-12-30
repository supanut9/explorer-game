using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Meshes and materials for the landmarks' own light effects, made in code. When a shader is missing the effect is simply not there.</summary>
    internal static class LandmarkFx
    {
        public static readonly Color Aqua = new Color(0.56f, 0.94f, 0.88f), Warm = new Color(1f, 0.86f, 0.55f);
        static Mesh s_Quad, s_Box, s_Tube, s_Ring, s_Sheet, s_Plate, s_Meadow;
        static readonly Dictionary<int, Mesh> s_Squares = new Dictionary<int, Mesh>();
        static bool s_Warned;

        public static Material Make(string shader)
        {
            var s = Bank.Shader("Stillwind/Landmarks/" + shader);
            if (s != null) return new Material(s) { name = "Landmark " + shader, hideFlags = HideFlags.DontSave };
            if (!s_Warned) Debug.LogWarning($"Shader 'Stillwind/Landmarks/{shader}' is not in the Bank, so its effect is left out.");
            s_Warned = true;
            return null;
        }

        /// <summary>A plain renderer that costs nothing but its own pixels: no shadows, no probes.</summary>
        public static MeshRenderer Show(string name, Transform parent, Mesh mesh, Material look, Bounds bounds)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = look;
            Quiet(r);
            r.localBounds = bounds;
            if (look == null) r.enabled = false;
            return r;
        }

        public static void Quiet(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
        }

        public static Light Lamp(Transform parent, Color color, float range)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        /// <summary>A light that is off costs nothing, so switch it off when it is too dim to see.</summary>
        public static void Dim(Light l, float intensity)
        {
            if (l == null) return;
            bool on = intensity > 0.02f;
            if (l.enabled != on) l.enabled = on;
            if (on) l.intensity = intensity;
        }

        static Mesh New(string name, Vector3[] at, int[] corners)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave, vertices = at, triangles = corners };
            m.RecalculateBounds();
            return m;
        }

        public static Mesh Quad
        {
            get
            {
                if (s_Quad != null) return s_Quad;
                s_Quad = New("Landmark square", new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) }, new[] { 0, 2, 1, 2, 3, 1 });
                s_Quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
                s_Quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                return s_Quad;
            }
        }

        public static Mesh Box
        {
            get
            {
                if (s_Box != null) return s_Box;
                var v = new Vector3[8];
                for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) - 0.5f, ((i & 2) >> 1) - 0.5f, ((i & 4) >> 2) - 0.5f);
                var t = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
                for (int i = 0; i < t.Length; i += 3) // every face looks outward
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                }
                return s_Box = New("Landmark box", v, t);
            }
        }

        // across: how the first index maps to x (and y); along: rows
        static Mesh Grid(string name, int across, int rows, System.Func<float, float, Vector3> at)
        {
            var v = new Vector3[(across + 1) * (rows + 1)];
            var t = new int[across * rows * 6];
            for (int j = 0, k = 0; j <= rows; j++)
            for (int i = 0; i <= across; i++, k++) v[k] = at(i / (float)across, j / (float)rows);
            for (int j = 0, k = 0; j < rows; j++)
            for (int i = 0; i < across; i++)
            {
                int a = j * (across + 1) + i, b = a + across + 1;
                t[k++] = a; t[k++] = b; t[k++] = a + 1; t[k++] = a + 1; t[k++] = b; t[k++] = b + 1;
            }
            return New(name, v, t);
        }

        /// <summary>A tube along +Z for the light beam: x and y are directions, z runs 0..1.</summary>
        public static Mesh Tube => s_Tube != null ? s_Tube : s_Tube = Grid("Landmark tube", 28, 10, (u, v) => new Vector3(Mathf.Cos(u * 2f * Mathf.PI), Mathf.Sin(u * 2f * Mathf.PI), v * v));
        /// <summary>x is the angle around the ring, y the way across the wave.</summary>
        public static Mesh Ring => s_Ring != null ? s_Ring : s_Ring = Grid("Landmark ring", 288, 6, (u, v) => new Vector3(u, v, 0f));
        /// <summary>A round sheet for light on the ground: x is the angle, y runs from the middle to the rim. Small for rings, large for the meadow.</summary>
        public static Mesh Plate => s_Plate != null ? s_Plate : s_Plate = Grid("Landmark plate", 72, 18, (u, v) => new Vector3(u, v, 0f));
        public static Mesh Meadow => s_Meadow != null ? s_Meadow : s_Meadow = Grid("Landmark meadow", 192, 64, (u, v) => new Vector3(u, v, 0f));
        /// <summary>x is across the water, y the way it flies.</summary>
        public static Mesh Sheet => s_Sheet != null ? s_Sheet : s_Sheet = Grid("Landmark sheet", 14, 16, (u, v) => new Vector3(u - 0.5f, v, 0f));

        /// <summary>Loose squares for the Motes shader. Each one only knows its own random numbers.</summary>
        public static Mesh Squares(int count)
        {
            if (s_Squares.TryGetValue(count, out var m) && m != null) return m;
            var rng = new Unity.Mathematics.Random(0x51D3u + (uint)count);
            var at = new Vector3[count * 4];
            var corners = new int[count * 6];
            var seed = new List<Vector4>(count * 4);
            var more = new List<Vector4>(count * 4);
            for (int i = 0; i < count; i++)
            {
                Vector4 a = rng.NextFloat4(), b = rng.NextFloat4();
                b.w = (i + 0.5f) / count;
                for (int k = 0; k < 4; k++)
                {
                    at[i * 4 + k] = new Vector3((k & 1) - 0.5f, (k >> 1) - 0.5f, 0f);
                    seed.Add(a);
                    more.Add(b);
                }
                int v = i * 4, t = i * 6;
                corners[t] = v; corners[t + 1] = v + 2; corners[t + 2] = v + 1; corners[t + 3] = v + 1; corners[t + 4] = v + 2; corners[t + 5] = v + 3;
            }
            m = new Mesh { name = "Landmark motes", hideFlags = HideFlags.HideAndDontSave, vertices = at, triangles = corners };
            m.SetUVs(0, seed);
            m.SetUVs(1, more);
            m.UploadMeshData(true);
            s_Squares[count] = m;
            return m;
        }
    }

    internal enum MoteShape { Dot, Petal, Pebble, Drop, Puff }

    /// <summary>A cloud of little moving things that lives entirely on the graphics card: fireflies, chaff, petals, pebbles, spray.</summary>
    internal sealed class LandmarkMotes
    {
        static readonly int ColorA_ = Shader.PropertyToID("_ColorA"), ColorB_ = Shader.PropertyToID("_ColorB"), Box_ = Shader.PropertyToID("_Box"), Round_ = Shader.PropertyToID("_Round"),
            Velocity_ = Shader.PropertyToID("_Velocity"), Gravity_ = Shader.PropertyToID("_Gravity"), Drag_ = Shader.PropertyToID("_Drag"), Carried_ = Shader.PropertyToID("_Carried"),
            Swirl_ = Shader.PropertyToID("_Swirl"), Life_ = Shader.PropertyToID("_Life"), Size_ = Shader.PropertyToID("_Size"), Shape_ = Shader.PropertyToID("_Shape"),
            Light_ = Shader.PropertyToID("_Light"), Blink_ = Shader.PropertyToID("_Blink"), Spin_ = Shader.PropertyToID("_Spin"), Land_ = Shader.PropertyToID("_Land"),
            Amount_ = Shader.PropertyToID("_Amount"), Born_ = Shader.PropertyToID("_Born"), Stagger_ = Shader.PropertyToID("_Stagger"), Reach_ = Shader.PropertyToID("_Reach");

        public readonly Transform Transform;
        readonly MeshRenderer renderer;
        readonly Material look;
        float amount = -1f, life = 4f, until = -1f;

        public LandmarkMotes(string name, Transform parent, Vector3 at, int count, MoteShape shape, Vector3 halfBox, bool round = false, float margin = 8f)
        {
            look = LandmarkFx.Make("Motes");
            renderer = LandmarkFx.Show(name, parent, LandmarkFx.Squares(count), look, new Bounds(Vector3.zero, (halfBox + Vector3.one * margin) * 2f));
            Transform = renderer.transform;
            Transform.SetPositionAndRotation(at, Quaternion.identity);
            if (look != null)
            {
                look.SetFloat(Shape_, (int)shape);
                look.SetVector(Box_, halfBox);
                look.SetFloat(Round_, round ? 1f : 0f);
            }
            Amount = 0f;
        }

        public LandmarkMotes Paint(Color a, Color b, float light = 0f, float blink = 0f)
        {
            if (look == null) return this;
            look.SetColor(ColorA_, a); look.SetColor(ColorB_, b); look.SetFloat(Light_, light); look.SetFloat(Blink_, blink);
            return this;
        }

        public LandmarkMotes Live(float seconds, float smallest, float largest, float growth = 1f, float stretch = 1f, float reach = 90f)
        {
            life = seconds;
            if (look == null) return this;
            look.SetFloat(Life_, seconds); look.SetVector(Size_, new Vector4(smallest, largest, growth, stretch)); look.SetFloat(Reach_, reach);
            return this;
        }

        public LandmarkMotes Move(Vector3 velocity, float random, float gravity = 0f, float drag = 0f, float carried = 0f)
        {
            if (look == null) return this;
            look.SetVector(Velocity_, new Vector4(velocity.x, velocity.y, velocity.z, random));
            look.SetFloat(Gravity_, gravity); look.SetFloat(Drag_, drag); look.SetFloat(Carried_, carried);
            return this;
        }

        public LandmarkMotes Drift(float metres, float speed, float spin = 1f, bool land = false)
        {
            if (look == null) return this;
            look.SetVector(Swirl_, new Vector4(metres, speed, 0f, 0f)); look.SetFloat(Spin_, spin); look.SetFloat(Land_, land ? 1f : 0f);
            return this;
        }

        /// <summary>0 nothing, 1 all of them. New ones fade in and old ones are left to finish, as long as this changes slowly.</summary>
        public float Amount
        {
            get => amount;
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Abs(value - amount) < 0.002f && (value > 0f) == (amount > 0f)) return;
                amount = value;
                bool on = look != null && value > 0.001f;
                if (renderer.enabled != on) renderer.enabled = on;
                if (on) look.SetFloat(Amount_, value);
            }
        }

        /// <summary>Lets all of them go once, the last one after some seconds. Call Tick until it is over.</summary>
        public void Burst(float stagger)
        {
            if (look == null) return;
            look.SetFloat(Born_, Time.time);
            look.SetFloat(Stagger_, stagger);
            until = Time.time + stagger + life * 1.35f;
            Amount = 1f;
        }

        public void Tick() { if (until > 0f && Time.time > until) { until = -1f; Amount = 0f; } }

        public void Dispose() { if (look != null) Object.Destroy(look); }
    }

    /// <summary>A light you can look at: a glowing point that always faces the camera, with a real light in it when wanted.</summary>
    internal sealed class LandmarkShine
    {
        static readonly int Color_ = Shader.PropertyToID("_Color"), Core_ = Shader.PropertyToID("_Core"), Rays_ = Shader.PropertyToID("_Rays"), Nearer_ = Shader.PropertyToID("_Nearer"), Far_ = Shader.PropertyToID("_Far");
        public readonly Transform Transform;
        public readonly Light Light;
        readonly MeshRenderer renderer;
        readonly Material look;

        public LandmarkShine(string name, Transform parent, Vector3 at, float lightRange = 0f, float core = 0.22f, float rays = 0f, float nearer = 0f, float far = 0f)
        {
            look = LandmarkFx.Make("Glow");
            renderer = LandmarkFx.Show(name, parent, LandmarkFx.Quad, look, new Bounds(Vector3.zero, Vector3.one * 1.8f));
            Transform = renderer.transform;
            Transform.position = at;
            if (look != null) { look.SetFloat(Core_, core); look.SetFloat(Rays_, rays); look.SetFloat(Nearer_, nearer); look.SetFloat(Far_, far); }
            renderer.enabled = false;
            if (lightRange > 0f)
            {
                var holder = new GameObject(name + " light").transform; // not below the glow: its size must not scale the light
                holder.SetParent(parent, false);
                holder.position = at;
                Light = LandmarkFx.Lamp(holder, Color.white, lightRange);
            }
        }

        public void Set(Color color, float strength, float size, float light = 0f)
        {
            bool on = look != null && strength > 0.004f && size > 0.001f;
            if (renderer.enabled != on) renderer.enabled = on;
            if (on)
            {
                look.SetColor(Color_, new Color(color.r, color.g, color.b, strength));
                Transform.localScale = Vector3.one * size;
            }
            if (Light == null) return;
            Light.transform.position = Transform.position;
            Light.color = color;
            LandmarkFx.Dim(Light, light);
        }

        public void Dispose() { if (look != null) Object.Destroy(look); }
    }

    /// <summary>Light that runs through leaves: one soft card in every crown, lit when the wave arrives there. One mesh, one draw call,
    /// and only while it runs.</summary>
    internal sealed class LandmarkCrowns
    {
        static readonly int Color_ = Shader.PropertyToID("_Color"), Front_ = Shader.PropertyToID("_Front"), Soft_ = Shader.PropertyToID("_Soft"), Trail_ = Shader.PropertyToID("_Trail");
        readonly MeshRenderer on;
        readonly Material look;
        readonly Mesh mesh;
        Color tint;
        float age = -1f, seconds, reach, power;

        /// <param name="crowns">Places in the world, w = radius.</param>
        /// <param name="from">Where the wave starts. The way is measured flat for a forest and through the air for a single tree.</param>
        public LandmarkCrowns(string name, Transform parent, List<Vector4> crowns, Vector3 from, bool flat, float soft, float trail)
        {
            look = LandmarkFx.Make("CrownGlow");
            var at = new List<Vector3>(crowns.Count * 4);
            var card = new List<Vector4>(crowns.Count * 4);
            var corners = new int[crowns.Count * 6];
            var box = new Bounds(from, Vector3.one);
            for (int i = 0; i < crowns.Count; i++)
            {
                Vector3 c = crowns[i];
                float far = flat ? LandmarkMath.FlatDistance(c, from) : Vector3.Distance(c, from);
                for (int k = 0; k < 4; k++) { at.Add(c); card.Add(new Vector4(k == 1 || k == 2 ? 1f : -1f, k > 1 ? 1f : -1f, crowns[i].w, far)); }
                int q = i * 6, b = i * 4;
                corners[q] = b; corners[q + 1] = b + 1; corners[q + 2] = b + 2; corners[q + 3] = b; corners[q + 4] = b + 2; corners[q + 5] = b + 3;
                box.Encapsulate(new Bounds(c, Vector3.one * (4f * crowns[i].w)));
            }
            mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(at); mesh.SetUVs(0, card); mesh.SetTriangles(corners, 0, false);
            mesh.bounds = box;
            on = LandmarkFx.Show(name, parent, mesh, look, box);
            on.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            on.enabled = false;
            if (look != null) { look.SetFloat(Soft_, soft); look.SetFloat(Trail_, trail); }
        }

        public void Send(Color color, float strength, float end, float time) { tint = color; power = strength; reach = end; seconds = time; age = 0f; }

        public void Stop() { age = -1f; on.enabled = false; }

        public void Tick(float dt)
        {
            if (age < 0f || look == null) return;
            age += dt;
            float t = age / seconds;
            if (t >= 1f) { Stop(); return; }
            on.enabled = true;
            look.SetFloat(Front_, reach * t);
            look.SetColor(Color_, new Color(tint.r, tint.g, tint.b, power * (1f - LandmarkMath.Span(t, 0.72f, 1f))));
        }

        public void Dispose() { if (look != null) Object.Destroy(look); if (mesh != null) Object.Destroy(mesh); }
    }

    /// <summary>The glowing inlay of a model: finds the parts made of glow material and sets how bright they burn. The shared
    /// materials stay as they are, every renderer carries its own value.</summary>
    internal sealed class LandmarkInlay
    {
        struct Slot { public Renderer On; public int Index; }

        static readonly int Glow_ = Shader.PropertyToID("_Glow");
        static MaterialPropertyBlock s_Block;
        readonly List<Slot> slots = new List<Slot>();
        Vector4 shown = new Vector4(-1f, 0f, 0f, 0f);

        public bool Any => slots.Count > 0;

        /// <param name="slot">Only materials with this in their name. When none has it, all of them are used.</param>
        /// <param name="also">A second name that counts as well.</param>
        public LandmarkInlay(Transform part, string slot = "glow", string also = null)
        {
            if (part == null) return;
            var all = part.GetComponentsInChildren<Renderer>(true);
            for (int pass = 0; pass < 2 && slots.Count == 0; pass++)
                foreach (var r in all)
                {
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                    var looks = r.sharedMaterials;
                    for (int i = 0; i < looks.Length; i++)
                        if (looks[i] != null && looks[i].HasProperty(Glow_) && (pass == 1 || Named(looks[i], slot) || Named(looks[i], also))) slots.Add(new Slot { On = r, Index = i });
                }
        }

        static bool Named(Material m, string part) => part != null && m.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0;

        public void Set(Color color, float strength)
        {
            // As a vector: a block would take a colour for sRGB, but an HDR colour already is linear light.
            var c = new Vector4(color.r, color.g, color.b, strength);
            if ((c - shown).sqrMagnitude < 1e-5f) return;
            shown = c;
            s_Block ??= new MaterialPropertyBlock();
            s_Block.SetVector(Glow_, c);
            foreach (var s in slots) if (s.On != null) s.On.SetPropertyBlock(s_Block, s.Index);
        }
    }
}
