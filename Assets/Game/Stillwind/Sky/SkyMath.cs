using UnityEngine;

namespace Stillwind
{
    static class SkyMath
    {
        /// <summary>0 at from, 1 at to, soft at both ends. from may be larger than to.</summary>
        public static float Smooth(float from, float to, float x) { x = Mathf.Clamp01((x - from) / (to - from)); return x * x * (3f - 2f * x); }

        /// <summary>0..1 with a very soft start and end.</summary>
        public static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (t * 6f - 15f) + 10f); }
    }
}
