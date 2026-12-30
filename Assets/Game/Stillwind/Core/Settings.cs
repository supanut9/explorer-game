using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Player options. The UI loads, saves and edits them; other systems listen to Changed.</summary>
    public static class Settings
    {
        public static float Master = 0.9f, Music = 0.8f, Effects = 0.9f, Ambience = 0.85f, LookSpeed = 1f;
        public static bool InvertY, Hints = true;
        /// <summary>0 light (cool and quiet), 1 balanced, 2 beautiful.</summary>
        public static int Quality = 1;
        /// <summary>The player has picked it. Until then a computer that cannot keep up may get a lighter one by itself.</summary>
        public static bool QualityChosen;
        /// <summary>At how many starts in a row the game had to take the light one by itself, 2 at most.</summary>
        public static int Lightened;
        /// <summary>0 English, 1 Thai. Lingo knows the words.</summary>
        public static int Language;
        public static event Action Changed;
        public static void Notify() => Changed?.Invoke();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Changed = null;
    }

    /// <summary>The moving surface of the sea, lake and river, waves included.</summary>
    public static class WaterSurface
    {
        /// <summary>Set by the water system: how far waves lift the surface above its resting level at a spot.</summary>
        public static Func<Vector3, WaterKind, float> Waves;

        public static bool TryGet(Vector3 p, out float height, out WaterKind kind)
        {
            height = Island.WaterLevel(p.x, p.z, out kind);
            if (kind == WaterKind.None) return false;
            if (Waves != null) height += Waves(p, kind);
            return true;
        }

        /// <summary>How deep a point is below the surface. Negative above it or where there is no water.</summary>
        public static float Depth(Vector3 p) => TryGet(p, out float h, out _) ? h - p.y : -1000f;
    }
}
