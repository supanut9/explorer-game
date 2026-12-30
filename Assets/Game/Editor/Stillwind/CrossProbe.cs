using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Uses things while the game runs and looks whether a part that moves goes through a part that stands still: a ladle through a wall, a bell through
    /// its post, a swing through the ground. One corner is followed from picture to picture, so a wheel may turn on its axle.</summary>
    public static class CrossProbe
    {
        static readonly StringBuilder s_Text = new StringBuilder();
        static string s_Doing = "nothing yet";
        static bool s_Done;

        /// <summary>kinds: class names or names of things, or * for all. each: how many of the same kind and name. State tells how far it is, and then the result.</summary>
        public static string Run(string kinds = "*", int each = 1, float seconds = 4f, float from = 0.025f)
        {
            if (!Application.isPlaying || !Player.Exists) return "only while playing";
            s_Text.Clear();
            s_Done = false;
            var runner = new GameObject("CrossProbe") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Runner>();
            runner.StartCoroutine(Using(runner, kinds.Split(','), each, seconds, from));
            return "it uses things";
        }

        /// <summary>Where everything with this name is, how big it is, and whether it is drawn.</summary>
        public static string Find(string name, int most = 12)
        {
            var text = new StringBuilder();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include).Where(r => r.name.Contains(name) || r.transform.parent != null && r.transform.parent.name.Contains(name) || r.transform.root.name == name).Take(most))
            {
                Bounds b = r.bounds;
                text.AppendLine($"{(r.transform.parent != null ? r.transform.parent.name + "/" : "")}{r.name}: middle ({b.center.x:F2}, {b.center.y:F2}, {b.center.z:F2}), size {b.size.x:F2} x {b.size.y:F2} x {b.size.z:F2}, {Over(r)}, " +
                    $"{(r.gameObject.activeInHierarchy ? "there" : "switched off")}, {(r.enabled ? "drawn" : "not drawn")}{(r.forceRenderingOff ? " (forced off)" : "")}, {string.Join(" ", r.sharedMaterials.Select(m => m == null ? "none" : m.name))}");
            }
            return text.Length > 0 ? text.ToString() : "nothing is called " + name;
        }

        // From its real corners: the box around a turned model is much larger than the model.
        static string Over(Renderer r)
        {
            if (!r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null || !f.sharedMesh.isReadable) return "no mesh";
            var v = f.sharedMesh.vertices;
            float low = float.MaxValue, high = float.MinValue;
            int below = 0, all = 0;
            foreach (int i in f.sharedMesh.triangles.Distinct())
            {
                Vector3 p = r.transform.TransformPoint(v[i]);
                float h = p.y - Island.Height(p.x, p.z);
                low = Mathf.Min(low, h);
                high = Mathf.Max(high, h);
                all++;
                if (h < 0f) below++;
            }
            return $"{low:F2} to {high:F2} m over the ground, {100f * below / Mathf.Max(all, 1):F0} % of it below";
        }

        /// <summary>Uses the things with these names, one after the other, and takes pictures from the side meanwhile. State tells when it is done.</summary>
        public static string Watch(string names, string folder, int pictures = 8, float every = 0.3f, float away = 2.4f, float up = 0.5f, float turn = 78f)
        {
            if (!Application.isPlaying || !Player.Exists) return "only while playing";
            System.IO.Directory.CreateDirectory(folder);
            s_Text.Clear();
            s_Done = false;
            var runner = new GameObject("CrossProbe") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Runner>();
            runner.StartCoroutine(Watching(runner, names.Split(','), folder, pictures, every, away, up, turn));
            return "it takes pictures";
        }

        static IEnumerator Watching(Runner runner, string[] names, string folder, int pictures, float every, float away, float up, float turn)
        {
            foreach (string name in names)
            {
                var it = Interactable.All.FirstOrDefault(i => i != null && i.name == name && i.Available) ?? Interactable.All.FirstOrDefault(i => i != null && i.GetType().Name == name && i.Available);
                if (it == null) { s_Text.AppendLine($"nothing is called {name}"); continue; }
                bool done = false;
                for (int k = 0; k < 16 && !done; k++)
                {
                    if (!Beside(it, k, out Vector3 way)) continue;
                    yield return runner.StartCoroutine(Wait(0.6f));
                    if (Interactor.Target != it) continue;
                    done = true;
                    Vector3 f = it.Focus, side = Quaternion.Euler(0f, turn, 0f) * way, eye = f + side * away + Vector3.up * up;
                    if (Physics.Raycast(f + Vector3.up * 0.3f, (eye - f).normalized, away, Physics.DefaultRaycastLayers & ~4, QueryTriggerInteraction.Ignore)) eye = f + Quaternion.Euler(0f, -2f * turn, 0f) * side * away + Vector3.up * up;
                    float hold = it.Mode == InteractMode.Hold ? it.HoldSeconds + 0.3f : 0.08f, next = 0f;
                    int n = 0;
                    for (float t = 0f; n < pictures; t += Time.deltaTime)
                    {
                        GameInput.FakeInteract = t < hold;
                        yield return null;
                        if (t < next) continue;
                        next += every;
                        Shots.One($"{folder}/{name}_{n++:00}.jpg".Replace(' ', '_'), eye, f + Vector3.down * 0.1f, 48f, 640, 480);
                    }
                    GameInput.FakeInteract = false;
                    if (HandItem.Current != null) HandItem.Current.Drop();
                    for (int i = 0; i < 5 && Player.Current.State == MoveState.Attached; i++)
                    {
                        GameInput.FakeJump = true;
                        yield return runner.StartCoroutine(Wait(0.1f));
                        GameInput.FakeJump = false;
                        yield return runner.StartCoroutine(Wait(1f));
                    }
                }
                s_Text.AppendLine($"{name}: {(done ? "seen" : "no place to use it from")}");
            }
            s_Doing = "pictures taken";
            s_Done = true;
            Object.Destroy(runner.gameObject);
        }

        /// <summary>The k-th place around a thing from which one may use it.</summary>
        static bool Beside(Interactable it, int k, out Vector3 way)
        {
            Vector3 f = it.Focus;
            way = Quaternion.Euler(0f, k * 157.5f + 10f, 0f) * Vector3.forward;
            Vector3 at = f + way * (k < 8 ? 0.8f : 1.2f);
            if (!Physics.Raycast(new Vector3(at.x, f.y + 0.9f, at.z), Vector3.down, out RaycastHit hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.75f) return false;
            if (Island.WaterLevel(at.x, at.z, out _) > hit.point.y + 0.6f || Physics.CheckCapsule(hit.point + Vector3.up * 0.5f, hit.point + Vector3.up * 1.25f, 0.24f, 1, QueryTriggerInteraction.Ignore)) return false;
            Player.Current.Teleport(hit.point + Vector3.up * 0.03f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg);
            Cam.Rig.Snap();
            return true;
        }

        public static string State() => (s_Done ? "DONE " : "busy ") + s_Doing + "\n" + s_Text;

        sealed class Runner : MonoBehaviour { }

        /// <summary>One mesh near the thing. It stands still until its place changes.</summary>
        sealed class Piece
        {
            public readonly Transform T;
            public readonly MeshCollider Solid;
            readonly Matrix4x4 rest;
            readonly Vector3[] own, first, last, at, face;
            readonly bool[] inside;
            readonly string[] what;
            public bool Moved, MovesNow;
            Vector3 middle;
            public float Deep, Far;
            public Vector3 Where;
            public string Into = "";

            public Piece(MeshFilter f, Transform holder)
            {
                T = f.transform;
                rest = T.localToWorldMatrix;
                var g = new GameObject(f.name) { layer = 31 };
                g.transform.SetParent(holder, false);
                g.transform.SetPositionAndRotation(T.position, T.rotation);
                g.transform.localScale = T.lossyScale;
                Solid = g.AddComponent<MeshCollider>();
                Solid.sharedMesh = f.sharedMesh;
                // only corners of visible faces: a part that was cut out of a model may still carry the points of the rest
                var v = f.sharedMesh.vertices;
                var used = f.sharedMesh.triangles.Distinct().ToArray();
                int step = Mathf.Max(1, used.Length / 120);
                own = used.Where((_, i) => i % step == 0).Select(i => v[i]).ToArray();
                first = own.Select(p => rest.MultiplyPoint3x4(p)).ToArray();
                last = first.ToArray();
                at = new Vector3[own.Length];
                face = new Vector3[own.Length];
                inside = new bool[own.Length];
                what = new string[own.Length];
            }

            public void Look(Dictionary<Collider, Piece> all)
            {
                MovesNow = false;
                if (T == null) return;
                var now = T.localToWorldMatrix;
                if (!Moved && now == rest) return;
                Vector3 m0 = now.MultiplyPoint3x4(own[0]);
                MovesNow = Moved && (m0 - last[0]).magnitude > 0.003f;
                middle = now.MultiplyPoint3x4(Solid.sharedMesh.bounds.center);
                Moved = true;
                if (!T.gameObject.activeInHierarchy) return;
                for (int i = 0; i < own.Length; i++)
                {
                    Vector3 p = now.MultiplyPoint3x4(own[i]), was = last[i], step = p - was;
                    last[i] = p;
                    float m = step.magnitude, far = (p - first[i]).magnitude;
                    if (far > Far) Far = far;
                    if (far > 1.6f || m > 0.6f) { inside[i] = false; continue; } // carried away, or put somewhere else
                    if (m > 1e-5f)
                    {
                        string any = "";
                        bool enters = Meets(was, step / m, m, all, out Vector3 a, out Vector3 n, ref any), leaves = Meets(p, step / -m, m, all, out Vector3 b, out _, ref any);
                        if (enters && leaves && (b - was).sqrMagnitude > (a - was).sqrMagnitude)
                        {
                            // in and out again within one picture: something thin
                            float thick = (b - a).magnitude;
                            if (thick > Deep) { Deep = thick; Where = b; Into = "right through " + any; }
                            enters = false;
                        }
                        if (enters) { inside[i] = true; at[i] = a; face[i] = n; what[i] = any; }
                        else if (leaves) inside[i] = false;
                    }
                    if (!inside[i]) continue;
                    float deep = Vector3.Dot(face[i], at[i] - p);
                    if (deep > Deep) { Deep = deep; Where = p; Into = "into " + what[i]; }
                }
            }

            /// <summary>In the picture of the player's own camera.</summary>
            public bool InView(Camera eye)
            {
                Vector3 v = eye.WorldToViewportPoint(middle);
                return v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
            }

            bool Meets(Vector3 from, Vector3 way, float far, Dictionary<Collider, Piece> all, out Vector3 point, out Vector3 normal, ref string what)
            {
                float best = float.MaxValue;
                point = normal = Vector3.zero;
                int n = Physics.RaycastNonAlloc(from, way, s_Hits, far, Mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var hit = s_Hits[i];
                    bool known = all.TryGetValue(hit.collider, out var other);
                    if (known ? other == this || other.Moved : !(hit.collider is TerrainCollider)) continue;
                    if (hit.distance >= best) continue;
                    best = hit.distance;
                    point = hit.point;
                    normal = hit.normal;
                    what = known ? (other.T.parent != null && other.T.parent.name != other.T.name ? other.T.parent.name + "/" : "") + other.T.name : "the ground";
                }
                return best < float.MaxValue;
            }
            static readonly RaycastHit[] s_Hits = new RaycastHit[32];
            const int Mask = ~0;
        }

        static IEnumerator Wait(float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null; }

        static IEnumerator Using(Runner runner, string[] kinds, int each, float seconds, float from)
        {
            var things = Interactable.All.Where(i => i != null && i.Room == null && !(i is Villager) && (kinds[0] == "*" || kinds.Contains(i.GetType().Name) || kinds.Contains(i.name))).GroupBy(i => i.GetType().Name + i.name)
                .SelectMany(g => g.OrderBy(i => (i.transform.position.x * 7.31f + i.transform.position.z * 3.17f) % 1f).Take(each)).OrderBy(i => i.GetType().Name + i.name).ToArray();
            for (int l = 0; l < 32; l++) Physics.IgnoreLayerCollision(31, l, true); // the copies are only for looking: they must not push the real things away
            int used = 0, tried = 0;
            var found = new List<(float deep, string line)>();
            foreach (var it in things)
            {
                s_Doing = $"{++tried} of {things.Length}, {used} used";
                bool done = false;
                for (int k = 0; k < 16 && !done && it != null && it.Available; k++)
                {
                    Vector3 f = it.Focus;
                    if (!Beside(it, k, out _)) continue;
                    yield return runner.StartCoroutine(Wait(0.6f));
                    if (Interactor.Target != it) continue;
                    done = true;
                    used++;

                    var holder = new GameObject("visible things").transform;
                    var pieces = new Dictionary<Collider, Piece>();
                    var box = new Bounds(f, Vector3.one * 5f);
                    foreach (var m in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                    {
                        if (m.sharedMesh == null || !m.sharedMesh.isReadable || m.sharedMesh.vertexCount > 60000 || m.gameObject.layer == 31 || m.GetComponentInParent<IPlayer>() != null || m.GetComponentInParent<Villager>() != null) continue;
                        if (!m.TryGetComponent(out MeshRenderer look) || !look.enabled || !look.bounds.Intersects(box)) continue;
                        var piece = new Piece(m, holder);
                        pieces[piece.Solid] = piece;
                    }
                    Physics.SyncTransforms();
                    float hold = it.Mode == InteractMode.Hold ? Mathf.Min(it.HoldSeconds + 0.3f, seconds * 0.7f) : 0.08f;
                    float moves = 0f, seen = 0f;
                    var unseen = new Dictionary<string, float>();
                    for (float t = 0f; t < seconds; t += Time.deltaTime)
                    {
                        GameInput.FakeInteract = t < hold;
                        yield return null;
                        if (Cam.Rig.InFilm) break;
                        bool any = false, view = false;
                        foreach (var p in pieces.Values)
                        {
                            p.Look(pieces);
                            if (!p.MovesNow || !p.T.IsChildOf(it.transform) && t < 0.2f) continue;
                            any = true;
                            if (p.InView(Camera.main)) view = true;
                            else { unseen.TryGetValue(p.T.name, out float u); unseen[p.T.name] = u + Time.deltaTime; }
                        }
                        if (any) moves += Time.deltaTime;
                        if (view) seen += Time.deltaTime;
                    }
                    if (moves > 0.3f && seen < 0.7f * moves)
                        s_Text.AppendLine($"UNSEEN {it.GetType().Name} \"{it.name}\" at ({it.transform.position.x:F1}, {it.transform.position.z:F1}): something moves for {moves:F1} s, in the picture for {seen:F1} s: {string.Join(", ", unseen.OrderByDescending(u => u.Value).Take(3).Select(u => $"{u.Key} {u.Value:F1} s"))}");
                    GameInput.FakeInteract = false;
                    foreach (var p in pieces.Values.Where(p => p.Moved && p.Deep > from).OrderByDescending(p => p.Deep).Take(3))
                        found.Add((p.Deep, $"{p.Deep * 100f:F1} cm: {it.GetType().Name} \"{it.name}\" at ({it.transform.position.x:F1}, {it.transform.position.z:F1}): {p.T.name} {p.Into} at ({p.Where.x:F2}, {p.Where.y:F2}, {p.Where.z:F2}), moved up to {p.Far:F2} m"));
                    Object.Destroy(holder.gameObject);
                    if (HandItem.Current != null) HandItem.Current.Drop();
                    for (int n = 0; n < 5 && Player.Current.State == MoveState.Attached; n++)
                    {
                        GameInput.FakeJump = true;
                        yield return runner.StartCoroutine(Wait(0.1f));
                        GameInput.FakeJump = false;
                        yield return runner.StartCoroutine(Wait(1f));
                    }
                }
                if (!done) s_Text.AppendLine($"not used: {it?.GetType().Name} {it?.name}");
            }
            foreach (var f in found.OrderByDescending(f => f.deep)) s_Text.AppendLine(f.line);
            s_Doing = $"{used} of {things.Length} things used, {found.Count} parts go through something";
            s_Done = true;
            for (int l = 0; l < 32; l++) Physics.IgnoreLayerCollision(31, l, false);
            Object.Destroy(runner.gameObject);
        }
    }
}
