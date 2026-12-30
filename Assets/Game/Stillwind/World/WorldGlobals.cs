using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Hands the values every shader shares to the GPU: time, wind, the island's baked maps, the player and shaken plants.
    /// The sky system owns light and weather, the wake zones own _SwWake and _SwBloom.</summary>
    [ExecuteAlways, DefaultExecutionOrder(-150)]
    public sealed class WorldGlobals : MonoBehaviour
    {
        public IslandData island;
        [Tooltip("Edit mode only: how awake the island looks in the Scene view."), Range(0f, 1f)] public float previewLife = 1f;
        [Tooltip("Edit mode only: wind in the Scene view."), Range(0.2f, 1.4f)] public float previewWind = 0.85f;

        static readonly int Time_ = Shader.PropertyToID("_SwTime"), Wind_ = Shader.PropertyToID("_SwWind"), Scroll_ = Shader.PropertyToID("_SwScroll"),
            Island_ = Shader.PropertyToID("_SwIsland"), Range_ = Shader.PropertyToID("_SwHeightRange"), Player_ = Shader.PropertyToID("_SwPlayer"),
            Shake_ = Shader.PropertyToID("_SwShake"), Wake_ = Shader.PropertyToID("_SwWake"), Bloom_ = Shader.PropertyToID("_SwBloom"), Area_ = Shader.PropertyToID("_SwTrampleArea"),
            Trample_ = Shader.PropertyToID("_SwTrampleTex"), Detail_ = Shader.PropertyToID("_SwDetail");
        static readonly (int id, System.Func<IslandData, Texture> get)[] s_Maps =
        {
            (Shader.PropertyToID("_SwHeightTex"), d => d.heightTex), (Shader.PropertyToID("_SwNormalTex"), d => d.normalTex),
            (Shader.PropertyToID("_SwGroundA"), d => d.groundA), (Shader.PropertyToID("_SwGroundB"), d => d.groundB),
            (Shader.PropertyToID("_SwGrassMap"), d => d.grassMap), (Shader.PropertyToID("_SwExtra"), d => d.extra),
            (Shader.PropertyToID("_SwNoise"), d => d.noise), (Shader.PropertyToID("_SwGustTex"), d => d.gust), (Shader.PropertyToID("_SwCausticsTex"), d => d.caustics),
        };
        static readonly int[] s_Vectors =
        {
            Time_, Wind_, Scroll_, Island_, Range_, Player_, Bloom_, Area_, Shader.PropertyToID("_SwWeather"), Shader.PropertyToID("_SwSunDir"),
            Shader.PropertyToID("_SwSkyTop"), Shader.PropertyToID("_SwSkyMid"), Shader.PropertyToID("_SwSkyLow"), Shader.PropertyToID("_SwGlow"), Shader.PropertyToID("_SwFog"),
        };
        static readonly Vector4[] s_Shake = new Vector4[8], s_Wake = new Vector4[6];
        static readonly List<Vector4> s_Read = new List<Vector4>(8);
        static int s_NextShake;

        float m_Travelled, m_Windy;
        Vector2 m_Clouds;
        double m_Last;

        void OnEnable()
        {
            for (int i = 0; i < s_Shake.Length; i++) s_Shake[i] = new Vector4(0f, 1f, 0f, -1f);
            if (island != null) Use(island);
            Push(0f);
            RenderPipelineManager.beginCameraRendering += OnRender;
        }

        void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnRender;

        void OnValidate() { if (isActiveAndEnabled && island != null) Use(island); }

        /// <summary>Switches to an island and hands its maps to the shaders at once.</summary>
        public void Use(IslandData data)
        {
            island = data;
            Island.Bind(data);
            PushMaps();
            PushPlainSky();
        }

        /// <summary>Calm noon light, so the world is not black before the sky system has run. The sky overwrites it every frame.</summary>
        static void PushPlainSky()
        {
            if (Shader.GetGlobalVector("_SwAmbTop") != Vector4.zero) return;
            void Set(string name, float x, float y, float z, float w = 0f) => Shader.SetGlobalVector(name, new Vector4(x, y, z, w));
            Set("_SwSkyTop", 0.12f, 0.30f, 0.68f); Set("_SwSkyMid", 0.36f, 0.60f, 0.86f); Set("_SwSkyLow", 0.74f, 0.84f, 0.88f);
            Set("_SwAmbTop", 0.36f, 0.48f, 0.68f); Set("_SwAmbMid", 0.34f, 0.40f, 0.42f); Set("_SwAmbLow", 0.17f, 0.17f, 0.11f);
            Set("_SwGlow", 1f, 0.82f, 0.55f, 0.35f); Set("_SwFog", 0.0011f, 0.012f, 40f, 0.72f); Set("_SwWeather", 0f, 0f, 0f, 0.3f);
            var sun = RenderSettings.sun;
            Vector3 d = sun != null ? -sun.transform.forward : new Vector3(-0.4f, 0.75f, -0.5f).normalized;
            Set("_SwSunDir", d.x, d.y, d.z, 1f);
        }

        /// <summary>Makes trees and bushes near a point rustle for about two seconds.</summary>
        public static void Shake(Vector3 position, float radius = 3.2f)
        {
            s_Shake[s_NextShake] = new Vector4(position.x, Mathf.Clamp(radius, 0.6f, 40f), position.z, 0f); // y carries the radius
            s_NextShake = (s_NextShake + 1) % s_Shake.Length;
        }

        void Update() { if (Application.isPlaying) Push(Time.deltaTime); }

        void OnRender(ScriptableRenderContext context, Camera cam)
        {
            if (Application.isPlaying) return;
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = Mathf.Clamp((float)(now - m_Last), 0f, 0.1f);
            m_Last = now;
            Wind.Strength = previewWind;
            float r = 130f * previewLife;
            string[] names = { "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit" };
            for (int i = 0; i < 6 && Island.Ready; i++) { Vector3 p = Island.Place(names[i]); s_Wake[i] = new Vector4(p.x, p.z, i == 5 ? r * 1.3f : r, previewLife); }
            Shader.SetGlobalVectorArray(Wake_, s_Wake);
            Shader.SetGlobalVector(Bloom_, Vector4.zero);
            Shader.SetGlobalVector(Area_, new Vector4(0f, 0f, 40f, 0.025f));
            Shader.SetGlobalTexture(Trample_, Texture2D.blackTexture);
            Push(dt);
        }

        void PushMaps()
        {
            if (island == null) return;
            foreach (var m in s_Maps) Shader.SetGlobalTexture(m.id, m.get(island) != null ? m.get(island) : Texture2D.linearGrayTexture);
            Shader.SetGlobalVector(Island_, new Vector4(-island.size * 0.5f, -island.size * 0.5f, 1f / island.size, island.lakeLevel));
            Shader.SetGlobalVector(Range_, new Vector4(island.baseY, island.heightRange, 0f, 0f));
        }

        void Push(float dt)
        {
            float strength = Wind.Strength;
            m_Travelled += (2.2f + 7.5f * strength) * dt;
            m_Windy += (0.35f + 0.65f * strength) * dt;
            var flat = new Vector2(Wind.Direction.x, Wind.Direction.z).normalized;
            m_Clouds += flat * ((1.4f + 5.2f * strength) * dt);
            Wind.Scroll = flat * m_Travelled;
            float t = Application.isPlaying ? Time.time : (float)(Time.realtimeSinceStartupAsDouble % 3600.0);
            Shader.SetGlobalVector(Time_, new Vector4(t, m_Windy, dt, Clock.Daylight));
            Shader.SetGlobalVector(Scroll_, new Vector4(m_Travelled, 0f, m_Clouds.x, m_Clouds.y));
            Shader.SetGlobalVector(Detail_, new Vector4(Settings.Quality, 0f, 0f, 0f));
            Vector4 feet = Player.Exists ? Player.Current.Position : new Vector3(0f, -1000f, 0f);
            feet.w = Game.Playing || Game.Mode == GameMode.Paused || Game.Mode == GameMode.Journal ? 1f : 0f;
            Shader.SetGlobalVector(Player_, feet);
            int shaken = 0;
            for (int i = 0; i < s_Shake.Length; i++)
                if (s_Shake[i].w >= 0f) { s_Shake[i].w += dt; if (s_Shake[i].w > 3f) s_Shake[i].w = -1f; else shaken++; }
            Shader.SetGlobalVectorArray(Shake_, s_Shake);
            Shader.SetGlobalVector(Wind_, new Vector4(flat.x, flat.y, strength, shaken)); // no shaken plant: no shader has to look at the list
        }

        /// <summary>Compute shaders do not reliably see global values on every platform, so hand them over by name.</summary>
        public static void BindTo(ComputeShader shader, int kernel)
        {
            var data = Island.Data;
            if (data != null) foreach (var m in s_Maps) { var tex = m.get(data); shader.SetTexture(kernel, m.id, tex != null ? tex : Texture2D.linearGrayTexture); }
            var trample = Shader.GetGlobalTexture(Trample_);
            shader.SetTexture(kernel, Trample_, trample != null ? trample : Texture2D.blackTexture);
            foreach (int id in s_Vectors) shader.SetVector(id, Shader.GetGlobalVector(id));
            shader.SetVectorArray(Shake_, s_Shake);
            Shader.GetGlobalVectorArray(Wake_, s_Read);
            for (int i = 0; i < 6; i++) s_Wake[i] = i < s_Read.Count ? s_Read[i] : Vector4.zero;
            shader.SetVectorArray(Wake_, s_Wake);
        }
    }
}
