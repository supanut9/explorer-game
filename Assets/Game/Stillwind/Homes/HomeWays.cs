using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    // How whoever lives here gets from the door to their chair.
    public sealed partial class Home
    {
        const float Cell = 0.15f, Slim = 0.19f; // how fine the floor is searched, and half the shoulders of somebody who knows the room

        static readonly int[] s_Dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, s_Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>The room of this villager. Ines only paints in hers.</summary>
        internal static Home Of(Neighbour who)
        {
            foreach (var h in s_All) if (h.Id != "home_ines" && Owner(h.Id, out Neighbour owner) && owner == who) return h;
            return null;
        }

        /// <summary>The player sits in the chair of whoever lives here.</summary>
        internal bool Occupied => rocker != null && rocker.Ridden;

        /// <summary>From now on the chair is kept for them.</summary>
        internal void KeepChair() { if (rocker != null) rocker.Taken = true; }

        static bool Narrow(Vector3 floor) => Physics.CheckCapsule(floor + Vector3.up * (0.28f + Slim), floor + Vector3.up * 1.15f, Slim, 1, QueryTriggerInteraction.Ignore);

        /// <summary>In front of the door, over the threshold and round the furniture to the chair. Null when there is no way, or no chair.</summary>
        internal List<Vector3> WayIn(out Transform seat)
        {
            seat = chair;
            if (!Shown || chair == null || Door == null) return null;
            Vector3 front = transform.forward, floor = transform.TransformPoint(Floor), door = Door.Focus;
            door.y = floor.y;
            Vector3 mat = door + front * 0.5f, start = door - front * 0.62f, goal = chair.position + Flat(chair.forward).normalized * 0.5f;
            start.y = goal.y = floor.y;
            Door.Swung(out Vector3 hinge, out Vector3 edge); // open, it can be walked through, but nobody should
            Vector3 leaf = Flat(edge - hinge);
            bool Behind(Vector3 p) => Flat(p - hinge - leaf * Mathf.Clamp01(Vector3.Dot(Flat(p - hinge), leaf) / leaf.sqrMagnitude)).magnitude < Slim + 0.06f;
            bool Free(Vector3 p) => Holds(p + Vector3.up * 0.1f, -0.1f) && !Narrow(p) && !Behind(p);
            bool Clear(Vector3 a, Vector3 b)
            {
                float whole = Flat(b - a).magnitude;
                for (float d = 0f; d < whole; d += 0.08f) if (!Free(Vector3.Lerp(a, b, d / whole))) return false;
                return true;
            }

            int nx = Mathf.CeilToInt(Half.x * 2f / Cell) + 1, nz = Mathf.CeilToInt(Half.z * 2f / Cell) + 1;
            Vector3 At(int c) => transform.TransformPoint(Floor + new Vector3(c % nx * Cell - Half.x, 0f, c / nx * Cell - Half.z));
            var came = new int[nx * nz]; // 0 not seen yet, -1 blocked, otherwise the cell before it plus one
            int first = -1;
            float best = 0.5f;
            for (int c = 0; c < came.Length; c++)
            {
                Vector3 p = At(c);
                if (!Free(p)) { came[c] = -1; continue; }
                float far = Flat(p - start).magnitude;
                if (far < best) { best = far; first = c; }
            }
            if (first < 0) return null;

            var line = new Queue<int>();
            line.Enqueue(first);
            came[first] = first + 1;
            int last = -1;
            best = 0.9f;
            while (line.Count > 0)
            {
                int c = line.Dequeue(), x = c % nx, z = c / nx;
                float far = Flat(At(c) - goal).magnitude;
                if (far < best - 0.01f) { best = far; last = c; }
                for (int k = 0; k < 8; k++)
                {
                    int dx = s_Dx[k], dz = s_Dz[k], ax = x + dx, az = z + dz;
                    if (ax < 0 || az < 0 || ax >= nx || az >= nz || came[az * nx + ax] != 0) continue;
                    if (dx != 0 && dz != 0 && (came[z * nx + ax] < 0 || came[az * nx + x] < 0)) continue; // not across a corner
                    came[az * nx + ax] = c + 1;
                    line.Enqueue(az * nx + ax);
                }
            }
            if (last < 0) return null;

            var cells = new List<Vector3>();
            for (int c = last; ; c = came[c] - 1) { cells.Add(At(c)); if (c == came[c] - 1) break; }
            cells.Reverse();
            var way = new List<Vector3> { mat, cells[0] };
            for (int i = 0; i < cells.Count - 1;)
            {
                int j = cells.Count - 1;
                while (j > i + 1 && !Clear(cells[i], cells[j])) j--;
                way.Add(cells[j]);
                i = j;
            }
            return way;
        }
    }
}
