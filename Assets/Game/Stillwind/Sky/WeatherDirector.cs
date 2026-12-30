using UnityEngine;

namespace Stillwind
{
    /// <summary>The island's weather. Hazy and still while the wind sleeps, livelier with every landmark, never sudden.
    /// Writes Weather; the sky, the air and every shader read it from there.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-145)]
    public sealed class WeatherDirector : MonoBehaviour
    {
        const string AuroraShown = "first_aurora_shown";
        const float SnowLow = 78f, SnowHigh = 92f, DeepestSnow = 0.35f; // more fresh snow than this would whiten the meadow seen from the summit

        public static WeatherDirector Current { get; private set; }
        /// <summary>How much harder it blows because of the weather, 0..0.3. Add it to the wind.</summary>
        public static float Storm { get; private set; }

        public WeatherKind Now => m_Cycle.Kind;
        readonly WeatherCycle m_Cycle = new WeatherCycle((uint)System.Environment.TickCount);
        float m_Haze, m_HazeV, m_BowV, m_AuroraV, m_Shown, m_Snow;

        void OnEnable()
        {
            Current = this;
            Progress.Reset += Restore;
            Progress.LandmarkWoken += Woken;
            SummitBell.Rung += Ring;
            Restore();
        }

        void OnDisable()
        {
            Progress.Reset -= Restore;
            Progress.LandmarkWoken -= Woken;
            SummitBell.Rung -= Ring;
            if (Current == this) Current = null;
            Storm = 0f;
        }

        void Restore()
        {
            m_Cycle.Reset();
            m_Haze = Asleep; m_HazeV = m_BowV = m_AuroraV = m_Shown = m_Snow = 0f;
            Weather.Rain = Weather.Snowfall = Weather.Wetness = Weather.SnowCover = Weather.Aurora = Weather.Rainbow = 0f;
            Write(0f);
        }

        void Woken(Landmark l)
        {
            if (l == Landmark.SummitBell) Clear(150f, 12f); // the bell opens the sky
        }

        void Ring() { if (Now != WeatherKind.Clear) Clear(150f, 12f); }

        // ------------------------------------------------------------------ what the game may ask for
        /// <summary>Opens the sky and keeps it open for this long.</summary>
        public void Clear(float seconds, float blend = 15f) => m_Cycle.Turn(WeatherKind.Clear, seconds, blend);

        /// <summary>Rain for this long, then it clears up (with a rainbow when the sun stands low enough).</summary>
        public void StartRain(float seconds, float blend = 15f) => m_Cycle.Turn(WeatherKind.Shower, seconds, blend);

        /// <summary>Any kind of weather, for this long.</summary>
        public void Turn(WeatherKind kind, float seconds, float blend = 15f) => m_Cycle.Turn(kind, seconds, blend);

        /// <summary>A smooth time-lapse to another hour, always forward. 0 seconds jumps there.</summary>
        public void SetHour(float hour, float seconds) { if (SkySystem.Current != null) SkySystem.Current.Travel(hour, seconds); }

        // ------------------------------------------------------------------ every frame
        static float Asleep => 0.30f * Mathf.Clamp01(1f - Progress.WokenCount * 0.5f);

        void Update()
        {
            if (!SkySystem.TimeFlows) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (Clears && m_Cycle.Kind != WeatherKind.Clear) Clear(60f, 20f);
            m_Cycle.Step(dt, Clock.Hour, Progress.WokenCount);
            Write(dt);
        }

