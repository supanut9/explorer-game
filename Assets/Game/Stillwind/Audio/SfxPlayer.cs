using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Every sound effect in the game, played through a fixed set of AudioSources.
    /// Names are file names; numbered files are picked at random and never twice in a row. A missing file is silence and one warning.</summary>
    public sealed class SfxPlayer : ISfx
    {
        const int Voices = 28, FlatVoices = 6, MaxLoops = 12, Spare = 3, SameName = 7;
        const float TooSoon = 0.04f; // the same sound twice within this time does not sound like two, only harsh

        /// <summary>One name, its files, and how much each take may differ from the last.</summary>
        sealed class Sound
        {
            public readonly string Name;
            public readonly SoundTraits Traits;
            public AudioClip[] Clips = Array.Empty<AudioClip>();
            public float Longest;
            public double Last = -1.0;
            public float LastHeard;
            int m_Previous = -1, m_Older = -1;

            public Sound(string name) { Name = name; Traits = SoundTraits.Of(name); }

            public AudioClip Next(ref Unity.Mathematics.Random rng)
            {
                int n = Clips.Length, pick = 0;
                if (n > 1)
                {
                    do pick = rng.NextInt(0, n);
                    while (pick == m_Previous || (n > 3 && pick == m_Older));
                }
                m_Older = m_Previous;
                m_Previous = pick;
                return Clips[pick];
            }
        }

        sealed class Voice
        {
            public AudioSource Source;
            public AudioLowPassFilter Wall;
            public Transform Place;
            public Sound Sound;          // null while free
            public Follower Loop;        // the loop that holds it, if any
            public float Volume, Heard, Fade, Walls, Through = 1f; // Walls: 1 behind the wall of a house, Through: what that leaves of it
            public double Started, Held; // Held: do not take it for finished before this moment
            public bool Leaving;
        }

        /// <summary>A loop as the rest of the game sees it. It keeps existing while it is too far away to be heard, just without a voice.</summary>
        sealed class Follower : ISoundLoop
        {
            public Sound Sound;
            public Transform Target;
            public AudioClip Clip;
            public bool Follows, Ended, Yield, Song;
            public Vector3 At;
            public float Range, Heard, NowVolume, NowPitch, Walls;
            public Voice Voice;
            public AudioFade Fade;

            public float Volume { get; set; }
            public float Pitch { get; set; } = 1f;
            public void Dispose() => Ended = true;
        }

        readonly Dictionary<string, Sound> m_Sounds = new Dictionary<string, Sound>(128);
        readonly Voice[] m_Voices = new Voice[Voices], m_Flat = new Voice[FlatVoices];
        readonly List<Follower> m_Loops = new List<Follower>(48);
        readonly AnimationCurve m_Rolloff, m_Blend, m_Echo;
        Unity.Mathematics.Random m_Rng = new Unity.Mathematics.Random(0x5711D);
        Vector3 m_Ear;
        float m_Level = 1f, m_Sent = 1f, m_Walls;
        const float Behind = 0.32f, Dull = 1300f; // what is left of a sound out there for somebody inside, and up to which note (Hz)
        int m_NextFlat;
        double m_SpeechUntil, m_InstrumentUntil;

        /// <summary>Someone near the listener is talking.</summary>
        public bool Speaking => Time.unscaledTimeAsDouble < m_SpeechUntil;
        /// <summary>Someone near the listener is playing an instrument or the singing stones.</summary>
        public bool Playing => Time.unscaledTimeAsDouble < m_InstrumentUntil;
        public int VoicesInUse { get { int n = 0; foreach (var v in m_Voices) if (v.Sound != null) n++; return n; } }

        internal SfxPlayer(Transform parent)
        {
            // All three curves run over 0..1 of a source's own maxDistance, so they are set once and never touched again.
            m_Rolloff = Curve(x => AudioMath.Rolloff(x, 1f));
            m_Blend = Curve(x => Mathf.Lerp(0.6f, 1f, AudioMath.Ease(0f, 0.12f, x))); // very close sounds do not jump from ear to ear
            m_Echo = Curve(x => (0.3f + 0.35f * AudioMath.Ease(0f, 0.4f, x)) * AudioMath.Ease(1f, 0.7f, x)); // further off, more of the place than of the thing

            var root = new GameObject("Effects").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < Voices; i++)
            {
                var place = new GameObject("Voice").transform;
                place.SetParent(root, false);
                var a = place.gameObject.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.dopplerLevel = 0f; // a flying listener would put every bell out of tune
                a.rolloffMode = AudioRolloffMode.Custom;
                a.SetCustomCurve(AudioSourceCurveType.CustomRolloff, m_Rolloff);
                a.SetCustomCurve(AudioSourceCurveType.SpatialBlend, m_Blend);
                a.SetCustomCurve(AudioSourceCurveType.ReverbZoneMix, m_Echo);
                var wall = place.gameObject.AddComponent<AudioLowPassFilter>();
                wall.enabled = false;
                m_Voices[i] = new Voice { Source = a, Place = place, Wall = wall };
            }
            for (int i = 0; i < FlatVoices; i++)
            {
                var a = root.gameObject.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 0f;
                a.dopplerLevel = 0f;
                a.priority = 8;
                a.bypassReverbZones = true;
                a.bypassListenerEffects = true; // menus stay clear under water
                a.ignoreListenerPause = true;
                m_Flat[i] = new Voice { Source = a, Place = root };
            }
        }

        static AnimationCurve Curve(Func<float, float> f)
        {
            const int n = 24;
            var keys = new Keyframe[n];
            for (int i = 0; i < n; i++)
            {
                float x = Mathf.Pow(i / (n - 1f), 1.6f), a = Mathf.Max(x - 0.002f, 0f), b = Mathf.Min(x + 0.002f, 1f); // most keys where the curve bends
                float slope = (f(b) - f(a)) / (b - a);
                keys[i] = new Keyframe(x, f(x), slope, slope);
            }
            return new AnimationCurve(keys);
        }

        // ---------------------------------------------------------------- one-shots

        public void Play(string name, Vector3 position, float volume, float pitch, float range) => PlayAt(name, position, 0.0, volume, pitch, range);

        /// <summary>Like Play, but starts on an exact moment of AudioSettings.dspTime. 0 means now.</summary>
        public void PlayAt(string name, Vector3 position, double dspTime, float volume, float pitch, float range)
        {
            var s = Find(name);
            if (s == null || !(volume > 0f)) return;
            if (s.Traits.InKey) pitch = AudioMath.InKey(pitch);
            range = Mathf.Max(range, 1f);
            float distance = Vector3.Distance(position, m_Ear);
            if (distance > range + Mathf.Min(s.Longest, 6f) * 8f) return; // out of earshot, even for someone running toward it
            float walls = Outside(position) ? m_Walls : 0f, through = Mathf.Lerp(1f, Behind, walls);
            float heard = volume * AudioMath.Rolloff(distance, range) * through;
            double now = Time.unscaledTimeAsDouble;
            bool scheduled = dspTime > AudioSettings.dspTime;
            if (!scheduled && now - s.Last < TooSoon && heard < s.LastHeard * 1.6f) return;
            var v = Take(s, heard, now);
            if (v == null) return;

            if (!scheduled) { s.Last = now; s.LastHeard = heard; }
            Notice(s, heard, now);
            v.Heard = heard;
            v.Volume = Mathf.Clamp01(volume) * m_Rng.NextFloat(1f - s.Traits.VolumeSpread, 1f);
            v.Place.position = position;
            v.Walls = walls;
            v.Through = through;
            AudioMath.Muffle(v.Wall, walls, Dull);
            var a = v.Source;
            a.clip = s.Next(ref m_Rng);
            a.loop = false;
            a.pitch = pitch * m_Rng.NextFloat(1f - s.Traits.PitchSpread, 1f + s.Traits.PitchSpread);
            a.volume = v.Volume * v.Through * m_Level;
            a.maxDistance = range;
            a.spread = a.clip.channels > 1 ? 70f : 0f;
            a.priority = Mathf.Clamp(170 - (int)(heard * 90f), 80, 170);
            double lead = a.clip.loadState == AudioDataLoadState.Loaded ? 0.15 : 1.0; // still coming in from disk: do not take the silence for the end
            if (scheduled) { a.PlayScheduled(dspTime); v.Held = now + (dspTime - AudioSettings.dspTime) + lead; }
            else { a.Play(); v.Held = now + lead; }
        }

        public void Play2D(string name, float volume, float pitch)
        {
            var s = Find(name);
            if (s == null || !(volume > 0f)) return;
            if (s.Traits.InKey) pitch = AudioMath.InKey(pitch);
            double now = Time.unscaledTimeAsDouble;
            if (now - s.Last < TooSoon) return;
            s.Last = now;
            s.LastHeard = 1f;
            Notice(s, 1f, now);

            var v = m_Flat[m_NextFlat];
            for (int i = 0; i < FlatVoices; i++)
            {
                var w = m_Flat[(m_NextFlat + i) % FlatVoices];
                if (w.Source.isPlaying) continue;
                v = w;
                break;
            }
            m_NextFlat = (Array.IndexOf(m_Flat, v) + 1) % FlatVoices;
            v.Sound = s;
            v.Volume = Mathf.Clamp01(volume);
            var a = v.Source;
            a.clip = s.Next(ref m_Rng);
            a.pitch = pitch * m_Rng.NextFloat(1f - s.Traits.PitchSpread * 0.3f, 1f + s.Traits.PitchSpread * 0.3f);
            a.volume = v.Volume * m_Level;
            a.Play();
        }

        /// <summary>Somebody is in a house, and this place is not in the same room.</summary>
        static bool Outside(Vector3 at) => Home.Now != null && !Home.Now.Holds(at, 0.5f);

        // ---------------------------------------------------------------- loops

        /// <summary>A gramophone or a music box plays one of the island's own songs in this room. The same tune twice, bars apart, is a muddle: the music makes way.</summary>
        public bool Singing { get; private set; }
        float m_Still = 1f;

        /// <summary>A loop that follows a transform. Without a transform it plays in the middle of the head.</summary>
        public ISoundLoop Loop(string name, Transform follow, float volume, float range)
        {
            var l = new Follower { Target = follow, Follows = follow != null, Volume = volume, Range = Mathf.Max(range, 1f), Sound = Find(name) };
            l.Song = name.StartsWith("song_", StringComparison.Ordinal) || name == "title_loop";
            l.NowVolume = Mathf.Clamp01(volume);
            l.NowPitch = 1f;
            if (l.Follows) l.At = follow.position;
            if (l.Sound != null) m_Loops.Add(l);
            return l;
        }

        /// <summary>True while somebody already plays this loop out in the world, made to be heard at least this many metres away.
        /// A small pool that borrows the sound of the lake is not the lake.</summary>
        public bool IsLooping(string name, float reach = 0f)
        {
            foreach (var l in m_Loops) if (!l.Ended && l.Range >= reach && l.Sound.Name == name) return true;
            return false;
        }

        void TickLoop(Follower l, float dt)
        {
            bool awake = !l.Ended;
            if (awake && l.Follows)
            {
                if (l.Target == null) { l.Ended = true; awake = false; } // whatever it belonged to is gone
                else if (!l.Target.gameObject.activeInHierarchy) awake = false;
                else l.At = l.Target.position;
            }
            l.Walls = AudioMath.Chase(l.Walls, l.Follows && Outside(l.At) ? m_Walls : 0f, 0.1f, 0.1f, dt);
            float volume = Mathf.Clamp01(l.Volume) * Mathf.Lerp(1f, Behind, l.Walls) * m_Still;
            l.Heard = awake ? volume * (l.Follows ? AudioMath.Rolloff(Vector3.Distance(l.At, m_Ear), l.Range) : 1f) : 0f;
            bool wanted = !l.Yield && l.Heard > (l.Voice != null ? 0.0015f : 0.003f);
            if (wanted && l.Voice == null) Lend(l);
            if (l.Voice == null) { l.Yield = false; return; }

            l.Fade.Toward(wanted ? 1f : 0f, wanted ? 0.5f : 0.7f, dt);
            if (!wanted && l.Fade.Silent) { Free(l.Voice); l.Voice = null; return; }
            l.NowVolume = AudioMath.Chase(l.NowVolume, volume, 0.07f, 0.12f, dt);
            l.NowPitch = AudioMath.Chase(l.NowPitch, Mathf.Clamp(l.Pitch, 0.05f, 3f), 0.1f, 0.1f, dt);
            if (l.Follows) l.Voice.Place.position = l.At;
            l.Voice.Source.volume = l.NowVolume * l.Fade.Gain * m_Level;
            AudioMath.Muffle(l.Voice.Wall, l.Walls, Dull);
            l.Voice.Source.pitch = l.NowPitch;
        }

        /// <summary>Gives a loop one of the voices. When too many are out, the quietest has to step back first.</summary>
        void Lend(Follower l)
        {
            if (l.Clip == null) l.Clip = l.Sound.Next(ref m_Rng);
            if (!AudioShelf.Warm(l.Clip)) return; // next frame, perhaps
            int lent = 0;
            Follower quiet = null;
            foreach (var o in m_Loops)
            {
                if (o.Voice == null) continue;
                lent++;
                if (quiet == null || o.Heard < quiet.Heard) quiet = o;
            }
            if (lent >= MaxLoops)
            {
                if (quiet.Heard * 1.5f < l.Heard) quiet.Yield = true;
                return;
            }
            var v = Take(l.Sound, Mathf.Max(l.Heard, 0.05f), Time.unscaledTimeAsDouble);
            if (v == null) return;
            v.Loop = l;
            l.Voice = v;
            l.Fade.Set(0f);
            l.NowVolume = Mathf.Clamp01(l.Volume);
            l.NowPitch = Mathf.Clamp(l.Pitch, 0.05f, 3f);
            v.Place.position = l.At;
            var a = v.Source;
            a.clip = l.Clip;
            a.loop = true;
            a.volume = 0f;
            a.pitch = l.NowPitch;
            a.maxDistance = l.Range;
            a.spread = a.clip.channels > 1 ? 70f : 0f;
            a.priority = 60;
            if (!l.Follows) { a.spatialBlend = 0f; a.bypassReverbZones = true; }
            // Two of the same never run side by side. A song begins at its second bar: some of them take a breath before they start.
            a.timeSamples = Mathf.Min(l.Song ? (int)(4.0 * MusicDirector.BeatSeconds * a.clip.frequency) : m_Rng.NextInt(0, Mathf.Max(a.clip.samples - 1, 1)), a.clip.samples - 1);
            a.Play();
        }

        // ---------------------------------------------------------------- voices

        internal void Tick(Vector3 ear, float walls, float level, float dt)
        {
            m_Ear = ear;
            m_Walls = walls;
            m_Level = level;
            // In a menu the world stands still, and nobody tells a rolling snowball that it is not rolling.
            m_Still = AudioMath.Chase(m_Still, Time.timeScale < 0.01f ? 0.2f : 1f, 0.2f, 0.15f, dt);
            bool sung = false;
            for (int i = m_Loops.Count - 1; i >= 0; i--)
            {
                var l = m_Loops[i];
                TickLoop(l, dt);
                sung |= l.Song && l.Voice != null && l.Walls < 0.5f && l.Heard > (Singing ? 0.02f : 0.05f);
                if (l.Ended && l.Voice == null) { m_Loops[i] = m_Loops[m_Loops.Count - 1]; m_Loops.RemoveAt(m_Loops.Count - 1); }
            }

            Singing = sung;
            bool turned = Mathf.Abs(level - m_Sent) > 0.001f; // somebody is moving the volume slider
            if (turned) m_Sent = level;
            double now = Time.unscaledTimeAsDouble;
            bool paused = AudioListener.pause;
            for (int i = 0; i < Voices; i++)
            {
                var v = m_Voices[i];
                if (v.Sound == null || v.Loop != null) continue;
                // A bell goes on ringing while somebody steps out of the door, or in.
                float wall = AudioMath.Chase(v.Walls, Outside(v.Place.position) ? walls : 0f, 0.1f, 0.1f, dt);
                if (wall != v.Walls)
                {
                    v.Walls = wall;
                    v.Through = Mathf.Lerp(1f, Behind, wall);
                    AudioMath.Muffle(v.Wall, wall, Dull);
                    if (!v.Leaving) v.Source.volume = v.Volume * v.Through * level;
                }
                if (v.Leaving)
                {
                    v.Fade -= dt / 0.09f;
                    if (v.Fade <= 0f) { Free(v); continue; }
                    v.Source.volume = v.Volume * v.Through * v.Fade * level;
                }
                else if (turned) v.Source.volume = v.Volume * v.Through * level;
                if (!paused && now > v.Held && !v.Source.isPlaying) Free(v);
            }
            if (turned) foreach (var v in m_Flat) v.Source.volume = v.Volume * level;
        }

        /// <summary>A free voice. A few are always kept in hand by asking the least important sound to fade out early,
        /// so a new sound hardly ever has to cut an old one off.</summary>
        Voice Take(Sound s, float heard, double now)
        {
            Voice free = null, least = null, twin = null, parting = null;
            float low = float.MaxValue, lowTwin = float.MaxValue;
            int busy = 0, same = 0;
            for (int i = 0; i < Voices; i++)
            {
                var v = m_Voices[i];
                if (v.Sound == null) { free ??= v; continue; }
                busy++;
                if (v.Loop != null) continue;
                if (v.Leaving) { if (parting == null || v.Fade < parting.Fade) parting = v; continue; }
                float age = (float)(now - v.Started);
                float worth = v.Heard / (1f + age * 1.5f); // a sound matters most when it starts
                if (worth < low) { low = worth; least = v; }
                if (v.Sound == s) { same++; if (worth < lowTwin) { lowTwin = worth; twin = v; } }
            }
            if (same >= SameName)
            {
                if (lowTwin >= heard) return null; // enough of them, and every one matters more than this one far away
                Dismiss(twin);
            }
            else if (busy >= Voices - Spare && least != null)
            {
                if (low < heard) Dismiss(least);
                else if (busy >= Voices - 1) return null; // the last free voice waits for something louder
            }
            if (free == null)
            {
                free = parting; // almost silent already: nobody hears it go
                if (free == null)
                {
                    if (least == null || low >= heard) return null;
                    free = least;
                }
                Free(free);
            }
            free.Sound = s;
            free.Started = now;
            free.Fade = 1f;
            return free;
        }

        static void Dismiss(Voice v) { v.Leaving = true; v.Fade = 1f; }

        void Free(Voice v)
        {
            var a = v.Source;
            a.Stop();
            if (v.Loop != null)
            {
                a.loop = false;
                if (!v.Loop.Follows) { a.SetCustomCurve(AudioSourceCurveType.SpatialBlend, m_Blend); a.bypassReverbZones = false; }
            }
            v.Wall.enabled = false;
            v.Walls = 0f;
            v.Through = 1f;
            v.Sound = null;
            v.Loop = null;
            v.Leaving = false;
        }

        /// <summary>Listen from here from now on, before the first Tick. Otherwise a sound in somebody's Start would count as far away.</summary>
        internal void Hear(Vector3 ear) => m_Ear = ear;

        /// <summary>The audio device changed and everything fell silent: let the loops start again.</summary>
        internal void Restart()
        {
            foreach (var l in m_Loops)
            {
                if (l.Voice == null) continue;
                Free(l.Voice);
                l.Voice = null;
            }
        }

        void Notice(Sound s, float heard, double now)
        {
            if (heard < 0.12f) return;
            if (s.Traits.Speech) m_SpeechUntil = now + 1.3;
            if (s.Traits.Instrument) m_InstrumentUntil = now + 2.8;
        }

        Sound Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!m_Sounds.TryGetValue(name, out var s)) m_Sounds[name] = s = new Sound(name);
            if (s.Clips.Length > 0 && s.Clips[0] != null) return s;
            s.Clips = Bank.Clips(name);
            foreach (var c in s.Clips) if (c != null) s.Longest = Mathf.Max(s.Longest, c.length);
            if (s.Clips.Length > 0) return s;
            AudioShelf.Missing(name);
            return null;
        }
    }
}
