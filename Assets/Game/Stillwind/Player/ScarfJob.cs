using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;

namespace Stillwind
{
    /// <summary>One frame of the scarf. A tail is a chain of rows. A row is a bar across the cloth: a middle and a direction. So the cloth can
    /// neither shear nor crumple into a thread, and how far one row may turn against the next is a number. The broad side turns up and
    /// to the back, or flat onto whatever it lies on. All pointers belong to ScarfTails, which runs this at once on the main thread.</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    unsafe struct ScarfJob : IJob
    {
        const int Tails = ScarfTails.Tails, Rows = ScarfTails.Rows, Held = 1, Shapes = ScarfTails.Shapes;
        const int Fine = ScarfTails.Fine, Lines = ScarfTails.Lines, Across = ScarfTails.Across, Ring = ScarfTails.Ring, Threads = ScarfTails.Threads, TailVerts = ScarfTails.TailVerts;
        const float Gravity = 9f, MostTwist = 0.15f; // radians from row to row

        [NativeDisableUnsafePtrRestriction] public Vector3* At, Old, Speed, Side, Touch, Pin, PinWas, PinWay, PinSide, End, EndWas, V, N;
        [NativeDisableUnsafePtrRestriction] public Vector4* T;
        [NativeDisableUnsafePtrRestriction] public float* Wide, Size;
        public Vector3 Pack, PackWas, PackHalf, Wind, Drift, Middle, Lean, Tilt;
        public Quaternion PackTurn, PackBack;
        public float PackRound, PackDepth, Floor, K, Flutter, Air, Along0, Along1, H, Wet;
        public int Steps, Fresh;

        public void Execute()
        {
            if (Fresh != 0) Lay();
            for (int i = 1; i <= Steps; i++)
            {
                float k = Fresh != 0 ? 1f : (float)i / Steps;
                for (int t = 0; t < Tails; t++) Step(t, k);
                Part();
            }
            for (int t = 0; t < Tails; t++) Draw(t);
        }

        float Along(int t) => t == 0 ? Along0 : Along1;

        void Lay()
        {
            Vector3 back = PackTurn * new Vector3(0f, 0f, -1f), fall = (new Vector3(0f, -1f, 0f) + back * 0.35f).normalized;
            for (int t = 0; t < Tails; t++)
                for (int r = 0; r < Rows; r++)
                {
                    int i = t * Rows + r;
                    Vector3 p = Pin[t];
                    if (r > 0) p += PinWay[t] * Along(t);
                    if (r > 1) p += back * (0.10f * K) + fall * (Along(t) * (r - 1));
                    At[i] = Old[i] = p;
                    Side[i] = PinSide[t];
                    Speed[i] = Touch[i] = default;
                }
        }

        // ---------------------------------------------------------------- moving
        void Step(int t, float k)
        {
            int o = t * Rows;
            float along = Along(t);
            Old[o] = At[o] = PinWas[t] + (Pin[t] - PinWas[t]) * k;
            Blow(t);
            At[o + 1] += (At[o] + PinWay[t] * along - At[o + 1]) * (1f - Mathf.Exp(-22f * H)); // the knot gives it a direction, but follows a strong pull
            for (int pass = 0; pass < 4; pass++)
                for (int r = Held; r < Rows; r++)
                {
                    Link(o + r - 1, o + r, along, r == Held ? 1f : 0.5f);
                    if (r > Held) Stiffen(o + r - 2, o + r, along * 1.90f, r == Held + 1);
                }
            Vector3 pack = PackWas + (Pack - PackWas) * k;
            float keep = Mathf.Exp(-0.7f * H) / H, forget = Mathf.Exp(-H / 0.09f), rub = Mathf.Exp(-7f * H);
            for (int r = Held; r < Rows; r++)
            {
                int i = o + r;
                Vector3 free = At[i], push = Clear(free, k, pack, t) - free;
                At[i] += push;
                // the two edges must be outside as well: they shift the bar and turn it
                Vector3 half = Side[i] * (Wide[i] * 0.42f), a = At[i] - half, b = At[i] + half;
                Vector3 pa = Clear(a, k, pack, t) - a, pb = Clear(b, k, pack, t) - b;
                At[i] += (pa + pb) * 0.45f;
                Side[i] += (pb - pa) * (0.5f / Wide[i]);
                push += (pa + pb) * 0.5f;
                Touch[i] *= forget;
                float m = push.sqrMagnitude;
                if (m > 1e-12f) Touch[i] += push * ((1f - forget) / Mathf.Sqrt(m));

                Vector3 d = At[i] - At[i - 1];
                m = d.sqrMagnitude;
                float most = along * 1.03f;
                if (m > most * most) At[i] = At[i - 1] + d * (most / Mathf.Sqrt(m));

                Vector3 v = Short((At[i] - Old[i]) * keep, 34f);
                float on = Mathf.Min(Touch[i].sqrMagnitude, 1f);
                Vector3 with = Drift * (1f - Wet);
                Speed[i] = with + (v - with) * (1f - on * (1f - rub)); // it does not slide about on the back like silk
            }
            float even = 1f - Mathf.Exp(-16f * H);
            for (int r = Rows - 2; r >= Held; r--) Speed[o + r] += ((Speed[o + r - 1] + Speed[o + r + 1]) * 0.5f - Speed[o + r]) * even; // thick cloth has no small quick waves
            Turn(t);
        }

        static Vector3 Short(Vector3 v, float most)
        {
            float m = v.sqrMagnitude;
            return m > most * most ? v * (most / Mathf.Sqrt(m)) : v;
        }

        /// <summary>The direction of the cloth at a row, away from the knot.</summary>
        Vector3 Way(int o, int r) => RigMath.Square(At[o + (r + 1 < Rows ? r + 1 : r)] - At[o + (r > 0 ? r - 1 : 0)], default, new Vector3(0f, -1f, 0f));

        /// <summary>Weight and air. Air presses on the flat of the cloth, and waves run down the tail the faster it moves.</summary>
        void Blow(int t)
        {
            int o = t * Rows;
            for (int r = Held; r < Rows; r++)
            {
                int i = o + r;
                Vector3 n = Vector3.Cross(Side[i], Way(o, r));
                float s = (float)r / (Rows - 1);
                Vector3 air = Wind - Speed[i];
                float speed = Mathf.Sqrt(air.sqrMagnitude), lively = speed / (1f + 0.11f * speed), phase = Flutter - s * 7.6f + t * 2.3f;
                float wave = lively * Mathf.Min(s * 1.4f, 1f) * (0.95f * Mathf.Sin(phase) + 0.38f * Mathf.Sin(phase * 1.9f + 1.3f));
                Vector3 force = air * (0.45f + 0.13f * speed) + n * (Vector3.Dot(air, n) * (1.2f + 0.42f * speed) + wave * (1f + 0.12f * speed));
                force += Side[i] * (lively * s * 0.8f * Mathf.Sin(phase * 0.43f + 2f)); // sideways a loose cloth sways, too
                force.y -= Gravity;
                force += (Drift * (1f - Wet) - Speed[i]) * (3f + 5f * Wet); // wool does not whip: it calms down against the body that carries it, or against the water
                Vector3 v = Speed[i] + Short(force, 260f) * H;
                Speed[i] = v;
                Old[i] = At[i];
                At[i] += v * H;
            }
        }

        /// <summary>Keeps two points a fixed distance apart. hold is the share of b, the rest goes to a (none when a sits in the knot).</summary>
        void Link(int a, int b, float rest, float hold)
        {
            Vector3 d = At[b] - At[a];
            float m = Mathf.Sqrt(d.sqrMagnitude);
            if (m < 1e-6f) return;
            d *= (m - rest) / m;
            At[b] -= d * hold;
            At[a] += d * (1f - hold);
        }

        /// <summary>Wool bends in soft curves, never sharply.</summary>
        void Stiffen(int a, int b, float least, bool knot)
        {
            Vector3 d = At[b] - At[a];
            float m = d.sqrMagnitude;
            if (m >= least * least || m < 1e-10f) return;
            m = Mathf.Sqrt(m);
            d *= (least - m) / m * 0.25f;
            At[b] += d;
            if (!knot) At[a] -= d;
        }

        /// <summary>Turns the broad side to where one sees it, a little from row to row and never more than MostTwist.</summary>
        void Turn(int t)
        {
            int o = t * Rows;
            float ease = 1f - Mathf.Exp(-5f * H), calm = 1f - Mathf.Exp(-3f * H);
            Vector3 before = Way(o, 0);
            Side[o] = Carry(PinSide[t], PinWay[t], before);
            for (int r = Held; r < Rows; r++)
            {
                int i = o + r;
                Vector3 way = Way(o, r), like = Carry(Side[i - 1], before, way), square = Vector3.Cross(way, like);
                Vector3 s = RigMath.Square(Side[i], way, like);
                float a = Mathf.Atan2(Vector3.Dot(s, square), Vector3.Dot(s, like));
                float on = Mathf.Min(Touch[i].sqrMagnitude * 1.5f, 1f) * RigMath.Smooth(0.1f, 0.7f, Vector3.Dot(Touch[i], Lean)); // not flat onto a side nobody sees
                Vector3 wish = Vector3.Cross(way, Lean * (1f - on) + Touch[i]); // short where the cloth points that way itself: then any turn is right
                float sure = Mathf.Min(wish.sqrMagnitude, 1f);
                if (sure > 1e-4f)
                {
                    float b = Mathf.Atan2(Vector3.Dot(wish, square), Vector3.Dot(wish, like)) - a;
                    b -= Mathf.PI * Mathf.Round(b * (1f / Mathf.PI)); // both sides look the same
                    a += b * ease * sure * (1f + 2f * on);
                }
                a -= a * calm;
                a = Mathf.Clamp(a, -MostTwist, MostTwist);
                Side[i] = like * Mathf.Cos(a) + square * Mathf.Sin(a);
                before = way;
            }
        }

        /// <summary>A direction square to a, brought over to b the shortest way.</summary>
        static Vector3 Carry(Vector3 s, Vector3 a, Vector3 b)
        {
            float c = 1f + Vector3.Dot(a, b);
            if (c > 0.02f) s -= (a + b) * (Vector3.Dot(s, b) / c);
            return RigMath.Square(s, b, new Vector3(1f, 0f, 0f));
        }

        /// <summary>The short tail stays on top of the long one.</summary>
        void Part()
        {
            for (int r = Held; r < Rows; r++)
            {
                int near = -1;
                float best = 0.10f * 0.10f * K * K;
                for (int q = Held; q < Rows; q++)
                {
                    float m = (At[Rows + r] - At[q]).sqrMagnitude;
                    if (m < best) { best = m; near = q; }
                }
                if (near < 0) continue;
                Vector3 n = Vector3.Cross(Side[near], Way(0, near)), side = Side[near], d = At[Rows + r] - At[near];
                if (Vector3.Dot(n, Lean * 0.4f + Touch[near]) < 0f) n = -n;
                if (Vector3.Dot(side, PackTurn * new Vector3(1f, 0f, 0f)) < 0f) side = -side;
                Vector3 move = n * (Mathf.Max(0.026f * K - Vector3.Dot(d, n), 0f) * 0.12f) + side * (Mathf.Max(0.055f * K - Vector3.Dot(d, side), 0f) * 0.03f); // beside it, so that one sees both
                At[Rows + r] += move;
                At[near] -= move * 0.4f;
            }
        }

        /// <summary>The same point outside of the body and above the ground.</summary>
        Vector3 Clear(Vector3 p, float k, Vector3 pack, int t)
        {
            float skin = (t == 0 ? 0.012f : 0.022f) * K; // the short tail lies on top of the long one
            for (int i = 0; i < Shapes; i++)
            {
                Vector3 a = EndWas[i * 2] + (End[i * 2] - EndWas[i * 2]) * k, d = p - a;
                if (i >= ScarfTails.Limbs)
                {
                    Vector3 l = EndWas[i * 2 + 1] + (End[i * 2 + 1] - EndWas[i * 2 + 1]) * k - a;
                    d -= l * Mathf.Clamp01(Vector3.Dot(d, l) / Mathf.Max(l.sqrMagnitude, 1e-6f));
                }
                float r = Size[i] + skin, m = d.sqrMagnitude;
                if (m < r * r && m > 1e-8f) p += d * (r / Mathf.Sqrt(m) - 1f);
            }
            Vector3 q = PackBack * (p - pack), h = PackHalf;
            float round = PackRound + skin;
            if (Mathf.Abs(q.x) < h.x + round && Mathf.Abs(q.y) < h.y + round && Mathf.Abs(q.z) < h.z + round)
            {
                var c = new Vector3(Mathf.Clamp(q.x, -h.x, h.x), Mathf.Clamp(q.y, -h.y, h.y), Mathf.Clamp(q.z, -h.z, h.z));
                Vector3 d = q - c;
                float m = d.sqrMagnitude;
                if (m > 1e-9f) { if (m < round * round) p = pack + PackTurn * (c + d * (round / Mathf.Sqrt(m))); }
                else { q.z = -h.z - round; p = pack + PackTurn * q; }
            }
            // after a hard stop the tails slap against the back, they do not end up over the shoulder
            q = PackBack * (p - pack);
            float front = q.z + PackDepth;
            if (front > 0f && q.y > 0.02f * K && Mathf.Abs(q.x) < 0.24f * K) p -= PackTurn * new Vector3(0f, 0f, front * 0.4f);
            float ground = Floor + skin + Vector3.Dot(p - Middle, Tilt);
            if (p.y < ground) p.y = ground;
            return p;
        }

        // ---------------------------------------------------------------- the visible surface: a flat tube, so that it has an edge, too
        void Draw(int t)
        {
            int o = t * Rows, v = t * TailVerts;
            float ripple = Mathf.Min(0.004f + 0.0046f * Air, 0.034f) * K, roll = Mathf.Min(0.03f + 0.035f * Air, 0.30f);
            for (int j = 0; j < Lines; j++)
            {
                int r = j / Fine, r1 = r + 1 < Rows ? r + 1 : Rows - 1, r0 = r > 0 ? r - 1 : 0, r2 = r + 2 < Rows ? r + 2 : Rows - 1;
                float f = (j % Fine) * (1f / Fine), s = (float)j / (Lines - 1);
                Vector3 middle = Curve(At[o + r0], At[o + r], At[o + r1], At[o + r2], f) - Middle;
                Vector3 way = r1 > r ? Vector3.Lerp(Way(o, r), Way(o, r1), f) : Way(o, r);
                Vector3 side = RigMath.Square(Side[o + r] + (Side[o + r1] - Side[o + r]) * f, way.normalized, Side[o + r]), n = Vector3.Cross(side, way).normalized;
                Vector3 touch = Touch[o + r] + (Touch[o + r1] - Touch[o + r]) * f;
                float free = 1f - Mathf.Min(touch.sqrMagnitude * 1.4f, 1f), phase = Flutter - s * 8.6f + t * 2.3f, loose = RigMath.Smooth(0.06f, 0.75f, s) * free;
                // roll and ripples of the flutter, finer than the rows can carry
                float a = roll * loose * Mathf.Sin(phase * 0.62f + 0.6f);
                Vector3 turned = side * Mathf.Cos(a) + n * Mathf.Sin(a);
                n = n * Mathf.Cos(a) - side * Mathf.Sin(a);
                side = turned;
                float half = (Wide[o + r] + (Wide[o + r1] - Wide[o + r]) * f) * 0.5f, knot = 1f - RigMath.Smooth01(s / 0.42f);
                float droop = Mathf.Lerp(0.007f, 0.026f, free) * (1f - 0.5f * s) * K * Mathf.Clamp(n.y * 3f + Vector3.Dot(n, Lean), -1f, 1f);
                float pleat = (0.0032f + 0.0115f * knot) * K, thick = (0.0052f + 0.0020f * knot) * K;
                for (int c = 0; c < Across; c++)
                {
                    float u = c * (2f / (Across - 1)) - 1f;
                    float up = droop * (0.38f - u * u) + pleat * Mathf.Cos(u * 7.4f + 0.4f) + ripple * loose * Mathf.Sin(phase + u * 1.1f);
                    Vector3 p = middle + side * (half * u * (1f - 0.05f * Mathf.Abs(droop) / (0.026f * K))) + n * up;
                    float h = thick * (1f - 0.45f * u * u);
                    V[v + j * Ring + c] = p + n * h;
                    V[v + j * Ring + Ring - 1 - c] = p - n * h;
                }
            }
            for (int j = 0; j < Lines; j++)
                for (int c = 0; c < Across; c++)
                {
                    int i = v + j * Ring + c, under = v + j * Ring + Ring - 1 - c;
                    Vector3 along = V[j + 1 < Lines ? i + Ring : i] - V[j > 0 ? i - Ring : i];
                    Vector3 across = V[c + 1 < Across ? i + 1 : i] - V[c > 0 ? i - 1 : i];
                    Vector3 n = RigMath.Square(Vector3.Cross(across, along), default, new Vector3(0f, 1f, 0f)), side = RigMath.Square(across, n, new Vector3(1f, 0f, 0f));
                    float rim = c == 0 ? -0.75f : c == Across - 1 ? 0.75f : 0f;
                    N[i] = rim == 0f ? n : (n * 0.66f + side * rim).normalized;
                    N[under] = rim == 0f ? -n : (n * -0.66f + side * rim).normalized;
                    T[i] = new Vector4(side.x, side.y, side.z, 1f);
                    T[under] = new Vector4(side.x, side.y, side.z, -1f);
                }
            Fringe(t, v);
        }

        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            if (t <= 0f) return b;
            return b + ((c - a) + ((a * 2f - b * 5f + c * 4f - d) + (b * 3f - a - c * 3f + d) * t) * t) * (t * 0.5f);
        }

