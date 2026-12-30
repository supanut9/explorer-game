using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    // The small tools every Thing shares: moving parts, buttons, springs, measuring and finding a place to stand.
    public abstract partial class Thing
    {
        static readonly HashSet<string> s_Missing = new HashSet<string>();
        static readonly List<Collider> s_Solids = new List<Collider>();
        static readonly List<MeshFilter> s_Filters = new List<MeshFilter>();
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];
        static readonly Collider[] s_Near = new Collider[24];
        static readonly List<Thing> s_Above = new List<Thing>(4);

        /// <summary>A moving piece of a model. It remembers how it rested and turns from there in the axes of the whole
        /// model (x right, y up, z front), so it does not matter how the piece itself was exported.</summary>
        public readonly struct Part
        {
            public readonly Transform T;
            public readonly bool Exists;
            readonly Transform root;
            readonly Quaternion rest, toParent, toRoot;
            readonly Vector3 restAt;

            public Part(Transform root, Transform part)
            {
                T = part;
                this.root = root;
                Exists = part != null;
                rest = Exists ? part.localRotation : Quaternion.identity;
                restAt = Exists ? part.localPosition : Vector3.zero;
                toRoot = Quaternion.identity;
                if (Exists) toRoot = Quaternion.Inverse(root.rotation) * (part.parent != null ? part.parent.rotation : Quaternion.identity);
                toParent = Quaternion.Inverse(toRoot);
            }

            public Part(Component owner, string name, bool needed = true) : this(owner.transform, Named(owner, name, needed)) { }

            public void Turn(Quaternion q) { if (Exists) T.localRotation = toParent * q * toRoot * rest; }

            /// <summary>Metres from where it rested, along the axes of the whole model.</summary>
            public void Shift(Vector3 v) { if (Exists) T.localPosition = restAt + T.parent.InverseTransformVector(root.TransformDirection(v)); }
        }

        /// <summary>One button read as presses. Works for real buttons and for the test bot, whose "down" stays on while it holds.</summary>
        public struct Press
        {
            public bool Down, Held, Up;
            /// <summary>How long it has been held. On the frame it goes up: how long it was held.</summary>
            public float Seconds;
            bool was, deaf;

            public void Read(bool raw, float dt)
            {
                if (!Game.Playing) { Swallow(); return; }
                if (deaf) { deaf = raw; raw = false; }
                Down = raw && !was;
                Up = was && !raw;
                Held = raw;
                if (Down) Seconds = 0f; else if (raw) Seconds += dt;
                was = raw;
            }

            /// <summary>Ignore the press that is going on right now.</summary>
            public void Swallow() { deaf = true; was = Down = Held = Up = false; Seconds = 0f; }
        }

        /// <summary>A damped spring: lamps, bells, lids, everything that swings back.</summary>
        public struct Sway
        {
            public float X, V;
            public void Step(float dt, float stiff, float damp, float push = 0f)
            {
                // In small equal steps: a stiff spring then feels the same at 30 and at 120 pictures a second, and never runs away.
                int n = Mathf.Max(1, Mathf.RoundToInt(dt * 120f));
                for (float h = dt / n; n > 0; n--)
                {
                    V += (push - X * stiff - V * damp) * h;
                    X += V * h;
                }
            }
        }

        /// <summary>The wind at one spot, looked up a few times a second and smoothed in between.</summary>
        public struct Breeze
        {
            public float Now;
            float goal, wait;
            public void Step(Vector3 p, float dt)
            {
                wait -= dt;
                if (wait <= 0f) { goal = Wind.GustAt(p); wait = 0.18f + (Mathf.Abs(p.x + p.z) % 1f) * 0.08f; }
                Now += (goal - Now) * Mathf.Min(1f, dt * 5f);
            }
        }

        /// <summary>A child of a model by name, never the model itself: a prop called "bell" may well have a part called "bell".
        /// Says so once when it is missing; the thing then works without it.</summary>
        protected static Transform Named(Component owner, string name, bool needed = true)
        {
            Transform t = null;
            for (int i = 0; t == null && i < owner.transform.childCount; i++) t = Bank.Child(owner.transform.GetChild(i), name);
            if (t == null && needed && s_Missing.Add(owner.name + "/" + name))
                Debug.LogWarning($"{owner.name} has no part called '{name}', so that part will not move.", owner);
            return t;
        }

        string called;

        /// <summary>True when the object or the model it shows has this word in its name (lower case). Objects in the scene are
        /// named for people, such as "Kite" or "Harbour bell"; the mesh keeps the name from the art folder.</summary>
        protected bool Called(string word)
        {
            if (called == null)
            {
                called = name;
                GetComponentsInChildren(true, s_Filters);
                foreach (var f in s_Filters)
                {
                    if (f.sharedMesh == null) continue;
                    called += " " + f.sharedMesh.name;
                    break;
                }
                s_Filters.Clear();
                called = called.ToLowerInvariant();
            }
            return called.Contains(word);
        }

        /// <summary>Takes the collision shapes off a part that swings all day: physics need not follow it, and it shoves nobody.</summary>
        protected static void Airy(Transform part)
        {
            if (part == null) return;
            part.GetComponentsInChildren(true, s_Solids);
            foreach (var c in s_Solids) c.enabled = false;
            s_Solids.Clear();
        }

        /// <summary>For solid things that move by their own rules: with a body of their own they are cheap to move.</summary>
        protected static Rigidbody Bodied(Transform thing)
        {
            if (!thing.TryGetComponent(out Rigidbody body)) body = thing.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            return body;
        }

        /// <summary>A model that came without collision shapes gets its visible ones, so that people can stand on it.</summary>
        protected static void Solid(Transform model)
        {
            if (model.GetComponentInChildren<Collider>(true) != null) return;
            model.GetComponentsInChildren(true, s_Filters);
            foreach (var f in s_Filters) if (f.sharedMesh != null && f.sharedMesh.isReadable) f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
            s_Filters.Clear();
        }

        // The player falls faster than a stone, so that jumps feel crisp. In step with PlayerFeel.
        const float RiseG = 20f, FallG = 27f;

        /// <summary>The push that carries the player from here to there, passing "over" metres above the higher of the two.</summary>
        protected static Vector3 Arc(Vector3 from, Vector3 to, float over)
        {
            float top = Mathf.Max(from.y, to.y) + over, up = Mathf.Sqrt(2f * RiseG * (top - from.y));
            float time = up / RiseG + Mathf.Sqrt(2f * (top - to.y) / FallG);
            Vector3 flat = Flat(to - from);
            float far = flat.magnitude;
            return (far > 0.01f ? flat / far * (far / time + 0.75f * time) : Vector3.zero) + Vector3.up * up; // the air takes a little
        }

        protected static Transform Point(string name, Transform parent, Vector3 local = default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        /// <summary>The size of a model, or of one of its parts, in the axes of space. Collision shapes are left out.</summary>
        protected static bool Measure(Transform part, Transform space, out Bounds box)
        {
            box = default;
            if (part == null) return false;
            bool any = false;
            Matrix4x4 to = space.worldToLocalMatrix;
            part.GetComponentsInChildren(true, s_Filters);
            foreach (var f in s_Filters)
            {
                if (f.sharedMesh == null || f.name.StartsWith("col_", StringComparison.Ordinal)) continue;
                Bounds m = f.sharedMesh.bounds;
                Matrix4x4 k = to * f.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -m.extents.x : m.extents.x, (i & 2) == 0 ? -m.extents.y : m.extents.y, (i & 4) == 0 ? -m.extents.z : m.extents.z);
                    Vector3 c = k.MultiplyPoint3x4(m.center + corner);
                    if (any) box.Encapsulate(c); else { box = new Bounds(c, Vector3.zero); any = true; }
                }
            }
            s_Filters.Clear();
            return any;
        }

        /// <summary>Where feet can stand near a point. Piers, bridges and floors count, the player and one ignored thing do not.</summary>
        public static bool Stand(Vector3 p, out Vector3 feet, Transform ignore = null, float up = 1.3f, float down = 2.5f)
        {
            float ground = Island.Ready ? Island.Height(p.x, p.z) : float.NegativeInfinity;
            bool found = ground <= p.y + up && ground >= p.y - down;
            float best = found ? ground : float.NegativeInfinity;
            Transform self = Player.Exists ? Player.Current.Root : null;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * up, Vector3.down, s_Hits, up + down, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = s_Hits[i];
                if (h.normal.y < 0.62f || h.point.y <= best || Mine(h.transform, self) || Mine(h.transform, ignore)) continue;
                best = h.point.y;
                found = true;
            }
            feet = new Vector3(p.x, found ? best : p.y, p.z);
            return found;
        }

        /// <summary>True when a person fits here without touching anything but the ground.</summary>
        protected static bool Fits(Vector3 feet, Transform ignore = null)
        {
            Transform self = Player.Exists ? Player.Current.Root : null;
            int n = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.25f, 0.22f, s_Near, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!Mine(s_Near[i].transform, self) && !Mine(s_Near[i].transform, ignore)) return false;
            return true;
        }

        /// <summary>Whether a fence, a wall or a post stands on this way. The ground and whatever one can walk up do not count, nor does what it already touches.</summary>
        protected static bool InTheWay(Vector3 from, Vector3 way, float far, float wide, Transform ignore = null)
        {
            Transform self = Player.Exists ? Player.Current.Root : null;
            int n = Physics.SphereCastNonAlloc(from, wide, way, s_Hits, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (s_Hits[i].distance > 0f && s_Hits[i].normal.y < 0.6f && !Mine(s_Hits[i].transform, self) && !Mine(s_Hits[i].transform, ignore)) return true;
            return false;
        }

        /// <summary>How a round thing has to move aside, over the ground, to stop touching what stands beside it.</summary>
        protected static Vector3 PushedOut(SphereCollider ball, float r, Transform ignore = null)
        {
            Transform self = Player.Exists ? Player.Current.Root : null, t = ball.transform;
            Vector3 aside = Vector3.zero;
            int n = Physics.OverlapSphereNonAlloc(t.position, r, s_Near, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = s_Near[i];
                if (c == ball || c is TerrainCollider || Mine(c.transform, self) || Mine(c.transform, ignore)) continue;
                if (Physics.ComputePenetration(ball, t.position, t.rotation, c, c.transform.position, c.transform.rotation, out Vector3 d, out float deep) && d.y < 0.6f) aside += Flat(d) * deep;
            }
            return aside;
        }

        /// <summary>Where a hand that comes from there meets the thing: on its skin, not inside it and not in front of it.</summary>
        protected static bool Skin(Vector3 from, Vector3 to, Transform owner, out Vector3 at)
        {
            float far = Vector3.Distance(from, to), best = far;
            int n = far > 0.05f ? Physics.RaycastNonAlloc(from, to - from, s_Hits, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : 0;
            for (int i = 0; i < n; i++) if (s_Hits[i].distance < best && Mine(s_Hits[i].collider.transform, owner)) best = s_Hits[i].distance;
            at = far > 0.05f ? Vector3.Lerp(from, to, best / far) : to;
            return best < far;
        }

        protected static bool Mine(Transform t, Transform owner) => owner != null && t != null && t.IsChildOf(owner);

        /// <summary>True when the point is under a walkable depth of water.</summary>
        protected static bool Wet(Vector3 feet, float depth = 0.45f) => WaterSurface.Depth(feet) > depth;

        /// <summary>How deep the water is here between two waves, below 0 on dry land. For everything that must stay on its side of the shore.</summary>
        protected static float Still(Vector3 feet)
        {
            if (!Island.Ready) return -1f;
            float level = Island.WaterLevel(feet.x, feet.z, out var kind);
            return kind == WaterKind.None ? -1f : level - feet.y;
        }

        protected static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        protected static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        protected static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        /// <summary>A little different every time, so nothing sounds like a machine.</summary>
        protected static float Vary(float by = 0.06f) => 1f + UnityEngine.Random.Range(-by, by);

        /// <summary>Tells the thing a collider belongs to that something hit it. A tree trunk answers too.</summary>
        internal static void Knock(Collider c, Vector3 point, Vector3 velocity)
        {
            if (c == null) return;
            // A cart carries a Pushable that has switched itself off: ask the first one that is working.
            Thing it = null;
            c.GetComponentsInParent(false, s_Above);
            foreach (var t in s_Above) if (t.isActiveAndEnabled) { it = t; break; }
            s_Above.Clear();
            if (it != null) it.Bump(point, velocity);
            else if (c is CapsuleCollider) ShakeTree.Hit(point, velocity.magnitude);
        }

        /// <summary>The camera, when there is one.</summary>
        protected static bool Eye(out Transform eye)
        {
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            eye = cam != null ? cam.transform : null;
            return eye != null;
        }
    }
}
