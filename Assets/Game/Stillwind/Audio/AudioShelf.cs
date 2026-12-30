using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Finds clips by name. A clip that does not exist is worth one warning, never an error.</summary>
    static class AudioShelf
    {
        static readonly HashSet<string> s_Missing = new HashSet<string>();

        /// <summary>The first clip with this name, or null.</summary>
        public static AudioClip One(string name)
        {
            var clips = Bank.Clips(name);
            if (clips.Length > 0) return clips[0];
            Missing(name);
            return null;
        }

        public static void Missing(string name)
        {
            if (s_Missing.Add(name)) Debug.LogWarning($"No sound called '{name}'. It stays silent.");
        }

        /// <summary>Starts loading a clip's samples if nobody has yet. True when it can be played without a wait.</summary>
        public static bool Warm(AudioClip clip)
        {
            if (clip.loadType == AudioClipLoadType.Streaming) return true; // reads from disk as it goes
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            return clip.loadState != AudioDataLoadState.Loading;
        }

        public static void Forget() => s_Missing.Clear();
    }
}
