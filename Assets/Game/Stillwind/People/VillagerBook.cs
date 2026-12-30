using System;

namespace Stillwind
{
    public enum Neighbour { Wren, Tam, Ines, Bram, Sol, Juno, Pip }
    public enum Activity { Home, Bench, Well, Fish, Nets, Paint, Log, Fire, Step, Mill, Wheat, Tower, Scope, Marimba, Pan, Run, Hop, Follow }

    public readonly struct Stop
    {
        public readonly float Hour, X, Z, Yaw;
        public readonly Activity Act;
        public Stop(float hour, float x, float z, float yaw, Activity act)
        { Hour = hour; X = x; Z = z; Yaw = yaw; Act = act; }
    }

    /// <summary>Everything a line can depend on. The first six follow Landmark.</summary>
    [Flags]
    public enum Fact
    {
        None = 0, Mill = 1, Stones = 2, Gate = 4, Tree = 8, Lamp = 16, Bell = 32, AllSix = 63,
        Whale = 1 << 6, Called = 1 << 7, Ridden = 1 << 8,
        Morning = 1 << 9, Evening = 1 << 10, Night = 1 << 11, Rain = 1 << 12, Snow = 1 << 13, Storm = 1 << 14,
        Wet = 1 << 15, Music = 1 << 16, Dog = 1 << 17, Again = 1 << 18,
        Apple = 1 << 19, Bread = 1 << 20, Coconut = 1 << 21, Stone = 1 << 22, Snowball = 1 << 23, Gift = Apple | Bread,
        /// <summary>The player has been in their house today while they were out.</summary>
        Visited = 1 << 24,
        /// <summary>The bare corner of the big picture in the studio is painted.</summary>
        Painted = 1 << 25,
        /// <summary>The whale wears its scarf.</summary>
        Scarf = 1 << 26,
        /// <summary>They sit in their own chair, and the player is their guest.</summary>
        AtHome = 1 << 27
    }

    /// <summary>What somebody looks at while they talk about it.</summary>
    public enum Mention { You, Mill, Stones, Gate, Tree, Lamp, Bell, Whale, Sea, Sky, Ground, Square, Camp, Islet, Cliffs, Cherry, Wren, Tam, Ines, Bram, Sol, Juno, Pip }

    /// <summary>In the order in which they are said. News and stories are told once in a journey, all else but goodbye once a day.</summary>
    public enum LineKind { News, Moment, Hint, Story, Talk, Goodbye }

    public readonly struct Line
    {
        public readonly LineKind Kind;
        public readonly Fact Needs, Not;
        /// <summary>How many landmarks have to be awake.</summary>
        public readonly int From;
        /// <summary>A page of the journal that makes this advice old.</summary>
        public readonly string Until;
        public readonly string Text, Gesture;
        public readonly Mention Look;
        public Line(LineKind kind, Fact needs, Fact not, int from, string until, string text, string gesture, Mention look)
        { Kind = kind; Needs = needs; Not = not; From = from; Until = until; Text = text; Gesture = gesture; Look = look; }
    }

    /// <summary>What somebody has said, one bit for each line: in this journey, today, since the player came by.</summary>
    public struct Said
    {
        public ulong Ever, Today, Visit;
        /// <summary>Visits so far. Small talk begins somewhere else each time.</summary>
        public int Turn;
        public void Add(int line) { ulong bit = 1UL << line; Ever |= bit; Today |= bit; Visit |= bit; }
    }

    /// <summary>One villager on paper: where the day goes and what there is to say. No engine in here, so tests can turn its pages without a game.</summary>
    public sealed partial class VillagerBook
    {
        /// <summary>Lines in one visit before they say goodbye. News always gets told.</summary>
        public const int Longest = 7;
        public const int Widest = 84;

        public readonly string Name, Model, Prompt, Share, MetFlag, ToldFlag, Voice, Hello;
        public readonly string[] Bumps;
        public readonly float Pace;
        public readonly Stop[] Day;
        public readonly Line[] Lines;

        VillagerBook(string name, string model, string voice, float pace, Stop[] day, string hello, string[] bumps, Line[] lines)
        {
            Name = name; Model = "villager_" + model; Prompt = "Talk to " + name; Share = "Share it with " + name;
            MetFlag = "met_" + model; ToldFlag = "told_" + model + ":"; Voice = "voice_" + voice; Pace = pace; Day = day;
            Hello = hello; Bumps = bumps; Lines = lines;
        }

