using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>How each sound file should be imported. Plain data, so an editor importer can use it without touching the playback code:
    /// <code>var p = AudioImportPlan.For(group, clipName);</code> then copy the fields into the AudioImporter's default sample settings.
    /// <para>Memory with everything loaded, from the files of 2026-12-27: song 555 s in stereo, about 13 MB; ambience 626 s, about 13 MB;
    /// 132 effects, 63 s as ADPCM and 125 s as Vorbis, 3.5 MB; animals and voices 80 s, 1 MB. About 31 MB in all, a seventh of the 230 MB
    /// the same files would take as PCM.</para></summary>
    public readonly struct AudioImportPlan
    {
        public readonly AudioClipLoadType LoadType;
        public readonly AudioCompressionFormat Format;
        /// <summary>Vorbis quality, 0..1. ADPCM ignores it.</summary>
        public readonly float Quality;
        public readonly bool ForceMono;
        /// <summary>0 keeps the file's own rate.</summary>
        public readonly int SampleRate;
        /// <summary>Load the samples with the scene instead of on first use.</summary>
        public readonly bool Preload;
        /// <summary>Load on a worker thread, so nothing waits for it.</summary>
        public readonly bool Background;

        // Noises that go round and round.
        static readonly HashSet<string> s_Loops = new HashSet<string> { "snow_roll", "kite_flutter", "kettle_rattle", "record_crackle", "marble_roll", "oven_roar" };

        public AudioImportPlan(AudioClipLoadType loadType, AudioCompressionFormat format, float quality, bool forceMono, int sampleRate, bool preload, bool background)
        {
            LoadType = loadType;
            Format = format;
            Quality = quality;
            ForceMono = forceMono;
            SampleRate = sampleRate;
            Preload = preload;
            Background = background;
        }

        /// <summary>group is the folder below Assets/Audio ("Music", "Ambience", "Sfx", "Creatures", "Voice"), clipName the file name without extension.</summary>
        public static AudioImportPlan For(string group, string clipName)
        {
            string name = (clipName ?? "").ToLowerInvariant();
            switch (group)
            {
                case "Music":
                    // Compressed in memory rather than streamed: a stem that joins mid-song must land on the exact sample.
                    return new AudioImportPlan(AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.62f, false, 0, true, true);
                case "Ambience":
                    return new AudioImportPlan(AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.55f, false, 0, true, true);
                case "Voice":
                case "Creatures":
                    // Calls and hoots are pure tones, where ADPCM would add a hiss the ear can follow.
                    return new AudioImportPlan(AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.7f, true, 0, true, true);
            }
            // Bells, singing stones and stingers ring for seconds, and a hiss would show in their tails. Loops keep their seam this way.
            if ((SoundTraits.Of(name).PitchSpread == 0f && !name.StartsWith("ui_")) || s_Loops.Contains(name))
                return new AudioImportPlan(AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.75f, true, 0, true, true);
            // Everything short: ADPCM costs almost nothing to play and hides its noise under footsteps, splashes and rustling.
            return new AudioImportPlan(AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.ADPCM, 1f, true, 0, true, true);
        }
    }
}
