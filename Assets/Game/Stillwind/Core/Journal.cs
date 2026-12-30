using System.Collections.Generic;

namespace Stillwind
{
    public enum DiscoveryKind { Landmark, Place, Creature, Play, Sky }

    /// <summary>One page of the explorer's journal.</summary>
    public sealed class Discovery
    {
        public readonly string Id, Title, Hint, Note;
        public readonly DiscoveryKind Kind;
        public Discovery(string id, DiscoveryKind kind, string title, string hint, string note) { Id = id; Kind = kind; Title = title; Hint = hint; Note = note; }
    }

    public static class Journal
    {
        static readonly Dictionary<string, Discovery> s_ById = new Dictionary<string, Discovery>();
        public static readonly List<Discovery> All = new List<Discovery>();

        static void Add(string id, DiscoveryKind k, string title, string hint, string note)
        {
            var d = new Discovery(id, k, title, hint, note);
            All.Add(d);
            s_ById[id] = d;
        }

        public static bool TryGet(string id, out Discovery d) => s_ById.TryGetValue(id, out d);

        static Journal()
        {
            const DiscoveryKind L = DiscoveryKind.Landmark, P = DiscoveryKind.Place, C = DiscoveryKind.Creature, Y = DiscoveryKind.Play, S = DiscoveryKind.Sky;
            Add("windmill", L, "The Old Windmill", "On the hill west of the village. Pull the lever beside its door.", "I pulled one lever, and the whole hill started to breathe.");
            Add("stones", L, "The Singing Stones", "In the meadow north of the village. Watch, listen, repeat the song.", "I played their song back to them. The meadow answered with flowers.");
            Add("sluice", L, "The Lake Gate", "At the lake in the north-east. Push the big wheel in a circle.", "I pushed the big wheel until the water found its way to the sea again.");
            Add("giant_tree", L, "The Heart Tree", "In the forest in the west. Lead three lost lights to the old tree.", "I walked the lights home. The old tree opened its eyes, or so it felt.");
            Add("lighthouse", L, "The East Lighthouse", "On the coast in the east. Climb up and turn the lamp wheel.", "From up there the light reaches every corner of the sea.");
            Add("summit", L, "The Summit Bell", "On top of the mountain in the north. Pull the log back, then let go.", "One note, and the sky was clear.");
            Add("whale", L, "The Island in the Sky", "A big rock floats in the sky. Wake all six places, then look up.", "It was never a rock.");
            Add("village", P, "Stillwater Village", "On the south coast, close to the pier.", "Seven people, one cat, one dog, and a lot of washing.");
            Add("home", P, "The Empty House", "North-west of the well in the village. The door is not locked.", "I left a light on for myself. That was all it took.");
            Add("forest", P, "The West Forest", "Follow the road west from the Singing Stones.", "It's quieter here, and greener.");
            Add("cherry", P, "Cherry Terrace", "Pink trees on the hills in the north-west.", "The petals never stop falling.");
            Add("hot_spring", P, "The Warm Pool", "A little way up the mountain trail. Look for steam.", "The best place on the island for tired feet.");
            Add("waterfall", P, "Lantern Falls", "Below the lake. Open the Lake Gate first, or nothing falls there.", "Loud, cold, wonderful.");
            Add("ruins", P, "The Moss Ruins", "Old walls in the west, behind the Heart Tree.", "Whoever lived here built for ever. Nearly.");
            Add("viewpoint", P, "World's Edge", "High golden cliffs in the north-east.", "After this there is only air. I looked twice.");
            Add("islet", P, "The Tiny Island", "Out in the sea, south-west of the pier. Take a boat.", "A few palm trees and one chest live here.");
            Add("sky_back", P, "Above the Clouds", "Something in the sky can carry you. Wake all six places first.", "I stood on something alive.");
            Add("fox", C, "A Shy Fox", "At the edge of the forest. Walk softly, or it runs away.", "It decided that I am all right.");
            Add("deer", C, "Forest Deer", "Under the trees of the forest. Walk softly.", "She let me stand quite close.");
            Add("rabbit", C, "Meadow Rabbits", "In the long grass of the meadows. Look for ears.", "There, and gone again.");
            Add("sheep", C, "The Hill Sheep", "In the fenced pasture below the windmill. They look like small clouds.", "Very, very soft.");
            Add("cat", C, "The Harbour Cat", "It sleeps somewhere warm in the village.", "It sounds like a small engine when it is happy.");
            Add("ducks", C, "Lake Ducks", "On the lake. They like bread. Everyone knows that.", "They followed me for a while.");
            Add("owl", C, "The Night Owl", "At the gate of the forest, but only after dark.", "It turned its head all the way round.");
            Add("turtle", C, "Sea Turtle", "In the bay off the end of the pier. Swim slowly and wait a little.", "Older than the pier, I think.");
            Add("crab", C, "Beach Crabs", "On the beach. They wave, but they are not being friendly.", "They walk sideways and look angry about it.");
            Add("frog", C, "Lily Frogs", "At the lake in the evening. Listen for them.", "Plop.");
            Add("butterfly", C, "Butterflies", "Stand still between the flowers.", "One sat down on me. I forgot to breathe.");
            Add("fish", C, "Silver Fish", "Stand on the pier and look down.", "They all turn at once.");
            Add("dolphins", C, "Dolphins", "Swim far out to sea and wait. They come, and one holds out its fin.", "They swim better than I do. They were polite about it.");
            Add("glide", Y, "First Flight", "Jump, then jump again in the air.", "Who needs the ground?");
            Add("updraft", Y, "Riding the Rising Air", "Wake the Summit Bell first. Then glide where the cliffs meet the sea.", "Up, and up, and up.");
            Add("skip_stone", Y, "Stone Skipping", "Take a flat stone. Throw it low over calm water.", "My best throw so far. Probably.");
            Add("mushroom", Y, "Mushroom Trampoline", "In the west forest. Jump on one of the big red mushrooms.", "Boing.");
            Add("swing", Y, "The Hill Swing", "A swing hangs on the hill beside the windmill.", "Higher than was wise.");
            Add("snowball", Y, "A Very Large Snowball", "Roll a snowball in the snow. It grows.", "It left without me.");
            Add("boat", Y, "Row, Row", "Take the little boat at the harbour.", "Two oars, one direction. Most of the time.");
            Add("music", Y, "Joining In", "The musician left an instrument out. Play it.", "I only knew three notes. They were the right three.");
            Add("campfire", Y, "Fireside", "Light a campfire after dark.", "Everything sounds closer at night.");
            Add("chest", Y, "Someone's Treasure", "Old chests stand in odd places. Open one.", "Small things that somebody wanted to keep.");
            Add("stargazing", S, "So Many Stars", "At night, lie down somewhere dark.", "I stopped counting at nine hundred.");
            Add("sunrise", S, "First Light", "Be somewhere high before the sun comes up.", "It was worth getting up for.");
            Add("rainbow", S, "After the Rain", "Wake two places, and it can rain. Afterwards look away from the sun.", "It ended behind the windmill.");
            Add("aurora", S, "Green Fire", "Wake the Summit Bell first. On a clear night, look up to the north.", "The sky was moving like water.");
            Add("scarf", S, "It Fits", "Wren is knitting something very long. Wake all six places first.", "Wren's scarf, on the whale. A hundred metres, and not one too many.");
            Add("fireflies", S, "Fireflies", "On quiet nights near the forest.", "They blink back.");
        }
    }
}
