using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Turns the files written by tools/world/build_island.py into one asset the game can read quickly.</summary>
    public static class IslandImporter
    {
        public const string Source = "Assets/Art/World", Baked = "Assets/Art/World/Baked";

        [Serializable] public class Item { public string n; public float x, y, z, r, s, t; }
        [Serializable] class Json { public float size, baseY, heightRange, lakeLevel; public IslandData.Place[] places; public IslandData.PathLine[] paths; public IslandData.RiverPoint[] river; public Item[] items; }

        public static Item[] Items() => JsonUtility.FromJson<Json>(File.ReadAllText(Source + "/island.json")).items;

        public static IslandData Build()
        {
            Directory.CreateDirectory(Baked);
            var j = JsonUtility.FromJson<Json>(File.ReadAllText(Source + "/island.json"));
            string path = Baked + "/Island.asset";
            var d = AssetDatabase.LoadAssetAtPath<IslandData>(path);
            bool fresh = d == null;
            if (fresh) d = ScriptableObject.CreateInstance<IslandData>();
            d.size = j.size; d.baseY = j.baseY; d.heightRange = j.heightRange; d.lakeLevel = j.lakeLevel;
            d.places = j.places; d.paths = j.paths; d.river = j.river;

            const int R = IslandData.Res;
            var raw = File.ReadAllBytes(Source + "/height.bytes");
            d.heights = new ushort[R * R];
            Buffer.BlockCopy(raw, 0, d.heights, 0, raw.Length);

            if (fresh) AssetDatabase.CreateAsset(d, path);
            d.heightTex = Texture(d, "Height", R, TextureFormat.R16, false);
            d.heightTex.SetPixelData(d.heights, 0);
            d.heightTex.Apply(false, false);
            d.normalTex = Texture(d, "Normal", 1024, TextureFormat.RG32, true);
            d.normalTex.SetPixelData(Normals(d), 0);
            d.normalTex.Apply(true, false);

            d.groundA = Map("ground_a"); d.groundB = Map("ground_b"); d.grassMap = Map("grass"); d.extra = Map("extra");
            d.noise = Noise("noise_fbm_rgba"); d.gust = Noise("wind_gust"); d.caustics = Noise("caustics");
            Surfaces(d);
            Squares(d);
            d.gustBytes = Shrink(d.gust, 256);
            EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssets();
            return d;
        }

        static Texture2D Texture(IslandData owner, string name, int size, TextureFormat format, bool mips)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(owner)))
                if (o is Texture2D old && old.name == name) { if (old.width == size && old.format == format && old.isReadable) return old; UnityEngine.Object.DestroyImmediate(old, true); }
            var t = new Texture2D(size, size, format, mips, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear };
            AssetDatabase.AddObjectToAsset(t, owner);
            return t;
        }

        static Texture2D Map(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Source}/{file}.png");
        static Texture2D Noise(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Art/Textures/Noise/{file}.png");

        static ushort[] Normals(IslandData d)
        {
            const int N = 1024, R = IslandData.Res;
            var px = new ushort[N * N * 2];
            float metre = d.heightRange / 65535f, cell = d.size / (R - 1);
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                // a texel lies in the middle between four heights, so measure evenly around that middle
                int x0 = Mathf.Max(x - 1, 0), x3 = Mathf.Min(x + 2, R - 1), z0 = Mathf.Max(z - 1, 0), z3 = Mathf.Min(z + 2, R - 1);
                float H(int ix, int iz) => d.heights[iz * R + ix];
                float dx = (H(x3, z) + H(x3, z + 1) + H(x + 1, z) + H(x + 1, z + 1) - H(x, z) - H(x, z + 1) - H(x0, z) - H(x0, z + 1)) * metre / (2f * (x3 - x0 + 1) * cell);
                float dz = (H(x, z3) + H(x + 1, z3) + H(x, z + 1) + H(x + 1, z + 1) - H(x, z) - H(x + 1, z) - H(x, z0) - H(x + 1, z0)) * metre / (2f * (z3 - z0 + 1) * cell);
                var n = new Vector3(-dx, 1f, -dz).normalized;
                px[(z * N + x) * 2] = (ushort)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 65535f);
                px[(z * N + x) * 2 + 1] = (ushort)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 65535f);
            }
            return px;
        }

        // What the ground is made of (for footsteps) and where one may stand.
        static void Surfaces(IslandData d)
        {
            const int N = 512;
            Color32[] a = d.groundA.GetPixels32(), b = d.groundB.GetPixels32(), e = d.extra.GetPixels32();
            int w = d.groundA.width, we = d.extra.width;
            d.surface = new byte[N * N];
            d.walk = new byte[N * N];
            Island.Bind(d);
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int k = (int)((z + 0.5f) / N * w) * w + (int)((x + 0.5f) / N * w);
                int ke = (int)((z + 0.5f) / N * we) * we + (int)((x + 0.5f) / N * we);
                float wx = (x + 0.5f) / N * d.size - d.size * 0.5f, wz = (z + 0.5f) / N * d.size - d.size * 0.5f, h = Island.Height(wx, wz);
                GroundKind g = GroundKind.Grass;
                if (h < -0.25f) g = GroundKind.Water;
                else if (b[k].b > 128) g = GroundKind.Snow;
                else if (a[k].g > 110) g = GroundKind.Stone;
                else if (a[k].r > 110) g = GroundKind.Dirt;
                else if (b[k].r > 125) g = GroundKind.Sand;
                else if (b[k].g > 125 || Island.Normal(wx, wz).y < 0.74f) g = GroundKind.Stone;
                else if (a[k].b > 140) g = GroundKind.Leaves;
                d.surface[z * N + x] = (byte)g;
                d.walk[z * N + x] = e[ke].g;
            }
        }

        // Squares of 8 m the grass system can skip or must draw.
        static void Squares(IslandData d)
        {
            const int N = 96, R = IslandData.Res;
            var g = d.grassMap.GetPixels32();
            int w = d.grassMap.width;
            d.tiles = new byte[N * N];
            d.tileHeights = new Vector2[N * N];
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                byte flags = 0;
                for (int v = z * w / N; v < (z + 1) * w / N + 1 && v < w; v++)
                for (int u = x * w / N; u < (x + 1) * w / N + 1 && u < w; u++)
                {
                    var c = g[v * w + u];
                    if (c.r > 6) flags |= 1;
                    if (c.a > 6) flags |= 2;
                }
                ushort lo = ushort.MaxValue, hi = 0;
                for (int v = z * (R - 1) / N; v <= ((z + 1) * (R - 1) + N - 1) / N; v++)
                for (int u = x * (R - 1) / N; u <= ((x + 1) * (R - 1) + N - 1) / N; u++) { ushort h = d.heights[v * R + u]; if (h < lo) lo = h; if (h > hi) hi = h; }
                d.tiles[z * N + x] = flags;
                d.tileHeights[z * N + x] = new Vector2(lo, hi) / 65535f * d.heightRange + Vector2.one * d.baseY;
            }
        }

        static byte[] Shrink(Texture2D t, int n)
        {
            var b = new byte[n * n];
            if (t == null) return b;
            var px = t.GetPixels32();
            int k = t.width / n;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int sum = 0;
                for (int v = 0; v < k; v++) for (int u = 0; u < k; u++) sum += px[(y * k + v) * t.width + x * k + u].r;
                b[y * n + x] = (byte)(sum / (k * k));
            }
            return b;
        }
    }
}