        void Write(float dt)
        {
            SkySystem sky = SkySystem.Current;
            float sun = sky != null ? sky.SunHeight : 40f, open = 1f - SkyMath.Smooth(0.62f, 0.84f, m_Cycle.Clouds);
            Weather.Clouds = m_Cycle.Clouds;
            Storm = m_Cycle.Storm;

            // up on the mountain it snows, and a few flakes fall there from any thick cloud
            float height = SkySystem.View().y, mountain = Mountain, snowy = SkyMath.Smooth(SnowLow, SnowHigh, height) * mountain;
            Weather.Snowfall = Mathf.Max(m_Cycle.Falling, 0.22f * SkyMath.Smooth(0.45f, 0.70f, m_Cycle.Clouds)) * snowy;
            Weather.Rain = m_Cycle.Falling * (1f - snowy);

            Weather.Wetness = Mathf.Clamp01(Weather.Wetness + dt * (Weather.Rain > 0.03f ? Weather.Rain / 26f + 0.01f : -(0.35f + 0.65f * open * SkyMath.Smooth(0f, 25f, sun)) / 130f));
            // the shaders know no snow line, so fresh snow only shows while the camera is up there
            m_Snow = Mathf.Clamp(m_Snow + dt * (Weather.Snowfall / 170f - 1f / 900f), 0f, DeepestSnow);
            Weather.SnowCover = m_Snow * SkyMath.Smooth(62f, 90f, height) * mountain;

            float hour = Clock.Hour, mist = SkyMath.Smooth(3.8f, 5.6f, hour) * SkyMath.Smooth(8.4f, 6.4f, hour) * Mathf.Lerp(0.25f, 0.65f, Chance(Clock.Day)) * (1f - m_Cycle.Falling);
            m_Haze = Mathf.SmoothDamp(m_Haze, Asleep, ref m_HazeV, 9f, 10f, dt > 0f ? dt : 1e-4f);
            Weather.Fog = Mathf.Clamp01(Mathf.Max(mist, m_Haze) + m_Cycle.Haze);

            float bow = SkyMath.Smooth(0.18f, 0.60f, m_Cycle.Drops) * open * SkyMath.Smooth(1.5f, 6f, sun) * SkyMath.Smooth(42.5f, 36f, sun);
            Weather.Rainbow = Blend(Weather.Rainbow, bow, ref m_BowV, 3.5f, dt);

            float lights = Progress.IsAwake(Landmark.SummitBell) && sky != null ? SkyMath.Smooth(0.35f, 0.85f, sky.Night) * (1f - SkyMath.Smooth(0.42f, 0.68f, m_Cycle.Clouds)) * (Promised ? 1f : Mathf.Lerp(0.45f, 0.95f, Chance(Clock.Day + 31))) : 0f;
            Weather.Aurora = Blend(Weather.Aurora, lights, ref m_AuroraV, 5f, dt);
            if (Promised) Keep(dt);
        }

        // ------------------------------------------------------------------ the first night after the summit bell always has its lights
        static bool Dark => Clock.Hour > 19.9f || Clock.Hour < 4.6f;
        /// <summary>Tonight the sky stays clear, whoever asks for clouds.</summary>
        internal static bool Clears => Promised && Dark;
        static bool Promised => Progress.IsAwake(Landmark.SummitBell) && !Progress.Has(AuroraShown);

        void Keep(float dt)
        {
            if (Clock.Borrowed) return; // the dial of the camera neither brings this night nor ends it
            if (Dark) { if (Weather.Aurora > 0.6f) m_Shown += dt; }
            else if (m_Shown > 90f) Progress.Set(AuroraShown); // a whole night has shown them; from now on every clear night decides for itself
        }

        static float Mountain => !Island.Ready || !Island.HasPlace("summit") ? 1f : SkyMath.Smooth(230f, 170f, Island.FlatDistance("summit", SkySystem.View()));

        static float Blend(float from, float to, ref float speed, float time, float dt)
        {
            if (dt <= 0f) return from;
            float x = Mathf.SmoothDamp(from, to, ref speed, time, 10f, dt);
            return to <= 0f && x < 0.002f ? 0f : Mathf.Clamp01(x);
        }

        static float Chance(int day) => Mathf.Repeat(Mathf.Sin(day * 12.9898f) * 43758.547f, 1f);
    }
}
