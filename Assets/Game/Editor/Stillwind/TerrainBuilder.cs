using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Builds the Unity terrain from the baked heights, and its material with all ground layers in two texture arrays.</summary>
    public static class TerrainBuilder
    {
        // Same order as the layers in SwTerrain.shader.
        static readonly string[] s_Layers = { "grass_meadow", "grass_dry", "forest_floor", "dirt_path", "sand_beach", "rock_cliff", "snow_fresh", "pebble_shore", "cobble_village", "moss_rock" };

        public static GameObject Build(IslandData island, Transform parent)
        {
            string path = IslandImporter.Baked + "/Terrain.asset";
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (td == null) { td = new TerrainData(); AssetDatabase.CreateAsset(td, path); }
            td.heightmapResolution = IslandData.Res;
            td.baseMapResolution = 16;
            td.alphamapResolution = 16;
            td.size = new Vector3(island.size, island.heightRange, island.size);
            const int R = IslandData.Res;
            var h = new float[R, R];
            for (int z = 0; z < R; z++) for (int x = 0; x < R; x++) h[z, x] = island.heights[z * R + x] / 65535f;
            td.SetHeights(0, 0, h);
            EditorUtility.SetDirty(td);

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Ground";
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(-island.size * 0.5f, island.baseY, -island.size * 0.5f);
            var t = go.GetComponent<Terrain>();
            t.materialTemplate = Material();
            t.drawInstanced = false;
            t.heightmapPixelError = 3.5f;
            t.basemapDistance = 20000f;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            t.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            t.drawTreesAndFoliage = false;
            t.allowAutoConnect = false;
            return go;
        }

        static Material Material()
        {
            Directory.CreateDirectory(MaterialLibrary.Folder);
            string path = MaterialLibrary.Folder + "/ground.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Stillwind/Terrain")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Stillwind/Terrain");
            m.SetTexture("_LayerA", Array("_a", false));
            m.SetTexture("_LayerN", Array("_n", true));
            m.SetFloat("_Bump", 1f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The layers as they are, or made now if nobody has built the ground yet. The rocks use them too.</summary>
        public static Texture2DArray Layers(string suffix, bool linear)
        {
            var made = AssetDatabase.LoadAssetAtPath<Texture2DArray>($"{IslandImporter.Baked}/Layers{suffix}.asset");
            if (made != null) return made;
            Directory.CreateDirectory(IslandImporter.Baked);
            return Array(suffix, linear);
        }

        static Texture2DArray Array(string suffix, bool linear)
        {
            string path = $"{IslandImporter.Baked}/Layers{suffix}.asset";
            Texture2DArray a = null;
            for (int i = 0; i < s_Layers.Length; i++)
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Art/Textures/Terrain/{s_Layers[i]}{suffix}.png");
                if (t == null) { Debug.LogError($"Ground texture {s_Layers[i]}{suffix} is missing."); continue; }
                if (a == null) a = new Texture2DArray(t.width, t.height, s_Layers.Length, t.format, t.mipmapCount > 1, linear) { name = "Layers" + suffix, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                if (t.width != a.width || t.format != a.format) { Debug.LogError($"{t.name} is {t.width} px {t.format}, the others are {a.width} px {a.format}."); continue; }
                for (int mip = 0; mip < t.mipmapCount; mip++) a.SetPixelData(t.GetPixelData<byte>(mip), mip, i);
            }
            if (a == null) return null;
            a.Apply(false, false);
            var old = AssetDatabase.LoadAssetAtPath<Texture2DArray>(path);
            if (old != null) { EditorUtility.CopySerialized(a, old); Object.DestroyImmediate(a); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(a, path);
            return a;
        }
    }
}
