using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The inside of one house. It is there while the door is open or somebody is in it, and costs nothing otherwise.
    /// It knows who is inside, lights the room, and gives every named part of the model something to do.</summary>
    [DisallowMultipleComponent]
    public sealed partial class Home : Thing
    {
        /// <summary>The home the player is in right now, or null.</summary>
        public static Home Now { get; private set; }
        /// <summary>Somebody has come in for the first time today.</summary>
        public static event System.Action<Home> Entered;
        static readonly List<Home> s_All = new List<Home>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clean() { Now = null; Entered = null; s_All.Clear(); Uncalled(); }

        /// <summary>"home_wren" and so on, the name of the model.</summary>
        public string Id { get; private set; }
        /// <summary>The house around it, or null.</summary>
        public Door Door { get; private set; }
        public bool Shown { get; private set; }
        /// <summary>Middle of the free floor, half its width and depth, and the height of the room, in the axes of the model.</summary>
        public Vector3 Floor { get; private set; }
        public Vector3 Half { get; private set; } = new Vector3(2f, 1.3f, 2f);
        /// <summary>Everything that belongs to this room and moves.</summary>
        internal Transform Things { get; private set; }
        internal RoomLight Light { get; private set; }

        readonly List<GameObject> pieces = new List<GameObject>();
        Renderer[] shell; // floor, walls and all that never moves is one mesh on this very object
        bool round, made, seen;
        float since;

        public override string Prompt => null;
        public override bool Available => false;
        public override void Interact(IPlayer player) { }
        /// <summary>A round room: Half.x is its radius.</summary>
        internal bool Round => round;
        protected internal override float WakeRadius => Door.Seen; // together with its door, or somebody would stand before an open door with no room behind it
        protected internal override bool Busy => Shown;

        /// <summary>The home that belongs to a door, or null.</summary>
        public static Home Behind(Door door) { foreach (var h in s_All) if (h.Door == door) return h; return null; }
        public static Home Named(string id) { foreach (var h in s_All) if (h.Id == id) return h; return null; }
        /// <summary>These feet stand before an open front door. Whoever is there wants to go in, not to smell the flowers beside it.</summary>
        public static bool Welcomes(Vector3 feet)
        {
            foreach (var h in s_All) if (h.Door != null && h.Door.Ajar > 0.3f && LandmarkMath.FlatDistance(h.Door.Focus, feet) < 1.1f) return true;
            return false;
        }

        /// <summary>Walls stand between what is in a room and what is outside, for hands as well as for eyes. A door belongs to both sides.</summary>
        internal static bool Reaches(Interactable it)
        {
            if (it.Room != null && !(it is HandItem)) return it.Room == Now; // a cup may lie anywhere
            if (Now == null) return !(it is HandItem) || !Indoors(it.transform.position); // a loaf on the floor of the bakery is not for whoever walks past outside
            return it is Door || Now.Holds(it.transform.position, 0.3f);
        }

        static bool Indoors(Vector3 at)
        {
            foreach (var h in s_All) if (h.Holds(at, 0.1f)) return true;
            return false;
        }

        protected override void OnEnable() { base.OnEnable(); s_All.Add(this); }

        protected override void OnDisable()
        {
            s_All.Remove(this);
            if (s_All.Count == 0) Uncalled(); // the island is gone, and with it everybody who could speak of a visit
            if (Now == this) Now = null;
            Light?.Dispose();
            base.OnDisable();
        }

        void Start()
        {
            Id = IdOf(name);
            foreach (Transform c in transform) pieces.Add(c.gameObject);
            Things = new GameObject("Things").transform;
            Things.SetParent(transform, false);
            pieces.Add(Things.gameObject);
            if (HomeSpots.Find(Id, "room", out var room))
            {
                Floor = room.At;
                Half = new Vector3(room.Get(0, 2f), room.Get(2, 2.6f) * 0.5f, room.Get(1, 2f));
            }
            round = Id == "home_bram";
            Hang();
            foreach (var it in All) if (it is Door d && Flat(d.transform.position - transform.position).sqrMagnitude < 0.04f) { Door = d; break; }
            foreach (var p in pieces) p.SetActive(false);
            shell = GetComponents<Renderer>();
            foreach (var r in shell) r.enabled = false;
        }

        /// <summary>From the street a window is only painted (SwWindow.shader). It gets the curtains that really hang in this house.</summary>
        void Hang()
        {
            int i = System.Array.IndexOf(s_AllIds, Id);
            if (i < 0) return;
            s_Curtains[i] = new Vector4(transform.position.x, transform.position.z, s_Cloths[i], 1f);
            Shader.SetGlobalVectorArray(Curtains_, s_Curtains);
        }
        static readonly int Curtains_ = Shader.PropertyToID("_SwCurtains");
        static readonly Vector4[] s_Curtains = new Vector4[6];
        /// <summary>Which of the shader's cloths each of them has: 0 coral, 1 teal, 2 mustard, 4 plum, 5 turquoise.</summary>
        static readonly int[] s_Cloths = { 4, 0, 2, 1, 0, 5 };

        // The object in the scene has a name for people, "Home of Wren". The spots are listed under the name of the model.
        string IdOf(string shown)
        {
            foreach (var f in GetComponentsInChildren<MeshFilter>(true))
            {
                string n = f.sharedMesh != null ? f.sharedMesh.name : "";
                if (n.StartsWith("home_", System.StringComparison.Ordinal) && HomeSpots.Of(n).Count > 0) return n;
            }
            foreach (string id in s_AllIds) if (shown.ToLowerInvariant().Contains(id.Substring(5))) return id;
            return shown;
        }

        /// <summary>The names of all six models.</summary>
        public static readonly string[] s_AllIds = { "home_wren", "home_pip", "home_bram", "home_yours", "home_juno", "home_ines" };

        /// <summary>Is this point between these walls? more: how far beyond the free floor still counts.</summary>
        public bool Holds(Vector3 world, float more = 0f)
        {
            Vector3 p = transform.InverseTransformPoint(world) - Floor;
            if (p.y < -0.6f || p.y > Half.y * 2f + 0.2f) return false;
            if (round) return p.x * p.x + p.z * p.z < (Half.x + more) * (Half.x + more);
            return Mathf.Abs(p.x) < Half.x + more && Mathf.Abs(p.z) < Half.z + more;
        }

        protected override void Tick(float dt)
        {
            bool inside = Player.Exists && Holds(Player.Current.Position, Now == this ? 0.12f : 0f);
            // From the first knock on: until the door opens there is a second to get everything ready.
            bool wanted = inside || Door != null && Door.Busy;
            if (wanted != Shown && (wanted || (since += dt) > 0.25f)) Show(wanted);
            if (wanted) since = 0f;
            if (inside && Now != this)
            {
                Now = this;
                if (!seen) { seen = true; Entered?.Invoke(this); }
                Welcome();
            }
            else if (!inside && Now == this) Now = null;
            if (Shown) Light?.Tick(this, dt);
        }

        void Show(bool on)
        {
            Shown = on;
            since = 0f;
            foreach (var r in shell) r.enabled = on;
            foreach (var p in pieces) if (p != null && (on || p.transform.IsChildOf(transform))) p.SetActive(on); // a cup may have left in somebody's hand
            if (on && !made)
            {
                made = true;
                Light = new RoomLight(this);
                Furnish();
            }
            Light?.Show(on);
            Stay(on);
        }

        protected internal override void StartOver() { seen = false; Restore(); }

        // ---- for those who furnish it

        /// <summary>A marked point, in the world.</summary>
        internal bool Spot(string spot, out Vector3 at, out Quaternion facing)
        {
            bool found = HomeSpots.Find(Id, spot, out var s);
            at = transform.TransformPoint(s.At);
            facing = transform.rotation * s.Turn;
            return found;
        }

        internal Vector3 World(in HomeSpot s) => transform.TransformPoint(s.At);
        internal Quaternion Facing(in HomeSpot s) => transform.rotation * s.Turn;

        internal Part Piece(string piece, bool needed = false) => new Part(transform, Thing.Named(this, piece, needed));

        /// <summary>An empty object at a marked point, facing into the room, with a behaviour on it. Null when the room has no such point.</summary>
        internal T Put<T>(string spot, string called = null) where T : Interactable
        {
            if (!HomeSpots.Find(Id, spot, out var s)) return null;
            return Put<T>(World(s), Facing(s), called ?? spot);
        }

        internal T Put<T>(Vector3 at, Quaternion facing, string called) where T : Interactable
        {
            var g = new GameObject(called);
            g.SetActive(false); // it should know its room before it wakes up
            g.transform.SetParent(Things, false);
            g.transform.SetPositionAndRotation(at, facing);
            var it = g.AddComponent<T>();
            it.Room = this;
            g.SetActive(true);
            return it;
        }

        /// <summary>Hangs a part of the model below an object with the axes of the room, right at the pivot of that part, so that it can be turned
        /// and carried without knowing how it was exported.</summary>
        internal Transform Holder(string piece, Transform under = null)
        {
            var part = Thing.Named(this, piece, false);
            if (part == null) return null;
            var t = new GameObject(piece + " holder").transform;
            t.SetParent(under != null ? under : Things, false);
            t.SetPositionAndRotation(part.position, transform.rotation);
            part.SetParent(t, true);
            return t;
        }
    }

    /// <summary>A small thing in a room that answers to touch. It sits on an empty object at its marked spot; the parts that move belong to the model.</summary>
    public abstract class RoomThing : Thing
    {
        protected Home Home => Room;
        public override float Range => 1.5f;
        public override Vector3 Focus => transform.position;
        protected internal override float WakeRadius => 12f;

        protected Part Piece(string piece, bool needed = true) => Home.Piece(piece, needed);
        protected static void Say(string text, float seconds = 3.5f) => Hud.Screen?.Caption(text, seconds);
    }
}
