using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind.EditorTools
{
    /// <summary>Builds the whole Stillwind scene from generated files. Running it again gives the same scene, so nothing in it needs hand editing.</summary>
    public static class WorldBuilder
    {
        public const string ScenePath = "Assets/Scenes/Stillwind.unity", Dressing = "Assets/Art/World/dressing.json";

        [Serializable] public class Prop { public string n, id, use; public float x, y, z, r, s = 1f, tilt, roll; public bool abs; }
        [Serializable] class Dress { public Prop[] props; public IslandImporter.Item[] plants; }

        static readonly Dictionary<string, GameObject> s_Models = new Dictionary<string, GameObject>();
        static readonly List<string> s_Missing = new List<string>();
        /// <summary>Models and classes the last scene should have had. Not empty: do not ship it.</summary>
        public static string[] Missing => s_Missing.Distinct().ToArray();

        /// <summary>Step 1: materials, island data, bank and render settings. Needs all pictures and models imported.</summary>
        public static string Assets(bool residentDrawer = true)
        {
            AssetDatabase.Refresh(); // a model that has changed on the disk has to be read again first, or its new slots stay without a material
            var models = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Models" }).Select(AssetDatabase.GUIDToAssetPath).Distinct().ToArray();
            var slots = new HashSet<string>();
            foreach (var m in models) slots.UnionWith(MaterialLibrary.Slots(m));
            var library = MaterialLibrary.Build(slots);
            int linked = MaterialLibrary.Link(models, library);
            var island = IslandImporter.Build();
            BankBuilder.Build(island);
            PipelineSetup.Build(residentDrawer);
            UiSetup.Build();
            Whole.Check(IslandImporter.Baked, "Assets/Art/Materials", BankBuilder.Path);
            return $"{models.Length} models, {library.Count} materials, {linked} models linked, island and bank built.";
        }

        /// <summary>Step 2: the scene itself.</summary>
        public static string Scene()
        {
            s_Models.Clear(); s_Missing.Clear();
            var island = AssetDatabase.LoadAssetAtPath<IslandData>(IslandImporter.Baked + "/Island.asset");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Bank.Forget(); // a new scene unloads assets that only static fields still hold
            island = AssetDatabase.LoadAssetAtPath<IslandData>(IslandImporter.Baked + "/Island.asset");
            s_Models.Clear();
            foreach (var g in AssetDatabase.LoadAssetAtPath<BankAsset>(BankBuilder.Path).models) if (g != null) s_Models[g.name] = g;
            var world = Group("World", null);
            world.AddComponent<WorldGlobals>().Use(island);
            world.AddComponent<TrampleMap>();
            world.AddComponent<GrassSystem>();
            Group("Effects", null).AddComponent<FxSystem>();
            Island.Bind(island);

            TerrainBuilder.Build(island, null);
            var nature = Group("Nature", null).AddComponent<Scatter>();
            nature.gameObject.SetActive(false);
            nature.data = ScatterAsset();
            nature.gameObject.SetActive(true);

            var sun = Group("Sun", null).AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.intensity = 1.5f; sun.color = new Color(1f, 0.95f, 0.86f);
            sun.transform.rotation = Quaternion.Euler(48f, 140f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Trilight;

            var grade = Group("Colour grading", null).AddComponent<Volume>();
            grade.isGlobal = true;
            grade.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PipelineSetup.Profile);

            var cam = Group("Main Camera", null);
            cam.tag = "MainCamera";
            var c = cam.AddComponent<Camera>();
            c.nearClipPlane = 0.12f; c.farClipPlane = 3200f; c.fieldOfView = 52f; c.allowMSAA = true;
            var extra = c.GetUniversalAdditionalCameraData();
            extra.renderPostProcessing = true; extra.antialiasing = AntialiasingMode.None; extra.dithering = true;
            cam.AddComponent<AudioListener>();
            cam.transform.SetPositionAndRotation(new Vector3(6f, 9f, -292f), Quaternion.Euler(6f, -4f, 0f));

            int props = Place();
            var stone = GameObject.Find("Sky/floating rock");
            if (stone != null) stone.transform.parent.gameObject.AddComponent<SkyRocks>();
            Systems(cam);
            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            Whole.Check(ScenePath);
            var list = EditorBuildSettings.scenes.ToList();
            list.RemoveAll(s => s.path == ScenePath);
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            if (s_Missing.Count > 0) Debug.LogError("The Stillwind scene is not complete. Missing: " + string.Join(", ", Missing));
            return $"Scene saved: {props} props, {nature.data.items.Length} scattered items ({s_Cleared.Count} cleared), {scene.rootCount} roots." + (s_Missing.Count > 0 ? " Missing: " + string.Join(", ", s_Missing.Distinct()) : "");
        }

        static GameObject Group(string name, Transform parent)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g;
        }

        static ScatterData ScatterAsset()
        {
            string path = IslandImporter.Baked + "/Scatter.asset";
            var d = AssetDatabase.LoadAssetAtPath<ScatterData>(path);
            if (d == null) { d = ScriptableObject.CreateInstance<ScatterData>(); AssetDatabase.CreateAsset(d, path); }
            var names = new List<string>();
            var items = new List<ScatterData.Item>();
            var dress = File.Exists(Dressing) ? JsonUtility.FromJson<Dress>(File.ReadAllText(Dressing)) : new Dress { props = new Prop[0], plants = new IslandImporter.Item[0] };
            var plots = Plots(dress.props);
            s_Cleared.Clear();
            foreach (var i in IslandImporter.Items().Concat(dress.plants))
            {
                if (!s_Models.ContainsKey(i.n)) { s_Missing.Add(i.n); continue; }
                if (Occupied(i, plots)) continue;
                int k = names.IndexOf(i.n);
                if (k < 0) { k = names.Count; names.Add(i.n); }
                items.Add(new ScatterData.Item { model = (short)k, position = new Vector3(i.x, i.y, i.z), yaw = i.r, scale = i.s, tilt = i.t });
            }
            d.models = names.Select(n => s_Models[n]).ToArray();
            d.items = items.ToArray();
            EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssets();
            return d;
        }

        // ---------------------------------------------------------------- nothing grows through a house or a swing
        struct Plot { public string Name; public Vector3 At; public Quaternion Turn; public Bounds Box; }
        static readonly List<string> s_Cleared = new List<string>();
        /// <summary>What was left out of the forest because something built stands there.</summary>
        public static string Cleared => $"{s_Cleared.Count}: {string.Join(", ", s_Cleared)}";

        static List<Plot> Plots(Prop[] props)
        {
            var all = new List<Plot>();
            string[] open = { "fence", "stone_wall", "bunting", "bridge", "pier", "stairs", "heart_", "whale", "floating", "sea_", "wind_compass", "hot_spring", "waterfall", "dam", "path", "lily", "gate_arch" };
            foreach (var p in props)
            {
                if (string.IsNullOrEmpty(p.n) || open.Any(o => p.n.StartsWith(o)) || !s_Models.TryGetValue(p.n, out var model)) continue;
                Bounds box = Box(model);
                float s = p.s <= 0f ? 1f : p.s;
                box = new Bounds(box.center * s, box.size * s);
                if (p.n == "swing") box.Expand(new Vector3(0.6f, 0f, 3.4f)); // it goes to and fro
                if (p.n == "bench" || p.n == "telescope" || p.n == "log_seat") { box.Encapsulate(new Vector3(0f, 0.5f, 2.2f)); } // legs, and something to look at
                all.Add(new Plot { Name = p.n, At = new Vector3(p.x, p.abs ? p.y : Island.Height(p.x, p.z) + p.y, p.z), Turn = Quaternion.Inverse(Quaternion.Euler(0f, p.r, 0f)), Box = box });
            }
            return all;
        }

        static Bounds Box(GameObject model)
        {
            Bounds b = default;
            bool any = false;
            Matrix4x4 to = model.transform.worldToLocalMatrix;
            foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || f.name.StartsWith("col_")) continue;
                Matrix4x4 m = to * f.transform.localToWorldMatrix;
                Bounds l = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = m.MultiplyPoint3x4(l.center + Vector3.Scale(l.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (any) b.Encapsulate(c); else { b = new Bounds(c, Vector3.zero); any = true; }
                }
            }
            return b;
        }

        static readonly Dictionary<string, float> s_Wide = new Dictionary<string, float>();

        static bool Occupied(IslandImporter.Item i, List<Plot> plots)
        {
            // a trunk needs an arm's length, a rock its own width, a fern only must not stand on the floor boards
            float own;
            if (i.n.StartsWith("tree_")) own = 0.75f;
            else if (i.n.StartsWith("lily") || i.n.StartsWith("cliff")) return false;
            else
            {
                if (!s_Wide.TryGetValue(i.n, out own)) { Bounds b = Box(s_Models[i.n]); s_Wide[i.n] = own = b.size.y < 0.7f ? 0.05f : Mathf.Min(b.extents.x, b.extents.z) * 0.7f; }
                if (own > 0.06f) own *= i.s;
            }
            var at = new Vector3(i.x, i.y, i.z);
            foreach (var p in plots)
            {
                Vector3 d = at - p.At;
                if (d.sqrMagnitude > 400f || Mathf.Abs(d.y) > 4f) continue;
                d = p.Turn * d;
                if (Mathf.Abs(d.x - p.Box.center.x) > p.Box.extents.x + own || Mathf.Abs(d.z - p.Box.center.z) > p.Box.extents.z + own) continue;
                s_Cleared.Add($"{i.n} at {p.Name}");
                return true;
            }
            return false;
        }

        // Everything placed by design: houses, furniture, lanterns, landmarks. Positions come from tools/world/dress_island.py.
        static int Place()
        {
            if (!File.Exists(Dressing)) return 0;
            var props = JsonUtility.FromJson<Dress>(File.ReadAllText(Dressing)).props;
            var groups = new Dictionary<string, Transform>();
            int n = 0;
            foreach (var p in props)
            {
                // "Village/bench" hangs in a group, "Mountain/snowman of snow/nose" in something that is one object made of several models
                string[] way = string.IsNullOrEmpty(p.id) ? new[] { "Props", p.n } : p.id.Split('/');
                float y = p.abs ? p.y : Island.Height(p.x, p.z) + p.y;
                Transform parent = null;
                string path = "";
                for (int k = 0; k < Mathf.Max(1, way.Length - 1); k++)
                {
                    path += "/" + way[k];
                    if (!groups.TryGetValue(path, out Transform next))
                    {
                        groups[path] = next = Group(way[k], parent).transform;
                        if (k > 0) next.position = new Vector3(p.x, y, p.z);
                    }
                    parent = next;
                }
                GameObject g;
                if (string.IsNullOrEmpty(p.n)) g = Group("spot", parent); // a place with behaviour but no model of its own
                else if (s_Models.TryGetValue(p.n, out var model)) g = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
                else { s_Missing.Add(p.n); continue; }
                g.name = way.Length > 1 ? way[way.Length - 1] : p.n;
                g.transform.SetPositionAndRotation(new Vector3(p.x, y, p.z), Quaternion.Euler(p.tilt, p.r, p.roll));
                g.transform.localScale = Vector3.one * (p.s <= 0f ? 1f : p.s);
                PropKinds.Finish(g, p);
                n++;
            }
            return n;
        }

        static void Systems(GameObject cam)
        {
            foreach (string s in new[] { "SkySystem", "WaterSystem", "WildlifeSystem", "VillagerSystem", "PlayerActor", "Interactor", "PlaceWatcher", "WakeZones", "SkyWhale", "UiRoot" }) Add(Group(s, null), s);
            GameObject.Find("PlayerActor").transform.position = new Vector3(6f, 1.36f, -262f); // the pier, when no journey says otherwise
            Add(cam, "AudioDirector");
        }

        /// <summary>Adds a component by class name. Says so when it does not exist yet.</summary>
        public static Component Add(GameObject g, string type)
        {
            var t = Type.GetType($"Stillwind.{type}, Game.Stillwind");
            if (t == null) { s_Missing.Add($"class {type}"); return null; }
            return g.GetComponent(t) != null ? g.GetComponent(t) : g.AddComponent(t);
        }
    }
}
