using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Leaves that fell into the river. They ride on the current: turning slowly through the pools, quick over the shallows,
    /// around the rocks and over the edge, so the eye has something to follow. Only the stretch near the viewer has any.</summary>
    sealed class RiverLeaves
    {
        const int Each = 15;       // of every colour
        const float Reach = 44f;   // metres of river, up and down from the viewer

        struct Leaf { public float S, D, Yaw, Turn, Size, Phase, Pace, Show; }

        static readonly string[] s_Colours = { "cloth_mustard", "cloth_coral" };
        readonly Leaf[] m_Leaves;
        readonly RenderParams[] m_Looks;
        readonly Matrix4x4[] m_At = new Matrix4x4[Each];
        readonly RiverCourse m_River;
        readonly Mesh m_Mesh;
        float m_Time;
        uint m_Dice = 7919;

        public RiverLeaves(RiverCourse river)
        {
            m_River = river;
            m_Mesh = PlayMesh.Get("River leaf", Shape);
            m_Looks = new RenderParams[s_Colours.Length];
            for (int i = 0; i < m_Looks.Length; i++)
                m_Looks[i] = new RenderParams(ThingShapes.Paint(s_Colours[i])) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off };
            m_Leaves = new Leaf[Each * m_Looks.Length];
            for (int i = 0; i < m_Leaves.Length; i++)
                m_Leaves[i] = new Leaf
                {
                    S = Dice() * Reach * 2f, D = (Dice() * 2f - 1f) * 1.6f, Yaw = Dice() * 360f, Turn = (Dice() * 2f - 1f) * 38f,
                    Size = Mathf.Lerp(0.85f, 1.45f, Dice()), Phase = Dice() * 20f, Pace = Mathf.Lerp(0.62f, 0.92f, Dice()),
                };
        }

        float Dice() { m_Dice = m_Dice * 1664525u + 1013904223u; return (m_Dice >> 8) / 16777216f; }

        // A folded leaf with both ends curled up, 21 cm long.
        static void Shape(PlayMesh m)
        {
            Vector3 stem = new Vector3(0f, 0.022f, -0.1f), tip = new Vector3(0f, 0.034f, 0.11f), back = new Vector3(0f, 0f, -0.035f), front = new Vector3(0f, 0.002f, 0.04f);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Paint = new Color(1f, s > 0 ? 0.62f : 0.38f, 0.1f, 0f);
                Vector3 low = new Vector3(0.054f * s, 0.018f, -0.036f), high = new Vector3(0.046f * s, 0.02f, 0.04f);
                void Up(Vector3 a, Vector3 b, Vector3 c) { if (s > 0) m.Sheet(a, b, c); else m.Sheet(a, c, b); }
                Up(stem, back, low);
                Up(back, front, low);
                Up(front, high, low);
                Up(front, tip, high);
            }
        }

        public void Tick(float dt, Vector3 eye)
        {
            if (m_River.Fill < 0.05f) return;
            m_River.Nearest(eye.x, eye.z, out float here, out _);
            Vector3 middle = m_River.PointAt(here);
            if ((middle - eye).sqrMagnitude > 90f * 90f) return;
            m_Time += dt;
            float span = Reach * 2f, from = Mathf.Clamp(here - Reach, 3f, m_River.Length - span - 6f);
            float edge = m_River.LipS - 0.5f, pool = m_River.Rows[m_River.Foot].S + 2.4f;
            var bounds = new Bounds(middle, Vector3.one * (span + 20f));
            for (int c = 0; c < m_Looks.Length; c++)
            {
                int n = 0;
                for (int i = c * Each; i < (c + 1) * Each; i++)
                {
                    ref Leaf l = ref m_Leaves[i];
                    if (l.S < from || l.S > from + span) { l.S = from + Mathf.Repeat(l.S - from, span); l.Show = 0f; }
                    if (l.S > edge && l.S < pool) { l.S = pool; l.D *= 0.6f; l.Show = 0f; } // over the fall it is lost in the white
                    m_River.BanksAt(l.S, out float left, out float right);
                    float bank = Mathf.Max((l.D >= 0f ? right : left) - 0.5f, 0.4f), aside = Mathf.Clamp(l.D / bank, -1f, 1f);
                    float run = m_River.SpeedAt(l.S) * l.Pace * (1f - 0.5f * aside * aside);
                    float drift = RiverBed.Dodge(l.S, l.D, 0.1f) * run * 0.6f + Mathf.Sin(l.Phase + l.S * 0.19f) * 0.16f * run - Mathf.Max(Mathf.Abs(aside) - 0.8f, 0f) * 5f * Mathf.Sign(aside) * 0.5f;
                    l.S += run * dt;
                    l.D = Mathf.Clamp(l.D + drift * dt, -Mathf.Max(left - 0.4f, 0.2f), Mathf.Max(right - 0.4f, 0.2f));
                    l.Yaw += l.Turn * (0.5f + 0.4f * run) * dt;
                    bool rides = m_River.FillAt(l.S) > 0.6f && !(l.S > edge - 1.2f && l.S < edge) && l.S < from + span - 1.5f;
                    l.Show = Mathf.MoveTowards(l.Show, rides ? 1f : 0f, dt * 1.5f);
                    if (l.Show < 0.02f) continue;
                    float rock = m_Time * 1.9f + l.Phase;
                    Vector3 p = m_River.PointAt(l.S) + RiverCourse.Side(m_River.AlongAt(l.S)) * l.D;
                    p.y += 0.022f + 0.012f * Mathf.Sin(rock) + m_River.WavesAt(l.S, l.D) * (1f - aside * aside);
                    m_At[n++] = Matrix4x4.TRS(p, Quaternion.Euler(4f * Mathf.Sin(rock * 0.8f), l.Yaw, 5f * Mathf.Cos(rock)), Vector3.one * (l.Size * l.Show * (2f - l.Show)));
                }
                if (n == 0 || m_Looks[c].material == null) continue;
                m_Looks[c].worldBounds = bounds;
                Graphics.RenderMeshInstanced(m_Looks[c], m_Mesh, 0, m_At, n);
            }
        }
    }
}
