using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind.EditorTools
{
    /// <summary>Counts triangles, to see where the time of the graphics chip goes.</summary>
    public static class Census
    {
        /// <summary>Every scattered kind: how many there are, and the triangles and switch distances of its levels of detail.</summary>
        public static string Plants()
        {
            var data = Object.FindAnyObjectByType<Scatter>().data;
            var s = new StringBuilder();
            for (int k = 0; k < data.models.Length; k++)
            {
                var m = data.models[k];
                int n = data.items.Count(i => i.model == k);
                var g = m.GetComponent<LODGroup>();
                if (g == null) { s.AppendLine($"{m.name,-16} x{n,4}  one level, {Triangles(m.GetComponentsInChildren<Renderer>())} triangles"); continue; }
                s.Append($"{m.name,-16} x{n,4}  size {g.size,5:F1}  ");
                foreach (var l in g.GetLODs()) s.Append($"{Triangles(l.renderers)} until {l.screenRelativeTransitionHeight * 100f:F1} %{(l.renderers.Any(r => r != null && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) ? "" : " no shadow")}; ");
                s.AppendLine();
            }
            return s.ToString();
        }

        static int Triangles(IEnumerable<Renderer> all)
        {
            long n = 0;
            foreach (var r in all)
            {
                if (r == null || !r.enabled) continue;
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null || r.name.StartsWith("col_")) continue;
                for (int i = 0; i < f.sharedMesh.subMeshCount; i++) n += f.sharedMesh.GetIndexCount(i) / 3;
            }
            return (int)n;
        }

        /// <summary>What a camera at this place sees: triangles by kind of thing, with the level of detail each one has at that distance.</summary>
        public static string Seen(float x, float z, float yaw, float up = 1.8f, float fov = 52f, float aspect = 1.6f, int most = 22)
        {
            var go = new GameObject("census") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = fov; cam.aspect = aspect; cam.farClipPlane = 3200f;
            go.transform.SetPositionAndRotation(new Vector3(x, Mathf.Max(Island.Height(x, z), 1.36f) + up, z), Quaternion.Euler(8f, yaw, 0f));
            Vector3 at0 = go.transform.position;
            int casters = 0;
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            var by = new Dictionary<string, (int n, long tris, float near)>();
            var inside = new HashSet<Renderer>();
            var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects(); // finds the scattered plants too, which are not saved with the scene
            foreach (var g in roots.SelectMany(o => o.GetComponentsInChildren<LODGroup>()))
            {
                var lods = g.GetLODs();
                foreach (var l in lods) foreach (var r in l.renderers) if (r != null) inside.Add(r);
                float d = Vector3.Distance(g.transform.TransformPoint(g.localReferencePoint), go.transform.position);
                float size = g.size * Mathf.Abs(g.transform.lossyScale.y), high = size / (2f * d * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
                int at = System.Array.FindIndex(lods, l => high >= l.screenRelativeTransitionHeight);
                if (at < 0) continue;
                foreach (var r in lods[at].renderers)
                    if (r != null && GeometryUtility.TestPlanesAABB(planes, r.bounds)) Add($"{Name(g.gameObject)} level {at}", r, d);
            }
            foreach (var r in roots.SelectMany(o => o.GetComponentsInChildren<MeshRenderer>()))
                if (!inside.Contains(r) && r.enabled && GeometryUtility.TestPlanesAABB(planes, r.bounds)) Add(Name(r.transform.root == r.transform ? r.gameObject : r.transform.parent.gameObject) + " (one level)", r, Vector3.Distance(r.bounds.center, go.transform.position));
            void Add(string name, Renderer r, float d)
            {
                by.TryGetValue(name, out var v);
                if (v.n == 0) v.near = d;
                by[name] = (v.n + 1, v.tris + Triangles(new[] { r }), Mathf.Min(v.near, d));
            }
            Object.DestroyImmediate(go);
            foreach (var r in inside.Concat(roots.SelectMany(o => o.GetComponentsInChildren<MeshRenderer>())).Distinct())
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off && Vector3.Distance(r.bounds.center, at0) < 105f) { casters++; }
            var s = new StringBuilder($"{casters} pieces within 105 m can throw a shadow; {by.Values.Sum(v => v.tris) / 1000} thousand triangles in view, {by.Values.Sum(v => v.n)} pieces\n");
            foreach (var kv in by.OrderByDescending(kv => kv.Value.tris).Take(most)) s.AppendLine($"{kv.Value.tris / 1000,6} k  {kv.Value.n,4} x {kv.Key}, nearest {kv.Value.near:F0} m");
            return s.ToString();
        }

        /// <summary>The first group of levels whose name contains this: its size and switch distances.</summary>
        public static string Group(string part)
        {
            var g = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<LODGroup>()).FirstOrDefault(o => o.name.Contains(part));
            return g == null ? "none" : $"{g.name}: size {g.size}, scale {g.transform.lossyScale}, levels {string.Join("; ", g.GetLODs().Select(l => $"{l.renderers.Length} pieces, {Triangles(l.renderers)} triangles until {l.screenRelativeTransitionHeight:F3}"))}";
        }

        /// <summary>What Unity's own simplifier makes of these models: triangles of every level it would generate.</summary>
        public static string Simpler(string names)
        {
            var s = new StringBuilder();
            foreach (string n in names.Split(','))
            {
                string path = AssetDatabase.FindAssets(n + " t:Model", new[] { "Assets/Art/Models" }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => System.IO.Path.GetFileNameWithoutExtension(p) == n);
                if (path == null) { s.AppendLine(n + ": no such model"); continue; }
                foreach (var f in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>())
                {
                    var m = Object.Instantiate(f.sharedMesh);
                    MeshLodUtility.GenerateMeshLods(m, -1);
                    s.AppendLine($"{n}/{f.name}: {m.vertexCount} points, {m.subMeshCount} materials, levels {string.Join(" > ", Enumerable.Range(0, m.lodCount).Select(l => Enumerable.Range(0, m.subMeshCount).Sum(k => (long)m.GetLod(k, l).indexCount) / 3))}");
                    Object.DestroyImmediate(m);
                }
            }
            return s.ToString();
        }

        /// <summary>What each part of the picture costs in these views: best time of many pictures with one part left out, and the time that saves.</summary>
        public static string Costs(string views, string only = "")
        {
            var pipe = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var sun = RenderSettings.sun;
            var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
            var nature = roots.First(r => r.name == "Nature");
            var renderers = roots.SelectMany(o => o.GetComponentsInChildren<Renderer>()).ToArray();
            var cast = renderers.ToDictionary(r => r, r => r.shadowCastingMode);
            float far = pipe.shadowDistance, scale = pipe.renderScale, bias = QualitySettings.lodBias, simple = QualitySettings.meshLodThreshold;
            int msaa = pipe.msaaSampleCount, cascades = pipe.shadowCascadeCount;
            bool opaque = pipe.supportsCameraOpaqueTexture, hdr = pipe.supportsHDR;
            string[] built = { "Village", "Harbour", "Windmill", "Pasture", "Meadow", "Roads", "Camp", "Lake", "Beach", "Lighthouse", "Forest", "Ruins", "Cherry Grove", "Viewpoint", "Hot Spring", "Summit", "Mountain", "Sky", "Islet", "Sea" };
            void Root(string n, bool on) { foreach (var r in roots) if (r.name == n) r.SetActive(on); }
            void Cast(System.Predicate<Renderer> which, bool on) { foreach (var r in renderers) if (r != null && which(r)) r.shadowCastingMode = on ? cast[r] : ShadowCastingMode.Off; }
            bool Small(Renderer r) => r.transform.IsChildOf(nature.transform) && (r.name.StartsWith("fern") || r.name.StartsWith("bush") || r.name.StartsWith("mushroom") || r.name.StartsWith("shell") || r.name.StartsWith("lily") || r.name.StartsWith("star"));
            var grass = Object.FindAnyObjectByType<GrassSystem>();
            var parts = new (string name, System.Action off, System.Action on)[]
            {
                ("everything", () => { }, () => { }),
                ("simpler shapes earlier (4)", () => QualitySettings.meshLodThreshold = 4f, () => QualitySettings.meshLodThreshold = simple),
                ("70 % sharpness", () => pipe.renderScale = 0.7f, () => pipe.renderScale = scale),
                ("no smooth edges", () => pipe.msaaSampleCount = 1, () => pipe.msaaSampleCount = msaa),
                ("smooth edges x2", () => pipe.msaaSampleCount = 2, () => pipe.msaaSampleCount = msaa),
                ("no sun shadows", () => sun.shadows = LightShadows.None, () => sun.shadows = LightShadows.Soft),
                ("hard shadows", () => sun.shadows = LightShadows.Hard, () => sun.shadows = LightShadows.Soft),
                ("two shadow steps", () => pipe.shadowCascadeCount = 2, () => pipe.shadowCascadeCount = cascades),
                ("shadows to 60 m", () => pipe.shadowDistance = 60f, () => pipe.shadowDistance = far),
                ("no shadows of plants", () => Cast(r => r.transform.IsChildOf(nature.transform), false), () => Cast(r => r.transform.IsChildOf(nature.transform), true)),
                ("no shadows of small plants", () => Cast(Small, false), () => Cast(Small, true)),
                ("trees simpler (bias 0.7)", () => QualitySettings.lodBias = bias * 0.7f, () => QualitySettings.lodBias = bias),
                ("no contact shadows", () => { foreach (var f in pipe.rendererDataList[0].rendererFeatures) f.SetActive(false); }, () => { foreach (var f in pipe.rendererDataList[0].rendererFeatures) f.SetActive(true); }),
                ("no picture copy", () => pipe.supportsCameraOpaqueTexture = false, () => pipe.supportsCameraOpaqueTexture = opaque),
                ("no grass", () => grass.enabled = false, () => grass.enabled = true),
                ("no nature", () => Root("Nature", false), () => Root("Nature", true)),
                ("nothing built", () => { foreach (string b in built) Root(b, false); }, () => { foreach (string b in built) Root(b, true); }),
                ("no ground", () => Root("Ground", false), () => Root("Ground", true)),
                ("no water", () => Root("WaterSystem", false), () => Root("WaterSystem", true)),
                ("no sky", () => Root("SkySystem", false), () => Root("SkySystem", true)),
                ("everything again", () => { }, () => { }),
            };
            var s = new StringBuilder();
            foreach (string v in views.Split(','))
            {
                float all = 0f;
                s.AppendLine("== " + v);
                foreach (var (name, off, on) in parts)
                {
                    if (only.Length > 0 && name != "everything" && !only.Split(',').Any(name.Contains)) continue;
                    float ms, cpu;
                    try { off(); Read(Shots.Cost(v, 1440, 900, 26), out ms, out cpu); } finally { on(); }
                    if (name == "everything") all = ms;
                    s.AppendLine($"{name,-30} {ms,5:F1} ms, processor {cpu,4:F1}   {(name == "everything" ? "" : $"saves {all - ms,5:F1}")}");
                }
            }
            return s.ToString();
        }

        static void Read(string cost, out float best, out float cpu)
        {
            var m = System.Text.RegularExpressions.Regex.Match(cost, @"best\s+([\d.]+).*processor\s+([\d.]+)");
            best = float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            cpu = float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        static string Name(GameObject g) => System.Text.RegularExpressions.Regex.Replace(g.name, @"[ _]?\(?\d+\)?$", "");
    }
}
