using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>One page of the open book. Even pages lie on the left, odd ones on the right.</summary>
    abstract class BookPage : VisualElement
    {
        public const float Width = 652f, Height = 832f;
        public readonly bool Left;
        readonly VisualElement shade;

        protected BookPage(bool left)
        {
            Left = left;
            pickingMode = PickingMode.Ignore;
            usageHints = UsageHints.DynamicTransform;
            Ui.Dress(this, left ? "page page-left" : "page page-right");
            style.backgroundImage = UiPaper.Page;
            VisualElement fold = Ui.Box("page-fold", this);
            fold.style.backgroundImage = left ? UiPaper.FoldLeft : UiPaper.FoldRight;
            shade = Ui.Dress(new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicColor }, "page-shade");
            shade.style.opacity = 0f;
        }

        /// <summary>Turn to the page about something. Set by the book.</summary>
        public Action<Discovery> Follow;

        /// <summary>Call after the page has its content: the shadow of a turning leaf lies over everything.</summary>
        protected void Finish() => Add(shade);

        public void Shade(float amount) => shade.style.opacity = amount;

        /// <summary>Look at the world again, the player may have done something since.</summary>
        public virtual void Refresh() { }
        /// <summary>Everything here that can be chosen.</summary>
        public virtual void Offer(UiFocus focus) { }
        public virtual void Tick(float dt) { }
        /// <summary>The reader has seen this page.</summary>
        public virtual void Read() { }

        protected Label Head(string text) => Ui.Text(text, "page-head", UiFont.Italic, this);
        protected Label Side(string text) => Ui.Text(text, "page-side", UiFont.Hand, this);
    }

    // ------------------------------------------------------------------------------------------------ the map

    /// <summary>The parchment map, stuck to the page with tape. Places appear as they are found.</summary>
    sealed class MapPage : BookPage
    {
        const float Sheet = 560f;

        /// <summary>A small drawing on the map, or a pencilled question mark where something sleeps.</summary>
        sealed class Pin : UiItem
        {
            public readonly Discovery Entry;
            public readonly int Petal;
            readonly UiSketchView sketch;
            readonly Label question;
            UiMove lit;
            bool known;

            public Pin(Discovery entry, Vector3 at, Vector2 shift, float size, VisualElement parent)
            {
                Entry = entry;
                Petal = UiFlower.PetalOf(entry.Id);
                usageHints = UsageHints.DynamicTransform;
                Vector2 p = IslandMap.At(at) * Sheet + shift;
                Ui.Dress(this, "pin", parent);
                Ui.Place(this, p.x - size * 0.5f, p.y - size * 0.5f, size, size);
                sketch = Ui.Dress(new UiSketchView(entry.Id, 1.5f), "fill", this);
                question = Ui.Text("?", "pin-question", UiFont.Hand, this);
            }

            /// <summary>next: this is where to go now.</summary>
            public void Refresh(bool hinted, bool next)
            {
                bool landmark = Petal >= 0;
                known = landmark ? Progress.IsAwake(UiFlower.Order[Petal]) : !Errand && Progress.Found(Entry.Id);
                bool guessed = landmark ? !known && (hinted || next || Progress.Found(Entry.Id)) : Errand && next;
                EnableInClassList("pin-next", next && guessed);
                Asleep = !known && !guessed;
                Ui.Show(this, !Asleep);
                Ui.Show(sketch, known);
                Ui.Show(question, guessed);
            }

            public bool Known => known;
            /// <summary>Not a place of its own, only something that has to be fetched there.</summary>
            public bool Errand => Entry.Id == NextPlace.Id(NextPlace.Errand);
            protected override void Light(bool on) => lit.Go(on ? 1f : 0f, 0.16f);
            public void Tick(float dt) { if (lit.Step(dt)) Ui.Size(this, 1f + 0.32f * UiEase.Settle(lit.Now)); }
        }

        // which journal entry is drawn where, moved a little so that neighbours do not cover each other
        static readonly (string id, string place, float dx, float dy, float size)[] s_Spots =
        {
            ("windmill", "windmill", 0f, -8f, 50f), ("stones", "stones", 0f, -4f, 46f), ("sluice", "sluice", 12f, -6f, 42f),
            ("giant_tree", "giant_tree", 8f, 0f, 52f), ("lighthouse", "lighthouse", 0f, -10f, 50f), ("summit", "summit", 0f, -6f, 48f),
            ("village", "plaza", 0f, -4f, 46f), ("forest", "forest_gate", 0f, 0f, 40f), ("cherry", "cherry", 0f, 0f, 44f), ("hot_spring", "hot_spring", 0f, 0f, 36f),
            ("waterfall", "waterfall", -20f, 14f, 36f), ("ruins", "ruins", -12f, -14f, 36f), ("viewpoint", "viewpoint", -4f, 0f, 40f), ("islet", "islet", 0f, 0f, 38f),
            ("scarf", "wren_door", 26f, -14f, 40f)
        };

        readonly VisualElement sheet, paint;
        readonly Label moment, text, small;
        readonly UiDrawing arrow, trail;
        readonly List<Pin> pins = new List<Pin>();
        Pin shown;
        string here = "";
        float time;
        int next = -1;
        bool painted;

        public MapPage(bool left) : base(left)
        {
            Head("The Island");
            moment = Side("");
            sheet = Ui.Box("map", this);
            Ui.Shadow(sheet, 20f, 6f, 0.36f);
            paint = Ui.Box("fill map-paint", sheet);
            trail = Ui.Dress(new UiDrawing(Trail), "fill", sheet);
            Ui.Dress(new UiDrawing(Compass), "map-compass", sheet);
            Ui.Text("N", "map-north", UiFont.Italic, sheet);
            foreach (var s in s_Spots)
                if (Journal.TryGet(s.id, out Discovery d) && Island.HasPlace(s.place)) pins.Add(new Pin(d, Island.Place(s.place), new Vector2(s.dx, s.dy), s.size, sheet) { Chosen = () => Follow?.Invoke(d) });
            arrow = Ui.Dress(Ui.Loose(new UiDrawing(Arrow)), "map-arrow", sheet);
            Ui.Box("tape map-tape-a", this);
            Ui.Box("tape map-tape-b", this);
            text = Ui.Text("", "map-text", UiFont.Hand, this);
            small = Ui.Text("", "map-small", UiFont.Hand, this);
            Finish();
        }

        public override void Refresh()
        {
            Hang();
            moment.text = UiWords.Moment();
            trail.MarkDirtyRepaint();
            bool hinted = Progress.Has(IslandMap.HeardFlag) || Progress.WokenCount > 0;
            next = NextPlace.Pick();
            foreach (Pin p in pins) p.Refresh(hinted || Progress.Has("hint:" + p.Entry.Id), p.Entry.Id == NextPlace.Id(next));
            bool there = Player.Exists;
            Ui.Show(arrow, there);
            if (there)
            {
                Vector2 at = IslandMap.At(Player.Current.Position) * Sheet;
                Ui.Move(arrow, at.x, at.y);
                Vector3 f = Player.Current.Forward;
                Ui.Turn(arrow, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg);
                here = UiWords.Where(Player.Current.Position) + ".";
            }
            shown = null;
            Tell(null);
        }

        /// <summary>The painter may still be at work when the book is opened for the first time.</summary>
        void Hang()
        {
            if (IslandMap.Sheet == null) return;
            painted = true;
            paint.style.backgroundImage = IslandMap.Sheet;
        }

        public override void Offer(UiFocus focus) { foreach (Pin p in pins) focus.Add(p); }

        public override void Tick(float dt)
        {
            time += dt;
            if (!painted) Hang();
            Pin lit = null;
            foreach (Pin p in pins) { p.Tick(dt); if (p.Lit) lit = p; }
            if (lit != shown) Tell(lit);
            Ui.Size(arrow, 1f + 0.09f * Mathf.Sin(time * 3.2f));
        }

        void Tell(Pin p)
        {
            shown = p;
            if (p == null)
            {
                text.text = here;
                small.text = next < 0 ? "" : next == NextPlace.Before() ? NextPlace.Task(next) : "Where to go next, the big red ?: " + NextPlace.Where(next) + ".";
                return;
            }
            text.text = p.Known ? p.Entry.Title + "." : p.Errand ? "Wren's house." : "Something is asleep here.";
            small.text = p.Known ? p.Entry.Note : NextPlace.Clue(p.Entry);
        }

        /// <summary>The way so far, in pencil.</summary>
        static void Trail(Painter2D p, Rect r)
        {
            List<int> t = SaveSystem.Extra.trail;
            if (t.Count < 2) return;
            UiInk.Pen(p, UiColor.Fade(UiColor.Hex(0x7A3B26), 0.62f), 1.8f);
            p.SetDashPattern(5f, 4.5f);
            p.BeginPath();
            for (int i = 0; i < t.Count; i++)
            {
                var q = new Vector2(r.x + (t[i] >> 10 & 1023) / 1023f * r.width, r.y + (t[i] & 1023) / 1023f * r.height);
                if (i == 0 || (t[i] & SaveSystem.NewLine) != 0) p.MoveTo(q); else p.LineTo(q);
            }
            p.Stroke();
        }

        static void Arrow(Painter2D p, Rect r)
        {
            Vector2 c = r.center;
            for (int pass = 0; pass < 2; pass++)
            {
                p.BeginPath();
                p.MoveTo(c + new Vector2(0f, -15f));
                p.LineTo(c + new Vector2(10f, 11f));
                p.QuadraticCurveTo(c + new Vector2(0f, 4f), c + new Vector2(-10f, 11f));
                p.ClosePath();
                if (pass == 0) { UiInk.Pen(p, UiColor.Card, 6f); p.Stroke(); continue; }
                p.fillColor = UiColor.Coral;
                p.Fill();
                UiInk.Pen(p, UiColor.Ink, 2f);
                p.Stroke();
            }
        }

        static void Compass(Painter2D p, Rect r)
        {
            Vector2 c = r.center;
            float s = r.width * 0.5f;
            var ink = UiColor.Hex(0x6E5540);
            UiInk.Pen(p, ink, 1.6f);
            p.BeginPath();
            UiInk.Ring(p, c, s * 0.62f, 0.6f, 4);
            p.Stroke();
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f, length = i == 0 ? s * 0.98f : s * 0.80f;
                Vector2 tip = c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * length, side = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (s * 0.13f);
                p.fillColor = i == 0 ? UiColor.Coral : ink;
                p.BeginPath();
                p.MoveTo(c + side);
                p.LineTo(tip);
                p.LineTo(c);
                p.ClosePath();
                p.Fill();
                p.BeginPath();
                p.MoveTo(c + side);
                p.LineTo(tip);
                p.LineTo(c - side);
                p.LineTo(c);
                p.ClosePath();
                p.Stroke();
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ the six petals

    /// <summary>The wind flower: a petal for each landmark, coloured when it is awake.</summary>
    sealed class FlowerPage : BookPage
    {
        const float Scale = 0.86f;
        static readonly Vector2 s_Heart = new Vector2(326f, 432f);

        sealed class Petal : UiItem
        {
            public readonly int Index;
            public readonly Discovery Entry;
            readonly UiSketchView sketch;
            readonly UiDrawing ring;
            readonly Label question;
            UiMove lit;

            public Petal(int index, VisualElement parent)
            {
                Index = index;
                Journal.TryGet(UiFlower.Id(UiFlower.Order[index]), out Entry);
                usageHints = UsageHints.DynamicTransform;
                Ui.Dress(this, "petal", parent);
                float a = index * 60f * Mathf.Deg2Rad;
                Vector2 c = s_Heart + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * (158f * Scale);
                Ui.Place(this, c.x - 52f, c.y - 52f, 104f, 104f);
                ring = Ui.Dress(new UiDrawing(Ring), "fill", this);
                sketch = Ui.Dress(new UiSketchView(Entry?.Id, 1.2f), "petal-sketch", this);
                question = Ui.Text("?", "petal-question", UiFont.Hand, this);
            }

            public void Refresh()
            {
                bool awake = Progress.IsAwake(UiFlower.Order[Index]);
                Ui.Show(sketch, awake);
                Ui.Show(question, !awake);
            }

            protected override void Light(bool on) => lit.Go(on ? 1f : 0f, on ? 0.35f : 0.12f);
            public void Tick(float dt) { if (lit.Step(dt)) ring.MarkDirtyRepaint(); }

            void Ring(Painter2D p, Rect r)
            {
                if (lit.Now <= 0.01f) return;
                UiInk.Pen(p, UiColor.Coral, 3f);
                p.BeginPath();
                UiInk.Ring(p, r.center, r.width * 0.46f, 1.6f, Index * 5 + 2, lit.Now);
                p.Stroke();
            }
        }

        readonly UiFlower flower;
        readonly Petal[] petals = new Petal[6];
        readonly Label[] names = new Label[6];
        readonly Label count, text, small;
        readonly float[] open = new float[6];
        Petal shown;

        public FlowerPage(bool left) : base(left)
        {
            Head("Six Sleeping Places");
            count = Ui.Text("", "page-under", UiFont.Hand, this);
            flower = new UiFlower("flower", false, this);
            float size = 484f * Scale;
            Ui.Place(flower, s_Heart.x - size * 0.5f, s_Heart.y - size * 0.5f, size, size);
            for (int i = 0; i < 6; i++)
            {
                Petal p = petals[i] = new Petal(i, this);
                p.Chosen = () => { if (p.Entry != null) Follow?.Invoke(p.Entry); };
                // names stand beside the tips, clear of the petals
                Vector2 at = i == 0 ? new Vector2(0f, -224f) : i == 3 ? new Vector2(0f, 224f) : new Vector2(i < 3 ? 186f : -186f, i == 1 || i == 5 ? -152f : 152f);
                names[i] = Ui.Text(petals[i].Entry != null ? petals[i].Entry.Title : "", "petal-name", UiFont.Hand, this);
                names[i].style.left = s_Heart.x + at.x - 110f;
                names[i].style.top = s_Heart.y + at.y - 15f;
            }
            text = Ui.Text("", "flower-text", UiFont.Hand, this);
            small = Ui.Text("", "flower-small", UiFont.Hand, this);
            Finish();
        }

        public override void Refresh()
        {
            int n = Progress.WokenCount;
            count.text = n == 0 ? "All six are asleep." : n >= 6 ? "All six are awake." : UiWords.Number(n) + " awake. " + UiWords.Number(6 - n) + " still asleep.";
            for (int i = 0; i < 6; i++)
            {
                bool awake = Progress.IsAwake(UiFlower.Order[i]);
                petals[i].Refresh();
                names[i].style.color = awake ? UiColor.Ink : UiColor.Hint;
                if (!awake) open[i] = 0f;
                flower.Open(i, open[i]);
            }
            shown = null;
            Tell(null);
        }

        public override void Offer(UiFocus focus) { foreach (Petal p in petals) focus.Add(p); }

        public override void Tick(float dt)
        {
            Petal lit = null;
            for (int i = 0; i < 6; i++)
            {
                petals[i].Tick(dt);
                if (petals[i].Lit) lit = petals[i];
                // a petal that woke since the last look fills with colour while you watch
                if (open[i] >= 1f || !Progress.IsAwake(UiFlower.Order[i])) continue;
                open[i] = Mathf.Min(1f, open[i] + dt / 1.1f);
                flower.Open(i, UiEase.Smooth(open[i]));
            }
            if (lit != shown) Tell(lit);
        }

        void Tell(Petal p)
        {
            shown = p;
            Discovery d = p?.Entry;
            if (d == null)
            {
                text.text = Progress.AllAwake ? "All six are awake. The wind is back." : "Wake all six places.";
                string line = Progress.AllAwake ? (Progress.Now.whaleAwake ? Progress.Has(SkyWhaleScarf.Worn) ? "Even the rock in the sky was only asleep." : "Wren's long knitting is done. Guess who it is for." : "Look up. The rock in the sky has heard it too.") : "Each time, the wind comes back a little stronger.";
                int n = Progress.Now.found.Count;
                small.text = line + "\n" + (n == 0 ? "The rest of the book is still empty. Fill it." : n >= Journal.All.Count ? "All " + n + " things found. The book is full." : n + " of " + Journal.All.Count + " things found so far.");
                return;
            }
            bool awake = Progress.IsAwake(UiFlower.Order[p.Index]);
            text.text = d.Title;
            small.text = awake ? d.Note : NextPlace.Clue(d);
        }
    }

    // ------------------------------------------------------------------------------------------------ polaroids

    /// <summary>One discovery: a small polaroid with its story, or a dashed frame with a hint in pencil.</summary>
    sealed class EntryCard : UiItem
    {
        public readonly Discovery Entry;
        readonly VisualElement paper, photo;
        readonly UiSketchView sketch;
        readonly UiDrawing frame, outline;
        readonly Label title, note, question, fresh;
        readonly float lean;
        UiMove lit, draw;
        bool found, asked;
        public bool Found => found;

        public EntryCard(Discovery entry, int slot, VisualElement parent)
        {
            Entry = entry;
            lean = slot == 0 ? -2.2f : slot == 1 ? 1.6f : slot == 2 ? 1.3f : -1.8f;
            Ui.Dress(this, "entry", parent);
            paper = Ui.Dress(new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform }, "entry-paper", this);
            Ui.Shadow(paper, 18f, 5f, 0.34f);
            VisualElement card = Ui.Box("fill card", paper);
            card.style.backgroundImage = UiPaper.Card;
            VisualElement window = Ui.Box("entry-window", paper);
            photo = Ui.Box("fill view-photo", window);
            sketch = Ui.Dress(new UiSketchView(entry.Id, 1.05f), "entry-sketch", window);
            title = Ui.Text(entry.Title, "entry-title", UiFont.Hand, paper);
            frame = Ui.Dress(new UiDrawing(Frame), "entry-paper", this);
            question = Ui.Text("?", "entry-question", UiFont.Hand, this);
            note = Ui.Text("", "entry-note", UiFont.Hand, this);
            outline = Ui.Dress(new UiDrawing(Outline), "entry-outline", this);
            fresh = Ui.Text("new!", "entry-new", UiFont.Hand, this);
            Ui.Turn(paper, lean);
            draw.Set(1f);
        }

        public void Refresh()
        {
            found = Progress.Found(Entry.Id);
            Asleep = !found; // its hint can be read without choosing it
            asked = false;
            bool isNew = found && !SaveSystem.Extra.read.Contains(Entry.Id);
            Ui.Show(paper, found);
            Ui.Show(frame, !found);
            Ui.Show(question, !found);
            Ui.Show(fresh, isNew);
            note.text = found ? Entry.Note : NextPlace.Clue(Entry);
            note.EnableInClassList("entry-hint", !found);
            if (isNew) { draw.Set(0f); draw.Go(1f, 1.5f); }
            else draw.Set(1f);
            sketch.Part = draw.Now;
            Picture();
        }

        void Picture()
        {
            if (!found || asked) return;
            Texture2D own = PhotoAlbum.Get(Entry.Id);
            asked = own != null || !PhotoAlbum.Has(Entry.Id);
            Ui.Show(photo, own != null);
            Ui.Show(sketch, own == null);
            if (own != null) photo.style.backgroundImage = own;
        }

        protected override void Light(bool on) => lit.Go(on ? 1f : 0f, on ? 0.2f : 0.14f);

        public void Tick(float dt)
        {
            Picture();
            if (draw.Step(dt)) sketch.Part = draw.Now;
            if (!lit.Step(dt)) return;
            float t = UiEase.Settle(lit.Now);
            Ui.Turn(paper, lean * (1f - 0.8f * lit.Now));
            Ui.Size(paper, 1f + 0.05f * t);
            Ui.Move(paper, 0f, -5f * t);
            outline.MarkDirtyRepaint();
        }

        static void Frame(Painter2D p, Rect r)
        {
            UiInk.Pen(p, UiColor.Hex(0xB7A997), 1.9f);
            p.SetDashPattern(9f, 7f);
            p.BeginPath();
            UiInk.Line(p, new Vector2(r.xMin + 3f, r.yMin + 2f), new Vector2(r.xMax - 2f, r.yMin + 3f), 1.2f, 4);
            UiInk.Line(p, new Vector2(r.xMax - 2f, r.yMin + 3f), new Vector2(r.xMax - 3f, r.yMax - 2f), 1.2f, 12);
            UiInk.Line(p, new Vector2(r.xMax - 3f, r.yMax - 2f), new Vector2(r.xMin + 2f, r.yMax - 3f), 1.2f, 19);
            UiInk.Line(p, new Vector2(r.xMin + 2f, r.yMax - 3f), new Vector2(r.xMin + 3f, r.yMin + 2f), 1.2f, 27);
            p.Stroke();
        }

        void Outline(Painter2D p, Rect r)
        {
            if (lit.Now <= 0.01f) return;
            UiInk.Pen(p, UiColor.Coral, 3.2f);
            float o = lit.Now;
            Vector2 a = new Vector2(r.xMin + 4f, r.yMin + 5f), b = new Vector2(r.xMax - 5f, r.yMin + 3f), c = new Vector2(r.xMax - 3f, r.yMax - 5f), d = new Vector2(r.xMin + 5f, r.yMax - 3f);
            p.BeginPath();
            UiInk.Line(p, a, b, 1.7f, 31, Mathf.Clamp01(o * 4f));
            if (o > 0.25f) UiInk.Line(p, b, c, 1.7f, 45, Mathf.Clamp01(o * 4f - 1f));
            if (o > 0.5f) UiInk.Line(p, c, d, 1.7f, 58, Mathf.Clamp01(o * 4f - 2f));
            if (o > 0.75f) UiInk.Line(p, d, a + new Vector2(6f, -7f), 1.7f, 67, Mathf.Clamp01(o * 4f - 3f));
            p.Stroke();
        }
    }

    /// <summary>Up to four entries of one kind.</summary>
    sealed class EntriesPage : BookPage
    {
        static readonly string[] s_Heads = { "Landmarks", "Places", "Animals", "Things to Try", "The Sky" };
        static readonly string[][] s_Remarks =
        {
            new[] { "Every one of them moved once." }, new[] { "It is further than it looks.", "Wear good shoes." }, new[] { "They were here first.", "Walk softly. Stand still. Wait." },
            new[] { "This is important work.", "Once more!" }, new[] { "Look up more often." }
        };

        readonly DiscoveryKind kind;
        readonly Label side;
        readonly List<EntryCard> cards = new List<EntryCard>();

        public EntriesPage(bool left, DiscoveryKind kind, List<Discovery> entries, int part) : base(left)
        {
            this.kind = kind;
            if (part == 0) { Head(s_Heads[(int)kind]); side = Side(""); }
            else { string[] r = s_Remarks[(int)kind]; Ui.Text(r[(part - 1) % r.Length], "page-remark", UiFont.Hand, this); Side(s_Heads[(int)kind]); }
            for (int i = 0; i < entries.Count; i++)
            {
                var card = new EntryCard(entries[i], i, this);
                // three cards sit in a loose triangle, four in two rows
                bool alone = entries.Count % 2 == 1 && i == entries.Count - 1;
                card.style.left = alone ? 205f : 52f + 294f * (i % 2);
                card.style.top = 122f + 344f * (i / 2);
                cards.Add(card);
            }
            Finish();
        }

        public IReadOnlyList<EntryCard> Cards => cards;

        public override void Refresh()
        {
            foreach (EntryCard c in cards) c.Refresh();
            if (side == null) return;
            int all = 0, found = 0;
            foreach (Discovery d in Journal.All) if (d.Kind == kind) { all++; if (Progress.Found(d.Id)) found++; }
            if (kind == DiscoveryKind.Landmark && !Progress.Now.whaleAwake) all--; // the last one is a surprise: six are known to sleep
            side.text = found >= all ? "all " + all + "!" : found + " of " + all;
        }

        public override void Offer(UiFocus focus) { foreach (EntryCard c in cards) focus.Add(c); }
        public override void Tick(float dt) { foreach (EntryCard c in cards) c.Tick(dt); }

        public override void Read()
        {
            List<string> read = SaveSystem.Extra.read;
            foreach (EntryCard c in cards) if (c.Found && !read.Contains(c.Entry.Id)) read.Add(c.Entry.Id);
        }
    }

    // ------------------------------------------------------------------------------------------------ the last page

    /// <summary>How the journey has gone so far, in handwriting.</summary>
    sealed class LastPage : BookPage
    {
        readonly Label text;

        public LastPage(bool left, bool blank) : base(left)
        {
            Ui.Dress(new UiSketchView(blank ? "ui_path" : "ui_boat", 0.9f), "last-sketch", this);
            if (!blank)
            {
                Head("So Far");
                text = Ui.Text("", "last-text", UiFont.Hand, this);
            }
            Finish();
        }

        public override void Refresh()
        {
            if (text == null) return;
            int found = Progress.Now.found.Count, photos = PhotoAlbum.Count;
            text.text = "It is day " + Mathf.Max(Clock.Day, 1) + ".\nI have been here for " + UiWords.Duration(Progress.Now.playSeconds) + ".\n"
                + (photos == 0 ? "No photos yet." : photos == 1 ? "One photo." : photos + " photos.") + "\n"
                + (found == 0 ? "I have not found anything yet." : found >= Journal.All.Count ? "I have found everything. I am not leaving." : (found == 1 ? "One thing" : found + " things") + " found, " + (Journal.All.Count - found) + " to go.")
                + "\n\nThere is no hurry.";
        }
    }
}
