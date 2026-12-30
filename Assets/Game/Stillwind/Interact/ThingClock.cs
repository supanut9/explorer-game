using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Runs every Thing near the player and lets the rest sleep. The Interactor brings one along.</summary>
    [DefaultExecutionOrder(-40)]
    public sealed class ThingClock : MonoBehaviour
    {
        static readonly List<Thing> s_All = new List<Thing>(256);
        static readonly List<Thing> s_Awake = new List<Thing>(64);
        int next;

        public static int AwakeCount => s_Awake.Count;
        public static int Count => s_All.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_All.Clear(); s_Awake.Clear(); }

        internal static void Add(Thing t) => s_All.Add(t);

        internal static void Remove(Thing t)
        {
            int i = s_All.IndexOf(t);
            if (i >= 0) { s_All[i] = s_All[s_All.Count - 1]; s_All.RemoveAt(s_All.Count - 1); }
            if (!t.IsAwake) return;
            t.IsAwake = false;
            i = s_Awake.IndexOf(t);
            if (i >= 0) s_Awake[i] = null; // the loop below may be running, it tidies up afterwards
        }

        void OnEnable() => Progress.Reset += StartOver;
        void OnDisable() => Progress.Reset -= StartOver;

        static void StartOver()
        {
            HandItem.TurnOut();
            foreach (var t in s_All.ToArray())
            {
                if (t == null) continue;
                try { t.StartOver(); }
                catch (Exception e) { Debug.LogException(e, t); } // the others still start over
            }
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            LookAround();
            for (int i = 0; i < s_Awake.Count; i++)
            {
                var t = s_Awake[i];
                if (t is null) continue;
                try { t.Run(dt); }
                catch (Exception e)
                {
                    // One broken thing must never stop the others.
                    Debug.LogException(e, t);
                    if (t != null) t.enabled = false;
                }
            }
            for (int i = s_Awake.Count - 1; i >= 0; i--)
            {
                if (s_Awake[i] is object) continue;
                s_Awake[i] = s_Awake[s_Awake.Count - 1];
                s_Awake.RemoveAt(s_Awake.Count - 1);
            }
        }

        // An eighth of the list each frame is enough: nobody walks far in an eighth of a second.
        void LookAround()
        {
            int n = s_All.Count;
            if (n == 0) return;
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            bool someone = Player.Exists;
            if (!someone && cam == null) return;
            Vector3 eye = cam != null ? cam.transform.position : Player.Current.Position;
            Vector3 feet = someone ? Player.Current.Position : eye;
            for (int k = Mathf.Min(n, Mathf.Max(24, n / 8)); k > 0; k--)
            {
                if (next >= s_All.Count) next = 0;
                if (s_All.Count == 0) return;
                var t = s_All[next++];
                Vector3 p = t.transform.position;
                float d = Mathf.Min((p - feet).sqrMagnitude, (p - eye).sqrMagnitude), r = t.WakeRadius;
                if (!t.IsAwake)
                {
                    if (d > r * r && !t.Roams) { t.Dream(); continue; }
                    t.IsAwake = true;
                    s_Awake.Add(t);
                    t.WokeUp();
                }
                else if (!t.Roams)
                {
                    r = r * 1.15f + 3f;
                    if (d < r * r || t.Busy) continue;
                    t.IsAwake = false;
                    t.FellAsleep();
                    int i = s_Awake.IndexOf(t);
                    if (i >= 0) s_Awake[i] = null;
                }
            }
        }
    }
}
