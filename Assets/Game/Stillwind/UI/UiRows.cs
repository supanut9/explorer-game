using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>One line on a page of choices. The chosen line is painted over with a yellow marker.</summary>
    abstract class InkRow : UiItem
    {
        readonly UiDrawing marker;
        readonly int seed;
        protected readonly Label Words;
        UiMove lit;
        /// <summary>0..1, how much this row is the chosen one.</summary>
        protected float Glow => lit.Now;

        protected InkRow(string text, string classes, VisualElement parent) : base("row " + classes, parent)
        {
            seed = text.Length * 7 + text[0];
            marker = Ui.Dress(new UiDrawing(Mark), "row-marker", this);
            Words = Ui.Text(text, "row-text", UiFont.Serif, this);
        }

        protected override void Light(bool on) => lit.Go(on ? 1f : 0f, on ? 0.22f : 0.14f);

        public virtual void Tick(float dt)
        {
            if (lit.Step(dt)) { marker.MarkDirtyRepaint(); Changed(); }
        }

        /// <summary>The look has to be drawn again.</summary>
        protected virtual void Changed() { }

        void Mark(Painter2D p, Rect r) => UiInk.Marker(p, new Rect(r.x + 4f, r.y + r.height * 0.14f, r.width - 8f, r.height * 0.74f), UiColor.Marker, lit.Now, seed);
    }

    /// <summary>A line of text that does something.</summary>
    sealed class InkButton : InkRow
    {
        public InkButton(string text, string classes, VisualElement parent) : base(text, "row-button " + classes, parent) { }
    }

    /// <summary>A pencil line with a bead on it.</summary>
    sealed class InkSlider : InkRow
    {
        readonly UiDrawing track;
        readonly Label number;
        readonly Func<float, string> say;
        readonly float step;
        int notch;
        /// <summary>Tells the new value, 0..1.</summary>
        public Action<float> Moved;
        public float Value { get; private set; }

        public InkSlider(string text, string classes, float step, Func<float, string> say, VisualElement parent) : base(text, classes, parent)
        {
            this.step = step;
            this.say = say;
            track = Ui.Dress(new UiDrawing(Draw), "row-track", this);
            number = Ui.Text("", "row-value", UiFont.Hand, this);
            RegisterCallback<PointerMoveEvent>(Drag);
            RegisterCallback<PointerUpEvent>(Drop);
        }

        /// <summary>Shows a value without telling anybody.</summary>
        public void Show(float v)
        {
            Value = Mathf.Clamp01(v);
            notch = Mathf.RoundToInt(Value * 10f);
            number.text = say != null ? say(Value) : "";
            track.MarkDirtyRepaint();
        }

        void Put(float v)
        {
            v = Mathf.Clamp01(v);
            if (Mathf.Abs(v - Value) < 0.0005f) return;
            int before = notch;
            Show(v);
            if (notch != before) Sfx.Play2D("ui_move", 0.3f, 0.85f + 0.3f * Value);
            Moved?.Invoke(Value);
        }

        public override bool Nudge(int direction) { Put(Mathf.Round((Value + direction * step) / step) * step); return true; }

        protected override void Grab(PointerDownEvent e)
        {
            this.CapturePointer(e.pointerId);
            Put(At(e.position));
        }

        void Drag(PointerMoveEvent e) { if (this.HasPointerCapture(e.pointerId)) Put(At(e.position)); }
        void Drop(PointerUpEvent e) { if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId); }

        float At(Vector2 panel) => (track.WorldToLocal(panel).x - 12f) / Mathf.Max(track.layout.width - 24f, 1f);

        protected override void Changed() => track.MarkDirtyRepaint();

        void Draw(Painter2D p, Rect r)
        {
            float y = r.center.y, a = r.xMin + 12f, b = r.xMax - 12f, x = Mathf.Lerp(a, b, Value);
            UiInk.Pen(p, UiColor.Pencil, 2f);
            p.BeginPath();
            UiInk.Line(p, new Vector2(x, y), new Vector2(b, y), 0.8f, 21);
            p.Stroke();
            UiInk.Pen(p, UiColor.Ink, 2.8f);
            p.BeginPath();
            UiInk.Line(p, new Vector2(a, y), new Vector2(x, y), 0.9f, 5);
            p.Stroke();
            var bead = new Vector2(x, y);
            p.fillColor = Color.Lerp(UiColor.Card, UiColor.Coral, Glow);
            UiInk.Dot(p, bead, 8.5f + 1.5f * Glow);
            UiInk.Pen(p, UiColor.Ink, 2.2f);
            p.BeginPath();
            p.Arc(bead, 8.5f + 1.5f * Glow, 0f, 360f);
            p.Stroke();
        }
    }

    /// <summary>One of a few words, changed with left and right.</summary>
    sealed class InkChoice : InkRow
    {
        readonly string[] words;
        readonly Label word;
        readonly UiDrawing less, more;
        int way = 1;
        /// <summary>Tells which word was picked.</summary>
        public Action<int> Picked;
        public int Index { get; private set; }

        public InkChoice(string text, string classes, string[] words, VisualElement parent) : base(text, classes, parent)
        {
            this.words = words;
            VisualElement side = Ui.Box("row-choice", this);
            less = Ui.Dress(new UiDrawing((p, r) => Arrow(p, r, -1f)), "row-arrow", side);
            word = Ui.Text(words[0], "row-word", UiFont.Line, side);
            more = Ui.Dress(new UiDrawing((p, r) => Arrow(p, r, 1f)), "row-arrow", side);
            ChooseSound = null;
            Chosen = () => { int there = way; way = 1; Nudge(there); };
            RegisterCallback<PointerLeaveEvent>(_ => way = 1);
        }

        /// <summary>A click on the left arrow goes back, everywhere else in the line it goes on.</summary>
        protected override void Grab(PointerDownEvent e)
        {
            Rect arrow = less.worldBound;
            way = e.position.x > arrow.xMin - 14f && e.position.x < (arrow.center.x + word.worldBound.center.x) * 0.5f ? -1 : 1;
        }

        public void Show(int i)
        {
            Index = Mathf.Clamp(i, 0, words.Length - 1);
            word.text = words[Index];
        }

        public override bool Nudge(int direction)
        {
            Show((Index + direction + words.Length) % words.Length);
            Sfx.Play2D("ui_move", 0.45f, direction > 0 ? 1.06f : 0.96f);
            Picked?.Invoke(Index);
            return true;
        }

        protected override void Changed() { less.MarkDirtyRepaint(); more.MarkDirtyRepaint(); }

        void Arrow(Painter2D p, Rect r, float side)
        {
            Vector2 c = r.center;
            UiInk.Pen(p, Color.Lerp(UiColor.InkSoft, UiColor.Coral, Glow), 2.8f);
            p.BeginPath();
            p.MoveTo(new Vector2(c.x - 3.5f * side, c.y - 7f));
            p.QuadraticCurveTo(new Vector2(c.x + 2f * side, c.y - 2.5f), new Vector2(c.x + 4.5f * side, c.y));
            p.QuadraticCurveTo(new Vector2(c.x + 1f * side, c.y + 3f), new Vector2(c.x - 3f * side, c.y + 7.5f));
            p.Stroke();
        }
    }

    /// <summary>A box to tick.</summary>
    sealed class InkTick : InkRow
    {
        readonly UiDrawing box;
        UiMove check;
        public Action<bool> Ticked;
        public bool On { get; private set; }

        public InkTick(string text, string classes, VisualElement parent) : base(text, classes, parent)
        {
            box = Ui.Dress(new UiDrawing(Draw), "row-box", this);
            ChooseSound = null;
            Chosen = () => Nudge(On ? -1 : 1);
        }

        public void Show(bool on)
        {
            On = on;
            check.Set(on ? 1f : 0f);
            box.MarkDirtyRepaint();
        }

        public override bool Nudge(int direction)
        {
            bool want = direction > 0;
            if (want == On) return true;
            On = want;
            check.Go(want ? 1f : 0f, want ? 0.28f : 0.12f);
            Sfx.Play2D("ui_move", 0.45f, want ? 1.1f : 0.92f);
            Ticked?.Invoke(On);
            return true;
        }

        public override void Tick(float dt)
        {
            base.Tick(dt);
            if (check.Step(dt)) box.MarkDirtyRepaint();
        }

        protected override void Changed() => box.MarkDirtyRepaint();

        void Draw(Painter2D p, Rect r)
        {
            Vector2 c = r.center;
            const float h = 11f;
            UiInk.Pen(p, UiColor.Ink, 2.2f);
            p.BeginPath();
            UiInk.Line(p, new Vector2(c.x - h, c.y - h), new Vector2(c.x + h + 1f, c.y - h + 1f), 0.8f, 3);
            UiInk.Line(p, new Vector2(c.x + h, c.y - h), new Vector2(c.x + h - 1f, c.y + h + 1f), 0.8f, 9);
            UiInk.Line(p, new Vector2(c.x + h, c.y + h), new Vector2(c.x - h - 1f, c.y + h - 1f), 0.8f, 14);
            UiInk.Line(p, new Vector2(c.x - h, c.y + h), new Vector2(c.x - h + 1f, c.y - h - 1f), 0.8f, 22);
            p.Stroke();
            float t = check.Now;
            if (t <= 0.01f) return;
            UiInk.Pen(p, UiColor.Coral, 3.6f);
            Vector2 a = c + new Vector2(-6f, 0f), b = c + new Vector2(-1f, 7f), d = c + new Vector2(11f, -12f);
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(Vector2.Lerp(a, b, Mathf.Clamp01(t * 3f)));
            if (t > 0.33f) p.LineTo(Vector2.Lerp(b, d, (t - 0.33f) / 0.67f));
            p.Stroke();
        }
    }
}
