using UnityEngine;

namespace Stillwind
{
    /// <summary>People stop neither the explorer nor the lens. So whoever stands right before the lens dissolves, as the explorer does, or the back of a head
    /// would fill the picture. The same goes for somebody close to the lens who hides the explorer.</summary>
    [DefaultExecutionOrder(45), DisallowMultipleComponent, AddComponentMenu("")] // after the camera has moved
    sealed class PersonFade : MonoBehaviour
    {
        const float Close = 1.9f, Shoulders = 0.34f;
        BodyFade m_Fade;
        Renderer[] m_Look;
        float m_Left = 1f, m_Tall = 1.35f;
        Vector3 m_Eye;
        bool m_Close;

        /// <summary>How much of them is drawn, for tests and robots.</summary>
        internal float Left => m_Fade?.Left ?? 1f;

        internal void Be(float tall) => m_Tall = tall;

        void LateUpdate()
        {
            Camera lens = Cam.Rig?.Camera;
            if (lens == null) return;
            Vector3 eye = lens.transform.position, d = eye - transform.position;
            bool cut = (eye - m_Eye).sqrMagnitude > 4f; // another view: nobody may still be on the way back there
            m_Eye = eye;
            float seen = 1f;
            bool hides = false;
            if (d.x * d.x + d.z * d.z < Close * Close && Mathf.Abs(d.y) < 4f)
            {
                float over = d.y - Mathf.Clamp(d.y, 0.35f, m_Tall);
                seen = RigMath.Polite(new Vector3(d.x, over, d.z).magnitude);
                // The pause page lies over the same view, and a film goes dark with it before it begins: whoever has stepped aside stays there.
                hides = (Veil.Shown || Game.Mode == GameMode.Film && m_Left < 1f) && Player.Exists && !Speaks && Hides(eye, Player.Current.Position);
            }
            m_Close = seen < (m_Close ? 0.93f : 0.8f); // whole or not at all, like the explorer
            float to = m_Close || hides ? 0f : 1f;
            if (to >= 1f && m_Left >= 1f) return;
            float dt = cut ? 1f : Mathf.Min(Time.timeScale < 0.9f ? Time.unscaledDeltaTime : Time.deltaTime, 0.1f); // in a photograph time stands almost still
            m_Left = Mathf.MoveTowards(m_Left, to, dt / (to < m_Left ? 0.18f : 0.35f));
            if (m_Fade == null) Dress();
            m_Fade.Show(m_Left);
            if (m_Left >= 1f) { m_Fade.Forget(); m_Fade = null; } // next time they may carry something else
        }

        bool Speaks => TryGetComponent(out Villager v) && v.Speech != null && v.Speech.Showing && !v.Speech.Aside;

        bool Hides(Vector3 eye, Vector3 feet)
        {
            int n = 0;
            for (int i = 0; i < 3; i++) if (RigMath.Beside(eye, feet + new Vector3(0f, 0.6f + 0.36f * i, 0f), transform.position, m_Tall + 0.1f) < Shoulders) n++;
            return n >= 2;
        }

        void Dress()
        {
            m_Look = GetComponentsInChildren<Renderer>(true);
            m_Fade = new BodyFade(m_Look);
        }

        void OnDisable()
        {
            if (m_Fade == null) return;
            m_Left = 1f;
            m_Fade.Show(1f);
            m_Fade.Forget();
            m_Fade = null;
        }
    }
}
