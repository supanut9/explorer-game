using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Gives the engine the picture quality the player picked: sharpness, shadows and how far things keep their detail.</summary>
    static class PictureQuality
    {
        static readonly string[] s_Names = { "Stillwind Light", "Stillwind Balanced", "Stillwind Beautiful" };
        static int s_Before = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            s_Before = QualitySettings.GetQualityLevel();
            Settings.Changed -= Apply;
            Settings.Changed += Apply;
            Application.quitting -= End;
            Application.quitting += End;
            Apply();
        }

        static void Apply()
        {
            int at = Array.IndexOf(QualitySettings.names, s_Names[Mathf.Clamp(Settings.Quality, 0, 2)]);
            if (at >= 0 && at != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(at, true);
        }

        // In the Editor the level would stay after playing.
        static void End() { if (Application.isEditor && s_Before >= 0) QualitySettings.SetQualityLevel(s_Before, true); }
    }
}
