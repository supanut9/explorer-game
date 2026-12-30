using UnityEngine;

namespace Stillwind
{
    /// <summary>The island's wind. Asleep it barely breathes; every landmark woken makes it stronger.</summary>
    public static class Wind
    {
        /// <summary>Direction the wind blows toward, on the ground plane.</summary>
        public static Vector3 Direction = new Vector3(-0.5f, 0f, 0.8660254f); // in from the sea, up toward the mountain
        /// <summary>About 0.2 asleep, 1 fully awake, up to 1.4 in a storm.</summary>
        public static float Strength = 0.22f;
        /// <summary>Metres the gust pattern has travelled. Shaders use the same number, so sound, cloth and grass agree.</summary>
        public static Vector2 Scroll;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Direction = new Vector3(-0.5f, 0f, 0.8660254f); Strength = 0.22f; Scroll = Vector2.zero;
            Clock.Hour = 9.2f; Clock.DayLength = 1500f; Clock.Paused = false; Clock.Day = 1;
            Weather.Rain = Weather.Snowfall = Weather.Wetness = Weather.SnowCover = Weather.Fog = Weather.Aurora = Weather.Rainbow = 0f;
            Weather.Clouds = 0.42f;
        }

        static byte[] s_Gust; // 256 x 256 copy of the texture the shaders use
        public static void Bind(byte[] gust) => s_Gust = gust != null && gust.Length == 65536 ? gust : null;

        /// <summary>How hard it blows right here, right now (0..about 1.5). Exactly the waves you see in the grass (SwGust in SwGlobals.hlsl).</summary>
        public static float GustAt(Vector3 p)
        {
            float across = p.z * Direction.x - p.x * Direction.z;
            float along = p.x * Direction.x + p.z * Direction.z - Scroll.magnitude;
            float a = Sample(across * 0.0048f, along * 0.0105f);
            float b = Sample(across * 0.0164f + 0.37f, along * 0.0323f + 0.37f);
            return Strength * (0.30f + 1.15f * (a * 0.72f + b * 0.28f));
        }

        static float Sample(float u, float v)
        {
            if (s_Gust == null) return Mathf.PerlinNoise(u * 7f + 100f, v * 7f + 40f);
            u = (u - Mathf.Floor(u)) * 256f - 0.5f;
            v = (v - Mathf.Floor(v)) * 256f - 0.5f;
            int x = Mathf.FloorToInt(u), y = Mathf.FloorToInt(v);
            float fx = u - x, fy = v - y;
            int x0 = x & 255, x1 = (x + 1) & 255, y0 = (y & 255) << 8, y1 = ((y + 1) & 255) << 8;
            float lo = s_Gust[y0 + x0] + (s_Gust[y0 + x1] - s_Gust[y0 + x0]) * fx;
            float hi = s_Gust[y1 + x0] + (s_Gust[y1 + x1] - s_Gust[y1 + x0]) * fx;
            return (lo + (hi - lo) * fy) / 255f;
        }

        public static Vector3 At(Vector3 p) => Direction * GustAt(p);
    }

    /// <summary>Time of day in hours, 0..24, and what that means for the world.</summary>
    public static class Clock
    {
        public static float Hour = 9.2f;
        /// <summary>Real seconds for one island day.</summary>
        public static float DayLength = 1500f;
        public static bool Paused;
        public static int Day = 1;
        /// <summary>The hour it really is. A photographer may try out another one, and that brings no new morning and writes no page.</summary>
        public static float Real => SaveSystem.RealHour ?? Hour;
        /// <summary>Somebody has turned the dial of the camera to another hour, by more than a quarter of one.</summary>
        public static bool Borrowed => Mathf.Abs(Mathf.DeltaAngle(Hour * 15f, Real * 15f)) > 4f;
        /// <summary>0 at night, 1 in full day.</summary>
        public static float Daylight => Mathf.Clamp01(Mathf.InverseLerp(5.2f, 7.4f, Hour)) * Mathf.Clamp01(Mathf.InverseLerp(20.2f, 18.2f, Hour));
        public static bool IsNight => Hour < 5.4f || Hour > 19.8f;
        /// <summary>Strong around sunrise and sunset.</summary>
        public static float Golden => Mathf.Max(Bump(Hour, 6.6f, 1.6f), Bump(Hour, 18.6f, 1.8f));
        static float Bump(float x, float c, float w) => Mathf.Clamp01(1f - Mathf.Abs(x - c) / w);
    }

    /// <summary>Current weather, 0..1 each. The weather system writes it, everything else reads it.</summary>
    public static class Weather
    {
        public static float Rain, Snowfall, Clouds = 0.42f, Wetness, SnowCover, Fog;
        public static float Aurora, Rainbow;
    }
}
