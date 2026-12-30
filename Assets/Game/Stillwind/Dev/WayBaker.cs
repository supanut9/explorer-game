using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Works out what the red arrow shows. It walks backwards from each of the places in Ways.Names over the whole island, one metre at a time, over everything that
    /// the robots' Wayfinder can walk on, and writes down for every four metres how far one can go straight on without leaving the best way. Swimming is allowed,
    /// but it has to be worth it. Takes about ten seconds, only in play mode, where all solid things are there. The answer is for the river as it is now, dry or full.</summary>
    public static class WayBaker
    {
        const int Side = Wayfinder.Side, N = Side * Side;
        const float Nothing = Wayfinder.Nothing, Swim = 4f, Dive = 40f, Meadow = 0.6f, Wild = 1.6f, Edge = 1.1f, Close = 0.35f, Hop = 9f; // beside the path below and up on the mountain; right beside a wall or a drop, one metre further, a jump over a fence
        const int Ahead = 56; // metres along the way
        static readonly int[] s_X = { 1, 1, 0, -1, -1, -1, 0, 1 }, s_Z = { 0, 1, 1, 1, 0, -1, -1, -1 };

        public static byte[] Bake(string[] places, out string report)
        {
            Physics.SyncTransforms();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var find = new Wayfinder { Decks = true };
            var level = new float[N];   // the water, or Nothing on dry land
            var wall = new byte[N];     // 2: a wall, a trunk or a drop is right beside it, 1: a metre further
            byte[] known = new byte[N], open = new byte[N];
            var hops = new Dictionary<long, bool>();
            for (int c = 0; c < N; c++)
            {
                level[c] = Nothing;
                if (Out(c)) continue;
                float x = c % Side - Side / 2 + 0.5f, z = c / Side - Side / 2 + 0.5f;
                if (find.Floor(c) > Nothing) continue;
                float wet = Island.WaterLevel(x, z, out _);
                if (Island.Height(x, z) < wet - 0.4f && PlayerBody.Fits(Swims(c, wet))) level[c] = wet;
            }
            for (int c = 0; c < N; c++)
                if (!Out(c) && find.Floor(c) > Nothing) for (int k = 0; k < 8; k++) { int n = c + s_X[k] + s_Z[k] * Side; if (!Out(n) && find.Floor(n) <= Nothing && level[n] <= Nothing) wall[c] = 2; }
            for (int c = 0; c < N; c++)
                if (!Out(c) && wall[c] == 0) for (int k = 0; k < 8; k++) if (wall[c + s_X[k] + s_Z[k] * Side] == 2) wall[c] = 1;

            bool Goes(int c, int k)
            {
                byte bit = (byte)(1 << k);
                if ((known[c] & bit) != 0) return (open[c] & bit) != 0;
                known[c] |= bit;
                int n = c + s_X[k] + s_Z[k] * Side;
                bool a = level[c] > Nothing, b = level[n] > Nothing, yes;
                float from = a ? level[c] : find.Floor(c), to = b ? level[n] : find.Floor(n);
                if (from <= Nothing || to <= Nothing) yes = false;
                else if (!a && !b) yes = find.Passes(c, n, (k & 1) == 0 ? 1f : 1.4142f);
                else if (a && b) yes = Mathf.Abs(to - from) < 0.6f && Wayfinder.Clear(Swims(c, from), Swims(n, to));
                else if (a) yes = to - from < 0.4f && Wayfinder.Clear(Swims(c, from), Stands(n, to));
                else yes = from - to < 1.6f && Wayfinder.Clear(Stands(c, from), Stands(n, from));
                if (yes) open[c] |= bit;
                return yes;
            }

            // over a fence, two or three metres from cell to cell
            bool Hops(int a, int b)
            {
                float from = find.Floor(a), to = find.Floor(b);
                if (from <= Nothing || to <= Nothing || Mathf.Abs(to - from) > 0.6f) return false;
                long key = (long)a * N + b;
                if (hops.TryGetValue(key, out bool yes)) return yes;
                Vector3 high = Vector3.up * Wayfinder.Leap;
                return hops[key] = Wayfinder.Clear(Stands(a, from) + high, Stands(b, to) + high);
            }

            // the drawn paths, also where snow lies on them
            var paved = new bool[N];
            foreach (var path in Island.Data.paths)
                for (int i = 0; i + 1 < path.points.Count; i++)
                {
                    Vector2 a = new Vector2(path.points[i].x, path.points[i].z), b = new Vector2(path.points[i + 1].x, path.points[i + 1].z);
                    float half = path.width * 0.5f + 0.35f;
                    for (float t = 0f; t <= 1f; t += 0.4f / Mathf.Max((b - a).magnitude, 0.4f))
                    {
                        Vector2 m = Vector2.Lerp(a, b, t);
                        for (int dz = -2; dz <= 2; dz++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int c = At(m.x + dx, m.y + dz);
                            if (c >= 0 && new Vector2(c % Side - Side / 2 + 0.5f - m.x, c / Side - Side / 2 + 0.5f - m.y).sqrMagnitude < half * half) paved[c] = true;
                        }
                    }
                }

            float Cost(int c, int k)
            {
                int n = c + s_X[k] + s_Z[k] * Side;
                float far = (k & 1) == 0 ? 1f : 1.4142f;
                bool a = level[c] > Nothing, b = level[n] > Nothing;
                if (b) return far * Swim + (a ? 0f : Dive);
                if (a) return far * Swim;
                float steep = Mathf.Abs(find.Floor(n) - find.Floor(c)) / far;
                GroundKind on = Island.Surface(n % Side - Side / 2 + 0.5f, n / Side - Side / 2 + 0.5f);
                // Down in the meadows a short cut is a pleasure. On the mountain, and at night, whoever leaves the path stands among firs or before a cliff.
                float wild = on == GroundKind.Dirt || paved[n] ? 0f : Mathf.Lerp(Meadow, Wild, Mathf.InverseLerp(36f, 52f, find.Floor(n)));
                return far * (1f + 1.3f * steep + 3f * steep * steep + 12f * Mathf.Max(0f, steep - 0.7f) + wild + (wall[n] == 2 ? Edge : wall[n] == 1 ? Close : 0f));
            }

            const int M = Ways.Cells;
            var all = new byte[Ways.Set];
            var cost = new float[N];
            var next = new int[N];
            var way = new int[Ahead + 1];
            var text = new System.Text.StringBuilder();
            for (int p = 0; p < Ways.Places; p++)
            {
                Vector3 goal = Island.Place(places[p]);
                for (int c = 0; c < N; c++) { cost[c] = float.MaxValue; next[c] = -1; }
                var heap = new Heap();
                for (int dz = -9; dz <= 9; dz++)
                for (int dx = -9; dx <= 9; dx++)
                {
                    int c = At(goal.x + dx, goal.z + dz);
                    if (dx * dx + dz * dz > 81 || c < 0 || find.Floor(c) <= Nothing || Mathf.Abs(find.Floor(c) - Mathf.Max(goal.y, Island.Height(goal))) > 3.5f) continue;
                    cost[c] = Mathf.Sqrt(dx * dx + dz * dz);
                    heap.Push(cost[c], c);
                }
                int reached = 0;
                while (heap.Count > 0)
                {
                    var (rank, c) = heap.Pop();
                    if (rank > cost[c]) continue;
                    reached++;
                    for (int k = 0; k < 8; k++)
                    {
                        int n = c + s_X[k] + s_Z[k] * Side, back = (k + 4) % 8;
                        if (Out(n)) continue;
                        if (find.Floor(n) > Nothing || level[n] > Nothing)
                        {
                            float sum = rank + Cost(n, back);
                            if (sum >= cost[n]) continue;
                            if (Goes(n, back))
                            {
                                cost[n] = sum;
                                next[n] = c;
                                heap.Push(sum, n);
                                continue;
                            }
                        }
                        if (find.Floor(c) <= Nothing) continue;
                        for (int over = 2, m = n; over <= 3; over++)
                        {
                            m += s_X[k] + s_Z[k] * Side;
                            if (Out(m)) break;
                            float jump = rank + Hop + over * 1.4f;
                            if (jump >= cost[m] || !Hops(m, c)) continue;
                            cost[m] = jump;
                            next[m] = c;
                            heap.Push(jump, m);
                        }
                    }
                }

                // the way in a straight line, metre by metre: is it open, and is it about as good as the best one?
                bool Straight(int a, int b)
                {
                    int x = a % Side, z = a / Side, tx = b % Side, tz = b / Side, steps = Mathf.Max(Mathf.Abs(tx - x), Mathf.Abs(tz - z)), c = a;
                    float sum = 0f, best = cost[a] - cost[b];
                    int On(int s) => Mathf.RoundToInt(Mathf.Lerp(z, tz, (float)s / steps)) * Side + Mathf.RoundToInt(Mathf.Lerp(x, tx, (float)s / steps));
                    for (int s = 1; s <= steps; s++)
                    {
                        int n = On(s), dx = n % Side - c % Side, dz = n / Side - c / Side, k;
                        for (k = 0; k < 8; k++) if (s_X[k] == dx && s_Z[k] == dz) break;
                        if (k < 8 && Goes(c, k)) sum += Cost(c, k);
                        else if (s + 1 <= steps && Hops(c, On(s + 1))) { n = On(++s); sum += Hop + 2.8f; }
                        else if (s + 2 <= steps && Hops(c, On(s + 2))) { n = On(s += 2); sum += Hop + 4.2f; }
                        else return false;
                        if (sum > best * 1.12f + 2f) return false;
                        c = n;
                    }
                    return true;
                }

                // whoever stands anywhere in these four metres gets there as well, and does not step off the pier
                bool Everybody(int i, int j, int start, int aim)
                {
                    for (int q = 0; q < 16; q++)
                    {
                        int c = (j * 4 + q / 4) * Side + i * 4 + q % 4;
                        if (c != start && !Out(c) && cost[c] != float.MaxValue && Mathf.Abs(cost[c] - cost[start]) < 9f && !Straight(c, aim)) return false;
                    }
                    return true;
                }

                Vector2 Spot(int c) => next[c] < 0 ? new Vector2(goal.x, goal.z) : new Vector2(c % Side - Side / 2 + 0.5f, c / Side - Side / 2 + 0.5f);
                Vector2[] to = new Vector2[M * M], later = new Vector2[M * M]; // the aim, and a place far down the same way
                var left = new float[M * M];
                var done = new bool[M * M];
                var line = new Queue<int>();
                for (int j = 0; j < M; j++)
                for (int i = 0; i < M; i++)
                {
                    int start = -1;
                    float least = float.MaxValue;
                    for (int q = 0; q < 16; q++)
                    {
                        int x = i * 4 + q % 4, z = j * 4 + q / 4, c = z * Side + x;
                        if (Out(c) || cost[c] == float.MaxValue) continue;
                        float off = (x - i * 4 - 1.5f) * (x - i * 4 - 1.5f) + (z - j * 4 - 1.5f) * (z - j * 4 - 1.5f);
                        if (find.Floor(c) > Island.Height(x - Side / 2 + 0.5f, z - Side / 2 + 0.5f) + 0.6f) off -= 20f; // on a pier or a bridge it matters most
                        if (off < least) { least = off; start = c; }
                    }
                    if (start < 0) continue;
                    int n = 0;
                    for (int c = start; c >= 0 && n <= Ahead; c = next[c]) way[n++] = c;
                    int last = n - 1, aim = Mathf.Min(8, last); // never nearer than this, or the arrow would turn in circles above one spot
                    bool Beside(int c) => Mathf.Abs(c % Side - i * 4 - 1.5f) + Mathf.Abs(c / Side - j * 4 - 1.5f) < 7f;
                    while (aim < last && Beside(way[aim])) aim++; // nor right behind a bend
                    for (int s = last; s > 8; s -= s > 24 ? 6 : s > 10 ? 3 : 1) if (s > aim && Straight(start, way[s]) && Everybody(i, j, start, way[s])) { aim = s; break; }
                    to[j * M + i] = Spot(way[aim]);
                    later[j * M + i] = Spot(way[Mathf.Max(aim, Mathf.Min(24, last))]);
                    left[j * M + i] = cost[start];
                    done[j * M + i] = true;
                    line.Enqueue(j * M + i);
                }
                int straight = line.Count;
                // on a roof, a rock or far out at sea: what is right for the nearest place where one can walk
                while (line.Count > 0)
                {
                    int c = line.Dequeue(), i = c % M, j = c / M;
                    for (int k = 0; k < 8; k++)
                    {
                        int x = i + s_X[k], z = j + s_Z[k];
                        if (x < 0 || z < 0 || x >= M || z >= M || done[z * M + x]) continue;
                        done[z * M + x] = true;
                        to[z * M + x] = to[c];
                        later[z * M + x] = later[c];
                        left[z * M + x] = left[c];
                        line.Enqueue(z * M + x);
                    }
                }
                int turned = Untangle(to, later, left, done, new Vector2(goal.x, goal.z));
                for (int c = 0; c < M * M; c++)
                {
                    int k = (p * M * M + c) * 2;
                    Vector2 d = to[c] - new Vector2((c % M + 0.5f) * Ways.Cell - Ways.Half, (c / M + 0.5f) * Ways.Cell - Ways.Half);
                    float most = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
                    if (most > 63f) d *= 63f / most;
                    all[k] = (byte)(done[c] ? (sbyte)Mathf.RoundToInt(d.x * 2f) : Ways.Unknown);
                    all[k + 1] = (byte)(done[c] ? (sbyte)Mathf.RoundToInt(d.y * 2f) : Ways.Unknown);
                }
                text.Append($"{places[p]}: {reached} metres reached, {straight} cells, from {turned} one goes in circles; ");
            }
            report = $"{text}{watch.Elapsed.TotalSeconds:F0} s";
            return all;
        }

        /// <summary>Follows the arrows from every metre of the island. Where they lead round and round, because squares send each other back, they look one step
        /// further, and when that does not help, all of them point to one spot further down the way. Returns from how many metres one still goes in circles.</summary>
        static int Untangle(Vector2[] to, Vector2[] later, float[] left, bool[] done, Vector2 goal)
        {
            const int M = Ways.Cells;
            int Of(Vector2 q) => Mathf.Clamp((int)((q.y + Ways.Half) / Ways.Cell), 0, M - 1) * M + Mathf.Clamp((int)((q.x + Ways.Half) / Ways.Cell), 0, M - 1);
            const int Fine = Side * 4; // whoever comes to the same quarter of a metre goes the same way from there. A whole metre was too coarse for that
            int Spot(Vector2 q) => Mathf.Clamp((int)((q.y + Ways.Half) * 4f), 0, Fine - 1) * Fine + Mathf.Clamp((int)((q.x + Ways.Half) * 4f), 0, Fine - 1);
            var seen = new int[M * M];
            List<int> trail = new List<int>(), spots = new List<int>();
            int lost = 0;
            for (int round = 0; round < 24; round++)
            {
                lost = 0;
                var good = new bool[Fine * Fine]; // from here one arrives
                var bad = new HashSet<int>();
                for (int start = 0; start < N; start++)
                {
                    var at = new Vector2(start % Side + 0.5f - Ways.Half, start / Side + 0.5f - Ways.Half);
                    if (!done[Of(at)]) continue;
                    trail.Clear();
                    spots.Clear();
                    bool arrives = false;
                    for (int n = 0; n < 1500; n++)
                    {
                        int c = Of(at), spot = Spot(at);
                        if ((goal - at).sqrMagnitude < 24f * 24f || good[spot]) { arrives = true; break; }
                        trail.Add(c);
                        spots.Add(spot);
                        if (++seen[c] > 14) break;
                        Vector2 way = to[c] - at;
                        if (way.sqrMagnitude < 0.09f) { seen[c] = 100; break; }
                        at += way.normalized * Mathf.Min(1.5f, way.magnitude);
                    }
                    if (arrives) foreach (int q in spots) good[q] = true;
                    else { lost++; foreach (int c in trail) if (seen[c] > 7) bad.Add(c); }
                    foreach (int c in trail) seen[c] = 0;
                }
                if (lost == 0 || round == 23) break;
                if (round < 8)
                {
                    var further = new Dictionary<int, Vector2>();
                    foreach (int c in bad)
                    {
                        Vector2 on = to[Of(to[c])];
                        further[c] = Of(on) == c ? later[c] : on; // two that send each other back would end up pointing at their own feet
                    }
                    foreach (var f in further) to[f.Key] = f.Value;
                    continue;
                }
                // A gully, for example: its floor and its rim lie in the same square and need different arrows. One spot for all of them leads out of it.
                var group = new List<int>();
                while (bad.Count > 0)
                {
                    group.Clear();
                    foreach (int c in bad) { group.Add(c); break; }
                    bad.Remove(group[0]);
                    int best = group[0];
                    for (int g = 0; g < group.Count; g++)
                    {
                        if (left[group[g]] < left[best]) best = group[g];
                        for (int z = -2; z <= 2; z++) for (int x = -2; x <= 2; x++) if (bad.Remove(group[g] + z * M + x)) group.Add(group[g] + z * M + x);
                    }
                    foreach (int c in group) to[c] = later[best];
                }
            }
            return lost;
        }

        static Vector3 Stands(int c, float y) => new Vector3(c % Side - Side / 2 + 0.5f, y, c / Side - Side / 2 + 0.5f);
        static Vector3 Swims(int c, float wet)
        {
            var p = Stands(c, 0f);
            p.y = Mathf.Max(wet - 1.1f, Island.Height(p.x, p.z));
            return p;
        }

        static bool Out(int c) { int i = c % Side, j = c / Side; return i < 1 || j < 1 || i > Side - 2 || j > Side - 2; }
        static int At(float x, float z)
        {
            int c = Mathf.FloorToInt(z + Side / 2) * Side + Mathf.FloorToInt(x + Side / 2);
            return c < 0 || c >= N || Out(c) ? -1 : c;
        }

        sealed class Heap
        {
            readonly List<(float rank, int cell)> all = new List<(float, int)>();
            public int Count => all.Count;

            public void Push(float rank, int cell)
            {
                all.Add((rank, cell));
                for (int i = all.Count - 1; i > 0;)
                {
                    int up = (i - 1) / 2;
                    if (all[up].rank <= all[i].rank) break;
                    (all[up], all[i]) = (all[i], all[up]);
                    i = up;
                }
            }

            public (float rank, int cell) Pop()
            {
                var top = all[0];
                int last = all.Count - 1;
                all[0] = all[last];
                all.RemoveAt(last);
                for (int i = 0;;)
                {
                    int l = 2 * i + 1, r = l + 1, s = i;
                    if (l < last && all[l].rank < all[s].rank) s = l;
                    if (r < last && all[r].rank < all[s].rank) s = r;
                    if (s == i) return top;
                    (all[s], all[i]) = (all[i], all[s]);
                    i = s;
                }
            }
        }
    }
}
