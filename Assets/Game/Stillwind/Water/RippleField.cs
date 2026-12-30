using UnityEngine;

namespace Stillwind
{
    /// <summary>Waves on the 28 m of water around the player, worked out on the GPU (SwRipple.compute). Anything may disturb the
    /// water with Add; splashes too far away for the simulation become simple rings.</summary>
    public sealed class RippleField
    {
        const int Res = 256, MaxDrops = 32, MaxRings = 8;
        const float Size = 28f, Cell = Size / Res, StepSeconds = 1f / 60f, WaveSpeed = 1.75f;
        const float RestAfter = 9f, RingSeconds = 4.5f;

        static readonly int Tex_ = Shader.PropertyToID("_SwRippleTex"), Area_ = Shader.PropertyToID("_SwRippleArea"), Rings_ = Shader.PropertyToID("_SwRings"),
            Before_ = Shader.PropertyToID("_Before"), After_ = Shader.PropertyToID("_After"), Slopes_ = Shader.PropertyToID("_Slopes"), Drops_ = Shader.PropertyToID("_Drops"),
            Shift_ = Shader.PropertyToID("_Shift"), Field_ = Shader.PropertyToID("_Field"), Land_ = Shader.PropertyToID("_Land");

        static readonly Vector4[] s_Drops = new Vector4[MaxDrops], s_Rings = new Vector4[MaxRings];
        static int s_Count, s_NextRing;
        static bool s_Live;
        static Vector2 s_Middle;

        readonly ComputeShader m_Shader;
        readonly int m_Move, m_Dress;
        readonly int[] m_Shift = new int[4];
        RenderTexture m_A, m_B, m_Slopes;
        int m_X, m_Z, m_Steps;
        float m_Owed, m_Still = RestAfter, m_Level, m_Slack = 0.08f, m_NextLook, m_Walked, m_Idle, m_Above = 1f;
        bool m_Left;

        /// <summary>How many far rings the water shaders have to draw.</summary>
        public int Rings { get; private set; }

        /// <summary>Disturbs the water: a dent of this radius in metres. Strength 1 is a good splash, 0.2 a fingertip.</summary>
        public static void Add(Vector3 position, float radius, float strength)
        {
            if (radius <= 0f || strength <= 0f) return;
            const float reach = Size * 0.42f;
            if (s_Live && Mathf.Abs(position.x - s_Middle.x) < reach && Mathf.Abs(position.z - s_Middle.y) < reach)
            {
                if (s_Count < MaxDrops) s_Drops[s_Count++] = new Vector4(position.x, position.z, radius, Mathf.Min(strength, 3f));
                return;
            }
            s_Rings[s_NextRing] = new Vector4(position.x, position.z, 0f, Mathf.Clamp(strength * (0.45f + radius), 0.1f, 1.2f));
            s_NextRing = (s_NextRing + 1) % MaxRings;
        }

        public RippleField()
        {
            s_Count = 0;
            System.Array.Clear(s_Rings, 0, MaxRings);
            Shader.SetGlobalTexture(Tex_, Texture2D.blackTexture);
            Shader.SetGlobalVector(Area_, Vector4.zero);
            m_Shader = Application.isPlaying && SystemInfo.supportsComputeShaders ? Bank.Compute("SwRipple") : null;
            s_Live = m_Shader != null;
            if (!s_Live) return; // every splash becomes a simple ring
            m_Move = m_Shader.FindKernel("Move");
            m_Dress = m_Shader.FindKernel("Dress");
            m_A = Make("Ripples A");
            m_B = Make("Ripples B");
            m_Slopes = Make("Ripple slopes");
        }

