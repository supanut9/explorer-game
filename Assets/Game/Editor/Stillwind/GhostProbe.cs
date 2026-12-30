using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Stillwind.EditorTools
{
    /// <summary>Compares what one sees with what stops the body. Many models have simple solid shapes of their own, and where those are slimmer than the wood
    /// around them, the explorer stands half inside a trunk while the camera thinks that it has a free view.</summary>
    public static class GhostProbe
    {
        const int Layer = 31;
        const float Grid = 0.17f, Body = 0.10f;
        static readonly string[] s_Yielding = { "cloth", "leaf", "ivy", "flower", "petal", "grass", "rope", "net", "water", "lamp_glow", "glass", "straw", "nest", "paper", "moss", "hay", "wheat", "feather", "wool", "yarn", "string", "drawings", "fur", "foam", "reed", "sand", "snow", "rug", "coral", "seaweed", "thatch_loose" };

        static bool Yields(Material m)
        {
            if (m == null) return true;
            string n = m.name.ToLowerInvariant();
            return s_Yielding.Any(n.StartsWith);
        }

        /// <summary>Every kind of thing once (or as often as said). Lists where a body fits although its middle is inside something that looks hard.</summary>
        public static string Run(string only = "*", int each = 1, int most = 40)
        {
            if (!Application.isPlaying) return "the game must be playing";
            var fits = typeof(Island).Assembly.GetType("Stillwind.PlayerBody").GetMethod("Fits", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            bool Fits(Vector3 feet) => (bool)fits.Invoke(null, new object[] { feet });
            // The floor of a room is only there while its door is open. Nobody gets under it.
            var rooms = Object.FindObjectsByType<Home>(FindObjectsInactive.Include);
            var kinds = new Dictionary<string, List<Transform>>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).OrderBy(r => r.transform.position.x).ThenBy(r => r.transform.position.z)) // the same ones every time
            {
                if (r.GetComponentInParent<Scatter>() != null || r.GetComponentInParent<IPlayer>() != null || r.GetComponentInParent<Villager>() != null) continue;
                Transform t = r.transform;
                while (t.parent != null && t.parent.parent != null) t = t.parent;
                if (t.parent == null || t.GetComponentInChildren<Home>(true) != null) continue;
                string kind = t.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ');
                if (only != "*" && !only.Split(',').Any(o => kind.IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                if (!kinds.TryGetValue(kind, out var list)) kinds[kind] = list = new List<Transform>();
                if (!list.Contains(t) && list.Count < each) list.Add(t);
            }
            var rows = new List<(int n, int tried, string text)>();
            int places = 0;
            foreach (var (kind, list) in kinds)
                foreach (var prop in list)
                {
                    var made = new List<GameObject>();
                    var temporary = new List<Mesh>();
                    Bounds all = default;
                    bool any = false;
                    foreach (var f in prop.GetComponentsInChildren<MeshFilter>())
                    {
                        if (f.sharedMesh == null || !f.TryGetComponent(out MeshRenderer r) || !r.enabled || f.name.StartsWith("col_") || !f.sharedMesh.isReadable) continue;
                        if (r.TryGetComponent(out Rigidbody _)) continue;
                        var mats = r.sharedMaterials;
                        var tris = new List<int>();
                        for (int i = 0; i < f.sharedMesh.subMeshCount; i++) if (i < mats.Length && !Yields(mats[i])) tris.AddRange(f.sharedMesh.GetTriangles(i));
                        if (tris.Count < 3) continue;
                        var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = f.sharedMesh.vertices, triangles = tris.ToArray(), hideFlags = HideFlags.DontSave };
                        temporary.Add(m);
                        var g = new GameObject("ghost") { layer = Layer, hideFlags = HideFlags.DontSave };
                        g.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                        g.transform.localScale = f.transform.lossyScale;
                        g.AddComponent<MeshCollider>().sharedMesh = m;
                        made.Add(g);
                        if (any) all.Encapsulate(r.bounds); else all = r.bounds;
                        any = true;
                    }
                    if (any)
                    {
                        Physics.SyncTransforms();
                        int tried = 0, bad = 0;
                        var worst = new List<string>();
                        for (float x = all.min.x - 0.2f; x <= all.max.x + 0.2f; x += Grid)
                            for (float z = all.min.z - 0.2f; z <= all.max.z + 0.2f; z += Grid)
                                foreach (float y in Floors(x, z, all.max.y + 0.3f, all.min.y - 0.3f))
                                {
                                    var feet = new Vector3(x, y + 0.02f, z);
                                    if (rooms.Any(h => h.Holds(feet + Vector3.up, 0f)) || !Fits(feet) || Shut(feet + new Vector3(0f, 0.9f, 0f))) continue;
                                    tried++;
                                    if (!Inside(feet) || !Reached(feet, Fits)) continue;
                                    bad++;
                                    if (worst.Count < 400) worst.Add($"({x:F2}, {y:F2}, {z:F2})");
                                }
                        places += tried;
                        if (bad > 0) rows.Add((bad, tried, $"{kind} at ({prop.position.x:F1}, {prop.position.y:F1}, {prop.position.z:F1}): {bad} of {tried} places, e.g. {worst[worst.Count / 2]} {worst[worst.Count / 5]} {worst[worst.Count * 4 / 5]}"));
                    }
                    foreach (var g in made) Object.DestroyImmediate(g);
                    foreach (var m in temporary) Object.DestroyImmediate(m);
                }
            var s = new StringBuilder($"{kinds.Count} kinds, {places} places, {rows.Count} kinds with a body inside something\n");
            foreach (var row in rows.OrderByDescending(r => r.n).Take(most)) s.AppendLine("  " + row.text);
            return s.ToString();
        }

        /// <summary>The other question: where somebody can stand on a thing, do the soles stand on what one sees? Lists the kinds on which they hang in the
        /// air or sink in, by more than wrong metres. Looks no higher than high metres above the ground.</summary>
        public static string Float(string only = "*", int each = 1, int most = 40, float wrong = 0.1f, float high = 3.5f)
        {
            if (!Application.isPlaying) return "the game must be playing";
            var fits = typeof(Island).Assembly.GetType("Stillwind.PlayerBody").GetMethod("Fits", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            bool Fits(Vector3 feet) => (bool)fits.Invoke(null, new object[] { feet });
            var rooms = Object.FindObjectsByType<Home>(FindObjectsInactive.Include);
            var kinds = new Dictionary<string, List<Transform>>();
            void Add(Transform t)
            {
                string kind = t.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ');
                if (only != "*" && !only.Split(',').Any(o => kind.IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0)) return;
                if (!kinds.TryGetValue(kind, out var list)) kinds[kind] = list = new List<Transform>();
                if (!list.Contains(t) && list.Count < each) list.Add(t);
            }
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude).OrderBy(c => c.transform.position.x).ThenBy(c => c.transform.position.z))
            {
                if (c.isTrigger || c is TerrainCollider || c.GetComponentInParent<IPlayer>() != null || c.GetComponentInParent<Villager>() != null || c.GetComponentInParent<Scatter>() != null) continue;
                Transform t = c.transform;
                while (t.parent != null && t.parent.parent != null) t = t.parent;
                if (t.parent != null && t.GetComponentInChildren<Home>(true) == null) Add(t);
            }
            var wild = Object.FindAnyObjectByType<Scatter>(); // logs and stones are not in that list
            if (wild != null && wild.transform.childCount > 0)
                foreach (Transform t in wild.transform.GetChild(0)) if (t.GetComponentInChildren<Collider>() is Collider c && !c.name.StartsWith("tree_")) Add(t);
            var rows = new List<(float worst, string text)>();
            int places = 0;
            foreach (var (kind, list) in kinds)
                foreach (var prop in list)
                {
                    var made = new List<GameObject>();
                    Bounds all = default;
                    bool any = false;
                    foreach (var c in prop.GetComponentsInChildren<Collider>()) if (!c.isTrigger) { if (any) all.Encapsulate(c.bounds); else all = c.bounds; any = true; }
                    if (!any) continue;
                    foreach (var f in prop.GetComponentsInChildren<MeshFilter>())
                    {
                        if (f.sharedMesh == null || !f.TryGetComponent(out MeshRenderer r) || !r.enabled || f.name.StartsWith("col_") || !f.sharedMesh.isReadable) continue;
                        if (r.sharedMaterials.All(m => m == null || m.name.IndexOf("lid", StringComparison.OrdinalIgnoreCase) >= 0)) continue; // keeps the sea out of a boat, nobody sees it
                        var g = new GameObject("ghost") { layer = Layer, hideFlags = HideFlags.DontSave };
                        g.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                        g.transform.localScale = f.transform.lossyScale;
                        g.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
                        made.Add(g);
                    }
                    Physics.SyncTransforms();
                    int tried = 0, above = 0, low = 0;
                    float up = 0f, down = 0f;
                    Vector3 upAt = default, downAt = default;
                    for (float x = all.min.x; x <= all.max.x; x += Grid)
                        for (float z = all.min.z; z <= all.max.z; z += Grid)
                        {
                            float land = Mathf.Max(Island.Height(x, z), -1f);
                            foreach (float y in Floors(x, z, all.max.y + 0.3f, all.min.y - 0.3f))
                            {
                                var feet = new Vector3(x, y + 0.02f, z);
                                if (y < land + 0.05f || y > land + high || rooms.Any(h => h.Holds(feet + Vector3.up, 0f)) || !Fits(feet) || Shut(feet + new Vector3(0f, 0.9f, 0f))) continue;
                                // two soles and the middle; what stands on the ground nearby counts as well
                                var off = new List<float>();
                                foreach (var side in s_Sole)
                                {
                                    Vector3 at = feet + side;
                                    // the first solid thing below must belong to this one, not to its neighbour
                                    if (!Physics.Raycast(at + new Vector3(0f, 0.6f, 0f), Vector3.down, out RaycastHit solid, 1.4f, 1, QueryTriggerInteraction.Ignore) || !solid.transform.IsChildOf(prop)) continue;
                                    float seen = Seen(at + new Vector3(0f, 0.6f, 0f));
                                    off.Add(Mathf.Clamp(solid.point.y - Mathf.Max(seen, Island.Height(at.x, at.z)), -2f, 2f));
                                }
                                if (off.Count < 4) continue;
                                tried++;
                                off.Sort();
                                float middle = off[off.Count / 2];
                                if (Mathf.Abs(middle) <= wrong || !Reached(feet, Fits)) continue;
                                if (middle > 0f) { above++; if (middle > up) { up = middle; upAt = feet; } }
                                else { low++; if (middle < down) { down = middle; downAt = feet; } }
                            }
                        }
                    places += tried;
                    if (above + low > 0) rows.Add((Mathf.Max(up, -down) * Mathf.Min(above + low, 30), $"{kind} at ({prop.position.x:F1}, {prop.position.y:F1}, {prop.position.z:F1}), {tried} places: {above} in the air{(above > 0 ? $", up to {up:F2} at ({upAt.x:F2}, {upAt.y:F2}, {upAt.z:F2})" : "")}; {low} sunk in{(low > 0 ? $", up to {-down:F2} at ({downAt.x:F2}, {downAt.y:F2}, {downAt.z:F2})" : "")}"));
                    foreach (var g in made) Object.DestroyImmediate(g);
                }
            var s = new StringBuilder($"{kinds.Count} kinds, {places} places to stand, {rows.Count} kinds on which the feet are wrong by more than {wrong:F2} m\n");
            foreach (var row in rows.OrderByDescending(r => r.worst).Take(most)) s.AppendLine("  " + row.text);
            return s.ToString();
        }
        /// <summary>A small map around a spot: how many centimetres the solid shape lies above (+) or below (-) what one sees.</summary>
        public static string Under(string name, float x, float y, float z, float step = 0.12f)
        {
            Transform prop = null;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                Transform t = r.transform;
                while (t.parent != null && t.parent.parent != null) t = t.parent;
                if (t.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && (prop == null || (t.position - new Vector3(x, y, z)).sqrMagnitude < (prop.position - new Vector3(x, y, z)).sqrMagnitude)) prop = t;
            }
            if (prop == null) return "nothing of that name";
            var made = new List<GameObject>();
            foreach (var f in prop.GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null || !f.TryGetComponent(out MeshRenderer r) || !r.enabled || f.name.StartsWith("col_") || !f.sharedMesh.isReadable) continue;
                if (r.sharedMaterials.All(m => m == null || m.name.IndexOf("lid", StringComparison.OrdinalIgnoreCase) >= 0)) continue; // keeps the sea out of a boat, nobody sees it
                var g = new GameObject(f.name) { layer = Layer, hideFlags = HideFlags.DontSave };
                g.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                g.transform.localScale = f.transform.lossyScale;
                g.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
                made.Add(g);
            }
            Physics.SyncTransforms();
            var s = new StringBuilder($"{prop.name}: solid minus visible in cm, north is up, step {step:F2} m\n");
            for (int j = 5; j >= -5; j--)
            {
                for (int i = -5; i <= 5; i++)
                {
                    var from = new Vector3(x + i * step, y + 0.6f, z + j * step);
                    float land = Island.Height(from.x, from.z);
                    float solid = Mathf.Max(land, Physics.Raycast(from, Vector3.down, out RaycastHit a, 4f, 1, QueryTriggerInteraction.Ignore) ? a.point.y : -100f);
                    float seen = Mathf.Max(land, Physics.Raycast(from, Vector3.down, out RaycastHit b, 4f, 1 << Layer, QueryTriggerInteraction.Ignore) ? b.point.y : -100f);
                    s.Append($"{Mathf.RoundToInt((solid - seen) * 100f),5}");
                }
                s.AppendLine();
            }
            foreach (var g in made) Object.DestroyImmediate(g);
            return s.ToString();
        }

        // a sole does not fall through the gap between two planks
        static float Seen(Vector3 from)
        {
            float ray = Physics.Raycast(from, Vector3.down, out RaycastHit a, 3f, 1 << Layer, QueryTriggerInteraction.Ignore) ? a.point.y : -100f;
            float ball = Physics.SphereCast(from, 0.05f, Vector3.down, out RaycastHit b, 3f, 1 << Layer, QueryTriggerInteraction.Ignore) ? from.y - b.distance - 0.05f : -100f;
            return Mathf.Max(ray, ball);
        }
        static readonly Vector3[] s_Sole = { Vector3.zero, new Vector3(0.1f, 0f, 0f), new Vector3(-0.1f, 0f, 0f), new Vector3(0f, 0f, 0.1f), new Vector3(0f, 0f, -0.1f) };

        /// <summary>Somebody can come here from a place beside it. Asked from outside, because the back of a wall stops nobody.</summary>
        static bool Reached(Vector3 feet, Func<Vector3, bool> fits)
        {
            for (int i = 0; i < 16; i++)
            {
                Vector3 way = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                foreach (float far in new[] { 0.5f, 0.9f, 1.4f, 2f, 2.8f })
                {
                    Vector3 at = feet + way * far;
                    foreach (float y in Floors(at.x, at.z, feet.y + 0.45f * far + 0.2f, feet.y - 0.45f * far - 0.2f))
                    {
                        var from = new Vector3(at.x, y + 0.02f, at.z);
                        if (!fits(from) || Shut(from + new Vector3(0f, 0.9f, 0f)) || Inside(from)) continue;
                        Vector3 low = from + new Vector3(0f, 0.4f + 0.24f, 0f), high = from + new Vector3(0f, 1.5f - 0.24f, 0f), to = feet - from;
                        if (!Physics.CapsuleCast(low, high, 0.235f, to.normalized, to.magnitude, 1, QueryTriggerInteraction.Ignore)) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Puts the explorer exactly there, also under a bridge or up in a tree.</summary>
        public static string Stand(float x, float y, float z, float yaw = 0f)
        {
            Player.Current.Teleport(new Vector3(x, y, z), yaw);
            Cam.Rig.Snap();
            return $"at {Player.Current.Position}";
        }

        /// <summary>In the middle of something solid, where nobody can get to: every way out leads through the back of a wall.</summary>
        static bool Shut(Vector3 p)
        {
            bool was = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            int back = 0;
            foreach (Vector3 way in s_Ways)
                if (Physics.Raycast(p, way, out RaycastHit h, 30f, 1, QueryTriggerInteraction.Ignore) && Vector3.Dot(h.normal, way) > 0f) back++;
            Physics.queriesHitBackfaces = was;
            return back >= 5;
        }
        static readonly Vector3[] s_Ways = { new Vector3(0.1f, 1f, 0.07f).normalized, new Vector3(1f, 0.05f, 0.1f).normalized, new Vector3(-1f, 0.05f, 0.13f).normalized, new Vector3(0.11f, 0.05f, 1f).normalized, new Vector3(0.09f, 0.05f, -1f).normalized, new Vector3(0.7f, 0.05f, 0.7f).normalized, new Vector3(-0.7f, 0.05f, -0.7f).normalized };

        static IEnumerable<float> Floors(float x, float z, float top, float bottom)
        {
            float land = Island.Height(x, z);
            if (land > bottom && land < top) yield return land;
            foreach (var h in Physics.RaycastAll(new Vector3(x, top, z), Vector3.down, top - bottom, 1, QueryTriggerInteraction.Ignore))
                if (h.normal.y > 0.65f && h.point.y > land) yield return h.point.y;
        }

        /// <summary>Head, chest or hips: the middle of the body is in something, or somebody is completely surrounded by it.</summary>
        static bool Inside(Vector3 feet)
        {
            Vector3 low = feet + new Vector3(0f, 0.55f, 0f), high = feet + new Vector3(0f, 1.25f, 0f);
            if (Physics.CheckCapsule(low, high, Body, 1 << Layer, QueryTriggerInteraction.Ignore)) return true;
            bool was = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            int back = 0;
            foreach (Vector3 way in new[] { Vector3.up, Vector3.left, Vector3.forward })
                if (Physics.Raycast(feet + new Vector3(0f, 0.9f, 0f), way, out RaycastHit h, 6f, 1 << Layer, QueryTriggerInteraction.Ignore) && Vector3.Dot(h.normal, way) > 0f) back++;
            Physics.queriesHitBackfaces = was;
            return back == 3;
        }
    }
}
