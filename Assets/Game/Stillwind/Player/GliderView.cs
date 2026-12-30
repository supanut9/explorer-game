using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The cloth wing. It snaps open over the head, leans into turns a moment before the body does, ripples in the wind
    /// and folds away again. Its origin is the grip bar.</summary>
    sealed class GliderView
    {
        static readonly int s_Size = Shader.PropertyToID("_SwaySize"), s_Mode = Shader.PropertyToID("_SwayMode");

        readonly Transform m_Wing;
        readonly List<Material> m_Cloth = new List<Material>();
        readonly List<float> m_Calm = new List<float>();
        Mesh m_OwnMesh;
        float m_Open, m_OpenSpeed, m_Fall, m_FallSpeed, m_Ripple, m_Roll, m_RollSpeed, m_Pitch, m_PitchSpeed, m_Time;
        bool m_Up;

        public bool Visible => m_Wing != null && m_Wing.gameObject.activeSelf;
        public Transform Wing => m_Wing;

        public GliderView(Transform parent)
        {
            GameObject model = Bank.Model("glider"), g;
            if (model != null) { g = Object.Instantiate(model, parent, false); g.name = "Glider"; }
            else g = Sew(parent);
            m_Wing = g.transform;
            m_Wing.localScale = Vector3.one;
            foreach (Collider c in g.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true)) Soften(r);
            g.SetActive(false);
        }

        /// <summary>The wing ripples more than other cloth just after it opens, so it gets cloth of its own.</summary>
        void Soften(Renderer r)
        {
            Material[] all = r.sharedMaterials;
            bool any = false;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || !all[i].name.StartsWith("cloth") || !all[i].HasProperty(s_Size)) continue;
                all[i] = new Material(all[i]) { name = all[i].name + " (wing)" };
                all[i].SetFloat(s_Mode, 1f);
                m_Cloth.Add(all[i]);
                m_Calm.Add(Mathf.Max(all[i].GetFloat(s_Size), 0.12f));
                any = true;
            }
            if (any) r.sharedMaterials = all;
        }

        public void Destroy()
        {
            foreach (Material m in m_Cloth) Object.Destroy(m);
            if (m_OwnMesh != null) Object.Destroy(m_OwnMesh);
            if (m_Wing != null) Object.Destroy(m_Wing.gameObject);
        }

        public void Open()
        {
            m_Up = true;
            m_Time = 0f;
            if (!Visible) { m_Open = 0.04f; m_OpenSpeed = 2f; m_Fall = 1f; m_FallSpeed = 0f; m_Roll = m_RollSpeed = m_Pitch = m_PitchSpeed = 0f; }
            m_Ripple = 1f;
            if (m_Wing != null) m_Wing.gameObject.SetActive(true);
        }

        /// <summary>Away at once, for a player who is suddenly somewhere else.</summary>
        public void Stow()
        {
            if (m_Wing == null) return;
            m_Up = false;
            m_Open = 0f;
            m_Wing.gameObject.SetActive(false);
        }

        public void Close()
        {
            if (!m_Up) return;
            m_Up = false;
            m_Time = 0f;
            m_Ripple = Mathf.Max(m_Ripple, 0.7f);
        }

        /// <summary>grip: middle of the hands. turn: how the body hangs. lead: extra lean to the right and nose down, in degrees.</summary>
        public void Tick(float dt, Vector3 grip, Quaternion turn, float size, float roll, float pitch, float air)
        {
            if (!Visible || dt <= 0f) return;
            m_Time += dt;
            RigMath.Spring(ref m_Open, ref m_OpenSpeed, m_Up ? 1f : 0f, m_Up ? 24f : 26f, m_Up ? 0.42f : 0.9f, dt);
            RigMath.Spring(ref m_Fall, ref m_FallSpeed, m_Up ? 0f : 1f, 17f, m_Up ? 0.55f : 0.95f, dt); // tipped back until the air fills it
            if (!m_Up && (m_Open < 0.03f || m_Time > 0.5f)) { m_Wing.gameObject.SetActive(false); m_Open = 0f; return; }
            RigMath.Spring(ref m_Roll, ref m_RollSpeed, roll, 9f, 0.55f, dt);
            RigMath.Spring(ref m_Pitch, ref m_PitchSpeed, pitch, 9f, 0.5f, dt);
            float t = Time.time, shiver = Mathf.Clamp01((air - 9f) / 7f);
            float flutterRoll = 0.9f * RigMath.Drift(t * 2.1f, 3f) + shiver * 0.35f * Mathf.Sin(t * 31f), flutterPitch = 0.8f * RigMath.Drift(t * 1.7f, 8f);
            m_Wing.SetPositionAndRotation(grip, turn * RigMath.Ypr(0f, m_Pitch + flutterPitch - m_Fall * 38f, -(m_Roll + flutterRoll)));
            // the spars swing out to the sides like an umbrella
            float open = Mathf.Max(m_Open, 0.03f), span = Mathf.LerpUnclamped(0.10f, 1f, open), depth = Mathf.LerpUnclamped(0.45f, 1f, open), rise = Mathf.LerpUnclamped(0.55f, 1f, open);
            m_Wing.localScale = new Vector3(span, rise, depth) * size;
            m_Ripple = RigMath.To(m_Ripple, 0f, 0.22f, dt);
            for (int i = 0; i < m_Cloth.Count; i++) m_Cloth[i].SetFloat(s_Size, m_Calm[i] * (0.55f + 0.5f * shiver) + 0.75f * m_Ripple);
        }

        // ---------------------------------------------------------------- a plain wing for as long as nobody has built a better one
        GameObject Sew(Transform parent)
        {
            var root = new GameObject("Glider");
            root.transform.SetParent(parent, false);
            Material coral = Cloth("cloth_coral"), wood = Cloth("wood");
            const int U = 16, V = 5;
            var v = new Vector3[(U + 1) * (V + 1)];
            var uv = new Vector2[v.Length];
            var c = new Color[v.Length];
            var tri = new int[U * V * 6];
            int k = 0;
            for (int i = 0; i <= U; i++)
                for (int j = 0; j <= V; j++)
                {
                    float x = (float)i / U * 2f - 1f, a = Mathf.Abs(x), s = (float)j / V;
                    float front = 0.95f - 0.95f * a * a * 0.75f, back = -0.42f + 0.12f * a - 0.07f * Mathf.Abs(Mathf.Sin(a * Mathf.PI * 4f));
                    int n = i * (V + 1) + j;
                    v[n] = new Vector3(x * 1.7f, 0.86f - 0.20f * a * a + 0.12f * Mathf.Sin(s * Mathf.PI) * (1f - 0.6f * a), Mathf.Lerp(front, back, s));
                    uv[n] = new Vector2(x * 1.7f, s * 1.4f);
                    c[n] = new Color(1f, i / 4 % 2 == 0 ? 0.35f : 0.7f, j == 0 || j == V ? 0.6f : 0f, Mathf.Max(0f, s - 0.4f));
                    if (i == U || j == V) continue;
                    tri[k++] = n; tri[k++] = n + V + 1; tri[k++] = n + 1;
                    tri[k++] = n + 1; tri[k++] = n + V + 1; tri[k++] = n + V + 2;
                }
            m_OwnMesh = new Mesh { name = "Plain wing" };
            m_OwnMesh.SetVertices(v);
            m_OwnMesh.SetUVs(0, uv);
            m_OwnMesh.SetColors(c);
            m_OwnMesh.SetTriangles(tri, 0);
            m_OwnMesh.RecalculateNormals();
            m_OwnMesh.RecalculateTangents();
            m_OwnMesh.RecalculateBounds();
            var sail = new GameObject("Sail");
            sail.transform.SetParent(root.transform, false);
            sail.AddComponent<MeshFilter>().sharedMesh = m_OwnMesh;
            sail.AddComponent<MeshRenderer>().sharedMaterial = coral;
            Stick(new Vector3(-0.40f, 0f, 0f), new Vector3(0.40f, 0f, 0f));
            Stick(new Vector3(-0.40f, 0f, 0f), new Vector3(0f, 0.86f, 0.08f));
            Stick(new Vector3(0.40f, 0f, 0f), new Vector3(0f, 0.86f, 0.08f));
            Stick(new Vector3(0f, 0.90f, 0.98f), new Vector3(0f, 0.84f, -0.70f));
            return root;

            void Stick(Vector3 a, Vector3 b)
            {
                GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                g.name = "Spar";
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = (a + b) * 0.5f;
                g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
                g.transform.localScale = new Vector3(0.036f, (b - a).magnitude * 0.5f, 0.036f);
                g.GetComponent<Renderer>().sharedMaterial = wood;
            }
        }

        static Material Cloth(string name)
        {
            Material m = Bank.Material(name);
            if (m != null) return m;
            Shader s = Bank.Shader("Stillwind/Prop");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
            return s != null ? new Material(s) { name = name } : null;
        }
    }
}
