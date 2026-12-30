using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The river bed as the water sees it: how high, wide, fast and wild it runs, where it falls, and how it fills when the sluice opens.</summary>
    public sealed class RiverCourse
    {
        /// <summary>How far the river sinks when the sluice is shut. The same number as in Island.RiverAt.</summary>
        public const float Sink = 1.15f;
        const float Step = 0.75f;

        public struct Row
        {
            public Vector3 Centre, Along;   // Centre.y is the full river's level
            public float S;                 // metres from the first river point
            public float Left, Right;       // metres from the centre to just inside the banks
            public float Lift;              // extra height right behind the open gate, where the lake pushes through
            public float Drain;             // how much deeper the last water settles when the river is dry
            public float Speed, White;      // metres a second; 0 smooth .. 1 rapids
            public float Floor;             // how deep the bed lies under the full river
            public float Pool;              // 0 shallow and quick .. 1 deep and calm: the river changes between the two all the way
        }

        public readonly Row[] Rows;
        public readonly int Lip, Foot;      // rows where the waterfall starts and lands
        public readonly float Length;
        readonly IslandData.RiverPoint[] m_Points;
        readonly float[] m_S;
        readonly float m_Lake;

        // the water front that runs down after the sluice opens
        const float EdgePace = 36f, EdgeRun = 12f; // the river above the fall keeps rising while the first water is still in the air. Also in SwRiver.shader
        float m_Clock = -1f;

        // the little stream that runs down the bed as soon as the gate lets water through. It never gets as far as the fall
        const float SeepEnd = 19.5f;
        /// <summary>How strong it is 0..1, how many metres it has come, and how high the water squeezes out under the gate.</summary>
        public float Seep { get; private set; }
        public float SeepFront { get; private set; }
        public float Gush { get; private set; }

        /// <summary>The river of the running game, null while there is no water.</summary>
        public static RiverCourse Current { get; internal set; }

        public float Fill { get; private set; }
        /// <summary>Metres the water front has come.</summary>
        public float Front { get; private set; }
        /// <summary>Seconds since water first went over the edge of the waterfall.</summary>
        public float FallAge { get; private set; }
        public float LipS => Rows[Lip].S;
        public float FootS => Rows[Foot].S;

        /// <summary>The river's first point lies right at the dam, the last one out in the sea.</summary>
        public RiverCourse(IslandData data, Vector3 fall)
        {
            m_Points = data.river;
            m_Lake = data.lakeLevel;
            int n = m_Points.Length;
            m_S = new float[n];
            for (int i = 1; i < n; i++) m_S[i] = m_S[i - 1] + Mathf.Sqrt(Square(m_Points[i].x - m_Points[i - 1].x) + Square(m_Points[i].z - m_Points[i - 1].z));
            Length = m_S[n - 1];

            var rows = new List<Row>();
            for (float s = 0f; s < Length; s += Step)
            {
                Vector3 c = At(s, out float w);
                if (c.y < -0.35f) break; // under the sea from here on
                Vector3 along = At(s + 1.6f, out _) - At(s - 1.6f, out _);
                along.y = 0f;
                var row = new Row { Centre = c, Along = along.normalized, S = s };
                Vector3 side = Side(row.Along);
                row.Left = Bank(c, -side, w);
                row.Right = Bank(c, side, w);
                row.Lift = Mathf.Max(0f, m_Lake - 0.03f - c.y) * (1f - Smooth(0f, 4.5f, s));
                rows.Add(row);
            }
            Rows = rows.ToArray();
            FindFall(fall, out Lip, out Foot);
            KeepRowsApart();
            FindPools();
            FindPuddles();
            FindSpeed();
        }

        static float Square(float v) => v * v;
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        /// <summary>To the right when looking downstream.</summary>
        public static Vector3 Side(Vector3 along) => new Vector3(along.z, 0f, -along.x);

        Vector3 At(float s, out float width)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int i = 0;
            while (i < m_S.Length - 2 && m_S[i + 1] < s) i++;
            float t = Mathf.InverseLerp(m_S[i], m_S[i + 1], s);
            var a = m_Points[i];
            var b = m_Points[i + 1];
            width = Mathf.Lerp(a.w, b.w, t);
            return new Vector3(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), Mathf.Lerp(a.z, b.z, t));
        }

        // Walks from the middle until the ground rises well above the water.
        static float Bank(Vector3 c, Vector3 side, float width)
        {
            float most = width * 0.5f + 3f;
            for (float d = width * 0.25f; d < most; d += 0.25f)
                if (Island.Height(c.x + side.x * d, c.z + side.z * d) > c.y + 0.30f) return d + 0.35f;
            return most;
        }

        void FindFall(Vector3 near, out int lip, out int foot)
        {
            int steepest = 1;
            float best = 0f;
            for (int i = 1; i < Rows.Length; i++)
            {
                float drop = Rows[i - 1].Centre.y - Rows[i].Centre.y;
                if (drop > best && Square(Rows[i].Centre.x - near.x) + Square(Rows[i].Centre.z - near.z) < 400f) { best = drop; steepest = i; }
            }
            lip = foot = steepest;
            const float gentle = 0.30f * Step;
            while (lip > 1 && Rows[lip - 1].Centre.y - Rows[lip].Centre.y > gentle) lip--;
            while (foot < Rows.Length - 2 && Rows[foot].Centre.y - Rows[foot + 1].Centre.y > gentle) foot++;
        }

        // On the inside of a bend neighbouring rows must not cross.
        void KeepRowsApart()
        {
            for (int i = 1; i < Rows.Length - 1; i++)
            {
                float turn = Vector3.SignedAngle(Rows[i - 1].Along, Rows[i + 1].Along, Vector3.up) * Mathf.Deg2Rad;
                if (Mathf.Abs(turn) < 1e-3f) continue;
                float radius = 2f * Step / Mathf.Abs(turn) * 0.85f;
                if (turn > 0f) Rows[i].Right = Mathf.Min(Rows[i].Right, radius); else Rows[i].Left = Mathf.Min(Rows[i].Left, radius);
            }
            for (int pass = 0; pass < 3; pass++)
                for (int i = 1; i < Rows.Length - 1; i++)
                {
                    Rows[i].Left = (Rows[i - 1].Left + 2f * Rows[i].Left + Rows[i + 1].Left) * 0.25f;
                    Rows[i].Right = (Rows[i - 1].Right + 2f * Rows[i].Right + Rows[i + 1].Right) * 0.25f;
                }
        }

        // Calm and quick water take turns, every dozen metres or so. Under the fall and at the mouth it is deep.
        void FindPools()
        {
            for (int i = 0; i < Rows.Length; i++)
            {
                float s = Rows[i].S, wave = 0.5f + 0.5f * Mathf.Sin(s * 0.265f + 1.6f * Mathf.Sin(s * 0.071f + 0.6f));
                float pool = Smooth(0.18f, 0.72f, wave);
                pool = Mathf.Max(pool, Smooth(13f, 4f, Mathf.Abs(s - Rows[Foot].S - 5f)));
                Rows[i].Pool = Mathf.Max(pool, Smooth(1.2f, 0.2f, Rows[i].Centre.y));
            }
        }

        // The bed runs down evenly, so the last water is told where to stay: a small pool every now and then, the largest under the fall.
        void FindPuddles()
        {
            var stays = new float[Rows.Length]; // metres of water left over the deepest line of the bed
            float at = 8f;
            for (int k = 0; at < Length; k++)
            {
                Puddle(stays, at, Mathf.Lerp(2.6f, 5.2f, Mathf.Repeat(k * 0.618f, 1f)), Mathf.Lerp(0.14f, 0.20f, Mathf.Repeat(k * 0.755f, 1f)));
                at += Mathf.Lerp(13f, 27f, Mathf.Repeat(k * 0.437f, 1f));
            }
            Puddle(stays, Rows[Foot].S + 2.5f, 5.5f, 0.20f);
            for (int i = 0; i < Rows.Length; i++)
            {
                Vector3 c = Rows[i].Centre, side = Side(Rows[i].Along);
                float bed = 100f;
                for (float d = -1.5f; d <= 1.5f; d += 0.5f) bed = Mathf.Min(bed, Island.Height(c.x + side.x * d, c.z + side.z * d));
                Rows[i].Drain = Mathf.Max(0f, c.y - Sink - (bed - 0.10f + stays[i]));
                Rows[i].Floor = Mathf.Clamp(c.y - bed, 0.2f, 3f);
            }
        }

        void Puddle(float[] stays, float at, float half, float deep)
        {
            for (int i = 0; i < stays.Length; i++)
            {
                float t = (Rows[i].S - at) / half, b = Mathf.Max(0f, 1f - t * t);
                stays[i] = Mathf.Max(stays[i], (0.10f + deep) * b * b);
            }
        }

        void FindSpeed()
        {
            int n = Rows.Length;
            var slope = new float[n];
            for (int i = 0; i < n; i++)
            {
                int a = Mathf.Max(i - 4, 0), b = Mathf.Min(i + 4, n - 1);
                if (i <= Lip) b = Mathf.Min(b, Lip);
                if (i >= Foot) a = Mathf.Max(a, Foot);
                slope[i] = i > Lip && i < Foot ? 0.2f : Mathf.Max(0f, Rows[a].Centre.y - Rows[b].Centre.y) / Mathf.Max(Rows[b].S - Rows[a].S, 0.5f);
            }
            for (int i = 0; i < n; i++)
            {
                float width = Mathf.Max(Rows[i].Left + Rows[i].Right - 0.7f, 2f), narrow = Mathf.Clamp(6.6f / width, 0.3f, 1.7f);
                float speed = narrow * (0.75f + 5.5f * Mathf.Sqrt(slope[i])) * Mathf.Lerp(1.4f, 0.72f, Rows[i].Pool);
                speed = Mathf.Lerp(speed, 4.2f, Smooth(7f, 0f, Mathf.Abs(Rows[Lip].S - Rows[i].S)) * (i <= Lip ? 1f : 0f)); // hurries toward the edge
                float after = i >= Foot ? Mathf.Exp(-(Rows[i].S - Rows[Foot].S) / 5f) : 0f;
                Rows[i].Speed = Mathf.Clamp(speed, 0.35f, 4.5f);
                Rows[i].White = Mathf.Clamp01(Smooth(0.045f, 0.13f, slope[i]) * Mathf.Min(narrow, 1.2f) + 0.8f * Smooth(6.5f, 1f, Rows[i].S) + after
                    + 0.16f * (1f - Rows[i].Pool) * Smooth(0.6f, 2f, Rows[i].Centre.y));
            }
        }

        // ---------------------------------------------------------------- filling
        /// <summary>Lets the front run. Fill comes from the sluice, which opens slowly: a sudden jump means a loaded game, whose river runs already.</summary>
        public void Flow(float fill, float dt)
        {
            fill = Mathf.Clamp01(fill);
            if (fill < 0.001f) m_Clock = -1f;
            else if (fill > 0.98f && Fill < 0.5f) m_Clock = 1000f;
            else m_Clock = Mathf.Max(m_Clock, 0f) + dt;
            Fill = fill;
            float lip = LipS;
            if (m_Clock < 0f) { Front = -20f; FallAge = 0f; return; }
            Front = FrontAt(m_Clock, lip, lip, Length);
            FallAge = Mathf.Max(0f, m_Clock - lip / EdgePace);
        }

        /// <summary>Metres the first water has come, so many seconds after the river began to fill. It drops over the fall, runs down the
        /// meadow at a pace one can follow with the eye, reaches the mill, and hurries on to the sea.</summary>
        public static float FrontAt(float seconds, float lip, float foot, float length)
        {
            const float fall = 1.6f, meadow = 78f, easy = 17f;
            float t = seconds - lip / EdgePace;
            if (t < 0f) return Mathf.Max(seconds, 0f) * EdgePace;
            if (t < fall) return Mathf.Lerp(lip, foot, t / fall);
            t -= fall;
            float run = t * easy;
            if (run > meadow) run = meadow + (run - meadow) / easy * 44f;
            return Mathf.Min(foot + run, length + 14f);
        }

        /// <summary>The gate lets water through under its edge: gap = how many metres high. 0 while it is shut.</summary>
        public void Leak(float gap, float dt)
        {
            bool on = gap > 0.02f;
            float want = on ? Mathf.Lerp(0.4f, 1f, Mathf.InverseLerp(0.02f, 0.7f, gap)) : 0f;
            Seep = Mathf.MoveTowards(Seep, want, dt * (want > Seep ? 0.7f : 0.10f)); // what has run out soaks away slowly
            Gush = Mathf.MoveTowards(Gush, on ? Mathf.Min(gap + 0.12f, 1.8f) : 0f, dt * 2.6f); // up to the edge of the gate, or one would look into the empty bed behind the water
            if (on) SeepFront = Mathf.Min(SeepFront + dt * (1.4f + 2.4f * Seep), SeepEnd);
            else if (Seep <= 0f) SeepFront = 0f;
        }

        /// <summary>How high the little stream stands over the lowest line of the bed. Below 0 where there is none.</summary>
        float SeepOver(float s)
        {
            if (Seep < 0.004f) return -1f;
            return 0.34f * Seep * (1f - Smooth(SeepFront - 5f, SeepFront, s)) - 0.05f + 0.92f * Gush * Mathf.Exp(-Mathf.Max(s - 1.2f, 0f) / 2.3f);
        }

        // the same sums as in SwRiver.shader
        /// <summary>How full the river is at a spot, 0..1: ahead of the front it is still dry.</summary>
        public float FillAt(float s)
        {
            float front = AboveFall(s) ? Front + Mathf.Min(FallAge * EdgePace, EdgeRun) : Front;
            return Mathf.Max(Fill * (1f - Smooth(front - 9f, front + 1f, s)), Basin(s));
        }

        /// <summary>The pool under the fall is full a moment after the first water has landed, long before the rest of the river. Otherwise the fall would end on dry pebbles beside it.</summary>
        float Basin(float s) => AboveFall(s) ? 0f : Smooth(1.3f, 2.6f, FallAge) * (1f - Smooth(6f, 13f, s - FootS));

        /// <summary>How strongly the water runs at a spot, 0..1, the little stream in the dry bed included.</summary>
        public float RunAt(float s) => Mathf.Max(FillAt(s), SeepOver(s) > 0.08f ? 0.55f * Seep : 0f);

        bool AboveFall(float s) => s < LipS + 1.2f;

        float Level(float y, float lift, float drain, float floor, float s)
        {
            float f = FillAt(s);
            return Mathf.Max(y + lift * f - (1f - f) * Sink - drain * (1f - Smooth(0f, 0.3f, f)), y - floor + SeepOver(s));
        }

        /// <summary>Closest point of the river line: metres along it, and the full river's level there as Island knows it.</summary>
        public void Nearest(float x, float z, out float s, out float level)
        {
            float best = float.MaxValue;
            s = level = 0f;
            for (int i = 0; i < m_Points.Length - 1; i++)
            {
                float ax = m_Points[i].x, az = m_Points[i].z, dx = m_Points[i + 1].x - ax, dz = m_Points[i + 1].z - az;
                float t = Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / Mathf.Max(dx * dx + dz * dz, 1e-5f));
                float d = Square(x - ax - dx * t) + Square(z - az - dz * t);
                if (d >= best) continue;
                best = d;
                s = Mathf.Lerp(m_S[i], m_S[i + 1], t);
                level = Mathf.Lerp(m_Points[i].y, m_Points[i + 1].y, t);
            }
        }

        public Vector3 PointAt(float s)
        {
            Vector3 p = At(s, out _);
            p.y = LevelAt(s);
            return p;
        }

        int RowAt(float s) => Mathf.Clamp(Mathf.FloorToInt(s / Step), 0, Rows.Length - 2);

        /// <summary>Metres from the dam of the closest point of the river.</summary>
        public float Near(Vector3 p) { Nearest(p.x, p.z, out float s, out _); return s; }
        /// <summary>Which way the water runs, level.</summary>
        public Vector3 AlongAt(float s) => Rows[RowAt(s)].Along;
        /// <summary>The full river's surface.</summary>
        public float FullAt(float s) => At(s, out _).y;
        /// <summary>0 shallow and quick .. 1 deep and calm.</summary>
        public float PoolAt(float s) => Rows[RowAt(s)].Pool;
        /// <summary>Metres to the right of the middle.</summary>
        public float AsideOf(float s, Vector3 p) => Vector3.Dot(p - At(s, out _), Side(AlongAt(s)));
        /// <summary>Metres from the middle to the edges of the river's surface.</summary>
        public void BanksAt(float s, out float left, out float right)
        {
            int i = RowAt(s);
            float t = Mathf.Clamp01((s - Rows[i].S) / Step);
            left = Mathf.Lerp(Rows[i].Left, Rows[i + 1].Left, t);
            right = Mathf.Lerp(Rows[i].Right, Rows[i + 1].Right, t);
        }

        /// <summary>How far the waves that stand over the shallows lift the surface, d metres right of the middle. The same sums as Standing in SwRiver.shader.</summary>
        public float WavesAt(float s, float d) =>
            Rows[RowAt(s)].White * FillAt(s) * (0.055f * Mathf.Sin(s * 2.3f + Mathf.Sin(d * 1.1f) * 0.9f) + 0.040f * Mathf.Sin(s * 3.9f - d * 1.7f + 1.3f) + 0.030f * Mathf.Sin(s * 1.1f + d * 2.3f));
        /// <summary>Metres a second the full river runs here.</summary>
        public float SpeedAt(float s) => Rows[RowAt(s)].Speed;

        /// <summary>Where the water really stands right now, front and puddles included.</summary>
        public float LevelAt(float s)
        {
            int i = RowAt(s);
            if (i >= Lip && i < Foot) // nobody swims on falling water: here is the edge above, and right after it the pool below
            {
                Row r = Rows[AboveFall(s) ? Lip : Foot];
                return Level(r.Centre.y, r.Lift, r.Drain, r.Floor, s);
            }
            float t = Mathf.Clamp01((s - Rows[i].S) / Step);
            return Level(Mathf.Lerp(Rows[i].Centre.y, Rows[i + 1].Centre.y, t), Mathf.Lerp(Rows[i].Lift, Rows[i + 1].Lift, t), Mathf.Lerp(Rows[i].Drain, Rows[i + 1].Drain, t),
                Mathf.Lerp(Rows[i].Floor, Rows[i + 1].Floor, t), s);
        }

        /// <summary>The surface one sees at a spot of the river: the running front, the puddles and the sea in the river's mouth.</summary>
        public float SurfaceAt(float x, float z)
        {
            Nearest(x, z, out float s, out _);
            float seen = LevelAt(s);
            return seen < 0.7f ? Mathf.Max(seen, SeaWaves.Height(x, z)) : seen;
        }
    }
}
