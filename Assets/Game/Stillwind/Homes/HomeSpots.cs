using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A point somebody marked while building a room: a hearth, the seat of a chair, the middle of a window.
    /// In the axes of the room's model; the way it faces is out of the thing and into the room.</summary>
    public readonly struct HomeSpot
    {
        public readonly string Name;
        public readonly Vector3 At;
        public readonly float Yaw;
        /// <summary>Whatever else belongs to it: width and height of a window, radius and colour of a puddle.</summary>
        public readonly float[] More;
        public HomeSpot(string name, Vector3 at, float yaw, float[] more) { Name = name; At = at; Yaw = yaw; More = more; }
        public Quaternion Turn => Quaternion.Euler(0f, Yaw, 0f);
        public Vector3 Facing => Turn * Vector3.forward;
        public float Get(int i, float otherwise) => More != null && i < More.Length ? More[i] : otherwise;
    }

    /// <summary>The list of all marked points, written by the scripts that model the rooms: "home_wren hearth x y z yaw more…".</summary>
    public static class HomeSpots
    {
        const string File = "Stillwind/homes";
        static Dictionary<string, List<HomeSpot>> s_All;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_All = null;

        /// <summary>Everything marked in this home, in the order it was written.</summary>
        public static IReadOnlyList<HomeSpot> Of(string home)
        {
            if (s_All == null) { var text = Resources.Load<TextAsset>(File); s_All = Read(text != null ? text.text : ""); }
            return s_All.TryGetValue(home, out var list) ? list : (IReadOnlyList<HomeSpot>)System.Array.Empty<HomeSpot>();
        }

        public static bool Find(string home, string name, out HomeSpot spot)
        {
            foreach (var s in Of(home)) if (s.Name == name) { spot = s; return true; }
            spot = default;
            return false;
        }

        public static Dictionary<string, List<HomeSpot>> Read(string text)
        {
            var all = new Dictionary<string, List<HomeSpot>>();
            foreach (string line in text.Split('\n'))
            {
                var w = line.Split(new[] { ' ', '\t', '\r' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (w.Length < 5 || w[0][0] == '#') continue;
                var n = new float[w.Length - 2];
                bool good = true;
                for (int i = 0; i < n.Length; i++) good &= float.TryParse(w[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]);
                if (!good) { Debug.LogWarning("homes.txt: this line is no spot: " + line); continue; }
                if (!all.TryGetValue(w[0], out var list)) all[w[0]] = list = new List<HomeSpot>();
                float[] more = null;
                if (n.Length > 4) { more = new float[n.Length - 4]; System.Array.Copy(n, 4, more, 0, more.Length); }
                list.Add(new HomeSpot(w[1], new Vector3(n[0], n[1], n[2]), n.Length > 3 ? n[3] : 0f, more));
            }
            return all;
        }
    }
}
