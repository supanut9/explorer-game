using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The quiet line at the bottom of the screen. Messages from the game come first; in between it teaches the controls.</summary>
    sealed class HintLine
    {
        readonly KeyLine line;
        UiMove seen;
        string shown, wish, lesson;
        float left, high;
        bool brief;

        public HintLine(VisualElement layer)
        {
            line = new KeyLine("hint", "hint-text", UiFont.Serif, layer);
            Ui.Show(line, false);
        }

        /// <summary>A message for some seconds, but at least as long as it takes to read. "[Jump]" and the other key names turn into small keys.</summary>
        public void Say(string text, float seconds)
        {
            if (string.IsNullOrEmpty(text)) { left = 0f; return; }
            wish = text;
            left = Mathf.Max(seconds, VillagerSpeech.Reading(text));
        }

        /// <summary>Takes this one message back when it is no longer true.</summary>
        public void Forget(string text) { if (left > 0f && wish == text) left = 0f; }

        /// <summary>Takes back whatever is said now, but not this one.</summary>
        public void Only(string text) { if (left > 0f && wish != text) left = 0f; }

        /// <summary>A lesson that stays until it is taken away with null, and steps back for messages.</summary>
        public void Teach(string text, bool brief = false) { lesson = text; this.brief = brief; }
        public bool Busy => left > 0f;
        /// <summary>The lesson can be read now: no message lies over it.</summary>
        public bool Teaches => left <= 0f && lesson != null && shown == lesson;
        /// <summary>Somebody is reading a lesson that goes by itself after some seconds. What can wait waits for the end.</summary>
        public bool Read => brief && Teaches;

        /// <summary>How much of the lower edge the line takes, 0 without one.</summary>
        public float Room => shown != null && seen.Now > 0f && line.parent != null ? line.parent.layout.height - line.layout.yMin + high : 0f;

        /// <summary>lift is how much room the film's lower bar takes: its caption stands there, so the hint moves above it. While it waits it says nothing.</summary>
        public void Tick(float dt, float lift, bool wait = false)
        {
            if (left > 0f && !wait) left -= dt;
            string want = wait ? null : left > 0f ? wish : lesson;
            if (want == null && shown == null) return;
            bool same = want == shown;
            seen.Go(same ? 1f : 0f, same ? 0.45f : 0.2f);
            bool moved = seen.Step(dt);
            if (lift != high) { high = lift; moved = true; }
            if (!same && seen.Now <= 0f)
            {
                shown = want;
                line.Set(want);
                Ui.Show(line, want != null);
                if (want == null) return;
                moved = true;
            }
            line.Refresh();
            if (!moved) return;
            line.style.opacity = seen.Now;
            Ui.Move(line, 0f, (1f - seen.Now) * 9f - high);
        }
    }

    /// <summary>Teaches one control at a time to somebody new, each in the moment it is good for. Walking and looking stay until they
    /// are done, everything else is said once, and what somebody finds out alone is never said at all.</summary>
    sealed class ControlHints
    {
        struct Lesson { public string Flag, Text; }

        const float ShowFor = 9f, Enough = 5f, Between = 3.5f;
        const int Move = 0, Look = 1, Run = 2, Jump = 3, Glide = 4, Book = 5, Photo = 6, Off = 7, Soft = 8, Throw = 9, Rise = 10, Dark = 11, Steep = 12, Shut = 13, On = 14, Fast = 15;

        static readonly Lesson[] s_Lessons =
        {
            new Lesson { Flag = "hint_move", Text = "[Move] walk" },
            new Lesson { Flag = "hint_look", Text = "[Look] look around" },
            new Lesson { Flag = "hint_sprint", Text = "Hold [Sprint] to run" },
            new Lesson { Flag = "hint_jump", Text = "[Jump] jump" },
            new Lesson { Flag = "hint_glide", Text = "Hold [Jump] for a high jump, then press it again: your glider opens" }, // after a short hop slow fingers come too late
            new Lesson { Flag = "hint_journal", Text = "[Journal] open your journal. It has a new page." },
            new Lesson { Flag = "hint_photo", Text = "[Photo] take a photo" },
            new Lesson { Flag = "hint_off", Text = "[Interact] stop" }, // the telescope, the boat; see Words
            new Lesson { Flag = "hint_soft", Text = "Hold [Walk] to walk softly. Animals stay longer." },
            new Lesson { Flag = "hint_throw", Text = "Hold [Use] and let go to throw it" },
            new Lesson { Flag = "hint_rise", Text = "Let go of [Move]. The rising air takes you up in circles." },
            new Lesson { Flag = "hint_dark", Text = "It is dark on the mountain. Sit by a fire until morning, the time passes quickly." },
            new Lesson { Flag = "hint_steep", Text = "Too steep to climb. Walk along the slope until it gets gentler." },
            new Lesson { Flag = "hint_shut", Text = "[Jump] closes the glider. However far you fall, it never hurts." },
            new Lesson { Flag = "hint_on", Text = "Press [WalkOn] once and you walk on by yourself, wherever you look." }, // with one hand it is the best way to travel
            new Lesson { Flag = "hint_fast", Text = "Now tap [Sprint] to run, and tap it again to walk." }
        };

        readonly HintLine line;
        readonly float[] effort = new float[s_Lessons.Length];
        float played, quiet, age, walked, stuck, still, bookAt, nextLook, riding, pressed, carried, rising, steep, aloft, free, stride, held, alone, missed, lifted;
        int now = -1;
        bool finished, edge, mounted, dark, weary, wary;

        public ControlHints(HintLine line)
        {
            this.line = line;
            Restart();
        }

        /// <summary>Another journey may still need the lessons.</summary>
        public void Restart()
        {
            finished = edge = mounted = dark = weary = wary = false;
            played = quiet = walked = stuck = still = bookAt = nextLook = riding = pressed = carried = rising = steep = aloft = free = stride = held = alone = missed = lifted = 0f;
            for (int i = 0; i < effort.Length; i++) effort[i] = 0f;
            line.Teach(null); // and nothing goes into the new book: it is clean
            now = -1;
        }

        public void Tick(float dt)
        {
            if (finished) return;
            played += dt;
            Watch(dt);
            Learn(Move, 0.9f);
            Learn(Look, 0.6f);
            Learn(Run, 0.5f);
            Learn(Jump, 1f);
            Learn(Glide, 1f);
            Learn(Off, 1f);
            Learn(Soft, 0.8f);
            Learn(Throw, 0.2f);
            Learn(Rise, 1.6f);
            Learn(Shut, 1f);
            Learn(On, 1f);
            Learn(Fast, 0.5f);

            if (!Settings.Hints) { Hush(); return; }
            bool on = Player.Exists && Player.Current.State == MoveState.Attached;
            if (now >= 0)
            {
                if (line.Teaches) age += dt; // what lies under a message is not read yet
                else if (now > Look && !Fits(now)) { Hush(); return; } // and by now it would come too late
                if (Gone(now)) { Hush(); return; }
                if (now > Look && age > ShowFor || now == Off && !on || now == Throw && carried <= 0f) Told();
                return;
            }
            if (played < quiet || line.Busy || VillagerSystem.Talking || !Player.Exists || on && !Fits(Off)) return;
            bool all = true;
            for (int i = 0; i < s_Lessons.Length; i++)
            {
                if (Progress.Has(s_Lessons[i].Flag)) continue;
                all = false;
                if (on != (i == Off) || !Fits(i)) continue;
                now = i;
                age = 0f;
                line.Teach(Words(i), i > Look);
                break;
            }
            finished = all;
        }

        /// <summary>The moment for it is over: nobody runs in the water, and nobody walks softly up to an animal that has left.</summary>
        bool Gone(int i) => (i == Run || i == On || i == Fast) && lifted > 0.8f || i == Fast && alone <= 0f || i == Soft && missed > 2.5f;

        string Words(int i)
        {
            if (i == Soft && GameInput.Gamepad) return "Push the left stick only a little to walk softly. Animals stay longer.";
            if (i == Off && Ridden() is DolphinRide) return "[Interact] let go"; // the same words as at the beginning of the ride
            if (i == Off && Ridden() is Seat) return "[Jump] get up"; // by the fire [Interact] is held to let time pass, and "stop" would sound as if it stopped the time
            return s_Lessons[i].Text;
        }

        /// <summary>What the player is doing, and what is in the way.</summary>
        void Watch(float dt)
        {
            float look = GameInput.LookValue.magnitude; // a mouse gives the way since the last picture, a stick how far it is pushed
            effort[Look] += GameInput.Gamepad ? look * dt : Mathf.Min(look * 0.02f, 0.05f);
            if (GameInput.JumpDown) effort[Jump] = 1f;
            if (!Player.Exists) return;
            IPlayer who = Player.Current;
            bool ground = who.State == MoveState.Ground, swims = who.State == MoveState.Swim;
            float push = who.MoveInput.magnitude;
            Vector3 v = who.Velocity;
            float pace = Mathf.Sqrt(v.x * v.x + v.z * v.z);
            if (who.State == MoveState.Glide) effort[Glide] = 1f;
            rising = who.State == MoveState.Glide && Updraft.At(who.Position, out _) > 1.5f && Updraft.Carry(who.Position, out _) <= 0f ? rising + (push < 0.1f ? 0f : dt) : 0f;
            if (who.State == MoveState.Glide && push < 0.1f && Updraft.At(who.Position, out _) > 1.5f && Updraft.Carry(who.Position, out _) <= 0f) effort[Rise] += dt; // whoever has let go already need not be told
            if (who.State == MoveState.Glide) aloft += Updraft.At(who.Position, out _) > 0.5f ? 0f : dt;
            else
            {
                if (aloft > 0f && who.State == MoveState.Air && GameInput.JumpDown) effort[Shut] = 1f;
                aloft = 0f;
            }
            bool byItself = who is PlayerActor { WalksOn: true };
            stride = ground && push > 0.3f ? stride + dt : 0f;
            lifted = ground ? 0f : lifted + dt; // in the water, in the air or on a seat, but a hop is over before it counts
            held = push > 0.3f && lifted < 0.8f && !byItself && !GameInput.Gamepad ? held + dt : 0f;
            alone = byItself ? alone + dt : 0f;
            weary |= held > 6f;
            if (byItself) effort[On] = 1f;
            if (alone > 0f && who.Hurries) effort[Fast] += dt;
            missed = wary ? 0f : missed + dt;
            if ((ground || swims) && push > 0.3f)
            {
                effort[Move] += dt; // in the water it is the same keys
                if (who.Hurries) effort[Run] += dt; else if (ground) walked += dt;
                if (ground && GameInput.Walk != null && GameInput.Walk.IsPressed()) effort[Soft] += dt;
            }
            bool made = HandItem.Current != null && !(HandItem.Current is BubbleHoop) && !(HandItem.Current is TeaCup); // both can be thrown, but nobody who makes bubbles thinks of that
            carried = made ? carried + dt : 0f;
            if (carried > 0f && GameInput.UseHeld) effort[Throw] += dt;
            if (who.State != MoveState.Attached)
            {
                if (riding > 0f && played - pressed < 1.5f) effort[Off] = 1f; // found the way out alone
                riding = 0f;
                mounted = false;
            }
            else
            {
                if (GameInput.InteractDown || GameInput.JumpDown) pressed = played;
                if (mounted && !GameInput.InteractHeld) riding += dt;
            }
            stuck = ground && push > 0.5f && pace < 0.5f ? stuck + dt : 0f;
            steep = ground && push > 0.5f && pace < 1f && s_Rises ? steep + dt : 0f;
            still = ground && push < 0.1f && pace < 0.2f ? still + dt : 0f;
            free = ground && Interactor.Target == null && Home.Now == null ? free + dt : 0f;
            if (played < nextLook) return;
            nextLook = played + 0.3f;
            if (who.State == MoveState.Attached) mounted = Ridden() != null;
            wary = !Progress.Has(s_Lessons[Soft].Flag) && Time.time - Animal.ScaredAt < 90f && Shy();
            Vector3 p = who.Position, ahead = p + who.Forward * 3.5f;
            Vector3 lean = Island.Ready && p.y < Island.Height(p) + 0.4f ? Island.Normal(p.x, p.z, 0.8f) : Vector3.up;
            s_Rises = lean.y < 0.7f && lean.x * who.Forward.x + lean.z * who.Forward.z < -0.3f; // up there, and as steep as a roof
            // somebody on the way up in the dark. By day one sees where the way goes, and where it ends
            dark = ground && Clock.IsNight && Island.Ready && Island.HasPlace("camp") && !Progress.IsAwake(Landmark.SummitBell) && NextPlace.Pick() == (int)Landmark.SummitBell
                && (Island.FlatDistance("camp", p) < 45f || p.y > 34f && Island.FlatDistance("summit", p) < 130f);
            edge = ground && Island.Ready && p.y - Mathf.Max(Island.Height(ahead.x, ahead.z), Island.WaterLevel(ahead.x, ahead.z, out _)) > 4f;
        }

        static bool s_Rises;

        /// <summary>One of those that run away is in sight, and near.</summary>
        static bool Shy()
        {
            var life = WildlifeSystem.Current;
            if (life == null) return false;
            var all = life.Animals;
            for (int i = 0; i < all.Count; i++)
            {
                Animal a = all[i];
                if (a.Exists && a.Present && !a.Concealed && a.Detail != Detail.Hidden && !(a is Dog) && !(a is Dolphin) && Senses.InSight(a.Position + Vector3.up * 0.3f, 18f)) return true;
            }
            return false;
        }

        /// <summary>On a thing that lets go at a press. A lever or a wheel does not count: there the key is held.</summary>
        static Mount Ridden()
        {
            var all = Interactable.All;
            for (int i = 0; i < all.Count; i++) if (all[i] is Mount m && m != null && m.Ridden) return m;
            return null;
        }

        /// <summary>Is this the moment for it? Whoever never comes into that moment hears it late, but hears it.</summary>
        bool Fits(int i)
        {
            Vector3 who = Player.Exists ? Player.Current.Position : Vector3.zero;
            switch (i)
            {
                case Move: return played > 1.2f && effort[Move] < 0.3f; // whoever has begun to walk has found the keys
                case Look: return played > 3f && effort[Look] < 0.2f;
                case Run: return walked > 12f && stride > 0.4f && Home.Now == null; // on the way somewhere, and not in the water or in a kitchen
                case Jump: return stuck > 0.7f || played > 45f && Home.Now == null && (stride > 0f || still > 0f);
                case Glide: return Progress.Has(s_Lessons[Jump].Flag) && (edge || played > 170f && (free > 1.5f || now == Glide)); // before a hammock or by a fire nobody thinks of flying
                case Off: return riding > 5f && !(Ridden() is OwnBed); // the bed has its own words, and with shut eyes no key does anything
                case Soft: return played > 20f && wary; // something has run away not long ago, and here is one that has not
                case Throw: return carried > 2.5f;
                case Rise: return rising > 0.2f;
                case Dark: return dark;
                case Steep: return steep > 1.6f;
                case Shut: return aloft > 7f && Island.Ready && who.y > Island.Height(who) + 9f; // on a long flight, for whoever wants to come down again
                case On: return weary && held > 0.4f && stride > 0f; // the finger has been on the key for a long time
                case Fast: return alone > 1.5f && stride > 0f && !Player.Current.Hurries;
                case Book: return bookAt > 0f ? played > bookAt : played > 130f && Progress.Now.found.Count > 0;
                default: return still > 4f && played > 75f;
            }
        }

        /// <summary>Something new is in the journal. Its card is on show first.</summary>
        public void Found(Discovery d) { if (bookAt <= 0f) bookAt = played + 6f; }

        /// <summary>The journal or the camera was opened.</summary>
        public void Opened(GameMode mode)
        {
            if (mode == GameMode.Journal) { effort[Book] = 1f; Learn(Book, 1f); }
            else if (mode == GameMode.Photo) { effort[Photo] = 1f; Learn(Photo, 1f); }
        }

        /// <summary>A film begins, or nobody wants to be told anything. What was hardly seen comes back after it.</summary>
        public void Hush()
        {
            if (now < 0) return;
            if (now > Look && age > Enough) { Told(); return; }
            line.Teach(null);
            now = -1;
        }

        void Told()
        {
            Progress.Set(s_Lessons[now].Flag);
            Stop();
        }

        void Learn(int i, float enough)
        {
            if (effort[i] < enough) return;
            effort[i] = 0f;
            if (Progress.Has(s_Lessons[i].Flag)) return;
            Progress.Set(s_Lessons[i].Flag);
            if (now == i) Stop();
        }

        void Stop()
        {
            line.Teach(null);
            now = -1;
            quiet = played + Between;
        }
    }

    /// <summary>What still sleeps, in plain words: which place comes next, where it is, and what there is to do.</summary>
    static class NextPlace
    {
        // the pages of the journal, in the order of Landmark. After them comes the one errand that is left when all six are awake; see also Ways.Names
        static readonly string[] s_Ids = { "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit", "scarf" };
        static readonly string[] s_Where =
        {
            "the windmill, on the hill west of the village", "the Singing Stones, in the meadow north of the village", "the Lake Gate, at the lake in the north-east",
            "the Heart Tree, in the forest in the west", "the lighthouse, on the coast in the east", "the Summit Bell, on top of the mountain in the north",
            "Wren's house in the village, the one with the red letterbox"
        };
        static readonly string[] s_Todo =
        {
            "The windmill has a lever beside its door. Hold [Interact] to pull it.", "Watch and listen to the stones. Then touch them in the same order.", "Press [Interact] at the big wheel. Then walk to push it round.",
            null, "Climb to the top of the lighthouse. Hold [Interact] to turn the lamp wheel.", "Hold [Interact] to pull the log back. Let go, and it rings the bell.",
            "Wren's house is the one with the red letterbox. Go in and lift the scarf."
        };

        // for the page with the map, when the player opens it right there
        static readonly string[] s_Task =
        {
            "Pull the lever beside its door.", "Watch and listen, then repeat the song.", "Push the big wheel in a circle.",
            null, "Climb up and turn the lamp wheel.", "Pull the log back, then let go.",
            "Go into Wren's house and lift the scarf."
        };

        const float Here = 45f, Wood = 75f; // from this near one stands before it. The lights of the Heart Tree are lost further out
        const int Tree = (int)Landmark.GiantTree;
        /// <summary>The scarf for the whale lies ready in Wren's house. One player looked behind four wrong doors and never found it.</summary>
        public const int Errand = 6;
        internal const string Asked = "asked_scarf"; // Wren has asked for it
        static int s_Goal = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_Goal = -1;

        static readonly string[] s_Near = System.Array.ConvertAll(s_Ids, id => "near:" + id); // who has been there may read in the journal how it is woken

        /// <summary>There is still something to do. For the errand: Wren has asked for it, or the player has ridden on the whale and might think that this was all.</summary>
        public static bool Waits(int i) => i == Errand
            ? Progress.Now.whaleAwake && !Progress.Has(SkyWhaleScarf.Worn) && (Progress.Has(Asked) || Progress.Found("sky_back"))
            : i >= 0 && !Progress.IsAwake((Landmark)i);
        static bool Sleeps(int i) => Waits(i) && Island.HasPlace(Spot(i));
        /// <summary>Its name among the places of the island.</summary>
        public static string Spot(int i) => Ways.Names[i];
        /// <summary>The sleeping place the player stands before, or -1.</summary>
        public static int Before()
        {
            if (!Island.Ready || !Player.Exists) return -1;
            int best = -1;
            float least = 1f;
            for (int i = 0; i < s_Ids.Length; i++)
            {
                float d = Sleeps(i) ? Island.FlatDistance(Spot(i), Player.Current.Position) / (i == Tree ? Wood : Here) : least;
                if (d < least) { least = d; best = i; }
            }
            return best;
        }

        /// <summary>The same, and from now on the journal knows that the player was there.</summary>
        public static int Meet()
        {
            int here = Before();
            if (here >= 0 && !Progress.Has(s_Near[here])) Progress.Set(s_Near[here]);
            return here;
        }

        /// <summary>What the journal says about a page. How a place is woken is told only to somebody who has been there: finding out is half the fun.</summary>
        public static string Clue(Discovery d)
        {
            if (Progress.Now.whaleAwake)
            {
                if (d.Id == "sky_back") return "Stand somewhere open and wave. It comes down and takes you along.";
                if (d.Id == "scarf") return Progress.Has(SkyWhaleScarf.Worn) ? "Look up when the whale comes by. It is wearing something." : "The scarf is done. Lift it, in Wren's house with the red letterbox.";
            }
            int i = System.Array.IndexOf(s_Ids, d.Id), end = d.Hint.IndexOf(". ", System.StringComparison.Ordinal);
            return i < 0 || i == Errand || end < 0 || Progress.Has(s_Near[i]) ? d.Hint : d.Hint.Substring(0, end + 1); // Wren knits for everybody to see
        }

        /// <summary>Its page in the journal.</summary>
        public static string Id(int place) => place < 0 ? null : s_Ids[place];
        /// <summary>"the windmill, on the hill west of the village"</summary>
        public static string Where(int place) => s_Where[place];
        /// <summary>For somebody who stands beside it and does not see what to do.</summary>
        public static string Todo(int place) => place == Tree ? s_Lights[Mathf.Min(GiantTree.Home, 2)] : s_Todo[place];
        /// <summary>The same without the keys. Whoever opens the journal beside that place does not ask where it is.</summary>
        public static string Task(int place) => place == Tree ? Todo(Tree) : s_Task[place];
        static readonly string[] s_Lights =
        {
            "Three small lights are lost in this forest. Touch each one, and lead it to the old tree.",
            "Two small lights are still lost in this forest. Touch each one, and lead it to the old tree.",
            "One small light is still lost in this forest. Touch it, and lead it to the old tree."
        };

        /// <summary>The windmill first, it is close and simple. After it whatever is nearest, and the mountain rather later. -1 when nothing sleeps.
        /// What was named once stays the goal until it is awake. Only while somebody stands before another one that sleeps, it is that one.</summary>
        public static int Pick()
        {
            if (!Island.Ready) return -1;
            int here = Before();
            if (here >= 0) return here;
            if (Sleeps(s_Goal) && Progress.WokenCount > 0) return s_Goal;
            return s_Goal = Nearest();
        }

        static int Nearest()
        {
            if (Sleeps(0)) return 0;
            Vector3 p = Player.Exists ? Player.Current.Position : Vector3.zero;
            int best = -1;
            float least = float.MaxValue;
            for (int i = 0; i < s_Ids.Length; i++)
            {
                if (!Sleeps(i)) continue;
                float d = Island.FlatDistance(Spot(i), p);
                if ((Landmark)i == Landmark.SummitBell && d > 120f) d += 150f;
                if (d < least) { least = d; best = i; }
            }
            return best;
        }
    }

    /// <summary>The small red arrow that shows the way to the next place that sleeps. It comes with a plain line of words: after the arrival, after
    /// each place that has woken, and whenever somebody has found nothing new for a while, then a little more rarely each time. The words go after some
    /// seconds, the arrow stays until one is there, but steps back.</summary>
    sealed class LostNeedle
    {
        const float Patience = 75f, Longest = 600f, ShowFor = 25f, First = 60f, ReadFor = 13f, Quiet = 0.55f, Stuck = 40f, Near = 60f, There = 28f, Breath = 1.8f;
        const int Tree = (int)Landmark.GiantTree; // the only place where one has to look for something first

        readonly HintLine line;
        readonly VisualElement needle;
        float quiet, patience = Patience, left, wait = Breath, angle;
        string said;
        int goal, before = -1, told;
        float beside, due, aside, hush;
        bool on, seeks, asked;
        UiMove seen;

        public LostNeedle(VisualElement layer, HintLine line)
        {
            this.line = line;
            needle = Ui.Dress(Ui.Loose(new UiDrawing(Paint)), "needle", layer);
            Ui.Show(needle, false);
        }

        /// <summary>Something new was found: nobody is lost.</summary>
        public void News() { quiet = 0f; patience = Patience; }

        /// <summary>A journey begins or goes on, or a place has woken: say soon what comes next.</summary>
        public void Next() { News(); left = 0f; on = seeks = false; wait = Breath; before = -1; line.Forget(said); }

        /// <summary>It is on the screen, and other things keep away from its corner.</summary>
        public bool Shown => on || seen.Now > 0f;

        /// <summary>There is a speech bubble. Whoever listens is not on the way anywhere.</summary>
        public bool Talks { private get; set; }

        /// <summary>film: say nothing now. loud: the wide letters of a landmark come first.</summary>
        public void Tick(float dt, bool film, bool loud)
        {
            int here = film ? -1 : NextPlace.Meet(); // also for somebody who wants no tips: the journal counts on it
            if (asked != Progress.Has(NextPlace.Asked)) { asked = !asked; if (asked) Next(); } // as soon as Wren has said it
            if (SkyWhale.Ridden) quiet = 0f; // up there nobody is lost
            if (!Settings.Hints || Progress.AllAwake && !NextPlace.Waits(NextPlace.Errand)) { left = quiet = 0f; wait = Settings.Hints ? 0f : Breath; on = false; line.Forget(said); said = null; } // done, so nobody is told to do it. When something turns up later, it can wait
            else if (!film)
            {
                if (left > 0f) left -= dt;
                bool free = !loud && !line.Busy && !line.Read && !VillagerSystem.Talking && Player.Exists && Player.Current.State != MoveState.Attached && !SkyWhale.Ridden;
                if (wait > 0f)
                {
                    if (free && (wait -= dt) <= 0f) Tell(false);
                }
                else if ((quiet += dt) > (here == Tree ? Mathf.Min(patience, seeks ? Patience : 24f) : patience) && free) Tell(true);
                else Arrive(dt, free, here);
            }
            aside = Cam.Rig is CameraRig { Shows: true } ? 2.2f : aside - dt; // it would lie right over what is in the chest, which takes a while to rise
            hush = Talks || VillagerSystem.Talking ? 1.2f : hush - dt; // and not between two sentences
            bool show = on && !film && !loud && hush <= 0f && aside <= 0f && !SkyWhale.Ridden; // up there it would follow the paths of the land below
            if (show && !NextPlace.Waits(goal)) on = show = false;
            Vector3 me = Player.Exists ? Player.Current.Position : Vector3.zero, light = default;
            float near = 7f;
            bool lost = show && seeks && goal == Tree && GiantTree.Lost(me, out light, out near);
            if (lost) show = LandmarkMath.FlatDistance(light, me) > near; // from there one sees it
            else if (show && Left(goal, me) < Seen(goal)) { left = 0f; show = false; if (said != NextPlace.Todo(goal)) line.Forget(said); }
            if (goal == Tree && GiantTree.Leads && said == NextPlace.Todo(Tree)) { line.Forget(said); said = null; } // they know by now
            seen.Go(!show ? 0f : left > 0f ? 1f : Quiet, film ? 0.12f : hush > 0f || loud ? 0.25f : 0.7f); // a caption comes quickly, and it needs this place
            bool moved = seen.Step(dt);
            if (moved) { needle.style.opacity = seen.Now; Ui.Show(needle, seen.Now > 0f); }
            if (seen.Now <= 0f || !Player.Exists) return;
            Camera eye = Ui.Eye;
            if (eye == null) return;
            Vector3 way = (lost ? light : Toward(goal, me)) - me;
            float wish = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg - eye.transform.eulerAngles.y;
            angle += Mathf.DeltaAngle(angle, wish) * (1f - Mathf.Exp(-5f * dt));
            Ui.Turn(needle, angle + 3f * Mathf.Sin(Time.unscaledTime * 2.1f)); // a needle is never quite still
        }

        /// <summary>Somebody stands before a place that sleeps. If it is another one than was named, the arrow and the words follow. Who does not
        /// find out alone what there is to do is told after a while.</summary>
        void Arrive(float dt, bool free, int here)
        {
            if (here != before) { before = here; beside = 0f; told = 0; due = here == Tree ? 7f : Stuck; }
            if (here < 0) { goal = on ? NextPlace.Pick() : goal; return; }
            goal = here;
            beside += dt;
            if (!free || beside < due || here == Tree && GiantTree.Leads) return;
            due = beside + Stuck * ++told; // each time a little later: at the old tree one stays for minutes
            line.Say(said = Words(here), ReadFor);
        }

        /// <summary>What there is to do at a place. Whoever hears of the errand for the first time is told what it is for.</summary>
        static string Words(int place)
        {
            if (place != NextPlace.Errand || Progress.Has(s_Heard)) return NextPlace.Todo(place);
            Progress.Set(s_Heard);
            return Ready;
        }
        static readonly string s_Heard = "hint:" + NextPlace.Id(NextPlace.Errand);
        const string Ready = "Something for the whale lies ready in Wren's house, the one with the red letterbox.";

        static bool Flies(Vector3 me) => Player.Exists && (Player.Current.State == MoveState.Glide || Player.Current.State == MoveState.Air && me.y > Island.Height(me) + 6f);

        /// <summary>So near one sees it oneself. Among the houses of the village only right before the door.</summary>
        static float Seen(int goal) => goal == NextPlace.Errand ? 7f : There;

        /// <summary>Metres to that place, along the way. Below the lake gate one is close to it and still far away.</summary>
        static float Left(int goal, Vector3 me)
        {
            float direct = Island.FlatDistance(NextPlace.Spot(goal), me);
            return Flies(me) ? direct : Mathf.Max(direct, Mathf.Min(Ways.Left(goal, me, Island.Place(NextPlace.Spot(goal))), 9999f));
        }

        /// <summary>On foot the arrow shows the next stretch of the way, round the cliffs and over the bridges. In the air there is only one direction.</summary>
        static Vector3 Toward(int goal, Vector3 me)
        {
            Vector3 there = Island.Place(NextPlace.Spot(goal));
            if (Flies(me) || !Ways.Next(goal, me, out Vector3 next)) return there;
            if (!Below(me, me, 1.55f) && !Below(me, next) && Open(me, next)) return next;
            if (s_Round == goal && Time.time < s_RoundUntil && (s_NoWay || LandmarkMath.FlatDistance(me, s_RoundBy) > 1.2f && Open(me, s_RoundBy))) return s_RoundBy;
            s_NoWay = false;
            if (Aside(goal, me, next, there, out Vector3 side)) { s_Round = goal; s_RoundBy = side; s_RoundUntil = Time.time + 2.5f; return side; }
            // Right beside a fence, or below a bridge, the four metres that one stands in may belong to the other side. Then it is best to go on where some
            // other four metres nearby send one, or first to these themselves: whatever makes the whole way shortest and is open.
            Vector3 best = next;
            float least = float.MaxValue;
            for (int i = 0; i < 25; i++)
            {
                Vector3 middle = Ways.Middle(me + new Vector3(i % 5 - 2, 0f, i / 5 - 2) * Ways.Cell);
                if (Below(me, middle) || !Ways.Next(goal, middle, out Vector3 other) || Below(me, other)) continue;
                float left = Ways.Left(goal, middle, there), far = LandmarkMath.FlatDistance(middle, other), off = LandmarkMath.FlatDistance(me, middle);
                float ahead = left - far + LandmarkMath.FlatDistance(me, other), over = left + off + 2f;
                if (ahead < least && LandmarkMath.FlatDistance(me, other) > 1.2f && Open(me, other)) { least = ahead; best = other; }
                if (over >= least || off < 1.2f || !Open(me, middle)) continue;
                middle.y = Island.Height(middle);
                if (!Open(middle, other)) continue;
                least = over;
                best = middle;
            }
            s_Round = goal;
            s_RoundBy = best;
            s_NoWay = least == float.MaxValue; // as in every closed room
            s_RoundUntil = Time.time + (s_NoWay ? 0.3f : 2.5f);
            return best;
        }

        /// <summary>A notice board or a cart right before one's nose: a few steps to the side are enough, and nobody is sent back because of it.</summary>
        static bool Aside(int goal, Vector3 me, Vector3 next, Vector3 there, out Vector3 side)
        {
            side = default;
            Vector3 way = LandmarkMath.Flat(next - me);
            if (way.sqrMagnitude < 1f || Below(me, me, 1.55f) || Below(me, next)) return false;
            way.Normalize();
            for (float turn = 30f; turn <= 90f; turn += 30f)
            {
                float least = float.MaxValue;
                for (int hand = -1; hand <= 1; hand += 2)
                {
                    Vector3 p = me + Quaternion.Euler(0f, turn * hand, 0f) * way * 2.6f;
                    if (Below(me, p) || !Open(me, p)) continue;
                    p.y = Ground(p, me.y);
                    float left = Ways.Left(goal, p, there);
                    if (left >= least || !Open(p, next)) continue;
                    least = left;
                    side = p;
                }
                if (least < float.MaxValue) return true;
            }
            return false;
        }

        /// <summary>A bridge or a pier is over that place, and what is known about it counts for up there.</summary>
        static bool Below(Vector3 me, Vector3 at, float head = 1.9f)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, me.y + 8f, at.z), Vector3.down, s_Hits, 8f - head, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Deck(s_Hits[i])) return true;
            return false;
        }

        static bool Deck(in RaycastHit hit)
        {
            Collider c = hit.collider;
            if (!s_Decks.TryGetValue(c, out bool deck)) s_Decks.Add(c, deck = c.name.StartsWith("col_deck", System.StringComparison.Ordinal)); // asking for a name makes a new string each time
            return deck;
        }
        static readonly Dictionary<Collider, bool> s_Decks = new Dictionary<Collider, bool>();

        /// <summary>The land there, or the deck of a bridge for somebody who comes along at that height.</summary>
        static float Ground(Vector3 p, float feet)
        {
            float land = Island.Height(p);
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, feet + 1.4f, p.z), Vector3.down, s_Hits, 3f, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (s_Hits[i].point.y > land && Deck(s_Hits[i])) land = s_Hits[i].point.y;
            return land;
        }
        static readonly RaycastHit[] s_Hits = new RaycastHit[12];

        static int s_Round = -1;
        static Vector3 s_RoundBy;
        static float s_RoundUntil;
        static bool s_NoWay; // the last search has found nothing that is open. It is done again when its time is up, not in every picture

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Round = -1; s_RoundUntil = 0f; s_NoWay = false; s_Decks.Clear(); }

        /// <summary>The first metres of that way can be walked, or swum: no wall, no bank too steep to climb, no edge of a pier. What is slim does not count,
        /// one walks round a trunk without being told. Nor does a fence, over which one jumps.</summary>
        static bool Open(Vector3 me, Vector3 to)
        {
            Vector3 way = LandmarkMath.Flat(to - me), end = me + way * Mathf.Min(1f, 4.5f / Mathf.Max(way.magnitude, 0.1f));
            float step = LandmarkMath.FlatDistance(me, end) / 4f, wet = WaterSurface.Depth(me) > 0.9f ? me.y + 1.1f : -1000f, feet = me.y;
            for (int i = 1; i <= 4; i++)
            {
                float next = Mathf.Max(Ground(Vector3.Lerp(me, end, i / 4f), feet), wet - 1.1f);
                if (next - feet > (feet < wet - 0.9f ? wet + 0.45f - feet : 0.95f * step + 0.1f)) return false; // out of the water, or up the slope
                if (wet <= -1000f && feet - next > 1.3f * step + 0.5f) return false;
                feet = next;
            }
            end.y = feet;
            Vector3 high = Vector3.up * Wayfinder.Leap;
            return Free(me, end) || wet <= -1000f && Free(me + high, end + high);
        }

        static bool Free(Vector3 p, Vector3 q)
        {
            const float r = 0.2f; // slimmer than the body, or it would overlook what one leans against
            Vector3 way = q - p, low = p + Vector3.up * (PlayerBody.StepUp + r + 0.05f), high = p + Vector3.up * (PlayerBody.Height - r);
            float far = way.magnitude;
            if (far < 0.01f) return true;
            int n = Physics.CapsuleCastNonAlloc(low, high, r, way / far, s_Hits, far, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Vector3 size = s_Hits[i].collider.bounds.size;
                if (Mathf.Max(size.x, size.z) > 1.3f) return false;
            }
            return true;
        }

        /// <summary>lost: a while has gone by without anything new.</summary>
        void Tell(bool lost)
        {
            quiet = 0f;
            int next = NextPlace.Pick();
            if (next < 0) return;
            goal = next;
            if (lost) patience = Mathf.Min(patience * 2f, Longest);
            int awake = Progress.WokenCount;
            bool begin = awake == 0 && Progress.Now.found.Count == 0 && !lost;
            string todo = Words(next);
            if (!begin) Progress.Set("hint:" + NextPlace.Id(next)); // from now on the map knows as well. A new book stays clean
            if (lost && Island.FlatDistance(NextPlace.Spot(next), Player.Current.Position) < Near)
            {
                if (next == Tree) seeks = true; // from now on the arrow knows where the lights are
                if (next == Tree || Left(next, Player.Current.Position) > Seen(next)) { on = true; left = ShowFor; }
                line.Say(said = todo, ReadFor);
                return;
            }
            left = begin ? First : ShowFor; // bright at first, then quietly
            on = true;
            string where = NextPlace.Where(next);
            said = next == NextPlace.Errand ? Ready
                : next == Tree && GiantTree.Home == 1 ? "Back to the Heart Tree: two lights are still lost in its forest."
                : next == Tree && GiantTree.Home == 2 ? "Back to the Heart Tree: one light is still lost in its forest."
                : begin && next == 0 ? "[Move] walk to the windmill on the hill. The red arrow shows the way."
                : lost || awake == 0 ? "Where to go next: " + where + "."
                : awake == 5 ? "One place left: " + where + "."
                : UiWords.Number(6 - awake) + " places left. Next: " + where + ".";
            line.Say(said, ReadFor);
        }

        static void Paint(Painter2D p, Rect r)
        {
            Vector2 c = r.center;
            float s = Mathf.Min(r.width, r.height) * 0.5f;
            p.fillColor = UiColor.Veil(UiColor.Dusk, 0.32f);
            UiInk.Dot(p, c + new Vector2(1.5f, 3f), s * 0.94f);
            p.fillColor = UiColor.Tag;
            UiInk.Dot(p, c, s * 0.92f);
            UiInk.Pen(p, UiColor.InkSoft, 1.7f);
            p.BeginPath();
            UiInk.Ring(p, c, s * 0.78f, 0.7f, 6);
            p.Stroke();
            // a head and a shaft: a needle with two ends reads as a compass, and three points alone can be read the wrong way round
            p.fillColor = UiColor.Coral;
            p.BeginPath();
            p.MoveTo(c + new Vector2(0f, -s * 0.68f));
            p.LineTo(c + new Vector2(s * 0.46f, -s * 0.02f));
            p.LineTo(c + new Vector2(s * 0.15f, -s * 0.02f));
            p.LineTo(c + new Vector2(s * 0.15f, s * 0.58f));
            p.LineTo(c + new Vector2(-s * 0.15f, s * 0.58f));
            p.LineTo(c + new Vector2(-s * 0.15f, -s * 0.02f));
            p.LineTo(c + new Vector2(-s * 0.46f, -s * 0.02f));
            p.ClosePath();
            p.Fill();
            UiInk.Pen(p, UiColor.Ink, 2.2f);
            p.Stroke();
        }
    }
}
