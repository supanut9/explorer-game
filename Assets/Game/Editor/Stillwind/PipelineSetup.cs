using System.IO;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind.EditorTools
{
    /// <summary>Render settings for Stillwind: three quality levels next to the project's old ones, and the colour grading.</summary>
    public static class PipelineSetup
    {
        const string Folder = "Assets/Settings/Stillwind", OldPipeline = "Assets/Settings/PC_RPAsset.asset", OldRenderer = "Assets/Settings/PC_Renderer.asset";
        public const string Profile = Folder + "/Stillwind_Volume.asset";
        static readonly string[] s_Names = { "Stillwind Light", "Stillwind Balanced", "Stillwind Beautiful" };

        /// <summary>About 50 sounds can be audible at once: waves, wind, birds, music stems, footsteps.</summary>
        static void Voices()
        {
            var audio = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset")[0]);
            var real = audio.FindProperty("m_RealVoiceCount");
            if (real == null || real.intValue >= 64) return;
            real.intValue = 64;
            audio.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The processor bends the figures. With "GPU (Batched)", the default of new projects, a finished game now and then drew a face with its
        /// corners torn far into the sky (Unity 6000.7.1, Metal), in one of about a dozen starts and for as long as the game ran. The graphics chip has
        /// the most to do anyway.</summary>
        static void Figures() => PlayerSettings.meshDeformation = MeshDeformation.CPU;

        public static void Build(bool residentDrawer)
        {
            Voices();
            Figures();
            Directory.CreateDirectory(Folder);
            var pipes = new UniversalRenderPipelineAsset[3];
            for (int q = 0; q < 3; q++)
            {
                string rp = $"{Folder}/Stillwind_{q}_Renderer.asset", pp = $"{Folder}/Stillwind_{q}_Pipeline.asset";
                if (AssetDatabase.LoadAssetAtPath<Object>(rp) == null) AssetDatabase.CopyAsset(OldRenderer, rp);
                if (AssetDatabase.LoadAssetAtPath<Object>(pp) == null) AssetDatabase.CopyAsset(OldPipeline, pp);
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rp);
                var r = new SerializedObject(renderer);
                Set(r, "m_RenderingMode", 2); // Forward+
                Set(r, "m_DepthPrimingMode", 0);
                Set(r, "m_CopyDepthMode", 0); // after opaques, so water can read the ground below it
                Set(r, "m_IntermediateTextureMode", 0);
                r.ApplyModifiedPropertiesWithoutUndo();
                foreach (var f in renderer.rendererFeatures)
                {
                    if (f == null || f.name != "ScreenSpaceAmbientOcclusion") continue;
                    var o = new SerializedObject(f);
                    Set(o, "m_Active", q > 0); // how it looks is said in Shade(): Unity 6.7 no longer reads the settings that are still shown here
                    o.ApplyModifiedPropertiesWithoutUndo();
                }
                Later(renderer);

                var pipe = pipes[q] = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pp);
                var p = new SerializedObject(pipe);
                p.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
                Set(p, "m_RequireDepthTexture", false); Set(p, "m_RequireOpaqueTexture", true); // the depth picture is asked for by LateShade, which says when
                Set(p, "m_OpaqueDownsampling", q == 2 ? 0 : 1);
                Set(p, "m_SupportsHDR", true);
                Set(p, "m_MSAA", q == 0 ? 2 : 4);
                Set(p, "m_RenderScale", 1f); // Sharpness decides while the game runs
                Set(p, "m_ScalingMode", 1);
                // How a picture with fewer pixels is enlarged: the first of these that the computer knows (EdgeEnlarger on a Mac). FSR 1.0 costs four times as much and makes the grass sparkle.
                var ways = new[] { ("stillwind.metalfx", "MetalFX, two thirds of the way"), ("unity.bilinear", "Bilinear") };
                var way = p.FindProperty("m_UpscalerPriority");
                way.arraySize = ways.Length;
                for (int i = 0; i < ways.Length; i++)
                {
                    way.GetArrayElementAtIndex(i).FindPropertyRelative("upscalerId").stringValue = ways[i].Item1;
                    way.GetArrayElementAtIndex(i).FindPropertyRelative("upscalerName").stringValue = ways[i].Item2;
                }
                Set(p, "m_MainLightShadowmapResolution", q == 0 ? 1024 : 2048);
                Set(p, "m_ShadowDistance", q == 0 ? 70f : q == 1 ? 105f : 140f);
                Set(p, "m_ShadowCascadeCount", q == 0 ? 2 : 3);
                p.FindProperty("m_Cascade2Split").floatValue = 0.22f;
                p.FindProperty("m_Cascade3Split").vector2Value = new Vector2(0.115f, 0.36f);
                Set(p, "m_CascadeBorder", 0.16f);
                Set(p, "m_ShadowDepthBias", 0.6f); Set(p, "m_ShadowNormalBias", 0.7f);
                Set(p, "m_SoftShadowsSupported", true); Set(p, "m_SoftShadowQuality", q == 0 ? 1 : 2);
                Set(p, "m_AdditionalLightShadowsSupported", false);
                Set(p, "m_ColorGradingMode", 0); Set(p, "m_ColorGradingLutSize", 32);
                Set(p, "m_GPUResidentDrawerMode", residentDrawer ? 1 : 0);
                Set(p, "m_SmallMeshScreenPercentage", 0f);
                Set(p, "m_UseAdaptivePerformance", false);
                Set(p, "m_SupportsLightLayers", false); Set(p, "m_SupportsLightCookies", false); Set(p, "m_SupportScreenSpaceLensFlare", false);
                p.FindProperty("m_VolumeProfile").objectReferenceValue = null;
                p.ApplyModifiedPropertiesWithoutUndo();
            }
            Levels(pipes);
            if (residentDrawer)
            {
                var g = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
                Set(g, "m_BrgStripping", 2); // keep the shader versions the resident drawer needs
                g.ApplyModifiedPropertiesWithoutUndo();
            }
            Grade();
            AssetDatabase.SaveAssets();
        }

        // Adds our three quality levels after the existing ones and makes "Balanced" the desktop default.
        static void Levels(UniversalRenderPipelineAsset[] pipes)
        {
            var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var list = so.FindProperty("m_QualitySettings");
            int balanced = 0;
            for (int q = 0; q < 3; q++)
            {
                int at = -1;
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == s_Names[q]) at = i;
                if (at < 0) { at = list.arraySize; list.InsertArrayElementAtIndex(at); } // copies the last level
                var e = list.GetArrayElementAtIndex(at);
                e.FindPropertyRelative("name").stringValue = s_Names[q];
                e.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipes[q];
                e.FindPropertyRelative("lodBias").floatValue = q == 0 ? 0.8f : q == 1 ? 1.1f : 1.6f;
                var simple = e.FindPropertyRelative("meshLodThreshold");
                if (simple != null) simple.floatValue = q == 0 ? 6f : q == 1 ? 3f : 1.5f; // how early things take their simpler shapes
                else Debug.LogWarning("This Unity version calls the threshold for simpler meshes something else.");
                e.FindPropertyRelative("vSyncCount").intValue = 1;
                e.FindPropertyRelative("anisotropicTextures").intValue = 1;
                var skip = e.FindPropertyRelative("excludedTargetPlatforms");
                if (skip != null) skip.ClearArray();
                if (q == 1) balanced = at;
            }
            var per = so.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; per != null && i < per.arraySize; i++)
            {
                var kv = per.GetArrayElementAtIndex(i);
                if (kv.FindPropertyRelative("first").stringValue == "Standalone") kv.FindPropertyRelative("second").intValue = balanced;
            }
            so.FindProperty("m_CurrentQuality").intValue = balanced;
            so.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.SetQualityLevel(balanced, true);
        }

        // Adds LateShade behind the shade, once.
        static void Later(UniversalRendererData renderer)
        {
            LateShade late = null;
            ScreenSpaceAmbientOcclusion shade = null;
            foreach (var f in renderer.rendererFeatures) { if (f is LateShade l) late = l; if (f is ScreenSpaceAmbientOcclusion s) shade = s; }
            if (late == null)
            {
                late = ScriptableObject.CreateInstance<LateShade>();
                late.name = "LateShade";
                AssetDatabase.AddObjectToAsset(late, renderer);
                AssetDatabase.SaveAssetIfDirty(renderer);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(late, out _, out long id);
                var r = new SerializedObject(renderer);
                var list = r.FindProperty("m_RendererFeatures");
                var map = r.FindProperty("m_RendererFeatureMap");
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = late;
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                r.ApplyModifiedPropertiesWithoutUndo();
            }
            late.shade = shade;
            EditorUtility.SetDirty(late);
            EditorUtility.SetDirty(renderer);
        }

        /// <summary>Soft shade in corners and under things. It has to be drawn from depth alone and after everything solid: the usual way asks every material
        /// for a picture of its normals. Ours have none, and then not only this shade is missing: the depth picture itself stays empty, and with it
        /// the foam around posts, soft edges of mist and all else that reads it.</summary>
        static void Shade(VolumeProfile v)
        {
            var o = new SerializedObject(Get<ScreenSpaceAmbientOcclusionVolumeOverride>(v));
            void Put(string name, object value) { Set(o, name + ".m_OverrideState", true); Set(o, name + ".m_Value", value); }
            Put("m_Mode", (int)ScreenSpaceAmbientOcclusionMode.SSAO);
            Put("m_Quality", (int)ScreenSpaceAmbientOcclusionQuality.Custom);
            Put("m_DepthSource", (int)ScreenSpaceAmbientOcclusionDepthSource.Depth);
            Put("m_AfterOpaque", true);
            Put("m_Downsample", true);
            Put("m_Intensity", 0.65f);
            Put("m_DirectLightingStrength", 0.35f);
            Put("m_Radius", 0.45f);
            Put("m_FalloffDistance", 70f);
            Put("m_SampleCount", (int)ScreenSpaceAmbientOcclusionSampleCount.Low); // more of them cost twice as much and look the same
            Put("m_NormalQuality", (int)ScreenSpaceAmbientOcclusionNormalQuality.Medium);
            Put("m_BlurQuality", (int)ScreenSpaceAmbientOcclusionBlurQuality.Medium);
            Put("m_Method", (int)ScreenSpaceAmbientOcclusionNoiseMethod.InterleavedGradient); // stands still, the other one moves with every picture
            o.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The colours of the whole game, and its soft shade.</summary>
        public static void Grade()
        {
            var v = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Profile);
            if (v == null) v = VolumeProfileFactory.CreateVolumeProfileAtPath(Profile);
            var bloom = Get<Bloom>(v);
            bloom.threshold.Override(1.05f); bloom.intensity.Override(0.42f); bloom.scatter.Override(0.66f); bloom.tint.Override(new Color(1f, 0.96f, 0.90f));
            var tone = Get<Tonemapping>(v); tone.mode.Override(TonemappingMode.Neutral);
            var c = Get<ColorAdjustments>(v); c.postExposure.Override(0.12f); c.contrast.Override(9f); c.saturation.Override(9f);
            var split = Get<SplitToning>(v); split.shadows.Override(new Color(0.42f, 0.50f, 0.56f)); split.highlights.Override(new Color(0.58f, 0.53f, 0.44f)); split.balance.Override(8f);
            var vig = Get<Vignette>(v); vig.intensity.Override(0.20f); vig.smoothness.Override(0.55f); vig.color.Override(new Color(0.05f, 0.07f, 0.12f));
            Shade(v);
            EditorUtility.SetDirty(v);
            AssetDatabase.SaveAssets();
        }

        static T Get<T>(VolumeProfile v) where T : VolumeComponent
        {
            if (v.TryGet<T>(out var c)) return c;
            c = v.Add<T>(false);
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, v);
            return c;
        }

        static void Set(SerializedObject o, string path, object value)
        {
            var p = o.FindProperty(path);
            if (p == null) { Debug.LogWarning($"{o.targetObject.name} has no setting '{path}'."); return; }
            switch (value)
            {
                case bool b: if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = b; else p.intValue = b ? 1 : 0; break;
                case int i: if (p.propertyType == SerializedPropertyType.Float) p.floatValue = i; else if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = i != 0; else p.intValue = i; break;
                case float f: p.floatValue = f; break;
            }
        }
    }
}
