using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>What a camera sees below the surface: fading colours, drifting shafts of light and a wobbling waterline.
    /// A picture over the picture (SwUnderwater.shader), drawn only while a camera touches water.</summary>
    public sealed class UnderwaterView
    {
        /// <summary>0 while the camera is in the air, 1 when it is under water. Made for muffling sound.</summary>
        public static float Submerged { get; private set; }

        static readonly int Under_ = Shader.PropertyToID("_SwUnder"), Tint_ = Shader.PropertyToID("_SwUnderTint"),
            Src_ = Shader.PropertyToID("_Src"), Dst_ = Shader.PropertyToID("_Dst"), Adds_ = Shader.PropertyToID("_Adds");

        // colour of the water from inside, w = how fast it hides things
        static readonly Vector4 s_Sea = new Vector4(0.070f, 0.370f, 0.440f, 1f), s_Lake = new Vector4(0.055f, 0.230f, 0.215f, 1.15f),
            s_River = new Vector4(0.085f, 0.370f, 0.370f, 1.2f), s_Spring = new Vector4(0.330f, 0.640f, 0.640f, 7f);

        readonly Mesh m_Mesh;
        readonly Material m_Takes, m_Adds;

        public UnderwaterView(Transform parent)
        {
            Submerged = 0f;
            Shader.SetGlobalVector(Under_, Vector4.zero);
            Shader shader = Bank.Shader("Stillwind/Underwater");
            if (shader == null) return;
            m_Mesh = new Mesh { name = "Whole picture", hideFlags = HideFlags.HideAndDontSave };
            m_Mesh.SetVertices(new[] { new Vector3(-1f, -1f, 0f), new Vector3(-1f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, -1f, 0f) });
            var corners = new[] { 0, 1, 2, 0, 2, 3 };
            m_Mesh.subMeshCount = 2;
            m_Mesh.SetIndices(corners, MeshTopology.Triangles, 0, false);
            m_Mesh.SetIndices(corners, MeshTopology.Triangles, 1, false);
            m_Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 50000f);
            m_Takes = Layer(shader, BlendMode.DstColor, BlendMode.Zero, 0f, 3030);
            m_Adds = Layer(shader, BlendMode.One, BlendMode.One, 1f, 3031);
            var r = WaterSystem.Show("Under water", m_Mesh, null, Vector3.zero, parent);
            r.sharedMaterials = new[] { m_Takes, m_Adds };
        }

        static Material Layer(Shader shader, BlendMode src, BlendMode dst, float adds, int queue)
        {
            var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
            m.SetFloat(Src_, (float)src);
            m.SetFloat(Dst_, (float)dst);
            m.SetFloat(Adds_, adds);
            return m;
        }

        public void Dispose()
        {
            Submerged = 0f;
            Shader.SetGlobalVector(Under_, Vector4.zero);
            WaterSystem.Remove(m_Mesh);
            WaterSystem.Remove(m_Takes);
            WaterSystem.Remove(m_Adds);
        }

        /// <summary>Called right before a camera draws.</summary>
        public void Look(Camera camera)
        {
            Vector3 p = camera.transform.position;
            if (camera.cameraType == CameraType.Preview || !WaterSurface.TryGet(p, out float level, out WaterKind kind) || p.y > level + 0.5f)
            {
                Shader.SetGlobalVector(Under_, Vector4.zero);
                return;
            }
            const float e = 0.5f;
            float dx = WaterSurface.TryGet(p + new Vector3(e, 0f, 0f), out float hx, out _) ? hx - level : 0f;
            float dz = WaterSurface.TryGet(p + new Vector3(0f, 0f, e), out float hz, out _) ? hz - level : 0f;
            Shader.SetGlobalVector(Under_, new Vector4(level, 1f, Mathf.Clamp(dx / e, -0.5f, 0.5f), Mathf.Clamp(dz / e, -0.5f, 0.5f)));
            Shader.SetGlobalVector(Tint_, kind == WaterKind.Lake ? s_Lake : kind == WaterKind.River ? s_River : kind == WaterKind.Spring ? s_Spring : s_Sea);
        }

        public void Tick(float dt, Vector3 eye)
        {
            float goal = Mathf.Clamp01(WaterSurface.Depth(eye) / 0.2f);
            Submerged = Mathf.MoveTowards(Submerged, goal, dt * 5f);
        }
    }
}
