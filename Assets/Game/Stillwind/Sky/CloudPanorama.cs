using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Paints the clouds as a picture of the whole sky, a small part of it every frame. Three pictures take turns: one fades out,
    /// one fades in, the third is being painted. The sky shader slides them along with the wind, so nobody sees them change.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class CloudPanorama : MonoBehaviour
    {
        const int MapSize = 512, SoftSize = 256, ShapeSize = 128, NightSize = 512, StrideX = 16;
        const float MapMetres = 10400f, GrainSeconds = 18f, BoilSeconds = 400f; // after 400 s the billows have risen by exactly one tile
        const float Stride = 25f, Leap = 150f; // metres the camera should travel per picture at most, and what counts as a cut to another place

        static readonly int A_ = Shader.PropertyToID("_SwCloudA"), B_ = Shader.PropertyToID("_SwCloudB"), EyeA_ = Shader.PropertyToID("_SwCloudEyeA"), EyeB_ = Shader.PropertyToID("_SwCloudEyeB"),
            GrainA_ = Shader.PropertyToID("_SwCloudGrainA"), GrainB_ = Shader.PropertyToID("_SwCloudGrainB"), NightTex_ = Shader.PropertyToID("_SwNightTex"), Noise_ = Shader.PropertyToID("_SwNoise"),
            Eye_ = Shader.PropertyToID("_Eye"), Light_ = Shader.PropertyToID("_Light"), Cover_ = Shader.PropertyToID("_Cover"), Blocks_ = Shader.PropertyToID("_Blocks"), Dome_ = Shader.PropertyToID("_DomeSize"),
            Area_ = Shader.PropertyToID("_MapArea"), Home_ = Shader.PropertyToID("_Home"), Glow_ = Shader.PropertyToID("_Glow"), Map_ = Shader.PropertyToID("_Map"), Shape_ = Shader.PropertyToID("_Shape"), Soft_ = Shader.PropertyToID("_Soft"),
            MapOut_ = Shader.PropertyToID("_MapOut"), ShapeOut_ = Shader.PropertyToID("_ShapeOut"), SoftOut_ = Shader.PropertyToID("_SoftOut"), DomeOut_ = Shader.PropertyToID("_DomeOut"), NightOut_ = Shader.PropertyToID("_NightOut");
        static readonly int[] Star_ = { Shader.PropertyToID("_Star0"), Shader.PropertyToID("_Star1"), Shader.PropertyToID("_Star2") };

        ComputeShader m_Shader;
        int m_Bake, m_Soften, m_Roofs, m_Slopes, m_Paint, m_NightSky, m_Look;
        RenderTexture m_Old, m_New, m_Next, m_Roof, m_Map, m_Shape, m_Soft, m_Night;
        Vector4 m_OldEye, m_NewEye, m_NextEye, m_GrainA, m_GrainB, m_Light;
        int m_Step, m_StrideY, m_Quarter;
        float m_Boil, m_Grain, m_Cover, m_Speed;
        Vector4 m_LastAt;
        bool m_Stale = true, m_Alone, m_NightReady;
        Texture m_Known; // the noise the clouds are made from right now

        void OnEnable() => m_Stale = true;

        void OnDisable() => Release();

        void Release()
        {
            foreach (RenderTexture t in new[] { m_Old, m_New, m_Next, m_Roof, m_Map, m_Shape, m_Soft, m_Night })
                if (t != null) { t.Release(); SkySystem.Kill(t); }
            m_Old = m_New = m_Next = m_Roof = m_Map = m_Shape = m_Soft = m_Night = null;
        }

        /// <summary>Paint the whole sky at once in the next frame, for example after a jump in time. Costs one slow frame.</summary>
        public void Refresh() => m_Stale = true;

        /// <summary>Called by the sky once per frame. scroll is how far the wind has carried the clouds, lamp the direction to sun or moon.</summary>
        public void Paint(Vector3 eye, Vector2 scroll, Vector3 lamp, in Matrix4x4 stars, float night, bool hurry, float dt)
        {
            // everything happens in a layer that drifts with the wind, so the clouds themselves stand still
            var at = new Vector4(eye.x - scroll.x, Mathf.Clamp(eye.y, 0f, 190f), eye.z - scroll.y, 1f);
            Grain(at, dt);
            if (!Prepare())
            {
                Shader.SetGlobalVector(EyeA_, at);
                Shader.SetGlobalVector(EyeB_, new Vector4(at.x, at.y, at.z, 0f)); // the sky shader falls back to flat clouds
                Shader.SetGlobalTexture(A_, Texture2D.blackTexture);
                Shader.SetGlobalTexture(B_, Texture2D.blackTexture);
                Shader.SetGlobalTexture(NightTex_, Texture2D.blackTexture);
                return;
            }
            m_Boil = Mathf.Repeat(m_Boil + dt * (hurry ? 9f : 1f), BoilSeconds);
            int steps = StrideX * m_StrideY + 2;
            if (Flat(at, m_NewEye) > Leap) m_Stale = true;
            if (!Application.isPlaying && (Mathf.Abs(m_Cover - Weather.Clouds) > 0.004f || Vector3.Dot(m_Light, lamp) < 0.9998f)) m_Stale = true;
            // whoever flies fast sees the clouds from a new side sooner, so paint faster
            if (dt > 0f) m_Speed = Mathf.Lerp(m_Speed, Mathf.Min(Flat(at, m_LastAt) / dt, 60f), 1f - Mathf.Exp(-2f * dt));
            m_LastAt = at;
            int dabs = Mathf.Clamp(Mathf.RoundToInt(steps * m_Speed / (60f * Stride)), hurry ? 3 : 1, 4);
            if (m_Stale)
            {
                m_Stale = false;
                Rest(at);
                Begin(at, lamp);
                Shape(at, scroll, true);
                Dab(new Vector4(1f, 1f, 0f, 0f), m_Next.width / 8, m_Next.width / 8);
                Turn();
                m_Alone = true; // the older picture shows another moment, so do not fade from it
                m_Step = 0;
            }
            else
                for (int i = dabs; i > 0; i--)
                {
                    if (m_Step == 0) { Begin(at, lamp); Shape(at, scroll, false); }
                    else if (m_Step == 1) Steepen();
                    else
                    {
                        int k = Scatter(m_Step - 2);
                        Dab(new Vector4(StrideX, m_StrideY, k % StrideX, k / StrideX), m_Next.width / 8 / StrideX, m_Next.width / 8 / m_StrideY);
                    }
                    if (++m_Step >= steps) { m_Step = 0; m_Alone = false; Turn(); }
                }

            Stars(stars, night);
            Shader.SetGlobalTexture(A_, m_Old);
            Shader.SetGlobalTexture(B_, m_New);
            m_OldEye.w = m_Alone ? 1f : m_Step / (float)steps;
            m_NewEye.w = 1f;
            Shader.SetGlobalVector(EyeA_, m_OldEye);
            Shader.SetGlobalVector(EyeB_, m_NewEye);
        }

        // The fine roughness on the edges is sampled from two resting points that take turns. Each moves only while it has no weight.
        void Grain(Vector4 at, float dt)
        {
            float a = Mathf.Cos(m_Grain), b = Mathf.Sin(m_Grain);
            m_Grain = Mathf.Repeat(m_Grain + dt * Mathf.PI / GrainSeconds, Mathf.PI * 2f);
            float a2 = Mathf.Cos(m_Grain), b2 = Mathf.Sin(m_Grain);
            if (a * a2 <= 0f || m_GrainA == Vector4.zero) m_GrainA = at;
            if (b * b2 <= 0f || m_GrainB == Vector4.zero) m_GrainB = at;
            m_GrainA.w = Mathf.Abs(a2); m_GrainB.w = Mathf.Abs(b2);
            Shader.SetGlobalVector(GrainA_, m_GrainA);
            Shader.SetGlobalVector(GrainB_, m_GrainB);
        }

        // After a cut to another place they would lie far behind, and the edges would look combed until their turn comes.
        void Rest(Vector4 at)
        {
            m_GrainA = new Vector4(at.x, at.y, at.z, m_GrainA.w);
            m_GrainB = new Vector4(at.x, at.y, at.z, m_GrainB.w);
            Shader.SetGlobalVector(GrainA_, m_GrainA);
            Shader.SetGlobalVector(GrainB_, m_GrainB);
        }

        static float Flat(Vector4 a, Vector4 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // Visits every block once, in an order that never leaves a visible front.
        int Scatter(int i)
        {
            int n = StrideX * m_StrideY;
            return i * 53 % n; // 53 shares no factor with 128 or 256
        }

        // ------------------------------------------------------------------ one picture
        void Begin(Vector4 at, Vector3 lamp)
        {
            m_NextEye = new Vector4(at.x, at.y, at.z, m_Boil);
            m_Light = lamp;
            m_Cover = Weather.Clouds;
        }

        // How high the clouds reach above every spot of the map, and how steeply.
        void Shape(Vector4 at, Vector2 scroll, bool all)
        {
            Texture noise = Noise();
            if (noise != m_Known)
            {
                m_Known = noise;
                m_Shader.SetTexture(m_Soften, Noise_, noise);
                m_Shader.SetTexture(m_Soften, SoftOut_, m_Soft);
                m_Shader.Dispatch(m_Soften, SoftSize / 8, SoftSize / 8, 1);
            }
            const float texel = MapMetres / MapSize;
            m_Shader.SetVector(Area_, new Vector4(Mathf.Round(at.x / texel) * texel, Mathf.Round(at.z / texel) * texel, MapMetres, 1f / MapMetres));
            m_Shader.SetVector(Home_, new Vector4(-scroll.x, -scroll.y, 0f, 0f));
            m_Shader.SetVector(Cover_, new Vector4(m_Cover, 0f, 0f, 0f));
            m_Shader.SetTexture(m_Roofs, Soft_, m_Soft);
            m_Shader.SetTexture(m_Roofs, MapOut_, m_Roof);
            m_Shader.Dispatch(m_Roofs, MapSize / 8, MapSize / 8, 1);
            if (all) Steepen();
        }

        void Steepen()
        {
            m_Shader.SetTexture(m_Slopes, Map_, m_Roof);
            m_Shader.SetTexture(m_Slopes, MapOut_, m_Map);
            m_Shader.Dispatch(m_Slopes, MapSize / 8, MapSize / 8, 1);
        }

        void Dab(Vector4 blocks, int x, int y)
        {
            m_Shader.SetVector(Eye_, m_NextEye);
            m_Shader.SetVector(Light_, m_Light);
            m_Shader.SetVector(Blocks_, blocks);
            m_Shader.SetVector(Dome_, new Vector4(m_Next.width, 1f / m_Next.width, 0f, 0f));
            m_Shader.SetTexture(m_Paint, Map_, m_Map);
            m_Shader.SetTexture(m_Paint, Shape_, m_Shape);
            m_Shader.SetTexture(m_Paint, DomeOut_, m_Next);
            m_Shader.Dispatch(m_Paint, x, y, 1);
        }

        void Turn()
        {
            RenderTexture free = m_Old;
            m_Old = m_New; m_OldEye = m_NewEye;
            m_New = m_Next; m_NewEye = m_NextEye;
            m_Next = free;
        }

        // Milky way and aurora move slowly, so a quarter of the rows per frame is plenty.
        void Stars(in Matrix4x4 turn, float night)
        {
            Shader.SetGlobalTexture(NightTex_, m_Night);
            if (night <= 0.002f) { m_NightReady = false; return; } // the sky shader does not look at it by day
            m_Shader.SetVector(Star_[0], turn.GetRow(0));
            m_Shader.SetVector(Star_[1], turn.GetRow(1));
            m_Shader.SetVector(Star_[2], turn.GetRow(2));
            m_Shader.SetVector(Dome_, new Vector4(NightSize, 1f / NightSize, 0f, 0f));
            m_Shader.SetTexture(m_NightSky, Noise_, Noise());
            m_Shader.SetTexture(m_NightSky, NightOut_, m_Night);
            for (int i = m_NightReady ? 1 : 4; i > 0; i--)
            {
                m_Quarter = (m_Quarter + 1) & 3;
                m_Shader.SetVector(Glow_, new Vector4(0.55f, Weather.Aurora, Application.isPlaying ? Time.time : (float)(Time.realtimeSinceStartupAsDouble % 3600.0), m_Quarter));
                m_Shader.Dispatch(m_NightSky, NightSize / 8, NightSize / 32, 1);
            }
            m_NightReady = true;
        }

        // ------------------------------------------------------------------ paper and paint
        static Texture Noise()
        {
            Texture t = Island.Data != null ? Island.Data.noise : null;
            if (t == null) t = Bank.Texture("noise_fbm_rgba");
            return t != null ? t : Texture2D.grayTexture;
        }

        bool Prepare()
        {
            int size = Settings.Quality == 0 ? 1024 : Settings.Quality == 1 ? 1536 : 2048;
            if (m_New != null && m_New.width == size && m_New.IsCreated() && m_Shape.IsCreated()) return true;
            if (m_Shader == null)
            {
                if (m_Look-- > 0) return false;
                m_Look = 60; // look again in a second
                if (!SystemInfo.supportsComputeShaders) return false;
                m_Shader = Bank.Compute("SwClouds");
                if (m_Shader == null) return false;
                m_Bake = m_Shader.FindKernel("BakeShape"); m_Soften = m_Shader.FindKernel("Soften"); m_Roofs = m_Shader.FindKernel("Roofs");
                m_Slopes = m_Shader.FindKernel("Slopes"); m_Paint = m_Shader.FindKernel("Paint"); m_NightSky = m_Shader.FindKernel("Night");
            }
            Release();
            m_StrideY = size == 2048 ? 16 : 8;
            const GraphicsFormat fine = GraphicsFormat.R16G16B16A16_SFloat;
            GraphicsFormat slim = SystemInfo.IsFormatSupported(GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormatUsage.LoadStore) ? GraphicsFormat.R8G8B8A8_UNorm : fine;
            m_Old = Paper("Clouds 1", size, slim); m_New = Paper("Clouds 2", size, slim); m_Next = Paper("Clouds 3", size, slim);
            m_Roof = Paper("Cloud roofs", MapSize, fine); m_Map = Paper("Cloud map", MapSize, fine); m_Night = Paper("Night glow", NightSize, fine);
            m_Soft = Paper("Cloud noise", SoftSize, fine, 0, TextureWrapMode.Repeat);
            m_Shape = Paper("Cloud billows", ShapeSize, slim, ShapeSize, TextureWrapMode.Repeat);
            m_Shader.SetTexture(m_Bake, ShapeOut_, m_Shape);
            m_Shader.Dispatch(m_Bake, ShapeSize / 4, ShapeSize / 4, ShapeSize / 4);
            m_Stale = true; m_NightReady = false; m_Known = null;
            Stars(Matrix4x4.identity, 1f); // once now, so the first dusk does not have to wait for the shader
            m_NightReady = false;
            return true;
        }

        static RenderTexture Paper(string name, int size, GraphicsFormat format, int depth = 0, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var d = new RenderTextureDescriptor(size, size, format, 0) { enableRandomWrite = true, useMipMap = false, autoGenerateMips = false, msaaSamples = 1 };
            if (depth > 0) { d.dimension = TextureDimension.Tex3D; d.volumeDepth = depth; }
            var t = new RenderTexture(d) { name = name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = wrap };
            t.Create();
            return t;
        }
    }
}
