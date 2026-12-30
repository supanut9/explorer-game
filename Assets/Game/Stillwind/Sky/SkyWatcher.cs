using UnityEngine;

namespace Stillwind
{
    /// <summary>Notices when the player really looks at something rare in the sky, and writes it in the journal.</summary>
    [DisallowMultipleComponent]
    public sealed class SkyWatcher : MonoBehaviour
    {
        const float Pause = 0.2f;
        float m_Wait, m_Bow, m_Lights, m_Stars, m_Sun;

        void Update()
        {
            if (Game.Mode != GameMode.Play && Game.Mode != GameMode.Photo) return;
            m_Wait -= Time.unscaledDeltaTime;
            if (m_Wait > 0f) return;
            m_Wait = Pause;
            SkySystem sky = SkySystem.Current;
            Camera cam = SkySystem.Eye();
            if (sky == null || cam == null) return;

            bool real = !Clock.Borrowed, here = Game.Mode == GameMode.Play; // the hour on the camera's dial is only borrowed, and so is the height of its lens
            Hold(ref m_Bow, 1.4f, "rainbow", real && Weather.Rainbow > 0.35f && Rainbow(sky, cam));
            Hold(ref m_Lights, 2f, "aurora", real && Weather.Aurora > 0.35f && sky.Night > 0.6f && Lights(cam));
            Hold(ref m_Stars, 5f, "stargazing", here && sky.Night > 0.85f && Weather.Clouds < 0.62f && Weather.Rain + Weather.Snowfall < 0.05f && Gazing(cam));
            Hold(ref m_Sun, 2.5f, "sunrise", here && Clock.Hour < 9f && sky.SunHeight > -0.6f && sky.SunHeight < 7.5f && sky.Overcast < 0.5f && cam.transform.position.y > 24f && Sees(cam, Lift(sky.SunDirection)));
        }

        static void Hold(ref float held, float seconds, string id, bool now)
        {
            held = now ? held + Pause : 0f;
            if (held >= seconds) Progress.Discover(id);
        }

        // Two of seven spots along the bow are enough to call it seen.
        static bool Rainbow(SkySystem sky, Camera cam)
        {
            if (Progress.Found("rainbow")) return false;
            Vector3 centre = -sky.SunDirection, side = Vector3.Cross(Vector3.up, centre).normalized, up = Vector3.Cross(centre, side);
            int seen = 0;
            for (int i = -3; i <= 3 && seen < 2; i++)
            {
                float a = i * 22f * Mathf.Deg2Rad;
                Vector3 d = centre * Mathf.Cos(41.3f * Mathf.Deg2Rad) + (up * Mathf.Cos(a) + side * Mathf.Sin(a)) * Mathf.Sin(41.3f * Mathf.Deg2Rad);
                if (d.y > 0.03f && Sees(cam, d)) seen++;
            }
            return seen >= 2;
        }

        static bool Lights(Camera cam)
        {
            if (Progress.Found("aurora")) return false;
            for (int i = -2; i <= 2; i++)
                if (Sees(cam, Quaternion.Euler(-28f, i * 28f, 0f) * Vector3.forward)) return true;
            return false;
        }

        static bool Gazing(Camera cam)
        {
            if (Progress.Found("stargazing") || cam.transform.forward.y < 0.36f) return false;
            return !Player.Exists || Player.Current.Velocity.sqrMagnitude < 0.2f;
        }

        static Vector3 Lift(Vector3 d) => new Vector3(d.x, Mathf.Max(d.y, 0.02f), d.z).normalized;

        // In the picture, and neither a hill nor a house in front of it?
        static bool Sees(Camera cam, Vector3 direction)
        {
            Vector3 v = cam.transform.InverseTransformDirection(direction);
            float t = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.92f;
            if (v.z < 0.05f || Mathf.Abs(v.y) > v.z * t || Mathf.Abs(v.x) > v.z * t * cam.aspect) return false;
            Vector3 eye = cam.transform.position;
            if (Island.Ready)
                for (float s = 4f; s < 700f; s *= 1.22f)
                {
                    Vector3 p = eye + direction * s;
                    if (p.y > 180f) break;
                    if (Island.Height(p.x, p.z) > p.y) return false;
                }
            // the player's own head is no wall
            return !Physics.Raycast(eye, direction, out RaycastHit hit, 70f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                || Player.Exists && (hit.point - Player.Current.Position).sqrMagnitude < 6f;
        }
    }
}
