using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    public enum Landmark { Windmill, Stones, Sluice, GiantTree, Lighthouse, SummitBell }

    /// <summary>What the player has done so far. Saved to disk by the save system.</summary>
    public static class Progress
    {
        [Serializable]
        public class State
        {
            public int character;                       // 0 female explorer, 1 male explorer
            public List<int> woken = new List<int>();
            public bool whaleAwake;
            public List<string> found = new List<string>();
            public List<string> flags = new List<string>();
            public float hour = 9.2f;
            public double playSeconds;                  // a float would stand still after some dozen hours
            public Vector3 position;
            public float yaw;
            public bool hasPosition;
        }

        public static State Now = new State();
        public static event Action<Landmark> LandmarkWoken;
        public static event Action<Discovery> Discovered;
        public static event Action WhaleWoken;
        public static event Action Reset;

        public static int WokenCount => Now.woken.Count;
        public static bool AllAwake => Now.woken.Count >= 6;
        public static bool IsAwake(Landmark l) => Now.woken.Contains((int)l);
        public static bool Has(string flag) => Now.flags.Contains(flag);
        public static bool Found(string id) => Now.found.Contains(id);
        public static void Set(string flag) { if (!Now.flags.Contains(flag)) Now.flags.Add(flag); }

        public static void Wake(Landmark l)
        {
            if (IsAwake(l)) return;
            Now.woken.Add((int)l);
            LandmarkWoken?.Invoke(l);
        }

        public static void WakeWhale()
        {
            if (Now.whaleAwake) return;
            Now.whaleAwake = true;
            WhaleWoken?.Invoke();
        }

        /// <summary>Adds an entry to the journal the first time it happens. Safe to call every frame. Behind the title and during a film nobody
        /// discovers anything by chance: only what the film itself is about, with inFilm.</summary>
        public static bool Discover(string id, bool inFilm = false)
        {
            if (Now.found.Contains(id) || Game.Mode == GameMode.Title || (Game.Mode == GameMode.Film && !inFilm)) return false;
            if (!Journal.TryGet(id, out var d)) { Debug.LogWarning($"Unknown discovery '{id}'."); return false; }
            Now.found.Add(id);
            Discovered?.Invoke(d);
            return true;
        }

        public static void Load(State s) { Now = s ?? new State(); Reset?.Invoke(); }
        public static void Clear() { Now = new State { character = Now.character }; Reset?.Invoke(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Now = new State(); LandmarkWoken = null; Discovered = null; WhaleWoken = null; Reset = null; }
    }
}
