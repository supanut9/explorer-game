using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    public static class Bank
    {
        static BankAsset s_Asset;
        static Dictionary<string, GameObject> s_Models;
        static Dictionary<string, Material> s_Materials;
        static Dictionary<string, Texture> s_Textures;
        static Dictionary<string, AudioClip[]> s_Clips;

        public static BankAsset Asset
        {
            get
            {
                if (s_Asset == null) { s_Asset = Resources.Load<BankAsset>("Stillwind/Bank"); s_Models = null; s_Clips = null; s_Materials = null; s_Textures = null; }
                return s_Asset;
            }
        }

        public static void Forget() => s_Asset = null;

        static Dictionary<string, T> Index<T>(List<T> list) where T : UnityEngine.Object
        {
            var d = new Dictionary<string, T>(list.Count);
            foreach (var o in list) if (o != null) d[o.name] = o;
            return d;
        }

        /// <summary>The imported model prefab, or null (with a warning) when it does not exist.</summary>
        public static GameObject Model(string name)
        {
            if (Asset == null) return null;
            s_Models ??= Index(s_Asset.models);
            if (s_Models.TryGetValue(name, out var g)) return g;
            Debug.LogWarning($"No model called '{name}'.");
            return null;
        }

        public static GameObject Spawn(string name, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            var m = Model(name);
            if (m == null) return null;
            var g = UnityEngine.Object.Instantiate(m, position, rotation, parent);
            g.name = name;
            return g;
        }

        public static Material Material(string name)
        {
            if (Asset == null) return null;
            s_Materials ??= Index(s_Asset.materials);
            return s_Materials.TryGetValue(name, out var m) ? m : null;
        }

        /// <summary>Textures by file name without extension, for example "spark" or "wind_gust".</summary>
        public static Texture Texture(string name)
        {
            if (Asset == null) return null;
            s_Textures ??= Index(s_Asset.textures);
            return s_Textures.TryGetValue(name, out var t) || s_Textures.TryGetValue(name + "_a", out t) ? t : null;
        }

        /// <summary>Shader by its full name, for example "Stillwind/Prop". Listed here so builds include it.</summary>
        public static Shader Shader(string name)
        {
            if (Asset != null) foreach (var s in s_Asset.shaders) if (s != null && s.name == name) return s;
            return UnityEngine.Shader.Find(name);
        }

        public static ComputeShader Compute(string name)
        {
            if (Asset != null) foreach (var c in s_Asset.computes) if (c != null && c.name == name) return c;
            return null;
        }

        /// <summary>"foot_grass" returns foot_grass_1.._5; an exact name returns that single clip.</summary>
        public static AudioClip[] Clips(string name)
        {
            if (Asset == null) return Array.Empty<AudioClip>();
            if (s_Clips == null)
            {
                var g = new Dictionary<string, List<AudioClip>>();
                foreach (var c in s_Asset.clips)
                {
                    if (c == null) continue;
                    Put(g, c.name, c);
                    int cut = c.name.LastIndexOf('_');
                    if (cut > 0 && int.TryParse(c.name.Substring(cut + 1), out _)) Put(g, c.name.Substring(0, cut), c);
                }
                s_Clips = new Dictionary<string, AudioClip[]>();
                foreach (var kv in g) s_Clips[kv.Key] = kv.Value.ToArray();
            }
            return s_Clips.TryGetValue(name, out var a) ? a : Array.Empty<AudioClip>();
        }

        static void Put(Dictionary<string, List<AudioClip>> g, string k, AudioClip c)
        {
            if (!g.TryGetValue(k, out var l)) g[k] = l = new List<AudioClip>();
            l.Add(c);
        }

        /// <summary>Finds a child anywhere below a model by exact name.</summary>
        public static Transform Child(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = Child(root.GetChild(i), name);
                if (c != null) return c;
            }
            return null;
        }
    }
}
