using System.Collections.Generic;
using System.Globalization;

namespace Stillwind
{
    /// <summary>Records worth beating, saved with the journal as flags such as "best_skip:9".</summary>
    static class PersonalBest
    {
        // Somebody asks every frame, so the answers are kept until the list of flags is another one.
        static readonly Dictionary<string, float> s_Known = new Dictionary<string, float>();
        static List<string> s_From;
        static int s_Count;

        public static float Of(string what)
        {
            var flags = Progress.Now.flags;
            if (flags != s_From || flags.Count != s_Count) { s_Known.Clear(); s_From = flags; s_Count = flags.Count; }
            if (!s_Known.TryGetValue(what, out float value)) s_Known[what] = value = Look(what);
            return value;
        }

        static float Look(string what)
        {
            string key = "best_" + what + ":";
            foreach (var f in Progress.Now.flags)
                if (f.StartsWith(key, System.StringComparison.Ordinal) && float.TryParse(f.Substring(key.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return v;
            return 0f;
        }

        /// <summary>Remembers a new record. False when the old one stands.</summary>
        public static bool Beat(string what, float value)
        {
            float old = Of(what);
            if (value <= old) return false;
            string key = "best_" + what + ":";
            Progress.Now.flags.RemoveAll(f => f.StartsWith(key, System.StringComparison.Ordinal));
            Progress.Set(key + value.ToString("0.##", CultureInfo.InvariantCulture));
            s_Known.Clear();
            return true;
        }
    }
}
