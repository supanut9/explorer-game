using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A column of rising air. Anybody gliding through it is lifted. Stands on its transform and reaches height metres up.</summary>
    [AddComponentMenu("Stillwind/Updraft")]
    public sealed class Updraft : MonoBehaviour
    {
        public static readonly List<Updraft> All = new List<Updraft>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => All.Clear();

        public float radius = 7f, height = 40f;
        [Tooltip("Upward speed in the middle, in m/s. A glider sinks at 1.5.")] public float strength = 7f;
        public bool active = true;
        [Tooltip("Show rings and drifting leaves to a player close by.")] public bool visible = true;

        /// <summary>Set by things that breathe somebody up to a place, such as the whale: whoever glides in here is carried there without
        /// steering. Folding the wing drops out of it.</summary>
        [System.NonSerialized] public Transform carriesTo;
        /// <summary>Where on it, in its own axes.</summary>
        [System.NonSerialized] public Vector3 carriesOnto;

        float m_Next, m_Rise;

        /// <summary>The speed at which such a breath carries somebody at p, and how firmly, 0..1. It spirals up beside the place, bends
        /// over it well above the top, and lets go a few metres above the ground there.</summary>
        public static float Carry(Vector3 p, out Vector3 speed)
        {
            speed = Vector3.zero;
            for (int i = 0; i < All.Count; i++)
            {
                Updraft u = All[i];
                if (!u.active || u.carriesTo == null) continue;
                Vector3 foot = u.transform.position, goal = u.carriesTo.TransformPoint(u.carriesOnto), way = goal - foot, d = p - foot;
                way.y = d.y = 0f;
                float above = p.y - goal.y, along = way.sqrMagnitude > 1f ? Mathf.Clamp01(Vector3.Dot(d, way) / way.sqrMagnitude) : 0f; // 0 at the foot, 1 over the goal
                if (p.y < foot.y - 2f || above > 22f) continue;
                Vector3 aside = d - way * along;
                bool rising = above < 8.5f && along < 0.35f; // first straight up beside the place, only then across
                float off = rising ? d.magnitude : aside.magnitude, far = u.radius * 1.25f;
                if (off > far || !rising && above < 2.2f) continue;
                Vector3 climb = Vector3.zero, cross = way.normalized * Mathf.Lerp(6.5f, 3f, RigMath.Smooth(0.6f, 1f, along)) - aside * 0.8f + Vector3.up * Mathf.Lerp(0.8f, -2.4f, RigMath.Smooth(0.45f, 0.9f, along));
                if (rising)
                {
                    Vector3 outward = d.sqrMagnitude > 0.05f ? d.normalized : Vector3.forward;
                    climb = Vector3.Cross(Vector3.up, outward) * 4.2f + outward * Mathf.Clamp((3f - off) * 1.6f, -5f, 3f) + Vector3.up * 7.2f;
                }
                speed = rising ? Vector3.Lerp(climb, cross, RigMath.Smooth(5f, 8.5f, above)) : cross;
                return RigMath.Smooth(far, u.radius * 0.9f, off);
            }
            return 0f;
        }

        void OnEnable() { All.Add(this); m_Next = Random.value * 1.5f; }
        void OnDisable() => All.Remove(this);

        /// <summary>Upward speed at a point, and which way the middle is (length 0..1).</summary>
        public static float At(Vector3 p, out Vector3 inward) => At(p, out inward, out _);

        /// <summary>The same, and how wide the column is.</summary>
        public static float At(Vector3 p, out Vector3 inward, out float wide)
        {
            float best = 0f;
            inward = Vector3.zero;
            wide = 0f;
            for (int i = 0; i < All.Count; i++)
            {
                Updraft u = All[i];
                if (!u.active || u.strength <= 0f) continue;
                Vector3 d = p - u.transform.position;
                float r = Mathf.Sqrt(d.x * d.x + d.z * d.z) / Mathf.Max(u.radius, 0.1f);
                if (r >= 1f || d.y < -2f || d.y > u.height) continue;
                float edge = 1f - r * r * r * r, top = RigMath.Smooth(u.height, u.height * 0.85f, d.y);
                float lift = u.strength * edge * top;
                if (lift <= best) continue;
                best = lift;
                wide = u.radius;
                inward = new Vector3(-d.x, 0f, -d.z) * (1f / Mathf.Max(u.radius, 0.1f));
            }
            return best;
        }

        /// <summary>The way back to the middle for somebody who has just flown out of a column at the side.</summary>
        public static bool Beside(Vector3 p, float more, out Vector3 back, out float wide)
        {
            float best = float.MaxValue;
            back = Vector3.zero;
            wide = 0f;
            for (int i = 0; i < All.Count; i++)
            {
                Updraft u = All[i];
                if (!u.active || u.strength <= 0f) continue;
                Vector3 d = u.transform.position - p;
                float up = -d.y;
                d.y = 0f;
                if (up < -2f || up > u.height || d.magnitude > u.radius * more || d.magnitude >= best) continue;
                best = d.magnitude;
                back = d;
                wide = u.radius;
            }
            return best < float.MaxValue;
        }

        void Update()
        {
            if (!active || !visible || !Player.Exists) return;
            m_Next -= Time.deltaTime;
            if (m_Next > 0f) return;
            m_Next = 0.45f;
            Vector3 foot = transform.position, eye = Player.Current.Position;
            float dx = eye.x - foot.x, dz = eye.z - foot.z;
            if (dx * dx + dz * dz > 130f * 130f) return;
            m_Rise = Mathf.Repeat(m_Rise + height * 0.21f, height * 0.8f);
            Fx.Play(FxKind.WindRing, foot + Vector3.up * (m_Rise + 0.5f), Vector3.up, radius * 0.36f); // as wide as the column while it can be seen best
            float turn = Random.value * RigMath.Tau, out01 = Mathf.Sqrt(Random.value) * radius * 0.8f;
            Fx.Play(FxKind.Leaves, foot + new Vector3(Mathf.Cos(turn) * out01, Random.value * height * 0.5f + 0.4f, Mathf.Sin(turn) * out01), Vector3.up, 0.8f);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.6f, 0.9f, 1f, 0.8f);
            for (int i = 0; i <= 4; i++) Gizmos.DrawWireSphere(transform.position + Vector3.up * (height * i / 4f), radius);
        }
    }
}
