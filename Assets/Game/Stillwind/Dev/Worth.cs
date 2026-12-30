using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind
{
    /// <summary>What a change is worth. The finished app draws the same view again and again, in turns with A and with B, so that a warm chip and other programs touch
    /// both alike, and the middle of the differences counts. It needs no window: "-batchmode -robot worth orders -into folder". An order is "views | A | B | turns",
    /// several of them with a + between, or a file with one in each line. Views are the numbers in SpeedTest, or places "x/z/yaw/hour/height"; A and B are
    /// switches with ; between, see Switch. Milliseconds are for one picture from beginning to end: processor and graphics chip one after the other, which overlap while one plays.
    /// "look | views | name: switches | name: switches" does not measure, but saves the same frozen moment once with each set of switches.
    /// "walk | views | metres per second | seconds | A | B | turns" lets the lens fly straight ahead and counts what the processor needs for each picture: it finds the single slow one.</summary>
    public sealed class Worth : Robot
    {
        const int Wide = 2880, High = 1800, Pause = 4;
        readonly Dictionary<int, RenderTexture> targets = new Dictionary<int, RenderTexture>(); // by samples: the camera draws with as many as its target has
        UniversalRenderPipelineAsset pipe;
        RenderTexture dot;
        string folder;

        public static Worth Begin(string orders, string folder)
        {
            var w = Make<Worth>();
            w.folder = folder;
            w.StartCoroutine(w.Play(File.Exists(orders) ? File.ReadAllLines(orders) : orders.Split('+')));
            return w;
        }

        IEnumerator Play(string[] orders)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            pipe = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            dot = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32);
            float simple = QualitySettings.meshLodThreshold * (Sharpness.Current != null ? Sharpness.Current.Scale : 1f);
            if (Sharpness.Current != null) Sharpness.Current.enabled = false;
            Levels.Single = false; // like a player's lens, not like the hidden one that takes a picture now and then
            Clock.Paused = true;
            yield return Rest(2f);
            foreach (string order in orders)
            {
                string[] o = Array.ConvertAll(order.Split('|'), x => x.Trim());
                if (o.Length < 3 || o[0].StartsWith("#")) continue;
                if (o[0] == "look") { foreach (string view in o[1].Split(',')) yield return Look(view.Trim(), o); continue; }
                if (o[0] == "walk") { foreach (string view in o[1].Split(',')) yield return Walk(view.Trim(), Number(o[2]), Mathf.RoundToInt(Number(o[3]) * 60f), o[4], o[5], o.Length > 6 ? int.Parse(o[6]) : 5); continue; }
                int turns = o.Length > 3 ? int.Parse(o[3]) : 24;
                float scale = o.Length > 4 ? Number(o[4]) : 0.4f; // what Sharpness chooses for the village on an M1
                pipe.renderScale = scale;
                QualitySettings.meshLodThreshold = simple / scale;
                Note($"A = {o[1]}   B = {o[2]}   ({Wide * scale:F0} x {High * scale:F0}, {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {turns} turns)");
                foreach (string view in o[0].Split(',')) yield return Compare(view.Trim(), o[1], o[2], turns);
            }
            foreach (var t in targets.Values) t.Release();
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Done = true;
        }

        IEnumerator Look(string view, string[] order)
        {
            yield return Go(view);
            float pace = Time.timeScale;
            Time.timeScale = 0f;
            for (int i = 2; i < order.Length; i++)
            {
                int at = order[i].IndexOf(':');
                Switch(order[i].Substring(at + 1));
                for (int k = 0; k < 40; k++) yield return null; // what changes with time has done so
                for (int k = 0; k < 3; k++) { Draw(1, out _); yield return null; }
                Draw(1, out _);
                var t = new Texture2D(Wide, High, TextureFormat.RGB24, false);
                ScreenLike.Read(targets[Mathf.Max(1, pipe.msaaSampleCount)], t);
                File.WriteAllBytes(Path.Combine(folder, $"{view.Replace('/', '_')}_{order[i].Substring(0, at).Trim()}.png"), t.EncodeToPNG());
                Destroy(t);
            }
            Time.timeScale = pace;
            Note("looked at " + where);
        }

        /// <summary>From one picture to the next, without waiting for the graphics chip. Of all turns the fastest counts, picture by picture: whatever is slow there every time is slow for the
        /// player as well.</summary>
        IEnumerator Walk(string view, float fast, int pictures, string a, string b, int turns)
        {
            yield return Go(view);
            pipe.renderScale = 0.4f;
            var rig = (MonoBehaviour)Cam.Rig;
            Transform eye = Cam.Rig.Camera.transform;
            rig.enabled = false;
            Vector3 from = eye.position, way = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            float pace = Time.timeScale, over = Mathf.Max(from.y - Island.Height(from.x, from.z), 1.5f);
            Time.timeScale = 0f;
            double[][] best = { new double[pictures], new double[pictures] };
            for (int turn = 0; turn <= turns; turn++)
                for (int w = 0; w < 2; w++)
                {
                    Switch(w == 0 ? a : b);
                    eye.position = from;
                    for (int k = 0; k < 40; k++) { yield return null; Draw(1, out _); }
                    var t = System.Diagnostics.Stopwatch.StartNew();
                    double last = t.Elapsed.TotalMilliseconds;
                    for (int k = 0; k < pictures; k++)
                    {
                        Vector3 at = from + way * (fast * k / 60f);
                        at.y = Mathf.Max(Island.Height(at.x, at.z), 0f) + over;
                        eye.position = at;
                        yield return null; // LateUpdate, and what the engine makes ready for the picture
                        double whole = Draw(1, out double handed), now = t.Elapsed.TotalMilliseconds, mine = now - last - (whole - handed);
                        last = now;
                        if (turn == 1 || turn > 1 && mine < best[w][k]) best[w][k] = mine;
                    }
                }
            Time.timeScale = pace;
            rig.enabled = true;
            Note($"{where}, {fast} m/s, {pictures} pictures, {turns} turns, milliseconds of the main thread:");
            for (int w = 0; w < 2; w++)
            {
                List<double> l = new List<double>(best[w]);
                double sum = 0;
                foreach (double x in l) sum += x;
                l.Sort();
                string worst = "";
                for (int i = 0; i < 6; i++) worst += $" {l[l.Count - 1 - i]:F1} ({Array.IndexOf(best[w], l[l.Count - 1 - i])})";
                Note($"   {(w == 0 ? a : b),-44} middle {l[l.Count / 2]:F2}   mean {sum / l.Count:F2}   1 in 20 {l[l.Count * 19 / 20]:F2}   worst{worst}");
            }
        }

        string where;

        IEnumerator Go(string view)
        {
            string[] v = view.Split('/');
            if (v.Length > 1)
            {
                Vector3 at = new Vector3(Number(v[0]), 0f, Number(v[1]));
                at.y = v.Length > 4 ? Number(v[4]) : Mathf.Max(Island.Height(at.x, at.z), 0f) + 0.05f;
                Clock.Hour = v.Length > 3 ? Number(v[3]) : 9.2f;
                Me.Teleport(at, Number(v[2]));
                where = view;
            }
            else
            {
                SpeedTest.View s = SpeedTest.Views[Mathf.Clamp(int.Parse(view), 0, SpeedTest.Views.Length - 1)];
                Clock.Hour = s.Hour > 0f ? s.Hour : 9.2f;
                Me.Teleport(new Vector3(s.X, Mathf.Max(Island.Height(s.X, s.Z), 1.36f) + 0.05f, s.Z), s.Yaw);
                where = s.Name;
            }
            Cam.Rig?.Snap();
            yield return Rest(2f);
        }

        IEnumerator Compare(string view, string a, string b, int turns)
        {
            yield return Go(view);
            float pace = Time.timeScale;
            Time.timeScale = 0f; // nobody walks into or out of the picture between A and B
            List<double> with = new List<double>(), without = new List<double>(), gain = new List<double>(), main = new List<double>();
            for (int i = 0; i < turns + 1; i++)
            {
                Switch(a);
                for (int k = 0; k < Pause; k++) { Draw(1, out _); yield return null; } // the engine takes in some changes only from one frame to the next
                double x = Draw(4, out double mainX);
                Switch(b);
                for (int k = 0; k < Pause; k++) { Draw(1, out _); yield return null; }
                double y = Draw(4, out double mainY);
                if (i == 0) continue;
                with.Add(x); without.Add(y); gain.Add(x - y); main.Add(mainX - mainY);
            }
            Time.timeScale = pace;
            double middle = Middle(gain), half = (gain[gain.Count * 3 / 4] - gain[gain.Count / 4]) * 1.57 / Math.Sqrt(gain.Count); // Middle has sorted them
            Note($"{where,-32} A {Middle(with),6:F2}   B {Middle(without),6:F2}   B saves {middle,6:F2} ms, give or take {half:F2}   on the main thread {Middle(main),6:F2}");
        }

        /// <summary>The fastest of some pictures, in milliseconds: everything that disturbs only makes them slower. main: until the engine has handed it over.</summary>
        double Draw(int times, out double main)
        {
            Camera cam = Cam.Rig.Camera;
            int samples = Mathf.Max(1, pipe.msaaSampleCount);
            if (!targets.TryGetValue(samples, out RenderTexture target)) targets[samples] = target = ScreenLike.Make(Wide, High);
            double best = double.MaxValue;
            main = 0;
            cam.targetTexture = target;
            for (int i = 0; i < times; i++)
            {
                var t = System.Diagnostics.Stopwatch.StartNew();
                cam.Render();
                double handed = t.Elapsed.TotalMilliseconds;
                Graphics.Blit(target, dot);
                AsyncGPUReadback.Request(dot).WaitForCompletion();
                double all = t.Elapsed.TotalMilliseconds;
                if (times > 1 && i == 0 || all >= best) continue;
                best = all;
                main = handed;
            }
            cam.targetTexture = null;
            return best;
        }

        static double Middle(List<double> l) { l.Sort(); return l[l.Count / 2]; }
        static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        static List<(Renderer on, int slot, MaterialPropertyBlock mark)> s_Marks;
        /// <summary>For a question: what do the models cost that carry something of their own, such as the glow of an unlit lamp? The engine draws each of them alone. True takes it away.</summary>
        internal static bool Unmarked
        {
            set
            {
                if (s_Marks == null)
                {
                    s_Marks = new List<(Renderer, int, MaterialPropertyBlock)>();
                    foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                    {
                        if (!r.HasPropertyBlock()) continue;
                        for (int i = 0; i < r.sharedMaterials.Length; i++)
                        {
                            var b = new MaterialPropertyBlock();
                            r.GetPropertyBlock(b, i);
                            if (!b.isEmpty) s_Marks.Add((r, i, b));
                        }
                    }
                    Debug.Log($"Worth: {s_Marks.Count} slots of models carry something of their own");
                }
                foreach (var (on, slot, mark) in s_Marks) if (on != null) on.SetPropertyBlock(value ? null : mark, slot);
            }
        }

        // ---- the switches
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>"same" for nothing, "+KEYWORD", "-KEYWORD", "_Name=0.5" for a number that all shaders know, "pipe.shadowDistance=60" for the render pipeline, "Type.member=value" for
        /// everything else: a static member, or that of the first such thing in the scene. A vector is written 1/2/3.</summary>
        internal static void Switch(string all)
        {
            foreach (string one in all.Split(';'))
            {
                string w = one.Trim();
                if (w.Length == 0 || w == "same") continue;
                if (w[0] == '+') { Shader.EnableKeyword(w.Substring(1)); continue; }
                if (w[0] == '-') { Shader.DisableKeyword(w.Substring(1)); continue; }
                int at = w.IndexOf('='), dot = w.LastIndexOf('.', at);
                string value = w.Substring(at + 1);
                if (w[0] == '_') { Shader.SetGlobalFloat(w.Substring(0, at), Number(value)); continue; }
                string kind = w.Substring(0, dot), member = w.Substring(dot + 1, at - dot - 1);
                if (kind == "pipe") { Put(GraphicsSettings.currentRenderPipeline, GraphicsSettings.currentRenderPipeline.GetType(), member, value); continue; }
                Put(null, Kind(kind), member, value);
            }
        }

        static Type Kind(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                foreach (string before in new[] { "Stillwind.", "UnityEngine.", "" })
                    if (a.GetType(before + name) is Type t) return t;
            throw new ArgumentException("nothing is called " + name);
        }

        static void Put(object of, Type type, string member, string value)
        {
            PropertyInfo p = type.GetProperty(member, Any);
            FieldInfo f = p == null || !p.CanWrite ? type.GetField(member, Any) : null;
            if (f == null && (p == null || !p.CanWrite)) throw new ArgumentException($"{type.Name} has nothing called {member} that can be set");
            bool shared = f != null ? f.IsStatic : p.SetMethod.IsStatic;
            if (!shared && of == null && (of = FindAnyObjectByType(type)) == null) throw new ArgumentException("there is no " + type.Name);
            Type kind = f != null ? f.FieldType : p.PropertyType;
            object to = kind == typeof(Vector3) ? Vector(value) : kind.IsEnum ? Enum.Parse(kind, value, true) : Convert.ChangeType(value, kind, CultureInfo.InvariantCulture);
            if (f != null) f.SetValue(of, to); else p.SetValue(of, to);
        }

        static Vector3 Vector(string s) { float[] v = Array.ConvertAll(s.Split('/'), Number); return new Vector3(v[0], v[1], v[2]); }
    }
}
