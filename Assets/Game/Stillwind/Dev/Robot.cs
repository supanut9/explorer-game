using System;
using System.Collections;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A player made of code: it has the stick, the camera and the buttons, and nothing else. It keeps notes of what it does. The robots
    /// that test the game are built on it; nothing in the game needs it.</summary>
    [DefaultExecutionOrder(-200)]
    public abstract class Robot : MonoBehaviour
    {
        /// <summary>The robot that has the buttons right now, or null.</summary>
        public static Robot Playing { get; private set; }
        /// <summary>Raised when something worth a picture happens, with a name for the picture.</summary>
        public static event Action<string> Moment;

        public bool Done { get; protected set; }
        /// <summary>Empty when everything worked.</summary>
        public string Trouble { get; private set; } = "";
        /// <summary>What it is doing.</summary>
        public string Doing { get; protected set; } = "";
        public string Log => log.ToString();

        readonly StringBuilder log = new StringBuilder();
        protected float began;
        protected static IPlayer Me => Player.Current;

        protected static T Make<T>() where T : Robot
        {
            if (Playing != null) Destroy(Playing.gameObject);
            var g = new GameObject(typeof(T).Name);
            DontDestroyOnLoad(g);
            var r = g.AddComponent<T>();
            g.AddComponent<RobotEye>();
            g.AddComponent<RobotShutter>();
            Playing = r;
            return r;
        }

        protected virtual void Awake() { began = Time.time; Progress.Discovered += Found; }
        protected virtual void OnDestroy() { Progress.Discovered -= Found; Release(); if (Playing == this) Playing = null; }

        void Found(Discovery d) => Note($"journal: {d.Id}");
        protected void Note(string s) => log.AppendLine($"{Time.time - began,7:F1}  {s}");
        protected void Complain(string s) { Note("!! " + s); Trouble += (Trouble.Length > 0 ? "; " : "") + s; }
        /// <summary>Asks for a picture of this frame, as the player would see it.</summary>
        protected static void Picture(string name) => RobotEye.Wanted.Enqueue(new RobotEye.Wish { Name = name });
        /// <summary>The same from another place, for a thing that the player's own camera shows badly.</summary>
        protected static void Picture(string name, Vector3 from, Vector3 at, float fov = 45f) => RobotEye.Wanted.Enqueue(new RobotEye.Wish { Name = name, From = from, At = at, Fov = fov });
        internal static void Shoot(string name) => Moment?.Invoke(name);

        protected static void Release()
        {
            GameInput.FakeMove = GameInput.FakeLook = null;
            GameInput.FakeJump = GameInput.FakeInteract = GameInput.FakeSprint = GameInput.FakeEmote = GameInput.FakeUse = GameInput.FakeWalkOn = false;
        }

        protected IEnumerator Rest(float seconds)
        {
            GameInput.FakeMove = GameInput.FakeLook = null;
            GameInput.FakeSprint = false;
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        protected IEnumerator Tap()
        {
            GameInput.FakeMove = null;
            while (RobotEye.Wanted.Count > 0) yield return null; // first the picture of how it was before
            GameInput.FakeInteract = true;
            yield return null;
            yield return null;
            GameInput.FakeInteract = false;
            yield return Rest(0.25f);
        }

        protected static T Find<T>(Func<T, bool> which = null) where T : Interactable => Interactable.All.OfType<T>().Where(i => which == null || which(i)).OrderBy(i => i.name, StringComparer.Ordinal).FirstOrDefault();

        // The thing in the hand answers to the same button as everything else; the other one throws it.
        protected static IEnumerator Press(float seconds)
        {
            GameInput.FakeInteract = true;
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
            GameInput.FakeInteract = false;
        }

        protected static Vector3 Side(Vector3 p, float yaw, float far, float up) => p + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * far + Vector3.up * up;

        protected IEnumerator Hold(Func<bool> until, float most)
        {
            GameInput.FakeMove = null;
            GameInput.FakeInteract = true;
            float t = 0f;
            for (; t < most && !until(); t += Time.deltaTime) yield return null;
            GameInput.FakeInteract = false;
            if (t >= most) Complain($"held the button {most:F0} s for nothing in {Doing}");
            yield return null;
        }

        protected IEnumerator Face(Interactable thing)
        {
            for (float t = 0f; t < 5f && Interactor.Target != thing; t += Time.deltaTime)
            {
                Vector3 to = thing.Focus - Me.Position;
                to.y = 0f;
                Steer(thing.Focus, false, true);
                if (to.magnitude < 0.75f) GameInput.FakeMove = null;
                yield return null;
            }
            GameInput.FakeMove = GameInput.FakeLook = null;
            if (Interactor.Target == thing)
            {
                Note($"prompt \"{thing.Prompt}\"");
                yield return Rest(0.35f); // nobody presses in the very moment a label appears: a press just then still belongs to what was read before (Interactor.Meant), such as the flowers beside a front door
            }
            else Complain($"no prompt for {thing.name} from {Me.Position}, {Vector3.Distance(Me.Position, thing.Focus):F1} m away; near is {(Interactor.Target != null ? Interactor.Target.name : "nothing")}");
        }

        protected void LookAt(Vector3 point)
        {
            Vector3 d = point - (Me.Head != null ? Me.Head.position : Me.Position); // nobody looks up to see what lies before their feet
            var eye = Cam.Rig != null && Cam.Rig.Camera != null ? Cam.Rig.Camera.transform.forward : Me.Forward;
            float yaw = Mathf.DeltaAngle(Quaternion.LookRotation(new Vector3(eye.x, 0f, eye.z)).eulerAngles.y, Quaternion.LookRotation(new Vector3(d.x, 0f, d.z)).eulerAngles.y);
            float up = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg - Mathf.Asin(eye.y) * Mathf.Rad2Deg;
            GameInput.FakeLook = new Vector2(Mathf.Clamp(yaw / 40f, -0.8f, 0.8f), Mathf.Clamp(up / 30f, -0.8f, 0.8f));
        }

        // The stick is meant as the camera sees it, and the camera is turned gently toward where the walk goes.
        protected void Steer(Vector3 to, bool quick, bool look)
        {
            Vector3 d = to - Me.Position;
            d.y = 0f;
            if (d.sqrMagnitude < 0.0004f) { GameInput.FakeMove = null; return; }
            float yaw = Cam.Rig != null ? Cam.Rig.Yaw : 0f, turn = Mathf.DeltaAngle(yaw, Quaternion.LookRotation(d).eulerAngles.y);
            Vector3 s = Quaternion.Euler(0f, -yaw, 0f) * d.normalized;
            GameInput.FakeMove = new Vector2(s.x, s.z) * Mathf.Clamp01(d.magnitude * 1.5f + 0.25f);
            GameInput.FakeSprint = quick;
            GameInput.FakeLook = look && Mathf.Abs(turn) > 14f ? new Vector2(Mathf.Clamp(turn / 90f, -0.75f, 0.75f), 0f) : (Vector2?)null;
        }
    }

    /// <summary>The very last thing in a frame before it is drawn.</summary>
    [DefaultExecutionOrder(20000)]
    sealed class RobotEye : MonoBehaviour
    {
        internal struct Wish { public string Name; public Vector3 From, At; public float Fov; }
        internal static readonly System.Collections.Generic.Queue<Wish> Wanted = new System.Collections.Generic.Queue<Wish>();
        void OnDestroy() => Wanted.Clear();
        internal static event Action Last;
        void LateUpdate() => Last?.Invoke();

        internal static void Take(Wish w)
        {
            Camera eye = Cam.Rig != null ? Cam.Rig.Camera : null;
            if (w.Fov <= 0f || eye == null) { Robot.Shoot(w.Name); return; }
            Transform t = eye.transform;
            Vector3 p = t.position;
            Quaternion r = t.rotation;
            float fov = eye.fieldOfView;
            t.SetPositionAndRotation(w.From, Quaternion.LookRotation(w.At - w.From));
            eye.fieldOfView = w.Fov;
            Robot.Shoot(w.Name);
            t.SetPositionAndRotation(p, r);
            eye.fieldOfView = fov;
        }
    }

    /// <summary>Takes the pictures of the last frame before anything moves in the next one. At the end of a frame would be too early: the engine passes
    /// on what has moved only after all scripts, and the scarf would hang where the neck was a moment ago.</summary>
    [DefaultExecutionOrder(-30000)]
    sealed class RobotShutter : MonoBehaviour
    {
        void Update() { while (RobotEye.Wanted.Count > 0) RobotEye.Take(RobotEye.Wanted.Dequeue()); }
    }
}
