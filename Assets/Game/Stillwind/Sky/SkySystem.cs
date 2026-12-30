using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Turns the hour and the weather into sun, moon, sky colours, ambient light and fog. Put it on one empty GameObject:
    /// clouds, weather, discoveries and everything that drifts through the air are added with it.</summary>
    [ExecuteAlways, DisallowMultipleComponent, DefaultExecutionOrder(-140)]
    [RequireComponent(typeof(CloudPanorama), typeof(AirParticles)), RequireComponent(typeof(WeatherDirector), typeof(SkyWatcher))]
    public sealed class SkySystem : MonoBehaviour
    {
        [Tooltip("The one directional light. Empty: the scene's own is used, or one is made.")] public Light sun;
        [Header("Scene view only")]
        [Range(0f, 24f)] public float previewHour = 9.2f;
        [Range(0f, 1f)] public float previewClouds = 0.42f, previewRain, previewFog, previewAurora, previewRainbow;

        public static SkySystem Current { get; private set; }
        /// <summary>How much of the usual haze is wanted: less for a film that looks at the island from far away. Less comes at once, more comes slowly.</summary>
        internal static float Haze = 1f;
        float m_Haze = 1f;
        /// <summary>True directions to sun and moon, also while they are below the horizon.</summary>
        public Vector3 SunDirection { get; private set; } = Vector3.up;
        public Vector3 MoonDirection { get; private set; } = Vector3.down;
        /// <summary>Degrees above the horizon.</summary>
        public float SunHeight { get; private set; } = 45f;
        /// <summary>0 while the sun is up, 1 when all the stars are out.</summary>
        public float Night { get; private set; }
        /// <summary>0 open sky, 1 closed cloud cover.</summary>
        public float Overcast { get; private set; }
        public bool Travelling => m_LapseSeconds > 0f;

        const float Latitude = 42f, SunNoon = 12.5f, SunTilt = 10f, MoonNoon = 0.5f, MoonTilt = -2f;
        static readonly Vector3 s_Pole = new Vector3(0f, Mathf.Sin(Latitude * Mathf.Deg2Rad), Mathf.Cos(Latitude * Mathf.Deg2Rad));
        static readonly Quaternion s_StarTilt = Quaternion.AngleAxis(63f, new Vector3(0.31f, 0.52f, 0.795f).normalized);

        static readonly int Top_ = Shader.PropertyToID("_SwSkyTop"), Mid_ = Shader.PropertyToID("_SwSkyMid"), Low_ = Shader.PropertyToID("_SwSkyLow"),
            Glow_ = Shader.PropertyToID("_SwGlow"), SunDir_ = Shader.PropertyToID("_SwSunDir"), AmbTop_ = Shader.PropertyToID("_SwAmbTop"), AmbMid_ = Shader.PropertyToID("_SwAmbMid"),
            AmbLow_ = Shader.PropertyToID("_SwAmbLow"), Fog_ = Shader.PropertyToID("_SwFog"), Weather_ = Shader.PropertyToID("_SwWeather"),
            CloudSun_ = Shader.PropertyToID("_SwCloudSun"), CloudSoft_ = Shader.PropertyToID("_SwCloudSoft"), CloudSky_ = Shader.PropertyToID("_SwCloudSky"),
            Disc_ = Shader.PropertyToID("_SwSunDisc"), Tint_ = Shader.PropertyToID("_SwSunTint"), Moon_ = Shader.PropertyToID("_SwMoonDisc"), Phase_ = Shader.PropertyToID("_SwMoonPhase"),
            Night_ = Shader.PropertyToID("_SwNight"), Dusk_ = Shader.PropertyToID("_SwDusk"), Belt_ = Shader.PropertyToID("_SwBelt"), Turn_ = Shader.PropertyToID("_SwStarTurn"),
            Stars_ = Shader.PropertyToID("_SwStarTex"), Head_ = Shader.PropertyToID("_SwMeteorHead"), Tail_ = Shader.PropertyToID("_SwMeteorTail"), Scroll_ = Shader.PropertyToID("_SwScroll");

        readonly SkyPalette m_Palette = new SkyPalette();
        readonly SkyReflection m_Reflection = new SkyReflection();
        CloudPanorama m_Clouds;
        Material m_Sky;
        Texture2D m_Stars;
        GameObject m_OwnLight;
        float m_LapseSeconds, m_LapseAt, m_LapseWay, m_SeenHour, m_MeteorAt = -1f, m_MeteorWait = 9f;
        int m_Rush; // frames in which the clouds are still painted faster, because the hour runs
        Vector3 m_MeteorFrom, m_MeteorTo, m_Seen;
        double m_LastDraw;

        void OnEnable()
        {
            Current = this;
            Haze = m_Haze = 1f;
            m_Clouds = GetComponent<CloudPanorama>();
            Progress.Reset += Restore;
            RenderPipelineManager.beginContextRendering += OnDraw;
            if (Application.isPlaying) Restore();
        }

        void OnDisable()
        {
            Progress.Reset -= Restore;
            RenderPipelineManager.beginContextRendering -= OnDraw;
            if (Current == this) Current = null;
            if (m_Sky != null && RenderSettings.skybox == m_Sky) RenderSettings.skybox = null;
            m_Reflection.Dispose();
            Kill(m_Sky); Kill(m_Stars); Kill(m_OwnLight);
        }

        internal static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        // ------------------------------------------------------------------ time
        void Restore()
        {
            Clock.Hour = Mathf.Repeat(Progress.Now.hour, 24f);
            m_LapseSeconds = 0f;
            if (m_Clouds != null) m_Clouds.Refresh();
        }

        /// <summary>A smooth time-lapse to another hour, always forward. 0 seconds jumps there.</summary>
        public void Travel(float hour, float seconds)
        {
            float way = Mathf.Repeat(hour - Clock.Hour, 24f);
            m_LapseSeconds = 0f;
            if (way < 0.01f) return;
            if (seconds <= 0f) { Advance(way); if (m_Clouds != null) m_Clouds.Refresh(); return; }
            m_LapseWay = way; m_LapseSeconds = seconds; m_LapseAt = 0f;
        }

        void Turn(float dt)
        {
            if (m_LapseSeconds <= 0f) { if (!Clock.Paused) Advance(dt * 24f / Mathf.Max(Clock.DayLength, 1f)); return; }
            float before = SkyMath.Ease(m_LapseAt / m_LapseSeconds);
            m_LapseAt = Mathf.Min(m_LapseAt + dt, m_LapseSeconds);
            Advance((SkyMath.Ease(m_LapseAt / m_LapseSeconds) - before) * m_LapseWay);
            if (m_LapseAt >= m_LapseSeconds) m_LapseSeconds = 0f;
        }

        static void Advance(float hours)
        {
            Clock.Hour += hours;
            while (Clock.Hour >= 24f) { Clock.Hour -= 24f; Clock.Day++; }
        }

        internal static bool TimeFlows => Game.Mode == GameMode.Play || Game.Mode == GameMode.Film || Game.Mode == GameMode.Title;

        void Update()
        {
            if (!Application.isPlaying) return;
            float dt = Time.deltaTime;
            if (TimeFlows) Turn(dt);
            if (Game.Mode == GameMode.Play) Progress.Now.hour = Clock.Hour; // the title and the photo mode only borrow the clock
            Watch();
            Apply(View(), TimeFlows ? dt : 0f);
        }

        // Others move the clock too: the title cuts to another hour, a seat lets time pass, the photo mode has a dial.
        void Watch()
        {
            float way = Mathf.Abs(Mathf.DeltaAngle(m_SeenHour * 15f, Clock.Hour * 15f)) / 15f;
            m_SeenHour = Clock.Hour;
            if (way > 0.5f && m_Rush < 60 && Game.Mode != GameMode.Photo && m_Clouds != null) m_Clouds.Refresh();
            m_Rush = way > 0.002f ? 90 : Mathf.Max(m_Rush - 1, 0);
        }

        void OnDraw(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (Application.isPlaying)
            {
                // The lens moves after the sky has been set. After a cut to another place the clouds of the old one would hang there for one frame, smeared.
                if (cameras.Count > 0 && cameras[0] == Eye() && (View() - m_Seen).sqrMagnitude > 150f * 150f) Apply(View(), 0f);
                return;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = Mathf.Clamp((float)(now - m_LastDraw), 0f, 0.1f);
            m_LastDraw = now;
            Clock.Hour = Mathf.Repeat(previewHour, 24f);
            Weather.Clouds = previewClouds; Weather.Rain = Weather.Wetness = previewRain; Weather.Fog = previewFog; Weather.Aurora = previewAurora; Weather.Rainbow = previewRainbow;
            Weather.Snowfall = Weather.SnowCover = 0f;
            Vector3 eye = View();
            foreach (Camera c in cameras) if (c != null && (c.cameraType == CameraType.SceneView || c.cameraType == CameraType.Game)) { eye = c.transform.position; break; }
            Apply(eye, dt);
        }

        // ------------------------------------------------------------------ light
        static Vector3 Across(float hour, float noon, float tilt)
        {
            const float lat = Latitude * Mathf.Deg2Rad;
            float turn = (hour - noon) * 15f * Mathf.Deg2Rad, d = tilt * Mathf.Deg2Rad;
            float up = Mathf.Sin(d), flat = Mathf.Cos(d) * Mathf.Cos(turn);
            return new Vector3(-Mathf.Cos(d) * Mathf.Sin(turn), Mathf.Sin(lat) * up + Mathf.Cos(lat) * flat, Mathf.Cos(lat) * up - Mathf.Sin(lat) * flat);
        }

        /// <summary>The camera the player looks through. May be null.</summary>
        internal static Camera Eye()
        {
            Camera cam = Cam.Rig?.Camera;
            return cam != null ? cam : Camera.main;
        }

        internal static Vector3 View()
        {
            Camera cam = Eye();
            return cam != null ? cam.transform.position : new Vector3(0f, 20f, -200f);
        }

        void Apply(Vector3 eye, float dt)
        {
            m_Seen = eye;
            float hour = Clock.Hour;
            Vector3 s = SunDirection = Across(hour, SunNoon, SunTilt), m = MoonDirection = Across(hour, MoonNoon, MoonTilt);
            SunHeight = Mathf.Asin(Mathf.Clamp(s.y, -1f, 1f)) * Mathf.Rad2Deg;
            float moonHeight = Mathf.Asin(Mathf.Clamp(m.y, -1f, 1f)) * Mathf.Rad2Deg;
            bool day = hour >= SkyPalette.SunTakesOver && hour < SkyPalette.MoonTakesOver;
            float daylight = day ? SkyMath.Smooth(SkyPalette.SunTakesOver, 6.6f, hour) * SkyMath.Smooth(SkyPalette.MoonTakesOver, 18.2f, hour) : 0f;
            Night = SkyMath.Smooth(-1f, -12f, SunHeight);
            float rain = Mathf.Clamp01(Weather.Rain + Weather.Snowfall), fog = Weather.Fog;
            float grey = Overcast = SkyMath.Smooth(0.55f, 1f, Weather.Clouds);

            var p = m_Palette;
            p.Read(hour);
            p.Bend(grey, rain);

            Vector3 lamp = day ? s : m;
            SetGlobal(Top_, p.Top); SetGlobal(Mid_, p.Mid); SetGlobal(Low_, p.Low); SetGlobal(Glow_, p.Glow, p.GlowStrength);
            SetGlobal(SunDir_, lamp, daylight);
            SetGlobal(AmbTop_, p.AmbTop); SetGlobal(AmbMid_, p.AmbMid); SetGlobal(AmbLow_, p.AmbLow);
            float thick = Mathf.Max(fog, rain);
            m_Haze = Haze < m_Haze ? Haze : Mathf.MoveTowards(m_Haze, Haze, Time.deltaTime * 0.12f);
            Shader.SetGlobalVector(Fog_, new Vector4(0.0016f * m_Haze * (1f + 3f * fog + 1.6f * rain + 0.4f * grey), 0.012f * (1f - 0.35f * thick), 25f * (1f - 0.6f * fog), 0.92f + 0.05f * thick));
            Shader.SetGlobalVector(Weather_, new Vector4(Weather.Wetness, Weather.Rain, Weather.SnowCover, Weather.Clouds));

            // the silver lining follows the lamp, so it goes out while sun and moon change places
            float swap = Mathf.Min(Mathf.Abs(hour - SkyPalette.SunTakesOver), Mathf.Abs(hour - SkyPalette.MoonTakesOver));
            SetGlobal(CloudSun_, p.CloudSun, 1.3f * (1f - 0.6f * grey) * SkyMath.Smooth(0f, 0.45f, swap));
            SetGlobal(CloudSoft_, p.CloudSoft, 0.00016f * (1f + 2f * fog + 2f * rain));
            SetGlobal(CloudSky_, p.CloudSky, Mathf.Lerp(0.60f, 0.16f, Night) * (1f - 0.7f * SkyMath.Smooth(0.5f, 0.95f, Weather.Clouds)));
            SetGlobal(Disc_, s, 9f * SkyMath.Smooth(-2f, 6f, SunHeight) + 2.2f * SkyMath.Smooth(-2.5f, -0.5f, SunHeight));
            SetGlobal(Tint_, day ? p.Light : new Vector3(1f, 0.4f, 0.2f));

            // the moon takes eight nights from full to a slim crescent and back: it never goes out, and changes too slowly to see
            float nights = Clock.Day - 2 + hour / 24f, phase = 0.35f + 0.95f * (1f - Mathf.Cos(nights * Mathf.PI / 4f));
            Vector3 toSun = (s - m * Vector3.Dot(s, m)).normalized;
            SetGlobal(Moon_, m, Mathf.Lerp(0.45f, 1.15f, Night) * SkyMath.Smooth(-4f, 2f, moonHeight));
            SetGlobal(Phase_, toSun * Mathf.Sin(phase) - m * Mathf.Cos(phase), 0.035f * Night);
            Shader.SetGlobalVector(Night_, new Vector4(Night, 0f, 0f, Weather.Rainbow));
            SetGlobal(Dusk_, p.Dusk, 7f);
            SetGlobal(Belt_, p.Belt, p.Belt.x + p.Dusk.x);
            Matrix4x4 stars = Matrix4x4.Rotate(s_StarTilt * Quaternion.AngleAxis(-((Clock.Day % 1000) * 24f + hour) * 7.5f, s_Pole));
            Shader.SetGlobalMatrix(Turn_, stars);
            Meteor(dt, eye);

            Vector4 scroll = Shader.GetGlobalVector(Scroll_);
            if (m_Clouds != null) m_Clouds.Paint(eye, new Vector2(scroll.z, scroll.w), lamp, stars, Night, m_Rush > 0, dt);
            Shine(lamp, day, p, grey, rain);
            m_Reflection.Update(p, lamp);
        }

        static void SetGlobal(int id, Vector3 v, float w = 0f) => Shader.SetGlobalVector(id, new Vector4(v.x, v.y, v.z, w));

        // Now and then something falls out of the sky, quietly.
        void Meteor(float dt, Vector3 eye)
        {
            const float seconds = 0.95f;
            float light = 0f;
            if (m_MeteorAt < 0f)
            {
                m_MeteorWait -= dt;
                if (m_MeteorWait <= 0f && Night > 0.6f && Application.isPlaying)
                {
                    float yaw = Random.value * 360f, pitch = Random.Range(28f, 62f);
                    m_MeteorFrom = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                    m_MeteorTo = Quaternion.Euler(-pitch + Random.Range(9f, 20f), yaw + Random.Range(-26f, 26f), 0f) * Vector3.forward;
                    m_MeteorAt = 0f;
                }
            }
            else
            {
                m_MeteorAt += dt / seconds;
                light = Mathf.Sin(Mathf.Clamp01(m_MeteorAt) * Mathf.PI) * 1.7f;
                if (m_MeteorAt >= 1f) { m_MeteorAt = -1f; m_MeteorWait = Random.Range(12f, 45f); light = 0f; }
            }
            float t = Mathf.Max(m_MeteorAt, 0f);
            SetGlobal(Head_, Vector3.Slerp(m_MeteorFrom, m_MeteorTo, t).normalized, light);
            SetGlobal(Tail_, Vector3.Slerp(m_MeteorFrom, m_MeteorTo, t - 0.34f).normalized);
        }

        void Shine(Vector3 lamp, bool day, SkyPalette p, float grey, float rain)
        {
            if (sun == null) FindLight();
            if (sun != null)
            {
                float height = Mathf.Asin(Mathf.Clamp(lamp.y, -1f, 1f)) * Mathf.Rad2Deg;
                // never flatter than this: shadows would be kilometres long and flicker
                float flat = Mathf.Sqrt(lamp.x * lamp.x + lamp.z * lamp.z), low = Mathf.Max(height, 6.5f) * Mathf.Deg2Rad;
                Vector3 from = new Vector3(lamp.x / flat * Mathf.Cos(low), Mathf.Sin(low), lamp.z / flat * Mathf.Cos(low));
                sun.transform.rotation = Quaternion.LookRotation(-from, Vector3.up);
                sun.color = Gamma(p.Light);
                sun.intensity = p.Intensity;
                sun.shadowStrength = Mathf.Lerp(0.5f, day ? 0.97f : 0.86f, SkyMath.Smooth(-5f, 3f, height)) * (1f - 0.3f * grey) * (1f - 0.55f * rain); // nothing throws a sharp shadow while it pours
                if (RenderSettings.sun != sun) RenderSettings.sun = sun;
            }
            if (m_Sky == null)
            {
                Shader shader = Bank.Shader("Stillwind/Sky");
                if (shader != null) m_Sky = new Material(shader) { name = "Stillwind Sky", hideFlags = HideFlags.HideAndDontSave };
            }
            if (m_Stars == null)
            {
                m_Stars = new Texture2D(128, 128, TextureFormat.RGBA32, false, true) { name = "Star numbers", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                var dice = new Unity.Mathematics.Random(90210u);
                var cells = new Color32[128 * 128];
                for (int i = 0; i < cells.Length; i++) { uint r = dice.NextUInt(); cells[i] = new Color32((byte)r, (byte)(r >> 8), (byte)(r >> 16), (byte)(r >> 24)); }
                m_Stars.SetPixels32(cells);
                m_Stars.Apply(false, true);
            }
            Shader.SetGlobalTexture(Stars_, m_Stars);
            if (m_Sky != null && RenderSettings.skybox != m_Sky) RenderSettings.skybox = m_Sky;
            RenderSettings.ambientMode = AmbientMode.Trilight; // for the few things that use Unity's own shaders
            RenderSettings.ambientSkyColor = Gamma(p.AmbTop);
            RenderSettings.ambientEquatorColor = Gamma(p.AmbMid);
            RenderSettings.ambientGroundColor = Gamma(p.AmbLow);
        }

        static Color Gamma(Vector3 c) => new Color(Mathf.LinearToGammaSpace(c.x), Mathf.LinearToGammaSpace(c.y), Mathf.LinearToGammaSpace(c.z), 1f);

        void FindLight()
        {
            if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional) sun = RenderSettings.sun;
            if (sun == null)
                foreach (Light l in FindObjectsByType<Light>())
                    if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                m_OwnLight = new GameObject("Sun and moon") { hideFlags = HideFlags.DontSave };
                m_OwnLight.transform.SetParent(transform, false);
                sun = m_OwnLight.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.useColorTemperature = false;
            sun.shadows = LightShadows.Soft;
            sun.bounceIntensity = 0f;
        }
    }
}
