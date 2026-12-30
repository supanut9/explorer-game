using System;

namespace Stillwind
{
    /// <summary>What a sound's name says about it: how much its pitch may wander, and whether the music should step back for it.</summary>
    readonly struct SoundTraits
    {
        public readonly float PitchSpread, VolumeSpread;
        /// <summary>A voice, or a short musical cue with a harmony of its own: the music makes room for it.</summary>
        public readonly bool Speech;
        /// <summary>Notes someone plays by hand: the music makes a lot of room.</summary>
        public readonly bool Instrument;
        /// <summary>A bell of the island: whatever pitch a caller asks for, it rings at the nearest one that belongs to the song.</summary>
        public readonly bool InKey;

        SoundTraits(float pitch, float volume, bool speech, bool instrument, bool inKey = false)
        {
            InKey = inKey;
            PitchSpread = pitch;
            VolumeSpread = volume;
            Speech = speech;
            Instrument = instrument;
        }

        // In tune with the song, or handed exact notes by whoever plays them. "song" is not here: song_a_1 is a bird, and birds may vary.
        static readonly string[] s_Tuned =
        {
            "bell", "bells", "gong", "chime", "chimes", "note", "notes", "tone", "tones", "sing", "singing", "melody", "whistle", "glass", "whale", "plip", "boing",
            "harp", "lute", "kalimba", "marimba", "handpan", "flute", "ocarina", "guitar", "piano", "strum", "wake", "discover", "bloom",
            "clock", "ladle", "spring", "hum", "lantern",
        };
        static readonly string[] s_Played = { "note", "notes", "tone", "tones", "melody", "harp", "lute", "kalimba", "marimba", "handpan", "flute", "ocarina", "guitar", "piano", "strum", "drum" };
        static readonly string[] s_Cues = { "wake", "discover", "bloom" };
        static readonly string[] s_Bells = { "chime", "bell", "lantern", "discover", "bloom", "wake" };

        public static SoundTraits Of(string name)
        {
            string[] words = name.ToLowerInvariant().Split('_');
            bool Has(string[] any) { foreach (var w in words) if (Array.IndexOf(any, w) >= 0) return true; return false; }

            if (words[0] == "ui") return new SoundTraits(0f, 0f, false, false);
            if (words[0] == "voice" || words[0] == "talk") return new SoundTraits(0.02f, 0.1f, true, false);
            bool played = Has(s_Played);
            if (Has(s_Tuned)) return new SoundTraits(0f, 0.1f, Has(s_Cues), played, Has(s_Bells));
            if (words[0] == "foot" || words[0] == "step") return new SoundTraits(0.06f, 0.22f, false, false); // nobody walks like a machine
            return new SoundTraits(0.04f, 0.16f, false, played);
        }
    }
}
