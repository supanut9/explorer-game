using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind
{
    /// <summary>Measures how fast the finished game runs on a computer. Start it with "-speedtest result.txt", and if wanted "-quality 0" (light) to
    /// "2" (beautiful). It visits the busiest views of the island, runs a few steps in each, writes the result and closes the game. It takes about a minute.</summary>
    public sealed class SpeedTest : Robot
    {
        internal struct View { public string Name; public float X, Z, Yaw, Hour; }
        internal static readonly View[] Views =
        {
            new View { Name = "pier, looking at the island", X = 6f, Z = -268f, Yaw = 0f },
            new View { Name = "village square", X = 2f, Z = -222f, Yaw = 0f },
            new View { Name = "windmill hill over the village", X = -88f, Z = -190f, Yaw = 100f },
            new View { Name = "meadow at the stones", X = 4f, Z = -56f, Yaw = 0f },
            new View { Name = "forest path", X = -160f, Z = 34f, Yaw = 280f },
            new View { Name = "summit over the whole island", X = 26f, Z = 214f, Yaw = 180f },
            new View { Name = "cherry grove", X = -152f, Z = 180f, Yaw = 0f },
            new View { Name = "hot spring", X = 92f, Z = 132f, Yaw = 0f },
            new View { Name = "lake dock", X = 108f, Z = 34f, Yaw = 95f },
            new View { Name = "beach", X = 150f, Z = -228f, Yaw = 80f },
            new View { Name = "village at night", X = 2f, Z = -222f, Yaw = 0f, Hour = 22f },
        };

        const float Settle = 1.4f, Measure = 3.2f;
        string file;
        int rounds = 2;
        bool peel;   // leaves out one part after the other and keeps them out: what remains at the end is what an empty picture costs
        bool smooth; // in step with the screen, as a player sees it, instead of as fast as it can

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Arguments()
        {
            if (Application.isEditor) return;
            string[] a = Environment.GetCommandLineArgs();
            int Find(string name) => Array.IndexOf(a, name);
            string After(string name, string other) { int i = Find(name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : other; }
            if (Find("-pictures") >= 0 || Find("-speedtest") >= 0) Application.runInBackground = true; // whatever is in front, the test goes on
            if (Find("-pictures") >= 0) // "-pictures folder 4,9,15": saves what is on the screen at these seconds, words and all, and closes the game
            {
                SaveSystem.Quiet = true;
                var g = new GameObject("Pictures");
                DontDestroyOnLoad(g);
                var p = g.AddComponent<Pictures>();
                p.Folder = After("-pictures", ".");
                int at = Find("-pictures") + 2;
                p.Seconds = Array.ConvertAll((at < a.Length ? a[at] : "6").Split(','), x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
                return;
            }
            if (Find("-speedtest") < 0) return;
            UiRoot.SkipTitle = true; // and with it: nothing is saved
            if (int.TryParse(After("-quality", "1"), out int q)) { Settings.Quality = Mathf.Clamp(q, 0, 2); Settings.QualityChosen = true; }
            var t = Make<SpeedTest>();
            t.file = After("-speedtest", "speed.txt");
            if (int.TryParse(After("-rounds", "2"), out int r)) t.rounds = Mathf.Clamp(r, 1, 9);
            string legs = After("-journey", ""), sizes = After("-sizes", "");
            t.smooth = Find("-smooth") >= 0;
            t.peel = Find("-peel") >= 0;
            t.StartCoroutine(sizes.Length > 0 ? t.Sizes(sizes) : legs.Length > 0 ? t.Along(legs) : Find("-parts") >= 0 ? t.Parts(After("-parts", "0,1,3,10")) : t.Run());
        }

        readonly List<float> frames = new List<float>(4096);
        readonly FrameTiming[] timing = new FrameTiming[1];
        double cpu, main, render, gpu;
        int timed, seen;
        bool on;

        void LateUpdate()
        {
            if (Sharpness.Current == null || !Sharpness.Current.enabled) FrameTimingManager.CaptureFrameTimings();
            if (!on) return;
            float ms = Time.unscaledDeltaTime * 1000f;
            frames.Add(ms);
            if (ms > 28f && slow.Length < 6000) slow.Append($" {Time.unscaledTime - since:F2}s:{ms:F0}");
            if (FrameTimingManager.GetLatestTimings(1, timing) == 0) return;
            cpu += timing[0].cpuFrameTime; main += timing[0].cpuMainThreadFrameTime; render += timing[0].cpuRenderThreadFrameTime;
            if (timing[0].gpuFrameTime > 0.01) { gpu += timing[0].gpuFrameTime; seen++; }
            timed++;
        }

        static string Size() => Sharpness.Current == null ? "" : $"   world {Sharpness.Current.Drawn.x} x {Sharpness.Current.Drawn.y} ({Sharpness.Current.Changes} changes)";

        readonly StringBuilder slow = new StringBuilder();
        float since;

        void Clear() { frames.Clear(); cpu = main = render = gpu = 0; timed = seen = 0; slow.Clear(); since = Time.unscaledTime; }

        string Result(string name)
        {
            if (frames.Count == 0) return name + ": nothing measured";
            float sum = 0f;
            int late30 = 0, late40 = 0;
            foreach (float f in frames) { sum += f; if (f > 25f) late40++; if (f > 1000f / 30f) late30++; }
            var sorted = new List<float>(frames);
            sorted.Sort();
            float mean = sum / frames.Count, late = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
            double n = Math.Max(timed, 1);
            return $"{name,-32} {1000f / mean,6:F1} fps   mean {mean,5:F1} ms   slowest of a hundred {late,5:F1} ms   under 40 fps {late40,3}, under 30 fps {late30,3} of {frames.Count,4}   main {main / n,5:F1}   render {render / n,5:F1}   graphics chip {gpu / Math.Max(seen, 1),5:F1} ms ({seen}){Size()}{(slow.Length > 0 && slow.Length < 700 ? "\n      slow:" + slow : slow.Length > 0 ? "\n      slow:" + slow.ToString(0, 700) + " …" : "")}";
        }

        IEnumerator Ready()
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            Application.targetFrameRate = -1;
            Settings.Notify();
            yield return null;
            QualitySettings.vSyncCount = smooth ? 1 : 0; // a new quality level brings its own
        }

        StringBuilder Head()
        {
            var s = new StringBuilder();
            s.AppendLine($"Stillwind {Application.version}, {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {Screen.width} x {Screen.height}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}, {SystemInfo.systemMemorySize} MB, {SystemInfo.operatingSystem}");
            return s;
        }

        IEnumerator Run()
        {
            yield return Ready();
            yield return Rest(2f);
            var s = Head();
            for (int round = 1; round <= rounds; round++)
            {
                s.AppendLine($"round {round}{(round == 1 ? ": everything is seen for the first time" : "")}");
                yield return Round(s);
            }
            Finish(s);
        }

        IEnumerator Round(StringBuilder s)
        {
            var all = new List<float>();
            Clock.Hour = 9.2f;
            foreach (var v in Views)
            {
                if (v.Hour > 0f) { Clock.Hour = v.Hour; yield return Rest(0.5f); }
                Me.Teleport(new Vector3(v.X, Mathf.Max(Island.Height(v.X, v.Z), 1.36f) + 0.05f, v.Z), v.Yaw);
                Cam.Rig?.Snap();
                yield return Rest(Settle);
                Clear();
                on = true;
                for (float t = 0f; t < Measure; t += Time.deltaTime) // a few steps forward while looking around
                {
                    GameInput.FakeMove = new Vector2(0f, t < 1.6f ? 0.6f : 0f);
                    GameInput.FakeLook = new Vector2(0.22f, 0f);
                    yield return null;
                }
                on = false;
                Release();
                all.AddRange(frames);
                s.AppendLine(Result(v.Name));
            }
            Clear();
            frames.AddRange(all);
            s.AppendLine(Result("everything together"));
        }

        // The same views with pictures of different sizes ("-sizes 0.35,0.5,0.6", shares of the screen's width): how many pixels does the chip really manage in time? What it
        // says itself is no help: with little to do it runs slower and still needs most of the time.
        IEnumerator Sizes(string list)
        {
            yield return Ready();
            yield return Rest(2f);
            var s = Head();
            float[] sizes = Array.ConvertAll(list.Split(','), x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
            foreach (int n in new[] { 0, 1, 3, 4, 7, 9, 10 })
            {
                var v = Views[n];
                Clock.Hour = v.Hour > 0f ? v.Hour : 9.2f;
                Me.Teleport(new Vector3(v.X, Mathf.Max(Island.Height(v.X, v.Z), 1.36f) + 0.05f, v.Z), v.Yaw);
                Cam.Rig?.Snap();
                yield return Rest(Settle);
                foreach (float size in sizes)
                {
                    Sharpness.Current?.Hold(size);
                    yield return Rest(1f);
                    Clear();
                    on = true;
                    yield return Rest(1.5f);
                    on = false;
                    s.AppendLine(Result(v.Name));
                }
                File.WriteAllText(file, s.ToString());
            }
            Finish(s);
        }

        // What each part of the picture costs: the same view with one part after the other left out.
        IEnumerator Parts(string views)
        {
            yield return Ready();
            yield return Rest(1.5f);
            var s = Head();
            var pipe = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var cam = Cam.Rig.Camera;
            var data = cam.GetUniversalAdditionalCameraData();
            float scale = pipe.renderScale, far = pipe.shadowDistance;
            int msaa = pipe.msaaSampleCount;
            var sun = RenderSettings.sun;
            var renderer = pipe.rendererDataList[0];
            Clock.Paused = true;
            (string, Action, Action) Root(string name) { var g = GameObject.Find(name); return ("without " + name, () => g.SetActive(false), () => g.SetActive(true)); }
            (string, Action, Action) System<T>(string words) where T : Behaviour { var c = FindAnyObjectByType<T>(); return ("without " + words, () => c.enabled = false, () => c.enabled = true); }
            void Look<T>(bool on) where T : Renderer { foreach (var r in FindObjectsByType<T>()) if (r.gameObject.scene.name != "DontDestroyOnLoad") r.forceRenderingOff = !on; }
            var parts = new (string name, Action off, Action on)[]
            {
                ("everything", () => { }, () => { }),
                ("70 % sharpness", () => pipe.renderScale = 0.7f, () => pipe.renderScale = scale),
                ("without smooth edges (MSAA)", () => pipe.msaaSampleCount = 1, () => pipe.msaaSampleCount = msaa),
                ("smooth edges x2", () => pipe.msaaSampleCount = 2, () => pipe.msaaSampleCount = msaa),
                ("without sun shadows", () => sun.shadows = LightShadows.None, () => sun.shadows = LightShadows.Soft),
                ("sun shadows to 60 m", () => pipe.shadowDistance = 60f, () => pipe.shadowDistance = far),
                ("without contact shadows (SSAO)", () => { foreach (var f in renderer.rendererFeatures) f.SetActive(false); }, () => { foreach (var f in renderer.rendererFeatures) f.SetActive(true); }),
                ("without bloom and grading", () => data.renderPostProcessing = false, () => data.renderPostProcessing = true),
                System<GrassSystem>("grass"), Root("Nature"), Root("Ground"), Root("WaterSystem"), Root("WildlifeSystem"), Root("VillagerSystem"), Root("SkySystem"), Root("Effects"), Root("UiRoot"),
                ("without lamps", () => { foreach (var l in FindObjectsByType<Light>()) if (l != sun) l.enabled = false; }, () => { }),
                ("without any mesh", () => Look<MeshRenderer>(false), () => Look<MeshRenderer>(true)),
                ("everything again", () => { }, () => { }),
            };
            foreach (string n in views.Split(','))
            {
                var v = Views[Mathf.Clamp(int.Parse(n), 0, Views.Length - 1)];
                Clock.Hour = v.Hour > 0f ? v.Hour : 9.2f;
                Me.Teleport(new Vector3(v.X, Mathf.Max(Island.Height(v.X, v.Z), 1.36f) + 0.05f, v.Z), v.Yaw);
                Cam.Rig?.Snap();
                yield return Rest(1.5f);
                s.AppendLine("== " + v.Name);
                foreach (var (name, off, on) in parts)
                {
                    off();
                    for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime) yield return null;
                    int count = 0;
                    float began = Time.realtimeSinceStartup;
                    script = 0; draw = 0;
                    while (Time.realtimeSinceStartup - began < 0.9f) { count++; yield return null; }
                    float ms = (Time.realtimeSinceStartup - began) * 1000f / count;
                    s.AppendLine($"{name,-32} {ms,5:F1} ms   scripts {script / count,4:F1}   handing over {draw / count,4:F1}");
                    if (peel) continue;
                    on();
                    yield return null;
                }
            }
            Finish(s);
        }

        // How long the game's own code takes, and how long it takes to hand the picture to the graphics chip.
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        double script, draw, scriptFrom, drawFrom;
        void Update() => scriptFrom = clock.Elapsed.TotalMilliseconds;
        void OnEnable() { RobotEye.Last += Scripted; RenderPipelineManager.beginContextRendering += DrawBegins; RenderPipelineManager.endContextRendering += DrawEnds; }
        void OnDisable() { RobotEye.Last -= Scripted; RenderPipelineManager.beginContextRendering -= DrawBegins; RenderPipelineManager.endContextRendering -= DrawEnds; }
        void Scripted() => script += clock.Elapsed.TotalMilliseconds - scriptFrom;
        void DrawBegins(ScriptableRenderContext c, List<Camera> l) => drawFrom = clock.Elapsed.TotalMilliseconds;
        void DrawEnds(ScriptableRenderContext c, List<Camera> l) => draw += clock.Elapsed.TotalMilliseconds - drawFrom;

        // The other robot plays, this one only measures.
        IEnumerator Along(string legs)
        {
            yield return Ready();
            var j = JourneyBot.Begin(legs, true);
            var s = Head();
            string leg = "";
            var all = new List<float>();
            on = true;
            while (j != null && !j.Done)
            {
                if (j.Doing != leg) { if (leg.Length > 0) { s.AppendLine(Result(leg)); all.AddRange(frames); } leg = j.Doing; Clear(); }
                yield return null;
            }
            s.AppendLine(Result(leg));
            all.AddRange(frames);
            Clear();
            frames.AddRange(all);
            s.AppendLine(Result("everything together"));
            if (j != null) s.Append(j.Log);
            Finish(s);
        }

        void Finish(StringBuilder s)
        {
            Done = true;
            File.WriteAllText(file, s.ToString());
            Application.Quit();
        }
    }
    /// <summary>Takes pictures of the finished game with everything that is on the screen.</summary>
    sealed class Pictures : MonoBehaviour
    {
        public string Folder;
        public float[] Seconds;

        IEnumerator Start()
        {
            foreach (float s in Seconds)
            {
                while (Time.realtimeSinceStartup < s) yield return null;
                yield return new WaitForEndOfFrame();
                var t = ScreenCapture.CaptureScreenshotAsTexture();
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(Path.Combine(Folder, $"{s:000.0}.jpg"), t.EncodeToJPG(90));
                Destroy(t);
            }
            Application.Quit();
        }
    }
}
