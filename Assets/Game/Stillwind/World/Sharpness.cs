using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind
{
    /// <summary>Decides how many pixels the world is drawn with. A laptop's screen can have four times more than its graphics chip fills sixty times a
    /// second, so the world is drawn as large as the chip manages in time and then enlarged, while words and menus always get every pixel there is.
    /// It starts with a careful guess and corrects itself by the time the chip really takes, also when the computer gets warm and slows down.
    /// It also decides how many beats of the screen a picture stays: as near to sixty pictures a second as the screen allows.</summary>
    [DefaultExecutionOrder(-195)]
    public sealed class Sharpness : MonoBehaviour
    {
        // milliseconds of the graphics chip for a sixtieth of a second: what to aim for, when it is too much, and when there is room for more
        const float Goal = 13.2f, TooMuch = 14.6f, Late = 16f, Room = 12.4f, Sixtieth = 1000f / 60f;
        const int Look = 45, Enough = 8; // frames in one look, and how many late ones in a row settle it at once
        // pixels to begin with and never to go below, by picture quality
        static readonly float[] s_First = { 0.85e6f, 1.3e6f, 1.3e6f }, s_Least = { 0.35e6f, 0.6e6f, 0.7e6f };

        public static Sharpness Current { get; private set; }
        /// <summary>1 when the world has as many pixels as the screen.</summary>
        public float Scale { get; private set; } = 1f;
        /// <summary>How often it has changed its mind, and what the chip needed when it looked last.</summary>
        public int Changes { get; private set; }
        public float Chip { get; private set; }
        public Vector2Int Drawn => new Vector2Int(Mathf.Max(1, (int)(Screen.width * Scale)), Mathf.Max(1, (int)(Screen.height * Scale)));

        readonly Dictionary<UniversalRenderPipelineAsset, float> m_Simple = new Dictionary<UniversalRenderPipelineAsset, float>(); // when things take their simpler shapes, as set for the level
        readonly FrameTiming[] m_Timing = new FrameTiming[1];
        UniversalRenderPipelineAsset m_Pipe;
        int m_Width, m_Height, m_Frames, m_Count, m_Settle, m_Easy, m_Patience = 4;
        float m_Sum, m_LateSum, m_Grew = -100f;
        int m_LateCount, m_Missed;
        bool m_Fine;
        Terrain m_Land;                // whose shape is as fine as the picture
        float m_Ground;                // how fine it was made for a picture with all pixels
        bool m_Fresh;                  // it has never been too much since the last guess
        bool m_Blind;                  // the driver counts the wait for the screen as work: only late pictures tell something
        float m_Beat = Sixtieth, m_PaceAt; // how long a picture stays, in milliseconds
        float m_Began, m_Slow, m_Well; // when this look began, for how many seconds in a row the pictures have come far too late, and how long all has been well
        int m_Seen;

        // In the Editor everything stays at full size: the settings are files there and would be changed by playing.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Make()
        {
            if (Application.isEditor || Current != null || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset)) return;
            var g = new GameObject("Sharpness");
            DontDestroyOnLoad(g);
            Current = g.AddComponent<Sharpness>();
        }

        void Update()
        {
            var pipe = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipe == null) return;
            if (pipe != m_Pipe || Screen.width != m_Width || Screen.height != m_Height) Guess(pipe);
            else if (Time.unscaledTime > m_PaceAt) Pace(); // the window may have moved to another screen
            FrameTimingManager.CaptureFrameTimings();
            if (m_Fine) return;
            if (m_Settle > 0) { m_Settle--; return; }
            if (m_Seen++ == 0) m_Began = Time.unscaledTime;
            if (m_Blind || FrameTimingManager.GetLatestTimings(1, m_Timing) > 0)
            {
                float ms = m_Blind ? Time.unscaledDeltaTime * 1000f : (float)m_Timing[0].gpuFrameTime;
                bool late = ms < 250f && ms > (m_Blind ? 1.25f * m_Beat : Late * m_Beat / Sixtieth);
                if (ms > 0.5f && ms < 250f) { m_Sum += ms; m_Count++; if (late) m_Missed++; }
                // somebody turned towards a dearer view: do not wait for the end of the look
                if (late) { m_LateSum += ms; m_LateCount++; } else { m_LateSum = 0f; m_LateCount = 0; }
                if (m_LateCount >= Enough) { Judge(m_LateSum / m_LateCount); Lighten(); Restart(); return; }
            }
            if (++m_Frames < Look) return;
            // no late picture: there may be room. One can happen. Two are a sign that it was too much.
            if (m_Count >= Look / 3) Judge(m_Blind ? m_Beat * (m_Missed == 0 ? 0.6f : m_Missed == 1 ? 0.75f : 0.93f) : m_Sum / m_Count);
            Lighten();
            Restart();
        }

        void Restart()
        {
            m_Sum = m_LateSum = 0f;
            m_Frames = m_Count = m_LateCount = m_Missed = m_Seen = 0;
        }

        /// <summary>Whoever has never picked a picture quality gets the lightest one by itself, when the pictures come far too late for ten seconds and
        /// fewer pixels no longer help: a small chip at the lowest size, or a processor that cannot keep up.</summary>
        void Lighten()
        {
            float took = Time.unscaledTime - m_Began, each = m_Seen > 1 ? took * 1000f / (m_Seen - 1) : 0f;
            bool slow = each > Mathf.Max(27f, 1.6f * m_Beat) && (Scale <= Least + 0.001f || !m_Blind && Chip * Sixtieth / m_Beat < Room);
            if (!Weigh(Mathf.Min(took, 2.5f), slow, Game.Playing, StateList.Ready && !Application.isBatchMode)) return; // a look that was interrupted counts little
            SaveSystem.SaveSettings();
            if (Settings.Quality != 0) return;
            Settings.Notify();
            Hud.Screen?.Hint("The picture quality is now Low, so that everything moves smoothly. You can change it in the settings.", 9f);
        }

        /// <summary>Adds up the seconds that were too slow and those that were well. True when that has changed a setting.</summary>
        bool Weigh(float seconds, bool slow, bool playing, bool ready)
        {
            if (!slow || Settings.Quality == 0 || Settings.QualityChosen || !playing || !ready)
            {
                m_Slow = 0f;
                if (slow || Settings.Lightened == 0 || Settings.Quality == 0 || !playing) return false;
                m_Well += seconds;
                if (m_Well <= 600f) return false;
                m_Well = 0f;
                Settings.Lightened = 0; // ten good minutes: it was not the computer
                return true;
            }
            m_Slow += seconds;
            if (m_Slow < 10f) return false;
            m_Slow = 0f;
            Settings.Quality = 0;
            Settings.Lightened = Mathf.Min(Settings.Lightened + 1, 2); // the next start tries again, once
            return true;
        }

        static float Fits(float pixels, int w, int h) => Mathf.Min(1f, Mathf.Sqrt(pixels / Mathf.Max(w * (float)h, 1f)));
        float Least => Whole(Fits(s_Least[Mathf.Clamp(Settings.Quality, 0, 2)], m_Width, m_Height));
        static float Whole(float scale) => scale > 0.95f ? 1f : scale; // the pipeline does not enlarge by so little

        /// <summary>For how many beats of the screen one picture stays, so that it comes as near to sixty a second as it can. A picture that stays once for one
        /// beat and once for two jerks, even though more of them are drawn.</summary>
        public static int Rhythm(double rate)
        {
            if (!(rate > 20 && rate < 1000)) return 1; // nobody knows
            int best = 1;
            for (int n = 2; n <= 4; n++) if (System.Math.Abs(n / rate - 1 / 60.0) < System.Math.Abs(best / rate - 1 / 60.0) - 1e-5) best = n;
            return best;
        }

        void Pace()
        {
            m_PaceAt = Time.unscaledTime + 2f;
            if (Terrain.activeTerrain != m_Land) Ground(m_Fine ? 1f : Scale);
            double rate = Screen.mainWindowDisplayInfo.refreshRate.value;
            if (!(rate > 20 && rate < 1000)) rate = Screen.currentResolution.refreshRateRatio.value;
            int n = Rhythm(rate);
            bool waits = QualitySettings.vSyncCount > 0; // the speed test does without
            if (waits && QualitySettings.vSyncCount != n) QualitySettings.vSyncCount = n;
            m_Beat = waits && rate > 20 && rate < 1000 ? (float)(1000.0 * n / rate) : Sixtieth;
            // Direct3D 11 says that every picture took as long as it stayed, however fast the chip was
            m_Blind = waits && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11;
        }

        void Guess(UniversalRenderPipelineAsset pipe)
        {
            m_Pipe = pipe;
            m_Width = Screen.width;
            m_Height = Screen.height;
            if (!m_Simple.ContainsKey(pipe)) m_Simple[pipe] = QualitySettings.meshLodThreshold;
            Set(Mathf.Sqrt(s_First[Mathf.Clamp(Settings.Quality, 0, 2)] / Mathf.Max(m_Width * (float)m_Height, 1f)), true);
            Restart(); // the look that was under way saw another size, and the wait that follows is not slowness
            m_Settle = 90;
            m_Slow = 0f;
            m_Easy = 0;
            m_Patience = 4;
            m_Fresh = true;
            Pace();
        }

        void Judge(float ms)
        {
            Chip = ms;
            ms *= Sixtieth / m_Beat;
            if (ms > TooMuch)
            {
                m_Fresh = false;
                // it was enough before the last step up, so wait longer before trying that again
                if (Time.unscaledTime - m_Grew < 20f) { m_Patience = Mathf.Min(m_Patience * 2, m_Blind ? 256 : 64); m_Grew = -100f; }
                Set(Scale * Mathf.Max(0.72f, Mathf.Sqrt(Goal / ms)));
                m_Easy = 0;
            }
            else if (ms < Room && Scale < 1f)
            {
                // a strong chip gets every pixel within seconds instead of a minute, as long as it has never been too much
                bool idle = m_Fresh && !m_Blind && ms < Goal * 0.5f && StateList.Ready, quick = idle || m_Fresh && m_Blind;
                if (++m_Easy < (quick ? 2 : m_Patience)) return;
                // A good part of the time does not depend on the number of pixels, so there is room for more of them than the milliseconds say. Even if all of it did, this
                // would never lead to too much.
                float more = idle || quick ? Goal / ms : 1f + 1.5f * (Goal / ms - 1f);
                Set(Scale * Mathf.Min(idle ? 2f : quick ? 1.2f : 1.1f, Mathf.Sqrt(more)));
                m_Grew = Time.unscaledTime;
                m_Easy = 0;
            }
            else m_Easy = 0;
        }

        void Set(float scale, bool anyway = false)
        {
            scale = Whole(Mathf.Clamp(scale, Least, 1f));
            if (m_Pipe.renderScale == scale && !anyway) return; // a level that comes back still has its scale, but nothing else
            Scale = scale;
            Changes++;
            Use(scale);
            m_Settle = 12;
        }

        /// <summary>For measuring: stays like this and does not judge any more.</summary>
        internal void Hold(float scale)
        {
            enabled = false;
            Set(scale, true);
        }

        void Use(float scale)
        {
            m_Pipe.renderScale = scale;
            QualitySettings.meshLodThreshold = m_Simple[m_Pipe] / scale; // counted in pixels of the screen, meant are those that are drawn
            Ground(scale);
        }

        /// <summary>The same for the shape of the land. Beyond an error of six pixels nothing more is saved, but one would begin to see it.</summary>
        void Ground(float scale)
        {
            Terrain land = Terrain.activeTerrain;
            if (land != m_Land) m_Ground = land != null ? land.heightmapPixelError : 0f;
            m_Land = land;
            if (land != null) land.heightmapPixelError = Mathf.Max(m_Ground, Mathf.Min(m_Ground / scale, 6f));
        }

        /// <summary>For a photograph: every pixel of the screen, however long it takes. Say false again when it is taken.</summary>
        public static void Fine(bool on)
        {
            if (Current == null || Current.m_Pipe == null || Current.m_Fine == on) return;
            Current.m_Fine = on;
            Current.Use(on ? 1f : Current.Scale);
            Current.m_Settle = 30;
            Current.m_Sum = 0f;
            Current.m_Frames = Current.m_Count = Current.m_Seen = 0;
        }
    }
}
