using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind.EditorTools
{
    /// <summary>Takes pictures of the world from fixed places, in edit mode and in play mode. The same views after every change make progress easy to judge.</summary>
    public static class Shots
    {
        struct View { public string name; public Vector2 from, to; public float eye, look, fov; }

        // from and to are x, z; eye and look are metres above the ground there
        static readonly View[] s_Views =
        {
            V("01_arrival", 6, -292, 0, -208, 3.2f, 6f, 55), V("02_harbour", 24, -252, -6, -226, 6f, 3f, 55), V("03_plaza", -13, -222, 14, -192, 1.8f, 3.2f, 60),
            V("04_village_road", 3, -150, 0, -208, 2.2f, 2f, 55), V("05_windmill", -66, -196, -95, -178, 2f, 8f, 55), V("06_wheat", -74, -152, -20, -170, 2.4f, 1f, 55),
            V("07_meadow", -4, -92, 0, -40, 1.7f, 4f, 60), V("08_mountain", 30, -20, 30, 222, 1.8f, 0f, 60), V("09_falls", 122, -78, 141, -52, 2f, 3f, 60),
            V("10_dam", 126, -14, 149, -27, 2.2f, 1f, 60), V("11_lake", 104, 44, 170, 30, 3f, 1f, 60), V("12_mill", 118, -140, 101, -120, 2f, 3f, 55),
            V("13_forest", -164, 12, -205, 34, 1.7f, 3f, 62), V("14_heart_tree", -186, 26, -215, 40, 2f, 11f, 65), V("15_ruins", -236, 66, -254, 88, 2f, 2f, 60),
            V("16_cherry", -136, 168, -152, 200, 2f, 3f, 60), V("17_camp", 12, 98, -4, 84, 2f, 1f, 60), V("18_hot_spring", 97.5f, 139, 91, 148, 2.3f, 0.3f, 66),
            V("19_summit", 38, 210.5f, 29, 223, 2.2f, 2.4f, 62), V("20_view_south", 30, 212, 10, -120, 4f, 0f, 62), V("21_beach", 122, -212, 160, -198, 1.8f, 1.4f, 58),
            V("22_lighthouse", 214, -196, 250, -214, 2.4f, 13f, 60), V("23_viewpoint", 230, 194, 240, 176, 2f, 1f, 60), V("24_above", 40, -430, 0, 20, 150f, 0f, 50),
        };

        static View V(string n, float ax, float az, float bx, float bz, float eye, float look, float fov) => new View { name = n, from = new Vector2(ax, az), to = new Vector2(bx, bz), eye = eye, look = look, fov = fov };

        /// <summary>Edit mode only: how awake and windy the island looks in the pictures, 0 to 1.</summary>
        public static string Mood(float life, float wind)
        {
            var g = Object.FindFirstObjectByType<WorldGlobals>();
            g.previewLife = life; g.previewWind = wind;
            return $"life {life}, wind {wind}";
        }

        static float Floor(Vector2 p) => Mathf.Max(Island.Height(p.x, p.y), Mathf.Max(0f, Island.WaterLevel(p.x, p.y, out _)));

        /// <summary>names: comma separated parts of view names, or empty for all of them.</summary>
        public static string Set(string folder, string names = "", int width = 1280, int height = 800)
        {
            Directory.CreateDirectory(folder);
            var done = new List<string>();
            foreach (var v in s_Views)
            {
                if (names.Length > 0 && !System.Array.Exists(names.Split(','), n => v.name.Contains(n))) continue;
                var from = new Vector3(v.from.x, Floor(v.from) + v.eye, v.from.y);
                var to = new Vector3(v.to.x, Floor(v.to) + v.look, v.to.y);
                Take($"{folder}/{v.name}.png", from, Quaternion.LookRotation(to - from), v.fov, width, height);
                done.Add(v.name);
            }
            return $"{done.Count} pictures";
        }

        /// <summary>A picture from any position toward any target.</summary>
        /// <summary>The same views drawn with fewer pixels and enlarged, "unity.bilinear" or "amd.fsr1".</summary>
        public static string Scaled(string folder, string names, float scale, string way, int width = 2880, int height = 1800)
        {
            var pipe = (UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            Set(folder + "/before", "01_arrival", 64, 40); // the pipeline is made when the first picture is drawn
            var line = (UniversalRenderPipeline)UnityEngine.Rendering.RenderPipelineManager.currentPipeline;
            float before = pipe.renderScale;
            try
            {
                pipe.renderScale = scale;
                bool known = line.SetUpscaler(way);
                return $"{way} {(known ? "known" : "NOT KNOWN of " + string.Join(", ", line.availableUpscalerIds))}, scale {pipe.renderScale}\n" + Set(folder, names, width, height);
            }
            finally { pipe.renderScale = before; line.SetUpscaler("unity.bilinear"); }
        }

        /// <summary>A piece of one view again and again while the camera turns by a hair, to see whether fine things sparkle. "" for way draws every pixel.</summary>
        public static string Drift(string folder, string name, float scale, string way, int count = 16, float degrees = 0.014f, int W = 2880, int H = 1800)
        {
            int w = W < 2880 ? W : 1000, h = W < 2880 ? H : 760;
            var v = System.Array.Find(s_Views, x => x.name.Contains(name));
            var from = new Vector3(v.from.x, Floor(v.from) + v.eye, v.from.y);
            var turn = Quaternion.LookRotation(new Vector3(v.to.x, Floor(v.to) + v.look, v.to.y) - from);
            var pipe = (UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            Set(folder + "/before", "01_arrival", 64, 40);
            var line = (UniversalRenderPipeline)UnityEngine.Rendering.RenderPipelineManager.currentPipeline;
            var go = new GameObject("Drift camera") { hideFlags = HideFlags.HideAndDontSave };
            RenderTexture rt = ScreenLike.Make(W, H);
            var t = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                pipe.renderScale = way.Length > 0 ? scale : 1f;
                if (way.Length > 0 && !line.SetUpscaler(way)) return way + " is not known";
                go.transform.position = from;
                var cam = Setup(go, rt);
                cam.fieldOfView = v.fov;
                for (int i = -2; i < count; i++)
                {
                    go.transform.rotation = turn * Quaternion.Euler(degrees * 0.6f * i, degrees * i, 0f);
                    cam.Render();
                    if (i < 0) continue;
                    ScreenLike.Read(rt, t, (W - w) / 2, W < 2880 ? 0 : 200);
                    t.Apply();
                    File.WriteAllBytes($"{folder}/{i:00}.png", t.EncodeToPNG());
                }
                cam.targetTexture = null;
                return $"{count} pictures, {way} at {pipe.renderScale}";
            }
            finally
            {
                pipe.renderScale = 1f;
                line.SetUpscaler("unity.bilinear");
                Object.DestroyImmediate(t); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            }
        }

        public static string One(string file, Vector3 from, Vector3 to, float fov = 55f, int width = 1280, int height = 800)
        {
            Take(file, from, Quaternion.LookRotation(to - from), fov, width, height);
            return file;
        }

        /// <summary>A portrait of the player or anything else by name: side is degrees around it, 0 from the front.</summary>
        public static string Who(string file, string name, float side = 30f, float distance = 3f, float height = 1.1f, float fov = 40f, int width = 800, int size = 800)
        {
            Transform t = name == "Player" ? Player.Current.Root : GameObject.Find(name)?.transform;
            if (t == null) return "nobody called " + name;
            var at = t.position + Vector3.up * height * 0.75f;
            var from = t.position + Quaternion.Euler(0f, t.eulerAngles.y + side, 0f) * Vector3.forward * distance + Vector3.up * height;
            Take(file, from, Quaternion.LookRotation(at - from), fov, width, size);
            return $"{name} at {t.position}";
        }

        static RenderTexture s_Ui;

        [UnityEditor.InitializeOnLoadMethod]
        static void Tidy() => UnityEditor.EditorApplication.playModeStateChanged += now =>
        {
            if (now == UnityEditor.PlayModeStateChange.ExitingPlayMode) UiOff();
            if (now == UnityEditor.PlayModeStateChange.EnteredEditMode) EveryPoint();
        };

        /// <summary>The tests draw with fewer points to be quicker. When a run is broken off nobody puts that back, and the next thing that saves the project writes it down.</summary>
        internal static void EveryPoint()
        {
            for (int i = 0; i < QualitySettings.count; i++)
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset pipe && pipe.renderScale != 1f && UnityEditor.AssetDatabase.GetAssetPath(pipe).StartsWith("Assets/Settings/Stillwind/"))
                {
                    pipe.renderScale = 1f;
                    UnityEditor.EditorUtility.SetDirty(pipe);
                    UnityEditor.AssetDatabase.SaveAssetIfDirty(pipe);
                }
        }

        /// <summary>From now on the interface draws into a picture, so Game() can lay it over the view. Wait a few frames before taking one.</summary>
        public static string UiOn(int width = 1280, int height = 800)
        {
            UiOff();
            s_Ui = new RenderTexture(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 32) { sRGB = true });
            var panel = Resources.Load<UnityEngine.UIElements.PanelSettings>("Stillwind/Panel");
            panel.clearColor = true; panel.colorClearValue = Color.clear; panel.targetTexture = s_Ui;
            return "interface goes to a picture";
        }

        public static string UiOff()
        {
            var panel = Resources.Load<UnityEngine.UIElements.PanelSettings>("Stillwind/Panel");
            if (panel != null) { panel.targetTexture = null; panel.clearColor = false; }
            if (s_Ui != null) { s_Ui.Release(); Object.DestroyImmediate(s_Ui); s_Ui = null; }
            return "interface back on the screen";
        }

        static void LayUi(Texture2D picture)
        {
            RenderTexture.active = s_Ui;
            var t = new Texture2D(s_Ui.width, s_Ui.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, s_Ui.width, s_Ui.height), 0, 0);
            Color32[] a = picture.GetPixels32(), b = t.GetPixels32();
            for (int i = 0; i < a.Length; i++)
            {
                int k = 255 - b[i].a; // colours arrive already multiplied by their cover
                a[i] = new Color32((byte)Mathf.Min(255, b[i].r + a[i].r * k / 255), (byte)Mathf.Min(255, b[i].g + a[i].g * k / 255), (byte)Mathf.Min(255, b[i].b + a[i].b * k / 255), 255);
            }
            picture.SetPixels32(a);
            Object.DestroyImmediate(t);
        }

        /// <summary>What the player's own camera sees right now.</summary>
        public static string Game(string file, int width = 1280, int height = 800)
        {
            var c = Camera.main;
            if (Telescope.Saw(out Vector3 at, out Quaternion turn, out float wide))
            {
                Take(file, at, turn, wide, s_Ui != null ? s_Ui.width : width, s_Ui != null ? s_Ui.height : height, s_Ui != null);
                return $"{file} through a telescope at {at}";
            }
            Take(file, c.transform.position, c.transform.rotation, c.fieldOfView, s_Ui != null ? s_Ui.width : width, s_Ui != null ? s_Ui.height : height, s_Ui != null);
            return $"{file} from {c.transform.position}";
        }

        // ---------------------------------------------------------------- pictures at chosen moments
        static List<float> s_Moments;
        static string s_Folder;
        static float s_Began;
        static int s_Wide, s_High;

        /// <summary>Saves what the player's camera sees at these seconds from now, such as "0.5,3,7.2". The game runs in fixed steps of
        /// a thirtieth of a second meanwhile, so slow pictures do not make it skip anything.</summary>
        public static string Reel(string folder, string seconds, int width = 960, int height = 600)
        {
            if (!Application.isPlaying) return "not playing";
            s_Moments = new List<float>();
            foreach (var t in seconds.Split(',')) s_Moments.Add(float.Parse(t, System.Globalization.CultureInfo.InvariantCulture));
            s_Moments.Sort();
            s_Folder = folder; s_Began = Time.time; s_Wide = width; s_High = height;
            Time.captureDeltaTime = 1f / 30f;
            UnityEditor.EditorApplication.update -= Roll;
            UnityEditor.EditorApplication.update += Roll;
            return $"{s_Moments.Count} pictures until {s_Moments[s_Moments.Count - 1]} s";
        }

        /// <summary>A picture every so many seconds of game time, for as long as the robot plays.</summary>
        public static string Every(string folder, float seconds, int width = 640, int height = 400)
        {
            if (!Application.isPlaying) return "not playing";
            s_Folder = folder; s_Began = Time.time; s_Wide = width; s_High = height; s_Pace = seconds; s_Next = 0f;
            UnityEditor.EditorApplication.update -= Watch;
            UnityEditor.EditorApplication.update += Watch;
            return "watching";
        }

        static float s_Pace, s_Next;

        static void Watch()
        {
            if (!Application.isPlaying || Robot.Playing != null && Robot.Playing.Done) { UnityEditor.EditorApplication.update -= Watch; return; }
            float t = Time.time - s_Began;
            if (t < s_Next) return;
            Game($"{s_Folder}/{t:0000.0}.jpg", s_Wide, s_High);
            s_Next = t + s_Pace;
        }

        public static string Rolling() => s_Moments == null || s_Moments.Count == 0 ? "done" : $"{Time.time - s_Began:F1} s, {s_Moments.Count} to go";

        static void Roll()
        {
            if (!Application.isPlaying || s_Moments == null || s_Moments.Count == 0)
            {
                Time.captureDeltaTime = 0f;
                s_Moments = null;
                UnityEditor.EditorApplication.update -= Roll;
                return;
            }
            float t = Time.time - s_Began;
            if (t < s_Moments[0]) return;
            Game($"{s_Folder}/{s_Moments[0]:000.0}.jpg", s_Wide, s_High);
            s_Moments.RemoveAt(0);
        }

        /// <summary>Milliseconds per picture for processor and graphics chip one after the other, best and middle of many. In the real game they overlap.</summary>
        public static string Cost(string names = "", int width = 1440, int height = 900, int frames = 40, float scale = 1f, string way = "unity.bilinear")
        {
            var pipe = (UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var s = new System.Text.StringBuilder($"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {width} x {height}\n");
            RenderTexture rt = ScreenLike.Make(width, height), dot = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32);
            var go = new GameObject("Shot camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = Setup(go, rt);
            cam.Render(); // the pipeline is made when the first picture is drawn
            pipe.renderScale = scale;
            (UnityEngine.Rendering.RenderPipelineManager.currentPipeline as UniversalRenderPipeline)?.SetUpscaler(way);
            foreach (var v in s_Views)
            {
                if (names.Length > 0 && !System.Array.Exists(names.Split(','), n => v.name.Contains(n))) continue;
                var from = new Vector3(v.from.x, Floor(v.from) + v.eye, v.from.y);
                go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(new Vector3(v.to.x, Floor(v.to) + v.look, v.to.y) - from));
                cam.fieldOfView = v.fov;
                var ms = new List<double>(); var cpu = new List<double>();
                for (int i = 0; i < frames; i++)
                {
                    var t = System.Diagnostics.Stopwatch.StartNew();
                    cam.Render();
                    double c = t.Elapsed.TotalMilliseconds;
                    Graphics.Blit(rt, dot); // the chip has to be done with the picture before this can be read
                    AsyncGPUReadback.Request(dot).WaitForCompletion();
                    if (i > 4) { ms.Add(t.Elapsed.TotalMilliseconds); cpu.Add(c); }
                }
                ms.Sort(); cpu.Sort();
                s.AppendLine($"{v.name,-18} best {ms[0],5:F1}  middle {ms[ms.Count / 2],5:F1}   of which processor {cpu[0],5:F1} / {cpu[cpu.Count / 2],5:F1}   {UnityEditor.UnityStats.triangles / 1000} k triangles");
            }
            pipe.renderScale = 1f;
            (UnityEngine.Rendering.RenderPipelineManager.currentPipeline as UniversalRenderPipeline)?.SetUpscaler("unity.bilinear");
            cam.targetTexture = null;
            Object.DestroyImmediate(go); rt.Release(); Object.DestroyImmediate(rt);
            return s.ToString();
        }

        /// <summary>What a change is worth. Draws the same view in turns with A and with B, so that heat and other programs touch both alike, and gives the middle of the
        /// differences. A and B are switches: "QualitySettings.lodBias=1", "pipe.shadowDistance=60", "+KEYWORD", "-KEYWORD", "_SwName=0.5" (a number for all shaders);
        /// several with a semicolon between, "same" for nothing. Whatever they change stays as B leaves it.</summary>
        public static string Worth(string names, string a, string b, int width = 1152, int height = 720, int turns = 30)
        {
            var s = new System.Text.StringBuilder($"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {width} x {height}, A = {a}, B = {b}\n");
            RenderTexture rt = ScreenLike.Make(width, height), dot = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32);
            var go = new GameObject("Shot camera") { hideFlags = HideFlags.HideAndDontSave };
            Camera cam = Setup(go, rt);
            double Draw(out double processor)
            {
                double best = double.MaxValue;
                processor = 0;
                for (int i = 0; i < 5; i++) // the first two still bring what the switch has changed
                {
                    var t = System.Diagnostics.Stopwatch.StartNew();
                    cam.Render();
                    double c = t.Elapsed.TotalMilliseconds;
                    Graphics.Blit(rt, dot);
                    AsyncGPUReadback.Request(dot).WaitForCompletion();
                    if (i < 2 || t.Elapsed.TotalMilliseconds > best) continue;
                    best = t.Elapsed.TotalMilliseconds;
                    processor = c;
                }
                return best;
            }
            static double Middle(List<double> l) { l.Sort(); return l[l.Count / 2]; }
            try
            {
                foreach (var v in s_Views)
                {
                    if (names.Length > 0 && !System.Array.Exists(names.Split(','), n => v.name.Contains(n))) continue;
                    var from = new Vector3(v.from.x, Floor(v.from) + v.eye, v.from.y);
                    go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(new Vector3(v.to.x, Floor(v.to) + v.look, v.to.y) - from));
                    cam.fieldOfView = v.fov;
                    List<double> with = new List<double>(), without = new List<double>(), gain = new List<double>(), less = new List<double>();
                    for (int i = 0; i < turns; i++)
                    {
                        Switch(a);
                        double x = Draw(out double cx);
                        Switch(b);
                        double y = Draw(out double cy);
                        if (i == 0) continue;
                        with.Add(x); without.Add(y); gain.Add(x - y); less.Add(cx - cy);
                    }
                    double middle = Middle(gain); // sorted now
                    s.AppendLine($"{v.name,-18} A {Middle(with),5:F2}  B {Middle(without),5:F2}   A - B {middle,6:F2} ms (half of them between {gain[gain.Count / 4]:F2} and {gain[gain.Count * 3 / 4]:F2}), of which processor {Middle(less):F2}");
                }
            }
            finally
            {
                cam.targetTexture = null;
                Object.DestroyImmediate(go); rt.Release(); Object.DestroyImmediate(rt); dot.Release(); Object.DestroyImmediate(dot);
            }
            return s.ToString();
        }

        /// <summary>See Worth.</summary>
        public static string Switch(string all)
        {
            foreach (string one in all.Split(';'))
            {
                string w = one.Trim();
                if (w.Length == 0 || w == "same") continue;
                if (w[0] == '+') { Shader.EnableKeyword(w.Substring(1)); continue; }
                if (w[0] == '-') { Shader.DisableKeyword(w.Substring(1)); continue; }
                int at = w.IndexOf('=');
                string name = w.Substring(0, at), value = w.Substring(at + 1);
                if (name[0] == '_') Shader.SetGlobalFloat(name, float.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
                else if (name.StartsWith("pipe.")) Remote.Put(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline, name.Substring(5), value);
                else Remote.Put(name, value);
            }
            return all;
        }

        static Camera Setup(GameObject go, RenderTexture rt)
        {
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.nearClipPlane = 0.12f; cam.farClipPlane = 3200f; cam.allowHDR = true; cam.allowMSAA = true;
            var extra = cam.GetUniversalAdditionalCameraData();
            extra.renderPostProcessing = true; extra.dithering = true;
            cam.targetTexture = rt;
            return cam;
        }

        static void Take(string file, Vector3 position, Quaternion rotation, float fov, int width, int height, bool ui = false)
        {
            UnityEditor.ShaderUtil.allowAsyncCompilation = false; // otherwise things whose shader is not ready yet are left out
            var go = new GameObject("Shot camera") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetPositionAndRotation(position, rotation);
            RenderTexture rt = ScreenLike.Make(width, height);
            var cam = Setup(go, rt);
            cam.fieldOfView = fov;
            // a background Editor draws no frames of its own, so nobody has bent the skins to the bones yet
            if (Application.isPlaying) foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>()) skin.forceMatrixRecalculationPerRender = true;
            for (int i = 0; i < 3; i++) cam.Render(); // effects that build on the frame before need a few
            RenderTexture old = RenderTexture.active;
            var t = new Texture2D(width, height, TextureFormat.RGB24, false);
            ScreenLike.Read(rt, t);
            if (ui) LayUi(t);
            t.Apply();
            RenderTexture.active = old;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            File.WriteAllBytes(file, file.EndsWith(".jpg") ? t.EncodeToJPG(88) : t.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(t); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
        }
    }
}
