using UnityEngine;

namespace Stillwind
{
    /// <summary>Curves that every part of the sound system shares.</summary>
    static class AudioMath
    {
        const float Knee = 0.14f; // share of the range that sounds "right here"

        /// <summary>Volume slider to gain: even steps to the ear going down, and close to full at the usual settings of 0.8 to 0.9.</summary>
        public static float Taper(float slider) => Mathf.Pow(Mathf.Clamp01(slider), 1.3f);

        /// <summary>Eased 0..1 while x goes from a to b. a may be the larger one.</summary>
        public static float Ease(float a, float b, float x)
        {
            float t = Mathf.InverseLerp(a, b, x);
            return t * t * (3f - 2f * t);
        }

        /// <summary>What is left of a sound at a distance: full close by, half per doubling further out, and gone without an edge at its range.</summary>
        public static float Rolloff(float distance, float range)
        {
            float x = distance / range;
            if (x >= 1f) return 0f;
            float k = x / Knee, w = 1f - x * x * x * x;
            return w * w / Mathf.Sqrt(1f + k * k);
        }

        /// <summary>What a wall leaves of a sound: less of everything, and of the high notes almost nothing. walls: 0 open sky, 1 behind a shut door.</summary>
        public static void Muffle(AudioLowPassFilter filter, float walls, float cutoff)
        {
            bool on = walls > 0.002f;
            if (on) filter.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(20000f), Mathf.Log(cutoff), walls)); // even steps to the ear
            if (filter.enabled != on) filter.enabled = on;
        }

        // The island's bells ring D, E, F sharp, A and B. Moved by these many semitones they still belong to its song.
        static readonly int[] s_Steps = { -24, -19, -17, -12, -7, -5, 0, 5, 7, 12, 17, 19, 24 }, s_Notes = { 0, 5, 7, -5 };

        /// <summary>The pitch that lifts a sound by so many semitones.</summary>
        public static float Up(int semitones) => Mathf.Pow(2f, semitones / 12f);

        /// <summary>The nearest pitch at which a bell of the island rings in the key of the song.</summary>
        public static float InKey(float pitch)
        {
            float steps = 12f * Mathf.Log(Mathf.Max(pitch, 0.01f), 2f);
            int best = 0;
            foreach (int s in s_Steps) if (Mathf.Abs(steps - s) < Mathf.Abs(steps - best)) best = s;
            return Up(best);
        }

        /// <summary>One of four pitches that sound well one after the other and together, for things of which there are many.</summary>
        public static float Note(int n) => Up(s_Notes[(n & int.MaxValue) % s_Notes.Length]);

        /// <summary>Moves a value toward a goal, with its own pace for rising and falling. Seconds are the time to get two thirds of the way.</summary>
        public static float Chase(float now, float goal, float rise, float fall, float dt)
        {
            float next = now + (goal - now) * (1f - Mathf.Exp(-dt / Mathf.Max(goal > now ? rise : fall, 0.001f)));
            return Mathf.Abs(goal - next) < 0.0002f ? goal : next;
        }
    }

    /// <summary>A volume that only moves along an equal-power curve: two of them crossfade without a dip, and nothing ever jumps.</summary>
    struct AudioFade
    {
        float m_Turn; // 0..1, a quarter turn of a circle from silent to full

        public float Gain { get; private set; }
        public bool Silent => m_Turn <= 0f;

        public void Set(float gain)
        {
            m_Turn = Mathf.Asin(Mathf.Clamp01(gain)) * (2f / Mathf.PI);
            Gain = Mathf.Clamp01(gain);
        }

        /// <summary>seconds is the time a whole fade from silent to full takes.</summary>
        public void Toward(float gain, float seconds, float dt)
        {
            float goal = Mathf.Asin(Mathf.Clamp01(gain)) * (2f / Mathf.PI);
            if (goal == m_Turn) return;
            m_Turn = Mathf.MoveTowards(m_Turn, goal, dt / Mathf.Max(seconds, 0.02f));
            Gain = Mathf.Sin(m_Turn * (Mathf.PI * 0.5f));
        }
    }
}