        // The last entry is home, also used before breakfast. With the lamp lit its keeper stays up until midnight.
        public Stop At(float hour, bool millAwake = false, bool lampAwake = false)
        {
            int i = Day.Length - 1;
            while (i >= 0 && hour < Day[i].Hour) i--;
            if (i < 0) return Day[Day.Length - 1];
            if (Day[0].Act == Activity.Step && Day[i].Act != Activity.Home)
            {
                if (!millAwake) return Day[0];
                if (i == 0) return Day[1];
            }
            if (lampAwake && Day[0].Act == Activity.Tower && Day[i].Act == Activity.Home) return Day[i - 1];
            return Day[i];
        }

        /// <summary>The next thing to say, or -1 when there is nothing left for this visit. latest is the landmark that woke last.</summary>
        public int Next(Fact now, Fact latest, Predicate<string> found, in Said said)
        {
            int awake = Count((ulong)(now & Fact.AllSix)), length = Count(said.Visit), moments = 0, hints = 0, stories = 0;
            bool parted = false;
            Fact fresh = Fact.None; // news from this visit. What came of it is for another day
            for (int i = 0; i < Lines.Length; i++)
            {
                if ((said.Visit >> i & 1) == 0) continue;
                switch (Lines[i].Kind)
                {
                    case LineKind.News: fresh |= Lines[i].Needs; break;
                    case LineKind.Moment: moments++; break;
                    case LineKind.Hint: hints++; break;
                    case LineKind.Story: stories++; break;
                    case LineKind.Goodbye: parted = true; break;
                }
            }
            int best = -1, lowest = int.MaxValue, n = Lines.Length;
            for (int i = 0; i < Lines.Length; i++)
            {
                ref readonly Line l = ref Lines[i];
                if ((said.Visit >> i & 1) != 0 || !Fits(l, now, awake, found)) continue;
                if (l.Kind != LineKind.News && (parted || length >= Longest && l.Kind != LineKind.Goodbye)) continue;
                if (l.Kind > LineKind.Hint && (l.Needs & fresh) != 0) continue;
                bool ever = (said.Ever >> i & 1) != 0, today = (said.Today >> i & 1) != 0;
                int rank = (int)l.Kind * 4, order = l.Kind < LineKind.Talk ? i : (i + 5 * said.Turn) % (l.Kind == LineKind.Talk ? n : 3);
                switch (l.Kind)
                {
                    case LineKind.News: if (ever) continue; if ((l.Needs & latest) != 0) rank--; break; // the freshest first
                    case LineKind.Moment: if (today || moments >= 2) continue; break;
                    case LineKind.Hint: if (today || hints >= 2) continue; break;
                    case LineKind.Story: if (ever || stories >= 2) continue; break;
                    case LineKind.Talk: if (today) continue; if (ever) rank++; break;
                    default: if (today) rank += 2; else if (ever) rank++; break;
                }
                rank = rank * 100 + order;
                if (rank >= lowest) continue;
                lowest = rank;
                best = i;
            }
            return best;
        }

        /// <summary>Something they would want to talk about before anything else.</summary>
        public bool HasNews(Fact now, in Said said)
        {
            for (int i = 0; i < Lines.Length; i++)
                if (Lines[i].Kind == LineKind.News && (said.Ever >> i & 1) == 0 && (Lines[i].Needs & now) == Lines[i].Needs && (Lines[i].Not & now) == 0) return true;
            return false;
        }

        /// <summary>The line that thanks for something, or -1 when that has been said today.</summary>
        public int Thanks(Fact gift, in Said said)
        {
            for (int i = 0; i < Lines.Length; i++) if ((Lines[i].Needs & gift) != 0 && (said.Today >> i & 1) == 0) return i;
            return -1;
        }

        /// <summary>News from before the first hello, all but the latest. Nobody tells a stranger about last week.</summary>
        public ulong Old(Fact now, Fact latest)
        {
            ulong old = 0;
            for (int i = 0; i < Lines.Length; i++)
            {
                ref readonly Line l = ref Lines[i];
                if (l.Kind == LineKind.News && (l.Needs & Fact.AllSix) != 0 && l.Needs != Fact.AllSix && (l.Needs & now) == l.Needs && (l.Needs & latest) == 0) old |= 1UL << i;
            }
            return old;
        }

        static bool Fits(in Line l, Fact now, int awake, Predicate<string> found) =>
            (l.Needs & now) == l.Needs && (l.Not == Fact.None || (l.Not & now) != l.Not) && awake >= l.From && (l.Until == null || !found(l.Until));

