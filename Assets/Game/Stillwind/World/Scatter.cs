using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Puts the scattered nature into the scene when it loads, so the scene file stays small.
    /// Trunks and rocks get simple colliders, everything else can be walked through.</summary>
    [ExecuteAlways, DefaultExecutionOrder(-140)]
    public sealed class Scatter : MonoBehaviour
    {
        public ScatterData data;
        /// <summary>Trees by position (w = height), and what they are: 0 leafy, 1 apple, 2 cherry, 3 pine, 4 palm.</summary>
        public static readonly List<Vector4> Trees = new List<Vector4>();
        public static readonly List<int> TreeKinds = new List<int>();
        /// <summary>Bushes and ferns that rustle when someone runs through them.</summary>
        public static readonly List<Vector3> Bushes = new List<Vector3>();
        Transform m_Root;

        void OnEnable()
        {
            Trees.Clear(); TreeKinds.Clear(); Bushes.Clear();
            if (Application.isPlaying) { ShakeTree.Trees.Clear(); ShakeTree.Kinds.Clear(); } // a scene loaded again brings its own
            if (data == null || data.items == null) return;
            var root = new GameObject("Scattered nature") { hideFlags = HideFlags.DontSave };
            root.SetActive(false);
            m_Root = root.transform;
            m_Root.SetParent(transform, false);
            var toadstools = Application.isPlaying ? root.AddComponent<Toadstools>() : null;
            int n = data.models.Length;
            var kind = new int[n]; var height = new float[n]; var mesh = new Mesh[n]; var radius = new float[n]; var single = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (data.models[i] == null) { kind[i] = -9; continue; }
                kind[i] = Kind(data.models[i].name);
                var f = data.models[i].GetComponentInChildren<MeshFilter>();
                mesh[i] = f != null ? f.sharedMesh : null;
                height[i] = mesh[i] != null ? mesh[i].bounds.size.y : 1f;
                single[i] = data.models[i].GetComponent<LODGroup>() == null;
                radius[i] = kind[i] == 3 ? 0.30f : kind[i] == 4 ? 0.24f : Mathf.Clamp(height[i] * 0.045f, 0.18f, 0.7f);
            }
            foreach (var it in data.items)
            {
                int k = kind[it.model];
                if (k == -9) continue;
                var rot = Quaternion.Euler(0f, it.yaw, 0f) * Quaternion.Euler(it.tilt, 0f, 0f);
                var g = Instantiate(data.models[it.model], it.position, rot, m_Root);
                g.transform.localScale = Vector3.one * it.scale;
                g.hideFlags = HideFlags.DontSave;
                if (single[it.model]) Vanish(g);
                if (k >= 0)
                {
                    Trees.Add(new Vector4(it.position.x, it.position.y, it.position.z, height[it.model] * it.scale));
                    TreeKinds.Add(k);
                    if (!Application.isPlaying) continue;
                    ShakeTree.Trees.Add(Trees[Trees.Count - 1]); ShakeTree.Kinds.Add(k);
                    var c = g.AddComponent<CapsuleCollider>();
                    c.radius = radius[it.model]; c.height = Mathf.Min(height[it.model] * 0.7f, 6f); c.center = new Vector3(0f, c.height * 0.5f - 0.3f, 0f);
                }
                else if (k == -1) Bushes.Add(it.position);
                else if (k == -4) toadstools?.Plant(g.transform, it.scale);
                else if (k == -2 && Application.isPlaying && mesh[it.model] != null)
                {
                    if (data.models[it.model].name == "fallen_log") // the stubs of its branches held whoever ran along beside it
                    {
                        var trunk = g.AddComponent<CapsuleCollider>();
                        trunk.direction = 0; trunk.radius = 0.39f; trunk.height = 4.3f; trunk.center = new Vector3(0f, 0.35f, 0f);
                        continue;
                    }
                    var c = g.AddComponent<MeshCollider>();
                    c.sharedMesh = mesh[it.model];
                }
            }
            Levels.Know(root);
            root.SetActive(true);
        }

        // A mushroom or a shell is not worth drawing once it is a few dots high.
        static void Vanish(GameObject g)
        {
            var group = g.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.SetLODs(new[] { new LOD(0.0075f, g.GetComponentsInChildren<Renderer>()) { fadeTransitionWidth = Levels.Fade(1f, 0.0075f) } });
            group.RecalculateBounds();
        }

        void OnDisable()
        {
            if (m_Root == null) return;
            if (Application.isPlaying) Destroy(m_Root.gameObject); else DestroyImmediate(m_Root.gameObject);
        }

        // 0..4 trees, -1 bushes and ferns, -2 solid rocks, -3 small things without a collider, -4 the red mushrooms among them
        static int Kind(string n)
        {
            if (n.StartsWith("tree_apple")) return 1;
            if (n.StartsWith("tree_cherry")) return 2;
            if (n.StartsWith("tree_pine")) return 3;
            if (n.StartsWith("tree_palm")) return 4;
            if (n.StartsWith("tree_")) return 0;
            if (n.StartsWith("bush_") || n.StartsWith("fern_")) return -1;
            if (n.StartsWith("rock_") || n.StartsWith("boulder_") || n.StartsWith("cliff_") || n.StartsWith("sea_") || n == "stump" || n == "fallen_log" || n.StartsWith("driftwood")) return -2;
            return n == "mushroom_a" ? -4 : -3;
        }
    }
}
