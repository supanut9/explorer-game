using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Stillwind
{
    [Serializable]
    sealed class Dressing
    {
        [Serializable] public class Item
        {
            public string n, id, use;
            public float x, y, z, s, r, tilt, roll, t;
            public bool abs;
        }

        public Item[] props, plants;

        public static Dressing Read()
        {
            const string path = "Assets/Art/World/dressing.json";
            Assert.IsTrue(File.Exists(path), "Run tools/world/dress_island.py to generate " + path);
            var data = JsonUtility.FromJson<Dressing>(File.ReadAllText(path));
            Assert.IsNotNull(data, "Repair the JSON in " + path);
            Assert.That(data.props, Is.Not.Null.And.Not.Empty, "Export props to " + path);
            Assert.That(data.plants, Is.Not.Null.And.Not.Empty, "Export plants to " + path);
            return data;
        }
    }

    public sealed class WorldTests
    {
        IslandData previous;
        float fill, strength;
        Vector2 scroll;

        [SetUp]
        public void RememberWorld()
        {
            previous = Island.Data;
            fill = Island.RiverFill;
            strength = Wind.Strength;
            scroll = Wind.Scroll;
        }

        [TearDown]
        public void RestoreWorld()
        {
            Island.Bind(previous);
            if (previous == null) Wind.Bind(null);
            Island.RiverFill = fill;
            Wind.Strength = strength;
            Wind.Scroll = scroll;
        }

        [Test]
        public void DressingHasValidNamesTransformsAndComponents()
        {
            var dressing = Dressing.Read();
            Assert.IsTrue(Bank.Asset != null && Bank.Asset.island != null, "Build Bank with the island before checking dressing.");
            Island.Bind(Bank.Asset.island);
            Island.RiverFill = 1f;
            var types = new HashSet<string>(typeof(Island).Assembly.GetTypes()
                .Where(t => t.Namespace == "Stillwind" && !t.IsAbstract && typeof(MonoBehaviour).IsAssignableFrom(t))
                .Select(t => t.Name));
            var wet = new HashSet<string> { "sea_stack_a", "sea_stack_b", "sea_arch", "sluice", "hot_spring",
                "pier_straight", "pier_end", "rowboat", "sailboat", "buoy", "stepping_stone", "bridge_stone", "bridge_wood" };
            var errors = new List<string>();
            for (int i = 0; i < dressing.props.Length; i++) Check(dressing.props[i], false, i);
            for (int i = 0; i < dressing.plants.Length; i++) Check(dressing.plants[i], true, i);
            Assert.IsEmpty(errors, "Fix dressing.json in tools/world/dress_island.py:\n" + string.Join("\n", errors));

            void Check(Dressing.Item p, bool plant, int index)
            {
                string key = (plant ? "plants" : "props") + $"[{index}]";
                if (p == null) { errors.Add(key + " is null."); return; }
                key += $" '{p.id}' ({p.n})";
                if (!plant)
                {
                    var parts = (p.id ?? "").Split('/');
                    if (parts.Length < 2 || parts.Length > 3 || parts.Any(string.IsNullOrWhiteSpace)) errors.Add(key + " needs a Group/Name or a Group/Whole/Part id.");
                    foreach (string use in (p.use ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                        if (use != "Still" && !types.Contains(use)) errors.Add($"{key} needs Stillwind.{use} in Game.Stillwind.");
                }
                if (string.IsNullOrWhiteSpace(p.n) && (plant || string.IsNullOrWhiteSpace(p.use) || p.use == "Still"))
                    errors.Add(key + " needs a model or a behaviour.");
                float half = Island.Data.size * 0.5f;
                if (!(Mathf.Abs(p.x) < half && Mathf.Abs(p.z) < half && p.s > 0f && float.IsFinite(p.s)
                    && float.IsFinite(p.y) && float.IsFinite(p.r) && float.IsFinite(p.tilt) && float.IsFinite(p.roll) && float.IsFinite(p.t)))
                {
                    errors.Add(key + " needs finite coordinates and angles, positive scale and a position on the map.");
                    return;
                }
                float y = plant || p.abs ? p.y : Island.Height(p.x, p.z) + p.y;
                float water = Island.WaterLevel(p.x, p.z, out var kind);
                if (!(y >= Island.Data.baseY && y <= Island.Data.baseY + Island.Data.heightRange))
                    errors.Add($"{key} has height {y} outside the island height range.");
                if (y < Mathf.Max(0f, water) && !wet.Contains(p.n))
                    errors.Add($"{key} at ({p.x},{y},{p.z}) is below {kind} level {Mathf.Max(0f, water)}.");
            }
        }

        /// <summary>Tam spent every evening on thin air: the bench stood four metres further on than the book said.</summary>
        [Test]
        public void EverySeatInTheBookStandsOnTheIsland()
        {
            var seats = Dressing.Read().props.Where(p => p.n == "bench" || p.n == "stool" || p.n == "log_seat").ToArray();
            var bad = new List<string>();
            int looked = 0;
            foreach (Neighbour who in Enum.GetValues(typeof(Neighbour)))
                foreach (Stop stop in VillagerBook.For(who).Day)
                {
                    bool wide = stop.Act == Activity.Bench || stop.Act == Activity.Log;
                    if (!wide && stop.Act != Activity.Fish && stop.Act != Activity.Paint && stop.Act != Activity.Pan) continue;
                    looked++;
                    Dressing.Item seat = seats.OrderBy(p => (p.x - stop.X) * (p.x - stop.X) + (p.z - stop.Z) * (p.z - stop.Z)).First();
                    float r = seat.r * Mathf.Deg2Rad, x = stop.X - seat.x, z = stop.Z - seat.z;
                    float along = x * Mathf.Cos(r) - z * Mathf.Sin(r), across = x * Mathf.Sin(r) + z * Mathf.Cos(r);
                    if (Mathf.Abs(along) > (wide ? 0.65f : 0.12f) || Mathf.Abs(across) > 0.12f)
                        bad.Add($"{who} at {stop.Hour:F1} h ({stop.Act}): the nearest {seat.n} is {new Vector2(x, z).magnitude:F1} m away, at ({seat.x}, {seat.z})");
                    else if (wide && Mathf.Abs(Mathf.DeltaAngle(stop.Yaw, seat.r)) > 20f)
                        bad.Add($"{who} at {stop.Hour:F1} h ({stop.Act}) looks {Mathf.DeltaAngle(stop.Yaw, seat.r):F0} degrees past the {seat.n}");
                }
            Assert.That(looked, Is.GreaterThan(7), "Nobody sits down any more. Then this test looks at nothing.");
            Assert.That(bad, Is.Empty, "Move these stops in VillagerBook, or the seats in dress_island.py:\n" + string.Join("\n", bad));
        }

        [Test]
        public void StillwindSceneHasCameraSunIslandAndCompleteObjects()
        {
            const string path = "Assets/Scenes/Stillwind.unity";
            Assert.IsTrue(File.Exists(path), "Build the missing scene " + path);
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (!opened && scene.isDirty) Assert.Inconclusive("Stillwind has unsaved edits. Check the saved scene after closing it.");
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var errors = new List<string>();
                int cameras = 0, suns = 0, worlds = 0;
                var components = new List<Component>();
                foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    t.GetComponents(components);
                    foreach (var c in components)
                    {
                        if (c == null) errors.Add($"Restore the missing script on {Location(t)}.");
                        else if (c is Camera camera && camera.CompareTag("MainCamera"))
                        {
                            cameras++;
                            if (!camera.isActiveAndEnabled) errors.Add($"Enable the main camera on {Location(t)}.");
                        }
                        else if (c is Light light && light.type == LightType.Directional)
                        {
                            suns++;
                            if (!light.isActiveAndEnabled) errors.Add($"Enable the sun on {Location(t)}.");
                        }
                        else if (c is WorldGlobals world)
                        {
                            worlds++;
                            if (world.island == null) errors.Add($"Assign WorldGlobals.island on {Location(t)}.");
                        }
                        else if (c is Renderer renderer)
                        {
                            var materials = renderer.sharedMaterials;
                            if (materials.Length == 0 || materials.Any(m => m == null))
                                errors.Add($"Fill every renderer material slot on {Location(t)}.");
                        }
                    }
                }
                if (cameras != 1) errors.Add($"Expected one active MainCamera, found {cameras}.");
                if (suns != 1) errors.Add($"Expected one active directional sun, found {suns}.");
                if (worlds != 1) errors.Add($"Expected one WorldGlobals with island assigned, found {worlds}.");
                Assert.IsEmpty(errors, path + "\n" + string.Join("\n", errors));
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static string Location(Transform t)
        {
            string path = t.name;
            while ((t = t.parent) != null) path = t.name + "/" + path;
            return path;
        }
    }
}
