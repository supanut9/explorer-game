using System.Text;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Plays the game in place of a person: walks, looks, jumps and presses buttons. Driven from outside through Remote.</summary>
    public static class Bot
    {
        const string Skip = "Stillwind.SkipTitle", Folder = "Stillwind.SaveFolder";
        static bool s_Going, s_Sprint;
        static Vector3 s_Goal;
        static float s_Near, s_Since, s_Stuck, s_LastWay;
        static float? s_LookYaw;
        static int s_JumpUntil, s_InteractUntil, s_UseUntil;
        static readonly StringBuilder s_Log = new StringBuilder();

        /// <summary>Begin in the game itself from the next play mode on, without title and saved journey.</summary>
        public static string Quick(bool on) { SessionState.SetBool(Skip, on); return on ? "no title" : "with title"; }

        /// <summary>The picture of a hidden Editor takes the shape of a window nobody sees, and that changes when a screen is plugged in or out.</summary>
        public static string Window(int w = 1280, int h = 800)
        {
            PlayModeWindow.GetRenderingResolution(out uint x, out uint y);
            string was = $"{x} x {y}";
            PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "Stillwind");
            PlayModeWindow.GetRenderingResolution(out x, out y);
            return $"was {was}, now {x} x {y}, the screen says {Screen.width} x {Screen.height}";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            UiRoot.SkipTitle = SessionState.GetBool(Skip, false);
            string folder = SessionState.GetString(Folder, "");
            if (folder.Length > 0) SaveSystem.Folder = folder;
            s_Going = false; s_Board = 0; s_Traced = 0f; s_LookYaw = null; s_JumpUntil = s_InteractUntil = s_UseUntil = 0; s_Log.Clear();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            Interactor.TargetChanged += t => Note(t != null ? $"near: {t.name} \"{t.Prompt}\"" : "near: nothing");
            Progress.Discovered += d => Note($"journal: {d.Id}");
            Progress.LandmarkWoken += l => Note($"awake: {l}");
            Game.ModeChanged += (a, b) => Note($"mode: {a} to {b}");
        }

        /// <summary>Keeps saves and settings somewhere else from the next play mode on. Nothing: back to the usual place.</summary>
        /// <summary>From now on the tests run as on a computer that draws this many pictures a second. 30 is usual.</summary>
        public static string Pictures(float aSecond = 30f) { SessionState.SetFloat("Stillwind.Pictures", aSecond); return $"tests at {aSecond} pictures a second"; }

        public static string Saves(string folder = "") { SessionState.SetString(Folder, folder); return folder.Length > 0 ? "saves go to " + folder : "saves go to the usual place"; }

        static void Note(string s) => s_Log.AppendLine($"{Time.time,7:F2}  {s}");

        /// <summary>Walks toward a spot on the map until it is this near.</summary>
        public static string Go(float x, float z, float near = 1.2f, bool sprint = false)
        {
            s_Goal = new Vector3(x, 0f, z); s_Near = near; s_Sprint = sprint; s_Going = true; s_Since = Time.time; s_Stuck = 0f; s_LastWay = float.MaxValue;
            return Status();
        }

        public static string Halt() { s_Going = false; GameInput.FakeMove = null; GameInput.FakeSprint = false; return Status(); }

        /// <summary>Holds a direction of the stick, x right and y forward. Halt lets go.</summary>
        public static string Stick(float x, float y, bool sprint = false) { s_Going = false; GameInput.FakeMove = new Vector2(x, y); GameInput.FakeSprint = sprint; return Status(); }
        /// <summary>Rain or a clear sky, at once and for five minutes.</summary>
        public static string Weather(string kind = "Shower") { WeatherDirector.Current.Turn((WeatherKind)System.Enum.Parse(typeof(WeatherKind), kind), 300f, 0.5f); return kind; }
        public static string Look(float yaw) { s_LookYaw = yaw; return Status(); }
        public static string Jump(int frames = 2) { s_JumpUntil = Time.frameCount + frames; GameInput.FakeJump = true; return "jump"; }
        public static string Interact(int frames = 1) { s_InteractUntil = Time.frameCount + frames; GameInput.FakeInteract = true; return $"interact with {(Interactor.Target != null ? Interactor.Target.name : "nothing")}"; }
        public static string Put(float x, float y, float z, float yaw = 0f) { Player.Current.Teleport(new Vector3(x, y, z), yaw); Cam.Rig?.Snap(); return Status(); }
        /// <summary>Puts the player on the ground there.</summary>
        public static string PutDown(float x, float z, float yaw = 0f) => Put(x, Island.Height(x, z) + 0.05f, z, yaw);
        /// <summary>Puts the player before somebody who lives here, face to face: kid, fisher, painter, miller, musician, keeper, elder.</summary>
        public static string Meet(string who, float far = 2.5f)
        {
            foreach (var v in Object.FindObjectsByType<Villager>(FindObjectsInactive.Exclude))
            {
                if (!v.name.Contains(who)) continue;
                foreach (float turn in new[] { 0f, 35f, -35f, 70f, -70f, 110f, -110f, 180f })
                {
                    float yaw = v.transform.eulerAngles.y + turn;
                    Vector3 at = v.transform.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * far;
                    at.y = Island.Height(at.x, at.z);
                    if (Physics.CheckCapsule(at + Vector3.up * 0.65f, at + Vector3.up * 1.4f, 0.4f, 1)) continue;
                    return PutDown(at.x, at.z, yaw + 180f);
                }
                return "no room beside " + v.name;
            }
            return "nobody is called " + who;
        }
        /// <summary>Holds the button that throws for some frames.</summary>
        public static string Use(int frames = 20) { s_UseUntil = Time.frameCount + frames; GameInput.FakeUse = true; return "use"; }
        public static string Log() { string s = s_Log.ToString(); s_Log.Clear(); return s.Length > 0 ? s : "nothing happened"; }

        public static string Status()
        {
            if (!Player.Exists) return "no player";
            var p = Player.Current;
            string goal = s_Going ? $", {Way(p.Position):F1} m to go, stuck {s_Stuck:F1} s" : "";
            return $"{Time.time:F1} s {Game.Mode} {p.State} at ({p.Position.x:F1}, {p.Position.y:F2}, {p.Position.z:F1}) speed {p.Velocity.magnitude:F1}{goal}, near {(Interactor.Target != null ? Interactor.Target.name + " \"" + Interactor.Target.Prompt + "\"" : "nothing")}, camera yaw {(Cam.Rig != null ? Cam.Rig.Yaw : 0f):F0}, {1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f):F0} fps";
        }

        /// <summary>Wakes all six landmarks without their films, so that only the ending is left.</summary>
        public static string WakeAll()
        {
            foreach (Landmark l in System.Enum.GetValues(typeof(Landmark))) Progress.Wake(l);
            return $"all awake: {Progress.AllAwake}";
        }

        /// <summary>Wakes a single one: Windmill, Stones, Sluice, GiantTree, Lighthouse or SummitBell.</summary>
        public static string Wake(string name)
        {
            Progress.Wake((Landmark)System.Enum.Parse(typeof(Landmark), name, true));
            return $"{name} is awake";
        }

        /// <summary>wake, call, or nothing to only hear how it is.</summary>
        public static string Whale(string what = "")
        {
            var w = SkyWhale.Current;
            if (w == null) return "no whale";
            if (what == "wake") w.WakeUp();
            if (what == "call") w.Call();
            if (what == "skip") Progress.WakeWhale(); // awake without its film
            var f = w.Flight;
            return $"{w.Now} {f.Mode} at {f.Position} speed {f.Velocity.magnitude:F1} yaw {f.Yaw:F0}, clock {w.Seconds:F1}, column {(w.Column.active ? "on" : "off")} at {w.Column.transform.position}, on back {w.PlayerOnBack}, ridden {SkyWhale.Ridden}";
        }

        static float s_Traced;
        static int s_Board; // 1 waits for it, 2 is carried

        /// <summary>Does what the laziest player would: stands in the rising air and lets everything happen.</summary>
        public static string Board() { s_Board = 1; s_Going = false; return "waits for the whale"; }

        static void Ride(IPlayer p, float yaw)
        {
            var w = SkyWhale.Current;
            if (w == null || w.Body == null) { s_Board = 0; return; }
            Vector3 to = Vector3.zero, foot = w.Column.transform.position, off = p.Position - foot;
            off.y = 0f;
            if (w.PlayerOnBack) { Note($"on its back at {w.Body.InverseTransformPoint(p.Position)}"); s_Board = 0; Halt(); return; }
            if (s_Board == 1)
            {
                if (w.Now != SkyWhale.Doing.Waiting) { GameInput.FakeMove = null; return; }
                if (p.State == MoveState.Ground && off.magnitude > 2f) to = -off;
                if (p.State == MoveState.Glide) { s_Board = 2; Note($"the wing is open at {p.Position}"); }
            }
            else
            {
                if (Time.time > s_Traced)
                {
                    s_Traced = Time.time + 0.5f;
                    float firm = Updraft.Carry(p.Position, out Vector3 speed);
                    Note($"  seen from the whale {w.Body.InverseTransformPoint(p.Position)}, from the foot {off.magnitude:F1} m, speed {p.Velocity}, breath {firm:F2} {speed}");
                }
                if (p.State == MoveState.Ground) { Note($"missed it, at {p.Position}"); s_Board = 1; }
            }
            to.y = 0f;
            Vector3 d = Quaternion.Euler(0f, -yaw, 0f) * to.normalized;
            GameInput.FakeMove = to.sqrMagnitude > 0.01f ? new Vector2(d.x, d.z) : null;
        }

        /// <summary>Lets the robot play the journey, or a part of it, in fixed steps of a thirtieth of a second. walk: on foot from where it stands, otherwise it begins beside each place.</summary>
        public static string Journey(string legs = JourneyBot.Everything, bool walk = false)
        {
            s_Going = false; s_Board = 0;
            Time.captureDeltaTime = 1f / 30f;
            JourneyBot.Begin(legs, walk);
            return "it plays " + legs;
        }

        /// <summary>Lets the other robot use one of every kind of thing. Pictures of every moment go to the folder, with words: larger ones with everything the game writes on the screen.</summary>
        public static string Touch(string folder, string what = "*", int skip = 0, int count = 1000, bool words = false)
        {
            s_Going = false; s_Board = 0;
            Time.captureDeltaTime = 1f / 30f;
            int width = words ? 1280 : 640, height = words ? 800 : 400;
            if (words) { Shots.UiOn(width, height); UiSetup.Shape(width, height); }
            Robot.Moment -= s_Shoot;
            s_Shoot = name => Shots.Game($"{folder}/{name}.jpg", width, height);
            Robot.Moment += s_Shoot;
            TouchBot.Begin(what, skip, count);
            return "it tries " + what;
        }

        /// <summary>What was shown in English although the game speaks Thai.</summary>
        public static string English() => Lingo.Missing.Count == 0 ? "nothing" : string.Join(" | ", Lingo.Missing);

        /// <summary>Lets a robot play for a while with each toy.</summary>
        public static string Toys(string folder, string what = "*", int width = 960, int height = 600)
        {
            s_Going = false; s_Board = 0;
            Time.captureDeltaTime = 1f / 30f;
            Robot.Moment -= s_Shoot;
            s_Shoot = name => Shots.Game($"{folder}/{name}.jpg", width, height);
            Robot.Moment += s_Shoot;
            ToyBot.Begin(what);
            return "it plays with " + what;
        }

        /// <summary>Knocks at every door, uses what is in the rooms, rides a dolphin and climbs on the whale in its scarf. what: "wren,pip,sea,whale" or *.</summary>
        public static string Visit(string folder, string what = "*", int width = 640, int height = 400)
        {
            s_Going = false; s_Board = 0;
            Time.captureDeltaTime = 1f / 30f;
            Robot.Moment -= s_Shoot;
            s_Shoot = name => Shots.Game($"{folder}/{name}.jpg", width, height);
            Robot.Moment += s_Shoot;
            VisitBot.Begin(what);
            return "it visits " + what;
        }

        /// <summary>Lets a robot visit places at certain hours and in certain weather, see MoodBot.Begin.</summary>
        public static string Moods(string folder, string stops, int width = 1280, int height = 800)
        {
            s_Going = false; s_Board = 0;
            Time.captureDeltaTime = 1f / 30f;
            Robot.Moment -= s_Shoot;
            s_Shoot = name => Shots.Game($"{folder}/{name}.jpg", width, height);
            Robot.Moment += s_Shoot;
            MoodBot.Begin(stops);
            return "it looks at " + stops;
        }

        /// <summary>Lets a robot go through the menus with a keyboard of its own. part: "new" or, after leaving play mode once, "again".</summary>
        public static string Menus(string folder, string part, int width = 1280, int height = 800)
        {
            if (SessionState.GetString(Folder, "").Length == 0) return "say first where the saves go";
            s_Going = false; s_Board = 0;
            Time.captureDeltaTime = 0f; // menus live in real time
            Shots.UiOn(width, height);
            Robot.Moment -= s_Shoot;
            s_Shoot = name => Shots.Game($"{folder}/{name}.jpg", width, height);
            Robot.Moment += s_Shoot;
            MenuBot.Begin(part);
            return "it goes through the menus: " + part;
        }

        /// <summary>How much room the camera has, and what is in its way.</summary>
        public static string View() => ((CameraRig)Cam.Rig).Around();

        static System.Action<string> s_Shoot;

        /// <summary>Works out the ways that the red arrow shows, for the river as it is now. So: play, Bot.Ways, Bot.Wake Sluice, wait until the river is full, Bot.Ways.</summary>
        public static string Ways()
        {
            if (!Application.isPlaying) return "play first";
            bool full = Island.RiverFill > 0.99f;
            if (!full && Island.RiverFill > 0f) return "the river is still rising, try again in a moment";
            byte[] all = WayBaker.Bake(Stillwind.Ways.Names, out string report);
            string file = $"Assets/UI/Resources/{Stillwind.Ways.File}.bytes";
            byte[] both = System.IO.File.Exists(file) ? System.IO.File.ReadAllBytes(file) : null;
            if (both == null || both.Length != Stillwind.Ways.Set * 2) both = new byte[Stillwind.Ways.Set * 2];
            System.Array.Copy(all, 0, both, full ? Stillwind.Ways.Set : 0, all.Length);
            System.IO.File.WriteAllBytes(file, both);
            UnityEditor.AssetDatabase.ImportAsset(file);
            Stillwind.Ways.Forget();
            return $"The ways for the {(full ? "full river" : "dry river bed")}: {report}";
        }

        /// <summary>All kinds of things one can use, with their words.</summary>
        public static string Kinds(string what = "*")
        {
            var s = new StringBuilder();
            int n = 0;
            foreach (var i in TouchBot.Kinds(what)) s.Append(++n).Append(' ').Append(i.GetType().Name).Append(" \"").Append(i.Prompt).Append("\" ").Append(i.Mode == InteractMode.Hold ? "hold; " : "; ");
            return $"{Interactable.All.Count} things of {n} kinds: {s}";
        }

        /// <summary>One line while it plays, everything it wrote down when it is done.</summary>
        public static string JourneyState()
        {
            var j = Robot.Playing;
            if (j == null) return "nobody plays";
            if (!j.Done) return $"playing {j.Doing}: {Status()}";
            Time.captureDeltaTime = 0f;
            return "DONE\n" + j.Log;
        }

        static float Way(Vector3 at) => new Vector2(s_Goal.x - at.x, s_Goal.z - at.z).magnitude;

        static void Tick()
        {
            if (!EditorApplication.isPlaying || !Player.Exists || Robot.Playing != null && !Robot.Playing.Done) return; // the other robot has the buttons
            // only what was pressed from here: tests press these buttons too
            if (s_JumpUntil > 0 && Time.frameCount > s_JumpUntil) { s_JumpUntil = 0; GameInput.FakeJump = false; }
            if (s_InteractUntil > 0 && Time.frameCount > s_InteractUntil) { s_InteractUntil = 0; GameInput.FakeInteract = false; }
            if (s_UseUntil > 0 && Time.frameCount > s_UseUntil) { s_UseUntil = 0; GameInput.FakeUse = false; }
            var p = Player.Current;
            float yaw = Cam.Rig != null ? Cam.Rig.Yaw : 0f;
            if (s_LookYaw.HasValue)
            {
                float turn = Mathf.DeltaAngle(yaw, s_LookYaw.Value);
                if (Mathf.Abs(turn) < 1.5f) { s_LookYaw = null; GameInput.FakeLook = null; }
                else GameInput.FakeLook = new Vector2(Mathf.Clamp(turn * 0.08f, -1f, 1f), 0f);
            }
            if (s_Board > 0) { Ride(p, yaw); return; }
            if (!s_Going) return;
            float way = Way(p.Position);
            if (way < s_Near) { Note($"arrived after {Time.time - s_Since:F1} s at {p.Position}"); Halt(); return; }
            if (way < s_LastWay - 0.3f) { s_LastWay = way; s_Stuck = 0f; } else s_Stuck += Time.deltaTime;
            if (s_Stuck > 6f) { Note($"stuck {way:F1} m before the goal at {p.Position}"); Halt(); return; }
            var d = Quaternion.Euler(0f, -yaw, 0f) * new Vector3(s_Goal.x - p.Position.x, 0f, s_Goal.z - p.Position.z).normalized;
            GameInput.FakeMove = new Vector2(d.x, d.z);
            GameInput.FakeSprint = s_Sprint;
        }
    }
}
