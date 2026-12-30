using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Remembers feet on the 26 m of ground around the player: bent grass for seconds, prints in sand and snow for a minute.</summary>
    [DefaultExecutionOrder(60)]
    public sealed class TrampleMap : MonoBehaviour
    {
        const int Res = 512, MaxStamps = 48;
        const float Size = 26f, Cell = Size / Res;
        static readonly int Tex_ = Shader.PropertyToID("_SwTrampleTex"), Area_ = Shader.PropertyToID("_SwTrampleArea"), Before_ = Shader.PropertyToID("_Before"),
            Wash_ = Shader.PropertyToID("_Wash"), After_ = Shader.PropertyToID("_After"), Stamps_ = Shader.PropertyToID("_Stamps"), Count_ = Shader.PropertyToID("_StampCount"), Cells_ = Shader.PropertyToID("_Cells"), Keep_ = Shader.PropertyToID("_Keep");
        static readonly int[] s_Sea = { Shader.PropertyToID("_SwShore"), Shader.PropertyToID("_SwShoreTime"), Shader.PropertyToID("_SwBay") };
        static readonly Vector4[] s_Stamps = new Vector4[MaxStamps * 2];
        static int s_Count;

        ComputeShader m_Shader;
        GraphicsBuffer m_Buffer;
        RenderTexture m_A, m_B;
        readonly int[] m_Cells = new int[4];
        bool m_Started;
        float m_Old; // seconds the prints have aged since they were last faded: a single frame is too little for 16 bit numbers

        /// <summary>Press plants away from a point. A foot has a strength up to 1; at 2 nothing sticks out any more, for things that lie there. imprint above 0 also leaves a print where the ground is soft.</summary>
        public static void Stamp(Vector3 position, float radius, float strength, float imprint, Vector3 walking = default)
        {
            if (s_Count >= MaxStamps) return;
            s_Stamps[s_Count * 2] = new Vector4(position.x, position.z, radius, Mathf.Clamp(strength, 0f, 2f));
            s_Stamps[s_Count * 2 + 1] = new Vector4(walking.x, walking.z, imprint, 0f);
            s_Count++;
        }

        void OnEnable()
        {
            s_Count = 0;
            m_Shader = SystemInfo.supportsComputeShaders ? Bank.Compute("SwTrample") : null;
            if (m_Shader == null) { Shader.SetGlobalTexture(Tex_, Texture2D.blackTexture); enabled = false; return; }
            m_Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxStamps * 2, 16);
            m_A = Make(); m_B = Make();
            m_Started = false;
            Progress.Reset += Forget;
        }

        void Forget() => m_Started = false; // a new journey begins on untouched ground

        static RenderTexture Make()
        {
            var t = new RenderTexture(Res, Res, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { enableRandomWrite = true, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Trample" };
            t.Create();
            var old = RenderTexture.active; RenderTexture.active = t; GL.Clear(false, true, Color.clear); RenderTexture.active = old;
            return t;
        }

        void OnDisable()
        {
            Progress.Reset -= Forget;
            m_Buffer?.Dispose(); m_Buffer = null;
            if (m_A != null) { m_A.Release(); Destroy(m_A); }
            if (m_B != null) { m_B.Release(); Destroy(m_B); }
            Shader.SetGlobalTexture(Tex_, Texture2D.blackTexture);
        }

        void LateUpdate()
        {
            if (!Island.Ready) return;
            var film = Game.Mode == GameMode.Film && Cam.Rig != null ? Cam.Rig.Camera : null;
            Vector3 at = film != null ? film.transform.position : Player.Exists ? Player.Current.Position : Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            int cx = Mathf.FloorToInt(at.x / Cell), cz = Mathf.FloorToInt(at.z / Cell);
            if (!m_A.IsCreated() || !m_B.IsCreated()) { m_A.Create(); m_B.Create(); m_Started = false; } // the graphics chip was reset and forgot everything
            m_Cells[2] = m_Started ? m_Cells[0] : cx + 100000;
            m_Cells[3] = m_Started ? m_Cells[1] : cz + 100000;
            m_Cells[0] = cx; m_Cells[1] = cz;
            if (!m_Started) WorldGlobals.BindTo(m_Shader, 0);
            m_Started = true;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            m_Buffer.SetData(s_Stamps, 0, 0, Mathf.Max(1, s_Count) * 2);
            m_Shader.SetInts(Cells_, m_Cells);
            m_Shader.SetInt(Count_, s_Count);
            m_Old += dt;
            float prints = 1f, wash = 0f;
            if (m_Old > 0.3f)
            {
                prints = Mathf.Exp(-m_Old * (0.022f + 0.075f * Mathf.Clamp01(Weather.Snowfall) + 0.05f * Mathf.Clamp01(Weather.Rain))); // falling snow fills them, rain washes them out
                m_Old = 0f;
                if (Settings.Quality > 0 && Island.Height(at.x, at.z) < 7f) // near the sea its waves smooth the sand
                {
                    wash = 1f;
                    WorldGlobals.BindTo(m_Shader, 0);
                    foreach (int id in s_Sea) m_Shader.SetVector(id, Shader.GetGlobalVector(id));
                }
            }
            m_Shader.SetFloat(Wash_, wash);
            m_Shader.SetVector(Keep_, new Vector4(Cell, Mathf.Exp(-dt * 0.75f), Mathf.Exp(-dt * 0.28f), prints));
            m_Shader.SetBuffer(0, Stamps_, m_Buffer);
            m_Shader.SetTexture(0, Before_, m_A);
            m_Shader.SetTexture(0, After_, m_B);
            m_Shader.Dispatch(0, Res / 8, Res / 8, 1);
            (m_A, m_B) = (m_B, m_A);
            s_Count = 0;
            Shader.SetGlobalTexture(Tex_, m_A);
            Shader.SetGlobalVector(Area_, new Vector4((cx + 0.5f) * Cell, (cz + 0.5f) * Cell, Size, 1f / Size));
        }
    }
}
