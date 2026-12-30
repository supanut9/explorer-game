using UnityEngine;

namespace Stillwind
{
    /// <summary>How the journal talks about time and place.</summary>
    static class UiWords
    {
        static readonly string[] s_Numbers = { "None", "One", "Two", "Three", "Four", "Five", "Six" };

        public static string Number(int n) => n >= 0 && n < s_Numbers.Length ? s_Numbers[n] : n.ToString();

        public static string TimeOfDay(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            if (hour < 4.8f) return "in the middle of the night";
            if (hour < 6.2f) return "just before sunrise";
            if (hour < 8.5f) return "early morning";
            if (hour < 11.3f) return "late morning";
            if (hour < 13.2f) return "around noon";
            if (hour < 16.8f) return "afternoon";
            if (hour < 18.4f) return "late afternoon";
            if (hour < 20f) return "at sunset";
            if (hour < 22.5f) return "evening";
            return "late at night";
        }

        public static string Moment() => "day " + Mathf.Max(Clock.Day, 1) + ", " + TimeOfDay(Clock.Hour);

        /// <summary>"17:40"</summary>
        public static string ClockTime(float hour)
        {
            int minutes = Mathf.FloorToInt(Mathf.Repeat(hour, 24f) * 60f);
            return (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }

        // The first place that is close enough gives the name.
        static readonly (string place, float near, string words)[] s_Near =
        {
            ("arrival", 26f, "On the old pier"), ("windmill", 34f, "Below the old windmill"), ("stones", 26f, "At the Singing Stones"),
            ("giant_tree", 34f, "Under the Heart Tree"), ("lighthouse", 34f, "At the lighthouse"), ("summit", 30f, "At the Summit Bell"),
            ("hot_spring", 24f, "By the warm pool"), ("waterfall", 26f, "Beside Lantern Falls"), ("ruins", 30f, "At the old ruins"),
            ("islet", 40f, "On the tiny island"), ("sluice", 24f, "At the Lake Gate"), ("swing", 16f, "By the swing"),
            ("camp", 22f, "At the camp"), ("mill", 20f, "By the river mill")
        };

        public static string Where(Vector3 p)
        {
            if (!Island.Ready) return "Somewhere on the island";
            if (p.y - Island.Height(p) > 45f && p.y > 60f) return "High up in the air";
            foreach (var n in s_Near) if (Island.HasPlace(n.place) && Island.FlatDistance(n.place, p) < n.near) return n.words;
            switch (Island.BiomeAt(p))
            {
                case Biome.Village: return "In Stillwater Village";
                case Biome.Forest: return "In the west forest";
                case Biome.Pines: return "Between the mountain pines";
                case Biome.Snow: return "High up in the snow";
                case Biome.Cherry: return "Under the cherry trees";
                case Biome.Beach: return "On the beach";
                case Biome.Lake: return "At the lake";
                case Biome.Cliffs: return "On the golden cliffs";
                case Biome.Sea: return "Out on the water";
                case Biome.Windmill: return "On windmill hill";
                default: return "In the open meadows";
            }
        }

        /// <summary>"2 hours and 5 minutes", "a few minutes".</summary>
        public static string Duration(double seconds)
        {
            int minutes = (int)(seconds / 60), hours = minutes / 60;
            minutes %= 60;
            if (hours == 0) return minutes < 5 ? "a few minutes" : minutes + " minutes";
            string h = hours == 1 ? "an hour" : hours + " hours";
            return minutes < 5 ? h : h + " and " + minutes + " minutes";
        }
    }
}
