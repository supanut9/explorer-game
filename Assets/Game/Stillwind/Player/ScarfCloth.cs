using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>The two hanging ends of the scarf and the body, as far as cloth cares. Knows nothing of scenes and meshes. ScarfJob moves it.</summary>
    sealed class ScarfTails
    {
        internal const int Tails = 2, Rows = 14; // the first row sits in the knot
        internal const int Fine = 2, Lines = (Rows - 1) * Fine + 1, Across = 7, Ring = Across * 2, Threads = 9;
        internal const int TailVerts = Lines * Ring + Threads * 6;
        /// <summary>Balls for chest, shoulders, head and hips, then the arms.</summary>
        internal const int Limbs = 5, Shapes = Limbs + 4;
        internal static readonly float[] Length = { 0.80f, 0.60f }, Width = { 0.128f, 0.116f };
        // tied left of the pack, so that one sees it: where the tails leave the band, from the neck joint, and which way
        static readonly Vector3[] s_Pin = { new Vector3(-0.100f, 0.030f, -0.090f), new Vector3(-0.064f, 0.030f, -0.090f) };
        static readonly Vector3[] s_Way = { new Vector3(-0.046f, 0.010f, -0.042f), new Vector3(-0.014f, 0.010f, -0.042f) };

        public readonly Vector3[] V = new Vector3[Tails * TailVerts], N = new Vector3[Tails * TailVerts];
        public readonly Vector4[] T = new Vector4[Tails * TailVerts];
        readonly Vector3[] m_At = new Vector3[Tails * Rows], m_Old = new Vector3[Tails * Rows], m_Speed = new Vector3[Tails * Rows], m_Side = new Vector3[Tails * Rows], m_Touch = new Vector3[Tails * Rows];
        readonly float[] m_Wide = new float[Tails * Rows];
        readonly Vector3[] m_Pin = new Vector3[Tails], m_PinWas = new Vector3[Tails], m_PinWay = new Vector3[Tails], m_PinSide = new Vector3[Tails];
        readonly Vector3[] m_End = new Vector3[Shapes * 2], m_EndWas = new Vector3[Shapes * 2];
        readonly float[] m_Size = new float[Shapes];
        // a rounded box for the backpack
        Vector3 m_Pack, m_PackWas, m_PackMiddle, m_PackHalf;
        Quaternion m_PackTurn = Quaternion.identity;
        float m_PackRound;
        readonly float m_K;
        Vector3 m_Neck;
        float m_Flutter;

        /// <summary>Speed of the air at the neck in m/s.</summary>
        public float Air { get; private set; }
        /// <summary>Lay the cloth down anew.</summary>
        public bool Fresh = true;
        /// <summary>0..1: the body lies or swims. Then the tails lie down along it, towards the feet, instead of hanging from the neck.</summary>
        public float Flat;
        /// <summary>0..1: they float. Water holds them back, wind hardly moves them.</summary>
        public float Wet;
        /// <summary>How the floor climbs, per metre from the neck. A hammock is no level ground.</summary>
        public Vector3 Tilt;
        public Vector3 Neck => m_Neck;

        public ScarfTails(float size, bool bedroll)
        {
            m_K = size;
            m_PackMiddle = bedroll ? new Vector3(0f, 0.035f, -0.190f) : new Vector3(0f, -0.022f, -0.185f); // from the chest joint
            m_PackHalf = (bedroll ? new Vector3(0.115f, 0.165f, 0.040f) : new Vector3(0.115f, 0.140f, 0.032f)) * m_K;
            m_PackRound = 0.052f * m_K;
            float[] sizes = { 0.128f, 0.078f, 0.078f, 0.190f, 0.150f, 0.062f, 0.056f, 0.062f, 0.056f };
            for (int i = 0; i < Shapes; i++) m_Size[i] = sizes[i] * m_K;
            for (int t = 0; t < Tails; t++)
            {
                for (int r = 0; r < Rows; r++) m_Wide[t * Rows + r] = Width[t] * m_K * Mathf.Lerp(0.44f, 1f, RigMath.Smooth01((float)r / (Rows - 1) / 0.34f)); // gathered in the knot
            }
        }

        /// <summary>Where the body is now. arms: shoulder, elbow and wrist, left then right.</summary>
        public void Body(Vector3 neck, Quaternion turn, Vector3 chest, Quaternion chestTurn, Vector3 head, Quaternion headTurn, Vector3 hips, Vector3[] arms)
        {
            m_Neck = neck;
            Vector3 ahead = chestTurn * new Vector3(0f, 1f, 1f);
            ahead.y = 0f;
            ahead = RigMath.Square(ahead, default, new Vector3(0f, 0f, 1f));
            Vector3 left = chestTurn * new Vector3(-1f, 0f, 0f); // their own left, also for somebody who lies on their back
            left.y = 0f;
            left = RigMath.Square(left, ahead, new Vector3(-ahead.z, 0f, ahead.x));
            for (int t = 0; t < Tails; t++)
            {
                Vector3 way = s_Way[t].normalized;
                m_Pin[t] = neck + turn * s_Pin[t] * m_K;
                m_PinWay[t] = turn * way;
                m_PinSide[t] = turn * RigMath.Square(new Vector3(-way.z, 0f, way.x), way, new Vector3(1f, 0f, 0f));
                if (Flat <= 0f) continue;
                Vector3 lie = (left * (t == 0 ? 0.42f : 0.16f) - ahead).normalized;
                m_PinWay[t] = Vector3.Lerp(m_PinWay[t], lie, Flat).normalized;
                m_PinSide[t] = RigMath.Square(Vector3.Lerp(m_PinSide[t], Vector3.Cross(lie, Vector3.up), Flat), m_PinWay[t], -left);
            }
            m_End[0] = chest + chestTurn * new Vector3(0f, 0.105f, -0.005f) * m_K;
            m_End[2] = chest + chestTurn * new Vector3(-0.115f, 0.125f, -0.010f) * m_K;
            m_End[4] = chest + chestTurn * new Vector3(0.115f, 0.125f, -0.010f) * m_K;
            m_End[6] = head + headTurn * new Vector3(0f, 0.015f, 0.010f) * m_K;
            m_End[8] = hips;
            for (int i = 0; i < 4; i++)
            {
                int from = i / 2 * 3 + i % 2;
                m_End[(Limbs + i) * 2] = arms[from];
                m_End[(Limbs + i) * 2 + 1] = arms[from + 1];
            }
            m_PackTurn = chestTurn;
            m_Pack = chest + chestTurn * m_PackMiddle * m_K;
            if (Fresh) Remember();
        }

        void Remember()
        {
            for (int i = 0; i < m_Pin.Length; i++) m_PinWas[i] = m_Pin[i];
            for (int i = 0; i < m_End.Length; i++) m_EndWas[i] = m_End[i];
            m_PackWas = m_Pack;
        }

        /// <summary>Call after Body. speed is how fast the neck moves, floor the height the tails lie down on.</summary>
        public unsafe void Move(float dt, Vector3 wind, Vector3 speed, float floor)
        {
            if (!(Air < 1e4f)) { Air = 0f; m_Flutter = 0f; }
            if (!Fresh)
            {
                Air = RigMath.To(Air, (wind - speed).magnitude, 0.05f, dt);
                m_Flutter = Mathf.Repeat(m_Flutter + dt * Mathf.Min(2.6f + 2.4f * Air, 34f), RigMath.Tau * 100f);
            }
            int steps = Fresh ? 60 : Mathf.Clamp(Mathf.CeilToInt(dt / 0.0095f), 1, 6);
            Vector3 back = RigMath.Square(m_PackTurn * new Vector3(0f, 0f, -1f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, -1f));
            fixed (Vector3* at = m_At, old = m_Old, way = m_Speed, side = m_Side, touch = m_Touch, pin = m_Pin, pinWas = m_PinWas, pinWay = m_PinWay, pinSide = m_PinSide, end = m_End, endWas = m_EndWas, v = V, n = N)
            fixed (Vector4* t = T)
            fixed (float* wide = m_Wide, size = m_Size)
            {
                var job = new ScarfJob
                {
                    At = at, Old = old, Speed = way, Side = side, Touch = touch, Pin = pin, PinWas = pinWas, PinWay = pinWay, PinSide = pinSide, End = end, EndWas = endWas, V = v, N = n, T = t, Wide = wide, Size = size,
                    Pack = m_Pack, PackWas = m_PackWas, PackHalf = m_PackHalf, PackTurn = m_PackTurn, PackBack = RigMath.Inv(m_PackTurn), PackRound = m_PackRound, PackDepth = (m_PackMiddle.z + 0.01f) * m_K - Flat * 8f,
                    Tilt = Tilt * Flat, Wet = Wet,
                    Wind = wind * (1f - 0.9f * Wet), Drift = Fresh ? Vector3.zero : speed, Middle = m_Neck, Lean = back * 0.68f + new Vector3(0f, 0.73f, 0f), Floor = floor, K = m_K, Flutter = m_Flutter, Air = Air,
                    Along0 = Along(0), Along1 = Along(1), Steps = steps, H = Fresh ? 0.012f : dt / steps, Fresh = Fresh ? 1 : 0
                };
#if SCARF_ALONE
                job.Execute(); // tools that try the cloth without Unity
#else
                job.Run();
#endif
            }
            Fresh = false;
            Remember();
        }

        float Along(int t) => Length[t] * m_K / (Rows - 1);

        // ---------------------------------------------------------------- how the cloth is woven
        internal const int Stripes = 2, PlainCount = Tails * ((Lines - 1 - Stripes) * Ring + (Across - 1) + Threads * 3) * 6, LightCount = Tails * Stripes * Ring * 6;

        /// <summary>Two pale stripes near the end.</summary>
        static bool Striped(int line) => line == Lines - 4 || line == Lines - 7;

        public static void Weave(Vector2[] uv, Color[] colour, int[] plain, int[] light)
        {
            int p = 0, q = 0;
            for (int t = 0; t < Tails; t++)
            {
                int v = t * TailVerts, fringe = v + Lines * Ring;
                for (int j = 0; j < Lines; j++)
                    for (int c = 0; c < Ring; c++)
                    {
                        int across = c < Across ? c : Ring - 1 - c, c1 = (c + 1) % Ring, a = v + j * Ring + c, right = v + j * Ring + c1;
                        float s = (float)j / (Lines - 1), u = across * (1f / (Across - 1));
                        bool rim = across == 0 || across == Across - 1 || j == Lines - 1;
                        uv[a] = new Vector2(u * Width[t] + t * 0.37f, s * Length[t]);
                        colour[a] = new Color(Mathf.Lerp(0.72f, 1f, RigMath.Smooth01(s / 0.2f)) * (across % 2 == 0 ? 0.94f : 1f) * (c < Across ? 1f : 0.93f), 0.5f, rim ? 0.45f : 0f, 0f);
                        if (j == Lines - 1) continue;
                        if (Striped(j)) q = Quad(light, q, a, right, a + Ring, right + Ring);
                        else p = Quad(plain, p, a, right, a + Ring, right + Ring);
                    }
                int last = v + (Lines - 1) * Ring;
                for (int c = 0; c < Across - 1; c++) p = Quad(plain, p, last + c, last + c + 1, last + Ring - 1 - c, last + Ring - 2 - c); // the end is closed
                for (int i = 0; i < Threads; i++)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = fringe + i * 6;
                        uv[a + e] = new Vector2(i * 0.013f + e * 0.004f + t * 0.37f, Length[t]);
                        uv[a + 3 + e] = uv[a + e] + new Vector2(0f, 0.05f);
                        colour[a + e] = new Color(0.85f, 0.56f, 0.2f, 0f);
                        colour[a + 3 + e] = new Color(1f, 0.56f, 0.2f, 0f);
                        p = Quad(plain, p, a + e, a + (e + 1) % 3, a + 3 + e, a + 3 + (e + 1) % 3);
                    }
            }
        }

        internal static int Quad(int[] to, int i, int a, int right, int down, int both)
        {
            to[i] = a; to[i + 1] = right; to[i + 2] = down;
            to[i + 3] = right; to[i + 4] = both; to[i + 5] = down;
            return i + 6;
        }
    }

    /// <summary>The explorer's scarf: a band wound round the neck and two long tails of wool. The tails rest on the backpack
    /// while standing, sway in the wind and stream behind when running or gliding. Positions are world space, so every start, stop
    /// and turn shows in them.</summary>
    sealed class ScarfCloth
    {
        readonly ScarfTails m_Tails;
        readonly Mesh m_Mesh, m_BandMesh;
        readonly Transform m_Cloth, m_Band, m_NeckBone;
        readonly Vector3[] m_Arms = new Vector3[6];
        readonly float m_K;

        /// <summary>Each of the two explorers has a colour of their own, on every screen the same.</summary>
        public static Material Colour(bool second) => Bank.Material(second ? "cloth_mustard" : "cloth_teal");

        /// <summary>Speed of the air at the neck in m/s, for sound.</summary>
        public float Air => m_Tails.Air;
        /// <summary>Extra wind in m/s, for a flight that is held still in front of the photographer.</summary>
        public Vector3 Breeze;

        public ScarfCloth(Transform parent, HumanRig rig, Material main, Material stripe, bool bedroll)
        {
            m_K = Mathf.Max(rig.Size, 0.1f);
            m_NeckBone = rig.Bone("neck");
            m_Tails = new ScarfTails(m_K, bedroll);
            m_Mesh = Weave();
            m_Own[0] = main = Shaken(main);
            m_Own[1] = stripe = Shaken(stripe);
            m_Cloth = Show("Scarf", m_Mesh, parent, main, stripe);
            m_BandMesh = Band();
            m_Band = Show("Scarf band", m_BandMesh, parent, main, null);
            m_Band.localScale = Vector3.one * m_K;
        }

        readonly Material[] m_Own = new Material[2];
        /// <summary>Snow does not stay on cloth that is always moving.</summary>
        static Material Shaken(Material of)
        {
            if (of == null) return null;
            var m = new Material(of) { hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_Outdoors")) m.SetFloat("_Outdoors", 0.03f);
            return m;
        }

        static Transform Show(string name, Mesh mesh, Transform parent, Material a, Material b)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterials = b != null ? new[] { a, b } : new[] { a };
            r.shadowCastingMode = ShadowCastingMode.On;
            return g.transform;
        }

        public void Destroy()
        {
            if (m_Cloth != null) Object.Destroy(m_Cloth.gameObject);
            if (m_Band != null) Object.Destroy(m_Band.gameObject);
            Object.Destroy(m_Mesh);
            Object.Destroy(m_BandMesh);
            foreach (Material m in m_Own) if (m != null) Object.Destroy(m);
        }

        /// <summary>Lay the cloth down anew. Call after a teleport.</summary>
        public void Snap() => m_Tails.Fresh = true;

        /// <summary>Call after the body has been posed. floor is the height the tails lie down on.</summary>
        public void Tick(float dt, HumanRig rig, float floor, float flat = 0f, float wet = 0f)
        {
            if (dt < 1e-5f && !m_Tails.Fresh || m_NeckBone == null) return;
            dt = Mathf.Clamp(dt, 0.001f, 0.05f);
            Vector3 was = m_Tails.Neck, neck = m_NeckBone.position;
            Vector3 tip = m_Tails.V[m_Tails.V.Length - 1];
            if (!((neck - was).sqrMagnitude <= 9f) || !(tip.sqrMagnitude < 100f)) m_Tails.Fresh = true; // written this way round so that a number that is none is caught as well
            Quaternion chest = rig.ChestRotation, turn = Quaternion.Slerp(chest, rig.HeadRotation, 0.22f);
            for (int i = 0; i < 6; i++) m_Arms[i] = rig.ArmJoint(i / 3, i % 3);
            m_Tails.Flat = flat;
            m_Tails.Wet = wet;
            if (flat > 0f && wet <= 0f)
            {
                // from the neck to the hips, whatever they lie on
                Vector3 down = rig.HipsPosition - neck;
                float climb = down.y, far = down.x * down.x + down.z * down.z;
                down.y = 0f;
                m_Tails.Tilt = far > 0.01f ? down * Mathf.Clamp(climb / far, -4f, 4f) : Vector3.zero;
                floor = Mathf.Lerp(floor, neck.y - Mathf.Lerp(0.155f, 0.075f, rig.OnBack) * m_K, flat);
            }
            else m_Tails.Tilt = Vector3.zero;
            m_Tails.Body(neck, turn, rig.ChestPosition, chest, rig.HeadPosition, rig.HeadRotation, rig.HipsPosition, m_Arms);
            m_Tails.Move(dt, Wind.At(neck) * 3.4f + Breeze, (neck - was) * (1f / dt), floor);
            m_Band.SetPositionAndRotation(neck, turn);
            m_Cloth.SetPositionAndRotation(neck, Quaternion.identity);
            m_Mesh.SetVertices(m_Tails.V, 0, m_Tails.V.Length, Quiet);
            m_Mesh.SetNormals(m_Tails.N, 0, m_Tails.N.Length, Quiet);
            m_Mesh.SetTangents(m_Tails.T, 0, m_Tails.T.Length, Quiet);
        }
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

        Mesh Weave()
        {
            int all = m_Tails.V.Length;
            var uv = new Vector2[all];
            var colour = new Color[all];
            var plain = new int[ScarfTails.PlainCount];
            var light = new int[ScarfTails.LightCount];
            ScarfTails.Weave(uv, colour, plain, light);
            var mesh = new Mesh { name = "Scarf tails" };
            mesh.MarkDynamic();
            mesh.SetVertices(m_Tails.V);
            mesh.SetNormals(m_Tails.N);
            mesh.SetTangents(m_Tails.T);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colour);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(plain, 0, false);
            mesh.SetTriangles(light, 1, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (2.6f * m_K));
            return mesh;
        }

        /// <summary>Two loose loops round the collar and the knot at the back, in metres from the neck joint.</summary>
        static Mesh Band()
        {
            const int Around = 30, Ring = 9, KnotU = 10, KnotV = 6;
            int count = 2 * (Around + 1) * (Ring + 1) + (KnotU + 1) * (KnotV + 1);
            var v = new Vector3[count];
            var uv = new Vector2[count];
            var colour = new Color[count];
            var tri = new int[(2 * Around * Ring + KnotU * KnotV) * 6];
            int at = 0, k = 0;
            for (int loop = 0; loop < 2; loop++)
            {
                int first = at;
                bool low = loop == 0;
                float radius = low ? 0.104f : 0.092f, up = low ? 0.006f : 0.036f, tip = low ? 9f : -5f;
                for (int i = 0; i <= Around; i++)
                {
                    float a = (float)i / Around * RigMath.Tau;
                    var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    float r = radius * (1f + 0.035f * Mathf.Sin(3f * a + loop * 2f)) * (dir.z > 0f ? 1f - 0.05f * dir.z : 1f);
                    Vector3 middle = RigMath.X(tip) * (dir * r) + new Vector3(0f, up + 0.004f * Mathf.Sin(2f * a + 1f + loop), 0.004f);
                    for (int c = 0; c <= Ring; c++, at++)
                    {
                        float b = (float)c / Ring * RigMath.Tau, crease = 1f + 0.13f * Mathf.Cos(3f * b + 2f * a + loop) + 0.05f * Mathf.Sin(5f * b - 3f * a);
                        v[at] = middle + (dir * (Mathf.Cos(b) * 0.0265f) + Vector3.up * (Mathf.Sin(b) * 0.0310f)) * crease;
                        uv[at] = new Vector2((float)c / Ring * 0.19f, a * radius + loop * 0.31f);
                        float outside = 0.5f + 0.5f * Mathf.Cos(b);
                        colour[at] = new Color(Mathf.Clamp01(0.42f + 0.60f * outside + (low ? 0f : 0.06f) - (crease < 0.95f ? 0.10f : 0f)), 0.5f, crease > 1.1f ? 0.3f : 0f, 0f);
                        if (i == Around || c == Ring) continue;
                        k = ScarfTails.Quad(tri, k, at, at + 1, at + Ring + 1, at + Ring + 2);
                    }
                }
            }
            for (int i = 0; i <= KnotU; i++)
                for (int c = 0; c <= KnotV; c++, at++)
                {
                    float a = (float)i / KnotU * RigMath.Tau, b = ((float)c / KnotV - 0.5f) * Mathf.PI, bump = 1f + 0.08f * Mathf.Sin(3f * a + 2f * b);
                    v[at] = new Vector3(Mathf.Sin(a) * Mathf.Cos(b) * 0.040f, Mathf.Sin(b) * 0.034f, Mathf.Cos(a) * Mathf.Cos(b) * 0.026f) * bump + new Vector3(0f, 0.030f, -0.118f);
                    uv[at] = new Vector2(a * 0.04f, b * 0.034f);
                    colour[at] = new Color(0.80f + 0.2f * Mathf.Sin(b), 0.56f, 0.15f, 0f);
                    if (i == KnotU || c == KnotV) continue;
                    k = ScarfTails.Quad(tri, k, at, at + 1, at + KnotV + 1, at + KnotV + 2);
                }
            var mesh = new Mesh { name = "Scarf band" };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colour);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
