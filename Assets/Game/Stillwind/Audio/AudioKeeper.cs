using UnityEngine;

namespace Stillwind
{
    /// <summary>Runs the audio engine from its own object. When no director comes back for a few seconds (a scene without one), it fades out and tidies up.</summary>
    [AddComponentMenu(""), DisallowMultipleComponent, DefaultExecutionOrder(500)] // late, after the camera has moved
    sealed class AudioKeeper : MonoBehaviour
    {
        public AudioEngine Engine;
        float m_Alone;

        void LateUpdate()
        {
            if (Engine == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            m_Alone = AudioDirector.Current != null ? 0f : m_Alone + dt;
            Engine.Tick(m_Alone < 3f ? 1f : 0f, dt);
            if (m_Alone > 5f) Destroy(gameObject);
        }

        void OnDestroy() => Engine?.Release();
    }
}
