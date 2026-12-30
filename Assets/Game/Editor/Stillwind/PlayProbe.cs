using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Looks into the running game: what is there, and what each system costs per frame.</summary>
    public static class PlayProbe
    {
        public static string Roots()
        {
            var s = new StringBuilder();
            foreach (var g in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                s.AppendLine($"{(g.activeInHierarchy ? "" : "(off) ")}{g.name}: {g.GetComponentsInChildren<Transform>(true).Length} objects, {string.Join(" ", g.GetComponents<MonoBehaviour>().Where(x => x != null).Select(x => x.GetType().Name + (x.enabled ? "" : "(off)")))}");
            return s.ToString();
        }

        /// <summary>Looks for a chain of four clearings round a place, each one in sight of the one before, for something that runs away and wants to be followed.
        /// x z: the middle. fx fz: where it begins, in metres east and north of the middle.</summary>
        public static string Chain(float x, float z, float fx, float fz, float from = 13f, float to = 19f, float last = 24f)
        {
            var fits = typeof(Island).Assembly.GetType("Stillwind.PlayerBody").GetMethod("Fits", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            var middle = new Vector3(x, 0f, z);
            Vector3 On(float ax, float az) => new Vector3(ax, Island.Height(ax, az), az);
            float Off(Vector3 p, float add) // to the nearest trunk or bush
            {
                float least = 9f;
                foreach (var t in Scatter.Trees) least = Mathf.Min(least, new Vector2(t.x - p.x, t.z - p.z).magnitude - 0.5f);
                foreach (var b in Scatter.Bushes) least = Mathf.Min(least, new Vector2(b.x - p.x, b.z - p.z).magnitude - 0.9f - add);
                return least;
            }
            bool Good(Vector3 p) => WaterSurface.Depth(p) <= 0f && Island.Normal(p.x, p.z).y > 0.88f && (bool)fits.Invoke(null, new object[] { p }) && Off(p, 0f) > 1.6f &&
                !Physics.CheckSphere(p + Vector3.up * 1.7f, 1.3f, 1, QueryTriggerInteraction.Ignore);
            float Sight(Vector3 a, Vector3 b) // how much room the line of sight has, below 0: none
            {
                Vector3 p = a + Vector3.up * 1.5f, q = b + Vector3.up * 1.1f;
                if (Physics.SphereCast(p, 0.45f, (q - p).normalized, out _, (q - p).magnitude, 1, QueryTriggerInteraction.Ignore)) return -1f;
                float room = 9f;
                for (float t = 0.08f; t < 0.99f; t += 0.06f)
                {
                    Vector3 m = Vector3.Lerp(p, q, t);
                    if (m.y < Island.Height(m.x, m.z) + 0.45f) return -1f;
                    room = Mathf.Min(room, Off(m, -0.3f));
                }
                return room;
            }
            var spots = new System.Collections.Generic.List<Vector3>();
            for (float r = 11f; r < 64f; r += 1.5f)
            for (float d = 0f; d < 360f; d += 90f / r)
            {
                Vector3 p = On(x + Mathf.Sin(d * Mathf.Deg2Rad) * r, z + Mathf.Cos(d * Mathf.Deg2Rad) * r);
                if (Good(p)) spots.Add(p);
            }
            var first = On(x + fx, z + fz);
            if (!Good(first)) first = spots.OrderBy(p => (p - first).sqrMagnitude).First();
            var best = new System.Collections.Generic.List<(float score, string text)>();
            float Turn(Vector3 a, Vector3 b, Vector3 c) => Vector3.Angle(new Vector3(b.x - a.x, 0f, b.z - a.z), new Vector3(c.x - b.x, 0f, c.z - b.z));
            float Far(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
            foreach (var b in spots)
            {
                if (Far(first, b) < from || Far(first, b) > to) continue;
                float one = Sight(first, b);
                if (one < 0.5f) continue;
                foreach (var c in spots)
                {
                    if (Far(b, c) < from || Far(b, c) > to || Turn(first, b, c) > 65f) continue;
                    float two = Sight(b, c);
                    if (two < 0.5f) continue;
                    foreach (var e in spots)
                    {
                        if (Far(c, e) < from || Far(c, e) > to || Far(e, middle) > last || Turn(b, c, e) > 65f) continue;
                        float three = Sight(c, e);
                        if (three < 0.5f) continue;
                        string At(Vector3 p) => $"({p.x - x:F1}, {p.z - z:F1})";
                        best.Add((Mathf.Min(one, Mathf.Min(two, three)) - 0.004f * (Turn(first, b, c) + Turn(b, c, e)), $"{At(first)} {At(b)} {At(c)} {At(e)} room {one:F1} {two:F1} {three:F1} turns {Turn(first, b, c):F0} {Turn(b, c, e):F0} steps {Far(first, b):F0} {Far(b, c):F0} {Far(c, e):F0}"));
                    }
                }
            }
            return $"{spots.Count} clearings, {best.Count} chains\n" + string.Join("\n", best.OrderByDescending(v => v.score).Take(8).Select(v => $"{v.score:F2} {v.text}"));
        }

        /// <summary>From many places where one can stand: how often does the red arrow point at something that is in the way? Lists the first of them.</summary>
        public static string Arrows(int each = 2000, int seed = 1)
        {
            const System.Reflection.BindingFlags Mine = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            var needle = typeof(Island).Assembly.GetType("Stillwind.LostNeedle");
            System.Reflection.MethodInfo toward = needle.GetMethod("Toward", Mine), open = needle.GetMethod("Open", Mine);
            var until = needle.GetField("s_RoundUntil", Mine);
            var fits = typeof(Island).Assembly.GetType("Stillwind.PlayerBody").GetMethod("Fits", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            var luck = new System.Random(seed);
            var s = new StringBuilder();
            for (int goal = 0; goal < 6; goal++)
            {
                int asked = 0, straight = 0, round = 0, shut = 0;
                var where = new StringBuilder();
                while (asked < each)
                {
                    var p = new Vector3((float)luck.NextDouble() * 660f - 325f, 0f, (float)luck.NextDouble() * 720f - 366f);
                    p.y = Island.Height(p.x, p.z);
                    if (WaterSurface.Depth(p) > 0f || Island.Normal(p.x, p.z).y < 0.78f || !(bool)fits.Invoke(null, new object[] { p })) continue;
                    asked++;
                    until.SetValue(null, 0f);
                    var to = (Vector3)toward.Invoke(null, new object[] { goal, p });
                    Ways.Next(goal, p, out Vector3 own);
                    bool free = (bool)open.Invoke(null, new object[] { p, to });
                    if (!free) { shut++; if (shut <= 14) where.Append($"({p.x:F0}, {p.z:F0}) "); }
                    else if ((to - own).sqrMagnitude < 0.01f) straight++;
                    else round++;
                }
                s.AppendLine($"{(Landmark)goal}: {straight} straight, {round} round something, {shut} blocked: {where}");
            }
            return s.ToString();
        }

        /// <summary>Where the red arrow would point: for a place (0 to 5, in the order of Landmark), along a line of feet. Each: feet > next point.</summary>
        public static string Arrow(int goal, float x, float z, float x2, float z2, int steps = 8)
        {
            var toward = typeof(Island).Assembly.GetType("Stillwind.LostNeedle").GetMethod("Toward", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var open = typeof(Island).Assembly.GetType("Stillwind.LostNeedle").GetMethod("Open", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var s = new StringBuilder();
            for (int n = 0; n <= steps; n++)
            {
                var p = new Vector3(Mathf.Lerp(x, x2, n / (float)steps), 0f, Mathf.Lerp(z, z2, n / (float)steps));
                float wet = Island.WaterLevel(p.x, p.z, out _);
                p.y = Mathf.Max(Island.Height(p.x, p.z), wet - 1.1f);
                if (Physics.Raycast(new Vector3(p.x, Mathf.Max(p.y, wet) + 5f, p.z), Vector3.down, out RaycastHit deck, 5f, 1, QueryTriggerInteraction.Ignore) && deck.normal.y > 0.7f && deck.collider.name.StartsWith("col_deck")) p.y = deck.point.y;
                var to = (Vector3)toward.Invoke(null, new object[] { goal, p });
                Ways.Next(goal, p, out Vector3 own);
                bool a = (bool)open.Invoke(null, new object[] { p, own });
                s.AppendLine($"({p.x:F1}, {p.y:F1}, {p.z:F1}) > ({to.x:F1}, {to.z:F1}) {(a ? "" : $"instead of ({own.x:F1}, {own.z:F1}), which is blocked")}");
            }
            return s.ToString();
        }

        [System.Serializable] sealed class PathPlan { public PathLine[] paths; }
        [System.Serializable] sealed class PathLine { public string name; public Vector3[] points; }

        /// <summary>The same for every path and every place: one line each where the arrow swings.</summary>
        public static string Sways(float turn = 45f, float waver = 0.8f)
        {
            var s = new StringBuilder();
            int places = 0, swings = 0;
            foreach (var line in JsonUtility.FromJson<PathPlan>(System.IO.File.ReadAllText("Assets/Art/World/island.json")).paths)
                for (int goal = 0; goal < 6; goal++)
                {
                    string[] w = Sway(goal, line.name, turn, waver).Split('\n');
                    string[] n = w[0].Split(' ');
                    places += int.Parse(n[0]); swings += int.Parse(n[2]);
                    if (int.Parse(n[2]) > 3) s.AppendLine($"{line.name} to {goal}: {n[2]} of {n[0]}, e.g. {w[1]}");
                }
            return $"{places} places, {swings} swings\n{s}";
        }

        /// <summary>Does the arrow swing to and fro for somebody who walks along a path and wavers a little? Lists where it turns by more than "turn" degrees within half a metre.</summary>
        public static string Sway(int goal, string path, float turn = 45f, float waver = 0.8f, bool back = false)
        {
            var toward = typeof(Island).Assembly.GetType("Stillwind.LostNeedle").GetMethod("Toward", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var p = JsonUtility.FromJson<PathPlan>(System.IO.File.ReadAllText("Assets/Art/World/island.json")).paths.First(x => x.name == path).points;
            var until = toward.DeclaringType.GetField("s_RoundUntil", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (back) System.Array.Reverse(p);
            var s = new StringBuilder();
            float gone = 0f, before = float.NaN, last = float.NaN;
            int swings = 0, away = 0, all = 0;
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector3 a = p[i], b = p[i + 1];
                float far = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                Vector3 way = new Vector3(b.x - a.x, 0f, b.z - a.z).normalized, side = new(way.z, 0f, -way.x);
                for (float d = 0f; d < far; d += 0.5f)
                {
                    Vector3 at = Vector3.Lerp(a, b, d / far) + side * (Mathf.Sin((gone + d) * 0.9f) * waver);
                    at.y = Island.Height(at.x, at.z);
                    if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out RaycastHit deck, 2f, 1, QueryTriggerInteraction.Ignore) && deck.normal.y > 0.7f) at.y = Mathf.Max(at.y, deck.point.y);
                    until.SetValue(null, 0f); // no time passes here, so an old detour would never end
                    var to = (Vector3)toward.Invoke(null, new object[] { goal, at });
                    float yaw = Mathf.Atan2(to.x - at.x, to.z - at.z) * Mathf.Rad2Deg, line = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
                    float off = Mathf.DeltaAngle(line, yaw);
                    all++;
                    if (Mathf.Abs(off) > 100f) away++;
                    if (!float.IsNaN(before) && Mathf.Abs(Mathf.DeltaAngle(before, yaw)) > turn)
                    {
                        swings++;
                        s.AppendLine($"{gone + d:0.0} m ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}): from {last:0} to {off:0} degrees off the path, now to ({to.x:0.0}, {to.z:0.0})");
                    }
                    before = yaw; last = off;
                }
                gone += far;
            }
            return $"{all} places, {swings} swings of more than {turn:0} degrees, {away} times backwards\n{s}";
        }

        /// <summary>Runs from random places in every direction and notes where the explorer treads on the spot although nothing stands in the way. Read it with Trod.</summary>
        /// <param name="area">x z radius</param>
        public static string Tread(string area = "112 225 25", int tries = 200, float seconds = 1.4f, int seed = 1)
        {
            float[] a = area.Split(' ').Select(float.Parse).ToArray();
            Treader.Notes.Clear();
            Treader.Bad = Treader.Done = 0;
            var t = new GameObject("Treader") { hideFlags = HideFlags.DontSave }.AddComponent<Treader>();
            (t.At, t.Far, t.Left, t.Seconds, t.Dice) = (new Vector2(a[0], a[1]), a[2], tries, seconds, new System.Random(seed));
            return "running";
        }
        public static string Trod() => $"{(Treader.Running ? "still running" : "DONE")}, {Treader.Done} runs, {Treader.Bad} on the spot\n" + string.Join("\n", Treader.Notes);

        /// <summary>One run: from x z in this direction. Notes twenty lines about what the body does.</summary>
        public static string TreadOne(float x, float y, float z, float yaw, float seconds = 1.4f)
        {
            Treader.Notes.Clear();
            Treader.Bad = Treader.Done = 0;
            var t = new GameObject("Treader") { hideFlags = HideFlags.DontSave }.AddComponent<Treader>();
            (t.At, t.Far, t.Left, t.Seconds, t.Dice, t.Only) = (new Vector2(x, z), 0f, 1, seconds, new System.Random(1), new Vector4(x, y, z, yaw));
            return "running";
        }

        /// <summary>Goes up steep ground from each place "x z yaw;x z yaw", first only running, then with short jumps, and notes how high both get. Then Walled.</summary>
        public static string Wall(string places, float seconds = 6f)
        {
            Scaler.Notes.Clear();
            var c = new GameObject("Scaler") { hideFlags = HideFlags.DontSave }.AddComponent<Scaler>();
            c.Places = places.Split(';').Select(q => q.Split(' ').Select(float.Parse).ToArray()).ToArray();
            c.Seconds = seconds;
            return c.Places.Length + " places";
        }
        public static string Walled() => (Scaler.Running ? "still running" : "DONE") + "\n" + string.Join("\n", Scaler.Notes);

        [DefaultExecutionOrder(-201)]
        sealed class Scaler : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public static bool Running;
            public float[][] Places;
            public float Seconds;

            System.Collections.IEnumerator Start()
            {
                Running = true;
                foreach (var a in Places)
                {
                    string line = $"({a[0]:F1}, {a[1]:F1}) going {a[2]:F0}:";
                    for (int jumps = 0; jumps < 2; jumps++)
                    {
                        Vector3 at = new Vector3(a[0], Island.Height(a[0], a[1]) + 0.05f, a[1]), way = Quaternion.Euler(0f, a[2], 0f) * Vector3.forward;
                        GameInput.FakeMove = null; GameInput.FakeJump = false;
                        Player.Current.Teleport(at, a[2]);
                        Cam.Rig?.Snap();
                        for (float w = 0f; w < 0.6f; w += Time.deltaTime) yield return null;
                        float start = Player.Current.Position.y, high = start, rest = 0f, first = -1f;
                        for (float t = 0f; t < Seconds; t += Time.deltaTime)
                        {
                            Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * way;
                            GameInput.FakeMove = new Vector2(s.x, s.z);
                            GameInput.FakeSprint = false;
                            rest = Player.Current.State == MoveState.Ground ? rest + Time.deltaTime : 0f;
                            GameInput.FakeJump = jumps == 1 && t > 0.7f && rest > 0.07f;
                            high = Mathf.Max(high, Player.Current.Position.y);
                            if (first < 0f && t > 0.7f && Player.Current.State == MoveState.Ground && Player.Current.Position.y > start + 2.5f) first = t;
                            yield return null;
                        }
                        Vector3 me = Player.Current.Position;
                        line += $" {(jumps == 0 ? "running" : "| jumping")} {high - start:F1} m up, {Vector3.Dot(me - at, way):F1} m on, ends {me.y - start:F1} m up{(first > 0f ? $", 2.5 m after {first:F1} s" : "")}";
                    }
                    Notes.Add(line);
                }
                GameInput.FakeMove = null; GameInput.FakeJump = false;
                Running = false;
                Destroy(gameObject);
            }
        }

        /// <summary>Swims against rocks, boats and piers and jumps once: who gets out? was: as if a jump out of the water did not count as a jump. Then Hopped.</summary>
        public static string Hops(int tries = 60, int seed = 1, bool was = false)
        {
            Hopper.Notes.Clear();
            Hopper.Out = Hopper.Done = 0;
            var h = new GameObject("Hopper") { hideFlags = HideFlags.DontSave }.AddComponent<Hopper>();
            (h.Tries, h.Dice, h.Was) = (tries, new System.Random(seed), was);
            return "running";
        }
        public static string Hopped() => $"{(Hopper.Running ? "still running" : "DONE")}, {Hopper.Done} jumps, {Hopper.Out} got out\n" + string.Join("\n", Hopper.Notes);

        [DefaultExecutionOrder(-201)]
        sealed class Hopper : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public static bool Running;
            public static int Out, Done;
            static System.Collections.Generic.List<(Collider c, Vector3 point, Vector3 feet, Vector3 way, float level)> Places; // the same for both runs, the boats bob
            public int Tries;
            public System.Random Dice;
            public bool Was;

            System.Collections.IEnumerator Start()
            {
                Running = true;
                object motor = Dig(Player.Current, "Motor") ?? Dig(Player.Current, "m_Motor");
                var leapt = motor.GetType().GetField("m_Leapt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (Places == null || Places.Count == 0 || Places[0].c == null || Places.Count != Tries)
                {
                    var solids = FindObjectsByType<Collider>(FindObjectsInactive.Exclude).Where(c => !(c is TerrainCollider) && !c.isTrigger && c.enabled && c.gameObject.layer == 0
                        && WaterSurface.TryGet(new Vector3(c.bounds.center.x, 0f, c.bounds.center.z), out float w, out _) && c.bounds.min.y < w - 0.2f && c.bounds.max.y > w + 0.15f && c.bounds.size.x < 14f && c.bounds.size.z < 14f)
                        .OrderBy(c => c.bounds.center.x * 7.13f + c.bounds.center.z).ToArray();
                    Places = new System.Collections.Generic.List<(Collider, Vector3, Vector3, Vector3, float)>();
                    for (int k = 0; Places.Count < Tries && k < Tries * 40; k++)
                    {
                        Collider o = solids[Dice.Next(solids.Length)];
                        Vector3 mid = o.bounds.center, go = Quaternion.Euler(0f, (float)Dice.NextDouble() * 360f, 0f) * Vector3.forward;
                        if (o.bounds.max.y - o.bounds.min.y < 0.1f || !WaterSurface.TryGet(new Vector3(mid.x, 0f, mid.z), out float at, out _)) continue;
                        mid.y = at - 0.15f;
                        if (!o.Raycast(new Ray(mid - go * 12f, go), out RaycastHit h, 12f)) continue;
                        Vector3 from = h.point - go * 1.1f;
                        from.y = at - 1.1f;
                        if (WaterSurface.Depth(from) < 1f || Island.Height(from) > at - 1.5f || Physics.CheckCapsule(from + Vector3.up * 0.4f, from + Vector3.up * 1.4f, 0.35f, 1, QueryTriggerInteraction.Ignore)) continue;
                        Places.Add((o, h.point, from, go, at));
                    }
                }
                foreach (var (c, point, feet, way, level) in Places)
                {
                    GameInput.FakeMove = null;
                    Player.Current.Teleport(feet, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
                    Cam.Rig?.Snap();
                    for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
                    if (Player.Current.State != MoveState.Swim) continue;
                    bool alone = false;
                    for (float t = 0f; t < 2.6f; t += Time.deltaTime)
                    {
                        Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * way;
                        GameInput.FakeMove = new Vector2(s.x, s.z);
                        if (t < 0.9f && Player.Current.State != MoveState.Swim) alone = true;
                        GameInput.FakeJump = t >= 0.9f && t < 0.95f && Player.Current.State == MoveState.Swim;
                        if (Was && t >= 0.9f) leapt.SetValue(motor, false);
                        yield return null;
                    }
                    GameInput.FakeMove = null; GameInput.FakeJump = false;
                    for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
                    Done++;
                    bool dry = Player.Current.State == MoveState.Ground;
                    if (dry) Out++;
                    Transform prop = c.transform; while (prop.parent != null && prop.parent.parent != null) prop = prop.parent;
                    Notes.Add($"{(dry ? alone ? "out by itself" : "out" : "still in the water")}: {prop.name}/{c.name} at ({point.x:F1}, {point.z:F1}) going {Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg:F0}, solid {c.bounds.max.y - level:F2} m over the water");
                }
                Running = false;
                Destroy(gameObject);
            }
        }

        /// <summary>The other explorer: 0 in red, 1 in green.</summary>
        public static string Hero(int who)
        {
            Player.Current.GetType().GetMethod("SetCharacter").Invoke(Player.Current, new object[] { who });
            return "explorer " + who;
        }

        /// <summary>As if the explorer had been stuck for four seconds: does the wind carry them back, and does it say so?</summary>
        public static string Stuck()
        {
            object motor = Dig(Player.Current, "m_Motor");
            motor.GetType().GetProperty("Lost").SetValue(motor, true);
            return "stuck";
        }

        /// <summary>Runs straight at posts, gates, walls and railings, a little beside their middle, and holds the key. Who gets past, who falls? Then Passed.</summary>
        public static string Pass(int tries = 200, int seed = 1, string names = "*")
        {
            Passer.Notes.Clear();
            Passer.Done = Passer.Past = Passer.Fell = 0;
            var g = new GameObject("Passer") { hideFlags = HideFlags.DontSave }.AddComponent<Passer>();
            (g.Tries, g.Dice, g.Names) = (tries, new System.Random(seed), names == "*" ? null : names.Split(','));
            return "running";
        }
        public static string Passed() => $"{(Passer.Running ? "still running" : "DONE")}, {Passer.Done} runs, {Passer.Past} got past, {Passer.Fell} fell or got wet\n" + string.Join("\n", Passer.Notes);

        [DefaultExecutionOrder(-201)]
        sealed class Passer : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public static bool Running;
            public static int Done, Past, Fell;
            public int Tries;
            public System.Random Dice;
            public string[] Names;

            System.Collections.IEnumerator Start()
            {
                Running = true;
                var solids = FindObjectsByType<Collider>(FindObjectsInactive.Exclude).Where(c => !(c is TerrainCollider) && !c.isTrigger && c.enabled && c.gameObject.layer == 0 && c.attachedRigidbody == null)
                    .Select(c => { Transform t = c.transform; while (t.parent != null && t.parent.parent != null) t = t.parent; return (c, name: t.name); })
                    .Where(x => Names == null || Names.Any(n => x.name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0))
                    .OrderBy(x => x.c.bounds.center.x * 7.13f + x.c.bounds.center.z).ThenBy(x => x.c.bounds.center.y).ThenBy(x => x.c.name).ToArray();
                for (int k = 0; Done < Tries && k < Tries * 40; k++)
                {
                    var (c, name) = solids[Dice.Next(solids.Length)];
                    float yaw = (float)Dice.NextDouble() * 360f, beside = ((float)Dice.NextDouble() - 0.5f) * 2f, share = (float)Dice.NextDouble();
                    if (c == null) continue;
                    Bounds b = c.bounds;
                    Vector3 way = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                    float half = Mathf.Abs(right.x) * b.extents.x + Mathf.Abs(right.z) * b.extents.z;
                    Vector3 aim = b.center + right * (beside * (half + 0.2f)), from = aim - way * (Mathf.Abs(way.x) * b.extents.x + Mathf.Abs(way.z) * b.extents.z + 1.6f);
                    // stand on whatever is there, a pier or the land
                    if (!Physics.Raycast(new Vector3(from.x, b.max.y + 1.5f, from.z), Vector3.down, out RaycastHit floor, 12f, 1, QueryTriggerInteraction.Ignore) || floor.normal.y < 0.85f) continue;
                    Vector3 feet = floor.point + Vector3.up * 0.04f;
                    if (WaterSurface.Depth(feet) > 0.1f || b.max.y < feet.y + 0.8f || b.min.y > feet.y + 1.2f || !PlayerFits(feet)) continue;
                    if (!Physics.CapsuleCast(feet + Vector3.up * 0.64f, feet + Vector3.up * 1.26f, 0.22f, way, out RaycastHit hit, 2.2f + 2f * half, 1, QueryTriggerInteraction.Ignore) || hit.collider != c) continue;
                    GameInput.FakeMove = null;
                    Player.Current.Teleport(feet, yaw);
                    Cam.Rig?.Snap();
                    for (float t = 0f; t < 0.3f; t += Time.deltaTime) yield return null;
                    if (Player.Current.State != MoveState.Ground) continue;
                    Vector3 start = Player.Current.Position;
                    float need = hit.distance + 0.9f, low = start.y, took = 0f;
                    bool past = false, wet = false;
                    while (took < 1.6f && !past)
                    {
                        Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * way;
                        GameInput.FakeMove = new Vector2(s.x, s.z);
                        yield return null;
                        took += Time.deltaTime;
                        past = Vector3.Dot(Player.Current.Position - start, way) > need;
                    }
                    for (float t = 0f; t < 0.35f; t += Time.deltaTime) { yield return null; low = Mathf.Min(low, Player.Current.Position.y); wet |= Player.Current.State == MoveState.Swim; }
                    GameInput.FakeMove = null;
                    Done++;
                    bool fell = wet || low < start.y - 1.2f;
                    if (past) Past++;
                    if (fell) Fell++;
                    Notes.Add($"{(fell ? "FELL " : past ? "past " : "held ")}{name}/{c.name} at ({hit.point.x:F1}, {hit.point.y:F1}, {hit.point.z:F1}) going {yaw:F0}, from ({start.x:F2}, {start.y:F2}, {start.z:F2})");
                }
                Running = false;
                Destroy(gameObject);
            }

            static bool PlayerFits(Vector3 feet) => !Physics.CheckCapsule(feet + Vector3.up * 0.66f, feet + Vector3.up * 1.26f, 0.24f, 1, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Leaves every house again and again: presses at the door from many places inside, then holds the key straight ahead. Then WentOut.</summary>
        public static string GoOut(int each = 10, int seed = 1, float wait = -1f)
        {
            Goer.Notes.Clear();
            Goer.Out = Goer.Done = 0;
            Goer.Took = 0f;
            var g = new GameObject("Goer") { hideFlags = HideFlags.DontSave }.AddComponent<Goer>();
            (g.Each, g.Dice, g.Wait) = (each, new System.Random(seed), wait);
            return "running";
        }
        public static string WentOut() => $"{(Goer.Running ? "still running" : "DONE")}, {Goer.Done} times, {Goer.Out} got out, {Goer.Took / Mathf.Max(1, Goer.Out):F2} s on average\n" + string.Join("\n", Goer.Notes);

        [DefaultExecutionOrder(-201)]
        sealed class Goer : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public static bool Running;
            public static int Out, Done;
            public static float Took;
            public int Each;
            public System.Random Dice;
            public float Wait;
            float Any(float a, float b) => Mathf.Lerp(a, b, (float)Dice.NextDouble());

            System.Collections.IEnumerator Start()
            {
                Running = true;
                foreach (string id in new[] { "home_wren", "home_pip", "home_bram", "home_yours", "home_juno", "home_ines" })
                {
                    Home home = Home.Named(id);
                    Vector3 way = home.transform.forward, right = home.transform.right, door = home.Door.Focus;
                    door.y = home.transform.TransformPoint(home.Floor).y + 0.05f;
                    int out_ = 0, done = 0;
                    for (int k = 0; k < Each; k++)
                    {
                        Vector3 at = door - way * Any(0.55f, 1.3f) + right * Any(-0.42f, 0.42f);
                        float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
                        home.Door.SendMessage("StartOver", SendMessageOptions.DontRequireReceiver);
                        Player.Current.Teleport(at, yaw);
                        Cam.Rig?.Snap();
                        for (float t = 0f; t < 0.7f; t += Time.deltaTime) yield return null;
                        if (Interactor.Target != (Interactable)home.Door) continue;
                        GameInput.FakeInteract = true;
                        yield return null; yield return null; yield return null;
                        GameInput.FakeInteract = false;
                        float late = Wait < 0f ? Any(0.2f, 1f) : Wait;
                        for (float t = 0f; t < late; t += Time.deltaTime) yield return null;
                        Vector3 began = Player.Current.Position;
                        float took = 0f;
                        bool gone = false;
                        while (took < 3f && !(gone = Vector3.Dot(Player.Current.Position - door, way) > 0.6f))
                        {
                            Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * way;
                            GameInput.FakeMove = new Vector2(s.x, s.z);
                            took += Time.deltaTime;
                            yield return null;
                        }
                        GameInput.FakeMove = null;
                        done++; Done++;
                        if (gone) { out_++; Out++; Took += took; }
                        else Notes.Add($"{id} pressed at {In(at)}, {late:F2} s later at {In(began)}, ends at {In(Player.Current.Position)}, door {home.Door.Ajar:F2} open");
                        string In(Vector3 p) => $"({Vector3.Dot(p - door, right):F2} beside, {Vector3.Dot(door - p, way):F2} before)";
                    }
                    Notes.Add($"{id}: {out_} of {done} got out");
                }
                Running = false;
                Destroy(gameObject);
            }
        }

        /// <summary>Glides into every column of rising air from outside, lets go of the keys inside, and notes how high the wing gets by itself. Then Soared.</summary>
        public static string Soar(int first = 0, int many = 4, float seconds = 24f)
        {
            Updrafts.Awake = true;
            Soarer.Notes.Clear();
            var go = new GameObject("Soarer") { hideFlags = HideFlags.DontSave };
            var s = go.AddComponent<Soarer>();
            s.First = first; s.Many = many; s.Seconds = seconds;
            return Updrafts.Columns.Count + " columns";
        }

        public static string Soared() => (Soarer.Running ? "running\n" : "DONE\n") + string.Join("\n", Soarer.Notes);

        /// <summary>Rolls a snowball round a wide circle and notes how big it gets. Then Rolled.</summary>
        public static string Roll(float x, float z, float yaw = 0f, float seconds = 60f)
        {
            Roller.Notes = "";
            Player.Current.Teleport(Island.Ground(new Vector3(x, 0f, z)), yaw);
            Cam.Rig.Snap();
            var r = new GameObject("Roller") { hideFlags = HideFlags.DontSave }.AddComponent<Roller>();
            r.Yaw = yaw; r.Seconds = seconds;
            return "rolling";
        }

        public static string Rolled() => (Roller.Running ? "running" : "DONE") + Roller.Notes;

        sealed class Roller : MonoBehaviour
        {
            public static string Notes = "";
            public static bool Running;
            public float Yaw, Seconds;

            System.Collections.IEnumerator Start()
            {
                Running = true;
                for (float w = 0f; w < 0.5f; w += Time.deltaTime) yield return null;
                Vector3 way = Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward;
                typeof(Snowball).GetMethod("Begin", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(null, new object[] { Player.Current, Island.Ground(Player.Current.Position + way) });
                yield return null;
                var ball = FindAnyObjectByType<Snowball>();
                float t = 0f, note = 0f, far = 0f;
                Vector3 last = ball != null ? ball.transform.position : Vector3.zero;
                while (ball != null && t < Seconds)
                {
                    Vector3 d = Quaternion.Euler(0f, Yaw + t * 14f, 0f) * Vector3.forward, s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * d;
                    GameInput.FakeMove = new Vector2(s.x, s.z);
                    far += Vector3.Distance(ball.transform.position, last);
                    last = ball.transform.position;
                    if (t >= note) { note += 4f; Notes += $"\n{t:0} s, {far:0} m: radius {Dig(ball, "r"):0.00} at ({last.x:0.0}, {last.y - Island.Height(last.x, last.z):0.00} above the ground, {last.z:0.0}), {Player.Current.State}, journal {Progress.Found("snowball")}"; }
                    t += Time.deltaTime;
                    yield return null;
                }
                GameInput.FakeMove = null;
                Notes += ball == null ? "\nthe ball is gone" : "";
                Running = false;
                Destroy(gameObject);
            }
        }


        sealed class Soarer : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public static bool Running;
            public int First, Many;
            public float Seconds;

            System.Collections.IEnumerator Start()
            {
                Running = true;
                for (int n = First; n < First + Many && n < Updrafts.Columns.Count; n++)
                {
                    var u = Updrafts.Columns[n];
                    Vector3 foot = u.transform.position, from = foot;
                    float yaw = 0f;
                    for (int k = 0; k < 24; k++) // from the side where the land is lowest: out there is room
                    {
                        Vector3 q = foot + Quaternion.Euler(0f, 15f * k, 0f) * Vector3.forward * 34f;
                        if (k > 0 && Island.Height(q.x, q.z) >= Island.Height(from.x, from.z)) continue;
                        from = q; yaw = 15f * k + 180f;
                    }
                    from.y = Mathf.Max(foot.y + 14f, Island.Height(from.x, from.z) + 12f);
                    GameInput.FakeMove = null; GameInput.FakeJump = false;
                    Player.Current.Teleport(from, yaw);
                    Player.Current.Launch(Vector3.up * 3f);
                    Cam.Rig.Snap();
                    yield return null; yield return null;
                    for (float wait = 0f, press = 0.2f; wait < 1.5f && Player.Current.State != MoveState.Glide; wait += Time.deltaTime)
                    {
                        GameInput.FakeJump = wait >= press;
                        if (wait >= press) press += 0.25f;
                        yield return null;
                    }
                    GameInput.FakeJump = false;
                    float t = 0f, inside = 0f, entered = 0f, best = foot.y, note = 0f;
                    string line = $"column {n} at ({foot.x:0}, {foot.y:0}, {foot.z:0}) {u.height:0} m high:";
                    while (t < Seconds && Player.Current.State == MoveState.Glide)
                    {
                        Vector3 me = Player.Current.Position, to = foot - me;
                        float far = new Vector2(to.x, to.z).magnitude;
                        if (entered == 0f && far < u.radius * 0.7f) { entered = t + 0.01f; best = me.y; note = t; line += $" in at {me.y:0} m;"; }
                        Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * to.normalized;
                        GameInput.FakeMove = entered == 0f ? new Vector2(Mathf.Clamp(s.x * 2f, -1f, 1f), 0f) : (Vector2?)null;
                        if (entered > 0f)
                        {
                            if (far < u.radius) inside += Time.deltaTime;
                            best = Mathf.Max(best, me.y);
                            if (t >= note) { note += 2f; line += $" {me.y - foot.y:0}m/{far:0.0}"; }
                        }
                        t += Time.deltaTime;
                        yield return null;
                    }
                    Notes.Add(line + $" | {inside:0.0} s inside of {t - entered:0.0}, highest {best - foot.y:0} m above its foot, ended {Player.Current.State}");
                }
                GameInput.FakeMove = null;
                Running = false;
                Destroy(gameObject);
            }
        }


        [DefaultExecutionOrder(-201)]
        sealed class Treader : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public static int Bad, Done;
            public static bool Running;
            public Vector2 At;
            public float Far, Seconds;
            public int Left;
            public System.Random Dice;
            public Vector4? Only;

            System.Collections.IEnumerator Start()
            {
                Running = true;
                for (; Left > 0; Left--)
                {
                    float x = At.x + (float)(Dice.NextDouble() * 2 - 1) * Far, z = At.y + (float)(Dice.NextDouble() * 2 - 1) * Far, yaw = Dice.Next(0, 360);
                    if (Only is Vector4 o) yaw = o.w;
                    var from = Only is Vector4 q ? new Vector3(q.x, q.y, q.z) : new Vector3(x, Island.Height(x, z) + 0.05f, z);
                    if (Only == null && Island.Normal(x, z, 0.5f).y < 0.66f) { Left++; continue; } // nobody stands there anyway
                    GameInput.FakeMove = null;
                    Player.Current.Teleport(from, yaw);
                    Cam.Rig.Snap();
                    for (int i = 0; i < 6; i++) yield return null;
                    Vector3 a = Player.Current.Position, last = a;
                    if (Only == null && new Vector2(a.x - from.x, a.z - from.z).magnitude > 0.5f) continue;
                    float t = 0f, slow = 0f, note = 0f;
                    Vector3 way = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    while (t < Seconds)
                    {
                        Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * way;
                        GameInput.FakeMove = new Vector2(s.x, s.z);
                        GameInput.FakeSprint = true;
                        yield return null;
                        t += Time.deltaTime;
                        Vector3 p = Player.Current.Position;
                        slow = (p - last).magnitude < 0.6f * Time.deltaTime ? slow + Time.deltaTime : 0f;
                        last = p;
                        if (Only != null && (note -= Time.deltaTime) <= 0f) { note = Seconds / 20f; Notes.Add($"{t:F2} s at ({p.x:F2}, {p.y:F2}, {p.z:F2}) {Say()}"); }
                    }
                    Done++;
                    if (Only != null) Notes.Add("round about: " + Round(last));
                    if (slow < 0.6f) continue;
                    // On the spot. Is there a reason one can see?
                    float rise = 0f;
                    for (float d = 0.3f; d <= 1.2f; d += 0.3f) rise = Mathf.Max(rise, (Island.Height(last.x + way.x * d, last.z + way.z * d) - Island.Height(last.x, last.z)) / d);
                    bool wall = Physics.CapsuleCast(last + Vector3.up * 0.66f, last + Vector3.up * 1.25f, 0.2f, way, out var hit, 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !(hit.collider is TerrainCollider);
                    if (wall || rise > 1f) continue;
                    Bad++;
                    if (Notes.Count < 60) Notes.Add($"at ({last.x:F2}, {last.y:F2}, {last.z:F2}) going {yaw:F0}, started ({a.x:F2}, {a.y:F2}, {a.z:F2}), slope ahead {rise:F2}, mode {Game.Mode}, on the spot for {slow:F1} s; {Say()}; near: {Near(last)}");
                }
                GameInput.FakeMove = null;
                GameInput.FakeSprint = false;
                Running = false;
                Destroy(gameObject);
            }

            /// <summary>Every 20 degrees and 5, 10 and 20 cm away: '.' one can stand there, 's' too steep, '-' no ground. Then how steep and how much higher.</summary>
            static string Round(Vector3 p)
            {
                object body = Dig(Dig(Player.Current, "Motor") ?? Dig(Player.Current, "m_Motor"), "Body");
                var probe = body.GetType().GetMethod("Probe");
                var s = new StringBuilder();
                for (int a = 0; a < 360; a += 20)
                {
                    s.Append($"\n   {a,3}: ");
                    foreach (float d in new[] { 0.05f, 0.1f, 0.2f })
                    {
                        var args = new object[] { p + Quaternion.Euler(0f, a, 0f) * Vector3.forward * d, 0.35f, null };
                        bool on = (bool)probe.Invoke(body, args);
                        Vector3 n = (Vector3)Dig(args[2], "Normal");
                        s.Append(on ? $"{((bool)Dig(args[2], "Steep") ? 's' : '.')} {Mathf.Acos(Mathf.Clamp(n.y, -1f, 1f)) * Mathf.Rad2Deg,2:F0} {(float)Dig(args[2], "Y") - p.y,5:F2} | " : "- | ");
                    }
                }
                return s.ToString();
            }

            static string Near(Vector3 p)
            {
                var c = Physics.OverlapCapsule(p + Vector3.up * 0.3f, p + Vector3.up * 1.2f, 0.32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                return string.Join(", ", c.Select(k => k.transform.parent != null ? k.transform.parent.name + "/" + k.name : k.name).Distinct().Take(5));
            }

            static string Say()
            {
                object motor = Dig(Player.Current, "Motor") ?? Dig(Player.Current, "m_Motor");
                object body = motor != null ? Dig(motor, "Body") ?? Dig(motor, "m_Body") : null;
                Vector3 n = Island.Normal(Player.Current.Position.x, Player.Current.Position.z, 0.5f);
                return $"{Player.Current.State} v {Player.Current.Velocity:F1}, land {Mathf.Acos(n.y) * Mathf.Rad2Deg:F0} deg toward {Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg:F0}"
                    + (motor != null ? $", sliding {Dig(motor, "Sliding")}, crack {Dig(motor, "m_Crack")}, grip {Dig(motor, "m_Grip")}, floor {Dig(Dig(motor, "Floor"), "Normal")}" : "")
                    + (body != null ? $", bump {Dig(body, "HitSpeed")} {Dig(body, "HitNormal")}" : "");
            }
        }

        /// <summary>Walks where the red arrow points, for so many seconds, and notes where that leads. Read it with Followed.</summary>
        public static string Follow(int goal, float x, float z, float seconds = 12f)
        {
            Player.Current.Teleport(new Vector3(x, Island.Height(x, z) + 0.05f, z), 0f);
            Cam.Rig?.Snap();
            Follower.Notes.Clear();
            var f = new GameObject("Follower") { hideFlags = HideFlags.DontSave }.AddComponent<Follower>();
            f.Goal = goal;
            f.Rest = seconds;
            return $"from ({x:F1}, {z:F1})";
        }
        public static string Followed() => string.Join("\n", Follower.Notes);

        [DefaultExecutionOrder(-201)]
        sealed class Follower : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public int Goal;
            public float Rest;
            System.Func<int, Vector3, Vector3> m_Toward;
            System.Func<Vector3, Vector3, bool> m_Open;
            Vector3 m_Was;
            string m_Last;
            System.Collections.IEnumerator Start()
            {
                var needle = typeof(Island).Assembly.GetType("Stillwind.LostNeedle");
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
                m_Toward = (System.Func<int, Vector3, Vector3>)needle.GetMethod("Toward", any).CreateDelegate(typeof(System.Func<int, Vector3, Vector3>));
                m_Open = (System.Func<Vector3, Vector3, bool>)needle.GetMethod("Open", any).CreateDelegate(typeof(System.Func<Vector3, Vector3, bool>));
                while (true) { Step(); yield return null; } // after the player has moved, as the tests do it
            }
            void Step()
            {
                Vector3 me = Player.Current.Position, to = m_Toward(Goal, me), way = to - me;
                Rest -= Time.deltaTime;
                if (Rest < 0f) { GameInput.FakeMove = null; GameInput.FakeSprint = false; Destroy(gameObject); return; }
                Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * new Vector3(way.x, 0f, way.z).normalized;
                GameInput.FakeMove = new Vector2(s.x, s.z);
                GameInput.FakeSprint = true;
                string now = $"({to.x:F1}, {to.z:F1})";
                if (Rest < 1.2f) Notes.Add($"{Rest:F2}: ({me.x:F2}, {me.y:F2}, {me.z:F2}) > {now}, view {Cam.Rig.Yaw:F0}, stick ({s.x:F2}, {s.z:F2}), speed {Player.Current.Velocity}");
                else if (now == m_Last && (me - m_Was).sqrMagnitude < 16f) return;
                m_Last = now;
                m_Was = me;
                Ways.Next(Goal, me, out Vector3 own);
                Vector3 mid = Ways.Middle(me);
                Notes.Add($"{Rest:F1} s left: at ({me.x:F2}, {me.y:F2}, {me.z:F2}) > {now}{(m_Open(me, own) ? "" : $", the ways say ({own.x:F1}, {own.z:F1}), blocked")}; cell ({mid.x:F0}, {mid.z:F0})");
            }
        }

        /// <summary>Local angles of the bones of a figure, to see whether anything poses them.</summary>
        public static string Bones(string figure, string part = "arm")
        {
            var g = GameObject.Find(figure);
            if (g == null) return "no such object";
            var skins = g.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            return $"{g.name}: {skins.Length} skins, off screen updates {skins.Count(x => x.updateWhenOffscreen)}, visible {skins.Count(x => x.isVisible)}\n" + string.Join("\n", g.GetComponentsInChildren<Transform>(true).Where(t => t.name.Contains(part)).Take(12).Select(t => $"  {t.name} local {t.localEulerAngles:F0} at {t.position:F2}"));
        }

        /// <summary>Whose body sticks out of the box the engine uses to decide what is off screen, and how far. Such parts vanish at the edge of the picture.</summary>
        public static string Skins(float allowed = 0.02f, int most = 60)
        {
            var baked = new Mesh();
            var list = new System.Collections.Generic.List<(float off, string say)>();
            int all = 0;
            foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>())
            {
                if (skin.sharedMesh == null || !skin.gameObject.activeInHierarchy) continue;
                all++;
                skin.BakeMesh(baked, true);
                Bounds box = skin.bounds;
                float off = 0f;
                foreach (var v in baked.vertices)
                {
                    Vector3 at = skin.transform.TransformPoint(v);
                    off = Mathf.Max(off, Vector3.Distance(at, box.ClosestPoint(at)));
                }
                if (off > allowed) list.Add((off, $"  {off:F2} m  {skin.transform.root.name}/{(skin.transform.parent != null ? skin.transform.parent.name : "")}/{skin.name}, root bone {(skin.rootBone != null ? skin.rootBone.name : "none")}, box {box.size:F2}"));
            }
            Object.DestroyImmediate(baked);
            return $"{list.Count} of {all} stick out by more than {allowed} m\n" + string.Join("\n", list.OrderByDescending(x => x.off).Take(most).Select(x => x.say));
        }

        /// <summary>What wears a certain shader and can move: under a rigid body, in the crowd of the whale, in a hand.</summary>
        public static string Movers(string shader, int most = 60)
        {
            var list = new Dictionary<string, int>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                if (!r.sharedMaterials.Any(m => m != null && m.shader.name == shader)) continue;
                var body = r.GetComponentInParent<Rigidbody>(true);
                var mind = r.GetComponentsInParent<MonoBehaviour>(true).FirstOrDefault(x => x != null);
                if (body == null && mind == null || r.gameObject.isStatic) continue;
                string key = $"{r.transform.root.name} / {(r.transform.parent != null ? r.transform.parent.name : "")} / {r.name}, body {(body != null ? body.name : "none")}, mind {(mind != null ? mind.GetType().Name : "none")}, {string.Join(" ", r.sharedMaterials.Where(m => m != null && m.shader.name == shader).Select(m => m.name))}";
                list[key] = list.TryGetValue(key, out int n) ? n + 1 : 1;
            }
            return $"{list.Count} kinds\n" + string.Join("\n", list.OrderBy(x => x.Key).Take(most).Select(x => $"  {x.Value} x {x.Key}"));
        }

        /// <summary>One effect at a place, to look at it on its own.</summary>
        public static string Puff(FxKind kind, Vector3 at, float scale = 1f)
        {
            if (Fx.Backend == null) return "no effects here";
            Fx.Play(kind, at, Vector3.up, scale, Color.white);
            return $"{kind} at {at}";
        }

        static System.Action<float> s_Unveil;

        /// <summary>Throws the player up over the small red mushroom that is nearest to this spot, so that they come down on it.</summary>
        public static string Hop(float x, float z, float up = 6f)
        {
            var all = Toadstools.Now;
            if (all == null || all.Count == 0) return "no small mushrooms";
            Vector3 best = all.Place(0);
            for (int i = 1; i < all.Count; i++)
            {
                Vector3 at = all.Place(i);
                if ((at.x - x) * (at.x - x) + (at.z - z) * (at.z - z) < (best.x - x) * (best.x - x) + (best.z - z) * (best.z - z)) best = at;
            }
            Player.Current.Teleport(best + new Vector3(-0.35f, 0.05f, 0f), 30f);
            Player.Current.Launch(new Vector3(0.5f, up, 0f));
            Cam.Rig?.Snap();
            return $"{all.Count} small mushrooms, above the one at ({best.x:F1}, {best.y:F1}, {best.z:F1})";
        }

        /// <summary>Puts the explorer on the lighthouse stair, k from 0 (foot) to 1 (gallery). turn: degrees away from the way up, 90 looks at the tower.</summary>
        public static string Stair(float k, float turn = 0f)
        {
            var tower = LandmarkSite.Of(Landmark.Lighthouse).transform;
            Vector3 Step(float at)
            {
                float a = (-90f + 690f * at) * Mathf.Deg2Rad, r = 3.25f + Mathf.Pow(Mathf.Max(1f - at, 0f), 1.25f);
                return tower.TransformPoint(-r * Mathf.Cos(a), 20f * at, -r * Mathf.Sin(a));
            }
            Vector3 p = Step(k), way = Step(k + 0.01f) - p, wall = tower.position - p;
            if (Physics.Raycast(p + Vector3.up * 1.4f, Vector3.down, out RaycastHit hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) p = hit.point;
            float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, side = Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, way), wall));
            Player.Current.Teleport(p + Vector3.up * 0.05f, yaw + side * turn);
            Cam.Rig?.Snap();
            return $"at {p}, way up {yaw:F0}, looking {yaw + side * turn:F0}";
        }
        /// <summary>How high above the foot of the lighthouse, how far round it, and where the view looks compared with the way round: 0 along it, 90 at the tower.</summary>
        public static string Climbed()
        {
            var tower = LandmarkSite.Of(Landmark.Lighthouse).transform;
            Vector3 off = Player.Current.Position - tower.position;
            float bearing = Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg;
            return $"{off.y:F1} m up, {new Vector2(off.x, off.z).magnitude:F1} m from the middle, bearing {bearing:F0}, view {Mathf.DeltaAngle(bearing, Cam.Rig.Yaw):F0} from outward, {Player.Current.State}, lens {Vector3.Distance(Cam.Rig.Camera.transform.position, Player.Current.Position + Vector3.up * 1.2f):F1} m";
        }

        /// <summary>Drops the explorer onto one of the big toadstools at the Heart Tree and notes, picture by picture, where in the picture they are:
        /// 0 lower edge, 1 upper edge. Read it with Bounced.</summary>
        public static string Bounce(int which, float yaw)
        {
            var all = Object.FindObjectsByType<BounceMushroom>(FindObjectsSortMode.None).OrderBy(m => (m.Top - Island.Place("giant_tree")).sqrMagnitude).Take(3).OrderBy(m => m.Top.x).ToArray();
            Vector3 at = all[which % all.Length].Top;
            Player.Current.Teleport(at + new Vector3(0.05f, 0.1f, 0f), yaw);
            Player.Current.Launch(Vector3.up * 5f);
            Cam.Rig?.Snap();
            var watch = new GameObject("Bounce watch") { hideFlags = HideFlags.DontSave }.AddComponent<BounceWatch>();
            BounceWatch.Notes.Clear();
            return $"onto {at}";
        }
        public static string Bounced() => $"{BounceWatch.Notes.Count} pictures; outside of the picture (feet or head) in {BounceWatch.Notes.Count(n => n.head > 1.02f || n.feet < -0.02f)}, middle of the body outside in {BounceWatch.Notes.Count(n => (n.head + n.feet) * 0.5f > 1f || (n.head + n.feet) * 0.5f < 0f)}; highest head {BounceWatch.Notes.Max(n => n.head):F2}, lowest feet {BounceWatch.Notes.Min(n => n.feet):F2}, nearest lens {BounceWatch.Notes.Min(n => n.far):F2} m\n"
            + string.Join(" ", BounceWatch.Notes.Where((_, i) => i % 6 == 0).Select(n => $"{n.t:F2}:{n.feet:F2}-{n.head:F2}@{n.far:F1}"));

        [DefaultExecutionOrder(20000)]
        sealed class BounceWatch : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<(float t, float feet, float head, float far)> Notes = new System.Collections.Generic.List<(float, float, float, float)>();
            float m_From = -1f;
            void LateUpdate()
            {
                if (m_From < 0f) m_From = Time.time;
                if (Time.time - m_From > 7f || !Player.Exists) { Destroy(gameObject); return; }
                var lens = Cam.Rig.Camera;
                Vector3 feet = Player.Current.Position;
                Notes.Add((Time.time - m_From, lens.WorldToViewportPoint(feet).y, lens.WorldToViewportPoint(feet + Vector3.up * 1.5f).y, Vector3.Distance(lens.transform.position, feet + Vector3.up)));
            }
        }

        /// <summary>Holds the explorer as thin as if the lens were that close: 1 whole, 0 gone, below 0 as the game wants it.</summary>
        public static string Fade(float left)
        {
            var field = typeof(CameraRig).GetField("Unveil", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (s_Unveil == null || s_Unveil.Target == null || ((System.Delegate)field.GetValue(Cam.Rig)).Target == s_Unveil.Target) s_Unveil = (System.Action<float>)field.GetValue(Cam.Rig);
            System.Action<float> game = s_Unveil;
            field.SetValue(Cam.Rig, left < 0f ? game : _ => game(left));
            return $"held at {left}";
        }

        /// <summary>What there is to bump into around a place, and how the ground rises around it (metres higher than here, half a metre away, clockwise from the north).</summary>
        public static string Around(float x, float y, float z, float far = 1f)
        {
            var at = new Vector3(x, y, z);
            var s = new StringBuilder($"island {Island.Height(x, z):F2}, asked {y:F2}\n  ground around:");
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = at + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 0.5f;
                s.Append(Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore) ? $"  {hit.point.y - y:+0.00;-0.00} {(hit.normal.y < 0.643f ? "steep " : "")}{hit.collider.name}" : "  nothing");
            }
            s.AppendLine();
            foreach (var c in Physics.OverlapSphere(at + Vector3.up * 0.7f, far, ~0, QueryTriggerInteraction.Ignore)) s.AppendLine($"  {c.name} ({c.GetType().Name}, {(c.transform.root != c.transform ? c.transform.parent.name + " in " + c.transform.root.name : "alone")}) at {c.transform.position:F1}");
            return s.ToString();
        }

        /// <summary>The front door nearest to the player: how far it is open, and whether its leaf can be felt.</summary>
        public static string Leaf()
        {
            Vector3 me = Player.Current.Position;
            Door d = Object.FindObjectsByType<Door>(FindObjectsInactive.Exclude).OrderBy(x => (x.Focus - me).sqrMagnitude).First();
            d.Now(out Vector3 a, out Vector3 b);
            var s = new StringBuilder($"{d.name} ajar {d.Ajar:F2}, open {d.IsOpen}, stands {Peek<bool>(d, "stands")}, speed {Peek<float>(d, "speed"):F1}, from {a:F2} to {b:F2}, player {me:F2}\n");
            foreach (var c in Peek<Collider[]>(d, "solid") ?? new Collider[0]) s.AppendLine($"  {c.name} {c.GetType().Name} on={c.enabled} active={c.gameObject.activeInHierarchy} layer={c.gameObject.layer} static={c.gameObject.isStatic} bounds {c.bounds.min:F2} to {c.bounds.max:F2}");
            return s.ToString();
        }

        /// <summary>What the lessons at the bottom of the screen know and wait for.</summary>
        public static string Lessons()
        {
            object hints = Dig(Hud.Screen, "hints"), line = Dig(Hud.Screen, "hint");
            if (hints == null) return "no lessons";
            var words = new System.Text.StringBuilder();
            foreach (string f in new[] { "played", "quiet", "now", "age", "finished", "dark", "steep", "rising", "riding", "still", "stuck" }) words.Append($"{f} {Dig(hints, f)}, ");
            foreach (string f in new[] { "Busy", "Shown", "taught", "text" }) words.Append($"line.{f} {Dig(line, f)}, ");
            return words + "flags " + string.Join(" ", Progress.Now.flags.Where(f => f.StartsWith("hint_"))) + $"; hour {Clock.Hour:F1}, night {Clock.IsNight}, hints on {Settings.Hints}, at {Player.Current.Position}";
        }

        /// <summary>Walks from one place to another with the stick only and writes down how the body and the view go up and down: "x z x z", run or walk. Then Crossed.</summary>
        public static string Cross(string way, bool sprint = false, float most = 12f)
        {
            float[] f = System.Array.ConvertAll(way.Split(' '), v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
            var g = new GameObject("crosser") { hideFlags = HideFlags.DontSave };
            var c = g.AddComponent<Crosser>();
            c.From = new Vector3(f[0], 0f, f[1]); c.To = new Vector3(f[2], 0f, f[3]); c.Sprint = sprint; c.Most = most;
            s_Crossed = "running";
            return s_Crossed;
        }
        public static string Crossed() => s_Crossed;
        static string s_Crossed = "nothing";

        [DefaultExecutionOrder(20000)]
        sealed class Crosser : MonoBehaviour
        {
            public Vector3 From, To;
            public bool Sprint;
            public float Most;
            float t = -0.8f, lastY, lastEye, lastHead, worstBody, worstEye, worstHead, up, down, top = float.MinValue, low = float.MaxValue, stand;
            readonly System.Text.StringBuilder heights = new System.Text.StringBuilder();
            float next;

            void Start()
            {
                Vector3 d = To - From;
                float y = Island.Height(From.x, From.z);
                if (Physics.Raycast(new Vector3(From.x, y + 3f, From.z), Vector3.down, out RaycastHit hit, 4f, 1, QueryTriggerInteraction.Ignore)) y = Mathf.Max(y, hit.point.y);
                Player.Current.Teleport(new Vector3(From.x, y, From.z), Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                Cam.Rig.Snap();
            }

            void LateUpdate()
            {
                float dt = Time.deltaTime;
                if (dt <= 0f) return;
                t += dt;
                IPlayer me = Player.Current;
                Vector3 at = me.Position, eye = Cam.Rig.Camera.transform.position, left = To - at;
                left.y = 0f;
                float head = me.Head.position.y;
                if (t < 0f) { lastY = at.y; lastEye = eye.y; lastHead = head; return; }
                worstHead = Mathf.Max(worstHead, Mathf.Abs(head - lastHead) / dt);
                lastHead = head;
                float body = Mathf.Abs(at.y - lastY) / dt, lens = Mathf.Abs(eye.y - lastEye) / dt;
                worstBody = Mathf.Max(worstBody, body); worstEye = Mathf.Max(worstEye, lens);
                if (at.y > lastY) up += at.y - lastY; else down += lastY - at.y;
                top = Mathf.Max(top, at.y); low = Mathf.Min(low, at.y);
                stand = new Vector2(me.Velocity.x, me.Velocity.z).magnitude < 0.3f && t > 0.5f ? stand + dt : 0f;
                lastY = at.y; lastEye = eye.y;
                if (t >= next) { heights.Append($"{at.y:F2} "); next += 0.25f; }
                bool there = left.magnitude < 0.5f;
                if (there || t > Most || stand > 1.5f)
                {
                    GameInput.FakeMove = null;
                    GameInput.FakeSprint = false;
                    s_Crossed = $"{(there ? "there" : stand > 1.5f ? "STUCK" : "NOT there")} after {t:F1} s at {at}, {me.State}; from {low:F2} to {top:F2} m, {up:F2} m up and {down:F2} m down in all; fastest up or down: feet {worstBody:F1}, head {worstHead:F1}, lens {worstEye:F1} m/s; heights {heights}";
                    Destroy(gameObject);
                    return;
                }
                float yaw = Cam.Rig.Yaw * Mathf.Deg2Rad;
                Vector3 w = left.normalized;
                GameInput.FakeMove = new Vector2(w.x * Mathf.Cos(yaw) - w.z * Mathf.Sin(yaw), w.x * Mathf.Sin(yaw) + w.z * Mathf.Cos(yaw));
                GameInput.FakeSprint = Sprint;
            }
        }

        /// <summary>Puts the explorer beside the light that runs away, at its last clearing and out of breath, as if another one had been found before.</summary>
        public static string Shy()
        {
            const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var tree = Object.FindAnyObjectByType<GiantTree>();
            var wisps = (System.Array)Dig(tree, "wisps");
            object w = wisps.GetValue(2);
            var places = (Vector3[])Dig(w, "places");
            w.GetType().GetField("place", All).SetValue(w, places.Length - 1);
            w.GetType().GetField("tired", All).SetValue(w, true);
            tree.GetType().GetField("told", All).SetValue(tree, true);
            Vector3 at = places[^1] + new Vector3(-1.3f, 0f, 0f);
            at.y = Island.Height(at.x, at.z);
            Player.Current.Teleport(at, 90f);
            Cam.Rig.Snap();
            return $"beside {places[^1]}";
        }

        /// <summary>Do rays find the land? The body asks the height map, some other parts ask with a ray.</summary>
        public static string Rays(int many = 2000)
        {
            var rnd = new System.Random(5);
            int land = 0, found = 0, other = 0, miss = 0;
            float worst = 0f;
            var lost = new System.Text.StringBuilder();
            for (int i = 0; i < many; i++)
            {
                float x = (float)rnd.NextDouble() * 640f - 320f, z = (float)rnd.NextDouble() * 640f - 320f, h = Island.Height(x, z);
                if (h < 1f) continue;
                land++;
                if (!Physics.Raycast(new Vector3(x, h + 0.5f, z), Vector3.down, out RaycastHit hit, 0.9f, 1, QueryTriggerInteraction.Ignore)) { miss++; if (miss < 6) lost.Append($" ({x:F0}, {h:F0}, {z:F0})"); continue; }
                if (hit.collider is TerrainCollider) { found++; worst = Mathf.Max(worst, Mathf.Abs(hit.point.y - h)); } else other++;
            }
            return $"{land} places on land: a ray finds the land at {found}, something else at {other}, nothing at {miss}{lost}; the collider differs from the height map by {worst:F2} m at most";
        }

        /// <summary>One moment of walking under the magnifier: where the body is after the slide, after getting out of things and after it has found the floor, part by part.
        /// vx, vz: metres a second, dt: seconds for the whole of it, parts: how many steps.</summary>
        public static string Pry(float x, float y, float z, float vx, float vz, float dt = 0.0333f, int parts = 2)
        {
            object motor = Dig(Player.Current, "Motor") ?? Dig(Player.Current, "m_Motor"), body = Dig(motor, "Body");
            var type = body.GetType();
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var slide = type.GetMethod("Slide", all);
            var free = type.GetMethod("Free", all);
            var probe = type.GetMethod("Probe", all);
            var shape = (CapsuleCollider)type.GetField("m_Shape", all).GetValue(body);
            type.GetMethod("Hover", all).Invoke(body, new object[] { 0.4f, false });
            Physics.SyncTransforms();
            Vector3 p = new Vector3(x, y, z), v = new Vector3(vx, 0f, vz);
            var o = new StringBuilder();
            string At(Vector3 q) => $"({q.x:F3}, {q.y:F3}, {q.z:F3})";
            void Touching(string when)
            {
                foreach (Collider c in Physics.OverlapCapsule(p + Vector3.up * 0.64f, p + Vector3.up * 1.26f, 0.24f, 1, QueryTriggerInteraction.Ignore))
                {
                    c.transform.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
                    if (Physics.ComputePenetration(shape, p, Quaternion.identity, c, at, turn, out Vector3 way, out float depth))
                        o.Append($"\n      {when} touching {c.transform.parent?.name}/{c.name}: {depth:F4} m, way out {At(way)}");
                }
            }
            Touching("before");
            for (int i = 0; i < parts; i++)
            {
                object[] a = { p, new Vector3(v.x, 0f, v.z) * (dt / parts), true, v };
                p = (Vector3)slide.Invoke(body, a);
                v = (Vector3)a[3];
                o.Append($"\n   {i}: slid to {At(p)}, v {At(v)}");
                Touching("then");
                object[] b = { p };
                float deep = (float)free.Invoke(body, b);
                p = (Vector3)b[0];
                object[] c = { p, 0.45f, null };
                bool any = (bool)probe.Invoke(body, c);
                float floor = any ? (float)c[2].GetType().GetField("Y").GetValue(c[2]) : float.NaN;
                o.Append($"\n      free by {deep:F4} at {At(p)}, land {Island.Height(p.x, p.z):F3}, floor {floor:F3} on {(any ? (c[2].GetType().GetField("Collider").GetValue(c[2]) as Collider)?.name : "-")}");
                if (any) p.y = floor;
            }
            return o.ToString();
        }

        /// <summary>Runs against fences from random sides, slanting ones most of all, and never jumps: does anybody get to the other side? models: beginnings of mesh names,
        /// near: only those around "x z radius" or "*". Then Fenced.</summary>
        public static string Fences(string models = "fence", int tries = 300, int seed = 1, string near = "*", bool jump = false)
        {
            Fencer.Notes.Clear();
            Fencer.Through = Fencer.Out = Fencer.Done = Fencer.In = Fencer.InOver = Fencer.OutOver = 0;
            var f = new GameObject("Fencer") { hideFlags = HideFlags.DontSave }.AddComponent<Fencer>();
            string[] at = near == "*" ? null : near.Split(' ');
            f.All = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude).Where(m => m.sharedMesh != null && models.Split(',').Any(n => m.sharedMesh.name.StartsWith(n)) && !m.name.StartsWith("col_") && !m.sharedMesh.name.StartsWith("fence_post")
                && (at == null || Vector2.Distance(new Vector2(float.Parse(at[0]), float.Parse(at[1])), new Vector2(m.transform.position.x, m.transform.position.z)) < float.Parse(at[2])))
                .Select(m => m.transform).OrderBy(t => t.position.x).ThenBy(t => t.position.z).ToArray();
            (f.Left, f.Dice, f.Leap) = (tries, new System.Random(seed), jump);
            return $"{f.All.Length} pieces";
        }

        public static string Fenced() => $"{(Fencer.Running ? "busy" : "DONE")}, {Fencer.Done} runs, {Fencer.Through} times through, {Fencer.Out} of them from the way; with a jump {Fencer.InOver} of {Fencer.In} back in, {Fencer.OutOver} of {Fencer.Done - Fencer.In} out\n{string.Join("\n", Fencer.Notes.Take(40))}";

        sealed class Fencer : MonoBehaviour
        {
            public static readonly System.Collections.Generic.List<string> Notes = new System.Collections.Generic.List<string>();
            public static int Through, Out, Done;
            public static bool Running;
            public Transform[] All;
            public int Left;
            public System.Random Dice;
            /// <summary>Jumps a step before the fence. Then it is good to get over, and the notes tell who did not.</summary>
            public bool Leap;
            public static int In, InOver, OutOver;

            System.Collections.IEnumerator Start()
            {
                Running = true;
                float R() => (float)Dice.NextDouble();
                for (int guard = Left * 12; Left > 0 && guard > 0 && All.Length > 0; guard--)
                {
                    Transform piece = All[Dice.Next(All.Length)];
                    Vector3 along = Vector3.ProjectOnPlane(piece.right, Vector3.up).normalized * (R() < 0.5f ? 1f : -1f), across = Vector3.Cross(Vector3.up, along) * (R() < 0.5f ? 1f : -1f);
                    float a = Mathf.Lerp(Leap ? 40f : 6f, 90f, R() * R()) * Mathf.Deg2Rad, speed = Leap ? 2f : 1.1f; // slanting ones most of all
                    Vector3 way = along * Mathf.Cos(a) + across * Mathf.Sin(a), hit = piece.position + along * (R() * 1.6f - 0.8f);
                    Vector3 from = hit - way * Mathf.Min(0.45f / Mathf.Sin(a) + 0.5f, 3.2f);
                    if (Vector3.Dot(hit - from, across) < 0.36f) from = hit - way * 3.2f - across * 0.1f;
                    from.y = Island.Height(from.x, from.z);
                    if (Mathf.Abs(from.y - piece.position.y) > 0.8f || Island.Normal(from.x, from.z, 0.5f).y < 0.8f) continue;
                    if (Crosses(from, hit - across * 0.3f, out _)) continue;
                    GameInput.FakeMove = null;
                    Player.Current.Teleport(from + Vector3.up * 0.05f, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
                    Cam.Rig.Snap();
                    for (int i = 0; i < 5; i++) yield return null;
                    if ((Player.Current.Position - from).magnitude > 0.35f) continue; // something else stands there
                    Left--;
                    Done++;
                    Vector3 last = Player.Current.Position;
                    bool over1 = false, inward = Way(from) > Way(piece.position);
                    float held = 0f;
                    if (Leap && inward) In++;
                    var trace = new StringBuilder();
                    object motor = Dig(Player.Current, "Motor") ?? Dig(Player.Current, "m_Motor");
                    for (float t = 0f; t < speed; t += Time.deltaTime)
                    {
                        trace.Append($"\n      {t:F2} ({last.x:F2}, {last.y:F2}, {last.z:F2}) {Player.Current.State} v ({Player.Current.Velocity.x:F1}, {Player.Current.Velocity.y:F1}, {Player.Current.Velocity.z:F1}), land {Island.Height(last.x, last.z):F2}, floor {Dig(Dig(motor, "Floor"), "Y")} on {(Dig(Dig(motor, "Floor"), "Collider") as Collider)?.name}, depth {Dig(motor, "m_Depth")}");
                        Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * way;
                        GameInput.FakeMove = new Vector2(s.x, s.z);
                        GameInput.FakeSprint = !Leap;
                        GameInput.FakeJump = Leap && held < 0.09f && (held > 0f || Vector3.Dot(hit - last, way) < 0.9f && Player.Current.State == MoveState.Ground);
                        if (GameInput.FakeJump) held += Time.deltaTime;
                        yield return null;
                        GameInput.FakeJump = false;
                        Vector3 now = Player.Current.Position;
                        if (Crosses(last, now, out Transform which))
                        {
                            float over = now.y - which.position.y;
                            {
                                Through++;
                                over1 = true;
                                if (Leap) { if (inward) InOver++; else OutOver++; break; }
                                bool fell = Way(from) < Way(which.position); // from the way over the edge, and not back onto it
                                if (fell) Out++;
                                if (Notes.Count < 60) Notes.Add($"{(fell ? "" : "(from outside) ")}through {which.name} at ({which.position.x:F1}, {which.position.y:F1}, {which.position.z:F1}), slanting {a * Mathf.Rad2Deg:F0}, {over:F2} m above its foot, from ({last.x:F2}, {last.y:F2}, {last.z:F2}) to ({now.x:F2}, {now.y:F2}, {now.z:F2}), started ({from.x:F2}, {from.z:F2}) going {Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg:F1}{string.Join("\n", trace.ToString().Split('\n').TakeLast(9))}");
                            }
                            break;
                        }
                        last = now;
                    }
                    if (Leap && !over1 && Notes.Count < 60) Notes.Add($"{(inward ? "(from outside) " : "")}not over {piece.name} at ({piece.position.x:F1}, {piece.position.y:F1}, {piece.position.z:F1}), {a * Mathf.Rad2Deg:F0} degrees, from ({from.x:F2}, {from.y:F2}, {from.z:F2}) going {Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg:F0}, ends at ({last.x:F2}, {last.y:F2}, {last.z:F2})");
                }
                GameInput.FakeMove = null;
                GameInput.FakeSprint = false;
                Running = false;
                Destroy(gameObject);
            }

            /// <summary>Metres to the middle of the nearest way.</summary>
            static float Way(Vector3 p) => Island.Data.paths.SelectMany(w => w.points).Min(c => new Vector2(c.x - p.x, c.z - p.z).magnitude);

            bool Crosses(Vector3 p, Vector3 q, out Transform which)
            {
                foreach (Transform t in All)
                {
                    if ((t.position - p).sqrMagnitude > 9f) continue;
                    Vector3 a = t.InverseTransformPoint(p), b = t.InverseTransformPoint(q);
                    if (a.z > 0f == b.z > 0f) continue;
                    float x = Mathf.Lerp(a.x, b.x, a.z / (a.z - b.z));
                    if (Mathf.Abs(x) < 1f) { which = t; return true; }
                }
                which = null;
                return false;
            }
        }

        /// <summary>What a ball of that radius meets on its way straight up from a metre above a spot, nearest first. The whale asks this before it lifts somebody.</summary>
        public static string Up(float x, float y, float z, float radius = 0.6f, float far = 14f)
        {
            var from = new Vector3(x, y + 1f, z);
            var hits = Physics.SphereCastAll(from, radius, Vector3.up, far, 1, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).ToArray();
            var all = Physics.OverlapSphere(from, radius, 1, QueryTriggerInteraction.Ignore);
            return $"{hits.Length} hits: {string.Join("; ", hits.Take(6).Select(h => $"{h.collider.transform.root.name}/{h.collider.name} after {h.distance:F2} m"))} | already touching: {string.Join(", ", all.Select(c => c.transform.root.name + "/" + c.name))}";
        }

        /// <summary>Why a snowball is offered here, or why not.</summary>
        public static string Snow()
        {
            var patch = Object.FindAnyObjectByType<SnowPatch>();
            if (patch == null || !Player.Exists) return "no snow patch";
            Vector3 me = Player.Current.Position, at = me + Player.Current.Forward * 0.55f;
            string Under(Vector3 p) => Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 0.9f, 1, QueryTriggerInteraction.Ignore) ? $"{hit.collider.name} of {hit.collider.transform.root.name}, layer {hit.collider.gameObject.layer}" : "nothing";
            return $"offered now {patch.Available}, awake {Dig(patch, "IsAwake")}, still {Dig(patch, "still"):F2}, snow {Dig(patch, "snow")}, asked {Dig(patch, "offered"):F1} s; snowy here {SnowPatch.Snowy(me)}, ahead {SnowPatch.Snowy(at)}; " +
                   $"under the feet {Under(me)}, ahead {Under(at)}; cover {Weather.SnowCover:F2}, {Island.BiomeAt(me)}, {Island.Surface(me.x, me.z)}, {me.y - Island.Height(me.x, me.z):F2} m above the land; the patch is at {patch.transform.position}";
        }

        /// <summary>Everything of one type: where it is.</summary>
        public static string Where(string type, int most = 20)
        {
            var t = System.Type.GetType($"Stillwind.{type}, Game.Stillwind");
            if (t == null) return "no such type";
            var all = Object.FindObjectsByType(t, FindObjectsInactive.Include);
            return $"{all.Length} {type}\n" + string.Join("\n", all.Take(most).Select(o => o is Component c ? $"  {c.name} {c.transform.position:F1} active={c.gameObject.activeInHierarchy}" : o.name));
        }

        /// <summary>What the walker of a villager is up to, whether there is a way to their goal, and a map of the cells round a point.</summary>
        public static string Way(string who, float x = 0f, float z = 0f, int far = 12)
        {
            var v = Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).First(o => o.name.Contains(who));
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object Of(object o, string name) => o.GetType().GetField(name, any)?.GetValue(o) ?? o.GetType().GetProperty(name, any)?.GetValue(o);
            object walk = Of(v, "Walk"), grid = Of(walk, "grid"), stop = Of(walk, "Stop");
            var s = new StringBuilder(v.name);
            foreach (string f in new[] { "Position", "Arrived", "pending", "searching", "returning", "sidestepping", "lastStep", "tries", "retry", "avoid", "sit", "speed", "waypoint", "approach", "seat", "length", "index" }) s.Append($", {f} {Of(walk, f)}");
            s.Append($"\n stop {Of(stop, "Act")} at {Of(stop, "X")}, {Of(stop, "Z")}");
            int Cell(Vector3 p) => (int)grid.GetType().GetMethod("Nearest", any).Invoke(grid, new object[] { p, -1 });
            var cells = (bool[])Of(grid, "cells");
            int width = (int)Of(grid, "width"), west = (int)Of(grid, "west"), south = (int)Of(grid, "south"), from = Cell((Vector3)Of(walk, "Position")), to = Cell((Vector3)Of(walk, "approach"));
            var path = new VillagePath(cells, width);
            var route = new int[4096];
            path.Begin(from, to);
            int n = path.Step(1 << 24, route);
            s.AppendLine($"\n from cell {west + from % width},{south + from / width} to {(to < 0 ? "none" : $"{west + to % width},{south + to / width}")}: {n} steps");
            var on = new System.Collections.Generic.HashSet<int>(route.Take(Mathf.Max(0, n)));
            for (int j = far; j >= -far; j--)
            {
                for (int i = -far * 2; i <= far * 2; i++)
                {
                    int cx = Mathf.RoundToInt(x) + i - west, cz = Mathf.RoundToInt(z) + j - south, c = cx + cz * width;
                    s.Append((uint)cx >= width || c < 0 || c >= cells.Length ? ' ' : c == from ? 'P' : c == to ? 'Z' : on.Contains(c) ? 'o' : cells[c] ? '.' : '#');
                }
                s.Append($"  {Mathf.RoundToInt(z) + j}\n");
            }
            return s.ToString();
        }

        /// <summary>One walk of a villager's day, worked out at once at so many pictures a second, with everything that stops them. The villager in the game stays where they are.</summary>
        public static string Leg(string who, int from, int pictures = 60)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object Of(object o, string name) => o.GetType().GetField(name, any)?.GetValue(o) ?? o.GetType().GetProperty(name, any)?.GetValue(o);
            var v = Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).First(o => o.name.Contains(who));
            var book = VillagerBook.For((Neighbour)Of(v, "Who"));
            var home = (Stop)Of(v, "home");
            var day = book.Day.Select(d => d.Act == Activity.Home ? new Stop(d.Hour, home.X, home.Z, home.Yaw, Activity.Home) : d).ToArray();
            object live = Of(v, "Walk"), grid = Of(live, "grid");
            var type = live.GetType();
            object w = System.Activator.CreateInstance(type, grid, day[from]);
            type.GetField("Self", any).SetValue(w, v.transform);
            Stop to = day[(from + 1) % day.Length];
            type.GetMethod("Go").Invoke(w, new object[] { to });
            var s = new StringBuilder($"{v.name} from {day[from].Act} ({day[from].X}, {day[from].Z}) to {to.Act} ({to.X}, {to.Z}), {pictures} pictures a second\n");
            Vector3 way = Vector3.positiveInfinity;
            string was = "";
            int lines = 0;
            for (float t = 0f; t < 90f && lines < 40; t += 1f / pictures)
            {
                type.GetMethod("Tick").Invoke(w, new object[] { 1f / pictures, book.Pace, null, false });
                type.GetMethod("Search").Invoke(w, new object[] { 100000 });
                var at = (Vector3)Of(w, "Position");
                var next = (Vector3)Of(w, "waypoint");
                bool there = (bool)Of(w, "Arrived");
                string now = there ? "there" : (bool)Of(w, "pending") ? (float)Of(w, "retry") > 0f ? "rests" : "asks again" : (bool)Of(w, "lastStep") ? "last step" : (bool)Of(w, "sidestepping") ? "aside" : "walks";
                if (now != was || (next - way).sqrMagnitude > 0.0001f)
                {
                    var args = new object[] { at, at + Vector3.ClampMagnitude(next - at, 0.1f), false, null };
                    bool shut = (bool)grid.GetType().GetMethod("Blocked").Invoke(null, args);
                    s.AppendLine($"{t,6:F1} s {now,-10} at {at:F2} to {next:F2}, avoids {Of(w, "avoid")}{(shut ? ", in the way " + ((RaycastHit)args[3]).collider.name : "")}, approach {(Vector3)Of(w, "approach"):F2}");
                    was = now; way = next; lines++;
                }
                if (there) break;
            }
            return s.ToString();
        }

        /// <summary>Puts a villager to the place where they are before they go home, although it is late: they set off at once.</summary>
        public static string Out(string who)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            var v = Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).First(o => o.name.Contains(who));
            var t = v.GetType();
            t.GetMethod("Farewell", any).Invoke(v, null);
            t.GetField("inside", any).SetValue(v, false);
            v.gameObject.SetActive(true);
            var day = VillagerBook.For((Neighbour)t.GetProperty("Who", any).GetValue(v)).Day;
            object walk = t.GetField("Walk", any)?.GetValue(v) ?? t.GetProperty("Walk", any).GetValue(v);
            var stop = day[System.Array.FindIndex(day, s => s.Act == Activity.Home) - 1];
            walk.GetType().GetMethod("Put").Invoke(walk, new object[] { stop, true });
            return $"{v.name} at {stop.X}, {stop.Z}";
        }

        /// <summary>One line for everybody: who; hour; what and where the day wants; are they there; how far; how often they gave up; inside; speaking.</summary>
        public static string Stops()
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object Of(object o, string name) => o.GetType().GetField(name, any)?.GetValue(o) ?? o.GetType().GetProperty(name, any)?.GetValue(o);
            return string.Join("\n", Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).Select(v =>
            {
                object walk = Of(v, "Walk");
                var plan = (Stop)v.GetType().GetMethod("Plan", any).Invoke(v, null);
                var p = (Vector3)Of(walk, "Position");
                return $"{v.name};{Clock.Hour:F2};{plan.Act};{plan.X:F1};{plan.Z:F1};{Of(walk, "Arrived")};{new Vector2(p.x - plan.X, p.z - plan.Z).magnitude:F1};{Of(walk, "tries")};{Of(v, "inside")};{p.x:F1};{p.z:F1}";
            }));
        }

        /// <summary>What the explorer's body touches at a spot, and what stops it on the way in a direction, at several heights of the feet.</summary>
        public static string Shove(float x, float y, float z, float dx, float dz, float far = 0.6f)
        {
            var s = new StringBuilder();
            Vector3 way = new Vector3(dx, 0f, dz).normalized;
            for (float up = 0f; up <= 0.41f; up += 0.1f)
            {
                Vector3 feet = new Vector3(x, y + up, z), low = feet + Vector3.up * 0.25f, high = feet + Vector3.up * 1.26f;
                s.Append($"feet {feet.y:F2}: ");
                foreach (var c in Physics.OverlapCapsule(low, high, 0.24f, 1, QueryTriggerInteraction.Ignore)) s.Append($"touches {c.name}, ");
                s.AppendLine(Physics.CapsuleCast(low, high, 0.23f, way, out var hit, far, 1, QueryTriggerInteraction.Ignore)
                    ? $"stopped after {hit.distance:F2} m by {hit.collider.name} at {hit.point:F2}, its side looks to {hit.normal:F2}" : "free");
            }
            return s.ToString();
        }

        /// <summary>Would a villager take this stride? Once with the sweep as it was until 28 December, straight from foot to foot, and once with the present one.</summary>
        public static string Stride(float x, float z, float dx, float dz)
        {
            var grid = System.Type.GetType("Stillwind.VillageGrid, Game.Stillwind");
            Vector3 Ground(float gx, float gz) => (Vector3)grid.GetMethod("Ground").Invoke(null, new object[] { gx, gz });
            Vector3 a = Ground(x, z), b = Ground(x + dx, z + dz), d = b - a;
            bool before = Physics.CapsuleCast(a + Vector3.up * 0.49f, a + Vector3.up * 1.29f, 0.23f, d.normalized, out var hit, d.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var args = new object[] { a, b, false, null };
            return $"{a:F2} to {b:F2}: before {(before ? "blocked by " + hit.collider.name : "free")}, now {((bool)grid.GetMethod("Blocked").Invoke(null, args) ? "blocked" : "free")}";
        }

        /// <summary>A fine map of where a villager can stand: '.' free, otherwise the first letter of what is in the way, and what the letters mean.</summary>
        public static string Room(float x, float z, float half = 3f, float step = 0.2f, float wide = 0.32f)
        {
            var s = new StringBuilder();
            var names = new System.Collections.Generic.Dictionary<string, char>();
            for (float j = half; j >= -half; j -= step)
            {
                for (float i = -half; i <= half; i += step * 0.5f)
                {
                    var p = new Vector3(x + i, Island.Height(x + i, z + j), z + j);
                    var hit = Physics.OverlapCapsule(p + Vector3.up * 0.53f, p + Vector3.up * 1.35f, wide, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    if (hit.Length == 0) { s.Append(Island.Walkable(p.x, p.z) ? '.' : ','); continue; }
                    string n = hit[0].name;
                    if (!names.TryGetValue(n, out char c)) names[n] = c = (char)('A' + names.Count);
                    s.Append(c);
                }
                s.Append($"  {z + j:F1}\n");
            }
            foreach (var kv in names) s.AppendLine($"{kv.Value} = {kv.Key}");
            return s.ToString();
        }

        /// <summary>What is drawn of every home right now: whether it is meant to be seen, and which renderers are on.</summary>
        public static string Homes() => string.Join("\n", Object.FindObjectsByType<Home>(FindObjectsInactive.Include).Select(h =>
        {
            var on = h.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
            return $"  {h.name}: shown={h.Shown}, {on.Count} renderers on of {h.GetComponentsInChildren<Renderer>(true).Length}: " + string.Join(", ", on.Take(8).Select(r => $"{r.name} ({(r is MeshRenderer && r.GetComponent<MeshFilter>()?.sharedMesh is { } m ? m.triangles.Length / 3 : 0)})"));
        }));

        /// <summary>What the people of the island have in mind towards the player.</summary>
        public static string People()
        {
            var s = new StringBuilder();
            foreach (var v in Object.FindObjectsByType<Villager>(FindObjectsInactive.Exclude))
            {
                object speech = Peek<object>(v, "Speech"), rig = Peek<object>(v, "Rig"), act = Peek<object>(v, "activity");
                s.AppendLine($"{v.name} {(v.transform.position - Player.Current.Position).magnitude:F1} m, busy {Peek<bool>(v, "Busy")}, {act.GetType().Name} busy {Peek<bool>(act, "Busy")}, met {Peek<bool>(speech, "Met")}, news {Peek<bool>(speech, "News")}, speaks {Peek<bool>(speech, "Showing")}, gesture {Peek<int>(rig, "m_Gesture")}, greeted {Peek<int>(v, "greeted")} of day {Clock.Day}, again {Peek<float>(v, "again"):F1}, reaction {Peek<float>(v, "reaction"):F1}");
            }
            return s.ToString();
        }

        const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        static StringBuilder s_Trace;
        static object s_Motor, s_Rig;
        static T Peek<T>(object o, string name) => (T)(o.GetType().GetProperty(name, All)?.GetValue(o) ?? o.GetType().GetField(name, All).GetValue(o));

        /// <summary>Writes down every frame of the walk until the next call, which returns it.</summary>
        public static string Trace()
        {
            if (s_Trace != null) { string all = s_Trace.ToString(); s_Trace = null; return all; }
            var actor = Object.FindFirstObjectByType<PlayerActor>();
            s_Motor = typeof(PlayerActor).GetFields(All).Select(f => f.GetValue(actor)).First(o => o != null && o.GetType().Name == "PlayerMotor");
            var view = actor.GetComponentsInChildren<MonoBehaviour>().First(m => m.GetType().Name == "PlayerPresenter");
            s_Rig = view.GetType().GetFields(All).Select(f => f.GetValue(view)).First(o => o != null && o.GetType().Name == "HumanRig");
            s_Trace = new StringBuilder();
            return "writing";
        }

        static Transform s_Hips;
        static int s_HipFrame, s_HipRun;
        static float s_HipY, s_HipSpeed;
        static readonly List<(float jerk, float speed, string text)> s_HipMoves = new List<(float, float, string)>();

        /// <summary>Watches how suddenly the explorer's hips change their speed up or down while the feet are on the ground. HipsSay() tells the worst moments: a body that drops in one frame looks broken.</summary>
        public static string Hips()
        {
            var actor = Object.FindFirstObjectByType<PlayerActor>();
            s_Hips = actor == null ? null : actor.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.ToLowerInvariant().Contains("hips"));
            s_HipMoves.Clear(); s_HipFrame = s_HipRun = 0;
            UnityEditor.EditorApplication.update -= WatchHips;
            if (s_Hips == null) return "no hips found";
            UnityEditor.EditorApplication.update += WatchHips;
            return "watching " + s_Hips.name;
        }

        static void WatchHips()
        {
            if (s_Hips == null || Player.Current == null) { UnityEditor.EditorApplication.update -= WatchHips; return; }
            if (Time.frameCount == s_HipFrame) return;
            var p = Player.Current;
            s_HipRun = Time.frameCount == s_HipFrame + 1 && p.State == MoveState.Ground && Game.Playing ? s_HipRun + 1 : 0; // frames in a row on the ground
            float y = s_Hips.position.y, speed = (y - s_HipY) / Mathf.Max(Time.deltaTime, 1e-4f), jerk = Mathf.Abs(speed - s_HipSpeed);
            if (s_HipRun > 20) s_HipMoves.Add((jerk, Mathf.Abs(speed), $"from {s_HipSpeed,5:F1} to {speed,5:F1} m/s, hips {y - p.Position.y:F2} m over the feet, at {p.Position:F1}, {p.Velocity.magnitude:F1} m/s"));
            if (s_Trace != null)
            {
                float Rig(string name) => Peek<float>(s_Rig, name);
                s_Trace.AppendLine($"{Time.frameCount} x {p.Position.x,6:F2} z {p.Position.z,7:F2} v {p.Velocity.magnitude:F1} | feet {p.Position.y:F3} offset {Peek<float>(s_Motor, "StepOffset") * 100f,5:F1} | hips {y:F3} ({speed,5:F1} m/s) drop {Rig("m_Drop") * 100f,5:F1} melt {Rig("m_DropMelt") * 100f,5:F1} | normal {Peek<Vector3>(Peek<object>(s_Motor, "Floor"), "Normal"):F2}");
            }
            s_HipFrame = Time.frameCount; s_HipY = y; s_HipSpeed = speed;
        }

        public static string HipsSay(int most = 10)
        {
            if (s_HipMoves.Count == 0) return "nothing seen";
            string Of(IEnumerable<float> all) { var a = all.OrderBy(x => x).ToArray(); return string.Join("  ", new[] { 0.5f, 0.95f, 0.99f, 0.999f, 1f }.Select(q => $"{q * 100f:0.#}%: {a[Mathf.Min((int)(q * a.Length), a.Length - 1)]:F2}")); }
            return $"{s_HipMoves.Count} frames on the ground\nspeed up or down (m/s)        {Of(s_HipMoves.Select(m => m.speed))}\nchange of it in a frame (m/s) {Of(s_HipMoves.Select(m => m.jerk))}\n" + string.Join("\n", s_HipMoves.OrderByDescending(m => m.jerk).Take(most).Select(m => "  " + m.text));
        }

        static readonly List<(string name, ProfilerRecorder rec)> s_Recs = new List<(string, ProfilerRecorder)>();
        static int s_Frame; static float s_Time;

        /// <summary>Start(), wait some seconds, then Stop(): average milliseconds per frame of every script and render step.</summary>
        public static string Start()
        {
            Stop();
            foreach (var t in typeof(Interactable).Assembly.GetTypes().Where(t => typeof(MonoBehaviour).IsAssignableFrom(t) && !t.IsAbstract))
                foreach (var m in new[] { "Update", "LateUpdate", "FixedUpdate" })
                    if (t.GetMethod(m, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public) != null) Add($"{t.Name}.{m}() [Invoke]", $"{t.Name}.{m}");
            foreach (var m in new[] { "PlayerLoop", "Main Thread", "Render Thread", "Physics.Simulate", "BehaviourUpdate", "LateBehaviourUpdate", "FixedBehaviourUpdate", "UniversalRenderPipeline.RenderSingleCameraInternal: Main Camera", "Gfx.WaitForPresentOnGfxThread", "GC.Alloc", "GC.Collect", "Animators.Update", "UIR.DrawChain", "UIElementsRuntimeUtility.RepaintPanels" }) Add(m, m);
            s_Frame = Time.frameCount; s_Time = Time.realtimeSinceStartup;
            return $"{s_Recs.Count} recorders";
        }

        static void Add(string marker, string label)
        {
            var r = new ProfilerRecorder(marker, 1, ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached | ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately);
            s_Recs.Add((label, r));
        }

        static readonly Dictionary<string, (double sum, double top, int n)> s_Sum = new Dictionary<string, (double, double, int)>();

        [RuntimeInitializeOnLoadMethod] static void Hook() { UnityEditor.EditorApplication.update -= Tick; UnityEditor.EditorApplication.update += Tick; }
        static int s_Last;
        static void Tick()
        {
            if (s_Recs.Count == 0 || Time.frameCount == s_Last) return;
            s_Last = Time.frameCount;
            foreach (var (name, rec) in s_Recs)
            {
                if (!rec.Valid) continue;
                double v = rec.LastValue * 1e-6;
                s_Sum.TryGetValue(name, out var a);
                s_Sum[name] = (a.sum + v, System.Math.Max(a.top, v), a.n + 1);
            }
        }

        public static string Stop()
        {
            var s = new StringBuilder();
            int frames = Time.frameCount - s_Frame;
            s.AppendLine($"{frames} frames in {Time.realtimeSinceStartup - s_Time:F1} s");
            foreach (var kv in s_Sum.OrderByDescending(k => k.Value.sum).Where(k => k.Value.sum / k.Value.n > 0.004).Take(45)) s.AppendLine($"{kv.Value.sum / kv.Value.n,8:F3} ms, worst {kv.Value.top,7:F2}  {kv.Key}");
            foreach (var (_, rec) in s_Recs) rec.Dispose();
            s_Recs.Clear(); s_Sum.Clear();
            return s.ToString();
        }

        static System.Collections.IEnumerator s_Reach;
        static string s_Reached;
        static int s_Tried;

        /// <summary>From how many sides does the button offer this kind of thing (or person)? Stands in front of each of them at eight sides and two distances. Ask for the answer with Reached().</summary>
        public static string Reach(string kind, float close = 1.1f, float far = 1.7f, float seconds = 0.7f, bool onlyBad = false)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            s_Reached = null;
            s_Tried = 0;
            s_Reach = TryReach(kind.Split(','), close, far, seconds, onlyBad);
            UnityEditor.EditorApplication.update -= Step;
            UnityEditor.EditorApplication.update += Step;
            return "looking";
        }

        /// <summary>The heads of these animals (names with commas) with open and with shut eyes, as pictures name_open.jpg and name_shut.jpg. Tells how the eyes shut.</summary>
        public static string Lids(string folder, string names, int size = 420)
        {
            if (!Application.isPlaying) return "the game isn't running";
            System.IO.Directory.CreateDirectory(folder);
            var text = new StringBuilder();
            var at = new Vector3(0f, 160f, -300f);
            foreach (string name in names.Split(','))
            {
                at.x += 12f; // a destroyed animal still stands there until the end of the frame
                var go = Bank.Spawn(name, at, Quaternion.identity);
                var body = go != null ? go.GetComponentInChildren<SkinnedMeshRenderer>() : null;
                if (body == null) { text.AppendLine(name + ": no such body"); continue; }
                body.updateWhenOffscreen = true;
                Mesh m = body.sharedMesh;
                var paint = body.sharedMaterials;
                Vector3[] v = m.vertices;
                Vector3 eye = Vector3.zero, low = Vector3.one * 9f, high = Vector3.one * -9f; int n = 0;
                bool iris = paint.Any(p => p != null && p.name.StartsWith("iris"));
                for (int i = 0; i < paint.Length; i++)
                    if (paint[i] != null && paint[i].name.StartsWith(iris ? "iris" : "eye_dark"))
                        foreach (int k in m.GetTriangles(i)) if (v[k].x > 0f) { eye += v[k]; n++; low = Vector3.Min(low, v[k]); high = Vector3.Max(high, v[k]); }
                if (n == 0) { text.AppendLine(name + ": no eyes"); UnityEngine.Object.Destroy(go); continue; }
                Matrix4x4 to = body.transform.localToWorldMatrix;
                eye = to.MultiplyPoint3x4(eye / n);
                float r = to.MultiplyVector(high - low).magnitude * 0.5f;
                var middle = new Vector3(at.x, eye.y, eye.z);
                float apart = Mathf.Abs(eye.x - at.x);
                var eyes = new Eyes(body, go.transform, 0f);
                for (int shut = 0; shut < 2; shut++)
                {
                    eyes.Shut = shut == 1;
                    eyes.Step(0.01f);
                    Shots.One($"{folder}/{name}_{(shut == 1 ? "shut" : "open")}.jpg", middle + new Vector3(0.55f, 0.18f, 1f).normalized * (apart + r) * 9f, Vector3.Lerp(middle, eye, 0.4f), 30f, size, size);
                }
                text.AppendLine($"{name}: eye radius {r:0.0000} m, {(body.sharedMesh != m ? "a line" : "painted over")}, up in the mesh is {body.transform.InverseTransformDirection(Vector3.up):0.00}");
                UnityEngine.Object.Destroy(go);
            }
            return text.ToString();
        }

        public static string Reached() => s_Reached != null ? $"{s_Tried} tried\n{s_Reached}" : $"still looking, {s_Tried} so far";

        /// <summary>Pets the nearest animal of a kind and compares the hand with the coat below it, four times a second. Reached tells the result.</summary>
        public static string Fur(string kind)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            var pet = ((System.Collections.IEnumerable)Dig(WildlifeSystem.Current, "Animals")).Cast<object>().OfType<Companionable>().Where(p => p.Exists && p.Object.name == kind)
                .OrderBy(p => (p.Object.transform.position - Player.Current.Position).sqrMagnitude).FirstOrDefault();
            if (pet == null) return "no such animal";
            s_Reached = null;
            s_Reach = Stroking(pet);
            UnityEditor.EditorApplication.update -= Step;
            UnityEditor.EditorApplication.update += Step;
            return "petting " + kind;
        }

        static System.Collections.IEnumerator Stroking(Companionable pet)
        {
            Transform t = pet.Object.transform;
            for (int tries = 0; tries < 12; tries++)
            {
                Vector3 side = t.position + t.right * 0.95f;
                Player.Current.Teleport(new Vector3(side.x, Island.Height(side.x, side.z) + 0.03f, side.z), t.eulerAngles.y - 90f);
                for (float end = Time.time + 0.8f; Time.time < end;) yield return null;
                if (pet.Welcomes && (t.position - Player.Current.Position).magnitude < 1.3f) break; // it walks about
            }
            var spot = pet.Object.GetComponentInChildren<PetSpot>();
            var text = new StringBuilder($"{pet.Object.name}, scale {Dig(pet, "Scale")}, welcomes {pet.Welcomes}\n");
            spot.Interact(Player.Current);
            var rig = (HumanRig)Dig(Dig(Player.Current, "m_Show"), "Rig");
            object hands = Dig(Player.Current, "m_Hands");
            for (float end = Time.time + 4.6f, next = Time.time + 0.3f; Time.time < end;)
            {
                yield return null;
                if (Time.time < next) continue;
                next += 0.25f;
                var points = new System.Collections.Generic.List<Vector3>();
                foreach (var skin in pet.Object.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = new Mesh();
                    skin.BakeMesh(mesh, true);
                    points.AddRange(mesh.vertices.Select(v => skin.transform.TransformPoint(v)));
                    Object.DestroyImmediate(mesh);
                }
                float Coat(Vector3 at) { float top = -9f; foreach (var q in points) if (new Vector2(q.x - at.x, q.z - at.z).sqrMagnitude < 0.045f * 0.045f) top = Mathf.Max(top, q.y); return top; }
                object body = Dig(pet, "Rig");
                Vector3 head = (Vector3)Dig(body, "HeadAt"), chest = (Vector3)Dig(body, "ChestAt"), fur = pet.Fur, palm = rig.Palm((int)Dig(hands, "m_Hand"));
                Vector3 line = chest - head; line.y = 0f;
                float s = Vector3.Dot(new Vector3(fur.x - head.x, 0f, fur.z - head.z), line.normalized) / Mathf.Max(line.magnitude, 0.01f);
                float middle = Mathf.Lerp(head.y, chest.y, s);
                Vector3 off = palm - fur; float up = off.y; off.y = 0f;
                text.AppendLine($"at {s:F2} of the way ({(fur - Player.Current.Position).magnitude:F2} m away): asked for {fur.y - Coat(fur):F2} above the coat; the palm is {palm.y - Coat(palm):F2} above the coat, {off.magnitude:F2} beside and {up:F2} above the wished place");
            }
            s_Reached = text.ToString();
        }

        /// <summary>Uses the nearest thing of a kind and writes down some of its private values, and what the hands do. fields: "stage,laid".</summary>
        public static string Log(string kind, string fields, float seconds = 3f, float every = 0.15f)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            var it = Interactable.All.Where(i => i != null && i.GetType().Name == kind).OrderBy(i => (i.Focus - Player.Current.Position).sqrMagnitude).FirstOrDefault();
            if (it == null) return "nothing of that kind";
            s_Reached = null;
            s_Reach = Logging(it, fields.Split(','), seconds, every);
            UnityEditor.EditorApplication.update -= Step;
            UnityEditor.EditorApplication.update += Step;
            it.Interact(Player.Current);
            return "watching " + it.name;
        }

        static System.Collections.IEnumerator Logging(Interactable it, string[] fields, float seconds, float every)
        {
            var text = new StringBuilder();
            var me = (Component)Player.Current;
            object hands = Dig(me, "m_Hands");
            for (float t0 = Time.time, next = t0; Time.time < t0 + seconds;)
            {
                if (Time.time < next) { yield return null; continue; }
                next += every;
                text.Append($"{Time.time - t0:F2} s:");
                foreach (string f in fields) text.Append($" {f} {Dig(it, f)}");
                Vector3 v = Player.Current.Velocity;
                text.AppendLine($" | speed {new Vector2(v.x, v.z).magnitude:F2}, away {Vector3.Distance(Player.Current.Position, it.transform.position):F2}, reaching {Dig(hands, "Reaching")}, stroke {Dig(hands, "m_StrokeLeft"):F1}, brush {Dig(hands, "m_Paints"):F2}, hand {Dig(hands, "m_Hand")}");
                yield return null;
            }
            s_Reached = text.ToString();
        }

        static void Step()
        {
            if (Application.isPlaying && s_Reach != null && s_Reach.MoveNext()) return;
            s_Reach = null;
            UnityEditor.EditorApplication.update -= Step;
        }

        static System.Collections.IEnumerator TryReach(string[] kinds, float close, float far, float seconds, bool onlyBad)
        {
            var text = new System.Text.StringBuilder();
            int right = 0, all = 0;
            foreach (var it in Interactable.All.Where(i => i != null && i.Available && (kinds[0] == "*" || System.Array.IndexOf(kinds, i.GetType().Name) >= 0)).OrderBy(i => i.GetType().Name + i.Prompt).ToList())
            {
                if (it == null) continue;
                int good = 0, asked = 0;
                s_Tried++;
                var others = new System.Collections.Generic.Dictionary<string, int>();
                foreach (float away in close == far ? new[] { close } : new[] { close, far })
                    for (int side = 0; side < 8; side++)
                    {
                        Vector3 f = it.Focus, way = Quaternion.Euler(0f, side * 45f, 0f) * Vector3.forward, at = f + way * away;
                        if (!Physics.Raycast(new Vector3(at.x, f.y + 0.9f, at.z), Vector3.down, out RaycastHit hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                        if (hit.normal.y < 0.7f || f.y - hit.point.y < -0.6f || f.y - hit.point.y > 2.4f || Physics.CheckCapsule(hit.point + Vector3.up * 0.45f, hit.point + Vector3.up * 1.2f, 0.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                        Player.Current.Teleport(hit.point + Vector3.up * 0.03f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg + (side % 2 == 0 ? 12f : -12f)); // nobody looks exactly at the middle
                        Cam.Rig?.Snap();
                        float until = Time.time + seconds;
                        while (Time.time < until) yield return null;
                        if (it == null) break;
                        if (!it.Available) continue;
                        asked++;
                        all++;
                        var got = Interactor.Target;
                        if (got == it) { good++; right++; continue; }
                        string name = got == null ? $"nothing ({Game.Mode}, {Player.Current.State}, holds {(HandItem.Current != null ? HandItem.Current.name : "nothing")}{(HandItem.Aiming ? ", aims" : "")}, {Vector3.Distance(Player.Current.Position, hit.point):F1} m away)" : got.GetType().Name + " \"" + got.Prompt + "\"";
                        others[name + $" from {side * 45}\u00b0 {away:F1} m"] = 1;
                    }
                if (it == null || onlyBad && good >= 2) continue;
                Vector3 spot = it.Focus;
                text.AppendLine($"{it.GetType().Name} \"{it.Prompt}\" at ({spot.x:F1}, {spot.y:F1}, {spot.z:F1}): {good} of {asked}{(others.Count > 0 ? ", else " + string.Join(", ", others.Keys) : "")}");
            }
            s_Reached = $"{right} of {all} places offer the thing in front\n{(text.Length > 0 ? text.ToString() : "none of them")}";
        }

        /// <summary>What the body thinks: its pose, what is under it, and where each foot stands or wants to go.</summary>
        public static string Feet()
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object actor = Player.Current, show = Dig(actor, "m_Show"), motor = Dig(actor, "m_Motor"), rig = Dig(show, "m_Rig");
            if (rig == null) return "no body";
            var s = new StringBuilder($"motor {Dig(motor, "State")}, sliding {Dig(motor, "Sliding")}, grip {Dig(motor, "m_Grip"):F2}, floor {Dig(Dig(motor, "Floor"), "Normal")}; body {Dig(rig, "State")}, grounded {Dig(rig, "Grounded")}\n");
            Vector3 me = Player.Current.Position;
            foreach (object f in (System.Array)Dig(rig, "m_Foot"))
            {
                foreach (string part in new[] { "Down", "U", "Left", "Roll", "Yaw", "Normal", "GoalNormal" }) s.Append($"{part} {f.GetType().GetField(part, any).GetValue(f):F2}, ");
                foreach (string part in new[] { "Ground", "Goal", "Lift" }) s.Append($"{part} {(Vector3)f.GetType().GetField(part, any).GetValue(f) - me:F2} ");
                s.Append('\n');
            }
            return s.ToString();
        }

        static object Dig(object o, string name)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            for (var t = o?.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, any);
                if (f != null) return f.GetValue(o);
                var q = t.GetProperty(name, any);
                if (q != null) return q.GetValue(o);
            }
            return null;
        }
    }
}