        static int Count(ulong bits)
        {
            int n = 0;
            for (; bits != 0; bits &= bits - 1) n++;
            return n;
        }

        public static VillagerBook For(Neighbour who) => s_Books[(int)who];

        // ---- short forms for the pages below and in VillagerLines.cs
        static Line News(Fact needs, string text, string gesture = null, Mention look = Mention.You) =>
            new Line(LineKind.News, needs, needs == Fact.AllSix ? Fact.Whale : Fact.None, 0, null, text, gesture, look);
        static Line Moment(Fact needs, string text, string gesture = null, Mention look = Mention.You) =>
            new Line(LineKind.Moment, needs, needs == Fact.Morning || needs == Fact.Evening ? Fact.Rain : Fact.None, 0, null, text, gesture, look);
        /// <summary>Leads to a landmark that still sleeps.</summary>
        static Line Hint(Fact asleep, string text, Mention look) => new Line(LineKind.Hint, Fact.None, asleep, 0, null, text, "point", look);
        /// <summary>Leads to something the journal does not know yet.</summary>
        static Line Tip(string until, string text, string gesture = null, Mention look = Mention.You) => new Line(LineKind.Hint, Fact.None, Fact.None, 0, until, text, gesture, look);
        static Line Story(int from, string text, string gesture = null, Mention look = Mention.You, Fact needs = Fact.None, Fact not = Fact.None) =>
            new Line(LineKind.Story, needs, not, from, null, text, gesture, look);
        static Line Talk(string text, string gesture = null, Mention look = Mention.You, Fact needs = Fact.None) => new Line(LineKind.Talk, needs, Fact.None, 0, null, text, gesture, look);
        static Line Goodbye(string text, string gesture = "wave", Fact needs = Fact.None, Fact not = Fact.None) => new Line(LineKind.Goodbye, needs, not, 0, null, text, gesture, Mention.You);

        static readonly VillagerBook[] s_Books =
        {
            new("Wren", "elder", "mid", 1.05f, new Stop[] {
                new(6.3f, 3.38f, -197.3f, 200, Activity.Bench), new(11.5f, -14.3f, -199, 285, Activity.Well),
                new(16, 4.28f, -218.36f, 340, Activity.Bench), new(19.9f, 9.7f, -177.7f, 5, Activity.Home) },
                "Wren. Sit with me on the bench sometime. It knows a good story.",
                new[] { "Steady on, both of us.", "I was standing here first. By about sixty years." }, Wren()),

            new("Tam", "fisher", "low", 1.55f, new Stop[] {
                new(5.1f, 7.3f, -268, 165, Activity.Fish), new(11.8f, 14, -237, 160, Activity.Nets),
                new(15, 7.3f, -268, 165, Activity.Fish), new(17.8f, 28.2f, -229.77f, 190, Activity.Bench),
                new(20.3f, 32.4f, -234.4f, 10, Activity.Home) },
                "Tam. I fish. If my float goes under, I could use another pair of hands.",
                new[] { "Nearly had a bite.", "That's one way to say hello." }, Tam()),

            new("Ines", "painter", "high", 1.42f, new Stop[] {
                new(6.8f, 12.9f, 79.2f, 182, Activity.Paint), new(12.6f, 0.19f, 85.49f, 5, Activity.Log),
                new(14, 12.9f, 79.2f, 182, Activity.Paint), new(18, 0, 89.6f, 180, Activity.Fire),
                new(21, 7, 84.7f, 115, Activity.Home) },
                "Ines. That's a good face for paint. Come stand by the easel sometime.",
                new[] { "That'll be a bird, then.", "Mind the wet side. That's all of me." }, Ines()),

            new("Bram", "miller", "low", 1.64f, new Stop[] {
                new(5.7f, -93.32f, -180.91f, 150, Activity.Step), new(6, -92, -183, 330, Activity.Mill),
                new(9.8f, -57, -166, 250, Activity.Wheat), new(11, -92, -183, 330, Activity.Mill),
                new(13, -52, -160, 250, Activity.Wheat), new(14.7f, -92, -183, 330, Activity.Mill),
                new(16, -60, -163, 250, Activity.Wheat), new(17, -92, -183, 330, Activity.Mill),
                new(19.3f, -42.5f, -210, 270, Activity.Home) },
                "Bram. Listen a moment. You can hear quite a lot in a handful of flour.",
                new[] { "Mind the sack.", "No harm done. I'm well padded." }, Bram()),

            new("Sol", "keeper", "mid", 1.58f, new Stop[] {
                new(5.3f, 244, -216, 70, Activity.Tower), new(10.3f, 250, -222.5f, 178, Activity.Scope),
                new(14, 244, -216, 70, Activity.Tower), new(17.5f, 250, -222.5f, 178, Activity.Scope),
                new(21.6f, 245.6f, -215.65f, 70, Activity.Home) },
                "Sol, keeper of the lamp. I've counted every step up there. Several times.",
                new[] { "One step back.", "Collision, minor, nobody hurt. I'll log it." }, Sol()),

            new("Juno", "musician", "mid", 1.72f, new Stop[] {
                new(7, -8.2f, -218.85f, 208, Activity.Marimba), new(11, -12.6f, -212.4f, 80, Activity.Pan),
                new(14, -8.2f, -218.85f, 208, Activity.Marimba), new(18, -12.6f, -212.4f, 80, Activity.Pan),
                new(20.5f, -13.4f, -179.7f, 350, Activity.Home) },
                "Juno. The drum and the marimba are on the square. By day, play one. I'll join in.",
                new[] { "A little ahead of the beat.", "And that was the drum solo." }, Juno()),

            new("Pip", "kid", "high", 3.65f, new Stop[] {
                new(6.1f, 7, -202, 120, Activity.Run), new(10, -14, -200, 295, Activity.Well),
                new(10.12f, -8, -216, 150, Activity.Run), new(15, -14, -200, 295, Activity.Well),
                new(15.1f, 8, -210, 25, Activity.Run), new(19.6f, 30, -189, 50, Activity.Home) },
                "I'm Pip. Bet you can't catch me. Nobody can. I've checked.",
                new[] { "You bumped into me. That counts as tag.", "Tag. Sort of." }, Pip())
        };

