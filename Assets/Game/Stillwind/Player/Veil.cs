using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What comes between the lens and the explorer gives way. A fence, a flag line or a sail thins out where it is in the way, and the shader does
    /// that (SwUnveil). A bell, a barrel, a swing or a door goes as a whole (Compact): with a dotted hole it looked broken. A material that can do either
    /// costs more to draw, so a thing wears it only as long as it is in the way.</summary>
    [DefaultExecutionOrder(5001), DisallowMultipleComponent, AddComponentMenu("")] // after everybody who may borrow the view
    public sealed class Veil : MonoBehaviour
    {
        /// <summary>Nothing that can thin out is drawn closer to the lens than this. Films choose their places, so there it may be more; whoever takes a photograph
        /// wants to see what is really there.</summary>
        static float Near => Game.Mode == GameMode.Photo ? 0.35f : Shown ? 0.55f : 1.5f;
        float m_Near;
        const float Cell = 8f, Large = 4.5f, Slim = 4.2f;

        sealed class Thing { public MeshRenderer Shown; public bool Soft, Thin, Big; public Transform Prop; public Way Way; public int From; public Compact Whole; }

        static readonly int Near_ = Shader.PropertyToID("_UnveilNear"), From_ = Shader.PropertyToID("_UnveilFrom");
        readonly Dictionary<Vector2Int, List<Thing>> m_Cells = new Dictionary<Vector2Int, List<Thing>>();
        readonly List<Thing> m_Worn = new List<Thing>();
        readonly List<Thing> m_Loose = new List<Thing>(); // boats, carts, crates and balls of snow go where somebody takes them, so no cell knows them
        static readonly Dictionary<(Material, int), Material> s_Thin = new Dictionary<(Material, int), Material>();
        static readonly Dictionary<Material, Material> s_Plain = new Dictionary<Material, Material>();
        static readonly List<Material> s_Paint = new List<Material>();
        CameraRig m_Rig;

        /// <summary>What thins out at the moment, for tests and robots.</summary>
        public int Worn => m_Worn.Count;

        /// <summary>Something small enough to fade as one piece, with everything that belongs to it.</summary>
        sealed class Compact
        {
            public readonly List<Thing> Things = new List<Thing>();
            readonly Transform of;
            Renderer[] looks, solid;
            BodyFade fade;
            public float Left = 1f, Clear; // how much of it is drawn, and for how many seconds nothing has been behind it
            public bool Gone;
            public int Asked;
            public readonly bool Complete; // the whole prop, and not one part of a larger one

            public Compact(Transform of, bool complete) { this.of = of; Complete = complete; Gather(); }

            /// <summary>The flap of a mailbox and the papers on a board come loose or are put up later than this starts.</summary>
            public void Gather()
            {
                if (of == null) return;
                Renderer[] now = of.GetComponentsInChildren<MeshRenderer>(true);
                if (looks != null && now.Length == looks.Length) return;
                Forget();
                looks = now;
                solid = System.Array.FindAll(now, Firm);
                if (solid.Length == 0) solid = now;
            }

            /// <summary>The light of a thing is not a part of it. The glow of a singing stone reaches five metres, right up to the lens: whoever touched the stone saw it vanish.</summary>
            static bool Firm(Renderer r)
            {
                r.GetSharedMaterials(s_Paint);
                foreach (var m in s_Paint) if (m != null && m.renderQueue <= 2500) return true;
                return false;
            }

            public void Show(float left) { Left = left; if (fade != null || left < 1f) (fade ??= new BodyFade(looks)).Show(left); }
            public void Forget() { Show(1f); Gone = false; fade?.Forget(); fade = null; }

            /// <summary>How it gives way. Small: when it is near the lens or in the way, judged by the box around it. Large: such a box is mostly air, so only when
            /// its solid parts hide somebody or nearly touch the lens. Board: a door, judged by its own leaf.</summary>
            public Rule By;
            public MeshRenderer Leaf;
            public bool Gate; // there is nothing behind it, so nobody misses it
            public Door Way;
            public float Hiding; // for how many seconds in a row a large one has hidden somebody
            public Transform Of => of;

            public Bounds Around()
            {
                Bounds all = default;
                bool any = false;
                foreach (var r in solid) if (r != null && r.enabled && r.gameObject.activeInHierarchy) { if (any) all.Encapsulate(r.bounds); else all = r.bounds; any = true; }
                return all;
            }
        }
        enum Rule { Small, Large, Board }
        const float Broad = 2.7f, Tall = 3.6f, Higher = 5.5f;
        readonly Dictionary<Transform, Compact> m_Compact = new Dictionary<Transform, Compact>();
        readonly List<Compact> m_Fading = new List<Compact>();
        Vector3 m_Eye, m_Off;
        float m_Turning; // degrees a second, how fast the view goes round the explorer

        /// <summary>The whole prop when it is small, otherwise this one part of it, such as the bell in its house.</summary>
        Compact One(MeshRenderer r, Transform prop, Way way, bool cloth)
        {
            string mesh = r.TryGetComponent(out MeshFilter f) && f.sharedMesh != null ? f.sharedMesh.name : "";
            if (way != Way.Never || mesh.StartsWith("fence") || mesh.StartsWith("stone_wall")) return null; // in a fence a hole that comes along is quieter than one piece after the other
            Compact it;
            if (prop.TryGetComponent(out Door door))
            {
                if (mesh != "door" && mesh != "gate") return null;
                if (!m_Compact.TryGetValue(r.transform, out it)) m_Compact[r.transform] = it = new Compact(r.transform, false) { By = Rule.Board, Leaf = r, Way = door, Gate = mesh == "gate" };
                return it;
            }
            static bool Small(Vector3 size) => size.x < Broad && size.z < Broad && size.y < Tall;
            static bool Middling(Vector3 size) => size.x < Large && size.z < Large && size.y < Higher;
            if (!m_Compact.TryGetValue(prop, out it))
            {
                it = new Compact(prop, true);
                Vector3 all = it.Around().size;
                it.By = Small(all) ? Rule.Small : Rule.Large;
                m_Compact[prop] = it = !Room(prop) && (Small(all) || !cloth && Middling(all)) ? it : null; // a round house is no larger than a tent, but nobody wants to stand in the grass all of a sudden
            }
            if (it != null) return it;
            if (!Small(r.bounds.size))
            {
                if (cloth || Room(prop) || !Middling(r.bounds.size) || !Solid(r.transform)) return null;
                if (!m_Compact.TryGetValue(r.transform, out it)) m_Compact[r.transform] = it = new Compact(r.transform, false) { By = Rule.Large };
                return it;
            }
            Transform of = r.transform; // the cushion belongs to its chair: nothing may fade with two things at once
            for (Transform t = of.parent; t != null && t != prop; t = t.parent) if (t.TryGetComponent(out MeshRenderer up) && Small(up.bounds.size)) of = t;
            if (!m_Compact.TryGetValue(of, out it)) m_Compact[of] = it = new Compact(of, false);
            return it;
        }

        /// <summary>Right before the lens, or between it and two of head, chest and hips. What somebody leans on or plays has to do both, or nobody would see
        /// from the front what they play on.</summary>
        bool Covers(Compact it, Vector3 eye, bool played, float dt)
        {
            if (Carries(it)) return false;
            if (it.By == Rule.Large)
            {
                // The post of a swing that only flits past while somebody looks round may stay.
                bool hides = false;
                if (played) foreach (var c in m_Struck) hides |= c != null && c.transform.IsChildOf(it.Of);
                it.Hiding = hides ? it.Hiding + dt : 0f;
                return it.Hiding > (it.Gone ? 0f : 0.12f) || Touches(it, eye);
            }
            if (it.By == Rule.Board) return (it.Way == null || it.Gate || it.Way.Ajar > 0f) && Leans(it, eye, played); // a house without its door has a hole
            Bounds b = it.Around();
            float near = Game.Mode == GameMode.Photo ? 0.3f : it.Gone ? 1.45f : 1.2f;
            bool close = b.SqrDistance(eye) < near * near;
            bool beside = Player.Exists && b.SqrDistance(Player.Current.Position + new Vector3(0f, 0.7f, 0f)) < 0.8f * 0.8f;
            if (!played) return close && !beside;
            if (it.Complete) foreach (var t in it.Things) if (t.Shown != null && Hides(t)) return true; // the seat of the swing stays when only a post of it is in the way
            // what lies lower than both the lens and the feet cannot stand between them: a stool below the landing
            if (close && !beside && b.max.y > Mathf.Min(Player.Current.Position.y, eye.y) + 0.1f) return true;
            b.Expand(it.Gone ? 0.3f : 0.16f);
            return (close || !beside) && Between(b, eye);
        }

        /// <summary>What the explorer stands on stays, or they would stand on nothing. In a photograph what they lie or sit on stays too. While one plays, a hammock before
        /// its own sleeper still gives way.</summary>
        static bool Carries(Compact it)
        {
            bool photo = Game.Mode == GameMode.Photo;
            if (!photo && !Shown) return false;
            if (photo && Mount.Under != null && (Mount.Under.IsChildOf(it.Of) || it.Of.IsChildOf(Mount.Under))) return true;
            return Floor() != null && Floor().transform.IsChildOf(it.Of);
        }

        /// <summary>Will it be in the way again in a moment, if the view goes on turning as it does now? A swing has two legs, and it came back for a blink between them.</summary>
        bool Soon(Compact it, Vector3 eye)
        {
            if (it.By != Rule.Large || Mathf.Abs(m_Turning) < 8f || Carries(it)) return false;
            Vector3 feet = Player.Current.Position;
            for (float ahead = 0.3f; ahead < 1f; ahead += 0.3f)
            {
                Vector3 from = feet + Quaternion.Euler(0f, m_Turning * ahead, 0f) * (eye - feet);
                int n = 0;
                foreach (float high in s_Body)
                    if (Physics.Linecast(from, feet + new Vector3(0f, high, 0f), out RaycastHit hit, 1, QueryTriggerInteraction.Ignore) && hit.collider.transform.IsChildOf(it.Of)) n++;
                if (n >= 2 || Touches(it, from)) return true;
            }
            return false;
        }

        static readonly Collider[] s_Touch = new Collider[24];
        static bool Touches(Compact it, Vector3 eye)
        {
            float near = Game.Mode == GameMode.Photo ? 0.25f : it.Gone ? 0.75f : 0.5f;
            for (int n = Physics.OverlapSphereNonAlloc(eye, near, s_Touch, 1, QueryTriggerInteraction.Ignore); n-- > 0;) if (s_Touch[n].transform.IsChildOf(it.Of)) return true;
            return false;
        }

        // An open door is a board. Is it right before the lens, or between it and the explorer?
        static bool Leans(Compact it, Vector3 eye, bool played)
        {
            if (it.Leaf == null) return false;
            Transform t = it.Leaf.transform;
            Bounds b = it.Leaf.localBounds;
            Vector3 from = t.InverseTransformPoint(eye);
            float near = Game.Mode == GameMode.Photo ? 0.25f : it.Gone ? 0.65f : 0.45f;
            if (b.SqrDistance(from) < near * near) return true;
            if (!played) return false;
            b.Expand(it.Gone ? 0.3f : 0.1f);
            int n = 0;
            foreach (float high in s_Body)
            {
                Vector3 way = t.InverseTransformPoint(Player.Current.Position + new Vector3(0f, high, 0f)) - from;
                if (b.IntersectRay(new Ray(from, way), out float at) && at < way.magnitude - 0.2f) n++;
            }
            return n >= 2;
        }

        static readonly Dictionary<Collider, (bool slim, Transform of)> s_Slim = new Dictionary<Collider, (bool, Transform)>();
        static readonly Dictionary<Collider, (Transform prop, Way way)> s_Ways = new Dictionary<Collider, (Transform, Way)>();

        /// <summary>How something large gets out of the way of the view.</summary>
        enum Way { Never, Below, Beside }
        static Way Of(Transform prop) => prop.Find("col_deck") != null && prop.Find("col_tower") == null ? Way.Below : prop.Find("col_hull") != null ? Way.Beside : Way.Never;

        /// <summary>A deck is a floor, for the lens too, but not for whoever swims or wades below it: they are seen through the planks. The hull of a boat
        /// lets the view through to those who swim beside it. Before, both pushed the lens right into the head of every swimmer.</summary>
        static bool Yields(Transform prop, Way way)
        {
            if (way == Way.Never || !Player.Exists) return false;
            return way == Way.Below ? Player.Current.Position.y < prop.position.y - 0.6f : Player.Current.State == MoveState.Swim;
        }

        /// <summary>In centimetres, the height below which a thing stays as it is. Planks never dissolve behind whoever walks on them, the posts and ropes above them do.</summary>
        static int From(Thing t) => t.Way == Way.Below && t.Prop != null && !Yields(t.Prop, t.Way) ? Mathf.RoundToInt(t.Prop.position.y * 100f) + 8 : All;
        const int All = -100000;

        public static bool Yields(Collider c)
        {
            if (!s_Ways.TryGetValue(c, out var it)) { Transform prop = Whole(c); s_Ways[c] = it = (prop, Of(prop)); }
            return it.way != Way.Never && it.prop != null && Yields(it.prop, it.way);
        }

        /// <summary>A bell, a signpost, a haystack: it thins out when it is in the way, so the lens may pass behind it. Before, it was pushed right into the
        /// explorer whenever somebody looked round beside one.</summary>
        public static bool Passes(Collider c)
        {
            if (!s_Slim.TryGetValue(c, out var it)) { Transform prop = Whole(c); s_Slim[c] = it = (Slight(prop), prop); }
            return it.slim && (Floor() == null || it.of == null || !Floor().transform.IsChildOf(it.of));
        }

        static Collider s_Floor;
        static int s_FloorAsked = -1;
        static readonly Dictionary<Transform, float> s_Tops = new Dictionary<Transform, float>(); // how far a thing rises above its own place

        /// <summary>What the explorer stands on, unless it is the ground: a haystack, a rock that hangs in the air. It stays as long as they stand on it or hop, and the lens
        /// stays out of it. Before, whoever looked up from one saw the explorer stand on nothing.</summary>
        static Collider Floor()
        {
            if (s_FloorAsked == Time.frameCount) return s_Floor;
            s_FloorAsked = Time.frameCount;
            MoveState state = Player.Exists ? Player.Current.State : MoveState.Swim;
            if (state == MoveState.Air) return s_Floor;
            s_Floor = null;
            // as wide as the body rests on: at the rim of a rock its middle already hangs over the edge
            if (state != MoveState.Ground || !Physics.SphereCast(Player.Current.Position + new Vector3(0f, 0.5f, 0f), 0.19f, Vector3.down, out RaycastHit hit, 0.61f, 1, QueryTriggerInteraction.Ignore)
                || hit.collider is TerrainCollider) return null;
            Transform of = Whole(hit.collider);
            if (!s_Tops.TryGetValue(of, out float top))
            {
                foreach (var r in of.GetComponentsInChildren<MeshRenderer>()) top = Mathf.Max(top, r.bounds.max.y - of.position.y);
                s_Tops[of] = top;
            }
            return s_Floor = of.position.y + top < Player.Current.Position.y + 0.7f ? hit.collider : null; // a tent has a floor too, but its walls still have to go
        }

        static bool Slight(Transform prop)
        {
            if (Of(prop) == Way.Below || Room(prop)) return false; // a floor stays a floor, also for whoever looks up from it
            bool any = false;
            Bounds all = default;
            foreach (var r in prop.GetComponentsInChildren<MeshRenderer>())
            {
                r.GetSharedMaterials(s_Paint);
                bool can = false;
                foreach (var m in s_Paint) can |= m != null && m.shader.name == "Stillwind/Prop";
                if (!can) continue;
                if (any) all.Encapsulate(r.bounds); else all = r.bounds;
                any = true;
            }
            return any && all.size.x < Slim && all.size.z < Slim;
        }

        /// <summary>The thing this belongs to.</summary>
        static Transform Whole(Collider c)
        {
            var thing = c.GetComponentInParent<Interactable>();
            return thing != null ? thing.transform : Prop(c.transform);
        }

        static Transform Prop(Transform t)
        {
            while (t.parent != null && t.parent.parent != null) t = t.parent; // props hang in a group, groups are at the top
            return t.parent != null && t.parent.TryGetComponent<Interactable>(out _) ? t.parent : t; // and a ball of snow that somebody has made hangs in nothing
        }

        /// <summary>Walls, floor and heavy furniture of a room are one single model. If a table in it thinned out, the walls would go with it.</summary>
        static bool Room(Transform t) => t.TryGetComponent<Home>(out _);

        // stand so close that they would stay, but nobody sees the explorer behind them: until when
        readonly Dictionary<Transform, float> m_Hides = new Dictionary<Transform, float>();
        readonly List<Transform> m_Over = new List<Transform>(4);
        readonly HashSet<Transform> m_Asked = new HashSet<Transform>();
        readonly HashSet<MeshRenderer> m_Known = new HashSet<MeshRenderer>();
        readonly List<Collider> m_Struck = new List<Collider>(3); // what hides the explorer in this very frame
        static readonly Transform[] s_By = new Transform[3];
        static readonly float[] s_Body = { 1.32f, 0.95f, 0.6f };

        /// <summary>Is a tent, a notice board or a snowman right before the explorer? Two of head, chest and hips count.</summary>
        void Hiding(Vector3 eye)
        {
            Vector3 feet = Player.Current.Position;
            int n = 0;
            m_Struck.Clear();
            foreach (float high in s_Body)
                if (Physics.Linecast(eye, feet + new Vector3(0f, high, 0f), out RaycastHit hit, 1, QueryTriggerInteraction.Ignore) && !Room(s_By[n] = Whole(hit.collider))) { n++; m_Struck.Add(hit.collider); }
            if (n < (Player.Current.State == MoveState.Attached ? 3 : 2)) { m_Struck.Clear(); return; } // a bench keeps its back while somebody sits on it
            while (n-- > 0)
            {
                m_Hides[s_By[n]] = Time.time + 0.5f;
                if (m_Asked.Add(s_By[n])) foreach (var r in s_By[n].GetComponentsInChildren<MeshRenderer>()) if (m_Known.Add(r)) Learn(r, !Solid(s_By[n])); // the papers on the board came later than the board
            }
        }

        bool Hides(Thing t)
        {
            if (m_Hides.Count == 0) return false;
            foreach (var (by, until) in m_Hides) if (by != null && t.Shown.transform.IsChildOf(by)) return true;
            return false;
        }

        /// <summary>A wheel with spokes stops no ray, but from a step away one single spoke is as wide as a face.</summary>
        static bool Between(Bounds b, Vector3 eye)
        {
            int n = 0;
            foreach (float high in s_Body)
            {
                Vector3 to = Player.Current.Position + new Vector3(0f, high, 0f) - eye;
                if (b.Contains(eye) || b.IntersectRay(new Ray(eye, to), out float at) && at < to.magnitude - 0.35f) n++;
            }
            return n >= 2;
        }

        void Forgive()
        {
            if (m_Hides.Count == 0) return;
            m_Over.Clear();
            foreach (var (by, until) in m_Hides) if (by == null || Time.time > until) m_Over.Add(by);
            foreach (var by in m_Over) m_Hides.Remove(by);
        }

        void Learn(MeshRenderer r, bool cloth)
        {
            r.GetSharedMaterials(s_Paint);
            bool can = false;
            foreach (var m in s_Paint) can |= Can(m);
            Vector3 size = r.bounds.size;
            Transform prop = Prop(r.transform);
            if (r.name == "door" && !Room(prop) && !prop.TryGetComponent<Door>(out _)) return; // the mill's never opens: it is a piece of the wall, and behind it there is nothing to see
            Way way = Of(prop);
            float large = way == Way.Below ? 7.2f : Large; // the end of a pier is one piece, with its lamp, crates and posts
            bool big = !cloth && (size.x > large || size.z > large);
            if (!can || r.name == "heart" || Room(r.transform) || // the seed of the big tree fades by itself (SeedFade)
                 big && way == Way.Never) return; // the camera keeps out of these by itself
            var thing = new Thing { Shown = r, Soft = cloth, Prop = prop, Way = way, Big = big, Whole = One(r, prop, way, cloth) };
            thing.Whole?.Things.Add(thing);
            if (Moves(prop)) { m_Loose.Add(thing); return; }
            Bounds b = r.bounds;
            for (int x = At(b.min.x); x <= At(b.max.x); x++)
                for (int z = At(b.min.z); z <= At(b.max.z); z++)
                {
                    var at = new Vector2Int(x, z);
                    if (!m_Cells.TryGetValue(at, out var list)) m_Cells[at] = list = new List<Thing>();
                    list.Add(thing);
                }
        }

        static bool Moves(Transform prop) => prop.TryGetComponent<Rowboat>(out _) || prop.TryGetComponent<Barrow>(out _) || prop.TryGetComponent<Pushable>(out _) || prop.TryGetComponent<Snowball>(out _);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Thin.Clear(); s_Plain.Clear(); s_Slim.Clear(); s_Ways.Clear(); s_Tops.Clear(); s_Floor = null; s_FloorAsked = -1; s_Now = null; }

        void Start()
        {
            m_Rig = GetComponent<CameraRig>();
            s_Now = this;
            s_Slim.Clear();
            s_Ways.Clear();
            s_Tops.Clear();
            var wild = FindAnyObjectByType<Scatter>(); // trees and bushes can do it all the time
            var soft = new Dictionary<Transform, bool>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                Transform t = r.transform;
                if (wild != null && t.IsChildOf(wild.transform) || t.IsChildOf(transform) || t.GetComponentInParent<IPlayer>() != null) continue;
                r.GetSharedMaterials(s_Paint);
                bool can = false;
                foreach (var m in s_Paint) can |= Can(m);
                if (!can) continue;
                Transform prop = Prop(t);
                if (!soft.TryGetValue(prop, out bool cloth)) soft[prop] = cloth = !Solid(prop);
                m_Known.Add(r);
                Learn(r, cloth);
            }
        }

        void OnDestroy() { foreach (var it in m_Compact.Values) it?.Forget(); }

        static Veil s_Now;
        /// <summary>A ball of snow has become the head of another one, or has lost its place: from now on it comes and goes with whatever it hangs on.</summary>
        internal static void Again(Transform part)
        {
            Veil v = s_Now;
            if (v == null) return;
            for (int i = v.m_Loose.Count - 1; i >= 0; i--)
            {
                Thing t = v.m_Loose[i];
                if (t.Shown != null && !t.Shown.transform.IsChildOf(part)) continue;
                v.m_Loose.RemoveAt(i);
                v.Drop(t);
            }
            foreach (var r in part.GetComponentsInChildren<MeshRenderer>()) { v.m_Known.Add(r); v.Learn(r, false); }
            if (v.m_Compact.TryGetValue(Prop(part), out Compact whole)) whole?.Gather();
        }

        /// <summary>Whoever rolls snowballs all day leaves none of them behind in here.</summary>
        void Drop(Thing t)
        {
            if (t.Thin) { Wear(t, false); m_Worn.Remove(t); }
            m_Known.Remove(t.Shown);
            m_Asked.Remove(t.Prop);
            s_Tops.Remove(t.Prop);
            if (t.Whole == null) return;
            t.Whole.Forget();
            m_Fading.Remove(t.Whole);
            m_Compact.Remove(t.Whole.Of);
        }

        static int At(float metres) => Mathf.FloorToInt(metres / Cell);
        static bool Can(Material m) => m != null && m.shader.name == "Stillwind/Prop" && !m.IsKeywordEnabled("_UNVEIL");

        static bool Solid(Transform prop)
        {
            foreach (var c in prop.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger && !c.name.StartsWith("col_rail")) return true; // posts make no wall out of the washing between them
            return false;
        }

        void OnDisable()
        {
            foreach (var t in m_Worn) Wear(t, false);
            m_Worn.Clear();
            foreach (var it in m_Fading) it.Forget();
            m_Fading.Clear();
        }

        void LateUpdate()
        {
            Camera lens = m_Rig != null ? m_Rig.Camera : null;
            if (lens == null) return;
            Vector3 eye = lens.transform.position, way = Vector3.zero;
            bool played = Player.Exists && Shown;
            if (played)
            {
                way = Player.Current.Position + new Vector3(0f, 0.85f, 0f) - eye;
                if (way.sqrMagnitude > 200f) played = false;
            }
            if (played) Hiding(eye); else { m_Hides.Clear(); m_Struck.Clear(); }
            if (Mathf.Abs(Near - m_Near) > 0.01f) { m_Near = Near; foreach (var m in s_Thin.Values) if (m != null) m.SetFloat(Near_, m_Near); }
            Forgive();
            float dt = Mathf.Min(Time.timeScale < 0.9f ? Time.unscaledDeltaTime : Time.deltaTime, 0.1f); // the photo camera flies through a world that stands almost still
            for (int i = m_Worn.Count - 1; i >= 0; i--)
                if (m_Worn[i].Shown == null) m_Worn.RemoveAt(i);
                else if (!InTheWay(m_Worn[i], eye, way, played, 0.3f)) { Wear(m_Worn[i], false); m_Worn.RemoveAt(i); }
                else if (m_Worn[i].From != From(m_Worn[i])) { Wear(m_Worn[i], false); Wear(m_Worn[i], true); } // somebody jumped from the pier or climbed onto it
            if (played)
            {
                Vector3 off = eye - Player.Current.Position;
                float turn = off.x * off.x + off.z * off.z > 0.01f && m_Off != Vector3.zero ? Vector3.SignedAngle(new Vector3(m_Off.x, 0f, m_Off.z), new Vector3(off.x, 0f, off.z), Vector3.up) : 0f;
                m_Turning = Mathf.Lerp(m_Turning, Mathf.Clamp(turn / Mathf.Max(dt, 0.001f), -200f, 200f), 1f - Mathf.Exp(-12f * dt));
                m_Off = off;
            }
            else { m_Turning = 0f; m_Off = Vector3.zero; }
            if ((eye - m_Eye).sqrMagnitude > 4f) dt = 10f; // a cut to another view: nothing may still be fading there
            m_Eye = eye;
            // the cells the way from the lens to the explorer leads through, with some room
            Vector3 end = eye + way * 0.85f;
            for (int x = At(Mathf.Min(eye.x, end.x) - 2f); x <= At(Mathf.Max(eye.x, end.x) + 2f); x++)
                for (int z = At(Mathf.Min(eye.z, end.z) - 2f); z <= At(Mathf.Max(eye.z, end.z) + 2f); z++)
                {
                    if (m_Cells.TryGetValue(new Vector2Int(x, z), out var list)) foreach (var t in list) Ask(t, eye, way, played, dt);
                }
            for (int i = m_Loose.Count - 1; i >= 0; i--)
                if (m_Loose[i].Shown == null) { Drop(m_Loose[i]); m_Loose.RemoveAt(i); } // a ball of snow that burst
                else if ((m_Loose[i].Shown.transform.position - eye).sqrMagnitude < 14f * 14f) Ask(m_Loose[i], eye, way, played, dt);
            for (int i = m_Fading.Count - 1; i >= 0; i--)
            {
                Compact it = m_Fading[i];
                if (it.Of == null) { it.Forget(); m_Fading.RemoveAt(i); continue; }
                bool covers = Covers(it, eye, played, dt);
                it.Clear = covers || played && it.Gone && Soon(it, eye) ? 0f : it.Clear + dt;
                it.Gone = covers || it.Gone && it.Clear < 0.35f; // whoever turns the view past a post shall not see it flicker
                it.Show(Mathf.MoveTowards(it.Left, it.Gone ? 0f : 1f, dt / (it.Gone ? 0.16f : 0.3f)));
                if (!it.Gone && it.Left >= 1f) m_Fading.RemoveAt(i);
            }
        }

        void Ask(Thing t, Vector3 eye, Vector3 way, bool played, float dt)
        {
            if (t.Whole != null)
            {
                if (t.Whole.Asked == Time.frameCount) return;
                t.Whole.Asked = Time.frameCount;
                if (t.Shown != null && !m_Fading.Contains(t.Whole) && Covers(t.Whole, eye, played, dt)) { t.Whole.Gather(); m_Fading.Add(t.Whole); }
            }
            else if (!t.Thin && t.Shown != null && InTheWay(t, eye, way, played, 0f)) { Wear(t, true); m_Worn.Add(t); }
        }

        /// <summary>The explorer is what the picture is about, also behind the pause page. Not in films, which look elsewhere, and not in photographs.</summary>
        internal static bool Shown => Game.Playing || Game.Mode == GameMode.Paused || Game.Mode == GameMode.Journal; // as in WorldGlobals

        bool InTheWay(Thing t, Vector3 eye, Vector3 way, bool played, float more)
        {
            Bounds b = t.Shown.bounds;
            bool yields = t.Way != Way.Never && t.Prop != null && Yields(t.Prop, t.Way);
            if (t.Big && !yields) return false;
            // what somebody leans on or plays stays, however close the camera comes, unless it hides them
            if (!t.Soft && !yields && Player.Exists && b.SqrDistance(Player.Current.Position + new Vector3(0f, 0.7f, 0f)) < 0.8f * 0.8f) return Hides(t) || played && way.sqrMagnitude < 2.3f * 2.3f && Between(b, eye);
            // what lies lower than both the lens and the feet cannot stand between them: a stepping stone, a blanket, the stairs one came up
            bool under = played && b.max.y < Mathf.Min(Player.Current.Position.y, eye.y) + 0.1f;
            float r = Near + 0.15f + more;
            if (b.SqrDistance(eye) < r * r) return !(under && b.size.y < 0.7f);
            if (!played || under) return false;
            b.Expand(new Vector3(0f, 2.4f, 0f)); // height counts only half
            r = 1.25f + more;
            for (float f = 0.15f; f < 0.9f; f += 0.175f) if (b.SqrDistance(eye + way * f) < r * r) return true;
            return false;
        }

        // Somebody may have painted a thing anew in the meantime, so only what was put on is taken off.
        static void Wear(Thing t, bool thin)
        {
            t.Thin = thin;
            if (t.Shown == null) return;
            if (thin) t.From = From(t);
            t.Shown.GetSharedMaterials(s_Paint);
            for (int i = 0; i < s_Paint.Count; i++)
            {
                Material m = s_Paint[i];
                if (m == null) continue;
                if (!thin) { if (s_Plain.TryGetValue(m, out Material plain) && plain != null) s_Paint[i] = plain; continue; }
                if (!Can(m)) continue;
                if (!s_Thin.TryGetValue((m, t.From), out Material can) || can == null)
                {
                    s_Thin[(m, t.From)] = can = new Material(m) { name = m.name + " thin", hideFlags = HideFlags.DontSave };
                    s_Plain[can] = m;
                }
                else can.CopyPropertiesFromMaterial(m); // lamps change their light
                can.EnableKeyword("_UNVEIL");
                can.SetFloat(Near_, Near);
                can.SetFloat(From_, t.From * 0.01f);
                s_Paint[i] = can;
            }
            t.Shown.SetSharedMaterials(s_Paint);
        }
    }
}
