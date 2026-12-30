using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Looks at the dolphins: puts a swimmer out to sea, rides, leaps, and takes rows of pictures from beside them.</summary>
    public static class DolphinLab
    {
        static DolphinPod Pod => WildlifeSystem.Current != null ? WildlifeSystem.Current.Dolphins : null;

        /// <summary>A swimmer in deep water, looking this way (degrees).</summary>
        public static string Sea(float x = 165f, float z = -290f, float yaw = 200f)
        {
            Player.Current.Teleport(new Vector3(x, -1.1f, z), yaw);
            Cam.Rig?.Snap();
            return Tell();
        }

        /// <summary>No waiting: they set out now.</summary>
        public static string Now() { Inside("_patience", 0f); Inside("_rest", 0f); return "coming"; }
        static void Inside(string field, float value) => typeof(DolphinPod).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(Pod, value);
        static object Inside(string field) => typeof(DolphinPod).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(Pod);

        public static string Tell()
        {
            var pod = Pod;
            if (pod == null || pod.Count == 0) return "no dolphins";
            var s = new StringBuilder();
            Vector3 me = Player.Current.Position;
            s.Append($"{pod.Now}, waited {Inside("_wait"):F1} of {Inside("_patience"):F1}, open {Inside("_open")}, offer in {Inside("_offerIn"):F1}, step {Inside("_step")}, me {me} {Player.Current.State}, sea {SeaRoom.Depth(me.x, me.z):F1} m deep, prompt {(Interactor.Target != null ? Interactor.Target.Prompt : "-")}");
            var minds = (System.Array)Inside("_mind");
            for (int i = 0; i < pod.Count; i++)
            {
                var d = pod.Member(i);
                object task = minds.GetValue(i).GetType().GetField("Task").GetValue(minds.GetValue(i));
                s.Append($"\n  {i}{(d == pod.Friend ? "*" : " ")} {(d.Away ? "away" : task.ToString()),-7} {d.Leaping,-7} at {d.Position} far {Vector3.Distance(me, d.Position):F1} speed {d.Speed:F1} deep {d.Depth:F2} slope {d.Slope * 57.3f:F0} lean {d.Lean * 57.3f:F0} yaw {d.Yaw * 57.3f:F0} {(d.Concealed ? "hidden" : "")}");
            }
            return s.ToString();
        }

        /// <summary>For every direction of the compass (0 = north): where the beach ends, and how many metres out the dolphins come.</summary>
        public static string Shore()
        {
            var s = new StringBuilder("yaw: shore, open sea, metres to swim");
            for (int yaw = 0; yaw < 360; yaw += 15)
            {
                Vector3 way = SeaRoom.Way(yaw * Mathf.Deg2Rad);
                float shore = 0f, open = 0f;
                for (float m = 460f; m > 60f && shore == 0f; m -= 1f) if (SeaRoom.Depth(way.x * m, way.z * m) < 0.3f) shore = m;
                for (float m = shore; m < 460f && open == 0f; m += 1f) if (SeaRoom.Open(way * m, 14f, 3.4f)) open = m;
                s.Append($"\n{yaw}: {shore:F0}, {open:F0}, {open - shore:F0}");
            }
            return s.ToString();
        }

        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;

        /// <summary>The hour, and weather by the name it has in WeatherKind, at once.</summary>
        public static string Sky(float hour, string kind = "")
        {
            Clock.Hour = hour;
            Clock.Paused = true;
            if (kind.Length > 0)
            {
                object cycle = typeof(WeatherDirector).GetField("m_Cycle", Any).GetValue(WeatherDirector.Current);
                var turn = cycle.GetType().GetMethod("Turn", Any);
                turn.Invoke(cycle, new object[] { System.Enum.Parse(turn.GetParameters()[0].ParameterType, kind, true), 600f, 1f });
            }
            return $"hour {Clock.Hour:F1}, rain {Weather.Rain:F2}, fog {Weather.Fog:F2}";
        }

        /// <summary>Sits down in the rowing boat, which is out at sea all of a sudden.</summary>
        public static string Boat(float x = 120f, float z = -290f, float yaw = 180f)
        {
            var boat = Object.FindFirstObjectByType<Rowboat>();
            boat.transform.SetPositionAndRotation(new Vector3(x, 0.05f, z), Quaternion.Euler(0f, yaw, 0f));
            typeof(Rowboat).GetField("yaw", Any).SetValue(boat, yaw);
            Player.Current.Teleport(new Vector3(x + 1.6f, -1f, z), yaw);
            boat.Interact(Player.Current);
            Cam.Rig?.Snap();
            return Tell();
        }

        public static string Leap(float height = 2f) => Pod.Friend.Jump(height, 0.95f) ? "up" : "no";

        /// <summary>How far each palm is from what it holds, in centimetres.</summary>
        public static string Hands()
        {
            var ride = Pod.Ride.transform.parent;
            Transform fin = ride.Find("fin");
            Vector3 near = fin.Find("near hand").position, far = fin.Find("far hand").position;
            Transform body = Player.Current.Root;
            Vector3 r = Bank.Child(body, "hand_r").position, l = Bank.Child(body, "hand_l").position;
            float a = Mathf.Min(Vector3.Distance(r, near), Vector3.Distance(r, far)), b = Mathf.Min(Vector3.Distance(l, near), Vector3.Distance(l, far));
            return $"wrists {a * 100f:F0} and {b * 100f:F0} cm from the holds";
        }

        /// <summary>Opens the journal at the page of the dolphins.</summary>
        public static string Book(bool found)
        {
            if (found) Progress.Discover("dolphins");
            var root = Object.FindFirstObjectByType<UiRoot>();
            typeof(UiRoot).GetMethod("ToJournal", Any).Invoke(root, null);
            object journal = typeof(UiRoot).GetField("journal", Any).GetValue(root);
            var type = journal.GetType();
            var where = (Dictionary<string, int>)type.GetField("spreadOf", Any).GetValue(journal);
            type.GetField("spread", Any).SetValue(journal, where["dolphins"]);
            type.GetMethod("Settle", Any).Invoke(journal, new object[] { true });
            return $"spread {where["dolphins"]} of {((System.Collections.ICollection)type.GetField("pages", Any).GetValue(journal)).Count / 2}, {Journal.All.Count} pages in all";
        }

        public static string CloseBook() { typeof(UiRoot).GetMethod("ToPlay", Any).Invoke(Object.FindFirstObjectByType<UiRoot>(), null); return Game.Mode.ToString(); }

        /// <summary>The white water that lies on the sea right now, seen from the one with the fin: metres behind it, to its right, above the sea, size, age, alpha.</summary>
        public static string Foam()
        {
            object water = typeof(DolphinPod).GetField("_spray", Any).GetValue(Pod);
            var foam = (ParticleSystem)water.GetType().GetField("_foam", Any).GetValue(water);
            var all = new ParticleSystem.Particle[600];
            int n = foam.GetParticles(all);
            Dolphin d = Pod.Friend;
            Quaternion back = Quaternion.Inverse(Quaternion.Euler(0f, d.Yaw * Mathf.Rad2Deg, 0f));
            var s = new StringBuilder($"{n} patches, depth test {foam.GetComponent<ParticleSystemRenderer>().sharedMaterial.GetFloat("_ZTest")}");
            for (int i = 0; i < n; i++)
            {
                Vector3 p = back * (all[i].position - d.Position);
                s.Append(string.Format(CultureInfo.InvariantCulture, "\n{0:F2} {1:F2} {2:F2} size {3:F2} age {4:F2} alpha {5}", -p.z, p.x, all[i].position.y - d.Level, all[i].GetCurrentSize(foam), 1f - all[i].remainingLifetime / all[i].startLifetime, all[i].GetCurrentColor(foam).a));
            }
            return s.ToString();
        }

        /// <summary>Gives one of them something to do: Peek, Under, Round, Offer.</summary>
        public static string Do(int who, string task)
        {
            var set = typeof(DolphinPod).GetMethod("Set", Any);
            set.Invoke(Pod, new object[] { who, System.Enum.Parse(set.GetParameters()[1].ParameterType, task) });
            s_Who = who;
            return Tell();
        }

        /// <summary>Whom the pictures follow: 0, 1, 2, or -1 for the one with the fin.</summary>
        public static string Who(int who) { s_Who = who; return "looking at " + who; }
        static int s_Who = -1;
        static Dolphin Star => s_Who < 0 ? Pod.Friend : Pod.Member(s_Who);

        // ---------------------------------------------------------------- how long it takes
        static Unity.Profiling.ProfilerRecorder s_Think, s_Write, s_Garbage, s_Frame;

        public static string Clocks()
        {
            const Unity.Profiling.ProfilerRecorderOptions all = Unity.Profiling.ProfilerRecorderOptions.Default;
            s_Think = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "Wildlife.Think", 200, all);
            s_Write = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "Wildlife.Write", 200, all);
            s_Garbage = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 200, all);
            s_Frame = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, "Main Thread", 200, all);
            return "counting";
        }

        public static string Clocked()
        {
            string One(ref Unity.Profiling.ProfilerRecorder r, string name, double unit)
            {
                var all = new List<double>();
                for (int i = 0; i < r.Count; i++) all.Add(r.GetSample(i).Value * unit);
                r.Dispose();
                if (all.Count == 0) return $"{name}: nothing";
                all.Sort();
                double sum = 0;
                foreach (double v in all) sum += v;
                return string.Format(CultureInfo.InvariantCulture, "{0}: middle {1:F3}, mean {2:F3}, most {3:F3} ({4} frames)", name, all[all.Count / 2], sum / all.Count, all[all.Count - 1], all.Count);
            }
            return string.Join("\n", One(ref s_Think, "Wildlife.Think ms", 1e-6), One(ref s_Write, "Wildlife.Write ms", 1e-6), One(ref s_Garbage, "garbage bytes", 1), One(ref s_Frame, "main thread ms", 1e-6));
        }

        // ---------------------------------------------------------------- rows of pictures
        static string s_Folder;
        static float s_Every, s_Next, s_Side, s_Far, s_High, s_Fov, s_Until, s_LeapAt;
        static int s_W, s_H, s_N;
        static bool s_Mine, s_Rider;
        static readonly StringBuilder s_Log = new StringBuilder();

        /// <summary>Pictures from beside the one with the fin. side: degrees around it, 90 is its right. high: metres above the sea. leapAt: seconds until it is told to leap, or below zero.</summary>
        public static string Row(string folder, float seconds, float every, float side = 90f, float far = 6f, float high = 1f, float fov = 45f, float leapAt = -1f, bool rider = false, int w = 640, int h = 400)
        {
            s_Folder = folder; s_Until = Time.time + seconds; s_Every = every; s_Next = Time.time; s_Side = side; s_Far = far; s_High = high; s_Fov = fov; s_W = w; s_H = h; s_N = 0;
            s_LeapAt = leapAt < 0f ? -1f : Time.time + leapAt; s_Mine = false; s_Rider = rider;
            s_Log.Clear();
            Time.captureDeltaTime = 1f / 60f;
            EditorApplication.update -= Roll;
            EditorApplication.update += Roll;
            return "rolling";
        }

        /// <summary>The same through the eyes of the player's own camera.</summary>
        public static string Eyes(string folder, float seconds, float every, float leapAt = -1f, int w = 960, int h = 600)
        {
            Row(folder, seconds, every, leapAt: leapAt, w: w, h: h);
            s_Mine = true;
            return "rolling";
        }

        public static string Rolling() => s_Folder == null ? "done" : $"{s_N} so far, {s_Until - Time.time:F1} s to go";
        public static string Numbers() => s_Log.ToString();

        static void Roll()
        {
            if (!Application.isPlaying || Time.time > s_Until || Pod == null)
            {
                Time.captureDeltaTime = 0f;
                s_Folder = null;
                EditorApplication.update -= Roll;
                return;
            }
            if (s_LeapAt > 0f && Time.time >= s_LeapAt) { s_LeapAt = -1f; if (Pod.Ride.Ridden) Bot.Jump(2); else Leap(); }
            if (Time.time < s_Next) return;
            s_Next += s_Every;
            Dolphin d = Star;
            string file = $"{s_Folder}/{s_N++:000}.jpg";
            if (s_Mine) Shots.Game(file, s_W, s_H);
            else
            {
                Vector3 at = s_Rider ? Player.Current.Position : d.Position, look = d.World(new Vector3(0f, 0f, -0.2f));
                Quaternion round = Quaternion.Euler(0f, d.Yaw * Mathf.Rad2Deg + s_Side, 0f);
                Vector3 from = new Vector3(at.x, s_High, at.z) + round * Vector3.forward * s_Far;
                look.y = Mathf.Lerp(s_High, look.y, s_High < 0f ? 1f : 0.65f);
                Shots.One(file, from, look, s_Fov, s_W, s_H);
            }
            s_Log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} t {1:F2} {2} y {3:F2} v {4:F1} climb {5:F1} slope {6:F0} lean {7:F0} {8}", s_N - 1, Time.time, d.Leaping, d.Position.y, d.Speed, d.Climb, d.Slope * 57.3f, d.Lean * 57.3f, Pod.Ride.Ridden ? Hands() : ""));
        }

        // ---------------------------------------------------------------- numbers of every frame
        static readonly List<string> s_Lines = new List<string>();
        static float s_End;

        /// <summary>Writes the movement of every frame for some seconds into a file, to look for jerks.</summary>
        public static string Track(string file, float seconds, float step = 1f / 60f)
        {
            s_Lines.Clear();
            s_Lines.Add("t,x,y,z,slope,yaw,lean,rx,ry,rz,cx,cy,cz,hop,speed");
            s_End = Time.time + seconds;
            Time.captureDeltaTime = step;
            float last = -1f;
            EditorApplication.CallbackFunction each = null;
            each = () =>
            {
                if (!Application.isPlaying || Time.time > s_End)
                {
                    EditorApplication.update -= each;
                    Time.captureDeltaTime = 0f;
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file)));
                    System.IO.File.WriteAllLines(file, s_Lines);
                    s_End = -1f;
                    return;
                }
                if (Time.time == last) return;
                last = Time.time;
                Dolphin d = Pod.Friend;
                Vector3 r = Bank.Child(Player.Current.Root, "chest").position, c = Camera.main.transform.position;
                s_Lines.Add(string.Format(CultureInfo.InvariantCulture, "{0:F4},{1:F4},{2:F4},{3:F4},{4:F3},{5:F3},{6:F3},{7:F4},{8:F4},{9:F4},{10:F4},{11:F4},{12:F4},{13},{14:F3}",
                    Time.time, d.Position.x, d.Position.y, d.Position.z, d.Slope * 57.3f, d.Yaw * 57.3f, d.Lean * 57.3f, r.x, r.y, r.z, c.x, c.y, c.z, (int)d.Leaping, d.Speed));
            };
            EditorApplication.update += each;
            return "writing";
        }

        public static string Tracking() => s_End < 0f ? "done" : $"{s_End - Time.time:F1} s to go";
    }
}
