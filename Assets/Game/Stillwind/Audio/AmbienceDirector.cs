using System.Text;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The sound of the place itself: eighteen beds of wind, leaves, birds, water and weather, of which the six most telling play at a time.
    /// Every frame each bed gets a goal from where the listener is, what time it is and what the wind does, and moves there at its own pace.
    /// The files are written at the loudness they should have right next to you, so a goal of 1 means: in the middle of it.</summary>
    sealed class AmbienceDirector
    {
        const int Slots = 6;
        const float Faint = 0.012f; // quieter than this a bed is not worth a voice; one that already has it keeps it down to half
        const float ShoreReach = 140f, LakeReach = 45f, RiverReach = 60f, FallsReach = 170f; // metres

        const int WindSoft = 0, WindStrong = 1, WindGlide = 2, Leaves = 3, Meadow = 4, Forest = 5, Crickets = 6, Shore = 7, SeaOpen = 8, Lake = 9,
            River = 10, Falls = 11, Mountain = 12, Village = 13, RainSoft = 14, RainLeaves = 15, Underwater = 16, WhaleHum = 17, Count = 18;

        static readonly string[] s_Names =
        {
            "wind_soft", "wind_strong", "wind_glide", "leaves_rustle", "meadow_day", "forest_day", "night_crickets", "sea_shore", "sea_open", "lake_lap",
            "river_flow", "waterfall", "mountain_wind", "village_day", "rain_soft", "rain_leaves", "underwater", "whale_hum",
        };
        // Seconds to rise and to fall. Wind and leaves follow a gust almost at once and settle a little after it; birds and crickets drift in.
        static readonly float[] s_Rise = { 0.15f, 0.25f, 0.3f, 0.12f, 2.5f, 2.5f, 3f, 0.8f, 1.2f, 0.8f, 0.7f, 0.7f, 1.2f, 2.5f, 1.5f, 1.5f, 0.08f, 2.5f };
        static readonly float[] s_Fall = { 0.7f, 1.2f, 0.6f, 0.8f, 2.5f, 2.5f, 3f, 1.2f, 1.6f, 1.2f, 1.2f, 1.4f, 2f, 2.5f, 2.5f, 2.5f, 0.3f, 3f };
        // How open to the wind each kind of land is, in the order of Biome.
        static readonly float[] s_Exposure = { 0.8f, 0.55f, 0.45f, 0.75f, 1f, 0.65f, 0.85f, 0.75f, 1f, 0.9f, 0.9f };

        // What comes through the walls of a house, and how dull it gets on the way. Rain is the exception: it falls on the roof overhead.
        static readonly float[] s_Through = { 0.26f, 0.42f, 0f, 0.12f, 0.2f, 0.2f, 0.2f, 0.34f, 0.3f, 0.3f, 0.32f, 0.4f, 0.4f, 0.2f, 0.8f, 0.7f, 1f, 0.8f };
        const float Dull = 850f, OnTheRoof = 2300f; // Hz

        sealed class Slot
        {
            public AudioSource Source;
            public AudioLowPassFilter Wall;
            public AudioFade Fade;
            public int Bed = -1;
            public bool Leaving;
        }

        readonly SfxPlayer m_Effects;
        readonly Slot[] m_Slots = new Slot[Slots];
        readonly AudioClip[] m_Clips = new AudioClip[Count];
        readonly float[] m_Goal = new float[Count], m_Now = new float[Count], m_PanGoal = new float[Count], m_Pan = new float[Count], m_RetryAt = new float[Count];
        readonly float[] m_Score = new float[Count];
        readonly bool[] m_Seated = new bool[Count];
        Unity.Mathematics.Random m_Rng = new Unity.Mathematics.Random(0xA3B1u);
        bool m_RiverElsewhere, m_FallsElsewhere, m_LakeElsewhere, m_WhaleElsewhere;
        float m_Lift = 1f, m_Check, m_Pitch = 1f, m_PitchGoal = 1f, m_Clock;

        public AmbienceDirector(Transform parent, SfxPlayer effects)
        {
            m_Effects = effects;
            var root = new GameObject("Ambience");
            root.transform.SetParent(parent, false);
            for (int i = 0; i < Slots; i++)
            {
                var place = new GameObject("Bed"); // one each: a filter works on the source beside it
                place.transform.SetParent(root.transform, false);
                var a = place.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.loop = true;
                a.spatialBlend = 0f;
                a.dopplerLevel = 0f;
                a.priority = 16;
                a.bypassReverbZones = true;
                var wall = place.AddComponent<AudioLowPassFilter>();
                wall.enabled = false;
                m_Slots[i] = new Slot { Source = a, Wall = wall };
            }
        }

        /// <summary>lift is a mood multiplier: lower in menus and on the title, a little higher while the music rests. At level 0 every bed stops.
        /// walls is 1 inside a house with the door shut.</summary>
        public void Tick(SoundSurvey around, Vector3 ear, Vector3 right, float under, float walls, float lift, float level, float dt)
        {
            m_Clock += dt;
            m_Check -= dt;
            if (m_Check <= 0f)
            {
                m_Check = 0.5f;
                // A system that plays the real thing in its real place does it better than a bed. This one steps aside.
                m_RiverElsewhere = m_Effects.IsLooping("river_flow", RiverReach * 0.8f);
                m_FallsElsewhere = m_Effects.IsLooping("waterfall", FallsReach * 0.5f);
                m_LakeElsewhere = m_Effects.IsLooping("lake_lap", LakeReach * 0.8f);
                m_WhaleElsewhere = m_Effects.IsLooping("whale_hum", 40f);
                foreach (var s in m_Slots) if (s.Bed >= 0 && !s.Source.isPlaying && !AudioListener.pause) Start(s); // the audio device was changed
            }

            Judge(around, ear, right, under);
            for (int i = 0; i < Count; i++) m_Goal[i] *= Mathf.Lerp(1f, s_Through[i], walls);
            m_Pitch = AudioMath.Chase(m_Pitch, m_PitchGoal, 0.15f, 0.15f, dt);
            m_Lift = AudioMath.Chase(m_Lift, lift, 1.5f, 1f, dt);
            for (int i = 0; i < Count; i++)
            {
                m_Now[i] = AudioMath.Chase(m_Now[i], m_Goal[i], s_Rise[i], s_Fall[i], dt);
                m_Pan[i] = AudioMath.Chase(m_Pan[i], m_PanGoal[i], 0.5f, 0.5f, dt);
            }
            Seat(under, level > 0f);
            for (int i = 0; i < Slots; i++)
            {
                var s = m_Slots[i];
                if (s.Bed < 0) continue;
                s.Fade.Toward(s.Leaving ? 0f : 1f, s.Leaving ? (under > 0.5f ? 0.35f : 1.2f) : s.Bed == Underwater ? 0.2f : 1.8f, dt);
                if (s.Leaving && s.Fade.Silent) { s.Source.Stop(); m_Seated[s.Bed] = false; s.Bed = -1; continue; }
                s.Source.volume = Mathf.Min(m_Now[s.Bed] * m_Lift, 1f) * s.Fade.Gain * level;
                AudioMath.Muffle(s.Wall, walls, s.Bed == RainSoft || s.Bed == RainLeaves ? OnTheRoof : Dull);
                s.Source.panStereo = m_Pan[s.Bed];
                if (s.Bed == WindGlide) s.Source.pitch = m_Pitch;
            }
        }

        // ---------------------------------------------------------------- what should be heard

        void Judge(SoundSurvey s, Vector3 ear, Vector3 right, float under)
        {
            System.Array.Clear(m_Goal, 0, Count);
            System.Array.Clear(m_PanGoal, 0, Count);
            float day = Clock.Daylight, rain = Weather.Rain, snowfall = Weather.Snowfall;
            float near = AudioMath.Ease(60f, 10f, s.Above); // what lives on the ground fades as we rise above it
            float cherry = s.Share(Biome.Cherry), forest = s.Share(Biome.Forest), pines = s.Share(Biome.Pines), village = s.Share(Biome.Village), lake = s.Share(Biome.Lake);

            // Wind. Three samples across the stereo field, so a gust can be heard coming from one side and leaving on the other.
            float centre = Wind.GustAt(ear), left = Wind.GustAt(ear - right * 14f), rightward = Wind.GustAt(ear + right * 14f);
            float gust = centre * 0.5f + (left + rightward) * 0.25f, exposure = 0f;
            for (int i = 0; i < s_Exposure.Length; i++) exposure += s.Share((Biome)i) * s_Exposure[i];
            exposure += 0.3f * AudioMath.Ease(15f, 80f, s.Above);
            float w = gust * exposure, sway = Mathf.Clamp((rightward - left) / Mathf.Max(rightward + left, 0.05f) * 2f, -1f, 1f) * 0.45f;
            float strong = AudioMath.Ease(0.85f, 1.7f, w);
            float whisper = Mathf.Pow(Mathf.Clamp(Wind.Strength, 0.1f, 1f), -0.3f); // the sleeping island has a fifth of its wind: lift that from silence to a whisper
            m_Goal[WindSoft] = Mathf.Min(0.95f * Mathf.Pow(w * whisper, 1.3f), 1f) * (1f - 0.3f * strong); // a breath in the troughs, a rush on the crests
            m_Goal[WindStrong] = strong;
            m_PanGoal[WindSoft] = m_PanGoal[WindStrong] = sway;

            float cover = Mathf.Clamp01(forest + 0.8f * cherry + 0.55f * pines + 0.25f * village + 0.12f * s.Share(Biome.Meadow));
            m_Goal[Leaves] = cover * Mathf.Min(Mathf.Pow(centre * whisper, 1.4f), 1f) * near;
            m_PanGoal[Leaves] = sway * 0.8f;

            float high = Mathf.Clamp01(s.Share(Biome.Snow) + 0.5f * pines + 0.35f * AudioMath.Ease(70f, 130f, ear.y));
            m_Goal[Mountain] = high * (0.35f + 0.65f * AudioMath.Ease(0.1f, 0.9f, gust));

            // Life. Birds wake before the sun and come back as the island does; crickets take over at dusk.
            float dawn = Mathf.Clamp01(1f - Mathf.Abs(Clock.Hour - 6.3f) / 1.7f);
            float birds = Mathf.Max(day * 0.8f, dawn) * (0.55f + 0.45f * Progress.WokenCount / 6f) * (1f - 0.8f * rain) * (1f - 0.75f * snowfall) * near;
            m_Goal[Meadow] = Mathf.Clamp01(s.Share(Biome.Meadow) + 0.9f * cherry + 0.6f * village + 0.7f * s.Share(Biome.Windmill) + 0.4f * s.Share(Biome.Cliffs) + 0.5f * lake + 0.25f * s.Share(Biome.Beach)) * birds;
            m_Goal[Forest] = Mathf.Clamp01(forest + 0.55f * pines + 0.35f * cherry) * birds;
            m_Goal[Village] = village * day * near * (1f - 0.5f * rain) * 0.85f;
            float dark = AudioMath.Ease(0.6f, 0.05f, day);
            m_Goal[Crickets] = dark * Mathf.Clamp01(1f - s.Share(Biome.Snow) - s.Share(Biome.Sea) - 0.5f * s.Share(Biome.Beach) - 0.4f * pines) * (1f - 0.85f * rain) * (1f - snowfall) * near * 0.85f;

            // Water. Shore and river have a side; the open sea has none.
            float shore = AudioMath.Rolloff(s.Shore.Distance, ShoreReach);
            m_Goal[Shore] = shore;
            m_PanGoal[Shore] = Vector3.Dot(s.Shore.Way, right) * 0.75f;
            m_Goal[SeaOpen] = Mathf.Pow(s.SeaShare, 1.3f) * AudioMath.Rolloff(Mathf.Max(ear.y, 0f), 160f) * 0.9f * (1f - 0.45f * shore);
            m_PanGoal[SeaOpen] = Vector3.Dot(s.Shore.Way, right) * (1f - s.SeaShare) * 0.5f;
            m_Goal[Lake] = m_LakeElsewhere ? 0f : AudioMath.Rolloff(s.Lake.Distance, LakeReach) * 0.85f;
            m_PanGoal[Lake] = Vector3.Dot(s.Lake.Way, right) * 0.7f;
            m_Goal[River] = m_RiverElsewhere ? 0f : AudioMath.Rolloff(s.River.Distance, RiverReach) * Island.RiverFill;
            m_PanGoal[River] = Vector3.Dot(s.River.Way, right) * 0.7f;
            m_Goal[Falls] = m_FallsElsewhere ? 0f : AudioMath.Rolloff(s.Falls.Distance, FallsReach) * Island.RiverFill;
            m_PanGoal[Falls] = Vector3.Dot(s.Falls.Way, right) * 0.75f;

            // Weather. Rain on leaves is a different sound from rain on grass.
            float canopy = Mathf.Clamp01(forest + 0.7f * cherry + 0.35f * pines + 0.2f * village), pour = Mathf.Pow(rain, 0.8f);
            m_Goal[RainSoft] = pour * (1f - 0.75f * canopy);
            m_Goal[RainLeaves] = pour * canopy * near;

            Fly(s);

            if (under <= 0f) return;
            for (int i = 0; i < Count; i++) m_Goal[i] *= 1f - 0.8f * under; // water shuts the world out
            m_Goal[Underwater] = under * 0.9f;
        }

        /// <summary>Wind in the ears while gliding, falling or riding the whale.</summary>
        void Fly(SoundSurvey s)
        {
            if (!Player.Exists || Game.Mode != GameMode.Play) return;
            var p = Player.Current;
            Vector3 v = p.Velocity;
            if (p.State == MoveState.Glide)
            {
                float speed = v.magnitude;
                float rush = AudioMath.Ease(3f, 20f, speed);
                m_Goal[WindGlide] = 0.3f + 0.7f * rush;
                m_PitchGoal = Mathf.Lerp(0.92f, 1.14f, AudioMath.Ease(4f, 24f, speed));
                m_Goal[WindSoft] *= 1f - 0.5f * rush;
                return;
            }
            if (p.State == MoveState.Air) m_Goal[WindGlide] = AudioMath.Ease(9f, 26f, -v.y) * 0.85f;
            else if (SkyWhale.Ridden)
            {
                m_Goal[WindGlide] = 0.25f + 0.2f * AudioMath.Ease(2f, 16f, v.magnitude);
                if (!m_WhaleElsewhere) m_Goal[WhaleHum] = 0.7f;
                m_PitchGoal = 1f;
            }
        }

        // ---------------------------------------------------------------- who gets a voice

        /// <summary>Hands the six voices to the loudest beds. A bed that already plays keeps its voice unless it is clearly outdone,
        /// so two beds of equal weight do not take turns.</summary>
        void Seat(float under, bool on)
        {
            for (int i = 0; i < Count; i++)
            {
                float audible = Mathf.Max(m_Now[i], m_Goal[i] * 0.6f);
                m_Score[i] = !on || audible < (m_Seated[i] ? Faint * 0.5f : Faint) ? 0f : audible * (m_Seated[i] ? 1.35f : 1f);
            }
            if (on && under > 0.05f) m_Score[Underwater] += 10f;

            for (int i = 0; i < Slots; i++)
            {
                var s = m_Slots[i];
                if (s.Bed < 0) continue;
                s.Leaving = m_Score[s.Bed] <= 0f || Rank(s.Bed) >= Slots;
            }
            for (int b = 0; b < Count; b++)
            {
                if (m_Seated[b] || m_Score[b] <= 0f || Rank(b) >= Slots) continue;
                Slot free = null;
                foreach (var s in m_Slots) if (s.Bed < 0) { free = s; break; }
                if (free == null) return;
                if (!Fetch(b)) continue;
                free.Bed = b;
                m_Seated[b] = true;
                free.Leaving = false;
                free.Fade.Set(0f);
                Start(free);
            }
        }

        int Rank(int bed)
        {
            int better = 0;
            for (int i = 0; i < Count; i++) if (m_Score[i] > m_Score[bed] || (m_Score[i] == m_Score[bed] && i < bed)) better++;
            return better;
        }

        bool Fetch(int bed)
        {
            if (m_Clips[bed] == null)
            {
                if (m_Clock < m_RetryAt[bed]) return false;
                m_Clips[bed] = AudioShelf.One(s_Names[bed]);
                if (m_Clips[bed] == null) { m_RetryAt[bed] = m_Clock + 15f; return false; }
            }
            return AudioShelf.Warm(m_Clips[bed]);
        }

        void Start(Slot s)
        {
            var a = s.Source;
            var clip = m_Clips[s.Bed];
            a.Stop();
            a.clip = clip;
            a.volume = 0f;
            a.pitch = s.Bed == WindGlide ? m_Pitch : 1f;
            a.bypassListenerEffects = s.Bed == Underwater; // the only thing that is clear down there
            a.timeSamples = m_Rng.NextInt(0, Mathf.Max(clip.samples - 1, 1));
            a.Play();
        }

        public void Describe(StringBuilder to)
        {
            to.Append("ambience");
            foreach (var s in m_Slots)
                if (s.Bed >= 0) to.Append("\n  ").Append(s_Names[s.Bed]).Append(' ').Append((m_Now[s.Bed] * s.Fade.Gain).ToString("0.00")).Append(s.Leaving ? " leaving" : "");
        }
    }
}
