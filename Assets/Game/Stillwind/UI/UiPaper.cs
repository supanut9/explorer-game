using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Paper, card and leather, made from noise when the game starts. A worker thread does the painting; until it is
    /// done the sheets are simply plain.</summary>
    static class UiPaper
    {
        const int PageSize = 512, LeatherSize = 256, ShadowSize = 64, FoldSize = 256;

        public static Texture2D Page { get; private set; }
        public static Texture2D Card { get; private set; }
        public static Texture2D Leather { get; private set; }
        /// <summary>White, soft at the edge. Tint it for shadows and lamplight. Slices at 30.</summary>
        public static Texture2D Shadow { get; private set; }
        /// <summary>Darkness without an edge, to lay behind bright words on a bright sky.</summary>
        public static Texture2D Haze { get; private set; }
        /// <summary>White, whole along the upper edge and gone at the lower one: darkens the sky behind a headline without a rim.</summary>
        public static Texture2D Dusk { get; private set; }
        /// <summary>The gutter of an open book, for a left and for a right page: dark at the spine, clear in the middle.</summary>
        public static Texture2D FoldLeft { get; private set; }
        public static Texture2D FoldRight { get; private set; }

        struct Painted { public byte[] Page, Card, Leather; }
        static Task<Painted> s_Work;

        public static void Open()
        {
            if (Page != null) return;
            Page = Plain("Paper", PageSize, UiColor.Paper);
            Card = Plain("Card", PageSize, UiColor.Card);
            Leather = Plain("Leather", LeatherSize, UiColor.Hex(0x6B4530));
            Shadow = Soft();
            Haze = Mist();
            Dusk = Falling();
            FoldLeft = Gutter(false);
            FoldRight = Gutter(true);
            s_Work = Task.Run(() => new Painted
            {
                Page = Sheet(PageSize, 0xF3E9D3, 1f, 40),
                Card = Sheet(PageSize, 0xFBF6EA, 0.6f, 90),
                Leather = Hide(LeatherSize)
            });
        }

        /// <summary>Puts the finished paintings on the sheets. Call it now and then from the main thread.</summary>
        public static void Tick()
        {
            if (s_Work == null || !s_Work.IsCompleted) return;
            Task<Painted> w = s_Work;
            s_Work = null;
            if (w.IsFaulted) { Debug.LogException(w.Exception); return; }
            Painted p = w.Result;
            Fill(Page, p.Page);
            Fill(Card, p.Card);
            Fill(Leather, p.Leather);
        }

        static void Fill(Texture2D t, byte[] pixels)
        {
            if (t == null) return;
            t.SetPixelData(pixels, 0);
            t.Apply(true, true);
        }

        static Texture2D Plain(string name, int size, Color32 c)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Stillwind " + name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels32(px);
            t.Apply(true, false);
            return t;
        }

        internal static Texture2D Small(string name, int width, int height, Color32[] px)
        {
            var t = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Stillwind " + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        static Texture2D Soft()
        {
            var px = new Color32[ShadowSize * ShadowSize];
            const float half = ShadowSize * 0.5f, reach = 28f;
            for (int y = 0; y < ShadowSize; y++)
                for (int x = 0; x < ShadowSize; x++)
                {
                    // distance to the middle block, turned into a falloff without a visible rim
                    float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - reach), 0f), dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - reach), 0f);
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / (reach - 1f));
                    a = a * a * (3f - 2f * a);
                    px[y * ShadowSize + x] = new Color32(255, 255, 255, (byte)(a * a * 255f + 0.5f));
                }
            return Small("Shadow", ShadowSize, ShadowSize, px);
        }

        static Texture2D Mist()
        {
            const int n = 96;
            var px = new Color32[n * n];
            float rim = Mathf.Exp(-4.2f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Max(0f, (Mathf.Exp(-4.2f * (u * u + v * v)) - rim) / (1f - rim));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f + 0.5f));
                }
            return Small("Haze", n, n, px);
        }

        static Texture2D Falling()
        {
            const int n = 64;
            var px = new Color32[4 * n];
            for (int y = 0; y < n; y++)
            {
                float v = (y + 0.5f) / n;
                var c = new Color32(255, 255, 255, (byte)(v * v * (3f - 2f * v) * 255f + 0.5f));
                for (int x = 0; x < 4; x++) px[y * 4 + x] = c;
            }
            return Small("Dusk", 4, n, px);
        }

        static Texture2D Gutter(bool mirrored)
        {
            var px = new Color32[FoldSize * 4];
            for (int x = 0; x < FoldSize; x++)
            {
                float u = (x + 0.5f) / FoldSize;
                float a = 0.10f * (1f - UiEase.Smooth(u / 0.10f)) + 0.12f * UiEase.Smooth((u - 0.70f) / 0.25f) + 0.30f * UiEase.In((u - 0.90f) / 0.10f);
                Color c = UiColor.Veil(new Color(0.30f, 0.19f, 0.11f), a);
                for (int y = 0; y < 4; y++) px[y * FoldSize + (mirrored ? FoldSize - 1 - x : x)] = c;
            }
            return Small("Fold", FoldSize, 4, px);
        }

        // ---- worker thread from here on: plain arrays and arithmetic only

        static float Lattice(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        /// <summary>Smooth noise with px by py cells that repeats at the edges of the sheet.</summary>
        internal static float Noise(float u, float v, int px, int py, int seed)
        {
            float x = u * px, y = v * py;
            int i = (int)x, j = (int)y;
            float fx = x - i, fy = y - j;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int i1 = (i + 1) % px, j1 = (j + 1) % py;
            i %= px; j %= py;
            float a = Lattice(i, j, seed), b = Lattice(i1, j, seed), c = Lattice(i, j1, seed), d = Lattice(i1, j1, seed);
            a += (b - a) * fx;
            c += (d - c) * fx;
            return a + (c - a) * fy;
        }

        static byte[] Sheet(int n, int rgb, float amount, int seed)
        {
            var shade = new float[n * n];
            var warm = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (float)x / n, v = (float)y / n;
                    float blotch = Noise(u, v, 3, 3, seed) * 0.5f + Noise(u, v, 7, 7, seed + 1) * 0.3f + Noise(u, v, 15, 15, seed + 2) * 0.2f;
                    float fibre = Noise(u, v, 16, 220, seed + 3) * 0.5f + Noise(u, v, 150, 20, seed + 4) * 0.5f;
                    float grain = Noise(u, v, 256, 256, seed + 5) * 0.6f + Lattice(x, y, seed + 6) * 0.4f;
                    shade[y * n + x] = 1f - amount * (0.060f * (blotch - 0.5f) + 0.035f * (fibre - 0.5f) + 0.040f * (grain - 0.5f));
                    warm[y * n + x] = 1f - amount * 0.05f * Math.Max(blotch - 0.5f, 0f);
                }
            // a few short hairs pressed into the sheet
            for (int k = 0; k < 70; k++)
            {
                float hx = Lattice(k, 1, seed) * n, hy = Lattice(k, 2, seed) * n, turn = Lattice(k, 3, seed) * 6.283f, length = 2f + Lattice(k, 4, seed) * 7f, dark = Lattice(k, 5, seed);
                for (float t = 0f; t < length; t += 0.5f)
                {
                    int x = ((int)(hx + Math.Cos(turn) * t) + n) % n, y = ((int)(hy + Math.Sin(turn + 0.05f * t) * t) + n) % n;
                    shade[y * n + x] *= 1f - 0.07f * amount * dark;
                }
            }
            float r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            var px = new byte[n * n * 4];
            for (int i = 0; i < shade.Length; i++)
            {
                px[i * 4] = Clip(r * shade[i]);
                px[i * 4 + 1] = Clip(g * shade[i]);
                px[i * 4 + 2] = Clip(b * shade[i] * warm[i]);
                px[i * 4 + 3] = 255;
            }
            return px;
        }

        static byte[] Hide(int n)
        {
            var px = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (float)x / n, v = (float)y / n;
                    float pore = Noise(u, v, 45, 45, 11) * 0.5f + Noise(u, v, 90, 90, 12) * 0.5f, worn = Noise(u, v, 4, 4, 13);
                    float s = 1f + 0.30f * (Math.Abs(pore - 0.5f) * 2f - 0.5f) + 0.18f * (worn - 0.5f);
                    int i = (y * n + x) * 4;
                    px[i] = Clip(107f * s);
                    px[i + 1] = Clip(69f * s);
                    px[i + 2] = Clip(48f * s);
                    px[i + 3] = 255;
                }
            return px;
        }

        static byte Clip(float v) => (byte)Math.Max(0f, Math.Min(255f, v + 0.5f));
    }
}
