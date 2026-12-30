using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Looks into the rooms of the village while the game runs: can everything in there be reached, and from where.</summary>
    public static class RoomLab
    {
        static IEnumerator s_Work;
        static string s_Told;
        static readonly StringBuilder s_Text = new StringBuilder();

        static List<Thing> In(Home home) => Interactable.All.OfType<Thing>().Where(t => t != null && t.Room == home && !string.IsNullOrEmpty(t.Prompt)).OrderBy(t => t.name).ToList();

        // Every place on the free floor where somebody fits, a grid of 0.22 m.
        static List<Vector3> Floor(Home home)
        {
            var all = new List<Vector3>();
            for (float x = -home.Half.x; x <= home.Half.x; x += 0.22f)
                for (float z = -home.Half.z; z <= home.Half.z; z += 0.22f)
                {
                    Vector3 p = home.transform.TransformPoint(home.Floor + new Vector3(x, 0f, z));
                    if (!home.Holds(p + Vector3.up * 0.1f, -0.15f)) continue;
                    if (!Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 1.6f, 1, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y - p.y) > 0.16f) continue;
                    if (Physics.CheckCapsule(hit.point + Vector3.up * 0.42f, hit.point + Vector3.up * 1.22f, 0.24f, 1, QueryTriggerInteraction.Ignore)) continue;
                    all.Add(hit.point);
                }
            return all;
        }

        /// <summary>Weather for looking out of the window: rain for so many seconds, 0 for a clear sky.</summary>
        public static string Rain(float seconds = 120f)
        {
            if (WeatherDirector.Current == null) return "no weather";
            if (seconds > 0f) WeatherDirector.Current.StartRain(seconds, 1f); else WeatherDirector.Current.Clear(300f, 1f);
            return seconds > 0f ? "it begins to rain" : "it clears up";
        }

        /// <summary>Stands before a thing as somebody would who wants it, and looks at it.</summary>
        public static string At(string home, string thing, float away = 0.8f)
        {
            var room = Home.Named(home.StartsWith("home_") ? home : "home_" + home);
            if (room == null) return "no such home";
            var it = In(room).FirstOrDefault(t => t.name == thing) ?? In(room).FirstOrDefault(t => t.name.ToLowerInvariant().Contains(thing.ToLowerInvariant()));
            if (it == null) return "it holds " + string.Join(", ", In(room).Select(t => t.name));
            var floor = Floor(room);
            if (floor.Count == 0) return "nowhere to stand";
            Vector3 f = it.Focus, ahead = Flat(it.transform.forward).normalized;
            Vector3 best = floor.OrderBy(p => Mathf.Abs(Flat(p - f).magnitude - away) + 0.35f * (1f - Vector3.Dot(Flat(p - f).normalized, ahead))).First();
            float yaw = Quaternion.LookRotation(Flat(f - best)).eulerAngles.y;
            Player.Current.Teleport(best + Vector3.up * 0.02f, yaw);
            Cam.Rig?.Snap();
            return $"{it.name} \"{it.Prompt}\" at {f}, standing {Flat(best - f).magnitude:F2} m away at {best}";
        }

        /// <summary>What is it that hangs into the picture? Everything that is drawn so near to the lens, with the part of the picture it may cover.</summary>
        public static string Nearby(float most = 1.2f)
        {
            Camera eye = Cam.Rig.Camera;
            Vector3 at = eye.transform.position;
            var all = new List<(float far, string what)>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                float far = Mathf.Sqrt(r.bounds.SqrDistance(at));
                if (!r.enabled || !r.isVisible || far > most) continue;
                string path = r.name;
                for (Transform t = r.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                Vector3 v = eye.WorldToViewportPoint(r.bounds.center);
                all.Add((far, $"{far:F2} m  {path}  [{string.Join(", ", r.sharedMaterials.Select(m => m != null ? m.name : "none").Distinct().Take(4))}]  size {r.bounds.size:F1}, middle at ({v.x:F2}, {v.y:F2}, {v.z:F1})"));
            }
            return $"lens {at:F2}, looks {eye.transform.forward:F2}, near {eye.nearClipPlane}\n" + string.Join("\n", all.OrderBy(x => x.far).Take(40).Select(x => x.what));
        }

        /// <summary>Hides everything with this in its path, or shows it again. Tells what it found.</summary>
        public static string Hide(string part, bool hidden = true)
        {
            var found = new List<string>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string path = r.name;
                for (Transform t = r.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                if (!path.Contains(part)) continue;
                r.forceRenderingOff = hidden;
                found.Add(path);
            }
            return found.Count + ": " + string.Join(", ", found.Take(12));
        }

        /// <summary>Draws a thing in one of its simpler shapes: 0 is the finest, -1 leaves the choice to Unity.</summary>
        public static string Level(string part, int level)
        {
            var found = new List<string>();
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                string path = (r.transform.parent != null ? r.transform.parent.name + "/" : "") + r.name;
                if (!path.Contains(part) || !r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) continue;
                found.Add($"{path} was at {r.forceMeshLod}, has {f.sharedMesh.lodCount} shapes, bias {r.meshLodSelectionBias}, batched {r.isPartOfStaticBatch}, mesh {f.sharedMesh.name}");
                r.forceMeshLod = (short)level;
            }
            return string.Join("; ", found.Take(6));
        }

        /// <summary>What is at this point of the picture (0, 0 is the lower left corner)? The nearest faces of everything with this in its path, each with its three corners as the model has them.</summary>
        public static string Through(float x, float y, string part)
        {
            Ray ray = Cam.Rig.Camera.ViewportPointToRay(new Vector3(x, y));
            var hits = new List<(float far, string what)>();
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                string path = (r.transform.parent != null ? r.transform.parent.name + "/" : "") + r.name;
                if (!path.Contains(part) || !r.enabled || !r.bounds.IntersectRay(ray) || !r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) continue;
                Mesh mesh = f.sharedMesh;
                using var all = MeshUtility.AcquireReadOnlyMeshData(mesh);
                Mesh.MeshData data = all[0];
                using var points = new Unity.Collections.NativeArray<Vector3>(data.vertexCount, Unity.Collections.Allocator.Temp);
                data.GetVertices(points);
                Vector3 from = r.transform.InverseTransformPoint(ray.origin), way = r.transform.InverseTransformVector(ray.direction);
                for (int m = 0; m < data.subMeshCount; m++)
                {
                    int count = mesh.lodCount > 1 ? (int)mesh.GetLod(m, 0).indexCount : data.GetSubMesh(m).indexCount;
                    using var index = new Unity.Collections.NativeArray<int>(count, Unity.Collections.Allocator.Temp);
                    if (mesh.lodCount > 1) data.GetIndices(index, m, 0); else data.GetIndices(index, m);
                    for (int i = 0; i + 2 < count; i += 3)
                    {
                        Vector3 p = points[index[i]], e = points[index[i + 1]] - p, g = points[index[i + 2]] - p, h = Vector3.Cross(way, g);
                        float det = Vector3.Dot(e, h);
                        if (Mathf.Abs(det) < 1e-9f) continue;
                        Vector3 o = from - p, q = Vector3.Cross(o, e);
                        float u = Vector3.Dot(o, h) / det, v = Vector3.Dot(way, q) / det, t = Vector3.Dot(g, q) / det;
                        if (u < 0f || v < 0f || u + v > 1f || t < 0.02f) continue;
                        hits.Add((t, $"{t:F2} m {(det > 0f ? "front" : "back")} {path} [{(m < r.sharedMaterials.Length && r.sharedMaterials[m] != null ? r.sharedMaterials[m].name : "none")}] {p:F2} {p + e:F2} {p + g:F2}"));
                    }
                }
            }
            return string.Join("\n", hits.OrderBy(k => k.far).Take(8).Select(k => k.what));
        }

        /// <summary>From every free place in a room towards every thing in it: is it offered? home: "wren", or "*" for all.</summary>
        public static string Reach(string home, float wait = 0.16f)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            s_Told = null;
            s_Text.Clear();
            s_Work = Try(home, wait);
            EditorApplication.update -= Step;
            EditorApplication.update += Step;
            return "looking";
        }

        public static string Reached() => s_Told ?? "still looking\n" + s_Text;

        static void Step()
        {
            if (Application.isPlaying && s_Work != null && s_Work.MoveNext()) return;
            s_Work = null;
            EditorApplication.update -= Step;
            s_Told = s_Text.Length > 0 ? s_Text.ToString() : "nothing";
        }

        static IEnumerator Try(string only, float wait)
        {
            foreach (string id in Home.s_AllIds)
            {
                if (only != "*" && !only.Split(',').Contains(id.Substring(5))) continue;
                var home = Home.Named(id);
                if (home == null) { s_Text.AppendLine(id + ": not there"); continue; }
                Player.Current.Teleport(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.05f, 0f);
                float until = Time.time + 1f;
                while (Time.time < until) yield return null;
                var floor = Floor(home);
                s_Text.AppendLine($"{id}: {floor.Count} places to stand");
                foreach (var it in In(home))
                {
                    if (it == null || !it.Available) { s_Text.AppendLine($"  {it?.name}: not available now"); continue; }
                    int good = 0, asked = 0;
                    var others = new Dictionary<string, int>();
                    foreach (var p in floor)
                    {
                        Vector3 to = Flat(it.Focus - p);
                        if (to.magnitude > it.Range - 0.1f || to.magnitude < 0.25f) continue;
                        // about ten places are enough, spread over all of them
                        if (((int)(p.x * 131f) ^ (int)(p.z * 197f)) % 3 != 0) continue;
                        Player.Current.Teleport(p + Vector3.up * 0.02f, Quaternion.LookRotation(to).eulerAngles.y);
                        Cam.Rig?.Snap();
                        until = Time.time + wait;
                        while (Time.time < until) yield return null;
                        if (it == null || !it.Available) break;
                        asked++;
                        var got = Interactor.Target;
                        if (got == it) { good++; continue; }
                        string n = got == null ? "nothing" : got.name;
                        others.TryGetValue(n, out int k);
                        others[n] = k + 1;
                    }
                    s_Text.AppendLine($"  {it.name} \"{it.Prompt}\": {good} of {asked}{(others.Count > 0 ? ", else " + string.Join(", ", others.Select(o => $"{o.Key} {o.Value}")) : "")}");
                }
            }
        }

        /// <summary>Where the lens gets to in a room: before each thing, once it has come to rest, and once round at places all over the floor.
        /// Outside the walls and inside of furniture are both wrong. Reached tells.</summary>
        public static string Lens(string home, string folder, int places = 8, int pictures = 12, string views = "0", int each = 5)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            System.IO.Directory.CreateDirectory(folder);
            s_Told = null;
            s_Text.Clear();
            s_Work = Looking(home, folder, places, pictures, views.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray(), each);
            EditorApplication.update -= Step;
            EditorApplication.update += Step;
            return "looking";
        }

        static string Wrong(Home home, out float near)
        {
            near = Player.Current.Head != null ? (Camera.main.transform.position - Player.Current.Head.position).magnitude : 9f;
            return LensCheck.Wrong();
        }

        static int s_All, s_Bad;

        /// <summary>views: degrees by which the view stands beside the line to the thing when it is used. Nobody always looks straight at what they reach for.</summary>
        static IEnumerator Looking(string only, string folder, int places, int pictures, float[] views, int each)
        {
            var walls = new StringBuilder();
            float all = 0f;
            int longer = 0, hidden = 0;
            s_All = s_Bad = 0;
            foreach (string id in Home.s_AllIds)
            {
                if (only != "*" && !only.Split(',').Contains(id.Substring(5))) continue;
                var home = Home.Named(id);
                Player.Current.Teleport(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.05f, 0f);
                Cam.Rig.Snap();
                float until = Time.time + 1f;
                while (Time.time < until) yield return null;
                walls.Append(id).Append(": the lens may pass");
                foreach (var c in home.GetComponentsInChildren<MeshCollider>()) if (Veil.Passes(c)) walls.Append(' ').Append(c.name).Append($" ({c.bounds.size.x:F1} x {c.bounds.size.z:F1})");
                walls.AppendLine();
                int shots = 0;
                var free = Floor(home);
                foreach (var it in In(home))
                {
                    if (it == null || !it.Available) continue;
                    Vector3 focus = it.Focus;
                    var from = free.Where(p => Flat(p - focus).magnitude > 0.3f && Flat(p - focus).magnitude < it.Range - 0.15f).OrderBy(p => Mathf.Atan2(p.x - focus.x, p.z - focus.z)).ToList();
                    for (int n = 0; n < views.Length * Mathf.Min(each, from.Count); n++)
                    {
                        int k = n / views.Length;
                        float view = views[n % views.Length];
                        if (it == null || !it.Available) break;
                        Vector3 stand = from[(int)((k + 0.5f) * from.Count / Mathf.Min(each, from.Count))], local = home.transform.InverseTransformPoint(stand) - home.Floor;
                        float away = Flat(stand - it.Focus).magnitude;
                        float to = Quaternion.LookRotation(Flat(it.Focus - stand)).eulerAngles.y;
                        Player.Current.Teleport(stand + Vector3.up * 0.02f, to + view);
                        Cam.Rig.Snap();
                        until = Time.time + 0.5f;
                        while (Time.time < until) yield return null;
                        if (view != 0f)
                        {
                            Player.Current.Teleport(stand + Vector3.up * 0.02f, to); // turns the explorer and leaves the view alone
                            until = Time.time + 0.25f;
                            while (Time.time < until) yield return null;
                            if ((Camera.main.transform.position - Player.Current.Head.position).magnitude < 0.9f) continue; // it was tight before
                        }
                        if (Interactor.Target != it) continue;
                        GameInput.FakeInteract = true;
                        float bad = 0f, inside = 0f, began = Time.time;
                        string why = "";
                        bool shot = false;
                        while (Time.time < began + 3.2f)
                        {
                            yield return null;
                            if (Time.time > began + 0.08f) GameInput.FakeInteract = false;
                            string wrong = Wrong(home, out float near);
                            if (wrong != null) { bad += Time.deltaTime; why = wrong; }
                            if (near < 0.6f) inside += Time.deltaTime;
                            if (shot || wrong == null && near >= 0.5f || shots++ >= pictures) continue;
                            shot = true;
                            Shots.Game($"{folder}/{id}_{it.name}_{k}.jpg".Replace(' ', '_'), 640, 400);
                        }
                        GameInput.FakeInteract = false;
                        s_All++;
                        all += inside;
                        if (inside > 1f) longer++;
                        if (it != null && Covered(it.Focus)) hidden++;
                        if (HandItem.Current != null) HandItem.Current.Drop();
                        for (int i = 0; i < 4 && Player.Current.State == MoveState.Attached; i++)
                        {
                            GameInput.FakeJump = true;
                            until = Time.time + 0.1f;
                            while (Time.time < until) yield return null;
                            GameInput.FakeJump = false;
                            until = Time.time + 0.9f;
                            while (Time.time < until) yield return null;
                        }
                        if (bad < 0.05f && inside < 0.15f) continue;
                        s_Bad++;
                        s_Text.AppendLine($"{id} {it.name} {k}{(view != 0f ? $", view {view:F0}" : "")}, from ({local.x:F2}, {local.z:F2}), {away:F2} m away: {(bad >= 0.05f ? $"{bad:F1} s {why}" : "")}{(bad >= 0.05f && inside >= 0.15f ? ", " : "")}{(inside >= 0.15f ? $"{inside:F1} s inside of the explorer" : "")}");
                    }
                }
                var floor = Floor(home);
                int frames = 0, wrongs = 0, tried = 0;
                var where = new Dictionary<string, int>();
                for (int i = 0; i < places; i++)
                {
                    Vector3 at = floor[(int)((i + 0.5f) * floor.Count / places)];
                    Player.Current.Teleport(at + Vector3.up * 0.02f, 0f);
                    Cam.Rig.Snap();
                    until = Time.time + 0.3f;
                    while (Time.time < until) yield return null;
                    tried++;
                    float turned = 0f, last = Cam.Rig.Yaw;
                    bool shot = false;
                    for (float t = 0f; t < 6f && turned < 360f; t += Time.deltaTime)
                    {
                        GameInput.FakeLook = new Vector2(0.75f, Mathf.Clamp((((CameraRig)Cam.Rig).HandPitch - 12f) * 0.03f, -0.4f, 0.4f));
                        yield return null;
                        turned += Mathf.Abs(Mathf.DeltaAngle(last, Cam.Rig.Yaw));
                        last = Cam.Rig.Yaw;
                        frames++;
                        string wrong = Wrong(home, out _);
                        if (wrong == null) continue;
                        wrongs++;
                        where.TryGetValue(wrong, out int k);
                        where[wrong] = k + 1;
                        if (shot || shots++ >= pictures) continue;
                        shot = true;
                        Shots.Game($"{folder}/{id}_round_{i}.jpg", 640, 400);
                    }
                    GameInput.FakeLook = null;
                }
                s_Text.AppendLine($"{id}, once round at {tried} places: {100f * wrongs / Mathf.Max(frames, 1):F1} % of {frames} pictures wrong{(where.Count > 0 ? ": " + string.Join(", ", where.OrderByDescending(w => w.Value).Select(w => $"{w.Key} {w.Value}")) : "")}");
            }
            s_Text.AppendLine($"{s_Bad} of {s_All} uses with a bad view for a moment, {longer} for more than 1 s, {all:F1} s inside the explorer in all; at the end the explorer covers the thing {hidden} times");
            s_Text.Append(walls);
        }

        static bool Covered(Vector3 thing)
        {
            Vector3 eye = Camera.main.transform.position, way = thing - eye, feet = Player.Current.Position;
            float flat = way.x * way.x + way.z * way.z, t = flat > 1e-4f ? ((feet.x - eye.x) * way.x + (feet.z - eye.z) * way.z) / flat : 1f;
            if (t < 0f || t > 0.97f) return false;
            Vector3 q = eye + way * t;
            return q.y < feet.y + 1.5f && Flat(q - feet).magnitude < 0.2f;
        }

        /// <summary>Uses every thing of a room and looks whether something that moves meanwhile goes through a wall or a heavy piece of furniture. Reached tells.</summary>
        public static string Through(string home = "*", float seconds = 4f)
        {
            if (!Application.isPlaying) return "only while playing";
            s_Text.Clear();
            s_Told = null;
            s_Work = Crossing(home, seconds);
            EditorApplication.update -= Step;
            EditorApplication.update += Step;
            return "looking";
        }

        /// <summary>A piece of a room with some of its corners, where they rested and how deep one of them has been inside of something.</summary>
        sealed class Mover
        {
            public readonly Transform T;
            readonly Vector3[] own, rest;
            readonly Matrix4x4 was;
            public float Deep, Far;
            public Vector3 At;

            public Mover(MeshFilter f)
            {
                T = f.transform;
                was = T.localToWorldMatrix;
                var v = f.sharedMesh.vertices;
                int step = Mathf.Max(1, v.Length / 90);
                own = v.Where((_, i) => i % step == 0).ToArray();
                rest = own.Select(p => was.MultiplyPoint3x4(p)).ToArray();
            }

            public void Look(int mask)
            {
                if (T == null || !T.gameObject.activeInHierarchy) return;
                var now = T.localToWorldMatrix;
                if (now == was) return;
                for (int i = 0; i < own.Length; i++)
                {
                    Vector3 p = now.MultiplyPoint3x4(own[i]), d = p - rest[i];
                    float m = d.magnitude;
                    if (m > Far) Far = m;
                    if (m < 0.003f || m > 0.7f || !Physics.Raycast(rest[i], d / m, out RaycastHit hit, m, mask)) continue; // what is carried about may go round a corner
                    float deep = Vector3.Dot(hit.normal, hit.point - p);
                    if (deep > Deep) { Deep = deep; At = p; }
                }
            }
        }

        static IEnumerator Crossing(string only, float seconds)
        {
            foreach (string id in Home.s_AllIds)
            {
                if (only != "*" && !only.Split(',').Contains(id.Substring(5))) continue;
                var home = Home.Named(id);
                Player.Current.Teleport(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.05f, 0f);
                float until = Time.time + 1f;
                while (Time.time < until) yield return null;
                // what one sees of the room, as something solid that nobody else feels
                var seen = new GameObject("visible room") { layer = 31 };
                seen.transform.SetParent(home.transform, false);
                var main = home.GetComponent<MeshFilter>();
                seen.AddComponent<MeshCollider>().sharedMesh = main.sharedMesh;
                var free = Floor(home);
                int used = 0;
                foreach (var it in In(home))
                {
                    if (it == null || !it.Available) continue;
                    Vector3 focus = it.Focus;
                    var from = free.Where(p => Flat(p - focus).magnitude > 0.3f && Flat(p - focus).magnitude < it.Range - 0.15f).OrderBy(p => Mathf.Abs(Flat(p - focus).magnitude - 0.7f)).ToList();
                    bool done = false;
                    for (int k = 0; k < Mathf.Min(from.Count, 6) && !done; k++)
                    {
                        Player.Current.Teleport(from[k * from.Count / 6] + Vector3.up * 0.02f, Quaternion.LookRotation(Flat(focus - from[k * from.Count / 6])).eulerAngles.y);
                        Cam.Rig.Snap();
                        until = Time.time + 0.5f;
                        while (Time.time < until) yield return null;
                        if (Interactor.Target != it) continue;
                        done = true;
                        used++;
                        var parts = home.GetComponentsInChildren<MeshFilter>().Where(f => f != main && f.sharedMesh != null && f.sharedMesh.isReadable && f.GetComponentInParent<IPlayer>() == null).Select(f => new Mover(f)).ToList();
                        float began = Time.time, hold = it.Mode == InteractMode.Hold ? Mathf.Min(it.HoldSeconds + 0.3f, seconds * 0.7f) : 0.08f;
                        GameInput.FakeInteract = true;
                        while (Time.time < began + seconds)
                        {
                            yield return null;
                            if (Time.time > began + hold) GameInput.FakeInteract = false;
                            foreach (var m in parts) m.Look(1 << 31);
                        }
                        GameInput.FakeInteract = false;
                        foreach (var m in parts.Where(m => m.Deep > 0.006f).OrderByDescending(m => m.Deep).Take(4))
                        {
                            Vector3 at = home.transform.InverseTransformPoint(m.At) - home.Floor;
                            s_Text.AppendLine($"{id} {it.name}: {m.T.name} goes {m.Deep * 100f:F1} cm into something at ({at.x:F2}, {at.y:F2}, {at.z:F2}), moved up to {m.Far:F2} m");
                        }
                        if (HandItem.Current != null) HandItem.Current.Drop();
                        for (int i = 0; i < 4 && Player.Current.State == MoveState.Attached; i++)
                        {
                            GameInput.FakeJump = true;
                            until = Time.time + 0.1f;
                            while (Time.time < until) yield return null;
                            GameInput.FakeJump = false;
                            until = Time.time + 0.9f;
                            while (Time.time < until) yield return null;
                        }
                    }
                    if (!done) s_Text.AppendLine($"{id} {it.name}: not tried, nothing is offered there now");
                }
                Object.DestroyImmediate(seen);
                s_Text.AppendLine($"{id}: {used} things used");
            }
        }

        /// <summary>The meshes of a room, the largest first, and which of them the lens looks through at the moment.</summary>
        public static string Meshes(string home, int most = 12)
        {
            var room = Home.Named(home.StartsWith("home_") ? home : "home_" + home);
            if (room == null) return "no such home";
            return string.Join("\n", room.GetComponentsInChildren<MeshRenderer>(true).OrderByDescending(r => Mathf.Max(r.bounds.size.x, r.bounds.size.z)).Take(most).Select(r =>
                $"{r.bounds.size.x:F2} x {r.bounds.size.y:F2} x {r.bounds.size.z:F2}  {r.name}{(r.transform == room.transform ? " (the room itself)" : "")}{(r.GetComponentInParent<Interactable>() != room ? " of " + r.GetComponentInParent<Interactable>().name : "")}{(r.sharedMaterials.Any(m => m != null && m.IsKeywordEnabled("_UNVEIL")) ? "  THIN" : "")}"));
        }

        /// <summary>Puts the explorer at a place of a room given in its own directions, and tells what the camera finds there.</summary>
        public static string Stand(string home, float x, float z, float yaw)
        {
            var room = Home.Named(home.StartsWith("home_") ? home : "home_" + home);
            if (room == null) return "no such home";
            Player.Current.Teleport(room.transform.TransformPoint(room.Floor + new Vector3(x, 0.03f, z)), room.transform.eulerAngles.y + yaw);
            Cam.Rig?.Snap();
            return "stands";
        }
        /// <summary>Uses a thing from a place in its room and writes down every few frames what the camera does.</summary>
        public static string Trace(string home, string thing, float x, float z, float seconds = 3f, int every = 4, float view = 0f)
        {
            var room = Home.Named(home.StartsWith("home_") ? home : "home_" + home);
            var it = room == null ? null : In(room).FirstOrDefault(t => t.name.ToLowerInvariant().Contains(thing.ToLowerInvariant()));
            if (it == null) return "no such thing";
            s_Told = null;
            s_Text.Clear();
            s_Work = Tracing(room, it, x, z, seconds, every, view);
            EditorApplication.update -= Step;
            EditorApplication.update += Step;
            return "traces " + it.name;
        }

        static IEnumerator Tracing(Home room, Thing it, float x, float z, float seconds, int every, float view)
        {
            Vector3 stand = room.transform.TransformPoint(room.Floor + new Vector3(x, 0.03f, z));
            float to = Quaternion.LookRotation(Flat(it.Focus - stand)).eulerAngles.y;
            Player.Current.Teleport(stand, to + view);
            Cam.Rig.Snap();
            float until = Time.time + 0.5f, began = until + (view != 0f ? 0.25f : 0f);
            while (Time.time < until) yield return null;
            if (view != 0f) Player.Current.Teleport(stand, to); // turns the explorer and leaves the view alone
            while (Time.time < began) yield return null;
            var field = typeof(CameraRig).GetField("m_ShowBlocked", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            float inside = 0f, longest = 0f, spell = 0f, blocked = 0f;
            bool told = false;
            for (int i = 0; Time.time < began + seconds; i++)
            {
                GameInput.FakeInteract = i < 3;
                bool near = (Camera.main.transform.position - Player.Current.Head.position).magnitude < 0.6f;
                spell = near ? spell + Time.deltaTime : 0f;
                longest = Mathf.Max(longest, spell);
                if (near) inside += Time.deltaTime;
                if ((bool)field.GetValue(Cam.Rig)) blocked += Time.deltaTime;
                string wrong = LensCheck.Wrong();
                if (i % every == 0 || wrong != null) s_Text.AppendLine($"{Time.time - began:F2}{(wrong != null ? " WRONG " + wrong : "")} {(Interactor.Target != null ? Interactor.Target.name : "-")}{((bool)field.GetValue(Cam.Rig) ? " blocked" : "")} {LensCheck.Moment()}");
                if (wrong != null && !told) { told = true; s_Text.AppendLine("RAYS " + Rays() + Around()); }
                if (wrong != null) Shots.Game($"Logs/dev/pictures/trace/{it.name}_{i:000}.jpg".Replace(' ', '_'), 960, 600);
                yield return null;
            }
            s_Text.AppendLine($"RESULT {it.name} from ({x}, {z}), view {view:F0}: {inside:F1} s inside of the explorer, at most {longest:F1} s at a time, blocked {blocked:F1} s, at the end {(Covered(it.Focus) ? "the explorer covers it" : "it can be seen")}");
            s_Text.AppendLine((Cam.Rig as CameraRig)?.Around());
        }

        /// <summary>What the lens has around it: the first surface each way, and whether one sees it from behind.</summary>
        public static string Rays()
        {
            Vector3 p = Camera.main.transform.position;
            var t = new StringBuilder(LensCheck.Moment()).AppendLine();
            foreach (Vector3 way in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                Physics.queriesHitBackfaces = true;
                var both = Physics.RaycastAll(p, way, 4f, 1, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).ToArray();
                Physics.queriesHitBackfaces = false;
                var front = Physics.RaycastAll(p, way, 4f, 1, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).ToArray();
                t.AppendLine($"{way}: any {string.Join(", ", both.Take(3).Select(h => $"{h.distance:F2} {h.collider.name}/{h.collider.transform.parent?.name}"))} | front {string.Join(", ", front.Take(3).Select(h => $"{h.distance:F2} {h.collider.name}/{h.collider.transform.parent?.name}"))}");
            }
            return t.ToString();
        }

        public static string Around() => LensCheck.Moment() + "\n" + (Cam.Rig as CameraRig)?.Around();

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
