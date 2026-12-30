using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Grows grass, wheat, lavender, reeds and wild flowers around every camera. This class only picks which
    /// 8 m squares are in view; SwGrass.compute decides about single blades.</summary>
    [ExecuteAlways]
    public sealed class GrassSystem : MonoBehaviour
    {
        const int Side = 96, CapNear = 36, CapMid = 110, CapFar = 700, CapFlowers = 200;
        const float Tile = 8f;
        [Tooltip("Metres until which every blade exists, half of them, a quarter of them.")] public Vector3 ranges = new Vector3(18f, 48f, 135f);
        public float flowerRange = 48f;

        static readonly int Tiles_ = Shader.PropertyToID("_Tiles"), Start_ = Shader.PropertyToID("_TileStart"), View_ = Shader.PropertyToID("_ViewProj"), Eye_ = Shader.PropertyToID("_Eye"),
            Range_ = Shader.PropertyToID("_Range"), Sides_ = Shader.PropertyToID("_Sides"), Blades_ = Shader.PropertyToID("_Blades"), Base_ = Shader.PropertyToID("_BaseMap");
        static readonly int[] Out_ = { Shader.PropertyToID("_Out0"), Shader.PropertyToID("_Out1"), Shader.PropertyToID("_Out2"), Shader.PropertyToID("_OutF") };
        static readonly Plane[] s_Planes = new Plane[6];

        ComputeShader m_Shader;
        Material m_Grass, m_Flower;
        readonly Mesh[] m_Mesh = new Mesh[4];
        readonly GraphicsBuffer[] m_Out = new GraphicsBuffer[4];
        readonly MaterialPropertyBlock[] m_Props = new MaterialPropertyBlock[4];
        readonly int[] m_Kernel = new int[4];
        GraphicsBuffer m_Tiles, m_Args;
        readonly Vector4[] m_List = new Vector4[CapNear + CapMid + CapFar + CapFlowers];
        readonly int[] m_Count = new int[4];
        static readonly int[] s_Start = { 0, CapNear, CapNear + CapMid, CapNear + CapMid + CapFar };
        static readonly int[] s_Cap = { CapNear, CapMid, CapFar, CapFlowers };
        static readonly int[] s_Groups = { 64, 16, 4, 9 }; // candidates per square / 64

        public static bool Hidden;
        /// <summary>Beyond this part of the way to the last blade only every fourth of the far ones is left, twice as wide. Farther out they are smaller than a dot.</summary>
        internal static float Few = 0.56f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Hidden = false; Few = 0.56f; }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Draw;
            foreach (var b in m_Out) b?.Dispose();
            System.Array.Clear(m_Out, 0, 4);
            m_Tiles?.Dispose(); m_Args?.Dispose(); m_Tiles = m_Args = null;
            Kill(m_Grass); Kill(m_Flower);
            for (int i = 0; i < 4; i++) Kill(m_Mesh[i]);
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        bool Prepare()
        {
            if (m_Args != null) return true;
            if (!SystemInfo.supportsComputeShaders) return false;
            m_Shader = Bank.Compute("SwGrass");
            var grass = Bank.Shader("Stillwind/Grass"); var flower = Bank.Shader("Stillwind/Flower");
            if (m_Shader == null || grass == null || flower == null) return false;
            m_Grass = new Material(grass) { hideFlags = HideFlags.HideAndDontSave };
            m_Flower = new Material(flower) { hideFlags = HideFlags.HideAndDontSave };
            m_Flower.SetTexture(Base_, Bank.Texture("flowers_atlas"));
            m_Mesh[0] = Blade(0f, 0.16f, 0.32f, 0.48f, 0.62f, 0.76f, 0.89f);
            m_Mesh[1] = Blade(0f, 0.36f, 0.74f);
            m_Mesh[2] = Blade(0f);
            m_Mesh[3] = Flower();
            // Each list can hold every candidate that could end up in it, so the GPU never writes past the end.
            int[] size = { CapNear * 4096, (CapNear + CapMid) * 1024, (CapNear + CapMid + CapFar) * 256, CapFlowers * 576 };
            string[] kernels = { "GrassNear", "GrassMid", "GrassFar", "Flowers" };
            var args = new GraphicsBuffer.IndirectDrawIndexedArgs[4];
            for (int i = 0; i < 4; i++)
            {
                m_Out[i] = new GraphicsBuffer(GraphicsBuffer.Target.Append, size[i], 48);
                m_Kernel[i] = m_Shader.FindKernel(kernels[i]);
                m_Props[i] = new MaterialPropertyBlock();
                m_Props[i].SetBuffer(Blades_, m_Out[i]);
                args[i] = new GraphicsBuffer.IndirectDrawIndexedArgs { indexCountPerInstance = m_Mesh[i].GetIndexCount(0) };
            }
            m_Args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 4, GraphicsBuffer.IndirectDrawIndexedArgs.size);
            m_Args.SetData(args);
            m_Tiles = new GraphicsBuffer(GraphicsBuffer.Target.Structured, m_List.Length, 16);
            return true;
        }

        static Mesh Blade(params float[] rows)
        {
            int n = rows.Length;
            var v = new Vector3[n * 2 + 1];
            for (int i = 0; i < n; i++) { v[i * 2] = new Vector3(-1f, rows[i], 0f); v[i * 2 + 1] = new Vector3(1f, rows[i], 0f); }
            v[n * 2] = new Vector3(0f, 1f, 0f);
            var t = new int[(n - 1) * 6 + 3];
            int k = 0;
            for (int i = 0; i < n - 1; i++) { int a = i * 2; t[k++] = a; t[k++] = a + 2; t[k++] = a + 1; t[k++] = a + 1; t[k++] = a + 2; t[k++] = a + 3; }
            t[k++] = n * 2 - 2; t[k++] = n * 2; t[k] = n * 2 - 1;
            return Make("Blade", v, t);
        }

        static Mesh Flower()
        {
            var v = new[]
            {
                new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(-1f, 0.5f, 0f), new Vector3(1f, 0.5f, 0f), new Vector3(0f, 1f, 0f),
                new Vector3(-1f, -1f, 1f), new Vector3(1f, -1f, 1f), new Vector3(-1f, 1f, 1f), new Vector3(1f, 1f, 1f),
            };
            return Make("Flower", v, new[] { 0, 2, 1, 1, 2, 3, 2, 4, 3, 5, 7, 6, 6, 7, 8 });
        }

        static Mesh Make(string name, Vector3[] v, int[] t)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(v);
            m.SetTriangles(t, 0, false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            m.UploadMeshData(true);
            return m;
        }

        void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (Hidden || !Island.Ready || cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if ((cam.cullingMask & (1 << gameObject.layer)) == 0) return;
            if (!Prepare()) return;
            var data = Island.Data;
            if (data.tiles == null || data.tiles.Length != Side * Side) return;

            float scale = Settings.Quality == 0 ? 0.72f : Settings.Quality == 1 ? 1f : 1.2f;
            float zoom = Mathf.Clamp(Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 0.5f, 0.3f, 1.25f);
            Vector4 range = new Vector4(ranges.x, ranges.y, ranges.z, flowerRange) * scale;
            Pick(cam, data, range / zoom);
            if (m_Count[0] + m_Count[1] + m_Count[2] == 0) return;

            m_Tiles.SetData(m_List);
            Vector3 eye = cam.transform.position;
            m_Shader.SetMatrix(View_, cam.projectionMatrix * cam.worldToCameraMatrix);
            m_Shader.SetVector(Eye_, new Vector4(eye.x, eye.y, eye.z, zoom));
            m_Shader.SetVector(Range_, range);
            var lens = cam.projectionMatrix; // how much clip space one metre across the picture's edge is worth
            m_Shader.SetVector(Sides_, new Vector4(Mathf.Sqrt(1f + lens.m00 * lens.m00), Mathf.Sqrt(1f + lens.m11 * lens.m11), Few, 0f));
            for (int i = 0; i < 4; i++) m_Out[i].SetCounterValue(0);
            for (int i = 0; i < 4; i++)
            {
                if (m_Count[i] == 0) continue;
                int k = m_Kernel[i];
                WorldGlobals.BindTo(m_Shader, k);
                m_Shader.SetBuffer(k, Tiles_, m_Tiles);
                m_Shader.SetInt(Start_, s_Start[i]);
                if (i == 3) m_Shader.SetBuffer(k, Out_[3], m_Out[3]);
                else for (int j = 0; j < 3; j++) m_Shader.SetBuffer(k, Out_[j], m_Out[j]);
                m_Shader.Dispatch(k, s_Groups[i] * m_Count[i], 1, 1);
            }
            for (int i = 0; i < 4; i++)
            {
                GraphicsBuffer.CopyCount(m_Out[i], m_Args, i * GraphicsBuffer.IndirectDrawIndexedArgs.size + 4);
                var p = new RenderParams(i == 3 ? m_Flower : m_Grass)
                {
                    camera = cam, layer = gameObject.layer, matProps = m_Props[i], worldBounds = new Bounds(eye, Vector3.one * 1200f),
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
                };
                Graphics.RenderMeshIndirect(p, m_Mesh[i], m_Args, 1, i);
            }
        }

        // Which squares of ground does this camera see, and how close are they?
        void Pick(Camera cam, IslandData data, Vector4 range)
        {
            System.Array.Clear(m_Count, 0, 4);
            GeometryUtility.CalculateFrustumPlanes(cam, s_Planes);
            Vector3 eye = cam.transform.position;
            float half = data.size * 0.5f;
            int reach = Mathf.CeilToInt(range.z / Tile) + 1;
            int cx = Mathf.FloorToInt((eye.x + half) / Tile), cz = Mathf.FloorToInt((eye.z + half) / Tile);
            // ring by ring from the camera outward: when a list is full, only the farthest squares are missing
            for (int ring = 0; ring <= reach; ring++)
            for (int z = Mathf.Max(0, cz - ring); z <= Mathf.Min(Side - 1, cz + ring); z++)
            for (int x = cx - ring; x <= cx + ring; x += z == cz - ring || z == cz + ring || ring == 0 ? 1 : ring * 2)
            {
                if (x < 0 || x >= Side) continue;
                int k = z * Side + x;
                if (data.tiles[k] == 0) continue;
                float x0 = x * Tile - half, z0 = z * Tile - half;
                Vector2 h = data.tileHeights[k];
                var centre = new Vector3(x0 + Tile * 0.5f, (h.x + h.y) * 0.5f + 0.8f, z0 + Tile * 0.5f);
                var ext = new Vector3(Tile * 0.5f + 0.6f, (h.y - h.x) * 0.5f + 1.2f, Tile * 0.5f + 0.6f);
                float dx = Mathf.Max(Mathf.Abs(eye.x - centre.x) - ext.x, 0f), dy = Mathf.Max(Mathf.Abs(eye.y - centre.y) - ext.y, 0f), dz = Mathf.Max(Mathf.Abs(eye.z - centre.z) - ext.z, 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d > range.z) continue;
                bool seen = true;
                for (int i = 0; i < 5 && seen; i++)
                {
                    Vector3 n = s_Planes[i].normal;
                    seen = Vector3.Dot(n, centre) + s_Planes[i].distance + Mathf.Abs(n.x) * ext.x + Mathf.Abs(n.y) * ext.y + Mathf.Abs(n.z) * ext.z >= 0f;
                }
                if (!seen) continue;
                var tile = new Vector4(x0, z0, h.x, h.y);
                if ((data.tiles[k] & 1) != 0)
                {
                    int l = d < range.x ? 0 : d < range.y ? 1 : 2;
                    while (l < 2 && m_Count[l] >= s_Cap[l]) l++;
                    if (m_Count[l] < s_Cap[l]) m_List[s_Start[l] + m_Count[l]++] = tile;
                }
                if ((data.tiles[k] & 2) != 0 && d < range.w && m_Count[3] < CapFlowers) m_List[s_Start[3] + m_Count[3]++] = tile;
            }
        }
    }
}