        static RenderTexture Make(string name)
        {
            var t = new RenderTexture(Res, Res, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { name = name, enableRandomWrite = true, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            Wipe(t);
            return t;
        }

        static void Wipe(RenderTexture t)
        {
            t.Create();
            var before = RenderTexture.active;
            RenderTexture.active = t;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = before;
        }

        public void Dispose()
        {
            s_Live = false;
            Shader.SetGlobalTexture(Tex_, Texture2D.blackTexture);
            Shader.SetGlobalVector(Area_, Vector4.zero);
            Drop(ref m_A);
            Drop(ref m_B);
            Drop(ref m_Slopes);
        }

        static void Drop(ref RenderTexture t)
        {
            if (t == null) return;
            t.Release();
            WaterSystem.Remove(t);
            t = null;
        }

        /// <summary>One frame. eye: where the camera is, used while there is no player.</summary>
        public void Tick(float dt, Vector3 eye)
        {
            AgeRings(dt);
            if (!s_Live) return;
            Vector3 middle = Player.Exists ? Player.Current.Position : eye;
            s_Middle = new Vector2(middle.x, middle.z);
            Wade(dt);

            float rain = Weather.Rain;
            m_Still = s_Count > 0 || rain > 0.02f ? 0f : m_Still + dt;
            if (m_Still > RestAfter)
            {
                Shader.SetGlobalVector(Area_, Vector4.zero); // calm again: nothing to work out
                m_Owed = 0f;
                return;
            }

            m_Owed += dt;
            int steps = Mathf.Min((int)(m_Owed / StepSeconds), 3);
            if (steps == 0) return;
            m_Owed = Mathf.Min(m_Owed - steps * StepSeconds, StepSeconds);
            FindLevel(middle, dt);
            if (!m_A.IsCreated() || !m_B.IsCreated() || !m_Slopes.IsCreated()) { Wipe(m_A); Wipe(m_B); Wipe(m_Slopes); } // the graphics chip was reset

            int x = Mathf.FloorToInt(middle.x / Cell) - Res / 2, z = Mathf.FloorToInt(middle.z / Cell) - Res / 2;
            WorldGlobals.BindTo(m_Shader, m_Move);
            m_Shader.SetVector(Field_, new Vector4(x * Cell, z * Cell, Cell, rain));
            m_Shader.SetVector(Land_, new Vector4(m_Level, m_Slack, Square(WaveSpeed * StepSeconds / Cell), 0f));
            m_Shader.SetVectorArray(Drops_, s_Drops);
            for (int i = 0; i < steps; i++)
            {
                m_Shift[0] = i == 0 ? x - m_X : 0;
                m_Shift[1] = i == 0 ? z - m_Z : 0;
                m_Shift[2] = i == 0 ? s_Count : 0;
                m_Shift[3] = m_Steps = (m_Steps + 1) & 0xFFFFF;
                m_Shader.SetInts(Shift_, m_Shift);
                m_Shader.SetTexture(m_Move, Before_, m_A);
                m_Shader.SetTexture(m_Move, After_, m_B);
                m_Shader.Dispatch(m_Move, Res / 8, Res / 8, 1);
                (m_A, m_B) = (m_B, m_A);
            }
            m_X = x;
            m_Z = z;
            s_Count = 0;
            m_Shader.SetTexture(m_Dress, Before_, m_A);
            m_Shader.SetTexture(m_Dress, Slopes_, m_Slopes);
            m_Shader.Dispatch(m_Dress, Res / 8, Res / 8, 1);
            Shader.SetGlobalTexture(Tex_, m_Slopes);
            Shader.SetGlobalVector(Area_, new Vector4(x * Cell + Size * 0.5f, z * Cell + Size * 0.5f, Size, 1f));
        }

        static float Square(float v) => v * v;

        void AgeRings(float dt)
        {
            int alive = 0;
            for (int i = 0; i < MaxRings; i++)
            {
                if (s_Rings[i].w <= 0f) continue;
                s_Rings[i].z += dt;
                if (s_Rings[i].z > RingSeconds) s_Rings[i] = Vector4.zero; else alive = i + 1;
            }
            Rings = alive;
            if (alive > 0) Shader.SetGlobalVectorArray(Rings_, s_Rings);
        }

        // The land mask needs the level of the water nearby. On a dock or a bank, feel around for it now and then.
        void FindLevel(Vector3 p, float dt)
        {
            if ((m_NextLook -= dt) > 0f) return;
            m_NextLook = 0.4f;
            for (int i = 0; i < 9; i++)
            {
                float a = i * 0.785398f, r = i == 0 ? 0f : 5f;
                Vector3 q = new Vector3(p.x + Mathf.Cos(a) * r, p.y, p.z + Mathf.Sin(a) * r);
                if (!WaterSurface.TryGet(q, out float level, out WaterKind kind)) continue;
                m_Level = level;
                m_Slack = kind == WaterKind.River ? 1.3f : 0.08f; // a river is not level: let the ground rise along with it
                return;
            }
        }

        // Rings from a wading or swimming player.
        void Wade(float dt)
        {
            if (!Player.Exists) return;
            IPlayer me = Player.Current;
            Vector3 feet = me.Position, speed = me.Velocity;
            if (!WaterSurface.TryGet(feet, out float level, out _)) { m_Above = 1f; return; }
            float above = feet.y - level;
            bool fell = m_Above > 0.05f && above <= 0.05f && speed.y < -1.5f;
            m_Above = above;
            if (above > 0.02f || above < -2.8f || me.State == MoveState.Attached) return;
            Vector3 top = new Vector3(feet.x, level, feet.z);
            if (fell) Add(top, 0.55f, Mathf.Clamp(-speed.y * 0.22f, 0.5f, 2.2f));

            bool swims = me.State == MoveState.Swim || above < -1.25f;
            float pace = Mathf.Sqrt(speed.x * speed.x + speed.z * speed.z);
            if (pace > 0.2f)
            {
                // the body pushes water ahead and leaves a wake
                Vector3 way = new Vector3(speed.x / pace, 0f, speed.z / pace), side = new Vector3(way.z, 0f, -way.x);
                Add(top + way * 0.12f, swims ? 0.42f : 0.28f, Mathf.Min(pace, 6f) * dt * (swims ? 1.8f : 2.4f));
                m_Walked += pace * dt;
                m_Idle = 0.6f;
                if (m_Walked < (swims ? 0.85f : 0.62f)) return;
                m_Walked = 0f;
                m_Left = !m_Left;
                float hand = m_Left ? -1f : 1f;
                if (swims) Add(top + way * 0.42f + side * (hand * 0.36f), 0.24f, 0.58f);
                else Add(top + way * 0.16f + side * (hand * 0.13f), 0.26f, 0.48f + 0.15f * Mathf.Min(pace, 5f));
            }
            else if ((m_Idle -= dt) <= 0f)
            {
                m_Idle = swims ? 0.95f : 2.3f;
                Add(top, swims ? 0.46f : 0.26f, swims ? 0.30f : 0.14f);
            }
        }
    }
}
