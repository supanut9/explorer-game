using System.Text;
using UnityEngine;

namespace Stillwind
{
    /// <summary>All the parts, on one object that is not part of any scene.</summary>
    sealed class AudioEngine
    {
        const float MusicTrim = 0.7f; // the full song would drown the island around it

        public readonly GameObject Root;
        public readonly SfxPlayer Effects;
        public readonly MusicDirector Music;
        readonly AmbienceDirector m_Ambience;
        readonly AudioSpace m_Space;
        readonly SoundSurvey m_Survey = new SoundSurvey();
        AudioListener m_Listener;
        AudioLowPassFilter m_Filter;
        Transform m_Ear;
        Vector3 m_Last;
        float m_Fade, m_Slider = -1f, m_Master, m_Sfx, m_Song, m_Beds, m_Under, m_Walls, m_Cutoff = -1f;
        bool m_Down, m_Released;

        public AudioEngine()
        {
            Root = new GameObject("Stillwind Audio");
            Object.DontDestroyOnLoad(Root);
            Effects = new SfxPlayer(Root.transform);
            Music = new MusicDirector(Root.transform);
            m_Ambience = new AmbienceDirector(Root.transform, Effects);
            m_Space = new AudioSpace(Root.transform);
            Root.AddComponent<AudioKeeper>().Engine = this;
            AudioSettings.OnAudioConfigurationChanged += OnDevice;
            AudioListener.volume = 0f; // fades in
        }

        /// <summary>A director has arrived with a new scene: listen from where it is.</summary>
        public void Settle(AudioDirector at)
        {
            if (m_Filter != null) m_Filter.enabled = false;
            m_Filter = null;
            m_Cutoff = -1f;
            if (!at.TryGetComponent(out m_Listener)) m_Listener = Object.FindAnyObjectByType<AudioListener>();
            if (m_Listener == null) m_Listener = at.gameObject.AddComponent<AudioListener>();
            m_Ear = m_Listener.transform;
            Effects.Hear(m_Ear.position);
        }

        public void Release()
        {
            if (m_Released) return;
            m_Released = true;
            AudioSettings.OnAudioConfigurationChanged -= OnDevice;
            Music.Release();
            if (ReferenceEquals(Sfx.Backend, Effects)) Sfx.Backend = null;
            AudioListener.volume = 1f;
            AudioDirector.Let(this);
        }

        void OnDevice(bool deviceWasChanged)
        {
            Music.Restart();
            Effects.Restart();
        }

