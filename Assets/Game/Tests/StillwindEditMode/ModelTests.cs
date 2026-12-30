using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Stillwind
{
    public sealed class ModelTests
    {
        internal static Dictionary<string, string[]> Contracts()
        {
            var table = new Dictionary<string, string[]>();
            void Add(string models, string children)
            {
                foreach (string model in models.Split(' ')) table.Add(model, children.Split(' '));
            }
            Add("house_a house_b house_c house_d", "door");
            Add("watermill", "door wheel");
            Add("well", "crank bucket");
            Add("windmill", "sails brake_lever");
            Add("lighthouse", "lamp ignite");
            Add("sluice", "gate shaft");
            Add("capstan", "wheel");
            Add("bell_shrine", "bell striker");
            Add("wind_compass", "arrow petal_1 petal_2 petal_3 petal_4 petal_5 petal_6");
            Add("chime_stone_a chime_stone_b chime_stone_c chime_stone_d chime_stone_e", "rune");
            Add("rowboat", "oar_l oar_r water_lid");
            Add("sailboat", "water_lid");
            Add("wind_chime", "tube_1 tube_2 tube_3 tube_4 tube_5");
            Add("marimba", "bar_1 bar_2 bar_3 bar_4 bar_5 bar_6 bar_7 bar_8");
            Add("pinwheel pinwheel_big", "rotor");
            Add("lantern_post", "lamp");
            Add("swing", "seat");
            Add("chest", "lid");
            Add("dolphin", "body head tail_1 tail_2 tail_3 fluke flip_l flip_r");
            Add("explorer_f explorer_m villager_elder villager_fisher villager_painter villager_miller " +
                "villager_keeper villager_musician villager_kid", "root face head hips spine chest neck shoulder_l arm_l forearm_l hand_l " +
                "shoulder_r arm_r forearm_r hand_r thigh_l shin_l foot_l toe_l thigh_r shin_r foot_r toe_r");
            return table;
        }

        [Test]
        public void ImportedModelsHaveUsableMeshesMaterialsAndNamedParts()
        {
            Assert.IsNotNull(Bank.Asset, "Build the Stillwind Bank before checking models.");
            var table = Contracts();
            var errors = new List<string>();
            var shaders = new HashSet<Shader>(Bank.Asset.shaders.Where(s => s != null && s.name.StartsWith("Stillwind/", StringComparison.Ordinal)));
            var models = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Models" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .Concat(Bank.Asset.models).Distinct();
            foreach (var model in models)
            {
                if (model == null) continue;
                string path = AssetDatabase.GetAssetPath(model);
                if (table.TryGetValue(model.name, out var children))
                    foreach (string name in children)
                        if (Bank.Child(model.transform, name) == null) errors.Add($"{path}: restore child '{name}' at its pivot.");

                long triangles = 0;
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true)) Count(filter.sharedMesh);
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Count(skin.sharedMesh);
                void Count(Mesh mesh)
                {
                    if (mesh == null) { errors.Add($"{path}: assign the missing shared mesh."); return; }
                    for (int i = 0; i < mesh.subMeshCount; i++)
                        if (mesh.GetTopology(i) == MeshTopology.Triangles) triangles += mesh.GetIndexCount(i) / 3;
                }
                int limit = TriangleLimit(path, model.name);
                if (triangles == 0) errors.Add($"{path}: export a MeshFilter or SkinnedMeshRenderer with triangles.");
                if (triangles > limit) errors.Add($"{path}: reduce {triangles} triangles to {limit} or fewer.");
                var renderers = model.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) errors.Add($"{path}: export a visible renderer.");
                foreach (var renderer in renderers)
                {
                    var materials = renderer.sharedMaterials;
                    if (materials.Length == 0 || materials.Any(m => m == null || m.shader == null || !shaders.Contains(m.shader)))
                        errors.Add($"{path}/{renderer.name}: remap all material slots to Stillwind shaders listed in Bank.");
                }
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        // Allow some room above the art guide for bevels and moving parts.
        static int TriangleLimit(string path, string model)
        {
            if (model == "whale" || model == "heart_tree") return 32000;
            if (model == "lighthouse" || model == "windmill" || model == "watermill" || path.Contains("/Landmarks/")) return 24000;
            if (path.Contains("/Buildings/")) return 14000;
            if (path.Contains("/Characters/") || path.Contains("/People/")) return 11000;
            if (path.Contains("/Animals/")) return 6500;
            if (path.Contains("/Trees/")) return 12000;
            if (model == "sailboat" || model.StartsWith("sea_")) return 9000; // a handful, seen from far away
            return 5000;
        }
    }
}
