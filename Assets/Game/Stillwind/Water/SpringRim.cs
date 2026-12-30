using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The stone rim of the hot spring. The water reaches under it, so its round edge never shows between the boulders: flat stones
    /// side by side, a few centimetres higher than the water, dark where it laps at them. Under the deck they stay below the planks.
    /// Origin in the middle of the pool at the water's level, the deck toward +Z.</summary>
    static class SpringRim
    {
        const float Ground = -0.55f, Round = Mathf.PI * 2f;

        struct Stone { public float From, High, Wide, In, Tint, Lean; }

        /// <summary>Dry on top and outside, wet inside, moss. The dry stone is the one the boulders around the pool are made of.</summary>
        public static Material[] Looks(HotSpring bath)
        {
            Material dry = null;
            if (bath != null)
                foreach (var r in bath.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name == "rock") dry = m;
            return new[] { dry != null ? dry : ThingShapes.Paint("stone"), ThingShapes.Paint("stone_dark"), ThingShapes.Paint("moss") };
        }

        public static Mesh Build()
        {
            var dice = new System.Random(41);
            float Roll(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
            var stones = new List<Stone>();
            for (float a = 0f; a < Round - 0.14f; a += Roll(0.17f, 0.34f))
                stones.Add(new Stone { From = a, High = Roll(0.042f, 0.080f), Wide = Roll(0.17f, 0.35f), In = Roll(-0.03f, 0.03f), Tint = Roll(0.32f, 0.75f), Lean = Roll(-0.012f, 0.012f) });

            // cuts across the rim: close together where two stones meet and where it dives under the deck
            var cuts = new List<float> { Round };
            for (int i = 0; i < stones.Count; i++)
            {
                float from = stones[i].From, to = i + 1 < stones.Count ? stones[i + 1].From : Round;
                foreach (float t in s_Along) cuts.Add(Mathf.Lerp(from, to, t));
            }
            foreach (float a in s_Deck) { cuts.Add(a); cuts.Add(Round - a); }
            cuts.Sort();

            var at = new List<Vector3>();
            var uv = new List<Vector2>();
            var paint = new List<Color>();
            var parts = new[] { new List<int>(), new List<int>(), new List<int>() };
            var row = new Vector4[10]; // metres from the middle, height, shade, worn edge
            foreach (float a in cuts)
            {
                Rim(stones, a, out float inside, out float outside, out float high, out float tint, out float joint);
                row[0] = new Vector4(inside - 0.06f, -0.32f, 0.35f, 0f);
                row[1] = new Vector4(inside - 0.01f, Mathf.Min(-0.04f, high - 0.05f), 0.45f, 0f);
                row[2] = new Vector4(inside + 0.006f, Mathf.Min(0.008f, high - 0.03f), 0.5f, 0f);
                row[3] = new Vector4(inside + 0.022f, high > 0f ? high * 0.6f : high - 0.016f, 0.74f, 0.2f);
                row[4] = new Vector4(inside + 0.055f, high - 0.004f, 0.95f, 0.7f);
                row[5] = new Vector4(Mathf.Lerp(inside, outside, 0.55f), high + 0.006f, 1f, 0.15f);
                row[6] = new Vector4(outside - 0.045f, high - 0.006f, 1f, 0.7f);
                row[7] = new Vector4(outside + 0.004f, high - 0.055f, 0.96f, 0.2f);
                row[8] = new Vector4(outside + 0.05f, Mathf.Lerp(high, Ground, 0.5f), 0.85f, 0.1f);
                row[9] = new Vector4(outside + 0.11f, Ground - 0.28f, 0.5f, 0f);
                float along = 0f, sin = Mathf.Sin(a), cos = Mathf.Cos(a);
                for (int j = 0; j < row.Length; j++)
                {
                    if (j > 0) along += new Vector2(row[j].x - row[j - 1].x, row[j].y - row[j - 1].y).magnitude;
                    at.Add(new Vector3(sin * row[j].x, row[j].y, cos * row[j].x));
                    uv.Add(new Vector2(a * 3.6f, along));
                    paint.Add(new Color(row[j].z * (1f - 0.45f * joint), tint, row[j].w * (1f - joint), 0f));
                }
            }
            for (int i = 0; i + 1 < cuts.Count; i++)
            for (int j = 0; j + 1 < row.Length; j++)
            {
                int k = i * row.Length + j, next = k + row.Length;
                var t = parts[j < 3 ? 1 : 0]; // wet inside, dry on top and outside
                t.Add(k); t.Add(k + 1); t.Add(next);
                t.Add(next); t.Add(k + 1); t.Add(next + 1);
            }

            const int lobes = 9;
            foreach (float a in s_Moss)
            {
                Rim(stones, a, out float inside, out float outside, out float high, out _, out _);
                // longer than wide, so that it stays on top of the stone
                float size = Roll(0.12f, 0.22f), broad = Mathf.Min(size, (outside - inside) * 0.42f), thick = Roll(0.018f, 0.030f), r = Mathf.Lerp(inside, outside, 0.54f), hue = Roll(0.3f, 0.7f);
                float sin = Mathf.Sin(a), cos = Mathf.Cos(a);
                var middle = new Vector3(Mathf.Sin(a) * r, high, Mathf.Cos(a) * r);
                int top = at.Count;
                void Add(float x, float y, float z) { at.Add(middle + new Vector3(x * cos + z * sin, y, z * cos - x * sin)); uv.Add(new Vector2(x, z)); paint.Add(new Color(y > 0f ? 1f : 0.6f, hue, 0.2f, 0f)); }
                Add(0f, thick, 0f);
                for (int i = 0; i < lobes; i++)
                {
                    float w = Round * i / lobes, wide = Roll(0.72f, 1.12f);
                    Add(Mathf.Sin(w) * wide * size * 0.74f, thick * 0.74f, Mathf.Cos(w) * wide * broad * 0.74f);
                    Add(Mathf.Sin(w) * wide * size, -0.022f, Mathf.Cos(w) * wide * broad);
                }
                for (int i = 0; i < lobes; i++)
                {
                    int k = top + 1 + i * 2, next = top + 1 + (i + 1) % lobes * 2;
                    var t = parts[2];
                    t.Add(top); t.Add(k); t.Add(next);
                    t.Add(k); t.Add(k + 1); t.Add(next);
                    t.Add(next); t.Add(k + 1); t.Add(next + 1);
                }
            }

            var mesh = new Mesh { name = "Hot spring rim", subMeshCount = parts.Length };
            mesh.SetVertices(at);
            mesh.SetUVs(0, uv);
            mesh.SetColors(paint);
            for (int i = 0; i < parts.Length; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static readonly float[] s_Along = { 0f, 0.07f, 0.2f, 0.4f, 0.6f, 0.8f, 0.93f }, s_Deck = { 0.445f, 0.471f, 0.497f }, s_Moss = { 0.62f, 1.18f, 1.93f, 2.74f, 3.42f, 4.31f, 5.08f, 5.7f };

        // What the rim looks like in one direction. joint: 1 right between two stones, 0 on a stone.
        static void Rim(List<Stone> stones, float a, out float inside, out float outside, out float high, out float tint, out float joint)
        {
            int n = stones.Count, i = n - 1;
            while (i > 0 && stones[i].From > a) i--;
            float from = stones[i].From, to = i + 1 < n ? stones[i + 1].From : Round, t = Mathf.Clamp01((a - from) / (to - from));
            float far = Mathf.Min(t, 1f - t) * (to - from) * 3.6f;
            joint = Mathf.Exp(-far * far / 0.0025f);
            Stone s = stones[i], o = stones[(t < 0.5f ? i + n - 1 : i + 1) % n];
            float mix = 0.5f * joint, wave = 0.5f * Mathf.Sin(a * 5f + 1f) + 0.35f * Mathf.Sin(a * 11f + 2.1f) + 0.25f * Mathf.Sin(a * 17f + 0.4f);
            inside = 3.465f + Mathf.Lerp(s.In, o.In, mix) + 0.042f * wave + 0.03f * joint;
            outside = Mathf.Max(inside + Mathf.Lerp(s.Wide, o.Wide, mix), 3.74f) - 0.02f * joint;
            high = Mathf.Lerp(s.High, o.High, mix) + s.Lean * (t * 2f - 1f) * (1f - joint) - 0.030f * joint;
            tint = Mathf.Lerp(s.Tint, o.Tint, mix);
            float open = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s_Deck[0], s_Deck[2], Mathf.Min(a, Round - a)));
            high = Mathf.Lerp(-0.097f, high, open); // the planks lie right above
        }
    }
}
