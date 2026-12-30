using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The map in the journal: the baked island painted once in watercolour on parchment. A worker thread does it while
    /// the title is showing.</summary>
    static class IslandMap
    {
        /// <summary>Set when somebody has talked about the sleeping places. From then on they are pencilled in.</summary>
        public const string HeardFlag = "map_hints";
        const int N = 1024;

        /// <summary>The finished sheet, north at the top. Null while it is still wet.</summary>
        public static Texture2D Sheet { get; private set; }
        static Task<byte[]> s_Work;
        static bool s_Failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Sheet = null; s_Work = null; s_Failed = false; }

        /// <summary>Starts painting as soon as the island is known. Call now and then; it does nothing most of the time.</summary>
        public static void Tick()
        {
            if (Sheet != null || s_Failed) return;
            if (s_Work == null)
            {
                if (!Island.Ready || Island.Data.heights == null || Island.Data.heights.Length < IslandData.Res * IslandData.Res) return;
                var painter = new Painter(Island.Data);
                s_Work = Task.Run(() => painter.Paint());
                return;
            }
            if (!s_Work.IsCompleted) return;
            Task<byte[]> w = s_Work;
            s_Work = null;
            if (w.IsFaulted) { s_Failed = true; Debug.LogException(w.Exception); return; }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Stillwind Map", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            t.SetPixelData(w.Result, 0);
            t.Apply(true, true);
            Sheet = t;
        }

        /// <summary>Where a point of the world is on the sheet: 0..1 from the left and from the top.</summary>
        public static Vector2 At(Vector3 world)
        {
            float size = Island.Ready ? Island.Data.size : 768f;
            return new Vector2(Mathf.Clamp01(world.x / size + 0.5f), Mathf.Clamp01(0.5f - world.z / size));
        }

        /// <summary>One colour being mixed. Washes darken like watercolour, lifts take paint away again.</summary>
        struct Pigment
        {
            public float R, G, B;
            public Pigment(int rgb) { R = ((rgb >> 16) & 255) / 255f; G = ((rgb >> 8) & 255) / 255f; B = (rgb & 255) / 255f; }

            public void Wash(in Pigment c, float a)
            {
                if (a <= 0f) return;
                if (a > 1f) a = 1f;
                R *= 1f - a * (1f - c.R);
                G *= 1f - a * (1f - c.G);
                B *= 1f - a * (1f - c.B);
            }

            public void Lift(in Pigment c, in Pigment grain, float a)
            {
                if (a <= 0f) return;
                if (a > 1f) a = 1f;
                R += (c.R * grain.R - R) * a;
                G += (c.G * grain.G - G) * a;
                B += (c.B * grain.B - B) * a;
            }
        }

        /// <summary>Does the work. Knows nothing of Unity objects, so it may run anywhere.</summary>
        sealed class Painter
        {
            const float Cell = 0.75f;
            static readonly Pigment s_Parchment = new Pigment(0xF3E7C9), s_Edge = new Pigment(0xD9B888),
                s_Sea = new Pigment(0x8FC7C0), s_Shallow = new Pigment(0x5FA9AE), s_Shore = new Pigment(0x3E8792), s_WaterInk = new Pigment(0x2F6470),
                s_Meadow = new Pigment(0xB9CB86), s_Dry = new Pigment(0xD9BE74), s_Forest = new Pigment(0x86AC78), s_CherryPaper = new Pigment(0xF3E0CB), s_Cherry = new Pigment(0xF2B8B2),
                s_LavenderPaper = new Pigment(0xF3E6CB), s_Lavender = new Pigment(0xC0AFD6), s_Wheat = new Pigment(0xE2B95C), s_Village = new Pigment(0xD8B58C),
                s_Sand = new Pigment(0xF0DDB0), s_Snow = new Pigment(0xF7F3E8), s_Shade = new Pigment(0xA29CB4), s_Light = new Pigment(0xFFF6DC), s_Rock = new Pigment(0xC2AC98), s_Contour = new Pigment(0x7A5B42),
                s_LakePaper = new Pigment(0xBFE0D6), s_Lake = new Pigment(0x6FB6B6), s_River = new Pigment(0x8CC6C4), s_Ink = new Pigment(0x4A3428), s_Path = new Pigment(0x8A5236),
                s_TreeInk = new Pigment(0x4A3B2C), s_Leaf = new Pigment(0x93AE72), s_Needle = new Pigment(0x86A183);

            readonly ushort[] heights;
            readonly byte[] surface;
            readonly Color32[] groundA, groundB;
            readonly int maskSize;
            readonly float baseY, range, lakeLevel;
            readonly IslandData.PathLine[] paths;
            readonly IslandData.RiverPoint[] river;
            readonly Vector3 lake, cherry, lavender, wheat, plaza;
            readonly byte[] sheet = new byte[N * N * 4];
            float[] soft, shore, forest, snow, sand;
            byte[] land, rivers, tracks, twigs;
            uint dice = 2463534242u;

            public Painter(IslandData d)
            {
                heights = d.heights;
                surface = d.surface;
                baseY = d.baseY;
                range = d.heightRange / 65535f;
                lakeLevel = d.lakeLevel;
                paths = d.paths;
                river = d.river;
                lake = Spot("lake_centre");
                cherry = Spot("cherry");
                lavender = Spot("lavender");
                wheat = Spot("wheat");
                plaza = Spot("plaza");
                if (d.groundA == null || d.groundB == null || !d.groundA.isReadable || !d.groundB.isReadable || d.groundA.width != d.groundB.width || d.groundA.height != d.groundA.width) return;
                groundA = d.groundA.GetPixels32();
                groundB = d.groundB.GetPixels32();
                maskSize = d.groundA.width;
            }

            static Vector3 Spot(string name) => Island.HasPlace(name) ? Island.Place(name) : new Vector3(9999f, 0f, 9999f);

            // ---- noise
            static float Dice(int x, int y, int seed)
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }

            static float Noise(float x, float y, int seed)
            {
                int i = (int)x, j = (int)y;
                float fx = x - i, fy = y - j;
                fx = fx * fx * (3f - 2f * fx);
                fy = fy * fy * (3f - 2f * fy);
                float a = Dice(i, j, seed), b = Dice(i + 1, j, seed), c = Dice(i, j + 1, seed), d = Dice(i + 1, j + 1, seed);
                a += (b - a) * fx;
                c += (d - c) * fx;
                return a + (c - a) * fy;
            }

            static float Cloud(float x, float y, float cell, int seed, int octaves)
            {
                float f = 1f / cell, a = 0.5f, sum = 0f, all = 0f;
                for (int k = 0; k < octaves; k++)
                {
                    sum += a * Noise(x * f, y * f, seed * 31 + k);
                    all += a;
                    a *= 0.5f;
                    f *= 2f;
                }
                return sum / all;
            }

            static float Smooth(float a, float b, float x)
            {
                x = (x - a) / (b - a);
                if (x <= 0f) return 0f;
                if (x >= 1f) return 1f;
                return x * x * (3f - 2f * x);
            }

            static float Clip(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
            static float Abs(float x) => x < 0f ? -x : x;
            static float Root(float x) => (float)Math.Sqrt(x);
            float Next() { dice ^= dice << 13; dice ^= dice >> 17; dice ^= dice << 5; return (dice & 0xFFFFFF) / 16777216f; }

            float Height(int x, int z)
            {
                x = x < 0 ? 0 : x > N ? N : x;
                z = z < 0 ? 0 : z > N ? N : z;
                return heights[z * IslandData.Res + x] * range + baseY;
            }

            // ---- the whole picture
            public byte[] Paint()
            {
                Prepare();
                Lines();
                for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) Dab(x, z);
                Trees();
                soft = shore = forest = snow = sand = null;
                return sheet;
            }

            /// <summary>Outline, distances to the shore and soft masks. Everything is pushed about a little so no edge looks computed.</summary>
            void Prepare()
            {
                land = new byte[N * N];
                var warped = new float[N * N];
                const int M = N / 2;
                forest = new float[M * M];
                snow = new float[M * M];
                sand = new float[M * M];
                for (int z = 0; z < N; z++)
                    for (int x = 0; x < N; x++)
                    {
                        int wx = (int)(x + (Cloud(x, z, 40f, 11, 3) - 0.5f) * 7f + 0.5f), wz = (int)(z + (Cloud(x, z, 40f, 12, 3) - 0.5f) * 7f + 0.5f);
                        warped[z * N + x] = Height(wx, wz);
                        if ((x & 1) == 0 && (z & 1) == 0) Masks((z >> 1) * M + (x >> 1), wx, wz);
                    }
                Blur(warped, N, 1, 1);
                for (int i = 0; i < warped.Length; i++)
                {
                    int x = i % N, z = i / N;
                    byte kind = warped[i] > 0f ? (byte)1 : (byte)0;
                    float lx = (x * Cell - 384f - lake.x) / 72f, lz = (z * Cell - 384f - lake.z) / 58f;
                    if (kind == 1 && lx * lx + lz * lz < 1f && warped[i] < lakeLevel) kind = 2;
                    land[i] = kind;
                }
                shore = warped; // the array is free again
                Distances();
                Blur(forest, M, 2, 2);
                Blur(snow, M, 1, 2);
                Blur(sand, M, 1, 2);
                soft = new float[N * N];
                for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) soft[z * N + x] = Height(x, z);
                Blur(soft, N, 3, 2);
            }

            void Masks(int to, int x, int z)
            {
                x = x < 0 ? 0 : x > N - 1 ? N - 1 : x;
                z = z < 0 ? 0 : z > N - 1 ? N - 1 : z;
                if (groundA != null)
                {
                    int k = z * maskSize / N * maskSize + x * maskSize / N;
                    forest[to] = groundA[k].b / 255f;
                    snow[to] = groundB[k].b / 255f;
                    sand[to] = groundB[k].r / 255f;
                    return;
                }
                if (surface == null || surface.Length < 512 * 512) return;
                var kind = (GroundKind)surface[z / 2 * 512 + x / 2];
                forest[to] = kind == GroundKind.Leaves ? 1f : 0f;
                snow[to] = kind == GroundKind.Snow ? 1f : 0f;
                sand[to] = kind == GroundKind.Sand ? 1f : 0f;
            }

            static void Blur(float[] a, int n, int radius, int times)
            {
                var line = new float[n];
                float share = 1f / (2 * radius + 1);
                for (int t = 0; t < times; t++)
                    for (int way = 0; way < 2; way++)
                    {
                        int step = way == 0 ? 1 : n, next = way == 0 ? n : 1;
                        for (int row = 0; row < n; row++)
                        {
                            int at = row * next;
                            for (int i = 0; i < n; i++) line[i] = a[at + i * step];
                            float sum = 0f;
                            for (int i = -radius; i <= radius; i++) sum += line[i < 0 ? 0 : i];
                            for (int i = 0; i < n; i++)
                            {
                                a[at + i * step] = sum * share;
                                int go = i - radius, come = i + radius + 1;
                                sum += line[come > n - 1 ? n - 1 : come] - line[go < 0 ? 0 : go];
                            }
                        }
                    }
            }

            /// <summary>Steps to the nearest border between sea, land and lake, in pixels, by two sweeps over the sheet.</summary>
            void Distances()
            {
                float[] d = shore;
                for (int z = 0; z < N; z++)
                    for (int x = 0; x < N; x++)
                    {
                        int i = z * N + x;
                        byte k = land[i];
                        bool border = (x > 0 && land[i - 1] != k) || (x < N - 1 && land[i + 1] != k) || (z > 0 && land[i - N] != k) || (z < N - 1 && land[i + N] != k);
                        d[i] = border ? 1f : 9999f;
                    }
                const float side = 1f, corner = 1.4142f;
                for (int z = 0; z < N; z++)
                    for (int x = 0; x < N; x++)
                    {
                        int i = z * N + x;
                        float v = d[i];
                        if (x > 0) v = Math.Min(v, d[i - 1] + side);
                        if (z > 0)
                        {
                            v = Math.Min(v, d[i - N] + side);
                            if (x > 0) v = Math.Min(v, d[i - N - 1] + corner);
                            if (x < N - 1) v = Math.Min(v, d[i - N + 1] + corner);
                        }
                        d[i] = v;
                    }
                for (int z = N - 1; z >= 0; z--)
                    for (int x = N - 1; x >= 0; x--)
                    {
                        int i = z * N + x;
                        float v = d[i];
                        if (x < N - 1) v = Math.Min(v, d[i + 1] + side);
                        if (z < N - 1)
                        {
                            v = Math.Min(v, d[i + N] + side);
                            if (x < N - 1) v = Math.Min(v, d[i + N + 1] + corner);
                            if (x > 0) v = Math.Min(v, d[i + N - 1] + corner);
                        }
                        d[i] = v;
                    }
            }

            static float Half(float[] a, int x, int z)
            {
                const int M = N / 2;
                float fx = x * 0.5f, fz = z * 0.5f;
                int i = (int)fx, j = (int)fz, i1 = i < M - 1 ? i + 1 : i, j1 = j < M - 1 ? j + 1 : j;
                fx -= i;
                fz -= j;
                float lo = a[j * M + i] + (a[j * M + i1] - a[j * M + i]) * fx, hi = a[j1 * M + i] + (a[j1 * M + i1] - a[j1 * M + i]) * fx;
                return lo + (hi - lo) * fz;
            }

            // ---- pen lines
            static float Px(float world) => (world + 384f) / Cell;

            static void Stroke(byte[] buffer, float x0, float y0, float x1, float y1, float width, float strength)
            {
                int pad = (int)(width + 2f);
                int xa = Math.Max((int)Math.Min(x0, x1) - pad, 0), xb = Math.Min((int)Math.Max(x0, x1) + pad + 1, N - 1);
                int ya = Math.Max((int)Math.Min(y0, y1) - pad, 0), yb = Math.Min((int)Math.Max(y0, y1) + pad + 1, N - 1);
                float dx = x1 - x0, dy = y1 - y0, inv = 1f / Math.Max(dx * dx + dy * dy, 0.000001f);
                for (int y = ya; y <= yb; y++)
                    for (int x = xa; x <= xb; x++)
                    {
                        float t = Clip(((x - x0) * dx + (y - y0) * dy) * inv), ex = x - x0 - dx * t, ey = y - y0 - dy * t;
                        float a = Clip(width * 0.5f + 0.5f - Root(ex * ex + ey * ey)) * strength;
                        byte v = (byte)(a * 255f + 0.5f);
                        if (v > buffer[y * N + x]) buffer[y * N + x] = v;
                    }
            }

            void Lines()
            {
                rivers = new byte[N * N];
                tracks = new byte[N * N];
                twigs = new byte[N * N];
                if (river != null)
                    for (int i = 0; i + 1 < river.Length; i++)
                        Stroke(rivers, Px(river[i].x), Px(river[i].z), Px(river[i + 1].x), Px(river[i + 1].z), Math.Max(3.2f, river[i].w * 0.55f), 1f);
                if (paths == null) return;
                foreach (IslandData.PathLine p in paths)
                {
                    if (p == null || p.points == null) continue;
                    float walked = 0f;
                    for (int i = 0; i + 1 < p.points.Count; i++)
                    {
                        float ax = Px(p.points[i].x), ay = Px(p.points[i].z), bx = Px(p.points[i + 1].x), by = Px(p.points[i + 1].z);
                        float length = Root((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                        int n = Math.Max(1, (int)length);
                        for (int k = 0; k < n; k++)
                        {
                            float t0 = (float)k / n, t1 = (k + 1f) / n;
                            if (walked % 7.4f < 4.2f) Stroke(tracks, ax + (bx - ax) * t0, ay + (by - ay) * t0, ax + (bx - ax) * t1, ay + (by - ay) * t1, 1.7f, 1f);
                            walked += length / n;
                        }
                    }
                }
            }

            static float Patch(Vector3 c, float inner, float outer, float wx, float wz, float n1, float n2)
            {
                float dx = wx - c.x + (n1 - 0.5f) * 26f, dz = wz - c.z + (n2 - 0.5f) * 26f;
                return 1f - Smooth(inner, outer, Root(dx * dx + dz * dz));
            }

            /// <summary>All washes of one spot, from the bare parchment up.</summary>
            void Dab(int x, int z)
            {
                int i = z * N + x;
                float n1 = Cloud(x, z, 60f, 21, 4), n2 = Cloud(x, z, 60f, 22, 4), n3 = Cloud(x, z, 18f, 23, 3);
                float fibre = Noise(x / 2.2f, z / 2.2f, 5) * 0.6f + Noise(x / 1.1f, z / 1.1f, 6) * 0.4f, big = Cloud(x, z, 260f, 31, 4);
                float edge = Math.Min(Math.Min(x, N - 1 - x), Math.Min(z, N - 1 - z)) + (n1 - 0.5f) * 60f;
                float tone = 1f - 0.09f * (big - 0.5f), speck = 0.030f * (fibre - 0.5f), age = (1f - Smooth(0f, 70f, edge)) * 0.38f;
                Pigment c;
                c.R = (s_Parchment.R * tone - speck) * (1f - (1f - s_Edge.R) * age);
                c.G = (s_Parchment.G * tone - speck) * (1f - (1f - s_Edge.G) * age);
                c.B = (s_Parchment.B * tone - speck) * (1f - (1f - s_Edge.B) * age);
                Pigment grain;
                grain.R = c.R / s_Parchment.R;
                grain.G = c.G / s_Parchment.G;
                grain.B = c.B / s_Parchment.B;
                byte kind = land[i];
                float metres = shore[i] * Cell;
                if (kind == 0) Sea(ref c, metres, x, z, n1, n2, n3);
                else Ground(ref c, grain, i, x, z, kind == 2, n1, n2, n3, fibre);
                // the pen goes round every shore
                float pen = kind == 2 ? 0f : Clip(1.05f + (n3 - 0.5f) - metres / 0.95f);
                if (pen > 0f) c.Wash(s_Ink, pen * 0.88f);
                if (kind == 2) c.Wash(s_Ink, Clip(1f - Abs(shore[i] - 0.6f) / 1.1f) * 0.62f);
                if (kind == 1 && tracks[i] > 0) c.Wash(s_Path, tracks[i] / 255f * 0.8f);
                float last = 255f * (1f + 0.05f * (fibre - 0.5f));
                sheet[i * 4] = (byte)(Clip(c.R * last / 255f) * 255f + 0.5f);
                sheet[i * 4 + 1] = (byte)(Clip(c.G * last / 255f) * 255f + 0.5f);
                sheet[i * 4 + 2] = (byte)(Clip(c.B * last / 255f) * 255f + 0.5f);
                sheet[i * 4 + 3] = 255;
            }

            static void Sea(ref Pigment c, float d, int x, int z, float n1, float n2, float n3)
            {
                c.Wash(s_Sea, (1f - Smooth(0f, 96f, d + (n1 - 0.5f) * 70f)) * (0.62f + 0.5f * (n3 - 0.5f)));
                c.Wash(s_Shallow, (1f - Smooth(0f, 26f, d + (n2 - 0.5f) * 14f)) * 0.55f);
                c.Wash(s_Shore, (1f - Smooth(0f, 5f, d)) * 0.45f);
                // four lines of ripples that the pen lost now and then
                for (int k = 0; k < 4; k++)
                {
                    float at = k == 0 ? 6f : k == 1 ? 12.5f : k == 2 ? 20.5f : 30.5f, a = k == 0 ? 0.42f : k == 1 ? 0.30f : k == 2 ? 0.20f : 0.12f;
                    float line = Clip(1.15f - Abs(d + (n3 - 0.5f) * 2.2f - at) / 0.85f);
                    if (line > 0f) c.Wash(s_WaterInk, line * a * Smooth(0.30f, 0.46f, Cloud(x, z, 26f, 50 + k, 2)));
                }
            }

            void Ground(ref Pigment c, in Pigment grain, int i, int x, int z, bool isLake, float n1, float n2, float n3, float fibre)
            {
                float wx = x * Cell - 384f, wz = z * Cell - 384f;
                float wood = Half(forest, x, z);
                c.Wash(s_Meadow, 0.90f * (0.80f + 0.55f * (n1 - 0.5f) + 0.30f * (n3 - 0.5f) + 0.12f * (fibre - 0.5f)));
                c.Wash(s_Dry, Clip(1f - wood * 1.5f) * Smooth(0.50f, 0.72f, n2) * 0.50f);
                c.Wash(s_Forest, Smooth(0.18f, 0.62f, wood + (n2 - 0.5f) * 0.7f) * (0.84f + 0.7f * (n3 - 0.5f)));
                float a = Patch(cherry, 26f, 66f, wx, wz, n1, n2);
                c.Lift(s_CherryPaper, grain, a * 0.85f);
                c.Wash(s_Cherry, a * (0.90f + 0.6f * (n3 - 0.5f)));
                a = Patch(lavender, 8f, 30f, wx, wz, n1, n2);
                c.Lift(s_LavenderPaper, grain, a * 0.8f);
                c.Wash(s_Lavender, a * 0.95f);
                c.Wash(s_Wheat, Patch(wheat, 14f, 38f, wx, wz, n1, n2) * 0.6f);
                c.Wash(s_Village, Patch(plaza, 16f, 50f, wx, wz, n1, n2) * 0.55f);
                c.Lift(s_Sand, grain, Half(sand, x, z) * 0.85f);
                c.Lift(s_Snow, grain, Half(snow, x, z) * 0.92f);
                // hills, lit from the north-west
                float h = soft[i];
                float gx = (soft[x < N - 1 ? i + 1 : i] - soft[x > 0 ? i - 1 : i]) / (2f * Cell), gz = (soft[z < N - 1 ? i + N : i] - soft[z > 0 ? i - N : i]) / (2f * Cell);
                float sun = (gz - gx) * 0.62f, slope = Root(gx * gx + gz * gz);
                c.Wash(s_Shade, Math.Min(Math.Max(-sun - 0.04f, 0f) * 0.85f, 0.8f) * (0.85f + 0.4f * (n3 - 0.5f)));
                c.Lift(s_Light, grain, Math.Min(Clip(sun - 0.04f) * 0.35f, 0.35f));
                c.Wash(s_Rock, Smooth(0.7f, 1.25f, slope) * 0.55f);
                if (h > 8f)
                {
                    float f = h / 20f, off = Abs(f - (float)Math.Round(f)) * 20f / Math.Max(slope, 0.05f);
                    c.Wash(s_Contour, Clip(1.1f - off / 0.75f) * 0.20f * Smooth(0.35f, 0.5f, n3));
                }
                if (isLake)
                {
                    c.Lift(s_LakePaper, grain, 1f);
                    c.Wash(s_Lake, (1f - Smooth(0f, 16f, shore[i] * Cell + (n3 - 0.5f) * 8f)) * 0.8f);
                    return;
                }
                float wet = rivers[i] / 255f, round = 0f;
                if (x > 0 && z > 0 && x < N - 1 && z < N - 1)
                    for (int v = -N; v <= N; v += N) round += rivers[i + v - 1] + rivers[i + v] + rivers[i + v + 1];
                round /= 9f * 255f;
                if (wet > 0f) c.Lift(s_River, grain, wet);
                if (round > 0f) c.Wash(s_WaterInk, Clip((round - wet * 0.98f) * 1.6f) * 0.5f);
            }

            // ---- little trees, back to front
            void Trees()
            {
                const int gap = 15;
                for (int j = N - gap; j >= 0; j -= gap)
                    for (int i = 0; i < N - gap; i += gap)
                    {
                        float x = i + Next() * gap, y = j + Next() * gap * 0.9f, chance = Next();
                        int ix = (int)x, iy = (int)y, k = iy * N + ix;
                        if (ix < 8 || iy < 8 || ix > N - 9 || iy > N - 13 || land[k] != 1 || Near(ix, iy)) continue;
                        float gx = (soft[k + 1] - soft[k - 1]) / (2f * Cell), gz = (soft[k + N] - soft[k - N]) / (2f * Cell), h = soft[k];
                        if (Half(forest, ix, iy) > 0.45f) { if (chance < 0.75f) Leafy(x, y, 0.85f + 0.35f * Next()); }
                        else if (h > 34f && h < 88f && iy > 560 && gx * gx + gz * gz < 0.9f && chance < 0.5f) Pine(x, y, 0.85f + 0.35f * Next());
                    }
                for (int i = 0; i < twigs.Length; i++)
                {
                    if (twigs[i] == 0) continue;
                    float a = twigs[i] / 255f * 0.85f;
                    sheet[i * 4] = (byte)(sheet[i * 4] * (1f - a * (1f - s_TreeInk.R)));
                    sheet[i * 4 + 1] = (byte)(sheet[i * 4 + 1] * (1f - a * (1f - s_TreeInk.G)));
                    sheet[i * 4 + 2] = (byte)(sheet[i * 4 + 2] * (1f - a * (1f - s_TreeInk.B)));
                }
            }

            bool Near(int x, int y)
            {
                for (int v = -5; v <= 5; v++) for (int u = -5; u <= 5; u++) if (tracks[(y + v) * N + x + u] > 0 || rivers[(y + v) * N + x + u] > 0) return true;
                return false;
            }

            void Blot(int k, in Pigment c, float shade, float a)
            {
                a *= 0.9f;
                sheet[k * 4] = (byte)(sheet[k * 4] * (1f - a) + c.R * shade * a * 255f);
                sheet[k * 4 + 1] = (byte)(sheet[k * 4 + 1] * (1f - a) + c.G * shade * a * 255f);
                sheet[k * 4 + 2] = (byte)(sheet[k * 4 + 2] * (1f - a) + c.B * shade * a * 255f);
                twigs[k] = (byte)(twigs[k] * (1f - a)); // what stands in front covers the lines behind
            }

            void Leafy(float x, float y, float s)
            {
                float r = 4.6f * s, cy = y + 4.2f * s;
                for (int v = (int)(cy - r - 1f); v <= cy + r + 1f; v++)
                    for (int u = (int)(x - r - 1f); u <= x + r + 1f; u++)
                    {
                        float dx = u - x, dy = v - cy, a = Clip(r - Root(dx * dx + dy * dy) + 0.5f);
                        if (a > 0f) Blot(v * N + u, s_Leaf, 1f - 0.22f * Clip(dx / r - dy / r * 0.6f), a);
                    }
                float px = 0f, py = 0f;
                for (int k = 0; k < 9; k++)
                {
                    float t = -0.35f + (float)(Math.PI + 0.7) * k / 8f;
                    float qx = x + (float)Math.Cos(t) * r * (1f + 0.12f * (float)Math.Sin(t * 5f + x)), qy = y + 4f + (float)Math.Sin(t) * 4.2f * s;
                    if (k > 0) Stroke(twigs, px, py, qx, qy, 1.05f, 0.8f);
                    px = qx;
                    py = qy;
                }
                Stroke(twigs, x, y + 1.5f, x, y - 2.2f, 1.1f, 0.8f);
            }

            void Pine(float x, float y, float s)
            {
                float w = 3.6f * s, h = 9f * s;
                for (int v = (int)y; v <= y + h; v++)
                    for (int u = (int)(x - w - 1f); u <= x + w + 1f; u++)
                    {
                        float a = Clip(w * (1f - (v - y) / h) - Abs(u - x) + 0.5f);
                        if (a > 0f && v >= y - 0.5f) Blot(v * N + u, s_Needle, 1f - 0.25f * Clip((u - x) / 3f), a);
                    }
                Stroke(twigs, x - w, y, x, y + h, 1f, 0.75f);
                Stroke(twigs, x, y + h, x + w, y, 1f, 0.75f);
                Stroke(twigs, x - w, y, x + w, y, 0.9f, 0.55f);
                Stroke(twigs, x, y, x, y - 1.8f, 1f, 0.7f);
                Stroke(twigs, x + 0.8f, y + 6f * s, x + 1.9f * s, y + 1f, 0.9f, 0.5f);
            }
        }
    }
}
