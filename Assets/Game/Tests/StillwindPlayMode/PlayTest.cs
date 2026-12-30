using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>Every test gets the island fresh from the disk, time in even steps and a folder of its own for files, so no real journey is ever
    /// touched. The player is moved with the same made-up stick and buttons that the robots use.</summary>
    public abstract class PlayTest
    {
        protected const string Scene = "Stillwind";
        /// <summary>Thirty pictures a second, or as few as Bot.Pictures says: so every test can also be run as on a slow computer.</summary>
        protected static float Step =>
#if UNITY_EDITOR
            1f / UnityEditor.SessionState.GetFloat("Stillwind.Pictures", 30f);
#else
            1f / 30f;
#endif

        readonly List<string> warnings = new List<string>();
        int usualSync, usualRate;
        InputSettings.BackgroundBehavior usualFocus;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode usualEditor;
#endif
        static int s_Rooms;
        static readonly HashSet<UniversalRenderPipelineAsset> s_Rough = new HashSet<UniversalRenderPipelineAsset>();

        /// <summary>How many tests this run has had before the present one.</summary>
        protected static int Before { get; private set; } = -1;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() => Before = -1;

        protected static IPlayer Me => Player.Current;
        /// <summary>Where this test keeps its files.</summary>
        protected string Folder { get; private set; }
        /// <summary>What the console said below the level of an error. Errors fail a test by themselves.</summary>
        protected IReadOnlyList<string> Warnings => warnings;

        [UnitySetUp]
        public IEnumerator Arrive()
        {
            Before++;
            Application.logMessageReceived += Listen;
            Folder = Path.Combine(Application.temporaryCachePath, "stillwind-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Folder);
            SaveSystem.Folder = Folder;
            SaveSystem.DeleteToBackup(); // the notes and photographs of the last test live longer than its scene
            usualSync = QualitySettings.vSyncCount;
            usualRate = Application.targetFrameRate;
            Time.timeScale = 1f;
            Time.captureDeltaTime = Step;
            // A test that fails inside a helper is never finished: Unity forgets it, and with it everything it would have put back.
            Comfort.LargeText = Comfort.CalmCamera = Settings.InvertY = false;
            Settings.Hints = true;
            Settings.Language = 0;
            Settings.LookSpeed = 1f;
            Settings.Quality = 1;
            Settings.QualityChosen = false;
            Settings.Lightened = 0;
            Settings.Notify();
            EveryPoint(false);
            usualFocus = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            usualEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            // The picture of a hidden Editor has the shape of a window nobody sees. When a screen was unplugged it became higher than wide, and what stood beside
            // the explorer was no longer in it.
            UnityEditor.PlayModeWindow.GetRenderingResolution(out uint wide, out uint high);
            if (wide != 1280 || high != 800) UnityEditor.PlayModeWindow.SetCustomRenderingResolution(1280, 800, "Stillwind");
#endif
            if (s_Watch == null)
            {
                s_Watch = new GameObject("The clock of the tests").AddComponent<Watch>();
                UnityEngine.Object.DontDestroyOnLoad(s_Watch.gameObject);
            }
            Longer(240f); // a warm chip takes twice as long
            yield return Load();
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Robot.Playing != null) UnityEngine.Object.Destroy(Robot.Playing.gameObject);
            LetGo();
            yield return null;
            yield return Empty();
            _ = SaveSystem.Exists; // waits until everything is on the disk
            EveryPoint(true);
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            QualitySettings.vSyncCount = usualSync;
            Application.targetFrameRate = usualRate;
            foreach (InputDevice d in InputSystem.devices.ToArray()) if (!d.native) InputSystem.RemoveDevice(d); // keyboards and gamepads that only a test has
            InputSystem.settings.backgroundBehavior = usualFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = usualEditor;
#endif
            UiRoot.SkipTitle = false;
            Application.logMessageReceived -= Listen;
            warnings.Clear();
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
            catch (IOException) { } // the system empties this place by itself
        }

        /// <summary>Nobody sees the picture of a test. With a sixth of its points the chip has less to draw (which made the tests no faster: 62 pictures
        /// a second instead of 61). A test that looks at its own picture asks for all of them.</summary>
        protected static void EveryPoint(bool all)
        {
            if (all) { foreach (UniversalRenderPipelineAsset one in s_Rough) if (one != null) one.renderScale = 1f; s_Rough.Clear(); }
            else if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipe && s_Rough.Add(pipe)) pipe.renderScale = 0.4f;
        }

        void Listen(string text, string stack, LogType kind) { if (kind == LogType.Warning) warnings.Add(text); }

        /// <summary>Loads the island as if the game had just been started: straight into play, or with the title first as for everybody.</summary>
        protected IEnumerator Load(bool title = false)
        {
            LetGo();
            yield return Empty();
            // the scene is new, but these live longer than a scene
            UiRoot.SkipTitle = !title;
            SaveSystem.Folder = Folder;
            SaveSystem.Quiet = !title;
            Game.Enter(GameMode.Title);
            Progress.Load(new Progress.State());
            Island.RiverFill = 0f;
            Clock.Day = 1;
            Clock.Hour = 9.2f;
            Clock.Paused = false;
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return Until(() => Player.Exists && (title ? Game.Mode == GameMode.Title : Game.Playing) && Island.Ready && Cam.Rig != null, 20f, "the island, the player and the camera to be there");
            yield return Frames(5);
        }

        /// <summary>Leaves the island for a room with nothing in it, so that nothing of it is still listening.</summary>
        protected static IEnumerator Empty()
        {
            if (!SceneManager.GetSceneByName(Scene).isLoaded) yield break;
            SceneManager.SetActiveScene(SceneManager.CreateScene("Between tests " + ++s_Rooms));
            yield return SceneManager.UnloadSceneAsync(Scene);
        }

        // ---- time
        /// <summary>The clock of the interface: real seconds, but 0.05 in one picture at most. When a computer is too hot it stops everything for minutes, and tests
        /// that looked at the clock on the wall believed that they had waited.</summary>
        [DefaultExecutionOrder(-32000)]
        sealed class Watch : MonoBehaviour
        {
            public static float Time { get; private set; }
            float at;
            void OnEnable() => at = UnityEngine.Time.realtimeSinceStartup;
            void Update()
            {
                float now = UnityEngine.Time.realtimeSinceStartup;
                if (now - at > 2f) Longer(now - at);
                Time += Mathf.Min(now - at, 0.05f);
                at = now;
            }
        }
        static Watch s_Watch;

        /// <summary>Unity ends every test after three minutes. While a hot chip rests nothing goes on, and that shall not count.</summary>
        static void Longer(float seconds)
        {
            object test = s_Running?.GetValue(null);
            PropertyInfo limit = test?.GetType().GetProperty("TestCaseTimeout");
            limit?.SetValue(test, Mathf.Min((int)limit.GetValue(test) + Mathf.CeilToInt(seconds * 1000f), 3600000));
        }
        static readonly PropertyInfo s_Running = Type.GetType("UnityEngine.TestRunner.NUnitExtensions.Runner.UnityTestExecutionContext, UnityEngine.TestRunner")
            ?.GetProperty("CurrentContext", BindingFlags.Static | BindingFlags.Public);
        protected static float Now => Watch.Time;
        /// <summary>Seconds of the interface's clock.</summary>
        protected static IEnumerator Real(float seconds) { for (float end = Now + seconds; Now < end;) yield return null; }

        protected static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        /// <summary>Seconds of the game's own time.</summary>
        protected static IEnumerator Seconds(float seconds) { for (float t = 0f; t < seconds - 0.0001f; t += Time.deltaTime) yield return null; }

        /// <summary>Waits for something. Some of the interface runs on real time, so both clocks have to run out before it gives up.</summary>
        protected static IEnumerator Until(Func<bool> so, float most, string what)
        {
            float game = 0f, began = Now;
            while (!so())
            {
                // in the menus the game's own time stands still
                if ((game > most || Time.timeScale < 0.01f) && Now - began > most) Assert.Fail($"Waited {most:F0} s for {what}. {Where()}");
                yield return null;
                game += Time.deltaTime;
            }
        }

        /// <summary>The same without giving up: false when it did not happen in this much of the game's time.</summary>
        protected static IEnumerator Try(Func<bool> so, float most, Action<bool> answer)
        {
            float t = 0f;
            for (; t < most && !so(); t += Time.deltaTime) yield return null;
            answer(so());
        }

        // ---- the player's hands
        protected static void LetGo()
        {
            GameInput.FakeMove = GameInput.FakeLook = null;
            GameInput.FakeJump = GameInput.FakeInteract = GameInput.FakeSprint = GameInput.FakeEmote = GameInput.FakeUse = GameInput.FakeWalkOn = false;
        }

        /// <summary>Pushes the stick toward a direction of the compass. Call it every frame: the camera turns while one walks.</summary>
        protected static void Push(Vector3 way, bool sprint = false)
        {
            Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * new Vector3(way.x, 0f, way.z).normalized;
            GameInput.FakeMove = new Vector2(s.x, s.z);
            GameInput.FakeSprint = sprint;
        }

        protected static IEnumerator Go(Vector3 way, float seconds, bool sprint = false)
        {
            for (float t = 0f; t < seconds - 0.0001f; t += Time.deltaTime) { Push(way, sprint); yield return null; }
            LetGo();
        }

        protected static IEnumerator Put(Vector3 feet, float yaw = 0f, float rest = 0.5f)
        {
            Me.Teleport(feet, yaw);
            Cam.Rig.Snap();
            yield return Seconds(rest);
        }

        // ---- questions
        protected static Vector3 Compass(float degrees) => Quaternion.Euler(0f, degrees, 0f) * Vector3.forward;
        protected static Vector3 Land(float x, float z) => new Vector3(x, Island.Height(x, z), z);
        protected static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        protected static bool Finite(Vector3 p) => !float.IsNaN(p.x + p.y + p.z) && !float.IsInfinity(p.x + p.y + p.z);

        protected static string Where()
        {
            if (!Player.Exists) return "There is no player.";
            Vector3 p = Me.Position;
            return $"The player is at {p:F2} ({Me.State}), {p.y - Island.Height(p):F2} m over the land, water at the feet {WaterSurface.Depth(p):F2} m deep, mode {Game.Mode}.";
        }

        /// <summary>The boards, stones or floor right under a spot, land not counted.</summary>
        protected static bool Boards(Vector3 feet, out float y)
        {
            y = float.MinValue;
            // as wide as a heel, or it falls through the gap between two boards
            foreach (RaycastHit h in Physics.SphereCastAll(feet + Vector3.up * 0.6f, 0.08f, Vector3.down, 1f, 1, QueryTriggerInteraction.Ignore))
                if (h.normal.y > 0.7f && h.point.y > y && !(Player.Exists && h.transform.IsChildOf(Me.Root))) y = h.point.y;
            return y > float.MinValue;
        }

        /// <summary>Empty when the player is somewhere a person can be: on their feet or swimming, on the map, not under it and not inside anything.</summary>
        protected static string Unsafe()
        {
            if (!Player.Exists) return "there is no player";
            Vector3 p = Me.Position;
            if (!Finite(p)) return $"the position is {p}";
            if (Me.State != MoveState.Ground && Me.State != MoveState.Swim) return $"neither standing nor swimming but {Me.State}";
            float half = Island.Data.size * 0.5f + 70f; // the sea carries everybody back who swims a little further than the map
            if (Mathf.Abs(p.x) > half || Mathf.Abs(p.z) > half) return $"{Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)):F0} m from the middle of the island, far outside the map";
            if (p.y < Island.Height(p) - 0.4f) return $"{Island.Height(p) - p.y:F1} m under the ground";
            if (Me.State == MoveState.Ground && WaterSurface.Depth(p) > 1f) return $"standing {WaterSurface.Depth(p):F1} m under water";
            if (!Inside.Fits(p + Vector3.up * 0.05f)) return "inside something solid";
            return "";
        }

        /// <summary>Waits until the player is safe and stays that way for half a second.</summary>
        protected static IEnumerator Safe(float most, string after)
        {
            float t = 0f, good = 0f;
            string why = "";
            for (; t < most + 0.5f && good < 0.5f; t += Time.deltaTime)
            {
                why = Unsafe();
                good = why.Length == 0 ? good + Time.deltaTime : 0f;
                yield return null;
            }
            Assert.That(good, Is.GreaterThanOrEqualTo(0.5f - Step), $"{most:F0} s after {after} the player is not safe: {(why.Length > 0 ? why : "it keeps changing")}. {Where()}");
        }

        /// <summary>From here one can go on: at least one of eight ways leads somewhere.</summary>
        protected static IEnumerator Free(string after, float metres = 2f)
        {
            Vector3 from = Me.Position;
            float best = 0f;
            if (Me.State == MoveState.Swim) metres = Mathf.Min(metres, 1.3f); // 1.7 m a second, and a start from rest
            for (int i = 0; i < 8 && best < metres; i++)
            {
                yield return Go(Compass(i * 135f), 1.2f);
                best = Mathf.Max(best, Flat(from, Me.Position));
            }
            Assert.That(best, Is.GreaterThanOrEqualTo(metres), $"After {after} the player is stuck at {from:F1}: eight ways tried, {best:F1} m at most. {Where()}");
        }

        protected static T[] All<T>() where T : UnityEngine.Object => UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);
        protected static T Nearest<T>(Vector3 to) where T : Component => All<T>().OrderBy(t => (t.transform.position - to).sqrMagnitude).FirstOrDefault();
    }

    /// <summary>The way to parts of the game that are nobody else's business.</summary>
    static class Inside
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static Type Class(string name) => typeof(Progress).Assembly.GetType("Stillwind." + name) ?? throw new MissingMemberException("The game has no class called " + name + " any more. Give the test the new name.");

        public static object Call(string type, string method, params object[] with)
        {
            MethodInfo m = Class(type).GetMethod(method, Any, null, with.Select(w => w.GetType()).ToArray(), null)
                ?? throw new MissingMemberException($"{type} has no method {method} any more. Give the test the new name.");
            try { return m.Invoke(null, with); }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; }
        }

        /// <summary>A field or property that is nobody else's business.</summary>
        public static object Get(object of, string name)
        {
            Type t = of.GetType();
            if (t.GetField(name, Any) is FieldInfo f) return f.GetValue(of);
            if (t.GetProperty(name, Any) is PropertyInfo p) return p.GetValue(of);
            throw new MissingMemberException($"{t.Name} has no {name} any more. Give the test the new name.");
        }

        public static void Set(object of, string name, object to)
        {
            FieldInfo f = of.GetType().GetField(name, Any) ?? throw new MissingMemberException($"{of.GetType().Name} has no {name} any more. Give the test the new name.");
            f.SetValue(of, to);
        }

        /// <summary>Asks somebody to do something.</summary>
        public static object Do(object who, string what, params object[] with) => (who.GetType().GetMethod(what, Any, null, with.Select(w => w.GetType()).ToArray(), null)
            ?? throw new MissingMemberException($"{who.GetType().Name} cannot {what} any more. Give the test the new name.")).Invoke(who, with);

        /// <summary>The same for something static.</summary>
        public static object Get(string type, string name) => Class(type).GetField(name, Any)?.GetValue(null) ?? Class(type).GetProperty(name, Any)?.GetValue(null)
            ?? throw new MissingMemberException($"{type} has no {name}, or nothing in it.");

        public static void NewJourney(int character) => Call("Journey", "Begin", character);
        public static void GoOn() => Call("Journey", "Resume");
        public static Vector3 OnDeck(Vector3 p) => (Vector3)Call("Journey", "OnDeck", p);
        public static bool Fits(Vector3 feet) => (bool)Call("PlayerBody", "Fits", feet);
    }
}
