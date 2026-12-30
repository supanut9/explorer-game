using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>A paper luggage tag that hangs on a thread and moves in the wind. The chosen one is lighter, larger and underlined
    /// by hand.</summary>
    sealed class HangingTag : UiItem
    {
        const float Thread = 24f, Sheet = 80f;

        readonly UiDrawing paper;
        readonly Label words;
        readonly int seed;
        UiMove lit, drop;
        UiSpring swing;
        float painted = -1f, delay;
        bool there;

        readonly float wide, wideThai;
        public float Width => Lingo.Thai ? wideThai : wide;

        /// <param name="thai">The width for the Thai word, when that is longer.</param>
        public HangingTag(string text, float width, int seed, VisualElement parent, float thai = 0f)
        {
            this.seed = seed;
            wide = width;
            wideThai = Mathf.Max(width, thai);
            usageHints = UsageHints.DynamicTransform;
            Ui.Dress(this, "tag", parent);
            style.height = Thread + Sheet;
            Fit();
            paper = Ui.Dress(new UiDrawing(Paint), "fill", this);
            words = Ui.Text(text, "tag-text", UiFont.Serif, this);
            Ui.Show(this, false);
        }

        public void Hang(float x, float y) { style.left = x; style.top = y; Fit(); }

        void Fit()
        {
            style.width = Width;
            style.marginLeft = -Width * 0.5f;
            paper?.MarkDirtyRepaint();
        }

        public void Write(string text) => words.text = text;

        /// <summary>As if somebody had turned it round.</summary>
        public void Flutter() => swing.V += (seed % 2 == 0 ? 1f : -1f) * (70f + 40f * UiEase.Rand(seed));

        /// <summary>Comes swinging down after a moment.</summary>
        public void Appear(float after)
        {
            delay = after;
            there = true;
            drop.Set(0f);
            swing.X = 16f * (UiEase.Rand(seed) - 0.5f);
            swing.V = seed % 2 == 0 ? 90f : -90f;
        }

        public void Vanish(bool atOnce = false)
        {
            there = false;
            if (atOnce) drop.Set(0f);
        }

        protected override void Light(bool on)
        {
            lit.Go(on ? 1f : 0f, 0.18f);
            if (on) swing.V += seed % 2 == 0 ? 34f : -34f;
        }

        public void Tick(float dt)
        {
            if (there && delay > 0f) { delay -= dt; Ui.Show(this, false); return; }
            drop.Go(there ? 1f : 0f, there ? 0.7f : 0.3f);
            drop.Step(dt);
            Ui.Show(this, drop.Now > 0f);
            if (drop.Now <= 0f) return;
            lit.Step(dt);
            float time = Time.unscaledTime;
            float breeze = Mathf.Sin(time * 0.8f + seed * 1.9f) * 1.5f + Mathf.Sin(time * 1.9f + seed) * 0.7f + Mathf.Clamp(Wind.Strength, 0f, 1.4f) * 1.6f * Mathf.Sin(time * 0.31f + seed * 0.4f);
            swing.Step(breeze, 42f, 2.6f, dt);
            Ui.Turn(this, swing.X);
            Ui.Size(this, (0.9f + 0.1f * drop.Now) * (1f + 0.07f * lit.Now));
            Ui.Move(this, 0f, (1f - UiEase.Settle(drop.Now)) * -46f);
            style.opacity = Mathf.Clamp01(drop.Now * 1.8f);
            if (Mathf.Abs(lit.Now - painted) < 0.01f) return;
            painted = lit.Now;
            words.style.color = Color.Lerp(UiColor.InkSoft, UiColor.Ink, lit.Now);
            paper.MarkDirtyRepaint();
        }

        void Paint(Painter2D p, Rect r)
        {
            float c = r.width * 0.5f, hole = Thread + 13f, on = Mathf.Max(painted, 0f);
            var sheet = new Rect(r.x, r.y + Thread, r.width, Sheet);
            p.fillColor = UiColor.Veil(UiColor.Dusk, 0.34f);
            UiInk.Tag(p, sheet, 17f, 3f, new Vector2(3f, 6f));
            p.Fill();
            p.fillColor = Color.Lerp(UiColor.TagDim, UiColor.Card, on);
            UiInk.Tag(p, sheet, 17f, 3f, Vector2.zero);
            p.Fill();
            // a brass ring round the hole, then the thread through it
            UiInk.Pen(p, UiColor.Hex(0xC9A877), 3f);
            p.BeginPath();
            p.Arc(new Vector2(c, hole), 7f, 0f, 360f);
            p.Stroke();
            p.fillColor = UiColor.Hex(0x4C3B2D);
            UiInk.Dot(p, new Vector2(c, hole), 4.4f);
            UiInk.Pen(p, UiColor.Hex(0xEFE0C2), 1.9f);
            p.BeginPath();
            p.MoveTo(new Vector2(c - 3f, 0f));
            p.QuadraticCurveTo(new Vector2(c - 5f, hole * 0.5f), new Vector2(c - 0.5f, hole));
            p.MoveTo(new Vector2(c + 3f, 0f));
            p.QuadraticCurveTo(new Vector2(c + 4f, hole * 0.45f), new Vector2(c + 0.5f, hole));
            p.Stroke();
            if (on < 0.02f) return;
            UiInk.Pen(p, UiColor.Coral, 2.7f);
            float y = r.yMax - 15f, a = r.x + r.width * 0.2f, b = r.x + r.width * 0.8f;
            p.BeginPath();
            UiInk.Line(p, new Vector2(a, y), new Vector2(b, y - 1.5f), 1.6f, seed * 31, on);
            p.Stroke();
        }
    }
}
