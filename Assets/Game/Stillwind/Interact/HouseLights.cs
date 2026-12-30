using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Lamps and windows that are built into a model: houses, the well, stalls, bridges, the pier head. The lamps come on
    /// at dusk, each in its own time, windows go dark when people go to bed, and by day nothing glows, unless it pours. Nobody has to touch them.</summary>
    [DisallowMultipleComponent]
    public sealed class HouseLights : MonoBehaviour
    {
        readonly List<Flame> flames = new List<Flame>();
        GlowSwitch lamps, windows;
        float early, late, lamp = -1f, window = -1f, next;
        bool gloomy;

        void Start()
        {
            // Every house keeps its own hours, and the same ones every evening.
            Vector3 p = transform.position;
            early = Mathf.Repeat(p.x * 0.37f + p.z * 0.61f, 1f);
            late = Mathf.Repeat(p.x * 0.83f - p.z * 0.29f, 1f);
            lamps = new GlowSwitch(transform, "lamp_glow");
            windows = new GlowSwitch(transform, "glass_warm");
            var spots = new List<Vector3>();
            lamps.Middles(spots);
            foreach (var at in spots) flames.Add(new Flame { At = at, Bright = 3.4f, Range = 6.5f });
            Show(LampsOn ? 1f : 0f, WindowsOn ? 1f : 0f);
        }

        void OnDisable()
        {
            foreach (var f in flames) FireLights.Remove(f);
            lamp = -1f;
        }

        bool LampsOn => Clock.Hour > 18.6f + early * 0.6f || Clock.Hour < 6.1f - early * 0.4f;

        bool WindowsOn
        {
            get
            {
                float h = Clock.Hour, evening = h < 12f ? h + 24f : h;
                bool up = evening > 18f + early * 1.2f && evening < 22.4f + late * 2.4f; // somebody always reads for too long
                gloomy = Weather.Rain > (gloomy ? 0.25f : 0.5f + late * 0.35f); // one house after another, while the shower grows
                return up || gloomy && h > 7f && h < 19.3f || h > 5.3f + late && h < 7f + early * 0.5f;
            }
        }

        void Update()
        {
            if (Time.time < next || lamps == null) return;
            float a = LampsOn ? 1f : 0f, b = WindowsOn ? 1f : 0f;
            if (lamp == a && window == b) { next = Time.time + 0.4f + early * 0.2f; return; }
            if (lamp < 0f) { Show(a, b); return; }
            Show(Mathf.MoveTowards(lamp, a, Time.deltaTime * 0.9f), Mathf.MoveTowards(window, b, Time.deltaTime * 0.7f));
        }

        void Show(float lampLevel, float windowLevel)
        {
            lamp = lampLevel;
            window = windowLevel;
            lamps.Level = lamp * lamp * (3f - 2f * lamp);
            windows.Level = window * window * (3f - 2f * window) * 0.9f;
            foreach (var f in flames)
            {
                f.Power = lamp;
                if (lamp > 0f) FireLights.Add(f); else FireLights.Remove(f);
            }
        }
    }
}
