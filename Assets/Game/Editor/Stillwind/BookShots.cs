using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.LowLevel;

namespace Stillwind.EditorTools
{
    /// <summary>Takes the pictures of the game book while the game plays in the Editor. List() works through a text file with one order per line, see
    /// docs/game-book/shots.txt. Things() lets the robot use one of everything and photographs it from the side.</summary>
    public static class BookShots
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly StringBuilder s_Told = new StringBuilder();
        static string s_Folder, s_Doing = "nothing yet";
        static bool s_Busy;
        static List<Interactable> s_Kinds;
        static int s_Skip;
        static Action<string> s_Shoot;

        /// <summary>What it is doing, or "done" and everything that went wrong.</summary>
        public static string Told() => (s_Busy ? "busy: " + s_Doing : "done") + "\n" + s_Told;

        /// <summary>Puts the explorer beside a tree near x, z: 0 leafy, 1 apple, 2 cherry, 3 pine, 4 palm, or -1 for a little red toadstool.</summary>
        public static string Beside(int kind, float x, float z, float gap = 1.15f)
        {
            Vector3 found = Vector3.zero; float best = float.MaxValue;
            void Look(Vector3 at) { float d = (at.x - x) * (at.x - x) + (at.z - z) * (at.z - z); if (d < best) { best = d; found = at; } }
            if (kind < 0) for (int i = 0; Toadstools.Now != null && i < Toadstools.Now.Count; i++) Look(Toadstools.Now.Place(i));
            else for (int i = 0; i < ShakeTree.Trees.Count; i++) if (ShakeTree.Kinds[i] == kind) Look(ShakeTree.Trees[i]);
            if (best == float.MaxValue) return "nothing of that kind";
            // on the sunny side, with the face towards the thing
            Vector3 sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.forward, to = new Vector3(sun.x, 0f, sun.z).normalized;
            float yaw = Quaternion.LookRotation(-to).eulerAngles.y;
            Bot.PutDown(found.x + to.x * gap, found.z + to.z * gap, yaw);
            return $"{found.x:0.0} {found.z:0.0} yaw {yaw:0}";
        }

        /// <summary>Where everything of one kind stands, for example Updraft or Door: name, x, z, height over the ground, direction.</summary>
        public static string Where(string type) => string.Join("\n", UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(m => m.GetType().Name == type).Select(m => m.transform).Select(t =>
                $"{(t.parent != null ? t.parent.name + "/" : "")}{t.name} {t.position.x:F1} {t.position.z:F1} up {t.position.y - Island.Height(t.position.x, t.position.z):F1} yaw {t.eulerAngles.y:F0}"));

        // ---------------------------------------------------------------- a list of orders

