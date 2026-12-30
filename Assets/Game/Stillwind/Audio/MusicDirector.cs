using System;
using System.Text;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Plays the island's song. Every stem is the same 16 bars long and all of them start on the same audio sample, so from then on
    /// the arrangement is only a question of loudness: who is awake, who is near, day or night, and how far the pass has come.
    /// A pass lasts about three loops, settles, and leaves the island alone for a while before the next one.</summary>
    public sealed class MusicDirector
    {
        public const double BeatSeconds = 60.0 / 72.0;
        const double BarSeconds = 4 * BeatSeconds, PhraseSeconds = 16 * BeatSeconds, LoopSeconds = 64 * BeatSeconds;
        const int Breath = 0, Night = 7, Title = 8, Count = 9, Phrases = 12;
        const float Hush = 0.03f;       // -30 dB, where an entrance starts
        const float TitleLift = 1.4f;   // the title plays alone, so it may be louder than one stem among seven
        const float Whisper = 0.002f;   // -54 dB below the song: inaudible, but loud enough that Unity keeps the voice running in step

        static readonly string[] s_Names =
        {
            "song_0_breath", "song_1_windmill", "song_2_stones", "song_3_water", "song_4_tree", "song_5_light", "song_6_summit", "night_layer", "title_loop",
        };
        static readonly string[] s_Homes = { null, "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit", null, null };

        // How present each instrument is in every four bars of a pass, with the whole island awake.
        static readonly float[,] s_Form =
        {   //              waking                     all together             settling
            /* breath   */ { 1f, 1f, 0.95f, 0.95f,     0.9f, 0.9f, 0.9f, 0.95f, 0.95f, 1f, 1f, 1f },
            /* windmill */ { 0f, 0.75f, 0.9f, 1f,      0.9f, 0.9f, 1f, 1f,      0.85f, 0.8f, 0.55f, 0f },
            /* stones   */ { 0f, 0.6f, 0.8f, 0.9f,     0.85f, 0.9f, 1f, 1f,     0.9f, 0.85f, 0.9f, 0.9f },
            /* water    */ { 0.45f, 0.7f, 0.85f, 0.95f, 0.9f, 0.9f, 1f, 1f,     1f, 0.85f, 0.5f, 0f },
            /* tree     */ { 0f, 0f, 0f, 0.9f,         1f, 1f, 1f, 1f,          0f, 0.9f, 0f, 0f },
            /* light    */ { 0f, 0f, 0.75f, 0.9f,      0.9f, 0.9f, 1f, 1f,      0.9f, 0.75f, 0f, 0f },
            /* summit   */ { 0f, 0f, 0f, 0.6f,         0.8f, 0.85f, 1f, 1f,     0.75f, 0.4f, 0f, 0f },
            /* night    */ { 0.8f, 0.9f, 0.9f, 0.9f,   0.9f, 0.9f, 0.95f, 0.95f, 0.95f, 0.95f, 1f, 0.9f },
        };
        // With only one or two instruments there is nothing to take turns with: they play all the way through.
        static readonly float[] s_Few = { 0.35f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 0.75f, 0f };
        // How far each one steps back at night.
        static readonly float[] s_Dusk = { 0.1f, 0.5f, 0.2f, 0.15f, 0.4f, 0.35f, 0.6f };
        // The song of the five stones, in beats: D4 E4 A4 F#4 B4, which are the files stone_tone_1, _2, _4, _3, _5.
        static readonly double[] s_Motif = { 0.0, 1.5, 2.0, 4.0, 5.0 };
        const double MotifBeats = 8.0;

        /// <summary>What is going on, as far as the music cares.</summary>
        public struct Mood
        {
            public bool Title, Film, Menu, Speech, Instrument;
            /// <summary>Something in the room plays a song of the island by itself.</summary>
            public bool Sung;
            /// <summary>Gliding, or up on the whale.</summary>
            public bool Open;
            /// <summary>0 by day, 1 at night.</summary>
            public float Night;
            public Vector3 Ear;
        }

        enum Stage { Loading, Song, Rest, Finale }

        sealed class Stem
        {
            public AudioSource Source;
            public AudioClip Clip;
            public AudioFade Fade;
            public Vector3 Home;
            public float Near;      // 1 at its own landmark
            public float Fresh;     // seconds it still leads because its landmark has just woken
            public float Light;     // the same, eased
            public float Sent = -1f;
            public double From;     // when it starts to sound
            public bool HasHome, Awake, Running, Drifted; // Drifted: lost its voice for a while, so its place in the bar is not certain any more
        }

        readonly Stem[] m_Stems = new Stem[Count];
        readonly AudioSource m_FinaleSource;
        AudioFade m_FinaleFade;
        Unity.Mathematics.Random m_Rng;
        IslandData m_Island;
        Stage m_Stage = Stage.Loading;
        double m_Raw, m_Now, m_Origin, m_CloseAt, m_RestSince, m_RestUntil, m_FinaleAt, m_FinaleEnd, m_MotifAt = -100.0;
        float m_Still, m_Level = 1f, m_Full, m_Open, m_OpenFor, m_Night, m_Duck = 1f, m_Aside = 1f, m_Quiet = 1f, m_Shade = 1f, m_Watch, m_Waited, m_Retry, m_FinaleWait;
        int m_Step, m_Phrase, m_Awake, m_Found;
        bool m_Closing, m_WasTitle, m_AnyFresh, m_Muted, m_Restart, m_FinaleAsked, m_FinaleOn;

        /// <summary>0..1 within the current beat. Keeps counting while the music rests.</summary>
        public float Beat { get { double b = (m_Now - m_Origin) / BeatSeconds; return (float)(b - Math.Floor(b)); } }
        /// <summary>True in the quiet between two passes.</summary>
        public bool Resting => m_Stage == Stage.Rest;
        public bool InFinale => m_FinaleOn;

        /// <summary>How loud a landmark's instrument is right now, before the volume settings.</summary>
        public float Presence(Landmark l) => m_Stage == Stage.Song ? m_Stems[(int)l + 1].Fade.Gain : 0f;

        internal MusicDirector(Transform parent)
        {
            m_Rng = new Unity.Mathematics.Random((uint)Environment.TickCount | 1u);
            var root = new GameObject("Music");
            root.transform.SetParent(parent, false);
            for (int i = 0; i < Count; i++) m_Stems[i] = new Stem { Source = Source(root, true) };
            m_FinaleSource = Source(root, false);
            Progress.LandmarkWoken += OnWoken;
            Progress.WhaleWoken += OnWhale;
            Progress.Reset += Restore;
            Restore();
        }

        internal void Release()
        {
            Progress.LandmarkWoken -= OnWoken;
            Progress.WhaleWoken -= OnWhale;
            Progress.Reset -= Restore;
        }

        static AudioSource Source(GameObject root, bool loop)
        {
            var a = root.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = loop;
            a.spatialBlend = 0f;
            a.dopplerLevel = 0f;
            a.priority = 0; // never the one that gives way
            a.bypassReverbZones = true;
            return a;
        }

        // ---------------------------------------------------------------- what the island tells us

        /// <summary>Takes over whatever the saved game says is awake.</summary>
        void Restore()
        {
            m_Awake = 0;
            for (int i = 1; i < Night; i++)
            {
                var s = m_Stems[i];
                s.Awake = Progress.IsAwake((Landmark)(i - 1));
                s.Fresh = 0f;
                if (s.Awake) m_Awake++;
            }
            m_FinaleAsked = false;
            m_FinaleOn = false;
            m_RestUntil = m_Now + 3.0; // do not greet a returning player with silence
            if (m_Awake >= 5) WarmFinale();
        }

        void OnWoken(Landmark l)
        {
            var s = m_Stems[(int)l + 1];
            if (!s.Awake) m_Awake++;
            s.Awake = true;
            s.Fresh = 30f;
            if (m_Awake >= 5) WarmFinale();
        }

        void OnWhale() { m_FinaleAsked = true; m_FinaleWait = 0f; }

        bool WarmFinale()
        {
            if (m_FinaleSource.clip == null) m_FinaleSource.clip = AudioShelf.One("song_finale");
            return m_FinaleSource.clip != null && AudioShelf.Warm(m_FinaleSource.clip);
        }

        /// <summary>The audio device changed: every source has stopped.</summary>
        internal void Restart() => m_Restart = true;

        // ---------------------------------------------------------------- time

        /// <summary>dspTime moves in steps of a whole audio buffer. This follows it evenly, so lights can pulse with it.</summary>
        void TickClock(float dt)
        {
            double raw = AudioSettings.dspTime;
            if (AudioListener.pause && raw > m_Raw) Plan(raw - m_Raw); // the voices stand still, so everything planned moves back with them
            m_Still = raw == m_Raw ? m_Still + dt : 0f;
            m_Raw = raw;
            if (m_Still > 0.15f) return; // audio is paused
            m_Now += dt;
            double off = raw - m_Now;
            if (off < -0.5) Shift(off); // the audio system started over and counts from the beginning
            else m_Now = Math.Abs(off) > 0.12 ? raw : m_Now + off * 0.08;
        }

        void Shift(double by)
        {
            m_Now += by;
            Plan(by);
        }

        void Plan(double by)
        {
            m_Origin += by;
            m_CloseAt += by;
            m_RestSince += by;
            m_RestUntil += by;
            m_FinaleAt += by;
            m_FinaleEnd += by;
            m_MotifAt += by;
            foreach (var s in m_Stems) s.From += by;
        }

        /// <summary>The first beat that is at least this many seconds away, on the dspTime clock. With parts = 2 also the half beats.</summary>
        public double NextBeat(double ahead = 0.06, int parts = 1)
        {
            double t = Math.Max(m_Now, AudioSettings.dspTime) + ahead, step = BeatSeconds / parts;
            return m_Origin + Math.Ceiling((t - m_Origin) / step) * step;
        }

        /// <summary>When note 0..4 of the stones' song should sound. Note 0 is the next beat; the others keep the song's own rhythm after it,
        /// whether they are asked for all at once or one by one. A note with no phrase running gets the next beat.</summary>
        public double MotifNote(int index)
        {
            double now = AudioSettings.dspTime;
            if (index <= 0)
            {
                if (m_MotifAt < now + 0.02) m_MotifAt = NextBeat();
                return m_MotifAt;
            }
            double at = m_MotifAt + (index / s_Motif.Length * MotifBeats + s_Motif[index % s_Motif.Length]) * BeatSeconds;
            return at > now + 0.02 ? at : NextBeat();
        }

        // ---------------------------------------------------------------- the pass

        internal void Tick(in Mood mood, float level, float master, float dt)
        {
            TickClock(dt);
            m_Level = level;
            Feel(mood, dt);
            bool muted = level * master < 0.0005f, lost = m_Restart || (m_Muted && !muted); // muted voices do not keep time
            m_Muted = muted;
            m_Restart = false;
            if (m_FinaleAsked) TryFinale(dt);

            switch (m_Stage)
            {
                case Stage.Loading:
                    if (Ready(dt) && !muted) Begin(m_Now + 0.3, 4, mood.Title);
                    break;
                case Stage.Song:
                    if (lost) Begin(m_Now + 0.3, m_Phrase - m_Phrase % 4, mood.Title);
                    else TickSong(mood, dt);
                    break;
                case Stage.Rest:
                    bool called = m_AnyFresh || mood.Title || (m_OpenFor > 2f && m_Now - m_RestSince > 15.0);
                    if (called || m_Now >= m_RestUntil) Begin(NextBeat(0.25), called ? 4 : 0, mood.Title);
                    break;
                case Stage.Finale:
                    if (lost && m_FinaleOn) Resume();
                    if (mood.Title) m_FinaleOn = false;
                    if (m_FinaleOn ? m_Now < m_FinaleEnd - 5.5 : !AllSilent()) break;
                    if (m_Found == 0) m_Stage = Stage.Loading;
                    else Begin(m_Now + 0.3, 4, mood.Title); // back to the full song as the last bells ring out
                    break;
            }
            m_WasTitle = mood.Title;
            Mix(mood, dt);
            MixFinale(dt);
        }

        void TickSong(in Mood mood, float dt)
        {
            // The next four bars are prepared one bar early, so an instrument is there when its phrase begins.
            int step = (int)Math.Floor((m_Now + BarSeconds - m_Origin) / PhraseSeconds);
            while (m_Step < step) Advance(mood.Title);

            if (mood.Title)
            {
                m_Closing = false;
                var title = m_Stems[Title];
                if (!title.Running && title.Clip != null) Join(title);
            }
            else if (m_WasTitle) m_Phrase = 4 + m_Step % 4;

            if (m_Closing && Staying) { m_Closing = false; m_Phrase = 4 + m_Step % 4; }
            if (m_Closing && m_Now > m_CloseAt && AllSilent())
            {
                m_Stage = Stage.Rest;
                m_RestSince = m_Now;
                m_RestUntil = m_Now + m_Rng.NextFloat(40f, 90f);
                return;
            }
            Watch(dt);
        }

        /// <summary>Reasons not to end the pass yet: somebody is flying, or an instrument has only just joined.</summary>
        bool Staying => m_OpenFor > 2f || m_AnyFresh;

        void Advance(bool title)
        {
            m_Step++;
            if (title) { m_Phrase = m_Step % 4; return; }
            int next = m_Phrase + 1;
            if (next >= Phrases - 2 && Staying) next -= 4; // go round the middle once more; the harmony stays in place
            if (next >= Phrases && !m_Closing)
            {
                m_Closing = true;
                m_CloseAt = m_Origin + m_Step * PhraseSeconds;
            }
            m_Phrase = Mathf.Min(next, Phrases - 1);
        }

        /// <summary>Starts every stem on the same sample. The ones that are not needed yet run along unheard.</summary>
        void Begin(double at, int phrase, bool title)
        {
            Fetch();
            m_Origin = at;
            m_Step = 0;
            m_Phrase = phrase;
            m_Closing = false;
            m_Stage = Stage.Song;
            for (int i = 0; i < Count; i++)
            {
                var s = m_Stems[i];
                s.Source.Stop();
                s.Running = s.Clip != null && (i != Title || title);
                s.Drifted = false;
                if (!s.Running) continue;
                bool soon = i == Title || (!title && (i == Breath || (i == Night ? m_Night > 0.05f : s.Awake)));
                s.Fade.Set(soon ? Hush : 0f);
                s.From = at;
                s.Source.clip = s.Clip;
                Send(s, s.Fade.Gain);
                s.Source.PlayScheduled(at);
            }
        }

        /// <summary>Brings one stem back into step with the others, on the next beat and at the right place in the loop.</summary>
        void Join(Stem s)
        {
            double at = NextBeat(0.15), into = at - m_Origin;
            into -= Math.Floor(into / LoopSeconds) * LoopSeconds;
            int sample = (int)Math.Round(into * s.Clip.frequency);
            if (sample >= s.Clip.samples || sample < 0) sample = 0;
            s.Source.Stop();
            s.Source.clip = s.Clip;
            s.Source.timeSamples = sample;
            s.Fade.Set(Hush);
            Send(s, Hush);
            s.Source.PlayScheduled(at);
            if (s.Source.timeSamples != sample) s.Source.timeSamples = sample;
            s.From = at;
            s.Running = true;
            s.Drifted = false;
        }

        /// <summary>Twice a second: has Unity taken a voice away, or stopped one behind our back?</summary>
        void Watch(float dt)
        {
            m_Watch -= dt;
            if (m_Watch > 0f || m_Muted || AudioListener.pause) return;
            m_Watch = 0.5f;
            int running = 0, stopped = 0;
            foreach (var s in m_Stems)
            {
                if (!s.Running || m_Now < s.From + 0.5) continue;
                running++;
                if (!s.Source.isPlaying) stopped++;
                else if (s.Source.isVirtual) s.Drifted = true;
            }
            if (stopped == 0) return;
            if (stopped == running) { m_Restart = true; return; }
            foreach (var s in m_Stems)
                if (s.Running && m_Now >= s.From + 0.5 && !s.Source.isPlaying) Join(s);
        }

        bool AllSilent()
        {
            foreach (var s in m_Stems) if (s.Running && !s.Fade.Silent) return false;
            return true;
        }

        // ---------------------------------------------------------------- the finale

        void TryFinale(float dt)
        {
            bool warm = WarmFinale();
            if (m_FinaleSource.clip == null) // not there: let the whole island play instead
            {
                m_FinaleAsked = false;
                foreach (var s in m_Stems) if (s.Awake) s.Fresh = 45f;
                return;
            }
            m_FinaleWait += dt;
            if (!warm && m_FinaleWait < 1.5f) return;
            m_FinaleAsked = false;
            m_FinaleOn = true;
            m_FinaleAt = m_Stage == Stage.Song ? NextBeat(0.12) : m_Now + 0.2;
            m_FinaleEnd = m_FinaleAt + m_FinaleSource.clip.length;
            m_FinaleFade.Set(1f);
            m_FinaleSource.Stop();
            m_FinaleSource.volume = m_Level * m_Quiet;
            m_FinaleSource.PlayScheduled(m_FinaleAt);
            m_Stage = Stage.Finale;
        }

        /// <summary>Picks the finale up where the audio device dropped it.</summary>
        void Resume()
        {
            double into = m_Now - m_FinaleAt;
            if (into < 0.0 || into > m_FinaleSource.clip.length - 1f) return;
            m_FinaleSource.time = (float)into;
            m_FinaleSource.Play();
        }

        void MixFinale(float dt)
        {
            if (m_FinaleFade.Silent) return;
            if (m_FinaleOn && m_Now > m_FinaleEnd + 0.5) m_FinaleOn = false;
            m_FinaleFade.Toward(m_FinaleOn ? 1f : 0f, 2f, dt);
            m_FinaleSource.volume = m_FinaleFade.Gain * m_Quiet * m_Level;
            if (m_FinaleFade.Silent) m_FinaleSource.Stop();
        }

        // ---------------------------------------------------------------- loudness

        void Feel(in Mood mood, float dt)
        {
            m_OpenFor = mood.Open ? m_OpenFor + dt : 0f;
            m_Open = AudioMath.Chase(m_Open, mood.Open ? 1f : 0f, 1.4f, 4f, dt);
            m_Night = AudioMath.Chase(m_Night, mood.Night, 6f, 6f, dt);
            m_Full = Mathf.InverseLerp(2f, 6f, m_Awake);
            m_Quiet = AudioMath.Chase(m_Quiet, mood.Menu ? 0.6f : 1f, 0.8f, 0.25f, dt);
            float duck = (mood.Film ? 0.8f : 1f) * (mood.Speech ? 0.7f : 1f) * (mood.Instrument ? 0.55f : 1f);
            m_Duck = AudioMath.Chase(m_Duck, duck, 1.6f, 0.35f, dt);
            m_Aside = AudioMath.Chase(m_Aside, mood.Sung ? 0f : 1f, 1.8f, 0.5f, dt);

            if (m_Island != Island.Data)
            {
                m_Island = Island.Data;
                for (int i = 0; i < Count; i++)
                {
                    var s = m_Stems[i];
                    s.HasHome = m_Island != null && s_Homes[i] != null && Island.HasPlace(s_Homes[i]);
                    if (s.HasHome) s.Home = Island.Place(s_Homes[i]);
                }
            }
            m_AnyFresh = false;
            foreach (var s in m_Stems)
            {
                float near = s.HasHome ? AudioMath.Ease(130f, 30f, Vector3.Distance(s.Home, mood.Ear)) : 0f;
                s.Near = AudioMath.Chase(s.Near, near, 2f, 3f, dt);
                if (s.Fresh > 0f)
                {
                    m_AnyFresh = true;
                    if (m_Stage == Stage.Song && m_Now > m_Origin) s.Fresh -= dt;
                }
                s.Light = AudioMath.Chase(s.Light, s.Fresh > 0f ? 1f : 0f, 0.4f, 5f, dt);
            }
            m_Shade = AudioMath.Chase(m_Shade, m_AnyFresh ? 0.86f : 1f, 3f, 2f, dt);
        }

        float Want(int i, bool title)
        {
            if (i == Title) return title ? 1f : 0f;
            if (title || (m_Closing && m_Now >= m_CloseAt)) return 0f;
            var s = m_Stems[i];
            if (i != Breath && i != Night && !s.Awake) return 0f;
            float form = i == Breath || i == Night ? s_Form[i, m_Phrase] : Mathf.Lerp(s_Few[m_Phrase], s_Form[i, m_Phrase], m_Full);
            form = Mathf.Lerp(form, 1f, m_Open);
            float night = m_Night * (1f - 0.4f * m_Open);
            if (i == Night) return form * night;
            float body = Mathf.Lerp(Mathf.Lerp(0.95f, 0.84f, m_Full), 1f, Mathf.Max(s.Near, 0.7f * m_Open));
            return Mathf.Lerp(form * body * (1f - s_Dusk[i] * night) * m_Shade, 1f, s.Light);
        }

        /// <summary>Seconds for a whole fade.</summary>
        float Pace(int i, Stem s, float want, bool title)
        {
            if (m_Stage == Stage.Finale) return 2.2f;
            if (title || i == Title) return 5f;
            if (m_Closing && m_Now >= m_CloseAt) return 9f; // the last chord takes its time
            if (s.Fresh > 0f) return 7.5f;
            return want > s.Fade.Gain ? 5f : 4.5f;
        }

        void Mix(in Mood mood, float dt)
        {
            for (int i = 0; i < Count; i++)
            {
                var s = m_Stems[i];
                if (!s.Running) continue;
                float want = m_Stage == Stage.Song ? Want(i, mood.Title) : 0f;
                if (want > 0f && s.Fade.Silent && m_Now > s.From && (s.Drifted || s.Source.isVirtual)) Join(s);
                if (m_Now < s.From) continue;
                s.Fade.Toward(want, Pace(i, s, want, mood.Title), dt);
                if (s.Fade.Silent && want <= 0f && (m_Stage != Stage.Song || i == Title))
                {
                    s.Source.Stop();
                    s.Running = false;
                    continue;
                }
                Send(s, s.Fade.Gain * Mathf.Lerp(m_Duck, 1f, s.Light * 0.7f) * m_Aside * m_Quiet);
            }
        }

        void Send(Stem s, float gain)
        {
            float v = m_Muted ? 0f : Mathf.Min(Mathf.Max(gain, Whisper) * m_Level * (s == m_Stems[Title] ? TitleLift : 1f), 1f);
            if (v == s.Sent || (gain > 0f && Mathf.Abs(v - s.Sent) < 0.0003f)) return;
            s.Sent = v;
            s.Source.volume = v;
        }

        // ---------------------------------------------------------------- clips

        void Fetch()
        {
            m_Found = 0;
            int length = 0;
            for (int i = 0; i < Count; i++)
            {
                var s = m_Stems[i];
                bool fresh = s.Clip == null;
                if (fresh) s.Clip = AudioShelf.One(s_Names[i]);
                if (s.Clip == null) continue;
                m_Found++;
                AudioShelf.Warm(s.Clip);
                if (length == 0) length = s.Clip.samples;
                else if (fresh && s.Clip.samples != length) Debug.LogWarning($"'{s.Clip.name}' has {s.Clip.samples} samples, the others {length}. It will drift out of the song.");
            }
        }

        /// <summary>Waits until every stem that exists is in memory; one that arrives late would never catch up.</summary>
        bool Ready(float dt)
        {
            m_Waited += dt;
            if (m_Found == 0)
            {
                if (m_Waited < m_Retry) return false;
                m_Retry = m_Waited + 4f;
                Fetch();
                if (m_Found == 0) return false;
                m_Waited = 0f;
            }
            if (m_Waited > 8f) return true;
            foreach (var s in m_Stems) if (s.Clip != null && s.Clip.loadState == AudioDataLoadState.Loading) return false;
            return true;
        }

        internal void Describe(StringBuilder to)
        {
            to.Append("music ").Append(m_Stage).Append(m_Closing ? " closing" : "").Append(" phrase ").Append(m_Phrase).Append(" duck ").Append(m_Duck.ToString("0.00"));
            if (m_Stage == Stage.Rest) to.Append(" back in ").Append((m_RestUntil - m_Now).ToString("0")).Append(" s");
            for (int i = 0; i < Count; i++)
                if (m_Stems[i].Running) to.Append("\n  ").Append(s_Names[i]).Append(' ').Append(m_Stems[i].Fade.Gain.ToString("0.00")).Append(m_Stems[i].Drifted ? " (lost its voice)" : "");
            if (m_FinaleOn) to.Append("\n  song_finale ").Append(m_FinaleFade.Gain.ToString("0.00"));
        }
    }
}