        internal const string Listen = "Look. A handful of flour shows you which way the wind blows.";
        internal const string NameStar = "Name a star";
        internal const string NamedStar = "A good name. I'll write it down before somebody else takes it.";
        internal const string Pull = "Help pull";
        internal const string Pose = "Let Ines paint you";
        internal const string Wait = "Stand still for four seconds. You may blink.";
        internal const string Tut = "You moved. Now you have two noses. I'll wait.";
        internal const string BetterNose = "There. I kept the better nose.";
        internal const string Blurred = "Never mind. I'll call it 'Picture of the Wind'.";
        internal const string Tag = "Play catch with Pip";
        internal const string Race = "Catch me! Try to keep up.";
        internal const string Caught = "You got me. Now I catch you.";
        internal const string Even = "Got you! Now we are even.";
        internal const string Rest = "Enough. I wasn't even running properly.";
        internal const string Finished = "There. You are very good at standing still.";
        internal static readonly string[] Legend = {
            "My mother said a whale once came ashore to hear the island sing.",
            "The tide went out. She stayed, floating a little higher each year.",
            "One by one the sounds fell quiet, and moss grew along her back.",
            "Six things fell asleep on this island, and so did the sky.",
            "Wake them all. Then look up. She always loved a good song." };
        // The same story, for somebody who already knows how it ends.
        internal static readonly string[] LegendAwake = {
            "You know the end now. It begins with a whale who came to hear the island sing.",
            "The island went quiet, so she slept. The moss kept her warm like a blanket.",
            "Then somebody woke six things, one after the other, and she heard them.",
            "I told that story for years. I never knew how loud she is.",
            "So that's the end of it. It never had one before. Thank you." };
        internal static readonly string[] Catches = {
            "Enormous. Good thing we let it go. We'd have needed another pier.",
            "A boot. A left one.", "A bottle. The letter inside got wet.", "Seaweed. My biggest so far." };
        internal static readonly string[] Stars = { "The Spare Button", "Low Water", "The Late Boat", "The Brass Thimble", "West of Tea" };
        internal static readonly Stop[] Circuit = {
            new(0, 9, -213, 190, Activity.Run), new(0, 4.3f, -218.35f, 340, Activity.Hop),
            new(0, -6, -215, 295, Activity.Run), new(0, -12, -206, 315, Activity.Run),
            new(0, -14, -200, 285, Activity.Well), new(0, -4, -198, 80, Activity.Run),
            new(0, 3.4f, -197.32f, 200, Activity.Hop), new(0, 9, -203, 135, Activity.Run) };
    }
}
