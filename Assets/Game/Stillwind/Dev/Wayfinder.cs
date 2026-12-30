using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Finds a way that a person could walk: over ground, bridges, decks and stairs, around walls, trunks and water. It feels the same
    /// solid things as the player's body, so a way that it finds is really there. Only for the robot player: it takes many milliseconds.</summary>
    internal sealed class Wayfinder
    {
        internal const int Side = 768;   // cells of one metre, the whole island
        const float Half = Side * 0.5f;
        const float Above = 5f;          // decks and bridges are looked for up to this height over the land
        internal const float Nothing = -1000f; // nobody can stand here
        const int Solid = 1;
        /// <summary>What is not higher than this one can jump over: every fence of the island, but no wall.</summary>
        internal const float Leap = 1.05f;

        static readonly int[] s_X = { 1, 1, 0, -1, -1, -1, 0, 1 }, s_Z = { 0, 1, 1, 1, 0, -1, -1, -1 };

        readonly float[] floor = new float[Side * Side], dear = new float[Side * Side], best = new float[Side * Side];
        readonly int[] from = new int[Side * Side], round = new int[Side * Side];
        readonly RaycastHit[] hits = new RaycastHit[12];
        readonly List<(float rank, int cell)> heap = new List<(float, int)>();
        int rounds;

        /// <summary>Where a bridge leads over a place where one could stand as well, the bridge counts.</summary>
        internal bool Decks;

        /// <summary>Cells looked at by the last search.</summary>
        public int Looked { get; private set; }

        public Wayfinder() { for (int i = 0; i < floor.Length; i++) { floor[i] = float.NaN; dear[i] = 1f; } }

        static int Cell(float x, float z)
        {
            int i = Mathf.FloorToInt(x + Half), j = Mathf.FloorToInt(z + Half);
            return i < 1 || j < 1 || i > Side - 2 || j > Side - 2 ? -1 : j * Side + i;
        }

        Vector3 Spot(int c) => new Vector3(c % Side - Half + 0.5f, Floor(c), c / Side - Half + 0.5f);

        /// <summary>Somebody got stuck here: try another way next time.</summary>
        public void Avoid(Vector3 at)
        {
            for (int k = -1; k < 8; k++)
            {
                int c = Cell(at.x + (k < 0 ? 0 : s_X[k]), at.z + (k < 0 ? 0 : s_Z[k]));
                if (c >= 0) dear[c] += k < 0 ? 25f : 8f;
            }
        }

        /// <summary>Forgets what stood where. For after something big has moved.</summary>
        public void Forget() { for (int i = 0; i < floor.Length; i++) floor[i] = float.NaN; }

        // The lowest place in this cell where a person can stand with a dry head.
        internal float Floor(int c)
        {
            if (!float.IsNaN(floor[c])) return floor[c];
            float x = c % Side - Half + 0.5f, z = c / Side - Half + 0.5f, land = Island.Height(x, z), wet = Island.WaterLevel(x, z, out _), y = Nothing;
            if (Decks && OnDeck(x, z, Mathf.Max(land, wet), ref y)) return floor[c] = y;
            if (land > wet - 0.45f && Island.Normal(x, z, 0.5f).y > 0.76f && PlayerBody.Fits(new Vector3(x, land, z)) && !Physics.Raycast(new Vector3(x, land + 1.4f, z), Vector3.down, 1.05f, Solid, QueryTriggerInteraction.Ignore)) y = land;
            else
            {
                int n = Physics.RaycastNonAlloc(new Vector3(x, Mathf.Max(land, wet) + Above, z), Vector3.down, hits, Above + 3f, Solid, QueryTriggerInteraction.Ignore);
                float low = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    float h = hits[i].point.y;
                    if (h < low && h > land - 0.1f && h > wet - 0.45f && hits[i].normal.y > PlayerBody.Flattest && PlayerBody.Fits(new Vector3(x, h, z))) low = h;
                }
                if (low < float.MaxValue) y = low;
            }
            return floor[c] = y;
        }

        bool OnDeck(float x, float z, float low, ref float y)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(x, low + Above, z), Vector3.down, hits, Above, Solid, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (hits[i].normal.y < PlayerBody.Flattest || !hits[i].collider.name.StartsWith("col_deck", System.StringComparison.Ordinal) || !PlayerBody.Fits(hits[i].point)) continue;
                y = hits[i].point.y;
                return true;
            }
            return false;
        }

        internal bool Passes(int a, int b, float far)
        {
            Vector3 p = Spot(a), q = Spot(b);
            float rise = q.y - p.y;
            if (rise > 0.85f * far || rise < -1.3f * far) return false;
            return Clear(p, q);
        }

        /// <summary>True when the player's body gets from one to the other in a straight line.</summary>
        public static bool Clear(Vector3 p, Vector3 q, float r = PlayerBody.Radius + 0.02f)
        {
            Vector3 way = q - p, low = p + Vector3.up * (PlayerBody.StepUp + r + 0.05f), high = p + Vector3.up * (PlayerBody.Height - r);
            float far = way.magnitude;
            return far < 0.01f || !Physics.CapsuleCast(low, high, r, way / far, far, Solid, QueryTriggerInteraction.Ignore);
        }

        // The nearest cell somebody can stand in, on about this height.
        int Near(Vector3 at, float within)
        {
            int found = -1;
            float least = float.MaxValue;
            int w = Mathf.CeilToInt(within);
            for (int dz = -w; dz <= w; dz++)
            for (int dx = -w; dx <= w; dx++)
            {
                int c = Cell(at.x + dx, at.z + dz);
                if (c < 0) continue;
                var s = Spot(c);
                if (s.y <= Nothing) continue;
                float d = new Vector2(s.x - at.x, s.z - at.z).magnitude + Mathf.Abs(s.y - at.y) * 0.7f;
                if (d > within + 2f || d >= least) continue;
                least = d;
                found = c;
            }
            return found;
        }

        /// <summary>The way from here to within near of there. When nobody can get that close it ends where one gets closest; null when even that is far away.</summary>
        public List<Vector3> Way(Vector3 start, Vector3 goal, float near = 1f)
        {
            int a = Near(start, 3f), closest = -1;
            Looked = 0;
            if (a < 0) return null;
            float direct = new Vector2(goal.x - start.x, goal.z - start.z).magnitude, least = float.MaxValue;
            int most = 6000 + (int)Mathf.Min(60f * direct * direct, 600000f);
            rounds++;
            heap.Clear();
            best[a] = 0f; from[a] = -1; round[a] = rounds;
            Push(0f, a);
            while (heap.Count > 0)
            {
                var (rank, c) = Pop();
                float mine = best[c];
                if (rank > mine + Guess(c, goal) + 0.01f) continue; // an older, worse way to this cell
                Vector3 here = Spot(c);
                float left = new Vector2(goal.x - here.x, goal.z - here.z).magnitude + Mathf.Max(0f, Mathf.Abs(goal.y - here.y) - 2f) * 2f;
                if (left < least) { least = left; closest = c; }
                if (left <= near) return Trace(c);
                if (++Looked > most) break;
                for (int k = 0; k < 8; k++)
                {
                    int i = c % Side + s_X[k], j = c / Side + s_Z[k], n = j * Side + i;
                    if (i < 1 || j < 1 || i > Side - 2 || j > Side - 2) continue;
                    float y = Floor(n);
                    if (y <= Nothing) continue;
                    float far = (k & 1) == 0 ? 1f : 1.4142f, steep = Mathf.Abs(y - floor[c]) / far;
                    float cost = mine + far * dear[n] * (1f + 1.3f * steep + 3f * steep * steep + (Island.Surface(i - Half + 0.5f, j - Half + 0.5f) == GroundKind.Dirt ? 0f : 0.3f));
                    if (round[n] == rounds && best[n] <= cost || !Passes(c, n, far)) continue;
                    round[n] = rounds; best[n] = cost; from[n] = c;
                    Push(cost + Guess(n, goal), n);
                }
            }
            return least < 5f ? Trace(closest) : null;
        }

        static float Guess(int c, Vector3 end)
        {
            float x = Mathf.Abs(c % Side - Half + 0.5f - end.x), z = Mathf.Abs(c / Side - Half + 0.5f - end.z);
            return 1.15f * (Mathf.Max(x, z) + 0.4142f * Mathf.Min(x, z));
        }

        List<Vector3> Trace(int c)
        {
            var way = new List<Vector3>();
            for (; c >= 0; c = from[c]) way.Add(Spot(c));
            way.Reverse();
            return way;
        }

        void Push(float rank, int cell)
        {
            heap.Add((rank, cell));
            for (int i = heap.Count - 1; i > 0;)
            {
                int up = (i - 1) / 2;
                if (heap[up].rank <= heap[i].rank) break;
                (heap[up], heap[i]) = (heap[i], heap[up]);
                i = up;
            }
        }

        (float rank, int cell) Pop()
        {
            var top = heap[0];
            int last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            for (int i = 0;;)
            {
                int l = 2 * i + 1, r = l + 1, s = i;
                if (l < last && heap[l].rank < heap[s].rank) s = l;
                if (r < last && heap[r].rank < heap[s].rank) s = r;
                if (s == i) return top;
                (heap[s], heap[i]) = (heap[i], heap[s]);
                i = s;
            }
        }
    }
}