        /// <summary>Short threads at the end that trail after the cloth.</summary>
        void Fringe(int t, int v)
        {
            int row = v + (Lines - 1) * Ring, at = v + Lines * Ring;
            Vector3 along = RigMath.Square(V[row + Across / 2] - V[row - Ring + Across / 2], default, new Vector3(0f, -1f, 0f));
            Vector3 n = N[row + Across / 2], side = RigMath.Square(V[row + Across - 1] - V[row], along, new Vector3(1f, 0f, 0f));
            float lively = 0.30f * Mathf.Min(Air * 0.15f, 1f);
            for (int i = 0; i < Threads; i++, at += 6)
            {
                float u = (i + 0.5f) / Threads * (Across - 1);
                int c = Mathf.Min((int)u, Across - 2);
                float f = u - c;
                Vector3 from = Between(row, c, f);
                Vector3 way = along + side * ((u / (Across - 1) - 0.5f) * 0.22f) + n * (lively * Mathf.Sin(Flutter * 1.3f + i * 1.7f));
                way.y -= 0.18f;
                Vector3 to = from + way * ((0.044f + 0.008f * ((i * 5) % 3)) * K);
                for (int e = 0; e < 3; e++) // three-sided, so that it is there from every side
                {
                    float x = e == 0 ? 0f : e == 1 ? 0.87f : -0.87f, y = e == 0 ? 1f : -0.5f;
                    Vector3 r = side * x + n * y;
                    V[at + e] = from + r * (0.0062f * K);
                    V[at + 3 + e] = to + r * (0.0046f * K);
                    N[at + e] = N[at + 3 + e] = r;
                    T[at + e] = T[at + 3 + e] = new Vector4(side.x, side.y, side.z, -1f);
                }
            }
        }

        Vector3 Between(int row, int c, float f)
        {
            Vector3 a = (V[row + c] + V[row + Ring - 1 - c]) * 0.5f, b = (V[row + c + 1] + V[row + Ring - 2 - c]) * 0.5f;
            return a + (b - a) * f;
        }
    }
}
