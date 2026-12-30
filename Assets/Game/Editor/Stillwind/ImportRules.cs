using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>How generated models, textures and sounds come into Unity. The rules live here instead of in hundreds of meta files.</summary>
    public sealed class ImportRules : AssetPostprocessor
    {
        const string Models = "Assets/Art/Models/", Textures = "Assets/Art/Textures/", World = "Assets/Art/World/", Audio = "Assets/Audio/";

        public override uint GetVersion() => 10;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Models)) return;
            var m = (ModelImporter)assetImporter;
            m.globalScale = 1f;
            m.useFileScale = true;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.importCameras = m.importLights = m.importVisibility = false;
            m.importAnimation = false;
            bool alive = assetPath.Contains("/Characters/") || assetPath.Contains("/Animals/");
            m.animationType = alive ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None; // "None" would throw the skinning away
            m.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            m.optimizeGameObjects = false; // code turns the bones itself
            m.importBlendShapes = assetPath.Contains("/Characters/");
            m.isReadable = true;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.weldVertices = true;
            m.sortHierarchyByName = false;
            m.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            // Plants bring their own simpler shapes. For everything else Unity makes them: a cliff far away needs 100 triangles, not 4,000.
            string file = Path.GetFileName(assetPath);
            m.generateMeshLods = !alive && !file.StartsWith("tree_") && !file.StartsWith("bush_") && !file.StartsWith("fern_") && !file.StartsWith("heart_");
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(Models)) return;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!f.name.StartsWith("col_")) continue; // simple shapes to walk on, never drawn
                var c = f.gameObject.AddComponent<MeshCollider>();
                c.sharedMesh = f.sharedMesh;
                var r = f.GetComponent<MeshRenderer>();
                if (r != null) Object.DestroyImmediate(r);
                Object.DestroyImmediate(f);
            }
            var animator = root.GetComponent<Animator>();
            if (animator != null) Object.DestroyImmediate(animator);
            var lod = root.GetComponent<LODGroup>();
            if (lod == null) return;
            float[] cut = name.StartsWith("fern") ? new[] { 0.10f, 0.045f, 0.013f }
                : name.StartsWith("bush") ? new[] { 0.16f, 0.06f, 0.011f }
                : name.StartsWith("heart") ? new[] { 0.45f, 0.18f, 0.004f }
                : new[] { 0.30f, 0.105f, 0.009f };
            var l = lod.GetLODs();
            for (int i = 0; i < l.Length && i < cut.Length; i++)
            {
                l[i].screenRelativeTransitionHeight = cut[Mathf.Max(0, cut.Length - l.Length) + i];
                l[i].fadeTransitionWidth = Levels.Fade(i == 0 ? 1f : l[i - 1].screenRelativeTransitionHeight, l[i].screenRelativeTransitionHeight);
            }
            lod.fadeMode = LODFadeMode.CrossFade;
            lod.animateCrossFading = false;
            lod.SetLODs(l);
        }

        void OnPreprocessTexture()
        {
            var t = (TextureImporter)assetImporter;
            if (assetPath == Builder.Icon)
            {
                t.alphaIsTransparency = true;
                t.mipmapEnabled = false;
                t.npotScale = TextureImporterNPOTScale.None;
                t.maxTextureSize = 1024;
                t.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            bool world = assetPath.StartsWith(World);
            if (!world && !assetPath.StartsWith(Textures)) return;
            string file = Path.GetFileNameWithoutExtension(assetPath);
            string group = world ? "World" : assetPath.Substring(Textures.Length).Split('/')[0];
            bool data = file.EndsWith("_n") || group == "Noise" || world;
            t.textureType = TextureImporterType.Default;
            t.sRGBTexture = !data;
            t.mipmapEnabled = true;
            t.npotScale = TextureImporterNPOTScale.None;
            t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
            t.filterMode = FilterMode.Trilinear;
            t.wrapMode = TextureWrapMode.Repeat;
            t.anisoLevel = 4;
            t.isReadable = false;
            t.alphaSource = TextureImporterAlphaSource.FromInput;
            t.alphaIsTransparency = false;
            t.mipMapsPreserveCoverage = false;
            switch (group)
            {
                case "Terrain":
                    t.isReadable = true; // copied into one texture array
                    break;
                case "Foliage":
                    t.wrapMode = TextureWrapMode.Clamp;
                    if (data) break;
                    t.alphaIsTransparency = true;
                    t.mipMapsPreserveCoverage = true;
                    t.alphaTestReferenceValue = 0.42f;
                    break;
                case "Fx":
                    t.wrapMode = TextureWrapMode.Clamp;
                    t.anisoLevel = 1;
                    t.filterMode = FilterMode.Bilinear;
                    if (!t.DoesSourceTextureHaveAlpha()) t.alphaSource = TextureImporterAlphaSource.FromGrayScale;
                    t.alphaIsTransparency = true;
                    break;
                case "Noise":
                    t.anisoLevel = 1;
                    if (file == "wind_gust") t.isReadable = true;
                    if (file.StartsWith("water_normal") || file.StartsWith("noise_") || file == "blue_noise" || file == "cloud_shape") t.textureCompression = TextureImporterCompression.Uncompressed;
                    if (file == "blue_noise") { t.filterMode = FilterMode.Point; t.mipmapEnabled = false; }
                    break;
                case "World":
                    t.wrapMode = TextureWrapMode.Clamp;
                    t.anisoLevel = 1;
                    t.isReadable = true;
                    t.textureCompression = TextureImporterCompression.Uncompressed;
                    t.filterMode = FilterMode.Bilinear;
                    t.mipmapEnabled = file.StartsWith("ground");
                    break;
            }
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Audio)) return;
            var a = (AudioImporter)assetImporter;
            string group = assetPath.Substring(Audio.Length).Split('/')[0];
            var plan = AudioImportPlan.For(group, System.IO.Path.GetFileNameWithoutExtension(assetPath));
            a.forceToMono = plan.ForceMono;
            a.loadInBackground = plan.Background;
            var s = a.defaultSampleSettings;
            s.loadType = plan.LoadType;
            s.compressionFormat = plan.Format;
            s.quality = plan.Quality;
            s.sampleRateSetting = plan.SampleRate > 0 ? AudioSampleRateSetting.OverrideSampleRate : AudioSampleRateSetting.PreserveSampleRate;
            if (plan.SampleRate > 0) s.sampleRateOverride = (uint)plan.SampleRate;
            s.preloadAudioData = plan.Preload;
            a.defaultSampleSettings = s;
        }
    }
}