        public void Tick(float present, float dt)
        {
            Vector3 ear = m_Ear != null ? m_Ear.position : m_Last, right = m_Ear != null ? m_Ear.right : Vector3.right;
            right.y = 0f;
            right = right.sqrMagnitude > 0.01f ? right.normalized : Vector3.right;
            m_Last = ear;

            m_Survey.Look(ear, dt);
            Dive(ear, dt);
            // Inside a house the island falls quiet as the door closes, and comes back in through the gap when it opens.
            Home home = Game.Mode != GameMode.Title && Home.Now != null && Home.Now.Holds(ear, 0.5f) ? Home.Now : null; // a film may take the ear out to sea
            m_Walls = AudioMath.Chase(m_Walls, home == null ? 0f : 1f - 0.6f * (home.Door != null ? home.Door.Ajar : 0f), 0.18f, 0.12f, dt);

            // Sliders. A new value is there within a tenth of a second, without a zipper. The whole mix fades in and out on its own.
            if (m_Slider < 0f)
            {
                m_Slider = AudioMath.Taper(Settings.Master);
                m_Sfx = AudioMath.Taper(Settings.Effects);
                m_Song = AudioMath.Taper(Settings.Music);
                m_Beds = AudioMath.Taper(Settings.Ambience);
            }
            m_Slider = Glide(m_Slider, Settings.Master, dt);
            m_Sfx = Glide(m_Sfx, Settings.Effects, dt);
            m_Song = Glide(m_Song, Settings.Music, dt);
            m_Beds = Glide(m_Beds, Settings.Ambience, dt);
            m_Fade = Mathf.MoveTowards(m_Fade, present, dt / 1.4f);
            m_Master = m_Slider * Mathf.Sin(m_Fade * Mathf.PI * 0.5f);
            AudioListener.volume = Application.isBatchMode ? 0f : m_Master; // a robot without a window plays in silence, somebody else may be using the computer

            var mode = Game.Mode;
            bool title = mode == GameMode.Title, menu = mode == GameMode.Paused || mode == GameMode.Journal;
            bool film = mode == GameMode.Film || (Cam.Rig != null && Cam.Rig.InFilm);
            double now = Time.unscaledTimeAsDouble;

            Effects.Tick(ear, m_Walls, m_Sfx, dt);
            var mood = new MusicDirector.Mood
            {
                Title = title,
                Film = film,
                Menu = menu,
                Speech = Effects.Speaking || now < AudioDirector.DuckUntil,
                Instrument = Effects.Playing,
                Sung = Effects.Singing,
                Open = Aloft(),
                Night = 1f - Clock.Daylight,
                Ear = ear,
            };
            Music.Tick(mood, m_Song * MusicTrim, m_Master, dt);
            float lift = title ? 0.75f : menu ? 0.55f : film ? 0.9f : Music.Resting ? 1.15f : 1f;
            m_Ambience.Tick(m_Survey, ear, right, m_Under, m_Walls, lift, m_Master > 0.0005f && m_Beds > 0.0005f ? m_Beds : 0f, dt);
            m_Space.Tick(m_Survey, m_Under, m_Walls, dt);
        }

        static float Glide(float now, float slider, float dt) => AudioMath.Chase(now, AudioMath.Taper(slider), 0.08f, 0.08f, dt);

        /// <summary>Gliding, or riding high up on the whale.</summary>
        bool Aloft()
        {
            if (!Player.Exists || Game.Mode == GameMode.Title) return false;
            return Player.Current.State == MoveState.Glide || SkyWhale.Ridden;
        }

        /// <summary>Under water the whole world goes dull, except the water itself.</summary>
        void Dive(Vector3 ear, float dt)
        {
            float depth = m_Survey.Mapped ? WaterSurface.Depth(ear) : -1000f;
            m_Down = m_Down ? depth > -0.04f : depth > 0.08f; // a wave lapping at the ear must not flutter
            m_Under = AudioMath.Chase(m_Under, m_Down ? 1f : 0f, 0.12f, 0.2f, dt);
            if (m_Under <= 0f)
            {
                if (m_Filter != null && m_Filter.enabled) { m_Filter.enabled = false; m_Cutoff = -1f; }
                return;
            }
            if (m_Listener == null) return;
            if (m_Filter == null)
            {
                if (!m_Listener.TryGetComponent(out m_Filter)) m_Filter = m_Listener.gameObject.AddComponent<AudioLowPassFilter>();
                m_Filter.lowpassResonanceQ = 1f;
                m_Filter.enabled = false;
            }
            float cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(20000f), Mathf.Log(620f), m_Under)); // even steps to the ear
            if (!m_Filter.enabled || Mathf.Abs(cutoff - m_Cutoff) > m_Cutoff * 0.01f)
            {
                m_Cutoff = cutoff;
                m_Filter.cutoffFrequency = cutoff;
                m_Filter.enabled = true;
            }
        }

        public void Describe(StringBuilder to)
        {
            to.Append("master ").Append(m_Master.ToString("0.00")).Append("  effects ").Append(Effects.VoicesInUse).Append(" voices");
            if (m_Under > 0f) to.Append("  under water ").Append(m_Under.ToString("0.00"));
            if (m_Walls > 0f) to.Append("  indoors ").Append(m_Walls.ToString("0.00"));
            to.Append('\n');
            Music.Describe(to);
            to.Append('\n');
            m_Ambience.Describe(to);
        }
    }
}
