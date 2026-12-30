using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    sealed class VillageGrid
    {
        readonly int west, south, width, height;
        readonly bool[] cells;
        readonly Collider[] overlaps = new Collider[8];
        readonly List<(int cell, float far)> starts = new List<(int cell, float far)>();
        int[] parts; // what hangs together carries the same number
        int baked;
        public bool InUse;
        public bool Ready => baked == cells.Length;
        public VillagePath NewSearch() => new VillagePath(cells, width);

        public VillageGrid(int x, int z, int w, int h)
        {
            west = x; south = z; width = w; height = h;
            cells = new bool[w * h];
        }

        // The walk map is the seabed here. These are the planks in Harbour.
        static bool Pier(float x, float z) => z >= -269.2f && z < -245.4f &&
            Mathf.Abs(x - 6f) <= (z < -265.4f ? 2.7f : 1.05f);

        const float Planks = 1.36f;
        static bool AtPier(Vector3 p) => p.z >= -269.7f && p.z < -244.9f && Mathf.Abs(p.x - 6f) <= (p.z < -264.9f ? 3.2f : 1.55f);

        public static Vector3 Ground(float x, float z) => new Vector3(x, Pier(x, z) ? Planks : Island.Height(x, z), z);
        public static bool Sample(Vector3 near, out Vector3 point, out Vector3 normal)
        {
            if (!Pier(near.x, near.z)) return HumanRig.IslandGround(near, out point, out normal);
            point = Ground(near.x, near.z); normal = Vector3.up;
            return true;
        }

        public Vector3 Point(int i) => Ground(west + i % width, south + i / width);

        public int Cell(Vector3 at)
        {
            int x = Mathf.RoundToInt(at.x) - west, z = Mathf.RoundToInt(at.z) - south;
            return (uint)x < width && (uint)z < height ? x + z * width : -1;
        }

        public static bool Standable(Vector3 p)
        {
            if (!Pier(p.x, p.z) && !Island.Walkable(p.x, p.z)) return false;
            return !Physics.CheckCapsule(p + Vector3.up * 0.53f, p + Vector3.up * 1.35f,
                0.32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        public void Bake(int budget)
        {
            while (baked < cells.Length && budget-- > 0)
            {
                int i = baked++;
                Vector3 p = Point(i);
                cells[i] = Standable(p);
                // A player standing on the pier during loading must not close it for the day.
                if (cells[i] || !Player.Exists || (Player.Current.Position - p).sqrMagnitude > 5f ||
                    (!Pier(p.x, p.z) && !Island.Walkable(p.x, p.z))) continue;
                int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.53f, p + Vector3.up * 1.35f,
                    0.32f, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool clear = n < overlaps.Length;
                for (int j = 0; j < n; j++)
                    if (!overlaps[j].transform.IsChildOf(Player.Current.Root)) clear = false;
                cells[i] = clear;
            }
        }

        public int Nearest(Vector3 p, int except = -1)
        {
            int best = -1;
            float distance = 12f;
            for (int z = -3; z <= 3; z++)
            for (int x = -3; x <= 3; x++)
            {
                int i = Cell(p + new Vector3(x, 0f, z));
                if (i < 0 || !cells[i] || i == except) continue;
                float d = (Point(i) - p).sqrMagnitude;
                if (d < distance) { best = i; distance = d; }
            }
            return best;
        }

        // Between two posts there are pockets where one can stand, but no way leads there.
        void Label()
        {
            parts = new int[cells.Length];
            var line = new Queue<int>();
            int n = 0;
            void Join(int c, bool beside)
            {
                if (!beside || (uint)c >= (uint)cells.Length || !cells[c] || parts[c] != 0) return;
                parts[c] = n;
                line.Enqueue(c);
            }
            for (int c = 0; c < cells.Length; c++)
            {
                if (!cells[c] || parts[c] != 0) continue;
                n++;
                Join(c, true);
                while (line.Count > 0)
                {
                    int at = line.Dequeue(), x = at % width;
                    Join(at - 1, x > 0); Join(at + 1, x < width - 1); Join(at - width, true); Join(at + width, true);
                }
            }
        }

        /// <summary>The cells where a way begins and ends. There is a way between them, and the first and the last steps can be walked in a straight line, if that is
        /// possible at all. Pip gave up on the plaza because the cell next to their own porch was such a pocket, and Juno because the first step touched the stool
        /// they had just got up from.</summary>
        public bool Ends(Vector3 from, Vector3 to, int avoid, VillagePath known, out int first, out int last)
        {
            if (parts == null) Label();
            first = last = -1;
            float best = float.MaxValue;
            starts.Clear();
            for (int m = 0; m < 49; m++)
            {
                int i = Cell(from + new Vector3(m % 7 - 3, 0f, m / 7 - 3));
                if (i < 0 || !cells[i] || known != null && known.IsShut(i)) continue;
                float d = (Point(i) - from).sqrMagnitude;
                if (d < 12f) starts.Add((i, d > 0.01f && !Free(from, Point(i)) ? d + 12f : d));
            }
            for (int k = 0; k < 49; k++)
            {
                int j = Cell(to + new Vector3(k % 7 - 3, 0f, k / 7 - 3));
                if (j < 0 || !cells[j] || j == avoid || known != null && known.IsShut(j)) continue;
                float rest = (Point(j) - to).sqrMagnitude;
                if (rest > 12f || rest >= best) continue;
                int start = -1;
                float near = float.MaxValue;
                foreach (var (i, far) in starts) if (far < near && parts[i] == parts[j]) { near = far; start = i; }
                if (start < 0) continue;
                float sum = near + rest;
                if (sum < best && rest > 0.01f && !Free(Point(j), to)) sum += 12f;
                if (sum < best) { best = sum; first = start; last = j; }
            }
            return first >= 0;
        }

        // Also sweep the actual stride. Thin fences can fit between adjacent cells.
        public static bool Blocked(Vector3 from, Vector3 to, bool sitting, out RaycastHit hit)
        {
            // The pier ends half a metre above the sand, and its own planks are in the way of whoever stands right in front of them: Tam stood there from noon till night.
            // Beside it everybody lifts their feet as high as the planks are.
            if (!sitting && (AtPier(from) || AtPier(to))) from.y = to.y = Mathf.Max(Planks, Mathf.Max(from.y, to.y));
            Vector3 delta = to - from;
            float low = sitting ? 0.76f : 0.49f;
            return Physics.CapsuleCast(from + Vector3.up * low, from + Vector3.up * 1.29f, 0.23f,
                delta.normalized, out hit, delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Can one walk there in a straight line? Asked piece by piece along the ground, just as the strides will ask. One long sweep passes above a log in a hollow.</summary>
        public static bool Free(Vector3 from, Vector3 to)
        {
            float x = to.x - from.x, z = to.z - from.z;
            int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(x * x + z * z) / 0.4f));
            Vector3 at = from;
            for (int i = 1; i <= n; i++)
            {
                Vector3 next = i == n ? to : Ground(from.x + x * i / n, from.z + z * i / n);
                if (Blocked(at, next, false, out _)) return false;
                at = next;
            }
            return true;
        }
    }

    sealed class Walker
    {
        readonly VillageGrid grid;
        readonly VillagePath search;
        readonly int[] route = new int[512];
        Vector3 approach, seat, waypoint;
        float speed, retry, sit;
        int length, index, avoid = -1, tries, felt, moves;
        bool pending, searching, returning, lastStep, sidestepping;
        Stop next;
        public Stop Stop { get; private set; }
        public Vector3 Position { get; private set; }
        public bool Arrived { get; private set; }
        public bool Failed => retry > 0f;
        public bool Seated => sit > 0.5f;
        /// <summary>Just sitting down or getting up, and nobody stops halfway.</summary>
        public bool Shifting => sit > 0f && sit < 1f;
        public bool Searching => searching;
        public float Yaw { get; private set; }
        /// <summary>Who is walking, so that they do not mistake themselves for somebody in their seat.</summary>
        public Transform Self;

        public Walker(VillageGrid grid, Stop initial)
        {
            this.grid = grid;
            search = grid.NewSearch();
            Put(initial);
        }

        /// <summary>There at once, for moments when nobody is looking. With somebody else in the seat they stand next to it and wait.</summary>
        public void Put(Stop stop, bool free = true)
        {
            Set(stop);
            next = stop;
            free |= !HasSeat;
            Position = free ? seat : approach;
            Yaw = stop.Yaw;
            sit = free && HasSeat ? 1f : 0f;
            Arrived = free;
            pending = !free;
            retry = free ? 0f : 2f;
            searching = returning = sidestepping = lastStep = false;
            speed = 0f; avoid = -1; tries = 0;
            search.Forget();
        }

        static float SeatHeight(Activity act) => act switch {
            Activity.Step => 0.28f, Activity.Hop => 0.45f,
            Activity.Fish or Activity.Paint or Activity.Bench or Activity.Log or Activity.Pan => 0.44f,
            _ => 0f
        };
        bool HasSeat => SeatHeight(Stop.Act) > 0f;

        void Set(Stop stop)
        {
            Stop = stop;
            felt = 0;
            moves = 0;
            seat = VillageGrid.Ground(stop.X, stop.Z) + Vector3.up * SeatHeight(stop.Act);
            approach = seat;
            if (!HasSeat) return;
            float angle = stop.Yaw;
            if (stop.Act == Activity.Fish || stop.Act == Activity.Paint || stop.Act == Activity.Pan) angle += 180f;
            Vector3 front = seat + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 0.83f;
            approach = VillageGrid.Ground(front.x, front.z);
        }

        // The wood itself, not where wood would be over flat ground. The first pictures of a stop: on the island's first day the benches wake up after their guests.
        void Feel()
        {
            if (felt >= 3 || !HasSeat) return;
            felt++;
            if (!Seat.Wood(seat, out Vector3 wood)) return;
            if (sit >= 1f) Position += Vector3.up * (wood.y - seat.y);
            seat.y = wood.y;
        }

        static float Apart(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);

        /// <summary>Somebody sits at this end of the bench: then the other end it is. In the book they all sit at the right end.</summary>
        bool Move()
        {
            if (moves >= 6 || Stop.Act != Activity.Bench && Stop.Act != Activity.Log) return false;
            Vector3 to = Quaternion.Euler(0f, Stop.Yaw, 0f) * (moves++ % 2 == 0 ? Vector3.left : Vector3.right); // and back again when somebody slides over
            if (!Seat.Wood(seat + to * 0.9f, out Vector3 wood) || VillagerSystem.Taken(wood, 0.55f, Self)) return false;
            approach = VillageGrid.Ground(approach.x + wood.x - seat.x, approach.z + wood.z - seat.z);
            seat = wood;
            lastStep = false;
            pending = true; retry = 0f;
            return true;
        }

        /// <summary>Somebody sits in the middle: one sits down a little further out, so that nobody has a shoulder in their own.</summary>
        void MakeRoom(IPlayer player)
        {
            if (player == null || player.State != MoveState.Attached || Stop.Act != Activity.Bench && Stop.Act != Activity.Log) return;
            Vector3 along = Quaternion.Euler(0f, Stop.Yaw, 0f) * Vector3.right;
            float off = Vector3.Dot(seat - player.Position, along), more = VillagerSystem.Arm + 0.02f - Mathf.Abs(off);
            if (more > 0f && more < 0.2f && Apart(player.Position, seat) < 1f) seat += along * (Mathf.Sign(off) * more);
        }

        public void Go(Stop target)
        {
            if (returning) { next = target; return; }
            if (Stop.X == target.X && Stop.Z == target.Z && Stop.Act == target.Act) return;
            if (sit > 0f) returning = true;
            else Set(target);
            next = target;
            Arrived = searching = sidestepping = false;
            pending = true; retry = 0f; avoid = -1; tries = 0;
            search.Forget();
        }

        public void Search(int budget)
        {
            if (!searching) return;
            int n = search.Step(budget, route);
            if (n < 0) return;
            searching = false;
            if (n == 0) { Rest(); return; }
            length = n;
            index = 0;
            lastStep = false;
            waypoint = grid.Point(route[0]);
            if ((waypoint - Position).sqrMagnitude < 0.16f) Pull();
        }

        // As far along the way as one can go in a straight line. The map knows it from the middle of a cell to the middle of another, and one stands beside it, with the log one just sat on in between.

        bool Pull()
        {
            int from = index;
            while (index + 1 < length && index - from < 14 && search.Clear(route[from], route[index + 1])) index++;
            while (index > from && !VillageGrid.Free(Position, grid.Point(route[index]))) index = index > from + 3 ? (from + index) / 2 : index - 1;
            waypoint = grid.Point(route[index]);
            return index > from;
        }

        void Rest()
        {
            speed = 0f;
            avoid = -1;
            search.Forget();
            // The door cannot be reached. Better to be home here, as soon as nobody looks, than to stand outside all night.
            if (Stop.Act == Activity.Home && ++tries > 3) { Arrived = true; pending = false; return; }
            pending = true;
            retry = 4f;
        }

        public void Turn(Vector3 to, float dt)
        {
            if (to.x * to.x + to.z * to.z > 0.001f) Face(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, dt);
        }

        /// <summary>Turns to somebody without leaving the seat. The head does the rest.</summary>
        public void Attend(Vector3 to, float dt)
        {
            if (to.x * to.x + to.z * to.z > 0.001f) Face(Towards(to), dt);
        }

        /// <summary>Stands still for a moment and sets off again from there.</summary>
        public void Wait() => speed = 0f;

        /// <summary>How far the body turns that way: on a seat only a little.</summary>
        public float Towards(Vector3 to)
        {
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            if (sit <= 0f || Stop.Act == Activity.Hop) return yaw;
            float room = Stop.Act == Activity.Fish || Stop.Act == Activity.Paint || Stop.Act == Activity.Pan ? 40f : 24f;
            return Stop.Yaw + Mathf.Clamp(Mathf.DeltaAngle(Stop.Yaw, yaw), -room, room);
        }

        void Face(float yaw, float dt) => Yaw = Mathf.LerpAngle(Yaw, yaw, 1f - Mathf.Exp(-dt * 8f));

        public void Tick(float dt, float pace, IPlayer player, bool chase)
        {
            Feel();
            if (returning)
            {
                if (sit == 1f)
                {
                    retry -= dt;
                    if (retry > 0f) return;
                    if (!VillageGrid.Standable(approach) || VillageGrid.Blocked(Position, approach, true, out _))
                    {
                        if (!grid.Ready) return;
                        int landing = grid.Nearest(approach);
                        if (landing < 0 || (grid.Point(landing) - seat).sqrMagnitude > 3.2f ||
                            VillageGrid.Blocked(Position, grid.Point(landing), true, out _))
                        { retry = 1f; return; }
                        approach = grid.Point(landing);
                    }
                }
                Sit(dt, false);
                return;
            }
            if (Arrived) { Face(Stop.Yaw, dt); return; }
            if (sit > 0f) { Sit(dt, true); return; }
            if (searching || !grid.Ready) return;
            if (pending)
            {
                retry -= dt;
                if (retry > 0f) return;
                grid.Ends(Position, approach, avoid, search, out int from, out int to);
                search.Begin(from, to, avoid);
                searching = true; pending = false;
                return;
            }

            Vector3 delta = waypoint - Position;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.035f)
            {
                if (sidestepping) { pending = true; sidestepping = false; return; }
                if (index + 1 < length)
                {
                    if (!Pull()) { search.Shut(route[index + 1]); pending = true; } // two free cells and something thin between them
                    return;
                }
                if (!lastStep && (Position - approach).sqrMagnitude > 0.0025f &&
                    (Position - approach).sqrMagnitude < 12.5f && VillageGrid.Standable(approach) && VillageGrid.Free(Position, approach))
                {
                    lastStep = true;
                    waypoint = approach;
                    return;
                }
                else if (HasSeat)
                {
                    if ((Position - seat).sqrMagnitude > 3.2f || VillageGrid.Blocked(Position, seat, true, out _))
                    { Rest(); return; }
                    bool theirs = player != null && Apart(player.Position, seat) < 0.16f; // measured flat: whoever sits has their feet in the ground or over it
                    if (theirs && Move()) return;
                    if (theirs || VillagerSystem.Taken(seat, 0.55f, Self))
                    { Rest(); return; }
                    MakeRoom(player);
                    approach = Position;
                    Sit(dt, true);
                }
                else if (Stop.Act == Activity.Home && (Position - approach).sqrMagnitude > 2.25f) Rest();
                else Arrived = true;
                speed = 0f;
                return;
            }

            Turn(delta, dt);
            Vector3 dir = delta / distance;
            float target = index + 1 == length ? Mathf.Min(pace, Mathf.Sqrt(9f * distance)) : pace;
            speed = Mathf.MoveTowards(speed, target, dt * 7f);
            Vector3 step = Position + dir * Mathf.Min(speed * dt, distance);
            step = VillageGrid.Ground(step.x, step.z);
            if (!chase)
            {
                Vector3 other = player != null ? player.Position : default, p = other - Position;
                // Whoever sits on the same bench is not in the way, or one would walk to and fro before their knees.
                bool beside = player != null && HasSeat && player.State == MoveState.Attached && Apart(player.Position, seat) < 2.6f;
                bool blocked = player != null && !beside && Ahead(p, dir, 1.7f, 0.42f);
                if (!blocked && VillagerSystem.InTheWay(Position, dir, Self, out other))
                {
                    blocked = true;
                    p = other - Position;
                    if ((other - approach).sqrMagnitude < 0.5f || (other - seat).sqrMagnitude < 0.5f) { sidestepping = false; Rest(); return; } // they are where we want to go
                }
                if (blocked)
                {
                    avoid = grid.Cell(other);
                    if (avoid == grid.Cell(Position)) avoid = grid.Cell(Position + dir);
                    Vector3 side = new Vector3(dir.z, 0f, -dir.x);
                    if (Vector3.Dot(side, p) > 0f) side = -side;
                    if (!sidestepping && (StepAside(side, p) || StepAside(-side, p))) return;
                    sidestepping = false;
                    pending = true; retry = 0.12f;
                    return;
                }
            }
            if (speed <= 0f) return;
            if (VillageGrid.Blocked(Position, step, false, out var hit))
            {
                sidestepping = false;
                int block = grid.Cell(hit.point + dir * 0.36f);
                if (block < 0 || search.IsShut(block)) Rest();
                else { search.Shut(block); pending = true; }
                return;
            }
            // Every slope at once, but a drop takes a moment.
            float flat = new Vector2(step.x - Position.x, step.z - Position.z).magnitude;
            step.y = Mathf.MoveTowards(Position.y, step.y, Mathf.Max(dt * 2.6f, flat * 1.2f));
            Position = step;
        }

        /// <summary>Close in front of somebody who walks that way.</summary>
        internal static bool Ahead(Vector3 p, Vector3 dir, float near, float wide) =>
            p.sqrMagnitude < near && Vector3.Dot(p, dir) > 0f && Vector3.Cross(p, dir).sqrMagnitude < wide;

        bool StepAside(Vector3 side, Vector3 toPlayer)
        {
            Vector3 at = Position + side * 1.05f;
            at = VillageGrid.Ground(at.x, at.z);
            if (Vector3.Dot(side, toPlayer) > 0.05f || !VillageGrid.Standable(at) || !VillageGrid.Free(Position, at)) return false;
            sidestepping = true;
            waypoint = at;
            return true;
        }

        void Sit(float dt, bool down)
        {
            sit = Mathf.MoveTowards(sit, down ? 1f : 0f, dt * 2.2f);
            Face(Stop.Yaw, dt);
            Position = Vector3.Lerp(approach, seat, Mathf.SmoothStep(0f, 1f, sit));
            if (Stop.Act == Activity.Hop) Position += Vector3.up * (1.3f * sit * (1f - sit));
            if (sit >= 1f) Arrived = true;
            if (sit <= 0f) { returning = false; Set(next); }
        }
    }
}
