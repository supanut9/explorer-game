using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>All water of the island: sea, lake, river, waterfall and hot spring. Put it on one empty object; it finds the rest
    /// through the Bank and Island, and shows the water in the Scene view too.</summary>
    [ExecuteAlways, DefaultExecutionOrder(-140)]
    public sealed class WaterSystem : MonoBehaviour
    {
        [Tooltip("Edit mode only: how full the river looks in the Scene view."), Range(0f, 1f)] public float previewFill = 1f;

        const float SpringRadius = 3.6f, SpringHeight = 0.55f; // the same as in Island.WaterLevel
        const float Gravity = 9.81f;

        /// <summary>How many metres high the water squeezes through under the sluice gate. 0 while it is shut.</summary>
        public static float GateGap;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { GateGap = 0f; RiverCourse.Current = null; }

        static readonly int Quality_ = Shader.PropertyToID("_SwWaterQ"), River_ = Shader.PropertyToID("_SwRiver"), Seep_ = Shader.PropertyToID("_SwRiverSeep"), Map_ = Shader.PropertyToID("_SwRiverMap"), Lip_ = Shader.PropertyToID("_SwFallLip"),
            Dir_ = Shader.PropertyToID("_SwFallDir"), Pool_ = Shader.PropertyToID("_SwFallPool"), Foot_ = Shader.PropertyToID("_SwFallFoot"), Kind_ = Shader.PropertyToID("_Kind"), Strength_ = Shader.PropertyToID("_Strength");

        readonly List<Object> m_Made = new List<Object>(); // meshes and materials to clean up
        System.Func<Vector3, WaterKind, float> m_Waves;
        System.Func<float, float, float> m_Surface;
        Transform m_Root;
        RiverCourse m_River;
        RippleField m_Ripples;
        RiverLeaves m_Leaves;
        UnderwaterView m_Under;
        WaterSounds m_Sounds;
        Vector3 m_FallWay;
        float m_FallWidth, m_Current;
        double m_Last;

        void OnEnable()
        {
            RenderPipelineManager.beginContextRendering += OnFrame;
            RenderPipelineManager.beginCameraRendering += OnCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginContextRendering -= OnFrame;
            RenderPipelineManager.beginCameraRendering -= OnCamera;
            if (WaterSurface.Waves == m_Waves) WaterSurface.Waves = null;
            if (Island.RiverSurface == m_Surface) Island.RiverSurface = null;
            m_Sounds?.Dispose();
            m_Ripples?.Dispose();
            m_Under?.Dispose();
            if (RiverCourse.Current == m_River) RiverCourse.Current = null;
            m_Sounds = null; m_Ripples = null; m_Under = null; m_River = null; m_Leaves = null;
            if (m_Root != null) Remove(m_Root.gameObject);
            m_Root = null;
            foreach (Object o in m_Made) Remove(o);
            m_Made.Clear();
        }

        void Update()
        {
            if (!Application.isPlaying || !Build()) return;
            float dt = Time.deltaTime;
            Camera camera = Cam.Rig != null && Cam.Rig.Camera != null ? Cam.Rig.Camera : Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            m_Ripples.Tick(dt, eye);
            Step(dt, Island.RiverFill);
            m_Leaves.Tick(dt, eye);
            m_Under.Tick(dt, eye);
            m_Sounds.Tick(dt, eye);
        }

        // Edit mode has no steady Update: move on whenever a view draws.
        void OnFrame(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (Application.isPlaying || !Build()) return;
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = Mathf.Clamp((float)(now - m_Last), 0f, 0.1f);
            m_Last = now;
            Step(dt, previewFill);
        }

        void OnCamera(ScriptableRenderContext context, Camera camera) => m_Under?.Look(camera);

        // ---------------------------------------------------------------- every frame
        void Step(float dt, float fill)
        {
            int quality = Settings.Quality;
            m_River.Flow(fill, dt);
            m_River.Leak(GateGap, dt);
            m_Current = Mathf.Repeat(m_Current + dt, 3600f);
            SeaWaves.Step(dt, Wind.Strength, quality == 0 ? 3 : SeaWaves.Count);
            SeaWaves.Push(m_River.FillAt(0f));
            float lamps = quality > 0 ? Mathf.InverseLerp(0.80f, 0.62f, Clock.Daylight) : 0f; // they come up with the dusk
            Shader.SetGlobalVector(Quality_, new Vector4(quality > 0 ? 1f : 0f, SeaWaves.Count, m_Ripples.Rings, lamps));

            Shader.SetGlobalVector(River_, new Vector4(m_River.Fill, m_River.Front, m_Current, m_River.FallAge));
            Shader.SetGlobalVector(Seep_, new Vector4(m_River.Seep, m_River.SeepFront, m_River.Gush, 1f / m_River.Length));
            Vector3 lip = FallEdge(), foot = m_River.PointAt(m_River.Rows[m_River.Foot].S);
            float seconds = Mathf.Sqrt(2f * Mathf.Max(lip.y - foot.y, 1f) / Gravity), pace = FallPace(lip, foot, seconds);
            Shader.SetGlobalVector(Lip_, new Vector4(lip.x, lip.y, lip.z, m_FallWidth));
            Shader.SetGlobalVector(Dir_, new Vector4(m_FallWay.x, m_FallWay.z, pace, seconds));
            Vector3 pool = lip + m_FallWay * (pace * seconds);
            Shader.SetGlobalFloat(Foot_, m_River.FootS);
            Shader.SetGlobalVector(Pool_, new Vector4(pool.x, m_River.FillAt(m_River.LipS), pool.z, m_River.LipS));
        }

        // Middle of the water at the edge. The river line itself may run closer to one bank.
        Vector3 FallEdge()
        {
            var row = m_River.Rows[m_River.Lip];
            Vector3 p = row.Centre + RiverCourse.Side(row.Along) * ((row.Right - row.Left) * 0.5f);
            p.y = m_River.LevelAt(row.S);
            return p;
        }

        static float FallPace(Vector3 lip, Vector3 foot, float seconds)
        {
            float x = foot.x - lip.x, z = foot.z - lip.z;
            return Mathf.Clamp(Mathf.Sqrt(x * x + z * z) * 0.75f / seconds, 2f, 4.5f);
        }

        /// <summary>How far waves lift the surface above the level Island knows. WaterSurface asks this for boats, buoys and swimmers.</summary>
        float Waves(Vector3 p, WaterKind kind)
        {
            switch (kind)
            {
                case WaterKind.Sea: return SeaWaves.Height(p.x, p.z);
                case WaterKind.Lake: return SeaWaves.LakeHeight(p.x, p.z);
                default: return 0f; // the river already answers with its real surface, see Island.RiverSurface
            }
        }

        // ---------------------------------------------------------------- building
        bool Build()
        {
            if (m_Root != null) return true;
            if (!Island.Ready)
            {
                BankAsset bank = Bank.Asset;
                if (bank == null || bank.island == null) return false; // the island is not baked yet
                Island.Bind(bank.island);
            }
            IslandData data = Island.Data;
            if (data.river == null || data.river.Length < 2) return false;

            m_Root = new GameObject("Water surfaces") { hideFlags = HideFlags.DontSave }.transform;
            m_Root.SetParent(transform, false);
            m_Root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            PushTextures();
            SeaWaves.Bind(data);
            m_River = new RiverCourse(data, Island.Place("waterfall"));
            m_Ripples = new RippleField();
            m_Leaves = new RiverLeaves(m_River);

            Surface("Sea", "Stillwind/Water", Keep(WaterMeshes.Sea().ToMesh("Sea", new Bounds(Vector3.zero, new Vector3(60000f, 400f, 60000f)))), Vector3.zero);
            Vector3 dam = Island.Place("sluice");
            Surface("Lake", "Stillwind/Lake", Keep(WaterMeshes.Lake(data, Island.Place("lake_centre"), dam, data.river[0].z).ToMesh("Lake", 0.5f)), Vector3.zero);
            RiverBed.Furnish(m_River, m_Root);
            Shader.SetGlobalTexture(Map_, Keep(RiverBed.Paint(m_River)));
            RiverCourse.Current = m_River;
            Surface("River", "Stillwind/River", Keep(WaterMeshes.River(m_River).ToMesh("River", 3f)), Vector3.zero);

            Vector3 lip = FallEdge(), foot = m_River.Rows[m_River.Foot].Centre;
            m_FallWay = new Vector3(foot.x - lip.x, 0f, foot.z - lip.z).normalized;
            m_FallWidth = Mathf.Max((m_River.Rows[m_River.Lip].Left + m_River.Rows[m_River.Lip].Right) * 0.5f - 0.45f, 1f);
            float seconds = Mathf.Sqrt(2f * Mathf.Max(lip.y - foot.y, 1f) / Gravity);
            Vector3 pool = lip + m_FallWay * (FallPace(lip, foot, seconds) * seconds);
            pool.y = foot.y;
            var around = new Bounds(new Vector3(0f, 5f, 0f), new Vector3(26f, 22f, 26f));
            Surface("Waterfall", "Stillwind/Waterfall", Keep(WaterMeshes.Fall(4).ToMesh("Waterfall", around)), pool);
            Cards("Waterfall mist", 40, 11, 0f, 0.24f, around, pool);
            Cards("Waterfall drops", 90, 12, 1f, 0.85f, around, pool);

            Vector3 spring = Island.Place("hot_spring") + Vector3.up * SpringHeight;
            Surface("Hot spring", "Stillwind/Spring", Keep(WaterMeshes.Pool(SpringRadius).ToMesh("Hot spring", 0.2f)), spring);
            var bath = FindAnyObjectByType<HotSpring>(); // its deck says how the rim has to lie
            MeshRenderer rim = Show("Hot spring rim", Keep(SpringRim.Build()), null, spring, m_Root);
            rim.sharedMaterials = SpringRim.Looks(bath);
            Quaternion deck = Quaternion.Euler(0f, bath != null ? bath.transform.eulerAngles.y : 0f, 0f);
            rim.transform.rotation = deck;
            Transform water = m_Root.Find("Hot spring");
            if (water != null) water.rotation = deck; // the shader ends the water at the deck, which lies toward +z
            Cards("Steam", 22, 13, 2f, 0.26f, new Bounds(new Vector3(0f, 2f, 0f), new Vector3(16f, 8f, 16f)), spring);

            m_Under = new UnderwaterView(m_Root);
            m_Sounds = new WaterSounds(m_River, pool, m_Root);
            m_Waves ??= Waves;
            WaterSurface.Waves = m_Waves;
            Island.RiverSurface = m_Surface = m_River.SurfaceAt;
            return true;
        }

        static void PushTextures()
        {
            Set("_SwWaterNormalA", "water_normal_a", Texture2D.linearGrayTexture);
            Set("_SwWaterNormalB", "water_normal_b", Texture2D.linearGrayTexture);
            Set("_SwFoamTex", "foam", Texture2D.blackTexture);
            Set("_SwFbmTex", "noise_fbm_rgba", Texture2D.linearGrayTexture);
        }

        static void Set(string global, string file, Texture without)
        {
            Texture t = Bank.Texture(file);
            Shader.SetGlobalTexture(global, t != null ? t : without);
        }

        T Keep<T>(T made) where T : Object
        {
            m_Made.Add(made);
            return made;
        }

        Material Surface(string name, string shader, Mesh mesh, Vector3 at)
        {
            Shader s = Bank.Shader(shader);
            if (s == null) { Debug.LogWarning($"Water: the shader '{shader}' is missing, so there is no {name.ToLowerInvariant()}."); return null; }
            Material m = Keep(new Material(s) { name = name, hideFlags = HideFlags.HideAndDontSave });
            Show(name, mesh, m, at, m_Root);
            return m;
        }

        void Cards(string name, int count, uint seed, float kind, float strength, Bounds bounds, Vector3 at)
        {
            Material m = Surface(name, "Stillwind/Mist", Keep(WaterMeshes.Cards(count, seed).ToMesh(name, bounds)), at);
            if (m == null) return;
            m.SetFloat(Kind_, kind);
            m.SetFloat(Strength_, strength);
        }

        /// <summary>An object that only shows a mesh: no shadow, no probes, never saved with the scene.</summary>
        internal static MeshRenderer Show(string name, Mesh mesh, Material material, Vector3 at, Transform parent)
        {
            var g = new GameObject(name) { hideFlags = HideFlags.DontSave };
            g.transform.SetParent(parent, false);
            g.transform.position = at;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            return r;
        }

        internal static void Remove(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