        /// <summary>Works through the orders in a file. only: parts of picture names with commas between, to take a few of them again.</summary>
        public static string List(string file, string folder, string only = "")
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            if (s_Busy) return "still busy: " + s_Doing;
            s_Folder = folder; s_Told.Clear(); s_Busy = true;
            Time.captureDeltaTime = 1f / 30f;
            Hook();
            var lines = File.ReadAllLines(file).Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0).ToArray();
            UnityEngine.Object.FindFirstObjectByType<UiRoot>().StartCoroutine(Guarded(Play(lines, only.Length == 0 ? null : only.Split(','))));
            return $"{lines.Length} orders";
        }

        static IEnumerator Guarded(IEnumerator work)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(work);
            while (stack.Count > 0)
            {
                object now;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    now = stack.Peek().Current;
                }
                catch (Exception e) { s_Told.AppendLine($"!! {s_Doing}: {e.GetType().Name} {e.Message}"); if (stack.Count > 1) stack.Pop(); continue; }
                if (now is IEnumerator inner) stack.Push(inner);
                else yield return now;
            }
            GameInput.FakeMove = null; GameInput.FakeSprint = false;
            s_Busy = false;
        }

        static float N(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        static IEnumerator Play(string[] lines, string[] only)
        {
            foreach (string line in lines)
            {
                string[] w = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                s_Doing = line;
                bool Wanted(string name) => only == null || only.Any(o => name.Contains(o));
                switch (w[0])
                {
                    case "at": yield return At(N(w[1]), N(w[2]), N(w[3]), w[4], w[5], w.Length > 6 ? N(w[6]) : 1.2f); break;
                    case "wait": yield return Wait(N(w[1])); break;
                    case "go": GameInput.FakeMove = Vector2.up; GameInput.FakeSprint = w.Length > 2; yield return Wait(N(w[1])); break; // it keeps going while the next pictures are taken
                    case "stop": GameInput.FakeMove = null; GameInput.FakeSprint = false; yield return Wait(0.5f); break;
                    case "run": s_Told.AppendLine(line + ": " + Remote.Run(w.Skip(1).ToArray())); yield return Wait(0.2f); yield return Playing(); break;
                    case "own": if (Wanted(w[1])) Shots.Game($"{s_Folder}/{w[1]}.jpg", (int)N(w[2]), (int)N(w[3])); yield return null; break;
                    case "cam": if (Wanted(w[1])) View(w[1], N(w[2]), N(w[3]), N(w[4]), N(w[5]), N(w[6]), (int)N(w[7]), (int)N(w[8])); yield return null; break;
                    case "abs": if (Wanted(w[1])) Shots.One($"{s_Folder}/{w[1]}.jpg", Over(N(w[2]), N(w[3]), N(w[4])), Over(N(w[5]), N(w[6]), N(w[7])), N(w[8]), (int)N(w[9]), (int)N(w[10])); yield return null; break;
                    case "round": if (Wanted(w[1])) yield return Round(w[1], Over(N(w[2]), N(w[3]), N(w[4])), N(w[5]), N(w[6]), N(w[7]), (int)N(w[8]), (int)N(w[9]), (int)N(w[10])); break;
                    case "look": Look((int)N(w[1])); yield return null; yield return null; break; // the colours of photo mode, 0 to 4, or -1 for none
                    case "side": // one picture out of a round: the angle comes last
                        if (Wanted(w[1])) { Vector3 at = Over(N(w[2]), N(w[3]), N(w[4])); yield return Side(w[1], at, N(w[5]), N(w[6]), N(w[10]), N(w[7]), (int)N(w[8]), (int)N(w[9])); }
                        break;
                    case "beast": if (Wanted(w[1])) yield return Beast(w[1], w[2], N(w[3]), (int)N(w[4]), (int)N(w[5]), (int)N(w[6]), w.Length > 7 ? N(w[7]) : 1f, w.Length > 8 ? N(w[8]) : 14f); break;
                    case "crowd": if (Wanted(w[1])) yield return Crowd(w[1], w[2], w[3], N(w[4]), N(w[5]), (int)N(w[6]), (int)N(w[7]), (int)N(w[8])); break;
                    case "folk": if (Wanted(w[1])) yield return Folk(w[1], w[2], N(w[3]), (int)N(w[4]), (int)N(w[5]), (int)N(w[6])); break;
                    default: s_Told.AppendLine("cannot read: " + line); break;
                }
            }
        }

        static IEnumerator Wait(float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null; }
        static IEnumerator Playing() { for (float t = 0f; t < 40f && !Game.Playing; t += Time.deltaTime) yield return null; }

        /// <summary>A point this high over the ground or the water.</summary>
        static Vector3 Over(float x, float z, float up) => new Vector3(x, Mathf.Max(Island.Height(x, z), Mathf.Max(0f, Island.WaterLevel(x, z, out _))) + up, z);

        static void Light(string hour, string weather)
        {
            if (hour != "-") { Clock.Hour = N(hour); Clock.Paused = true; }
            if (weather != "-" && WeatherDirector.Current != null) WeatherDirector.Current.Turn((WeatherKind)Enum.Parse(typeof(WeatherKind), weather, true), 5000f, 0.5f);
        }

        static IEnumerator At(float x, float z, float yaw, string hour, string weather, float wait)
        {
            yield return Playing();
            GameInput.FakeMove = null; GameInput.FakeSprint = false;
            Light(hour, weather);
            float y = Island.Height(x, z);
            // over water stand on the pier, the bridge or the deck, if there is one
            if (y < Over(x, z, 0f).y - 0.1f) y = Physics.Raycast(Over(x, z, 4f), Vector3.down, out RaycastHit deck, 4.5f, 1, QueryTriggerInteraction.Ignore) ? deck.point.y : Over(x, z, -0.6f).y;
            Player.Current.Teleport(new Vector3(x, y + 0.03f, z), yaw);
            Cam.Rig?.Snap();
            yield return Wait(wait);
        }

        /// <summary>Not into the ground, not into the sea, and not behind a wall.</summary>
        static Vector3 Free(Vector3 at, Vector3 from, float room = 0.35f)
        {
            Vector3 d = from - at;
            if (Physics.SphereCast(at, 0.16f, d.normalized, out RaycastHit hit, d.magnitude, 1, QueryTriggerInteraction.Ignore) && hit.distance > 0.6f) from = at + d.normalized * (hit.distance - 0.05f);
            from.y = Mathf.Max(from.y, Over(from.x, from.z, room).y);
            return from;
        }

        static void View(string name, float side, float far, float up, float aim, float fov, int w, int h)
        {
            Vector3 p = Player.Current.Position, at = p + Vector3.up * aim;
            Vector3 from = p + Quaternion.Euler(0f, Player.Current.Root.eulerAngles.y + side, 0f) * Vector3.forward * far + Vector3.up * up;
            Shots.One($"{s_Folder}/{name}.jpg", Free(at, from), at, fov, w, h);
        }

        static IEnumerator Round(string name, Vector3 at, float far, float up, float fov, int w, int h, int n)
        {
            for (int i = 0; i < n; i++)
            {
                Vector3 from = at + Quaternion.Euler(0f, i * 360f / n, 0f) * Vector3.forward * far;
                from.y = Over(from.x, from.z, up).y;
                Shots.One($"{s_Folder}/{name}_{i * 360 / n:000}.jpg", from, at, fov, w, h);
                yield return null;
            }
        }

        static Action s_Late;

        /// <summary>What is set here happens once after every LateUpdate: only then the swarms, which have no objects of their own, are handed to the cameras.</summary>
        static void Hook()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.PreLateUpdate)) continue;
                var steps = loop.subSystemList[i].subSystemList.Where(x => x.type != typeof(BookShots)).ToList();
                steps.Add(new PlayerLoopSystem { type = typeof(BookShots), updateDelegate = () => { Action now = s_Late; s_Late = null; now?.Invoke(); } });
                loop.subSystemList[i].subSystemList = steps.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        /// <summary>Every animal near the player: kind, distance, and whether it can be seen.</summary>
        public static string Zoo(float near = 120f) => string.Join("\n", WildlifeSystem.Current.Animals.Select(x => (x, far: (x.Position - Player.Current.Position).magnitude)).Where(x => x.far < near)
            .OrderBy(x => x.far).Select(x => $"{x.x.GetType().Name} {x.far:F0} m exists {x.x.Exists} present {x.x.Present} hidden {x.x.Concealed} {x.x.Detail}"));

        static object s_Looks;

        static void Look(int which)
        {
            Type t = typeof(Player).Assembly.GetType("Stillwind.PhotoLooks");
            void Do(string what, params object[] with) => t.GetMethod(what, Any).Invoke(s_Looks, with);
            if (s_Looks != null) { Do("Remove"); s_Looks = null; }
            if (which < 0) return;
            s_Looks = Activator.CreateInstance(t, new object[] { UnityEngine.Object.FindFirstObjectByType<UiRoot>().transform }); // without the array C# takes the transform for a yes or no
            Do("Begin", Camera.main); Do("Choose", which); Do("Tick", 2f); Do("Tick", 0f);
        }

        /// <summary>The map of the journal without its pins. The journal must have been open once.</summary>
        public static string Map(string file)
        {
            var from = (Texture2D)typeof(Player).Assembly.GetType("Stillwind.IslandMap").GetProperty("Sheet", Any).GetValue(null);
            var on = RenderTexture.GetTemporary(from.width, from.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(from, on);
            var was = RenderTexture.active; RenderTexture.active = on;
            var copy = new Texture2D(from.width, from.height, TextureFormat.RGB24, false);
            copy.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0); copy.Apply();
            RenderTexture.active = was; RenderTexture.ReleaseTemporary(on);
            File.WriteAllBytes(file, copy.EncodeToJPG(92));
            UnityEngine.Object.Destroy(copy);
            return $"{from.width} x {from.height}";
        }

        static IEnumerator Side(string name, Vector3 at, float far, float up, float angle, float fov, int w, int h)
        {
            Vector3 from = at + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * far;
            from.y = Over(from.x, from.z, up).y;
            Shots.One($"{s_Folder}/{name}.jpg", from, at, fov, w, h);
            yield return null;
        }

        static readonly float[] s_Sides = { 35f, -40f, 75f, -80f, 10f, -15f, 120f, -125f };

        /// <summary>A portrait of the closest animal of a kind, for example Sheep. The explorer stands still meanwhile. closer: a longer lens, down: degrees from above,
        /// for small ones in high grass.</summary>
        static IEnumerator Beast(string name, string kind, float near, int n, int w, int h, float closer, float down)
        {
            Animal a = null;
            for (float t = 0f; t < 40f; t += Time.deltaTime)
            {
                a = WildlifeSystem.Current.Animals.Where(x => x.Exists && x.Present && x.Detail != Detail.Hidden && !x.Concealed && x.GetType().Name == kind).OrderBy(x => (x.Position - Player.Current.Position).sqrMagnitude).FirstOrDefault();
                if (a != null && (a.Position - Player.Current.Position).magnitude < near) break;
                yield return null;
            }
            if (a == null) { s_Told.AppendLine($"{name}: no {kind} is out"); yield break; }
            s_Told.AppendLine($"{name}: {kind} {(a.Position - Player.Current.Position).magnitude:F0} m away");
            for (int i = 0; i < n; i++)
            {
                var skins = a.Object.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                if (skins.Length == 0) { yield return Wait(0.5f); continue; }
                Bounds b = skins[0].bounds;
                foreach (var r in skins) b.Encapsulate(r.bounds);
                const float fov = 26f;
                float far = Mathf.Max(b.extents.magnitude * 1.12f / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad), 0.7f);
                Vector3 ahead = a.Root.forward; ahead.y = 0f;
                Vector3 from = b.center + Quaternion.LookRotation(ahead) * Quaternion.Euler(-down, s_Sides[i % s_Sides.Length], 0f) * Vector3.forward * far;
                Shots.One($"{s_Folder}/{name}_{i}.jpg", Free(b.center, from, 0.2f), b.center, fov / closer, w, h);
                yield return Wait(0.9f);
            }
        }

        /// <summary>One of many small ones that are drawn without an object of their own: crowd is the field in WildlifeSystem, such as _butterflies.</summary>
        static IEnumerator Crowd(string name, string crowd, string list, float far, float down, int n, int w, int h)
        {
            object of = typeof(WildlifeSystem).GetField(crowd, Any).GetValue(WildlifeSystem.Current);
            var rig = (Behaviour)Cam.Rig;
            Transform eye = Camera.main.transform;
            // swarms are only drawn where the player's camera looks, so it has to look there first
            for (int i = 0; i < n * 2; i++)
            {
                int which = i / 2;
                bool take = i % 2 == 1;
                s_Late = () =>
                {
                    foreach (string jobs in new[] { "_rigs", "_crowdJobs" }) ((Unity.Jobs.JobHandle)typeof(WildlifeSystem).GetField(jobs, Any).GetValue(WildlifeSystem.Current)).Complete();
                    var ones = (IEnumerable)of.GetType().GetField(list, Any).GetValue(of);
                    if (list == "_kinds") ones = ones.Cast<object>().SelectMany(k => ((IEnumerable)k.GetType().GetField("Fish", Any).GetValue(k)).Cast<object>()).ToArray();
                    var all = new List<Vector3>();
                    foreach (object one in ones)
                    {
                        if (one.GetType().GetField("Grown", Any)?.GetValue(one) is float grown && grown < 0.8f) continue;
                        object p = one.GetType().GetField("At", Any).GetValue(one);
                        all.Add(p is Vector3 v ? v : (Vector3)(Unity.Mathematics.float3)p);
                    }
                    Vector3 me = Player.Current.Position;
                    all.Sort((x, y) => (x - me).sqrMagnitude.CompareTo((y - me).sqrMagnitude));
                    if (all.Count == 0) { s_Told.AppendLine($"{name}: nobody there"); return; }
                    Vector3 at = all[Mathf.Min(which, all.Count - 1)];
                    if (i == 0) s_Told.AppendLine($"{name}: {all.Count} of them, the closest {(at - me).magnitude:F1} m away at {at}");
                    Vector3 back = me + Vector3.up * 1.2f - at; back.y = 0f;
                    if (back.sqrMagnitude < 0.01f) back = Vector3.back;
                    Vector3 from = at + Quaternion.LookRotation(back) * Quaternion.Euler(-down, 25f * (which % 3 - 1), 0f) * Vector3.forward * far;
                    if (take) Shots.One($"{s_Folder}/{name}_{which}.jpg", from, at, 30f, w, h);
                    else { rig.enabled = false; eye.SetPositionAndRotation(Vector3.LerpUnclamped(at, from, 1.3f), Quaternion.LookRotation(at - from)); }
                };
                yield return null; yield return null;
                if (take) { rig.enabled = true; yield return Wait(0.6f); }
            }
        }

        /// <summary>A portrait of a neighbour at work. id: kid, fisher, painter, miller, musician, keeper, elder.</summary>
        static IEnumerator Folk(string name, string id, float far, int n, int w, int h)
        {
            s_Told.AppendLine($"{name}: {Bot.Meet(id, 3.2f)}");
            yield return Wait(3f);
            var v = UnityEngine.Object.FindObjectsByType<Villager>(FindObjectsInactive.Exclude).FirstOrDefault(x => x.name.Contains(id));
            if (v == null) yield break;
            for (int i = 0; i < n; i++)
            {
                Transform head = Bank.Child(v.transform, "head");
                Vector3 at = (head != null ? head.position : v.transform.position + Vector3.up * 1.25f) + Vector3.down * 0.22f;
                Vector3 ahead = head != null ? Vector3.ProjectOnPlane(v.transform.forward, Vector3.up) : v.transform.forward;
                Vector3 from = at + Quaternion.LookRotation(ahead) * Quaternion.Euler(-6f, new[] { 28f, -30f, 8f, 55f, -58f }[i % 5], 0f) * Vector3.forward * far;
                Shots.One($"{s_Folder}/{name}_{i}.jpg", Free(at, from), at, 34f, w, h);
                yield return Wait(1.1f);
            }
        }

        // ---------------------------------------------------------------- one of everything

        /// <summary>The robot uses one of every kind of thing, always at the same hour. Two pictures of every moment: the player's view, and one from the side ("_s").</summary>
        public static string Things(string folder, string what = "*", int skip = 0, int count = 1000, string hour = "10", int width = 960, int height = 600)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            s_Folder = folder;
            Time.captureDeltaTime = 1f / 30f;
            Light(hour, "Clear");
            s_Kinds = TouchBot.Kinds(what); s_Skip = skip;
            if (s_Shoot != null) Robot.Moment -= s_Shoot;
            s_Shoot = name =>
            {
                Shots.Game($"{folder}/{name}.jpg", width, height);
                if (int.TryParse(name.Split('_')[0], out int i) && i <= s_Kinds.Count && s_Kinds[i - 1] != null) Beside($"{folder}/{name}_s.jpg", s_Kinds[i - 1].Focus, width, height);
            };
            Robot.Moment += s_Shoot;
            TouchBot.Begin(what, skip, count);
            return $"{s_Kinds.Count} kinds";
        }

        /// <summary>The explorer and what it holds in its hands, from whichever side shows both best.</summary>
        static void Beside(string file, Vector3 thing, int width, int height)
        {
            Vector3 chest = Player.Current.Position + Vector3.up * 0.95f;
            if ((thing - chest).magnitude > 7f) thing = chest + (thing - chest).normalized * 3f;
            Vector3 mid = Vector3.Lerp(chest, thing, 0.45f), line = Vector3.ProjectOnPlane(thing - chest, Vector3.up);
            if (line.sqrMagnitude < 0.01f) line = Player.Current.Root.forward;
            float far = Mathf.Max(3f, (thing - chest).magnitude * 1.2f + 2.3f), best = -9f;
            Vector3 sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up, from = mid + Vector3.back * far;
            foreach (float side in new[] { 60f, -60f, 80f, -80f, 100f, -100f, 125f, -125f, 40f, -40f, 150f, -150f })
            {
                Vector3 d = Quaternion.LookRotation(line) * Quaternion.Euler(-13f, side, 0f) * Vector3.forward, c = mid + d * far;
                float free = Physics.SphereCast(mid, 0.16f, d, out RaycastHit hit, far, 1, QueryTriggerInteraction.Ignore) ? hit.distance / far : 1f;
                if (Over(c.x, c.z, 0.35f).y > c.y) free *= 0.7f;
                float good = free * 2f + 0.35f * Vector3.Dot(new Vector3(d.x, 0f, d.z).normalized, new Vector3(sun.x, 0f, sun.z).normalized) - Mathf.Abs(Mathf.Abs(side) - 70f) * 0.004f;
                if (good > best) { best = good; from = mid + d * far * Mathf.Max(free > 0.99f ? 1f : free * 0.95f, 0.35f); }
            }
            from.y = Mathf.Max(from.y, Over(from.x, from.z, 0.35f).y);
            Shots.One(file, from, mid, 36f, width, height);
        }
    }
}
