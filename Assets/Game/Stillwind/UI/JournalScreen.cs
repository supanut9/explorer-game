using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The explorer's journal: a real book that rises from below, with leaves that turn.</summary>
    sealed class JournalScreen
    {
        const float BookWidth = 1340f, BookHeight = 868f, Rim = 18f, Spine = BookWidth * 0.5f, TurnTime = 0.64f;
        const int PerPage = 4;

        static readonly Color[] s_TabPaint = { UiColor.Hex(0xC9B58A), UiColor.Hex(0x8FB07A), UiColor.Hex(0x6FB0AE), UiColor.Hex(0xD98A6B), UiColor.Hex(0xE3A95B), UiColor.Hex(0x8F96C4) };
        static readonly string[] s_TabSketch = { "ui_map", "windmill", "glide", "village", "fox", "stargazing" };
        static readonly string[] s_TabName = { "Map", "Landmarks", "To try", "Places", "Animals", "Sky" };
        // What there is to do comes early: somebody who has just begun looks for that first.
        static readonly DiscoveryKind[] s_Kinds = { DiscoveryKind.Landmark, DiscoveryKind.Play, DiscoveryKind.Place, DiscoveryKind.Creature, DiscoveryKind.Sky };

        /// <summary>A paper tab that sticks out of the book, with its name on it.</summary>
        sealed class Tab : UiItem
        {
            readonly float rest;
            UiMove outward;
            public int Spread;

            public Tab(int index, VisualElement parent)
            {
                usageHints = UsageHints.DynamicTransform;
                Ui.Dress(this, "tab", parent);
                Color c = s_TabPaint[index];
                Ui.Dress(new UiDrawing((p, r) => Paint(p, r, c)), "fill", this);
                Ui.Dress(new UiSketchView(s_TabSketch[index], 1.5f), "tab-sketch", this);
                Ui.Text(s_TabName[index], "tab-name", UiFont.Serif, this);
                rest = 104f + 96f * index;
                Ui.Place(this, BookWidth - 34f, rest, 214f, 80f);
                ChooseSound = null;
            }

            static void Paint(Painter2D p, Rect r, Color c)
            {
                p.fillColor = UiColor.Veil(UiColor.Dusk, 0.3f);
                UiInk.Rounded(p, r, 12f, new Vector2(3f, 4f));
                p.Fill();
                p.fillColor = c;
                UiInk.Rounded(p, r, 12f, Vector2.zero);
                p.Fill();
            }

            public void Tick(float dt, bool here)
            {
                outward.Go(here ? 18f : Lit ? 9f : 0f, 0.18f);
                if (outward.Step(dt)) Ui.Move(this, outward.Now, 0f);
            }
        }

        /// <summary>The lower corner of a page, for turning it with the mouse.</summary>
        sealed class Corner : UiItem
        {
            readonly bool left;
            readonly UiDrawing curl;
            UiMove lift;

            public Corner(bool left, VisualElement parent)
            {
                this.left = left;
                Ui.Dress(this, "corner", parent);
                Ui.Place(this, left ? Rim : BookWidth - Rim - 96f, BookHeight - Rim - 96f, 96f, 96f);
                curl = Ui.Dress(new UiDrawing(Paint), "fill", this);
                ChooseSound = null;
            }

            protected override void Light(bool on) => lift.Go(on ? 1f : 0f, 0.2f);
            public void Tick(float dt) { if (lift.Step(dt)) curl.MarkDirtyRepaint(); }

            void Paint(Painter2D p, Rect r)
            {
                float s = lift.Now * 54f;
                if (s < 1f) return;
                float x = left ? r.xMin : r.xMax, dir = left ? 1f : -1f, y = r.yMax;
                // the leather shows where the corner has come up, and the back of the leaf folds over
                p.fillColor = UiColor.Hex(0x5A3A28);
                p.BeginPath();
                p.MoveTo(new Vector2(x, y));
                p.LineTo(new Vector2(x + dir * s, y));
                p.LineTo(new Vector2(x, y - s));
                p.ClosePath();
                p.Fill();
                p.fillColor = UiColor.Hex(0xE4D4B2);
                p.BeginPath();
                p.MoveTo(new Vector2(x + dir * s, y));
                p.QuadraticCurveTo(new Vector2(x + dir * s * 0.92f, y - s * 0.55f), new Vector2(x + dir * s * 0.98f, y - s * 0.98f));
                p.QuadraticCurveTo(new Vector2(x + dir * s * 0.55f, y - s * 0.92f), new Vector2(x, y - s));
                p.ClosePath();
                p.Fill();
            }
        }

        readonly VisualElement root, dim, book;
        readonly KeyLine keys;
        readonly UiClick beside;
        readonly PictureView view;
        readonly UiFocus focus = new UiFocus { Wrap = false }, edge = new UiFocus();
        readonly List<BookPage> pages = new List<BookPage>();
        readonly List<Discovery> order = new List<Discovery>(); // everything in the order of the book
        readonly Dictionary<string, int> spreadOf = new Dictionary<string, int>();
        readonly int[] tabSpread = new int[6];
        Tab[] tabs;
        Corner back, forth;
        UiDrawing stack, curl;
        UiMove rise;
        int spread, from, to, queued = -1;
        float turning = -1f, wheel, rolled, strong;
        bool handUp = true;
        bool open, built;

        public bool Open => open;
        /// <summary>Asks to go back to the game.</summary>
        public Action Closed;

        public JournalScreen(VisualElement layer)
        {
            root = Ui.Box("screen", layer);
            dim = Ui.Box("screen", root);
            dim.style.backgroundColor = UiColor.Veil(UiColor.Hex(0x261810), 0.46f);
            book = Ui.Box("book", root);
            book.usageHints = UsageHints.GroupTransform;
            book.pickingMode = dim.pickingMode = PickingMode.Position; // a click beside the book closes it, one on a page does not
            beside = new UiClick(dim);
            dim.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0 && Lies && !view.Open) beside.Begin(e, default, Shut); });
            keys = new KeyLine("footer at-book", "hint-text", UiFont.Serif, root) { Does = Does };
            view = new PictureView(root);
            focus.Edge = way => way.x != 0 && TurnBy(way.x);
            Ui.Show(root, false);
        }

        // ---- making the book
        /// <summary>Binds the pages. Done once, when the island is known.</summary>
        public void Build()
        {
            if (built) return;
            built = true;
            Ui.Shadow(book, 60f, 26f, 0.5f);
            Ui.Place(Ui.Dress(new VisualElement(), null, book), BookWidth - 34f, 92f, 214f, 96f * 6f + 8f); // between two tabs is not beside the book
            tabs = new Tab[6];
            for (int i = 0; i < 6; i++)
            {
                int k = i;
                tabs[i] = new Tab(i, book) { Chosen = () => TurnTo(tabSpread[k]) };
                edge.Add(tabs[i]);
            }
            VisualElement cover = Ui.Box("book-cover", book);
            cover.style.backgroundImage = UiPaper.Leather;
            stack = Ui.Dress(new UiDrawing(Stack), "fill", book);

            Bind(new MapPage(true));
            Bind(new FlowerPage(false));
            for (int k = 0; k < 5; k++)
            {
                var kind = s_Kinds[k];
                var all = Journal.All.FindAll(d => d.Kind == kind);
                int leaves = Mathf.Max(1, Mathf.CeilToInt((float)all.Count / PerPage)), at = 0;
                tabSpread[k + 1] = pages.Count / 2;
                for (int i = 0; i < leaves; i++)
                {
                    int n = Mathf.CeilToInt((all.Count - at) / (float)(leaves - i));
                    List<Discovery> some = all.GetRange(at, n);
                    at += n;
                    foreach (Discovery d in some) { spreadOf[d.Id] = pages.Count / 2; order.Add(d); }
                    Bind(new EntriesPage(pages.Count % 2 == 0, kind, some, i));
                }
            }
            if (pages.Count % 2 == 0) Bind(new LastPage(true, true));
            Bind(new LastPage(false, false));

            curl = Ui.Dress(new UiDrawing(Curl), "fill", book);
            Ui.Show(curl, false);
            Ui.Dress(new UiDrawing(Ribbon), "book-ribbon", book);
            back = new Corner(true, book) { Chosen = () => TurnBy(-1) };
            forth = new Corner(false, book) { Chosen = () => TurnBy(1) };
            edge.Add(back);
            edge.Add(forth);
        }

        void Bind(BookPage p)
        {
            Ui.Show(p, false);
            p.Follow = Follow;
            book.Add(p);
            pages.Add(p);
            if (p is EntriesPage e) foreach (EntryCard c in e.Cards) { EntryCard card = c; c.Chosen = () => { if (card.Found) Look(card.Entry); }; }
        }

        int Spreads => pages.Count / 2;

        // ---- opening and closing
        /// <summary>map: open it on the map, whatever is new.</summary>
        public void Enter(bool map = false)
        {
            Build();
            open = true;
            queued = -1;
            turning = -1f;
            Ui.Show(root, true);
            foreach (BookPage p in pages) p.Refresh();
            spread = Mathf.Clamp(SaveSystem.Extra.page, 0, Spreads - 1);
            // straight to the page with news on it
            List<string> found = Progress.Now.found;
            if (map) spread = 0;
            else for (int i = found.Count - 1; i >= 0; i--)
                if (!SaveSystem.Extra.read.Contains(found[i])) { if (spreadOf.TryGetValue(found[i], out int s)) spread = s; break; }
            Settle(false);
            rise.Go(1f, 0.62f);
            Sfx.Play2D("page_turn", 0.8f, 0.9f);
            focus.Active = edge.Active = handUp = true;
        }

        public void Leave()
        {
            if (!open) return;
            open = false;
            view.Close();
            focus.Active = edge.Active = false;
            focus.Focus(null, true);
            if (turning < 0f) { pages[spread * 2].Read(); pages[spread * 2 + 1].Read(); }
            SaveSystem.Extra.page = spread;
            rise.Go(0f, 0.42f);
            Sfx.Play2D("page_turn", 0.55f, 0.8f);
        }

        /// <summary>Shows one spread, flat and still.</summary>
        void Settle(bool read)
        {
            turning = -1f;
            for (int i = 0; i < pages.Count; i++)
            {
                bool here = i / 2 == spread;
                Ui.Show(pages[i], here);
                pages[i].style.scale = Vector2.one;
                pages[i].Shade(0f);
                if (here && read) pages[i].Refresh();
            }
            Ui.Show(curl, false);
            focus.Clear();
            edge.Focus(null, true);
            pages[spread * 2].Offer(focus);
            pages[spread * 2 + 1].Offer(focus);
            back.Asleep = spread == 0;
            forth.Asleep = spread == Spreads - 1;
            stack.MarkDirtyRepaint();
            Legend();
        }

        /// <summary>It has arrived, and no hand is on the button. The second click of a double click, which opened it, comes too early and does nothing.</summary>
        bool Lies => open && handUp && rise.Now > 0.7f;

        void Shut() { if (open && !view.Open) Closed?.Invoke(); }

        void PutBack()
        {
            if (!view.Open) return;
            Sfx.Play2D("ui_back", 0.6f);
            view.Close();
            handUp = false;
            Legend();
        }

        /// <summary>The keys below the book are buttons too.</summary>
        Action Does(UiKey k)
        {
            // A second quick click is meant for the words that stood there when the finger went down, not for those that have come in their place.
            float since = Time.unscaledTime - reworded;
            if (since < 0.35f && (laid || k != UiKey.Down && k != UiKey.Up)) return null;
            if (view.Open) return k == UiKey.Back ? PutBack : (Action)null;
            if (!Lies) return null;
            int at = turning >= 0f ? to : spread;
            switch (k)
            {
                case UiKey.Down: return at > 0 ? () => TurnBy(-1) : (Action)null;
                case UiKey.Up: return at < Spreads - 1 ? () => TurnBy(1) : (Action)null;
                case UiKey.Map: return () => TurnTo(0);
                case UiKey.Arrows: return focus.Next;
                case UiKey.Accept: return focus.Choose;
                case UiKey.Back: return Shut;
                default: return null;
            }
        }

        /// <summary>Only offers what the button does right now: an empty frame has nothing to look at.</summary>
        void Legend()
        {
            string now = Offers();
            if (now == offered) return;
            laid = view.Open || offered == PutItBack;
            offered = now;
            reworded = Time.unscaledTime;
            keys.Set(now);
        }

        const string PutItBack = "[Back] put it back";
        string offered;
        float reworded = -1f;
        bool laid; // the line has changed from the first key to the last, because a card came or went

        string Offers() => view.Open ? PutItBack
            : focus.Now is EntryCard ? "[Down] [Up] turn the page   [Accept] look closer   [Back] close the book"
            : focus.Now != null ? "[Down] [Up] turn the page   [Accept] read about it   [Back] close the book"
            : GameInput.Gamepad ? focus.Any ? "[Down] [Up] turn the page   [Use] [Sprint] tabs   [Arrows] choose   [Back] close the book" : "[Down] [Up] turn the page   [Use] [Sprint] tabs   [Back] close the book"
            : (turning >= 0f ? to : spread) == 0 ? focus.Any ? "[Down] [Up] turn the page   [Arrows] choose   [Back] close the book" : "[Down] [Up] turn the page   [Back] close the book"
            : focus.Any ? "[Down] [Up] turn the page   [Map] map   [Arrows] choose   [Back] close the book"
            : "[Down] [Up] turn the page   [Map] map   [Back] close the book";

        // ---- turning leaves
        bool TurnBy(int way) => TurnTo((turning >= 0f ? to : spread) + way);

        bool TurnTo(int goal)
        {
            if (goal < 0 || goal >= Spreads || (turning < 0f && goal == spread)) return false;
            if (turning >= 0f) { queued = goal; return true; }
            pages[spread * 2].Read();
            pages[spread * 2 + 1].Read();
            from = spread;
            to = goal;
            turning = 0f;
            focus.Focus(null, true);
            focus.Clear();
            bool on = to > from;
            BookPage under = pages[to * 2 + (on ? 1 : 0)], stays = pages[from * 2 + (on ? 0 : 1)], falls = pages[from * 2 + (on ? 1 : 0)], rises = pages[to * 2 + (on ? 0 : 1)];
            under.Refresh();
            rises.Refresh();
            Ui.Show(under, true);
            under.style.scale = Vector2.one;
            under.BringToFront();
            stays.BringToFront();
            curl.BringToFront();
            falls.BringToFront();
            rises.BringToFront();
            back.BringToFront();
            forth.BringToFront();
            Ui.Show(curl, true);
            curl.MarkDirtyRepaint(); // or it shows for one picture how the last leaf ended
            Sfx.Play2D("page_turn", 0.75f, 0.95f + 0.1f * UiEase.Rand(Time.frameCount));
            return true;
        }

        void Turning(float dt)
        {
            turning += dt * (queued >= 0 ? 1.9f : 1f);
            float angle = UiEase.Smooth(turning / TurnTime) * Mathf.PI, c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            bool on = to > from, first = c > 0f;
            BookPage under = pages[to * 2 + (on ? 1 : 0)], stays = pages[from * 2 + (on ? 0 : 1)], falls = pages[from * 2 + (on ? 1 : 0)], rises = pages[to * 2 + (on ? 0 : 1)];
            Ui.Show(falls, first);
            Ui.Show(rises, !first);
            BookPage leaf = first ? falls : rises;
            leaf.style.scale = new Vector2(Mathf.Max(Mathf.Abs(c), 0.004f), 1f);
            leaf.Shade(0.30f * s);
            under.Shade(0.34f * Mathf.Max(c, 0f));
            stays.Shade(0.30f * Mathf.Max(-c, 0f) * s * 2f);
            curl.MarkDirtyRepaint();
            if (turning < TurnTime) return;
            spread = to;
            Settle(false);
            if (queued < 0) return;
            int q = queued;
            queued = -1;
            TurnTo(q);
        }

        /// <summary>The lifted leaf bends: its free edge stands a little above and below the book.</summary>
        void Curl(Painter2D p, Rect r)
        {
            if (turning < 0f) return;
            float angle = UiEase.Smooth(turning / TurnTime) * Mathf.PI, c = Mathf.Cos(angle), s = Mathf.Sin(angle), way = to > from ? 1f : -1f;
            float edgeX = Spine + way * c * BookPage.Width, lift = 30f * s, top = Rim, low = BookHeight - Rim, mid = (Spine + edgeX) * 0.5f;
            // its shadow falls on the page below
            p.fillColor = UiColor.Veil(UiColor.Hex(0x3C2414), 0.20f * s);
            p.BeginPath();
            p.MoveTo(new Vector2(Spine, top));
            p.LineTo(new Vector2(edgeX + way * 46f * s, top));
            p.LineTo(new Vector2(edgeX + way * 58f * s, low));
            p.LineTo(new Vector2(Spine, low));
            p.ClosePath();
            p.Fill();
            p.fillColor = Color.Lerp(UiColor.Paper, UiColor.Hex(0xC2A77E), 0.55f * s);
            p.BeginPath();
            p.MoveTo(new Vector2(Spine, top));
            Bow(p, new Vector2(Spine, top), new Vector2(mid, top - lift * 0.35f), new Vector2(edgeX, top - lift));
            p.LineTo(new Vector2(edgeX, low + lift * 0.6f));
            Bow(p, new Vector2(edgeX, low + lift * 0.6f), new Vector2(mid, low + lift * 0.2f), new Vector2(Spine, low));
            p.ClosePath();
            p.Fill();
        }

        /// <summary>A curve in short straight pieces. With QuadraticCurveTo the painter put one corner of the leaf at (0, 0), the corner of the book: a blank
        /// triangle lay across the page.</summary>
        static void Bow(Painter2D p, Vector2 from, Vector2 over, Vector2 to)
        {
            for (int i = 1; i <= 8; i++) p.LineTo(Vector2.Lerp(Vector2.Lerp(from, over, i / 8f), Vector2.Lerp(over, to, i / 8f), i / 8f));
        }

        /// <summary>The edges of all the leaves that are not open right now.</summary>
        void Stack(Painter2D p, Rect r)
        {
            int left = 2 + spread, right = 2 + (Spreads - 1 - spread);
            for (int side = 0; side < 2; side++)
            {
                int n = side == 0 ? left : right;
                for (int i = n; i > 0; i--)
                {
                    float o = i * 1.5f;
                    p.fillColor = i % 2 == 0 ? UiColor.Hex(0xDCCBA6) : UiColor.Hex(0xEFE3C8);
                    var leaf = side == 0 ? new Rect(Rim - o, Rim + o * 0.6f, 200f, BookHeight - Rim * 2f) : new Rect(BookWidth - Rim - 200f + o, Rim + o * 0.6f, 200f, BookHeight - Rim * 2f);
                    UiInk.Rounded(p, leaf, 7f, Vector2.zero);
                    p.Fill();
                }
            }
        }

        static void Ribbon(Painter2D p, Rect r)
        {
            p.fillColor = UiColor.Coral;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + 3f, r.yMin));
            p.LineTo(new Vector2(r.xMax - 5f, r.yMin));
            p.QuadraticCurveTo(new Vector2(r.xMax - 1f, r.yMin + r.height * 0.5f), new Vector2(r.xMax - 4f, r.yMax));
            p.LineTo(new Vector2(r.center.x - 1f, r.yMax - 12f));
            p.LineTo(new Vector2(r.xMin + 1f, r.yMax - 3f));
            p.QuadraticCurveTo(new Vector2(r.xMin + 5f, r.yMin + r.height * 0.5f), new Vector2(r.xMin + 3f, r.yMin));
            p.ClosePath();
            p.Fill();
        }

        // ---- looking closer
        void Look(Discovery d)
        {
            view.Show(d);
            focus.Active = edge.Active = false;
            Legend();
        }

        /// <summary>From the map or a petal to the page that tells its story.</summary>
        void Follow(Discovery d)
        {
            if (spreadOf.TryGetValue(d.Id, out int s)) TurnTo(s);
        }

        // ---- every frame
        public void Tick(float dt)
        {
            if (rise.Step(dt))
            {
                float t = open ? UiEase.Settle(rise.Now) : rise.Now;
                Ui.Move(book, 0f, (1f - t) * 1020f);
                Ui.Turn(book, (1f - t) * -5f);
                dim.style.opacity = rise.Now;
                keys.style.opacity = rise.Now * rise.Now;
                if (rise.Now <= 0f && !open) { Ui.Show(root, false); return; }
            }
            if (!open && rise.Now <= 0f) return;
            keys.Refresh();
            foreach (Tab t in tabs) t.Tick(dt, TabHere(t));
            back.Tick(dt);
            forth.Tick(dt);
            view.Tick(dt);
            if (turning >= 0f) Turning(dt);
            else { pages[spread * 2].Tick(dt); pages[spread * 2 + 1].Tick(dt); }
            if (open) { Listen(dt); if (turning < 0f) Legend(); } // while a leaf turns nothing can be chosen, and a shorter line would push the keys away from under the pointer
        }

        bool TabHere(Tab t)
        {
            int at = turning >= 0f ? to : spread, mine = 0;
            for (int i = 0; i < 6; i++) if (tabSpread[i] <= at) mine = i;
            return tabs[mine] == t;
        }

        /// <summary>Where the next tab begins, or this one, or the one before.</summary>
        int Tabbed(int way)
        {
            int at = turning >= 0f ? to : spread, goal = at;
            for (int i = 0; i < 6; i++)
                if (way > 0 ? tabSpread[i] > at && (goal == at || tabSpread[i] < goal) : tabSpread[i] < at && (goal == at || tabSpread[i] > goal)) goal = tabSpread[i];
            return goal;
        }

        void Listen(float dt)
        {
            bool backing = UiKeys.Down(GameInput.Back) || UiKeys.Down(GameInput.Pause);
            if (view.Open)
            {
                // the second click of a double click must not put away what the first one has picked up
                if (!backing && !UiKeys.Down(GameInput.Accept) && !UiKeys.Down(GameInput.Journal) && !(view.Arrived && UiKeys.Down(GameInput.Use))) return;
                UiKeys.Swallow();
                PutBack();
                return;
            }
            // the click that puts the picture back must not press the card that lies under it
            if (!handUp && !UiKeys.Held(GameInput.Use)) { handUp = true; focus.Active = edge.Active = true; }
            if (backing || UiKeys.Down(GameInput.Journal))
            {
                UiKeys.Swallow();
                Closed?.Invoke();
                return;
            }
            // the same key leads to the map, and from the map back to the island. On a gamepad it chooses here
            if (UiKeys.Down(GameInput.Map) && !GameInput.Gamepad)
            {
                if ((turning >= 0f ? to : spread) != 0) { TurnTo(0); return; }
                UiKeys.Swallow();
                Closed?.Invoke();
                return;
            }
            if (UiKeys.Down(GameInput.Up)) { TurnBy(1); return; }
            if (UiKeys.Down(GameInput.Down)) { TurnBy(-1); return; }
            if (GameInput.Gamepad && handUp && UiKeys.Down(GameInput.Sprint)) { TurnTo(Tabbed(1)); return; } // a mouse has the tabs themselves
            if (GameInput.Gamepad && handUp && UiKeys.Down(GameInput.Use)) { TurnTo(Tabbed(-1)); return; }
            // One swipe, one page: two fingers on a trackpad go on rolling for a second after they have left it, more and more weakly. A wheel that is turned on, and the
            // next swipe, are as strong as before.
            wheel = Mathf.Max(0f, wheel - dt);
            strong *= Mathf.Exp(-dt);
            float roll = GameInput.Zoom != null ? GameInput.Zoom.ReadValue<float>() : 0f;
            if (Mathf.Abs(roll) > 0.05f)
            {
                bool back = roll * rolled < 0f, fresh = back || wheel <= 0f && Mathf.Abs(roll) > strong;
                strong = back ? Mathf.Abs(roll) : Mathf.Max(strong, Mathf.Abs(roll));
                rolled = roll;
                if (fresh) { wheel = 0.35f; TurnBy(roll > 0f ? -1 : 1); return; }
            }
            if (turning < 0f) focus.Tick(dt);
        }
    }

    /// <summary>One polaroid held close to the eyes.</summary>
    sealed class PictureView
    {
        readonly VisualElement root, card, photo;
        readonly UiSketchView sketch;
        readonly Label question, title, text;
        UiMove seen, draw;
        Discovery entry;
        bool waiting;

        public bool Open { get; private set; }
        /// <summary>It has stood before the eyes for a moment.</summary>
        public bool Arrived { get; private set; }

        public PictureView(VisualElement layer)
        {
            root = Ui.Box("screen middle", layer);
            root.style.backgroundColor = UiColor.Veil(UiColor.Hex(0x261810), 0.5f);
            card = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "view", root);
            Ui.Shadow(card, 40f, 16f, 0.5f);
            VisualElement paper = Ui.Box("fill card", card);
            paper.style.backgroundImage = UiPaper.Card;
            VisualElement window = Ui.Box("view-window", card);
            photo = Ui.Box("fill view-photo", window);
            sketch = Ui.Dress(new UiSketchView(null, 0.85f), "view-sketch", window);
            question = Ui.Text("?", "view-question", UiFont.Hand, window);
            title = Ui.Text("", "view-title", UiFont.Hand, card);
            text = Ui.Text("", "view-text", UiFont.Hand, card);
            Ui.Show(root, false);
        }

        public void Show(Discovery d)
        {
            entry = d;
            Open = true;
            Arrived = false;
            bool found = Progress.Found(d.Id);
            waiting = found && PhotoAlbum.Has(d.Id);
            Ui.Show(photo, false);
            Ui.Show(sketch, found);
            Ui.Show(question, !found);
            title.text = found ? d.Title : "Not found yet";
            text.text = found ? d.Note : d.Hint;
            text.EnableInClassList("view-hint", !found);
            sketch.Set(d.Id, UiColor.Ink, 1f);
            draw.Set(0.86f); // it stands there from the first moment, and only the last strokes are still to come
            draw.Go(1f, 0.6f);
            sketch.Part = draw.Now;
            Ui.Show(root, true);
            seen.Go(1f, 0.32f);
            Picture();
        }

        public void Close()
        {
            Open = false;
            seen.Go(0f, 0.2f);
        }

        void Picture()
        {
            if (!waiting) return;
            Texture2D own = PhotoAlbum.Get(entry.Id);
            if (own == null) return;
            waiting = false;
            photo.style.backgroundImage = own;
            Ui.Show(photo, true);
            Ui.Show(sketch, false);
        }

        public void Tick(float dt)
        {
            if (!Open && seen.Now <= 0f) return;
            Picture();
            if (draw.Step(dt)) sketch.Part = draw.Now;
            if (!seen.Step(dt)) { Arrived = Open; return; }
            root.style.opacity = Mathf.Clamp01(seen.Now * 1.5f);
            Ui.Size(card, 0.7f + 0.3f * UiEase.Settle(seen.Now));
            Ui.Turn(card, -1.4f - 7f * (1f - seen.Now));
            if (seen.Now <= 0f) Ui.Show(root, false);
        }
    }
}
