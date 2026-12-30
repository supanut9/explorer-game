using UnityEngine;

namespace Stillwind
{
    /// <summary>The roar of the waterfall, and the river's murmur from whichever part of it is closest to you.</summary>
    public sealed class WaterSounds
    {
        readonly RiverCourse m_River;
        readonly Transform m_FallAt, m_RiverAt;
        ISoundLoop m_Fall, m_Flow;

        public WaterSounds(RiverCourse river, Vector3 fall, Transform parent)
        {
            m_River = river;
            m_FallAt = Spot("Sound of the waterfall", fall, parent);
            m_RiverAt = Spot("Sound of the river", fall, parent);
        }

        static Transform Spot(string name, Vector3 at, Transform parent)
        {
            var t = new GameObject(name) { hideFlags = HideFlags.DontSave }.transform;
            t.SetParent(parent, false);
            t.position = at;
            return t;
        }

        public void Tick(float dt, Vector3 ear)
        {
            if (Sfx.Backend == null) return;
            m_Fall ??= Sfx.Loop("waterfall", m_FallAt, 0f, 170f);
            m_Flow ??= Sfx.Loop("river_flow", m_RiverAt, 0f, 60f);
            float ease = 1f - Mathf.Exp(-dt * 2.5f);

            float falls = m_River.FallAge > 0.5f ? m_River.FillAt(m_River.LipS) : 0f;
            m_Fall.Volume = Mathf.Lerp(m_Fall.Volume, falls, ease);
            m_Fall.Pitch = Mathf.Lerp(0.90f, 1f, falls);

            m_River.Nearest(ear.x, ear.z, out float s, out _);
            s = Mathf.Min(s, Mathf.Max(m_River.Front, 0f)); // the river sounds only as far as its water has come
            float full = m_River.FillAt(s - 9f), pace = m_River.SpeedAt(s);
            m_RiverAt.position = Vector3.Lerp(m_RiverAt.position, m_River.PointAt(s), 1f - Mathf.Exp(-dt * 6f));
            m_Flow.Volume = Mathf.Lerp(m_Flow.Volume, full * Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0.8f, 3f, pace)), ease);
            m_Flow.Pitch = Mathf.Lerp(m_Flow.Pitch, Mathf.Lerp(0.92f, 1.08f, Mathf.InverseLerp(0.8f, 3f, pace)), ease);
        }

        public void Dispose()
        {
            m_Fall?.Dispose();
            m_Flow?.Dispose();
            m_Fall = m_Flow = null;
        }
    }
}
