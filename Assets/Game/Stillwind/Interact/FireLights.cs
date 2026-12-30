using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>One thing that burns, as the light system sees it.</summary>
    public sealed class Flame
    {
        public Vector3 At;
        /// <summary>0 out, 1 burning well.</summary>
        public float Power;
        public float Bright = 5f, Range = 7f;
        public Color Colour = new Color(1f, 0.66f, 0.34f);
        /// <summary>A campfire or a brazier, not a lamp.</summary>
        internal bool Big => Range > 10f;
        internal readonly float Seed = Random.value * 100f;
        internal bool Wanted, Lit;
    }

    /// <summary>Real lights cost a lot, so only the nearest flames get one. Glow cards make up for the rest.</summary>
    public sealed class FireLights : MonoBehaviour
    {
        const int Most = 12;
        static readonly List<Flame> s_Flames = new List<Flame>(64);

        sealed class Lamp { public Light light; public Flame flame; public float fade; }
        readonly Lamp[] lamps = new Lamp[Most];
        readonly Flame[] best = new Flame[Most];
        readonly float[] bestAt = new float[Most];
        float choose;

        public static void Add(Flame f) { if (!s_Flames.Contains(f)) s_Flames.Add(f); }
        /// <summary>It has gone out. The light it held is free for another fire.</summary>
        public static void Remove(Flame f) { if (s_Flames.Remove(f)) { f.Power = 0f; f.Wanted = false; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_Flames.Clear();

        void Awake()
        {
            for (int i = 0; i < Most; i++)
            {
                var g = new GameObject("Fire light");
                g.transform.SetParent(transform, false);
                var l = g.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.enabled = false;
                lamps[i] = new Lamp { light = l };
            }
        }

        void OnDisable()
        {
            foreach (var l in lamps)
            {
                if (l == null) continue;
                if (l.flame != null) l.flame.Lit = false;
                l.flame = null;
                l.fade = 0f;
                if (l.light != null) l.light.enabled = false;
            }
        }

        void Update()
        {
            choose -= Time.deltaTime;
            if (choose <= 0f) { choose = 0.25f; Choose(); }
            float t = Time.time, dt = Time.deltaTime, sun = Clock.Daylight * (1f - 0.5f * Weather.Clouds); // next to the sun a fire is small
            foreach (var l in lamps)
            {
                Flame f = l.flame;
                if (f == null) continue;
                l.fade = Mathf.MoveTowards(l.fade, f.Wanted ? 1f : 0f, dt * 2.5f);
                if (l.fade <= 0f && !f.Wanted) { f.Lit = false; l.flame = null; l.light.enabled = false; continue; }
                // Two slow noises and a quick one: a flame breathes, it does not blink.
                float flicker = 0.84f + 0.22f * Mathf.PerlinNoise(t * 2.3f, f.Seed) + 0.10f * Mathf.PerlinNoise(t * 9.1f, f.Seed + 7f);
                // A big one would bleach the ground around it by day, and its own flames would no longer show. A cloud alone does not make a night.
                float day = Mathf.Lerp(f.Big ? 0.09f : 0.34f, 1f, (1f - sun) * (1f - sun));
                float power = f.Bright * f.Power * l.fade * flicker * day;
                l.light.enabled = power > 0.01f;
                if (!l.light.enabled) continue;
                l.light.intensity = power;
                l.light.transform.position = f.At + new Vector3(Mathf.PerlinNoise(t * 3.1f, f.Seed) - 0.5f, 0f, Mathf.PerlinNoise(f.Seed, t * 2.7f) - 0.5f) * 0.06f;
            }
        }

        void Choose()
        {
            int most = Settings.Quality <= 0 ? 6 : Settings.Quality == 1 ? 10 : Most, n = 0;
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            Vector3 eye = Player.Exists ? Player.Current.Position : cam != null ? cam.transform.position : transform.position;
            foreach (var f in s_Flames)
            {
                f.Wanted = false;
                if (f.Power < 0.02f) continue;
                float d = (f.At - eye).magnitude - f.Range - (f.Lit ? 2f : 0f); // a big fire counts as nearer, a burning light keeps its place
                if (d > 110f || n == most && d >= bestAt[n - 1]) continue;
                int k = n < most ? n++ : n - 1;
                for (; k > 0 && bestAt[k - 1] > d; k--) { bestAt[k] = bestAt[k - 1]; best[k] = best[k - 1]; }
                bestAt[k] = d;
                best[k] = f;
            }
            for (int i = 0; i < n; i++) best[i].Wanted = true;
            for (int i = 0; i < n; i++)
            {
                Flame f = best[i];
                best[i] = null;
                if (f.Lit) continue;
                foreach (var l in lamps)
                {
                    if (l.flame != null) continue;
                    l.flame = f;
                    l.fade = 0f;
                    l.light.color = f.Colour;
                    l.light.range = f.Range;
                    f.Lit = true;
                    break;
                }
            }
        }
    }
}
