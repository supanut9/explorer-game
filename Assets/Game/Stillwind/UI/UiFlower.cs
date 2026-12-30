using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The six-petalled wind flower. Every landmark that wakes gives one petal its colour.</summary>
    sealed class UiFlower : VisualElement
    {
        /// <summary>Clockwise from the top: which landmark each petal belongs to.</summary>
        public static readonly Landmark[] Order = { Landmark.Windmill, Landmark.Lighthouse, Landmark.Sluice, Landmark.SummitBell, Landmark.GiantTree, Landmark.Stones };
        static readonly Color[] s_Wash = { UiColor.Hex(0xEAD9A6), UiColor.Hex(0xF2D27C), UiColor.Hex(0xA5D2CF), UiColor.Hex(0xAEB4D2), UiColor.Hex(0xB9CB8A), UiColor.Hex(0xE3B7A0) };

        readonly float[] open = new float[6];
        readonly bool onDark;

        public UiFlower(string classes, bool onDark, VisualElement parent = null)
        {
            this.onDark = onDark;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
            Ui.Dress(this, classes, parent);
        }

        public static string Id(Landmark l)
        {
            switch (l)
            {
                case Landmark.Windmill: return "windmill";
                case Landmark.Stones: return "stones";
                case Landmark.Sluice: return "sluice";
                case Landmark.GiantTree: return "giant_tree";
                case Landmark.Lighthouse: return "lighthouse";
                default: return "summit";
            }
        }

        public static int PetalOf(string id)
        {
            for (int i = 0; i < 6; i++) if (Id(Order[i]) == id) return i;
            return -1;
        }

        public static Color Wash(int petal) => s_Wash[petal];

        /// <summary>0 an outline, 1 fully coloured.</summary>
        public void Open(int petal, float amount)
        {
            if (petal < 0 || Mathf.Abs(open[petal] - amount) < 0.002f) return;
            open[petal] = amount;
            MarkDirtyRepaint();
        }

        /// <summary>Shows what is awake. One petal may be left out so that it can bloom on its own.</summary>
        public void Recall(int except = -1) { for (int i = 0; i < 6; i++) Open(i, Progress.IsAwake(Order[i]) && i != except ? 1f : 0f); }

        /// <summary>The outline of a petal pointing up, 236 units long, around the flower's heart.</summary>
        public static void Petal(Painter2D p, Vector2 heart, float scale, float degrees, float grow, Vector2 shift)
        {
            float c = Mathf.Cos(degrees * Mathf.Deg2Rad) * scale, s = Mathf.Sin(degrees * Mathf.Deg2Rad) * scale;
            Vector2 At(float x, float y) { x *= grow; y = -46f + (y + 46f) * grow; return new Vector2(heart.x + shift.x + x * c - y * s, heart.y + shift.y + x * s + y * c); }
            p.BeginPath();
            p.MoveTo(At(0f, -46f));
            p.BezierCurveTo(At(30f, -70f), At(74f, -120f), At(62f, -178f));
            p.BezierCurveTo(At(54f, -214f), At(24f, -230f), At(0f, -236f));
            p.BezierCurveTo(At(-24f, -230f), At(-54f, -214f), At(-62f, -178f));
            p.BezierCurveTo(At(-74f, -120f), At(-30f, -70f), At(0f, -46f));
            p.ClosePath();
        }

        void Paint(MeshGenerationContext c)
        {
            Rect r = contentRect;
            float scale = Mathf.Min(r.width, r.height) / 484f;
            if (scale <= 0.01f) return;
            Painter2D p = c.painter2D;
            Vector2 heart = r.center;
            for (int i = 0; i < 6; i++)
            {
                if (open[i] > 0.01f)
                {
                    p.fillColor = onDark ? Color.Lerp(s_Wash[i], UiColor.Cream, 0.25f) : s_Wash[i];
                    Petal(p, heart, scale, i * 60f, UiEase.Settle(open[i]), Vector2.zero);
                    p.Fill();
                }
                UiInk.Pen(p, onDark ? UiColor.Cream : open[i] > 0.5f ? UiColor.Ink : UiColor.PencilFaint, Mathf.Max(7f * scale, 1.4f));
                Petal(p, heart, scale, i * 60f, 1f, Vector2.zero);
                p.Stroke();
            }
            p.fillColor = onDark ? UiColor.Cream : UiColor.Mustard;
            UiInk.Dot(p, heart, 22f * scale);
        }
    }
}
