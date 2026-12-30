using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Answers questions about the running world, for checks and debugging.</summary>
    public static class Probe
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, Any).GetValue(o);

        /// <summary>Makes the pictures that follow show what a see-through material reads in the depth picture: red where there is anything, green up to 60 m,
        /// blue up to 600 m. Water, mist and soft edges depend on it. Called once more it shows the world again.</summary>
        public static string Depth()
        {
            string known = $"scale of dynamic buffers {ScalableBufferManager.widthScaleFactor} x {ScalableBufferManager.heightScaleFactor}, depth can be resolved: {UnityEngine.Rendering.Universal.RenderingUtils.SupportsRenderTextureFormat(RenderTextureFormat.Depth)}";
            GameObject old = GameObject.Find("Depth sheet");
            if (old != null) { Object.DestroyImmediate(old); return "the world is shown again; " + known; }
            var go = new GameObject("Depth sheet") { hideFlags = HideFlags.DontSave };
            var mesh = new Mesh { vertices = new Vector3[3], bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f) };
            mesh.SetIndices(new[] { 0, 1, 2 }, MeshTopology.Triangles, 0, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Hidden/Stillwind/ShowDepth"));
            return "depth is shown; " + known;
        }

        /// <summary>Where water is drawn that the game does not know of, deep enough to swim in: there one would walk on the bottom.</summary>
        public static string Dry(float cell = 0.5f, float wrong = 0.3f)
        {
            var root = GameObject.Find("Water surfaces");
            if (root == null) return "no water";
            const float half = 380f;
            int n = Mathf.RoundToInt(half * 2f / cell);
            var drawn = new float[n * n];
            for (int i = 0; i < drawn.Length; i++) drawn[i] = -1000f;
            var names = new StringBuilder();
            foreach (var f in root.GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null || !f.sharedMesh.isReadable) { names.Append(f.name + " (unreadable) "); continue; }
                names.Append(f.name + " ");
                var v = f.sharedMesh.vertices;
                for (int i = 0; i < v.Length; i++) v[i] = f.transform.TransformPoint(v[i]);
                var t = f.sharedMesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                    if (Mathf.Abs(area) < 1e-5f) continue;
                    int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) + half) / cell)), x1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + half) / cell));
                    int z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) + half) / cell)), z1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + half) / cell));
                    for (int z = z0; z <= z1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float px = x * cell - half, pz = z * cell - half;
                            float u = ((b.x - px) * (c.z - pz) - (c.x - px) * (b.z - pz)) / area, w = ((c.x - px) * (a.z - pz) - (a.x - px) * (c.z - pz)) / area, q = 1f - u - w;
                            if (u < -0.001f || w < -0.001f || q < -0.001f) continue;
                            drawn[z * n + x] = Mathf.Max(drawn[z * n + x], u * a.y + w * b.y + q * c.y);
                        }
                }
            }
            // The lake: everywhere below its level that hangs together with the middle, down to the gate.
            if (Island.HasPlace("lake_centre") && Island.HasPlace("sluice"))
            {
                float level = Island.Data.lakeLevel, edge = Island.Place("sluice").z - 0.6f;
                Vector3 mid = Island.Place("lake_centre");
                var open = new System.Collections.Generic.Stack<int>();
                var seen = new System.Collections.Generic.HashSet<int>();
                int start = Mathf.RoundToInt((mid.z + half) / cell) * n + Mathf.RoundToInt((mid.x + half) / cell);
                open.Push(start); seen.Add(start);
                while (open.Count > 0 && seen.Count < 400000)
                {
                    int k = open.Pop(), x = k % n, z = k / n;
                    drawn[k] = Mathf.Max(drawn[k], level);
                    foreach (int j in new[] { k - 1, k + 1, k - n, k + n })
                    {
                        float px = j % n * cell - half, pz = j / n * cell - half;
                        if (pz < edge || Island.Height(px, pz) > level || !seen.Add(j)) continue;
                        open.Push(j);
                    }
                }
                names.Append($"lake {seen.Count * cell * cell:F0} m2 ");
            }
            int bad = 0, wet = 0;
            var places = new System.Collections.Generic.Dictionary<(int, int), (int count, float deep, string what)>();
            int air = 0;
            string thin = "";
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    float y = drawn[z * n + x];
                    if (y < -900f)
                    {
                        float ax = x * cell - half, az = z * cell - half, there = Island.WaterLevel(ax, az, out WaterKind only);
                        if (only != WaterKind.River && only != WaterKind.Lake || there - Island.Height(ax, az) < 0.86f) continue;
                        air++;
                        if (air % 25 == 1) thin += $" ({ax:F1}, {az:F1}) {only} {there:F1}, ground {Island.Height(ax, az):F1};";
                        continue;
                    }
                    float px = x * cell - half, pz = z * cell - half, land = Island.Height(px, pz);
                    if (y - land < 0.86f) continue;
                    wet++;
                    float known = Island.WaterLevel(px, pz, out WaterKind kind);
                    if (known > y - wrong) continue;
                    var feet = new Vector3(px, land + 0.05f, pz);
                    if (Physics.CheckCapsule(feet + Vector3.up * 0.65f, feet + Vector3.up * 1.2f, 0.24f, 1, QueryTriggerInteraction.Ignore)) continue; // inside of a stone
                    bad++;
                    var key = (Mathf.FloorToInt(px / 8f), Mathf.FloorToInt(pz / 8f));
                    places.TryGetValue(key, out var e);
                    places[key] = (e.count + 1, Mathf.Max(e.deep, y - land), $"({px:F1}, {pz:F1}) drawn at {y:F1}, known {kind} {known:F1}, ground {land:F1}");
                }
            return $"{names}: {wet} wet spots, {bad} of them unknown to the game; {air} spots where one swims in nothing:{thin}\n" + string.Join("\n", places.OrderByDescending(e => e.Value.count).Take(40).Select(e => $"{e.Value.count} spots, up to {e.Value.deep:F1} m deep, for example {e.Value.what}"));
        }

        /// <summary>A box five metres before the camera, alone in the world, and the depth sheet: is the box seen in the depth picture? shader: what the box is made of.</summary>
        public static string DepthOfABox(string shader = "Universal Render Pipeline/Lit", int samples = 4, int mode = 0, bool post = true, bool alone = true, int size = 256, float x = 0f, float y = 900f, float z = 0f, float yaw = 0f, string save = "", bool show = true)
        {
            var pipe = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var data = (UnityEngine.Rendering.Universal.UniversalRendererData)pipe.rendererDataList[0];
            var wasMode = data.copyDepthMode; int was = pipe.msaaSampleCount;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            var root = new GameObject("Depth test") { hideFlags = HideFlags.DontSave };
            root.transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f));
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(root.transform, false);
            box.transform.localPosition = new Vector3(0f, 0f, 5f);
            box.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find(shader));
            if (GameObject.Find("Depth sheet") == null) Depth();
            var sheet = GameObject.Find("Depth sheet");
            if (alone) { box.layer = 31; sheet.layer = 31; }
            var cam = root.AddComponent<UnityEngine.Camera>();
            cam.enabled = false; cam.nearClipPlane = 0.12f; cam.farClipPlane = 3200f;
            if (alone) cam.cullingMask = 1 << 31;
            var extra = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            extra.renderPostProcessing = post;
            var rt = new RenderTexture(new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 32) { sRGB = false, msaaSamples = 1 });
            cam.targetTexture = rt;
            try
            {
                data.copyDepthMode = (UnityEngine.Rendering.Universal.CopyDepthMode)mode; pipe.msaaSampleCount = samples;
                sheet.SetActive(show);
                cam.Render(); cam.Render();
                var old = RenderTexture.active; RenderTexture.active = rt;
                var t = new Texture2D(size, size, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, size, size), 0, 0); RenderTexture.active = old;
                if (save.Length > 0) System.IO.File.WriteAllBytes(save, t.EncodeToPNG());
                return $"{samples} samples, {data.copyDepthMode}, effects {post}, alone {alone}: middle {t.GetPixel(size / 2, size / 2)}, corner {t.GetPixel(3, 3)}";
            }
            finally
            {
                data.copyDepthMode = wasMode; pipe.msaaSampleCount = was;
                cam.targetTexture = null; rt.Release();
                Object.DestroyImmediate(root); Object.DestroyImmediate(sheet);
            }
        }

        /// <summary>To compare pictures and costs: 0 without the soft shade in corners, 1 as the game has it, 2 as the engine would do it by itself. Only until the Editor closes.</summary>
        public static string Shade(int how = 1, int samples = 2, int blur = 1, int normals = 1)
        {
            var pipe = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            foreach (var f in ((UnityEngine.Rendering.Universal.UniversalRendererData)pipe.rendererDataList[0]).rendererFeatures) if (f.name == "ScreenSpaceAmbientOcclusion") f.SetActive(how != 0);
            foreach (var v in Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.VolumeProfile>())
                if (UnityEditor.AssetDatabase.GetAssetPath(v).Contains("Stillwind") && v.TryGet<UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusionVolumeOverride>(out var ao)) 
                {
                    ao.active = how != 2;
                    ao.sampleCount = (UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusionSampleCount)samples;
                    ao.blurQuality = (UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusionBlurQuality)blur;
                    ao.normalQuality = (UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusionNormalQuality)normals;
                    return $"{v.name}: {how}, {ao.sampleCount} samples, {ao.blurQuality} blur, {ao.normalQuality} normals";
                }
            return "the shade is not in our profile";
        }

        /// <summary>Did anybody write past the end of their memory?</summary>
        public static string Fences() { string bad = Fenced.Broken(out int n); return $"{n} pieces of memory, " + (bad.Length > 0 ? "BROKEN: " + bad : "all whole"); }

        /// <summary>The skins of all models in a folder: bones, weights, blend shapes, and whatever is odd about them.</summary>
        public static string Skins(string folder = "Assets/Art/Models/Characters")
        {
            var t = new StringBuilder();
            foreach (string id in UnityEditor.AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(id);
                foreach (var skin in UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Mesh m = skin.sharedMesh;
                    var per = m.GetBonesPerVertex();
                    var all = m.GetAllBoneWeights();
                    int most = 0, none = 0, outside = 0, off = 0, at = 0;
                    for (int v = 0; v < per.Length; v++)
                    {
                        most = Mathf.Max(most, per[v]);
                        if (per[v] == 0) none++;
                        float sum = 0f;
                        for (int k = 0; k < per[v]; k++, at++) { sum += all[at].weight; if (all[at].boneIndex >= skin.bones.Length || all[at].boneIndex < 0) outside++; }
                        if (Mathf.Abs(sum - 1f) > 0.01f) off++;
                    }
                    int empty = skin.bones.Count(b => b == null);
                    float far = 0f;
                    foreach (var p in m.bindposes) for (int k = 0; k < 16; k++) far = Mathf.Max(far, Mathf.Abs(p[k]));
                    t.AppendLine($"{System.IO.Path.GetFileNameWithoutExtension(path)}/{skin.name}: {m.vertexCount} corners, {m.subMeshCount} parts, {m.indexFormat}, {skin.bones.Length} bones ({empty} empty), {m.bindposes.Length} bind poses (largest number {far:F1}), "
                        + $"{per.Length} weighted, most {most}, without {none}, not one in total {off}, outside {outside}, {m.blendShapeCount} shapes, size {m.bounds.size}, streams {m.vertexBufferCount}, {string.Join("+", m.GetVertexAttributes().Select(x => x.attribute + ":" + x.format + x.dimension + "@" + x.stream))}");
                }
            }
            return t.ToString();
        }

        public static string Reimport(string folder)
        {
            UnityEditor.AssetDatabase.ImportAsset(folder, UnityEditor.ImportAssetOptions.ImportRecursive | UnityEditor.ImportAssetOptions.ForceUpdate);
            return folder + " imported again";
        }

        public static string Grass()
        {
            var g = Object.FindFirstObjectByType<GrassSystem>();
            if (g == null) return "no grass system in the scene";
            var s = new StringBuilder();
            var cs = Bank.Compute("SwGrass");
            s.AppendLine($"enabled {g.isActiveAndEnabled}, island {Island.Ready}, compute {cs != null}, shaders {Bank.Shader("Stillwind/Grass") != null} {Bank.Shader("Stillwind/Flower") != null}, device {SystemInfo.graphicsDeviceType}");
            s.AppendLine("squares " + string.Join(" ", Field<int[]>(g, "m_Count")));
            var args = Field<GraphicsBuffer>(g, "m_Args");
            if (args != null) { var a = new GraphicsBuffer.IndirectDrawIndexedArgs[4]; args.GetData(a); s.AppendLine("blades " + string.Join(" ", a.Select(x => $"{x.instanceCount}x{x.indexCountPerInstance}"))); }
            if (cs != null) foreach (var k in new[] { "GrassNear", "GrassMid", "GrassFar", "Flowers" }) s.Append($"{k} {(cs.HasKernel(k) ? cs.IsSupported(cs.FindKernel(k)).ToString() : "missing")}; ");
            s.AppendLine();
            var t = Island.Data.tiles;
            s.AppendLine($"tiles {t.Count(b => (b & 1) != 0)} with grass, {t.Count(b => (b & 2) != 0)} with flowers");
            var mat = Field<Material>(g, "m_Grass");
            s.AppendLine($"material {(mat != null ? mat.shader.name + " supported " + mat.shader.isSupported : "none")}");
            return s.ToString();
        }

        /// <summary>Runs one grass kernel on its own around a point and counts what comes out, to see which test removes everything.</summary>
        public static string Flowers()
        {
            var g = Object.FindFirstObjectByType<GrassSystem>();
            var o = Field<GraphicsBuffer[]>(g, "m_Out");
            var raw = new GraphicsBuffer(GraphicsBuffer.Target.Raw, 4, 4);
            var n = new uint[4];
            for (int i = 0; i < 4; i++) GraphicsBuffer.CopyCount(o[i], raw, i * 4);
            raw.GetData(n);
            raw.Dispose();
            var list = Field<Vector4[]>(g, "m_List");
            var noise = Shader.GetGlobalTexture("_SwNoise");
            return $"counters {string.Join(" ", n)}; first flower square {list[846]}; noise {(noise != null ? noise.name + " " + noise.width : "none")}; wake {string.Join(" ", Shader.GetGlobalVectorArray("_SwWake"))}";
        }

        /// <summary>Every shader with an error, by name.</summary>
        public static string Shaders()
        {
            var bad = new StringBuilder();
            foreach (var s in Resources.FindObjectsOfTypeAll<Shader>())
                if (s.name.StartsWith("Stillwind/"))
                {
                    int n = UnityEditor.ShaderUtil.GetShaderMessageCount(s);
                    bad.AppendLine($"{s.name}: {(UnityEditor.ShaderUtil.ShaderHasError(s) ? "ERROR" : "ok")}, {n} messages");
                    foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(s).Take(6)) bad.AppendLine($"   {m.severity} line {m.line}: {m.message}");
                }
            return bad.ToString();
        }

        /// <summary>Sets a number on every material of a shader, to see in a picture what it does.</summary>
        public static string Dial(string shader, string property, float value)
        {
            var said = new StringBuilder();
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m.shader == null || m.shader.name != shader || !m.HasProperty(property)) continue;
                said.Append($"{m.name} was {m.GetFloat(property):0.###}; ");
                m.SetFloat(property, value);
            }
            return said.Length > 0 ? said.ToString() : "no material uses " + shader;
        }

        /// <summary>Saves one channel (0 to 3) of a texture that the shaders share, such as _SwTrampleTex, as a grey picture.</summary>
        public static string Map(string file, string global = "_SwTrampleTex", int channel = 3, float gain = 1f)
        {
            var t = Shader.GetGlobalTexture(global) as RenderTexture;
            if (t == null) return "no texture " + global;
            var was = RenderTexture.active;
            RenderTexture.active = t;
            var c = new Texture2D(t.width, t.height, TextureFormat.RGBAFloat, false, true);
            c.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            RenderTexture.active = was;
            var px = c.GetPixels();
            float most = 0f; int some = 0;
            for (int i = 0; i < px.Length; i++) { float v = px[i][channel]; most = Mathf.Max(most, v); if (v > 0.05f) some++; v = Mathf.Clamp01(v * gain); px[i] = new Color(v, v, v, 1f); }
            c.SetPixels(px);
            var o = new Texture2D(t.width, t.height, TextureFormat.RGB24, false);
            o.SetPixels(px);
            System.IO.File.WriteAllBytes(file, o.EncodeToPNG());
            Object.DestroyImmediate(c); Object.DestroyImmediate(o);
            return $"{t.width} x {t.height}, highest {most:F2}, {some} pixels above 0.05";
        }
    }
}
