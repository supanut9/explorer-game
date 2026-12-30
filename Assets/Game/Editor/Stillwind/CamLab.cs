using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Measures the player's camera: how near it comes, how calm it is, how much of the picture is ground right in front of the lens, and who can be seen
    /// while people talk. Keep(file) writes down everything that is played from then on.</summary>
    public static class CamLab
    {
        const string Key = "Stillwind.CamLab";
        static IEnumerator s_Play;
        static string s_Doing = "nothing";
        static readonly StringBuilder s_Log = new StringBuilder();
        static int s_Frame;

        /// <summary>What the camera costs right here, in millionths of a second: one place judged, and one whole frame while the player runs or stands.</summary>
        public static string Price(int times = 400)
        {
            if (!Player.Exists || Cam.Rig == null) return "nobody plays";
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var rig = Object.FindAnyObjectByType<CameraRig>();
            var cost = typeof(CameraRig).GetMethod("Cost", inside); var frame = typeof(CameraRig).GetMethod("LateUpdate", inside);
            object[] with = { Player.Current.Position + Vector3.up * 1.4f, 17f, 16f, 8f, 5.2f };
            cost.Invoke(rig, with); frame.Invoke(rig, null);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < times; i++) cost.Invoke(rig, with);
            double one = watch.Elapsed.TotalMilliseconds * 1000.0 / times;
            watch.Restart();
            for (int i = 0; i < times; i++) frame.Invoke(rig, null);
            double all = watch.Elapsed.TotalMilliseconds * 1000.0 / times;
            return $"at {Player.Current.Position}: one place {one:F0}, a whole frame {all:F0} millionths of a second";
        }

        /// <summary>From the next play mode on every frame is measured, and the result is written to this file. Nothing: stop.</summary>
        public static string Keep(string file = "") { SessionState.SetString(Key, file); return file.Length > 0 ? "measures into " + file : "measures nothing"; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            s_Play = null; s_Doing = "nothing"; s_Log.Clear(); s_Frame = 0;
            s_Tally = new Tally(); s_Parts.Clear();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || Time.frameCount == s_Frame) return;
            s_Frame = Time.frameCount;
            string file = SessionState.GetString(Key, "");
            if (Player.Exists && Game.Playing && Camera.main != null && !(Cam.Rig != null && Cam.Rig.InFilm)) s_Tally.Add();
            if (file.Length > 0 && s_Frame % 150 == 0) File.WriteAllText(file, s_Tally.ToString());
            if (s_Fades != null) Fading();
            if (s_Play == null) return;
            try { if (!s_Play.MoveNext()) { s_Play = null; s_Doing = "DONE"; } }
            catch (System.Exception e) { s_Log.AppendLine("FAILED " + e); s_Play = null; s_Doing = "DONE"; }
        }

        public static string State() => s_Doing == "DONE" ? "DONE\n" + s_Log : s_Doing;
        public static string Numbers() => s_Tally.ToString();

        // ---------------------------------------------------------------- measuring
        sealed class Tally
        {
            int n, near2, near12, checks, crowded, hidden, cut;
            float sumD, sumSpeed, sumCrowd, sumJerk;
            readonly List<float> speeds = new List<float>(4096), jerks = new List<float>(4096), turns = new List<float>(4096);
            Vector3 arm, armV, feet;
            Quaternion turn;
            float was;
            bool any, close;
            public readonly List<string> nearest = new List<string>();

            public void Add()
            {
                Transform eye = Camera.main.transform;
                Vector3 p = Player.Current.Position;
                float dt = Mathf.Max(Time.deltaTime, 1e-3f), d = Vector3.Distance(eye.position, p + Vector3.up * 1.1f);
                bool jump = any && (p - feet).magnitude > 2f;
                n++;
                sumD += d;
                if (d < 2f) near2++;
                if (d < 1.2f)
                {
                    near12++;
                    if (!close && Cam.Rig is CameraRig rig) nearest.Add($"near at ({p.x:F1}, {p.y:F1}, {p.z:F1}) {Player.Current.State}: {rig.Around().Split(';')[0]}");
                }
                close = d < 1.2f;
                Vector3 a = eye.position - p;
                if (any && !jump)
                {
                    float v = Mathf.Abs(d - was) / dt;
                    speeds.Add(v); sumSpeed += v;
                    Vector3 av = (a - arm) / dt;
                    float j = (av - armV).magnitude / dt;
                    jerks.Add(j); sumJerk += j;
                    armV = av;
                    turns.Add(Quaternion.Angle(turn, eye.rotation) / dt);
                }
                arm = a; was = d; feet = p; turn = eye.rotation; any = !jump; // a picture after a leap says nothing about calm
                if (n % 5 != 0) return;
                checks++;
                float c = Crowd();
                sumCrowd += c;
                if (c > 0.15f) crowded++;
                if (!Clear(eye.position, p + Vector3.up * 0.35f) || !Clear(eye.position, p + Vector3.up * 0.8f) || !Clear(eye.position, p + Vector3.up * 1.35f)) hidden++;
                Vector3 low = Camera.main.WorldToViewportPoint(p), high = Camera.main.WorldToViewportPoint(p + Vector3.up * 1.5f);
                if (low.y < 0f || high.y > 1f || low.z < 0f) cut++;
            }

            static float High(List<float> l, float share) { if (l.Count == 0) return 0f; var s = l.OrderBy(x => x).ToArray(); return s[Mathf.Min((int)(s.Length * share), s.Length - 1)]; }

            public override string ToString() => n == 0 ? "nothing measured" :
                $"{n} pictures, distance {sumD / n:F2} m on average, under 2 m {100f * near2 / n:F1} %, under 1.2 m {100f * near12 / n:F1} %; distance changes {sumSpeed / Mathf.Max(speeds.Count, 1):F2} m/s on average, 95 of 100 below {High(speeds, 0.95f):F2}, 99 below {High(speeds, 0.99f):F2}, most {High(speeds, 1f):F1}; "
                + $"the arm's acceleration 95 of 100 below {High(jerks, 0.95f):F0}, 99 below {High(jerks, 0.99f):F0} m/s2; turning 95 of 100 below {High(turns, 0.95f):F0}, 99 below {High(turns, 0.99f):F0} degrees/s; "
                + $"nearer than 1.5 m: {100f * sumCrowd / Mathf.Max(checks, 1):F1} % of the picture on average, more than 15 % of it in {100f * crowded / Mathf.Max(checks, 1):F1} of 100 pictures; explorer partly behind something {100f * hidden / Mathf.Max(checks, 1):F1} %, cut off by the edge {100f * cut / Mathf.Max(checks, 1):F1} %";
        }
        static Tally s_Tally = new Tally();
        static readonly StringBuilder s_Parts = new StringBuilder();

        /// <summary>Which part of the picture shows something nearer than a metre and a half.</summary>
        static float Crowd()
        {
            Camera c = Camera.main;
            int near = 0;
            for (int y = 0; y < 6; y++)
            for (int x = 0; x < 8; x++)
            {
                Ray r = c.ViewportPointToRay(new Vector3((x + 0.5f) / 8f, (y + 0.5f) / 6f, 0f));
                if (Physics.Raycast(r, out _, 1.5f, 1, QueryTriggerInteraction.Ignore) || Ground(r.origin, r.origin + r.direction * 1.5f, 8)) near++;
            }
            return near / 48f;
        }

        static bool Ground(Vector3 a, Vector3 b, int steps)
        {
            if (!Island.Ready) return false;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)steps);
                if (p.y < Island.Height(p.x, p.z) - 0.02f) return true;
            }
            return false;
        }

        static string s_Blocker;
        static bool Clear(Vector3 eye, Vector3 p)
        {
            s_Blocker = null;
            foreach (RaycastHit h in Physics.RaycastAll(eye, (p - eye).normalized, (p - eye).magnitude, 1, QueryTriggerInteraction.Ignore))
                if (!Veil.Yields(h.collider)) { s_Blocker = h.collider.name; return false; } // the others thin out for whoever swims
            if (Ground(eye, p, 24)) { s_Blocker = "ground"; return false; }
            return true;
        }

        // ---------------------------------------------------------------- playing
        static IEnumerator Wait(float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null; }

        static Transform Bone(Transform t, string name) => t.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name.ToLowerInvariant() == name);

        static bool Beside(Vector3 f, float front, float range, Transform self, out Vector3 feet)
        {
            feet = f;
            Physics.SyncTransforms();
            foreach (float share in new[] { 0.62f, 0.8f, 0.92f, 0.5f })
            for (int k = 0; k < 24; k++)
            {
                float a = front + ((k & 1) == 0 ? 1f : -1f) * 15f * ((k + 1) / 2);
                Vector3 p = f + (Quaternion.Euler(0f, a, 0f) * Vector3.forward) * Mathf.Max(range * share, 0.55f);
                float land = Island.Height(p);
                p.y = Physics.Raycast(new Vector3(p.x, f.y + 0.6f, p.z), Vector3.down, out var hit, 3f, 1, QueryTriggerInteraction.Ignore) ? Mathf.Max(hit.point.y, land) : land;
                if (Mathf.Abs(p.y - f.y) > 2f || Physics.CheckCapsule(p + Vector3.up * 0.75f, p + Vector3.up * 1.2f, 0.26f, 1, QueryTriggerInteraction.Ignore)) continue;
                if (Island.WaterLevel(p.x, p.z, out _) > p.y + 0.5f) continue;
                Vector3 eye = p + Vector3.up * 1.1f, d = f - eye;
                if (Physics.Raycast(eye, d.normalized, out hit, d.magnitude - 0.35f, 1, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(self)) continue;
                feet = p + Vector3.up * 0.03f;
                return true;
            }
            return false;
        }

        static int s_Good, s_All;

        /// <summary>Is this face in the picture, with nothing in front of it?</summary>
        static string Face(string who, Vector3 head, Vector3 otherHead, Vector3 otherFeet, Vector3 forward)
        {
            Camera c = Camera.main;
            Vector3 v = c.WorldToViewportPoint(head), eye = c.transform.position;
            string bad = "";
            if (v.z < 0.2f || v.x < 0.04f || v.x > 0.96f || v.y < 0.06f || v.y > 0.97f) bad += $" out of the picture ({v.x:F2} {v.y:F2})";
            if (!Clear(eye, head)) bad += " behind " + s_Blocker;
            Vector3 way = head - eye;
            foreach (var (p, r) in new[] { (otherHead, 0.30f), (otherFeet + Vector3.up * 0.9f, 0.22f), (otherFeet + Vector3.up * 0.55f, 0.22f) })
            {
                float t = Vector3.Dot(p - eye, way) / way.sqrMagnitude;
                if (t > 0f && t < 0.97f && (eye + way * t - p).magnitude < r) { bad += " behind the other one"; break; }
            }
            float side = Vector3.Angle(new Vector3(forward.x, 0f, forward.z), new Vector3(-way.x, 0f, -way.z));
            return $"{who} {way.magnitude:F1} m, {side:F0} from the front{(bad.Length > 0 ? " NOT SEEN:" + bad : "")}";
        }

        /// <summary>Talks to people where the day takes them. who: parts of names or *. approach: from which sides, in degrees from their front.</summary>
        public static string Talk(string folder, string who = "*", string approach = "0", float after = 1.9f, bool wake = true, int most = 100, bool late = false)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear(); s_Good = s_All = 0;
            s_Play = Talking(folder, who.Split(','), approach.Split(' ').Select(float.Parse).ToArray(), after, wake, most, late);
            s_Doing = "talking";
            return "it talks to " + who;
        }

        /// <summary>Talks to somebody at an exact spot: "Pip x z player_x player_z view_yaw; …". For places where the day takes nobody, but a chase does.</summary>
        public static string TalkAt(string folder, string spots, float after = 1.9f, float hour = 11f)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear(); s_Good = s_All = 0;
            s_Play = TalkingAt(folder, spots.Split(';'), after, hour);
            s_Doing = "talking";
            return "it talks at " + spots;
        }

        static IEnumerator TalkingAt(string folder, string[] spots, float after, float hour)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            Progress.Wake(Landmark.Windmill);
            for (var e = Wait(6f); e.MoveNext();) yield return null;
            Clock.Paused = true;
            Clock.Hour = hour;
            const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            for (int n = 0; n < spots.Length; n++)
            {
                string[] w = spots[n].Trim().Split(' ');
                float F(int i) => float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture);
                Player.Current.Teleport(new Vector3(-20f, Island.Height(-20f, -120f) + 0.05f, -120f), 0f);
                for (var e = Wait(2.5f); e.MoveNext();) yield return null; // whatever was said there is over
                var v = Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).FirstOrDefault(x => x.Prompt.Contains(w[0]));
                if (v == null) { s_Log.AppendLine(spots[n] + ": nobody"); continue; }
                Vector3 feet = new(F(3), Island.Height(F(3), F(4)) + 0.05f, F(4)), there = new(F(1), Island.Height(F(1), F(2)), F(2)), to = feet - there;
                object walk = v.GetType().GetProperty("Walk", All).GetValue(v);
                walk.GetType().GetMethod("Put", All).Invoke(walk, new object[] { new Stop(0f, there.x, there.z, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, Activity.Run), true });
                Player.Current.Teleport(feet, F(5));
                Cam.Rig?.Snap();
                yield return null; yield return null;
                v.Interact(Player.Current);
                for (var e = Wait(after); e.MoveNext();) yield return null;
                string name = $"{n:00}_{w[0]}";
                Shots.Game($"{folder}/{name}.jpg", 640, 400);
                Transform head = Bone(v.transform, "head"), mine = Player.Current.Head;
                Vector3 a = (head != null ? head.position : there + Vector3.up * 1.2f) + Vector3.up * 0.12f, b = mine.position + Vector3.up * 0.1f;
                string them = Face(w[0], a, b, Player.Current.Position, v.transform.forward), me = Face("the explorer", b, a, v.transform.position, Player.Current.Forward);
                Transform cam = Cam.Rig.Camera.transform;
                int wall = 0;
                float far = Mathf.Min(Vector3.Distance(cam.position, a), Vector3.Distance(cam.position, b)) - 0.3f;
                for (int i = 0; i < 96; i++)
                {
                    Vector3 way = Cam.Rig.Camera.ViewportPointToRay(new Vector3((i % 12 + 0.5f) / 12f, (i / 12 + 0.5f) / 8f, 0f)).direction;
                    if (Physics.Raycast(cam.position, way, out RaycastHit hit, far, 1, QueryTriggerInteraction.Ignore) && hit.normal.y < 0.6f) wall++;
                }
                s_All++;
                bool good = !them.Contains("NOT") && !me.Contains("NOT") && wall < 24;
                if (good) s_Good++;
                s_Log.AppendLine($"{(good ? "  " : "!!")} {spots[n].Trim()}: {them}; {me}; {wall * 100f / 96f:F0} % of the picture behind something nearer{(VillagerSystem.Talking ? "" : "; SILENT")}; view {Cam.Rig.Yaw:F0}");
            }
            s_Log.AppendLine($"{s_Good} of {s_All} talks show both faces");
        }

        static IEnumerator Go(IEnumerator e) { while (e.MoveNext()) yield return null; }

        static IEnumerator Talking(string folder, string[] who, float[] approach, float after, bool wake, int most, bool late)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            if (wake) { Progress.Wake(Landmark.Windmill); for (var e = Wait(6f); e.MoveNext();) yield return null; }
            Clock.Paused = true;
            int count = 0;
            for (int n = 0; n < 7 && count < most; n++)
            {
                var book = VillagerBook.For((Neighbour)n);
                if (who[0] != "*" && !who.Any(w => book.Name.StartsWith(w))) continue;
                var seen = new HashSet<string>();
                for (int d = 0; d < book.Day.Length; d++)
                {
                    var stop = book.Day[d];
                    float hour = late ? book.Day[Mathf.Min(d + 1, book.Day.Length - 1)].Hour - 0.4f : stop.Hour + 0.1f; // late: shortly before they go home
                    if (late && (d + 1 >= book.Day.Length || book.Day[d + 1].Act != Activity.Home)) continue;
                    if (stop.Act == Activity.Home || !seen.Add($"{stop.X} {stop.Z}")) continue;
                    if (!wake && book.Name == "Bram" && stop.Act != Activity.Step || wake && stop.Act == Activity.Step) continue;
                    foreach (float side in approach)
                    {
                        if (count++ >= most) yield break;
                        string name = $"{book.Name}_{stop.Act}_{hour:00}h_{side:F0}";
                        s_Doing = "talking " + name;
                        Player.Current.Teleport(new Vector3(-20f, Island.Height(-20f, -120f) + 0.05f, -120f), 0f); // out of the way
                        Clock.Hour = Mathf.Repeat(hour + 12f, 24f);
                        yield return null; yield return null;
                        Clock.Hour = hour;
                        yield return null; yield return null; yield return null;
                        var v = Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).FirstOrDefault(x => x.Prompt.Contains(book.Name) || x.name.Contains(book.Model.Substring(9)));
                        if (v == null || !v.gameObject.activeSelf) { s_Log.AppendLine($"{name}: not there"); continue; }
                        Vector3 focus = v.transform.position + Vector3.up;
                        if (!Beside(focus, v.transform.eulerAngles.y + side, 2.2f, v.transform, out Vector3 feet)) { s_Log.AppendLine($"{name}: nowhere to stand"); continue; }
                        Vector3 to = focus - feet;
                        Player.Current.Teleport(feet, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y);
                        Cam.Rig?.Snap();
                        for (var e = Wait(0.5f); e.MoveNext();) yield return null;
                        for (int k = 0; k < 3 && !VillagerSystem.Talking; k++)
                        {
                            GameInput.FakeInteract = true;
                            yield return null; yield return null;
                            GameInput.FakeInteract = false;
                            for (var e = Wait(0.3f); e.MoveNext() && !VillagerSystem.Talking;) yield return null;
                        }
                        if (!VillagerSystem.Talking) { v.Interact(Player.Current); yield return null; yield return null; } // something else lies nearer
                        if (!VillagerSystem.Talking) { s_Log.AppendLine($"{name}: does not talk, near is {(Interactor.Target != null ? Interactor.Target.Prompt : "nothing")} from {feet}"); Shots.Game($"{folder}/{name}_x.jpg", 640, 400); continue; }
                        for (var e = Wait(after); e.MoveNext();) yield return null;
                        Shots.Game($"{folder}/{name}.jpg", 640, 400);
                        Transform head = Bone(v.transform, "head"), mine = Player.Current.Head;
                        Vector3 a = (head != null ? head.position : focus + Vector3.up * 0.2f) + Vector3.up * 0.12f, b = mine.position + Vector3.up * 0.1f;
                        string them = Face(book.Name, a, b, Player.Current.Position, v.transform.forward), me = Face("the explorer", b, a, v.transform.position, Player.Current.Forward);
                        float crowd = Crowd();
                        s_All++;
                        bool good = !them.Contains("NOT") && !me.Contains("NOT") && crowd < 0.12f;
                        if (good) s_Good++;
                        s_Log.AppendLine($"{(good ? "  " : "!!")} {name}: {them}; {me}; near the lens {crowd * 100f:F0} %{(VillagerSystem.Talking ? "" : "; SILENT")}; from {feet}");
                    }
                }
            }
            s_Log.AppendLine($"{s_Good} of {s_All} talks show both faces");
        }

        /// <summary>Stands on these spots ("x z, x z") facing four ways, waits, walks on for a moment, and takes pictures of both.</summary>
        public static string Slopes(string folder, string spots, float walk = 1.5f, int width = 640, int height = 400)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = Sloping(folder, spots, walk, width, height);
            s_Doing = "slopes";
            return "it stands on slopes";
        }

        [System.Serializable] sealed class Plan { public Path[] paths; }
        [System.Serializable] sealed class Path { public string name; public Vector3[] points; }

        /// <summary>Walks along a path of the island with the stick. from and to are numbers of its points. hand: turns the view like a player with a mouse; otherwise nobody touches it.</summary>
        public static string Trail(string folder, string path, int from, int to, bool hand = true, float every = 4f, bool sprint = false, int width = 640, int height = 400)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            var p = JsonUtility.FromJson<Plan>(File.ReadAllText("Assets/Art/World/island.json")).paths.First(x => x.name == path).points;
            s_Play = Walking(folder, path, p, from, to, hand, every, sprint, width, height);
            s_Doing = "walking";
            return $"it walks along {path}, {p.Length} points";
        }

        static IEnumerator Walking(string folder, string path, Vector3[] p, int from, int to, bool hand, float every, bool sprint, int width, int height)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            int step = to > from ? 1 : -1, at = from;
            Vector3 way = p[from + step] - p[from];
            Player.Current.Teleport(new Vector3(p[from].x, Island.Height(p[from].x, p[from].z) + 0.05f, p[from].z), Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
            Cam.Rig?.Snap();
            for (var e = Wait(0.8f); e.MoveNext();) yield return null;
            var mine = new Tally();
            float time = 0f, picture = every, stuck = 0f;
            int n = 0, far = from;
            while (at != to && time < 200f)
            {
                Vector3 me = Player.Current.Position;
                while (at != to && new Vector2(p[at].x - me.x, p[at].z - me.z).magnitude < 2.6f) at += step;
                if (at != far) { far = at; stuck = 0f; } else if ((stuck += Time.deltaTime) > 5f) { s_Log.AppendLine($"stuck at {me} before point {at}"); at += step; if (at == to) break; Player.Current.Teleport(new Vector3(p[at].x, Island.Height(p[at].x, p[at].z) + 0.05f, p[at].z), 0f); }
                Vector3 d = p[at] - me; d.y = 0f;
                float yaw = Cam.Rig.Yaw, turn = Mathf.DeltaAngle(yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                Vector3 s = Quaternion.Euler(0f, -yaw, 0f) * d.normalized;
                GameInput.FakeMove = new Vector2(s.x, s.z);
                GameInput.FakeSprint = sprint;
                GameInput.FakeLook = hand && Mathf.Abs(turn) > 14f ? new Vector2(Mathf.Clamp(turn / 90f, -0.75f, 0.75f), 0f) : (Vector2?)null;
                yield return null;
                mine.Add();
                time += Time.deltaTime;
                if (time < picture) continue;
                picture += every;
                Shots.Game($"{folder}/{path}_{(step > 0 ? "up" : "down")}_{n++:00}_p{at}.jpg", width, height);
            }
            GameInput.FakeMove = GameInput.FakeLook = null; GameInput.FakeSprint = false;
            s_Log.AppendLine($"{path} {from} to {at} in {time:F0} s, {(hand ? "with a hand on the view" : "nobody touches the view")}: {mine}");
        }

        [System.Serializable] sealed class Things { public Thing[] items; }
        [System.Serializable] sealed class Thing { public string n; public float x, y, z, s; }

        /// <summary>Stands in the corners between stones, looking four ways, lets the view settle and tells where the explorer can hardly be seen.
        /// kinds: beginnings of names. near: "x z radius", or nothing for the whole island.</summary>
        public static string Corners(string folder, string kinds = "boulder,rock,cliff", string near = "", int most = 40, float seconds = 1f, int pictures = 12)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = Cornering(folder, kinds.Split(','), near, most, seconds, pictures);
            s_Doing = "corners";
            return "it stands in corners";
        }

        static IEnumerator Cornering(string folder, string[] kinds, string near, int most, float seconds, int pictures)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            var w = near.Length > 0 ? near.Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray() : null;
            var stones = JsonUtility.FromJson<Things>(File.ReadAllText("Assets/Art/World/island.json")).items
                .Where(t => kinds.Any(k => t.n.StartsWith(k)) && (w == null || new Vector2(t.x - w[0], t.z - w[1]).magnitude < w[2])).ToArray();
            var spots = new List<(Vector3 at, float yaw, int walls)>();
            Physics.SyncTransforms();
            foreach (var t in stones)
                for (int k = 0; k < 16; k++)
                {
                    Vector3 dir = Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward, far = new Vector3(t.x, 0f, t.z) + dir * 9f;
                    far.y = Mathf.Max(Island.Height(t.x, t.z), Island.Height(far.x, far.z)) + 0.9f;
                    if (!Physics.Raycast(far, -dir, out var hit, 8.5f, 1, QueryTriggerInteraction.Ignore)) continue;
                    Vector3 p = hit.point + dir * 0.32f;
                    float land = Island.Height(p.x, p.z);
                    p.y = Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out hit, 3f, 1, QueryTriggerInteraction.Ignore) ? Mathf.Max(hit.point.y, land) : land;
                    if (Island.WaterLevel(p.x, p.z, out _) > p.y + 0.5f || Physics.CheckCapsule(p + Vector3.up * 0.6f, p + Vector3.up * 1.2f, 0.24f, 1, QueryTriggerInteraction.Ignore)) continue;
                    int walls = 0;
                    for (int i = 0; i < 12; i++) if (Physics.Raycast(p + Vector3.up * 0.9f, Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward, 1.3f, 1, QueryTriggerInteraction.Ignore)) walls++;
                    if (walls < 5 || spots.Any(x => (x.at - p).sqrMagnitude < 0.5f)) continue;
                    if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out hit, 28.6f, 1, QueryTriggerInteraction.Ignore) && !Open(p)) continue; // inside of a stone or a house
                    spots.Add((p, k * 22.5f, walls));
                }
            var chosen = spots.OrderByDescending(x => x.walls).Take(most).ToArray();
            s_Log.AppendLine($"{stones.Length} stones, {spots.Count} corners, {chosen.Length} tried");
            for (var e = Settling(folder, chosen, 4, seconds, pictures); e.MoveNext();) yield return e.Current;
        }

        /// <summary>Stands still in every one of these places, looks this many ways, and tells how long it takes until the explorer can be seen.</summary>
        static IEnumerator Settling(string folder, (Vector3 at, float yaw, int walls)[] chosen, int ways, float seconds, int pictures)
        {
            int bad = 0, late = 0, all = 0;
            var times = new List<float>();
            foreach (var (at, yaw, walls) in chosen)
                for (int k = 0; k < ways; k++)
                {
                    s_Doing = $"place {all / ways + 1} of {chosen.Length}, {bad} bad views";
                    Player.Current.Teleport(at + Vector3.up * 0.03f, yaw + k * 360f / ways);
                    Cam.Rig.Snap();
                    float blind = 0f;
                    for (float t = 0f; t < seconds; t += Time.deltaTime) { yield return null; if (Hidden(out _)) blind = t; }
                    all++;
                    bool worse = Hidden(out string how);
                    times.Add(blind);
                    if (!worse && blind < 0.8f) continue;
                    if (worse) bad++; else late++;
                    Vector3 p = Player.Current.Position;
                    s_Log.AppendLine($"{(worse ? "BAD " : "late")} ({p.x:F1}, {p.y:F1}, {p.z:F1}) yaw {yaw + k * 360f / ways:F0} walls {walls}: {how}; {((CameraRig)Cam.Rig).Around().Split(';')[0]}");
                    if (worse && bad <= pictures) Shots.Game($"{folder}/{bad:00}_{p.x:F0}_{p.z:F0}_{k}.jpg", 640, 400);
                }
            times.Sort();
            s_Log.AppendLine($"{bad} of {all} views show the explorer badly for good, {late} for 0.8 s or longer; half of all are fine within {times[all / 2]:F2} s, 9 of 10 within {times[all * 9 / 10]:F2} s");
        }

        /// <summary>Stands beside things of every kind and looks all the way round, like somebody with a mouse. Tells beside which ones the lens gets pushed into the explorer, and by what.
        /// kinds: names of classes, or *. each: how many of a kind. pitch: how far down the view looks.</summary>
        public static string Round(string folder, string kinds = "*", int each = 2, float pitch = 12f, int pictures = 24, bool between = false)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = LookingRound(folder, kinds.Split(','), each, pitch, pictures, between);
            s_Doing = "looks round";
            return "it looks round";
        }

        static IEnumerator LookingRound(string folder, string[] kinds, int each, float pitch, int pictures, bool between)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            var things = Interactable.All.Where(i => i != null && !(i is Villager) && (kinds[0] == "*" || kinds.Contains(i.GetType().Name))).GroupBy(i => i.GetType().Name + " " + i.name)
                .SelectMany(g => g.OrderBy(i => (i.transform.position.x * 7.31f + i.transform.position.z * 3.17f) % 1f).Take(each)).OrderBy(i => i.GetType().Name).ToArray();
            var places = new List<(string name, Vector3 spot, Vector3 face)>();
            foreach (var it in things)
            {
                if (it == null) continue;
                Vector3 f = it.Focus, spot = Vector3.zero, face = Vector3.zero;
                bool free = false;
                foreach (float away in new[] { 0.9f, 1.3f, 1.8f })
                    for (int side = 0; side < 8 && !free; side++)
                    {
                        Vector3 way = Quaternion.Euler(0f, side * 45f + 10f, 0f) * Vector3.forward, at = f + way * away;
                        if (!Physics.Raycast(new Vector3(at.x, f.y + 0.9f, at.z), Vector3.down, out RaycastHit hit, 4f, 1, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.75f) continue;
                        if (Island.WaterLevel(at.x, at.z, out _) > hit.point.y + 0.6f || Physics.CheckCapsule(hit.point + Vector3.up * 0.5f, hit.point + Vector3.up * 1.25f, 0.24f, 1, QueryTriggerInteraction.Ignore)) continue;
                        spot = hit.point; face = -way; free = true;
                    }
                if (free) places.Add(($"{it.GetType().Name} {it.name}", spot, face));
            }
            s_Log.AppendLine($"{things.Length} things");
            for (var e = Circles(folder, places, pitch, pictures, between); e.MoveNext();) yield return e.Current;
        }

        /// <summary>Swims to and fro under a pier while the view turns, like somebody who looks for the way out. Tells how long the explorer could not be seen, and where.
        /// around: "x z radius". seed: another number is another way.</summary>
        public static string Swim(string folder, string around = "6 -262 5", float seconds = 90f, int seed = 1, int pictures = 12)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            var w = around.Split(' ').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            s_Play = Swimming(folder, new Vector2(w[0], w[1]), w[2], seconds, new System.Random(seed), pictures);
            s_Doing = "swims";
            return "it swims";
        }

        static IEnumerator Swimming(string folder, Vector2 middle, float radius, float seconds, System.Random dice, int pictures)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            var me = (PlayerActor)Player.Current;
            var rig = (CameraRig)Cam.Rig;
            me.Teleport(new Vector3(middle.x, (WaterSurface.TryGet(new Vector3(middle.x, 0f, middle.y), out float level, out _) ? level : 0f) - 1.1f, middle.y), R(0f, 360f));
            Cam.Rig.Snap();
            float all = 0f, gone = 0f, spell = 0f, longest = 0f, swims = 0f;
            int spells = 0, shots = 0;
            while (all < seconds)
            {
                // a while in one direction, more or less towards the middle when far from it, and the view turned a little or a lot now and then
                Vector2 off = middle - new Vector2(me.Position.x, me.Position.z);
                float yaw = off.magnitude > radius ? Mathf.Atan2(off.x, off.y) * Mathf.Rad2Deg + R(-40f, 40f) : R(0f, 360f), len = R(0.5f, 2.6f), look = R(0f, 1f) < 0.6f ? R(-1f, 1f) : 0f, lookFor = R(0.2f, 0.9f), up = R(0f, 1f) < 0.25f ? R(-0.5f, 0.5f) : 0f;
                bool rests = R(0f, 1f) < 0.3f;
                for (float t = 0f; t < len; t += Time.deltaTime)
                {
                    float way = Mathf.DeltaAngle(rig.Yaw, yaw) * Mathf.Deg2Rad;
                    GameInput.FakeMove = rests ? Vector2.zero : new Vector2(Mathf.Sin(way), Mathf.Cos(way));
                    GameInput.FakeLook = t < lookFor ? new Vector2(look, up) : Vector2.zero;
                    yield return null;
                    all += Time.deltaTime;
                    if (me.State == MoveState.Swim) swims += Time.deltaTime;
                    if (pictures > 0 && (int)(all / 8f) != (int)((all - Time.deltaTime) / 8f)) Shots.Game($"{folder}/t{all:000}.jpg", 640, 400);
                    bool sky = Camera.main.transform.forward.y > 0.42f; // whoever looks up there on purpose does not look for the explorer
                    bool bad = !sky && (LensCheck.Unseen() != null || Hidden(out _));
                    if (!bad)
                    {
                        if (spell > 0.4f) { spells++; s_Log.AppendLine($"{all:F1} s: could not be seen for {spell:F1} s"); }
                        spell = 0f;
                        continue;
                    }
                    gone += Time.deltaTime;
                    spell += Time.deltaTime;
                    longest = Mathf.Max(longest, spell);
                    if (spell < 0.5f || spell - Time.deltaTime >= 0.5f) continue;
                    Vector3 eye = Camera.main.transform.position, head = me.Head.position;
                    s_Log.AppendLine($"{all:F1} s, feet {me.Position.ToString("F1")}, lens {eye.ToString("F1")}, {(eye - head).magnitude:F1} m from the head, {LensCheck.Unseen() ?? "hidden"}, {LensCheck.Moment()}{(LensCheck.Buried(eye, out string what) ? ", in " + what : "")}");
                    if (shots++ < pictures) Shots.Game($"{folder}/{shots:00}.jpg", 640, 400);
                }
            }
            GameInput.FakeMove = null;
            GameInput.FakeLook = null;
            s_Log.AppendLine($"{all:F0} s, {swims:F0} of them in the water: out of sight for {gone:F1} s, {spells} times longer than 0.4 s, at most {longest:F1} s");
        }

        /// <summary>Uses things of every kind outdoors from two sides and watches three seconds: is the explorer in sight, is the lens in the open?</summary>
        public static string Use(string folder, string kinds = "*", int each = 1, int pictures = 24)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = Using(folder, kinds.Split(','), each, pictures);
            s_Doing = "uses things";
            return "it uses things";
        }

        static IEnumerator Using(string folder, string[] kinds, int each, int pictures)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            var things = Interactable.All.Where(i => i != null && i.Room == null && !(i is Villager) && !(i is Door) && (kinds[0] == "*" || kinds.Contains(i.GetType().Name))).GroupBy(i => i.GetType().Name + " " + i.name)
                .SelectMany(g => g.OrderBy(i => (i.transform.position.x * 7.31f + i.transform.position.z * 3.17f) % 1f).Take(each)).OrderBy(i => i.GetType().Name + i.name).ToArray();
            int used = 0, tight = 0, stuck = 0, unseen = 0, shots = 0, tried = 0;
            foreach (var it in things)
            {
                s_Doing = $"{++tried} of {things.Length}, {used} used, {tight} tight";
                int sides = 0;
                for (int k = 0; k < 16 && sides < 2 && it != null && it.Available; k++)
                {
                    Vector3 f = it.Focus, way = Quaternion.Euler(0f, k * 157.5f + 10f, 0f) * Vector3.forward, at = f + way * (k < 8 ? 0.8f : 1.2f);
                    if (!Physics.Raycast(new Vector3(at.x, f.y + 0.9f, at.z), Vector3.down, out RaycastHit hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.75f) continue;
                    if (Island.WaterLevel(at.x, at.z, out _) > hit.point.y + 0.6f || Physics.CheckCapsule(hit.point + Vector3.up * 0.5f, hit.point + Vector3.up * 1.25f, 0.24f, 1, QueryTriggerInteraction.Ignore)) continue;
                    Player.Current.Teleport(hit.point + Vector3.up * 0.03f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg);
                    Cam.Rig.Snap();
                    for (var e = Wait(0.6f); e.MoveNext();) yield return null;
                    if (Interactor.Target != it) continue;
                    sides++;
                    used++;
                    float inside = 0f, hidden = 0f, buried = 0f, all = 0f;
                    string where = "";
                    for (float t = 0f; t < 3f; t += Time.deltaTime)
                    {
                        GameInput.FakeInteract = t < 0.08f;
                        yield return null;
                        if (Cam.Rig.InFilm) break;
                        all += Time.deltaTime;
                        bool near = Player.Current.Head != null && (Camera.main.transform.position - Player.Current.Head.position).magnitude < 0.6f;
                        if (near) inside += Time.deltaTime;
                        if (Hidden(out _)) hidden += Time.deltaTime;
                        if (LensCheck.Buried(Camera.main.transform.position, out string what)) { buried += Time.deltaTime; where = what; }
                    }
                    GameInput.FakeInteract = false;
                    if (inside > 0.15f) tight++;
                    if (buried > 0.1f) stuck++;
                    if (hidden > 0.8f) unseen++;
                    if (inside > 0.15f || buried > 0.1f || hidden > 0.8f)
                    {
                        s_Log.AppendLine($"{it.GetType().Name} {it.name} from {k}: {inside:F1} s inside of the explorer, {hidden:F1} s hidden{(buried > 0.1f ? $", {buried:F1} s in {where}" : "")} (of {all:F1} s)");
                        if (shots++ < pictures) Shots.Game($"{folder}/{it.GetType().Name}_{it.name}_{k}.jpg".Replace(' ', '_'), 640, 400);
                    }
                    if (HandItem.Current != null) HandItem.Current.Drop();
                    for (int n = 0; n < 5 && Player.Current.State == MoveState.Attached; n++)
                    {
                        GameInput.FakeJump = true;
                        for (var e = Wait(0.1f); e.MoveNext();) yield return null;
                        GameInput.FakeJump = false;
                        for (var e = Wait(1f); e.MoveNext();) yield return null;
                    }
                }
            }
            s_Log.AppendLine($"{used} uses of {things.Length} things: {tight} with the lens inside of the explorer, {unseen} with the explorer hidden for more than 0.8 s, {stuck} with the lens in something solid");
        }

        /// <summary>Stands still on every porch, looking eight ways: how long until the explorer can be seen?</summary>
        public static string PorchRest(string folder, float seconds = 1.2f, int pictures = 24)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = RestingOnPorches(folder, seconds, pictures);
            s_Doing = "goes to the porches";
            return "it rests on the porches";
        }

        static IEnumerator RestingOnPorches(string folder, float seconds, int pictures)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            var chosen = PorchSpots().Select((p, i) => (p.spot, Mathf.Atan2(p.face.x, p.face.z) * Mathf.Rad2Deg, i)).ToArray();
            for (var e = Settling(folder, chosen, 8, seconds, pictures); e.MoveNext();) yield return e.Current;
        }

        /// <summary>The same in front of every house one can walk into: close to the door, in the middle and on both sides of it, where roof, posts and walls leave the lens little room.</summary>
        public static string Porches(string folder, float pitch = 12f, int pictures = 24)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = OnPorches(folder, pitch, pictures);
            s_Doing = "goes to the porches";
            return "it goes to the porches";
        }

        static IEnumerator OnPorches(string folder, float pitch, int pictures)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            for (var e = Circles(folder, PorchSpots(), pitch, pictures, false); e.MoveNext();) yield return e.Current;
        }

        static List<(string name, Vector3 spot, Vector3 face)> PorchSpots()
        {
            var places = new List<(string name, Vector3 spot, Vector3 face)>();
            foreach (var d in Object.FindObjectsByType<Door>(FindObjectsInactive.Exclude).OrderBy(d => d.name))
            {
                Vector3 far = d.transform.forward; far.y = 0f;
                if (!d.name.StartsWith("House")) continue;
                foreach (float away in new[] { 0.5f, 1.1f, 1.7f })
                    foreach (float side in new[] { -0.75f, 0f, 0.75f })
                    {
                        Vector3 at = d.Focus + far * away + Vector3.Cross(Vector3.up, far) * side;
                        float y = Island.Height(at.x, at.z);
                        if (Physics.Raycast(new Vector3(at.x, d.Focus.y + 0.3f, at.z), Vector3.down, out RaycastHit hit, 4f, 1, QueryTriggerInteraction.Ignore)) y = Mathf.Max(y, hit.point.y);
                        at.y = y;
                        if (Physics.CheckCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.25f, 0.24f, 1, QueryTriggerInteraction.Ignore)) continue;
                        places.Add(($"{d.name} {away:F1} out {side:+0.0;-0.0;0} aside", at, -far));
                    }
            }
            return places;
        }

        static IEnumerator Circles(string folder, List<(string name, Vector3 spot, Vector3 face)> places, float pitch, int pictures, bool between)
        {
            var found = new List<(float share, string text)>();
            int tried = 0, shots = 0;
            foreach (var (name, spot, face) in places)
            {
                tried++;
                s_Doing = $"{tried} of {places.Count}, {found.Count} noted";
                string file = name.Replace(' ', '_');
                Player.Current.Teleport(spot + Vector3.up * 0.03f, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg);
                Cam.Rig.Snap();
                for (var e = Wait(0.5f); e.MoveNext();) yield return null;
                float turned = 0f, last = Cam.Rig.Yaw, nearest = 99f;
                int frames = 0, near = 0;
                string why = "";
                bool shot = false, half = false;
                for (float t = 0f; t < 9f && turned < 360f; t += Time.deltaTime)
                {
                    GameInput.FakeLook = new Vector2(0.45f, Mathf.Clamp((((CameraRig)Cam.Rig).HandPitch - pitch) * 0.03f, -0.4f, 0.4f));
                    yield return null;
                    turned += Mathf.Abs(Mathf.DeltaAngle(last, Cam.Rig.Yaw));
                    last = Cam.Rig.Yaw;
                    frames++;
                    if (between && turned - Mathf.Abs(Cam.Rig.Yaw - last) <= 180f && turned > 172f && turned < 190f && !half) { half = true; Shots.Game($"{folder}/between_{file}.jpg", 640, 400); }
                    float d = Player.Current.Head != null ? (Camera.main.transform.position - Player.Current.Head.position).magnitude : 9f;
                    if (d >= 1.25f) continue;
                    near++;
                    if (d < nearest) { nearest = d; string round = ((CameraRig)Cam.Rig).Around(); why = round.Substring(0, Mathf.Min(round.Length, 330)).Replace('\n', ' '); }
                    if (shot || shots >= pictures || d > 0.8f) continue;
                    shot = true;
                    shots++;
                    Shots.Game($"{folder}/{file}_{spot.x:F0}_{spot.z:F0}.jpg", 640, 400);
                }
                GameInput.FakeLook = null;
                if (near > 0) found.Add(((float)near / frames, $"{100f * near / frames,3:F0} % of {turned:F0}\u00b0 near, nearest {nearest:F2} m: {name} at ({spot.x:F1}, {spot.y:F1}, {spot.z:F1}); {why}"));
            }
            s_Log.AppendLine($"{tried} tried, {found.Count} with the lens nearer than 1.25 m to the head at some moment, {found.Count(x => x.share > 0.05f)} for more than 5 % of the way round");
            foreach (var x in found.OrderByDescending(x => x.share)) s_Log.AppendLine(x.text);
        }

        /// <summary>What can stop the lens, by kind: how wide and high it is, and whether it can thin out when it is in the way.</summary>
        public static string Stoppers(float from = 1.1f, float to = 6f)
        {
            var seen = new Dictionary<string, (int n, Vector3 size, string how)>();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
            {
                if (c.isTrigger || !c.enabled || c.gameObject.layer != 0) continue;
                Vector3 size = c.bounds.size;
                float wide = Mathf.Max(size.x, size.z);
                if (wide < from || wide > to) continue;
                Transform prop = c.transform;
                while (prop.parent != null && prop.parent.parent != null) prop = prop.parent;
                var filter = prop.GetComponentInChildren<MeshFilter>();
                string kind = filter != null && filter.sharedMesh != null ? filter.sharedMesh.name : prop.name;
                string how = string.Join("+", prop.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.shader.name.Replace("Stillwind/", "")).Distinct().OrderBy(x => x));
                string key = $"{kind} {how}";
                seen.TryGetValue(key, out var was);
                seen[key] = (was.n + 1, Vector3.Max(was.size, size), how);
            }
            return string.Join("\n", seen.OrderBy(x => Mathf.Max(x.Value.size.x, x.Value.size.z)).Select(x => $"{x.Value.n,4} x {x.Value.size.x:F1} {x.Value.size.y:F1} {x.Value.size.z:F1}  {x.Key}"));
        }

        /// <summary>There is a way out: some line of sight leads eight metres away.</summary>
        static bool Open(Vector3 p)
        {
            for (int i = 0; i < 24; i++)
            {
                Vector3 far = p + Quaternion.Euler(-25f, i * 15f, 0f) * Vector3.forward * 8f;
                if (Clear(p + Vector3.up * 0.9f, far) && Clear(far, p + Vector3.up * 0.9f)) return true;
            }
            return false;
        }

        /// <summary>Hardly to be seen: too near, or behind something from the hips up.</summary>
        internal static bool Hidden(out string how)
        {
            Vector3 eye = Camera.main.transform.position, p = Player.Current.Position;
            float d = Vector3.Distance(eye, p + Vector3.up * 1.1f);
            bool hips = Clear(eye, p + Vector3.up * 0.8f), head = Clear(eye, p + Vector3.up * 1.35f);
            Vector3 v = Camera.main.WorldToViewportPoint(p + Vector3.up * 1.1f);
            bool inside = v.z > 0f && v.x > 0.05f && v.x < 0.95f && v.y > 0.02f && v.y < 0.98f;
            how = $"{d:F1} m{(hips ? "" : ", hips hidden")}{(head ? "" : ", head hidden")}{(inside ? "" : ", out of the picture")}";
            return d < 1.05f || !hips && !head || !inside;
        }

        // ---- one moment, frame by frame
        static readonly StringBuilder s_Near = new StringBuilder();
        static float s_WatchEnds, s_Nearest;
        static int s_Seen;

        /// <summary>Notes for so many seconds every frame in which the lens is nearer to the explorer's head than this. Watched tells.</summary>
        public static string Watch(float seconds, float near = 1.6f)
        {
            s_Near.Clear(); s_Nearest = 99f; s_Seen = 0; s_WatchEnds = Time.time + seconds;
            EditorApplication.CallbackFunction look = null;
            int last = -1;
            look = () =>
            {
                if (!Application.isPlaying || Time.time > s_WatchEnds) { EditorApplication.update -= look; return; }
                if (Time.frameCount == last || !Player.Exists || Player.Current.Head == null || Camera.main == null) return;
                last = Time.frameCount;
                s_Seen++;
                float far = (Camera.main.transform.position - Player.Current.Head.position).magnitude;
                s_Nearest = Mathf.Min(s_Nearest, far);
                if (far < near && s_Near.Length < 6000)
                {
                    string why = ((CameraRig)Cam.Rig).Around();
                    s_Near.AppendLine($"{Time.time:F2} s: {far:F2} m, {why.Substring(0, Mathf.Min(why.Length, 420)).Replace('\n', ' ')}");
                }
            };
            EditorApplication.update += look;
            return "watches";
        }
        public static string Watched() => $"{s_Seen} frames, nearest {s_Nearest:F2} m\n{s_Near}";

        /// <summary>Lets the game run as fast as the Mac can draw, 30 pictures to a second of play.</summary>
        public static string Fast(bool on) { Time.captureDeltaTime = on ? 1f / 30f : 0f; return on ? "fast" : "real time"; }

        /// <summary>Puts the player down at "x z" and lets the journey robot run to these places of the map, over stock and stone.</summary>
        public static string Run(string folder, string from, string legs, float every = 3f, float most = 200f, int width = 640, int height = 400)
        {
            Directory.CreateDirectory(folder);
            s_Log.Clear();
            Time.captureDeltaTime = 1f / 30f;
            s_Play = Running(folder, from, legs, every, most, width, height);
            s_Doing = "running";
            return "it runs to " + legs;
        }

        static IEnumerator Running(string folder, string from, string legs, float every, float most, int width, int height)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            var w = from.Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Bot.PutDown(w[0], w[1], 0f);
            for (var e = Wait(0.8f); e.MoveNext();) yield return null;
            var robot = JourneyBot.Begin(legs, true);
            var mine = new Tally();
            float time = 0f, picture = every;
            int n = 0;
            while (robot != null && !robot.Done && time < most)
            {
                yield return null;
                time += Time.deltaTime;
                if (!Game.Playing) continue;
                mine.Add();
                if (time < picture) continue;
                picture += every;
                Vector3 p = Player.Current.Position;
                Shots.Game($"{folder}/{n++:000}_{p.x:F0}_{p.z:F0}.jpg", width, height);
            }
            s_Log.AppendLine($"to {legs} in {time:F0} s: {mine}");
            foreach (string x in mine.nearest.Take(12)) s_Log.AppendLine("   " + x);
            if (robot != null) { s_Log.AppendLine(robot.Log); Object.Destroy(robot.gameObject); }
            GameInput.FakeMove = GameInput.FakeLook = null; GameInput.FakeSprint = GameInput.FakeJump = false;
        }

        sealed class Faded_ { public string name; public bool gone; public float back = -1f, most; public int times; }
        static Dictionary<object, Faded_> s_Fades;
        static readonly List<(float back, string line)> s_Quick = new List<(float, string)>();
        static float s_FadeTime;
        static Veil s_Veil;

        /// <summary>From now on it writes down which small things fade before the lens, and when. Faded() tells about it.</summary>
        public static string Fades() { s_Fades = new Dictionary<object, Faded_>(); s_Quick.Clear(); s_FadeTime = 0f; return "it watches what fades"; }

        static void Fading()
        {
            if (s_Veil == null) s_Veil = Object.FindAnyObjectByType<Veil>();
            if (!Player.Exists || !Game.Playing || s_Veil == null) return;
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            s_FadeTime += Time.deltaTime;
            foreach (object it in ((IDictionary)typeof(Veil).GetField("m_Compact", any).GetValue(s_Veil)).Values)
            {
                if (it == null) continue;
                float left = (float)it.GetType().GetField("Left", any).GetValue(it);
                if (!s_Fades.TryGetValue(it, out var f))
                {
                    if (left > 0.15f) continue;
                    var of = (Transform)it.GetType().GetField("of", any).GetValue(it);
                    s_Fades[it] = f = new Faded_ { name = of == null ? "?" : $"{of.name} ({of.position.x:F0}, {of.position.z:F0})" };
                }
                if (f.gone) { if (left > 0.15f) { f.gone = false; f.back = s_FadeTime; f.most = left; } continue; }
                f.most = Mathf.Max(f.most, left);
                if (left > 0.15f) continue;
                f.gone = true;
                f.times++;
                Vector3 me = Player.Current.Position;
                if (f.back >= 0f && f.most > 0.4f && s_FadeTime - f.back < 1f) s_Quick.Add((s_FadeTime - f.back, $"{f.name}: back for {s_FadeTime - f.back:F2} s, up to {f.most:F2}, explorer at ({me.x:F1}, {me.z:F1})"));
            }
        }

        /// <summary>How often small things faded, and which of them came back and went again within a second, so that one saw it: that is what flickering looks like.</summary>
        public static string Faded(int most = 12)
        {
            if (s_Fades == null) return "nobody watched";
            return $"in {s_FadeTime:F0} s {s_Fades.Values.Sum(f => f.times)} times something small faded, {s_Fades.Count} different things; {s_Quick.Count} times one came back and went again within a second, visibly\n"
                + string.Join("\n", s_Quick.OrderBy(q => q.back).Take(most).Select(q => "  " + q.line));
        }

        /// <summary>Everything that still gets a dotted hole instead of fading as a whole: model, how many, size, and whether it is cloth, a deck or a hull.</summary>
        public static string Loose()
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
            var veil = Object.FindAnyObjectByType<Veil>();
            var found = new SortedDictionary<string, (int n, string what)>();
            var seen = new HashSet<object>();
            foreach (object list in ((IDictionary)typeof(Veil).GetField("m_Cells", any).GetValue(veil)).Values)
                foreach (object t in (IEnumerable)list)
                {
                    if (!seen.Add(t)) continue;
                    object Of(string name) => t.GetType().GetField(name, any).GetValue(t);
                    if (Of("Whole") != null || !(Of("Shown") is MeshRenderer r) || r == null) continue;
                    string mesh = r.TryGetComponent(out MeshFilter f) && f.sharedMesh != null ? f.sharedMesh.name : r.name;
                    Vector3 size = r.localBounds.size;
                    found.TryGetValue(mesh, out var had);
                    found[mesh] = (had.n + 1, $"{size.x:F1} x {size.y:F1} x {size.z:F1} m, {((Transform)Of("Prop")).name}, {(((bool)Of("Soft")) ? "soft " : "")}{((bool)Of("Big") ? "big " : "")}{Of("Way")}");
                }
            return string.Join("\n", found.Select(k => $"{k.Value.n} x {k.Key}: {k.Value.what}"));
        }

        /// <summary>Stands there, turns the view once round and writes down in every picture why that part is gone or not.</summary>
        public static string WhyFades(string part, float x, float z, float yaw)
        {
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = Why(part, x, z, yaw);
            s_Doing = "asks why";
            return "it turns";
        }

        static IEnumerator Why(string part, float x, float z, float yaw)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
            var veil = Object.FindAnyObjectByType<Veil>();
            Player.Current.Teleport(new Vector3(x, Island.Height(x, z) + 0.05f, z), yaw);
            Cam.Rig.Snap();
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            object it = null;
            foreach (object c in ((IDictionary)typeof(Veil).GetField("m_Compact", any).GetValue(veil)).Values)
                if (c != null && c.GetType().GetField("of", any).GetValue(c) is Transform of && of != null && of.name == part && (of.position - Player.Current.Position).sqrMagnitude < 36f) it = c;
            if (it == null) { s_Log.AppendLine("no such part near"); yield break; }
            object Of(string name) => it.GetType().GetField(name, any).GetValue(it);
            var between = typeof(Veil).GetMethod("Between", any);
            float turned = 0f, last = Cam.Rig.Yaw, t = 0f;
            while (t < 9f && turned < 360f)
            {
                GameInput.FakeLook = new Vector2(0.45f, Mathf.Clamp((((CameraRig)Cam.Rig).HandPitch - 12f) * 0.03f, -0.4f, 0.4f));
                yield return null;
                t += Time.deltaTime;
                turned += Mathf.Abs(Mathf.DeltaAngle(last, Cam.Rig.Yaw));
                last = Cam.Rig.Yaw;
                var b = (Bounds)it.GetType().GetMethod("Around", any).Invoke(it, null);
                Vector3 eye = Camera.main.transform.position;
                Bounds wide = b; wide.Expand(0.16f);
                s_Log.AppendLine($"{t:F2} yaw {last:F0} gone {Of("Gone")} left {Of("Left"):F2} clear {Of("Clear"):F2}; lens {Mathf.Sqrt(b.SqrDistance(eye)):F2} m away, between {between.Invoke(null, new object[] { wide, eye })}, reach {(eye - Player.Current.Position).magnitude:F1}, size {b.size}");
            }
            GameInput.FakeLook = null;
        }

        static IEnumerator Sloping(string folder, string spots, float walk, int width, int height)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            for (var e = Wait(0.5f); e.MoveNext();) yield return null;
            foreach (string spot in spots.Split(','))
            {
                var w = spot.Trim().Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                var mine = new Tally();
                for (int k = 0; k < 4; k++)
                {
                    float yaw = (w.Length > 2 ? w[2] : 0f) + k * 90f;
                    s_Doing = $"slope {w[0]} {w[1]} {yaw}";
                    Player.Current.Teleport(new Vector3(w[0], Island.Height(w[0], w[1]) + 0.05f, w[1]), yaw);
                    Cam.Rig?.Snap();
                    for (var e = Wait(0.2f); e.MoveNext();) yield return null;
                    for (var e = Wait(0.7f); e.MoveNext();) { if (Game.Playing) mine.Add(); yield return null; }
                    Shots.Game($"{folder}/{w[0]:F0}_{w[1]:F0}_{yaw:F0}_a.jpg", width, height);
                    if (walk <= 0f) continue;
                    GameInput.FakeMove = Vector2.up;
                    for (var e = Wait(walk); e.MoveNext();) { if (Game.Playing) mine.Add(); yield return null; }
                    Shots.Game($"{folder}/{w[0]:F0}_{w[1]:F0}_{yaw:F0}_b.jpg", width, height);
                    GameInput.FakeMove = null;
                }
                s_Log.AppendLine($"{spot.Trim()}: {mine}");
            }
        }
    }
}
