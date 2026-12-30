using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Collects every generated asset into the Bank, which the game reads by name.</summary>
    public static class BankBuilder
    {
        public const string Path = "Assets/Game/Stillwind/Resources/Stillwind/Bank.asset";

        static List<T> All<T>(string filter, params string[] folders) where T : Object
        {
            folders = folders.Where(AssetDatabase.IsValidFolder).ToArray();
            if (folders.Length == 0) return new List<T>();
            return AssetDatabase.FindAssets(filter, folders).Distinct().Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).Select(AssetDatabase.LoadAssetAtPath<T>).Where(o => o != null).ToList();
        }

        public static BankAsset Build(IslandData island)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            var b = AssetDatabase.LoadAssetAtPath<BankAsset>(Path);
            bool fresh = b == null;
            if (fresh) b = ScriptableObject.CreateInstance<BankAsset>();
            b.models = All<GameObject>("t:Model", "Assets/Art/Models");
            b.materials = All<Material>("t:Material", MaterialLibrary.Folder);
            b.textures = All<Texture>("t:Texture", "Assets/Art/Textures/Fx", "Assets/Art/Textures/Noise", "Assets/Art/Textures/Foliage");
            b.textures.RemoveAll(t => t.name.EndsWith("_n"));
            b.shaders = All<Shader>("t:Shader", "Assets/Art/Shaders");
            b.computes = All<ComputeShader>("t:ComputeShader", "Assets/Art/Shaders");
            b.clips = All<AudioClip>("t:AudioClip", "Assets/Audio");
            b.island = island;
            if (fresh) AssetDatabase.CreateAsset(b, Path); else EditorUtility.SetDirty(b);
            AssetDatabase.SaveAssets();
            Bank.Forget();
            return b;
        }
    }
}
