using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The word "Stillwind", lettered by hand with a broad pen. It writes itself letter by letter, then every gust on
    /// the island passes through it, and at the end the wind carries it off.</summary>
    sealed class UiLettering : VisualElement
    {
        // Pen strokes as x y pressure, letter by letter. The x-height is 100, y points up.
        sealed class Letter
        {
            public readonly float X;
            public readonly Vector3[][] Strokes;
            public readonly float[] Lengths;
            public float Length, Width;
            /// <summary>The letter together with its soft edge.</summary>
            public readonly Rect Around;
            Texture2D edge;

            public Letter(float x, string strokes)
            {
                X = x;
                string[] parts = strokes.Split(';');
                Strokes = new Vector3[parts.Length][];
                Lengths = new float[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    string[] w = parts[i].Trim().Split(' ');
                    var raw = new Vector3[w.Length / 3];
                    for (int k = 0; k < raw.Length; k++) raw[k] = new Vector3(Number(w[k * 3]), Number(w[k * 3 + 1]), Number(w[k * 3 + 2]));
                    Vector3[] s = Strokes[i] = Flow(raw);
                    for (int k = 0; k < s.Length; k++)
                    {
                        s[k] = new Vector3(s[k].x + s[k].y * Slant + x, -s[k].y, s[k].z);
                        if (k > 0) Lengths[i] += Vector2.Distance(s[k], s[k - 1]);
                        Width = Mathf.Max(Width, s[k].x - x);
                    }
                    Length += Lengths[i];
                }
                Vector2 low = Strokes[0][0], high = low;
                foreach (Vector3[] s in Strokes) foreach (Vector3 q in s) { low = Vector2.Min(low, q); high = Vector2.Max(high, q); }
                Around = Rect.MinMaxRect(low.x - EdgeReach, low.y - EdgeReach, high.x + EdgeReach, high.y + EdgeReach);
            }

            /// <summary>The soft edge that keeps the letter apart from a bright cloud: narrower where the pen was light, and gone at the rim of the picture.</summary>
            public Texture2D Edge { get { if (edge == null) edge = Soften(); return edge; } }

            Texture2D Soften()
            {
                int w = Mathf.CeilToInt(Around.width / EdgeGrain), h = Mathf.CeilToInt(Around.height / EdgeGrain);
                float dx = Around.width / w, dy = Around.height / h;
                var far = new float[w * h];
                for (int i = 0; i < far.Length; i++) far[i] = EdgeReach;
                foreach (Vector3[] s in Strokes)
                    for (int k = 1; k < s.Length; k++)
                    {
                        Vector2 a = s[k - 1], b = s[k], way = b - a, low = Vector2.Min(a, b) - Around.min, high = Vector2.Max(a, b) - Around.min;
                        int x0 = Mathf.Max((int)((low.x - EdgeReach) / dx), 0), x1 = Mathf.Min((int)((high.x + EdgeReach) / dx), w - 1);
                        int y0 = Mathf.Max((int)((low.y - EdgeReach) / dy), 0), y1 = Mathf.Min((int)((high.y + EdgeReach) / dy), h - 1);
                        for (int y = y0; y <= y1; y++)
                            for (int x = x0; x <= x1; x++)
                            {
                                Vector2 p = Around.min + new Vector2((x + 0.5f) * dx, (y + 0.5f) * dy) - a;
                                float t = Mathf.Clamp01(Vector2.Dot(p, way) / Mathf.Max(way.sqrMagnitude, 0.0001f));
                                float d = (p - way * t).magnitude + (1f - Mathf.Lerp(s[k - 1].z, s[k].z, t)) * 6f;
                                int i = (h - 1 - y) * w + x; // a picture begins at its lower edge
                                if (d < far[i]) far[i] = d;
                            }
                    }
                var px = new Color32[w * h];
                for (int i = 0; i < px.Length; i++)
                {
                    float t = Mathf.Clamp01(1f - far[i] / EdgeReach);
                    px[i] = new Color32(255, 255, 255, (byte)(t * t * (3f - 2f * t) * 255f + 0.5f));
                }
                return UiPaper.Small("Letter edge", w, h, px);
            }

            static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        }

        const float Slant = 0.16f, PenWidth = 15.5f, PenAngle = 38f * Mathf.Deg2Rad;
        const float InkSpeed = 1050f, LetterGap = 0.13f;
        const float EdgeReach = 34f, EdgeGrain = 4f, EdgeDark = 0.20f;
        // The box that holds the finished word, in lettering units.
        const float Left = -42f, Top = -262f, Right = 792f, Bottom = 24f;
        public const float Aspect = (Right - Left) / (Bottom - Top);

        static Letter[] s_Word;

        readonly VisualElement[] glyphs, edges;
        readonly float[] parts, starts;
        float age = -1f, gone = -1f, gustAt = 7f, scale;
        /// <summary>True when the last stroke is dry.</summary>
        public bool Written { get; private set; }

        public UiLettering()
        {
            if (s_Word == null) s_Word = Word();
            pickingMode = PickingMode.Ignore;
            glyphs = new VisualElement[s_Word.Length];
            edges = new VisualElement[s_Word.Length];
            for (int i = 0; i < edges.Length; i++) // all of them below all the letters
            {
                VisualElement e = edges[i] = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                e.style.position = Position.Absolute;
                e.style.backgroundImage = s_Word[i].Edge;
                e.style.unityBackgroundImageTintColor = UiColor.Veil(UiColor.Shade, EdgeDark);
                e.style.opacity = 0f;
                Add(e);
            }
            parts = new float[s_Word.Length];
            starts = new float[s_Word.Length];
            float t = 0f;
            for (int i = 0; i < s_Word.Length; i++)
            {
                int k = i;
                var g = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                g.style.position = Position.Absolute;
                g.style.left = g.style.top = g.style.right = g.style.bottom = 0f;
                g.generateVisualContent += c => Paint(c, k);
                glyphs[i] = g;
                Add(g);
                starts[i] = t;
                t += LetterGap + Mathf.Min(s_Word[i].Length / InkSpeed * 0.42f, 0.42f);
            }
            RegisterCallback<GeometryChangedEvent>(Fit);
        }

        void Fit(GeometryChangedEvent e)
        {
            scale = e.newRect.width / (Right - Left);
            for (int i = 0; i < glyphs.Length; i++)
            {
                Letter l = s_Word[i];
                float foot = l.X + l.Width * 0.4f;
                glyphs[i].style.transformOrigin = new TransformOrigin((foot - Left) * scale, -Top * scale);
                Rect r = l.Around;
                Ui.Place(edges[i], (r.x - Left) * scale, (r.y - Top) * scale, r.width * scale, r.height * scale);
                edges[i].style.transformOrigin = new TransformOrigin((foot - r.x) * scale, -r.y * scale);
                glyphs[i].MarkDirtyRepaint();
            }
        }

        /// <summary>Starts writing on a blank sky.</summary>
        public void Write()
        {
            age = 0f;
            gone = -1f;
            gustAt = 7f;
            Written = false;
            for (int i = 0; i < glyphs.Length; i++)
            {
                parts[i] = 0f;
                glyphs[i].style.opacity = 1f;
                Ui.Move(glyphs[i], 0f, 0f);
                Ui.Turn(glyphs[i], 0f);
                glyphs[i].MarkDirtyRepaint();
                edges[i].style.opacity = 0f;
                Ui.Move(edges[i], 0f, 0f);
                Ui.Turn(edges[i], 0f);
            }
        }

        /// <summary>Somebody cannot wait: the last strokes come at once.</summary>
        public void Hurry() { if (age >= 0f) age = Mathf.Max(age, starts[starts.Length - 1]); }

        /// <summary>Lets the wind take the letters.</summary>
        public void Release() { if (gone < 0f) gone = 0f; }

        public void Tick(float dt)
        {
            if (age < 0f) return;
            age += dt;
            if (gone >= 0f) gone += dt;
            if (age > gustAt + 4f) gustAt = age + 5f + UiEase.Rand((int)(age * 10f)) * 6f;
            bool done = true;
            float wind = 0.75f + Mathf.Clamp(Wind.Strength, 0.2f, 1.2f);
            for (int i = 0; i < glyphs.Length; i++)
            {
                float want = Mathf.Clamp01((age - starts[i]) * InkSpeed / s_Word[i].Length);
                if (want < 1f) done = false;
                if (want != parts[i])
                {
                    parts[i] = want;
                    glyphs[i].MarkDirtyRepaint();
                    edges[i].style.opacity = want;
                }
                if (want <= 0f) continue;
                // a slow breath, plus a gust that runs through the word from left to right
                float dry = UiEase.Smooth((age - starts[i]) * 0.8f);
                float gust = age - gustAt - i * 0.11f;
                gust = gust > 0f && gust < 2.6f ? Mathf.Sin(gust * 1.2083f) * Mathf.Exp(-gust * 0.55f) : 0f;
                float x = Mathf.Sin(age * 0.9f - i * 0.6f) * 1.6f * wind + gust * 9f;
                float y = Mathf.Sin(age * 1.17f - i * 0.75f) * 2.4f * wind - gust * 13f;
                float turn = Mathf.Sin(age * 1.05f - i * 0.6f) * 0.75f * wind + gust * 5f;
                float seen = 1f;
                if (gone >= 0f)
                {
                    float g = Mathf.Max(gone - i * 0.055f, 0f);
                    x += g * g * 900f;
                    y -= g * g * (260f + 160f * UiEase.Rand(i)) + Mathf.Sin(g * 7f + i) * 16f * Mathf.Min(g * 3f, 1f);
                    turn += g * g * (70f + 60f * UiEase.Rand(i + 20));
                    seen = 1f - UiEase.Smooth((g - 0.25f) / 0.75f);
                }
                Ui.Move(glyphs[i], x * dry, y * dry);
                Ui.Turn(glyphs[i], turn * dry);
                Ui.Move(edges[i], x * dry, y * dry);
                Ui.Turn(edges[i], turn * dry);
                if (gone >= 0f) { glyphs[i].style.opacity = seen; edges[i].style.opacity = seen * want; }
            }
            Written = done;
        }

        void Paint(MeshGenerationContext c, int index)
        {
            float part = parts[index];
            if (part <= 0f || scale <= 0f) return;
            Painter2D p = c.painter2D;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            Letter l = s_Word[index];
            // shadow first, a little lower, so the word reads on a bright sky as well as on dark water
            Lay(p, l, part, new Vector2(2.5f, 5.5f), UiColor.Veil(new Color(0.12f, 0.09f, 0.07f), 0.30f));
            Lay(p, l, part, Vector2.zero, UiColor.Cream);
        }

        void Lay(Painter2D p, Letter l, float part, Vector2 shift, Color colour)
        {
            float left = part * l.Length;
            var nib = new Vector2(Mathf.Cos(PenAngle), -Mathf.Sin(PenAngle)) * (PenWidth * 0.5f);
            p.fillColor = p.strokeColor = colour;
            p.lineWidth = 2.1f * scale;
            for (int s = 0; s < l.Strokes.Length && left > 0f; s++)
            {
                Vector3[] q = l.Strokes[s];
                float go = left;
                left -= l.Lengths[s];
                int n = 1;
                while (n < q.Length && go > 0f) { go -= Vector2.Distance(q[n], q[n - 1]); n++; }
                if (n < 2) continue;
                // the area the nib sweeps: down one side of the stroke and back up the other
                p.BeginPath();
                for (int i = 0; i < n; i++)
                {
                    Vector2 at = On(q[i], shift) - nib * (q[i].z * scale);
                    if (i == 0) p.MoveTo(at); else p.LineTo(at);
                }
                for (int i = n - 1; i >= 0; i--) p.LineTo(On(q[i], shift) + nib * (q[i].z * scale));
                p.ClosePath();
                p.Fill();
                if (shift == Vector2.zero) p.Stroke();
            }
        }

        Vector2 On(Vector3 q, Vector2 shift) => new Vector2((q.x - Left + shift.x) * scale, (q.y - Top + shift.y) * scale);

        /// <summary>A soft curve through the points of a stroke, spaced by the root of their distance so it never overshoots.</summary>
        static Vector3[] Flow(Vector3[] p)
        {
            const int cuts = 9;
            int n = p.Length;
            var q = new Vector3[(n - 1) * cuts + 1];
            for (int i = 0; i < n - 1; i++)
            {
                Vector3 a = p[Mathf.Max(i - 1, 0)], b = p[i], c = p[i + 1], d = p[Mathf.Min(i + 2, n - 1)];
                float t1 = Knot(a, b), t2 = t1 + Knot(b, c), t3 = t2 + Knot(c, d);
                for (int k = 0; k < cuts; k++)
                {
                    float t = t1 + (t2 - t1) * k / cuts;
                    Vector3 ab = Mix(a, b, 0f, t1, t), bc = Mix(b, c, t1, t2, t), cd = Mix(c, d, t2, t3, t);
                    q[i * cuts + k] = Mix(Mix(ab, bc, 0f, t2, t), Mix(bc, cd, t1, t3, t), t1, t2, t);
                }
            }
            q[(n - 1) * cuts] = p[n - 1];
            return q;
        }

        static float Knot(Vector3 a, Vector3 b) => Mathf.Max(Mathf.Sqrt(Vector2.Distance(a, b)), 0.0001f);
        static Vector3 Mix(Vector3 a, Vector3 b, float ta, float tb, float t) => tb - ta < 0.000001f ? a : a + (b - a) * ((t - ta) / (tb - ta));

        static Letter[] Word() => new[]
        {
            new Letter(0f, "108 150 0.1 122 166 0.45 122 190 0.85 96 206 1 62 203 1 34 184 1 30 152 1 54 124 1.1 88 97 1.15 103 60 1.08 88 20 1 46 -3 1 2 4 0.95 -28 28 0.7 -32 54 0.35 -20 66 0.08"),
            new Letter(146f, "27 150 0.1 23 134 0.8 19 100 1 15 56 1 14 22 1 22 4 1 38 4 0.8 52 16 0.45 62 28 0.08; -30 92 0.08 -12 99 0.6 12 100 0.95 36 99 0.85 62 104 0.45 84 114 0.08"),
            new Letter(212f, "-12 70 0.06 0 86 0.4 10 97 0.8 13 88 1 10 50 1 10 18 1 20 3 1 33 7 0.7 44 20 0.35 50 28 0.06; 17 146 1 21 140 1.02 25 134 1"),
            new Letter(262f, "-14 34 0.06 2 70 0.35 20 122 0.5 35 174 0.6 31 202 0.7 17 188 0.9 11 140 1 8 60 1 9 18 1 20 3 1 33 7 0.7 44 20 0.35 50 28 0.06"),
            new Letter(312f, "-14 34 0.06 2 70 0.35 21 126 0.5 38 184 0.6 34 213 0.7 19 198 0.9 12 146 1 8 60 1 9 18 1 20 3 1 33 7 0.7 44 20 0.35 50 28 0.06"),
            new Letter(364f, "-12 70 0.06 0 86 0.4 9 97 0.8 12 86 1 8 42 1 13 9 1 30 3 0.9 50 30 0.6 60 70 0.6 65 97 0.75 62 60 1 61 20 1 74 3 1 94 22 0.75 106 62 0.7 103 92 0.7 96 101 0.45 106 96 0.3 122 94 0.06"),
            new Letter(494f, "-12 70 0.06 0 86 0.4 10 97 0.8 13 88 1 10 50 1 10 18 1 20 3 1 33 7 0.7 44 20 0.35 50 28 0.06; 17 146 1 21 140 1.02 25 134 1"),
            new Letter(546f, "-12 70 0.06 0 86 0.4 9 97 0.8 12 86 1 8 44 1 4 2 0.95; 5 22 0.1 16 62 0.45 34 90 0.75 52 98 0.95 63 84 1 60 50 1 58 18 1 68 3 1 81 7 0.7 92 20 0.35 98 28 0.06"),
            new Letter(650f, "72 82 0.5 50 99 0.9 20 86 1 2 46 1 8 10 1 28 2 0.9 52 28 0.6 70 72 0.6; 70 12 0.9 67 44 1 76 100 1 86 150 1 80 196 1 46 226 1 -20 236 0.95 -100 222 0.75 -172 204 0.55 -226 206 0.45 -246 226 0.4 -230 242 0.35 -212 232 0.08; 70 60 0.9 67 30 1 70 8 1 80 2 1 94 9 0.7 108 24 0.35 116 34 0.06"),
        };
    }
}
