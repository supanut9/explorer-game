using System;
using System.Collections.Generic;

namespace Stillwind
{
    // Row-major, one cell per metre. A search owns its scratch space across frames.
    public sealed class VillagePath
    {
        readonly int width;
        readonly bool[] open;
        readonly int[] visited, cost, parent, heap, slot, priority;
        readonly List<int> shut = new List<int>(); // where somebody ran into something on this walk
        int stamp, count, goal, avoid = -1;

        public VillagePath(bool[] walkable, int width)
        {
            int n = walkable.Length;
            if (width <= 0 || n % width != 0) throw new ArgumentException(nameof(width));
            open = walkable;
            this.width = width;
            visited = new int[n]; cost = new int[n]; parent = new int[n];
            heap = new int[n]; slot = new int[n]; priority = new int[n];
        }

        bool Free(int cell) => (uint)cell < (uint)open.Length && open[cell] && cell != avoid && (shut.Count == 0 || !shut.Contains(cell));

        /// <summary>There is something the map does not know. With only the last such place in mind Ines went to and fro between two for ever.</summary>
        public void Shut(int cell) => shut.Add(cell);
        public bool IsShut(int cell) => shut.Count > 0 && shut.Contains(cell);
        public void Forget() => shut.Clear();

        public void Begin(int from, int to, int blocked = -1)
        {
            goal = to; avoid = blocked == from ? -1 : blocked;
            count = 0;
            if (++stamp == int.MaxValue) { Array.Clear(visited, 0, visited.Length); stamp = 1; }
            if (Free(from) && Free(to)) Push(from, -1, 0);
        }

        // Negative while searching, zero if unreachable. On success the route includes both ends.
        public int Step(int budget, int[] route)
        {
            while (count > 0 && budget-- > 0)
            {
                int at = Pop();
                if (at == goal)
                {
                    int n = 0;
                    for (int i = at; i >= 0; i = parent[i]) n++;
                    if (n > route.Length) return 0;
                    for (int i = at, j = n; i >= 0; i = parent[i]) route[--j] = i;
                    return n;
                }
                int x = at % width;
                for (int z = -1; z <= 1; z++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx == 0 && z == 0) || (uint)(x + dx) >= (uint)width) continue;
                    int next = at + z * width + dx;
                    if (!Free(next)) continue;
                    bool diagonal = dx != 0 && z != 0;
                    if (diagonal && (!Free(at + dx) || !Free(at + z * width))) continue;
                    int g = cost[at] + (diagonal ? 14 : 10);
                    if (visited[next] == stamp && (slot[next] < 0 || cost[next] <= g)) continue;
                    Push(next, at, g);
                }
            }
            return count == 0 ? 0 : -1;
        }

        // Visit every cell touched by the segment, including both sides of a corner.
        public bool Clear(int from, int to)
        {
            if (!Free(from) || !Free(to)) return false;
            int dx = to % width - from % width, dz = to / width - from / width;
            int sx = Math.Sign(dx), sz = Math.Sign(dz) * width;
            dx = Math.Abs(dx); dz = Math.Abs(dz);
            int tx = dz, tz = dx;
            while (from != to)
            {
                if (tx == tz && (!Free(from + sx) || !Free(from + sz))) return false;
                int old = tx;
                if (tx <= tz) { from += sx; tx += dz * 2; }
                if (tz <= old) { from += sz; tz += dx * 2; }
                if (!Free(from)) return false;
            }
            return true;
        }

        void Put(int i, int cell) { heap[i] = cell; slot[cell] = i; }

        void Push(int cell, int previous, int distance)
        {
            int x = Math.Abs(goal % width - cell % width), z = Math.Abs(goal / width - cell / width);
            priority[cell] = distance + 10 * Math.Max(x, z) + 4 * Math.Min(x, z);
            cost[cell] = distance; parent[cell] = previous;
            int i = visited[cell] == stamp ? slot[cell] : count++;
            visited[cell] = stamp;
            while (i > 0)
            {
                int up = (i - 1) / 2;
                if (priority[heap[up]] <= priority[cell]) break;
                Put(i, heap[up]); i = up;
            }
            Put(i, cell);
        }

        int Pop()
        {
            int first = heap[0], last = heap[--count], i = 0;
            while (2 * i + 1 < count)
            {
                int child = 2 * i + 1;
                if (child + 1 < count && priority[heap[child + 1]] < priority[heap[child]]) child++;
                if (priority[last] <= priority[heap[child]]) break;
                Put(i, heap[child]); i = child;
            }
            if (count > 0) Put(i, last);
            slot[first] = -1;
            return first;
        }
    }
}
