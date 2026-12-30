using UnityEngine;

namespace Stillwind
{
    public enum WeatherKind { Clear, Fair, Cloudy, LightRain, Shower, Clearing }

    /// <summary>Which weather comes next and how it gets there: always slowly, clouds before the rain and light after it.
    /// Plain numbers without a scene, so tests can run whole days in a moment.</summary>
    public sealed class WeatherCycle
    {
        readonly struct Mood
        {
            public readonly float Clouds, Rain, Haze, Storm, Shortest, Longest, Blend;
            public Mood(float clouds, float rain, float haze, float storm, float shortest, float longest, float blend)
            { Clouds = clouds; Rain = rain; Haze = haze; Storm = storm; Shortest = shortest; Longest = longest; Blend = blend; }
        }

        static readonly Mood[] s_Moods =
        {
            //       clouds  rain  haze  storm   lasts, seconds  blend, seconds
            new Mood(0.17f, 0.00f, 0.00f, 0.00f, 100f, 200f, 34f), // clear
            new Mood(0.38f, 0.00f, 0.00f, 0.00f, 110f, 240f, 28f), // fair
            new Mood(0.64f, 0.00f, 0.05f, 0.04f,  60f, 130f, 26f), // cloudy
            new Mood(0.80f, 0.40f, 0.18f, 0.08f,  50f, 100f, 22f), // light rain
            new Mood(0.94f, 1.00f, 0.32f, 0.28f,  40f,  75f, 18f), // heavy shower
            new Mood(0.50f, 0.00f, 0.06f, 0.04f,  70f, 110f, 24f), // clearing
        };

        public WeatherKind Kind { get; private set; } = WeatherKind.Fair;
        public float Clouds { get; private set; } = 0.38f;
        /// <summary>Everything that falls, rain or snow, 0..1.</summary>
        public float Falling { get; private set; }
        public float Haze { get; private set; }
        /// <summary>How much harder it blows, 0..0.3.</summary>
        public float Storm { get; private set; }
        /// <summary>Drops still hanging in the air: 1 in rain, gone about two minutes after it. Rainbows need them.</summary>
        public float Drops { get; private set; }

        Unity.Mathematics.Random m_Dice;
        float m_Left, m_Blend, m_Shift, m_DryFor, m_CloudsV, m_FallingV, m_HazeV, m_StormV;

        public WeatherCycle(uint seed) { m_Dice = new Unity.Mathematics.Random(seed | 1u); Reset(); }

        public void Reset()
        {
            Kind = WeatherKind.Fair; Clouds = 0.36f; Falling = Haze = Storm = Drops = 0f;
            m_CloudsV = m_FallingV = m_HazeV = m_StormV = m_Shift = 0f; m_Blend = 28f; m_Left = 60f; m_DryFor = 300f;
        }

        /// <summary>Change to this weather now and keep it for a while.</summary>
        public void Turn(WeatherKind kind, float seconds, float blend)
        {
            Kind = kind; m_Left = Mathf.Max(seconds, 1f); m_Blend = Mathf.Clamp(blend, 1f, 60f); m_Shift = 0f;
        }

        /// <summary>woken landmarks 0..6: the more, the livelier. hour of the day: evenings stay open for the sunset, most rain falls in the morning and afternoon.</summary>
        public void Step(float dt, float hour, int woken)
        {
            if (dt <= 0f) return;
            m_Left -= dt;
            if (m_Left <= 0f)
            {
                Kind = Next(hour, woken);
                Mood m = s_Moods[(int)Kind];
                m_Left = m_Dice.NextFloat(m.Shortest, m.Longest) * (woken < 2 ? 1.5f : 1f);
                m_Blend = m.Blend;
                m_Shift = m_Dice.NextFloat(-0.05f, 0.05f);
            }

            Mood goal = s_Moods[(int)Kind];
            float t = m_Blend / 3.3f; // SmoothDamp covers 99 % of the way in 3.3 times this
            Clouds = Mathf.Clamp01(Mathf.SmoothDamp(Clouds, goal.Clouds + m_Shift, ref m_CloudsV, t, 10f, dt));
            // rain waits for the clouds, and stops before they open again
            float wet = goal.Rain * SkyMath.Smooth(0.56f, 0.76f, Clouds);
            Falling = Mathf.Clamp01(Mathf.SmoothDamp(Falling, wet, ref m_FallingV, wet > Falling ? t * 0.8f : t * 0.5f, 10f, dt));
            if (Falling < 0.002f && wet <= 0f) Falling = 0f;
            Haze = Mathf.Clamp01(Mathf.SmoothDamp(Haze, goal.Haze, ref m_HazeV, t, 10f, dt));
            Storm = Mathf.Clamp01(Mathf.SmoothDamp(Storm, goal.Storm, ref m_StormV, t, 10f, dt));
            Drops = Falling > 0.12f ? Mathf.Min(1f, Drops + dt / 14f) : Mathf.Max(0f, Drops - dt / 120f);
            m_DryFor = Falling > 0.12f ? 0f : m_DryFor + dt;
        }

        WeatherKind Next(float hour, int woken)
        {
            float roll = m_Dice.NextFloat();
            if (woken < 1) return roll < 0.75f ? WeatherKind.Fair : WeatherKind.Clear;
            float rain = woken < 2 ? 0f : Appetite(hour) * Mathf.Lerp(0.7f, 1.2f, (woken - 2) / 4f) * Mathf.Clamp(m_DryFor / 420f, 0.15f, 2f);
            switch (Kind)
            {
                case WeatherKind.Shower: return WeatherKind.Clearing;
                case WeatherKind.LightRain: return woken >= 3 && roll < 0.60f * Appetite(hour) ? WeatherKind.Shower : WeatherKind.Clearing;
                case WeatherKind.Cloudy: return roll < rain * 0.65f ? WeatherKind.LightRain : roll < 0.85f ? WeatherKind.Fair : WeatherKind.Clear;
                case WeatherKind.Clearing: return roll < 0.55f ? WeatherKind.Fair : WeatherKind.Clear;
                case WeatherKind.Fair: return roll < rain * 0.30f ? WeatherKind.LightRain : roll < 0.62f - 0.4f * Evening(hour) ? WeatherKind.Cloudy : WeatherKind.Clear;
                default: return roll < 0.70f ? WeatherKind.Fair : roll < 0.90f - 0.2f * Evening(hour) ? WeatherKind.Cloudy : WeatherKind.Clear;
            }
        }

        static float Evening(float hour) => SkyMath.Smooth(16.2f, 17f, hour) * SkyMath.Smooth(21f, 20.2f, hour);

        static float Appetite(float hour)
        {
            float morning = SkyMath.Smooth(5.5f, 7f, hour) * SkyMath.Smooth(10f, 8.6f, hour), afternoon = SkyMath.Smooth(12.5f, 14f, hour) * SkyMath.Smooth(16.6f, 15.8f, hour);
            return Mathf.Max(0.35f * (1f - Evening(hour)), Mathf.Max(morning, afternoon));
        }
    }
}
