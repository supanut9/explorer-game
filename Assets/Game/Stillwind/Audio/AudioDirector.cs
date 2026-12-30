using System.Text;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The ears of the game. Put one next to the AudioListener; everything else it builds itself.
    /// The sound lives on an object of its own that survives a scene reload, so the song goes on playing while the island loads again.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-500)] // early, so a loop started in somebody's Awake already has a backend
    public sealed class AudioDirector : MonoBehaviour
    {
        /// <summary>The director in the current scene, or null.</summary>
        public static AudioDirector Current { get; private set; }

        static AudioEngine s_Engine;
        internal static double DuckUntil { get; private set; }

        /// <summary>0..1 within the current beat of the song, 0 on the beat. Keeps running while the music rests, so lights can pulse with it.</summary>
        public float Beat => s_Engine != null ? s_Engine.Music.Beat : 0f;
        public SfxPlayer Effects => s_Engine?.Effects;
        public MusicDirector Music => s_Engine?.Music;

        /// <summary>When a note of the stones' song should sound, on the AudioSettings.dspTime clock and in time with the music. 0 starts a new phrase
        /// on the next beat; 1 to 4 follow in the song's rhythm. The notes are D4, E4, A4, F#4, B4: files stone_tone_1, _2, _4, _3, _5.
        /// Play them with PlayAt. The stones swell for a quarter second before they are heard as a note.</summary>
        public static double MotifNote(int index) => s_Engine != null ? s_Engine.Music.MotifNote(index) : AudioSettings.dspTime + 0.05;

        /// <summary>Like Sfx.Play, but starts at an exact dspTime.</summary>
        public static void PlayAt(string name, Vector3 position, double dspTime, float volume = 1f, float pitch = 1f, float range = 40f)
        {
            if (s_Engine != null) s_Engine.Effects.PlayAt(name, position, dspTime, volume, pitch, range);
            else Sfx.Play(name, position, volume, pitch, range);
        }

        /// <summary>Asks the music to step back for this many seconds, for example under a system that sings on its own.</summary>
        public static void Duck(float seconds) => DuckUntil = System.Math.Max(DuckUntil, Time.unscaledTimeAsDouble + seconds);

        /// <summary>What is playing right now, for a debug overlay. Allocates.</summary>
        public static string Report()
        {
            if (s_Engine == null) return "no audio";
            var to = new StringBuilder(512);
            s_Engine.Describe(to);
            return to.ToString();
        }

        void Awake()
        {
            if (s_Engine == null) s_Engine = new AudioEngine();
            Sfx.Backend = s_Engine.Effects;
        }

        void OnEnable()
        {
            if (Current != null && Current != this) Debug.LogWarning("Two AudioDirectors. The newer one takes over.", this);
            Current = this;
            if (s_Engine == null) s_Engine = new AudioEngine();
            s_Engine.Settle(this);
            Sfx.Backend = s_Engine.Effects;
        }

        /// <summary>The engine is gone (its object was destroyed).</summary>
        internal static void Let(AudioEngine engine) { if (s_Engine == engine) s_Engine = null; }

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Current = null;
            s_Engine = null;
            DuckUntil = 0.0;
            AudioShelf.Forget();
        }
    }
}
