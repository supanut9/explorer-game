using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What stands in the river: rocks that are laid here, the stepping stones, the legs of the mill's trestle. Water piles up in
    /// front of them, foams in two arms behind them and is slack in their lee. All of it is painted into one small map of the river
    /// (along x across), which SwRiver.shader reads. Paper boats ask here what to steer around.</summary>
    public static class RiverBed
    {
        /// <summary>Metres from the dam, metres to the right of the middle, metres thick at the surface. Churns: paddles beat the water there.</summary>
        public struct Block { public float S, D, Radius; public bool Churns; }

        struct Rock
        {
            public float S, D, Up, Wide, Yaw; // Up: how far it looks out of the full river. Wide: metres across at its foot, at least
            public string Model;
            public Rock(float s, float d, string model, float up, float wide, float yaw) { S = s; D = d; Model = model; Up = up; Wide = wide; Yaw = yaw; }
        }

        // Laid by hand, most of them where the bank goes down into the water: more where it is quick, none under the bridges, at the
        // crossing or in front of the mill.
        static readonly Rock[] s_Rocks =
        {
            new Rock(6.5f, -1.9f, "rock_a", 0.28f, 1.0f, 40f), new Rock(9.5f, 2.1f, "rock_d", 0.24f, 0.8f, 110f), new Rock(14.5f, -2.2f, "rock_a", 0.32f, 1.1f, 200f), new Rock(17.5f, 1.9f, "rock_a", 0.18f, 0.9f, 300f),
            new Rock(33f, 4.2f, "rock_a", 0.50f, 1.6f, 20f), new Rock(34.9f, 4.7f, "rock_d", 0.22f, 0.7f, 140f), new Rock(40.5f, -4.4f, "rock_a", 0.44f, 1.5f, 80f), new Rock(47.5f, 3.9f, "rock_a", 0.24f, 1.1f, 15f),
            new Rock(50.5f, -3.4f, "rock_d", 0.34f, 1.0f, 250f), new Rock(56f, 0.5f, "rock_a", 0.36f, 2.3f, 65f), new Rock(58.2f, 2.1f, "rock_d", 0.16f, 0.8f, 170f), new Rock(62.5f, -2.6f, "rock_a", 0.30f, 1.0f, 95f),
            new Rock(77.5f, 2.3f, "rock_a", 0.26f, 1.0f, 215f), new Rock(80f, -0.8f, "rock_a", 0.32f, 2.2f, 10f), new Rock(82f, -2.5f, "rock_d", 0.24f, 0.8f, 120f), new Rock(89f, 2.2f, "rock_d", 0.30f, 0.9f, 35f), new Rock(93f, -2.5f, "rock_a", 0.24f, 0.9f, 180f),
            new Rock(113f, -2.6f, "rock_a", 0.28f, 1.1f, 330f), new Rock(129f, 2.5f, "rock_d", 0.32f, 1.0f, 240f), new Rock(133.5f, -0.4f, "rock_a", 0.34f, 2.3f, 100f), new Rock(135.4f, -2.6f, "rock_d", 0.18f, 0.8f, 20f),
            new Rock(141f, 3.1f, "rock_a", 0.28f, 1.2f, 60f), new Rock(147f, -2.7f, "rock_d", 0.30f, 0.9f, 290f), new Rock(154f, 2.2f, "rock_a", 0.26f, 1.3f, 150f), new Rock(158f, 3.3f, "rock_a", 0.18f, 0.8f, 75f),
            new Rock(203f, -3.7f, "rock_a", 0.28f, 1.2f, 190f), new Rock(207.5f, 3.7f, "rock_d", 0.30f, 1.0f, 5f),
        };

        const int Along = 2048, Across = 64;
        static readonly List<Block> s_Blocks = new List<Block>();
        /// <summary>Everything that parts the water, sorted from the dam to the sea.</summary>
        public static IReadOnlyList<Block> Blocks => s_Blocks;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Blocks.Clear(); s_Wet.Clear(); }

        /// <summary>Lays the rocks and finds everything else that stands in the way of the water.</summary>
        public static void Furnish(RiverCourse river, Transform parent)
        {
            s_Blocks.Clear();
            FindStanding(river);
            var under = new GameObject("River rocks") { hideFlags = HideFlags.DontSave }.transform;
            under.SetParent(parent, false);
            foreach (Rock r in s_Rocks) Lay(river, r, under);
            s_Blocks.Sort((a, b) => a.S.CompareTo(b.S));
        }

        static void Lay(RiverCourse river, Rock r, Transform under)
        {
            Vector3 at = river.PointAt(r.S), side = RiverCourse.Side(river.AlongAt(r.S));
            float full = river.FullAt(r.S);
            at += side * r.D;
            float bed = Island.Height(at.x, at.z);
            var g = Bank.Spawn(r.Model, at, Quaternion.Euler(0f, r.Yaw, 0f), under);
            if (g == null) return;
            foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.DontSave;
            float tall = 0f, wide = 0f;
            foreach (var m in g.GetComponentsInChildren<MeshFilter>(true))
            {
                if (m.sharedMesh == null) continue;
                Bounds b = m.sharedMesh.bounds;
                tall = Mathf.Max(tall, b.max.y);
                wide = Mathf.Max(wide, Mathf.Min(b.extents.x, b.extents.z));
            }
            // tall enough to stand on the ground and still look out of the water, and as broad as such a stone has to be
            float deep = full - bed + 0.15f, high = (r.Up + deep) / Mathf.Max(tall, 0.2f), broad = Mathf.Max(high / 1.25f, r.Wide * 0.5f / Mathf.Max(wide, 0.1f));
            high = Mathf.Max(high, broad * 0.8f);
            g.transform.localScale = new Vector3(broad, high, broad);
            g.transform.position = new Vector3(at.x, full + r.Up - tall * high, at.z);
            if (Application.isPlaying) LandmarkPart.MakeSolid(g); // nobody walks or swims through a stone, and the camera stays outside
            foreach (var m in g.GetComponentsInChildren<MeshRenderer>(true)) m.sharedMaterials = System.Array.ConvertAll(m.sharedMaterials, Wet);
            s_Blocks.Add(new Block { S = r.S, D = r.D, Radius = wide * broad * Mathf.Clamp(1.15f * Mathf.Sqrt(r.Up / (r.Up + deep)), 0.35f, 0.9f) });
        }

        // Stone that water has washed over for ages is dark, and moss sits on its back.
        static Material Wet(Material dry)
        {
            if (dry == null || !dry.HasProperty(Tint_)) return dry;
            if (s_Wet.TryGetValue(dry, out var wet) && wet != null) return wet;
            wet = new Material(dry) { name = dry.name + " in the river", hideFlags = HideFlags.HideAndDontSave };
            Color c = dry.GetColor(Tint_);
            wet.SetColor(Tint_, new Color(c.r * 0.82f, c.g * 0.86f, c.b * 0.86f, c.a));
            if (wet.HasProperty(Moss_)) wet.SetFloat(Moss_, Mathf.Max(wet.GetFloat(Moss_), 0.3f));
            if (wet.HasProperty(Smooth_)) wet.SetFloat(Smooth_, Mathf.Max(wet.GetFloat(Smooth_), 0.45f));
            s_Wet[dry] = wet;
            return wet;
        }
        static readonly Dictionary<Material, Material> s_Wet = new Dictionary<Material, Material>();
        static readonly int Tint_ = Shader.PropertyToID("_Tint"), Moss_ = Shader.PropertyToID("_Moss"), Smooth_ = Shader.PropertyToID("_Smooth");

        // Stepping stones and the mill come with the scene.
        static void FindStanding(RiverCourse river)
        {
            foreach (var t in Object.FindObjectsByType<MeshRenderer>())
            {
                Bounds b = t.bounds;
                if (b.min.x < 60f || b.max.x > 160f || b.min.z < -245f || b.max.z > -26f) continue;
                if (b.extents.x > 1.3f || b.extents.z > 1.3f || b.extents.y < 0.12f || !t.enabled) continue;
                river.Nearest(b.center.x, b.center.z, out float s, out float level);
                if (b.min.y > level - 0.05f || b.max.y < level + 0.02f) continue;
                float d = river.AsideOf(s, b.center);
                if (Mathf.Abs(d) > 5.2f || Island.Height(b.center.x, b.center.z) > level - 0.05f) continue;
                Add(s, d, Mathf.Min(b.extents.x, b.extents.z) * 0.85f);
            }
            // the outer trestle under the mill wheel, see watermill() in buildings.py
            var watermill = GameObject.Find("Mill");
            if (watermill == null || Bank.Child(watermill.transform, "wheel") == null) return;
            Vector3 right = watermill.transform.right, along = watermill.transform.forward, foot = watermill.transform.position;
            float way = Vector3.Dot(right, river.PointAt(river.Near(foot)) - foot) > 0f ? 1f : -1f;
            foreach (float z in s_Legs) Put(foot + right * (way * 6.4f) + along * z, 0.16f);
            Put(foot + right * (way * 5.32f), 0.42f, true); // where the paddles dig in

            void Put(Vector3 p, float radius, bool churns = false)
            {
                float s = river.Near(p);
                Add(s, river.AsideOf(s, p), radius, churns);
            }
            static void Add(float s, float d, float radius, bool churns = false) => s_Blocks.Add(new Block { S = s, D = d, Radius = Mathf.Clamp(radius, 0.12f, 1.4f), Churns = churns });
        }
        static readonly float[] s_Legs = { -0.62f, 0.62f };

        /// <summary>r foam around and behind things, g deep and calm .. shallow and quick, b how fast the water runs compared to its
        /// neighbours (0.5 the same), a where the current gathers and carries lines of foam.</summary>
        public static Texture2D Paint(RiverCourse river)
        {
            var wake = new float[Along * Across];
            var pace = new float[Along * Across];
            for (int i = 0; i < pace.Length; i++) pace[i] = 1f;
            float perS = river.Length / Along;
            foreach (Block k in s_Blocks)
            {
                float r = k.Radius, end = k.Churns ? 11f : 2.5f + r * 7f;
                int from = Mathf.Max(0, Mathf.FloorToInt((k.S - r * 2f - 0.6f) / perS)), to = Mathf.Min(Along - 1, Mathf.CeilToInt((k.S + end) / perS));
                for (int i = from; i <= to; i++)
                {
                    float s = (i + 0.5f) * perS, ds = s - k.S;
                    river.BanksAt(s, out float left, out float right);
                    float bend = 0.10f * Mathf.Sin(ds * 1.7f + k.S) * Mathf.Clamp01(ds);
                    for (int j = 0; j < Across; j++)
                    {
                        float a = (j + 0.5f) / Across * 2f - 1f, dd = (a < 0f ? a * left : a * right) - k.D - bend, off = Mathf.Abs(dd), far = Mathf.Sqrt(ds * ds + dd * dd);
                        float collar = Bell((far - r * 1.08f) / 0.21f) * (ds < r * 0.4f ? 1f : 0.6f), foam = collar * 0.92f, behind = 1f;
                        if (ds > 0f)
                        {
                            float arm = Bell((off - r * 0.9f - ds * 0.14f) / (0.17f + ds * 0.055f)) * Mathf.Exp(-ds / (2.8f * r + 1.3f));
                            float lee = Bell(dd / (r * 0.75f)) * Mathf.Exp(-ds / (1.5f * r + 0.2f));
                            foam = Mathf.Max(foam, arm * 0.95f, lee * 0.70f);
                            behind = 1f - 0.80f * Bell(dd / (r * 0.95f)) * Mathf.Exp(-ds / (2.2f * r));
                        }
                        if (k.Churns) // the paddles beat the water white, and it carries that away
                        {
                            foam = Mathf.Max(foam, (ds < 0f ? Bell(ds / 0.45f) : Mathf.Exp(-ds / 3.4f)) * Bell(dd / (0.52f + 0.07f * Mathf.Max(ds, 0f))));
                            behind = Mathf.Max(behind, 1.25f);
                        }
                        behind += 0.45f * Bell((off - r * 1.6f) / (r * 0.6f + 0.1f)) * Bell(ds / (r * 1.8f + 0.2f));
                        int at = j * Along + i;
                        wake[at] = Mathf.Max(wake[at], foam);
                        pace[at] *= behind;
                    }
                }
            }
            var px = new Color32[Along * Across];
            for (int i = 0; i < Along; i++)
            {
                float s = (i + 0.5f) * perS, pool = river.PoolAt(s), middle = 0.42f * Mathf.Sin(s * 0.137f + 0.8f * Mathf.Sin(s * 0.051f)); // the deep line swings from bank to bank
                for (int j = 0; j < Across; j++)
                {
                    float a = (j + 0.5f) / Across * 2f - 1f, line = Bell((a - middle) / 0.42f), bar = Bell((a - middle) / 0.62f);
                    float grain = Mathf.PerlinNoise(s * 0.33f, a * 2.3f + 5f) - 0.5f, deep = Mathf.Clamp01(Mathf.Lerp(0.10f, 0.60f, pool) + 0.42f * bar - 0.05f + grain * 0.34f);
                    float lines = Mathf.Clamp01(line * Mathf.Lerp(1f, 0.55f, pool) + 0.18f + grain * 0.5f);
                    int at = j * Along + i;
                    px[at] = new Color32((byte)(Mathf.Clamp01(wake[at]) * 255f), (byte)(deep * 255f), (byte)(Mathf.Clamp01(pace[at] * 0.5f) * 255f), (byte)(lines * 255f));
                }
            }
            var map = new Texture2D(Along, Across, TextureFormat.RGBA32, true, true) { name = "River map", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            map.SetPixels32(px);
            map.Apply(true, true);
            return map;
        }

        static float Bell(float x) => Mathf.Exp(-x * x);

        /// <summary>For something small that drifts: which way to lean so that it slips past what stands ahead, in metres a second to the right.</summary>
        public static float Dodge(float s, float d, float size)
        {
            float push = 0f;
            for (int i = 0; i < s_Blocks.Count; i++)
            {
                Block b = s_Blocks[i];
                float ahead = b.S - s, room = b.Radius + size;
                if (ahead < -room || ahead > 3.4f + room) continue;
                float off = d - b.D;
                if (Mathf.Abs(off) > room + 0.15f) continue;
                push += (off >= 0f ? 1f : -1f) * Mathf.Lerp(1.9f, 0.7f, Mathf.Clamp01(ahead / 3.4f)) * (1f - Mathf.Abs(off) / (room + 0.2f) * 0.6f);
            }
            return push;
        }
    }
}
