using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Moves the whale: around the island, along legs planned with room for all ninety metres of it, or resting in the air.
    /// Place and speed never jump, and heading, pitch and bank follow like something very heavy.</summary>
    public sealed class SkyWhaleFlight
    {
        /// <summary>A curve from one place and speed to another.</summary>
        public struct Leg
        {
            public Vector3 P0, V0, P1, V1;
            public float Seconds;

            public Leg(Vector3 p0, Vector3 v0, Vector3 p1, Vector3 v1, float seconds) { P0 = p0; V0 = v0; P1 = p1; V1 = v1; Seconds = Mathf.Max(seconds, 0.1f); }

            public Vector3 At(float t)
            {
                float s = t / Seconds, s2 = s * s, s3 = s2 * s;
                return P0 * (2f * s3 - 3f * s2 + 1f) + V0 * ((s3 - 2f * s2 + s) * Seconds) + P1 * (3f * s2 - 2f * s3) + V1 * ((s3 - s2) * Seconds);
            }

            public Vector3 Speed(float t)
            {
                float s = t / Seconds, s2 = s * s;
                return (P0 - P1) * ((6f * s2 - 6f * s) / Seconds) + V0 * (3f * s2 - 4f * s + 1f) + V1 * (3f * s2 - 2f * s);
            }
        }

        public enum Way { Rest, Round, Legs, Path }

        const float Brake = 1.15f; // how gently it stops
        const float Calmly = 23f, Rushing = 33f; // the further the way to somebody who calls, the more it hurries: nobody should wait much longer than half a minute
        float Rush => path.Stops ? Mathf.InverseLerp(Calmly, Rushing, haste) : 0f;
        readonly Queue<Leg> legs = new Queue<Leg>(8);
        SkyWhalePath path;
        SkyWhaleTrip trip;
        Task<SkyWhaleTrip> asked;
        Leg leg;
        float time, along, yawSpeed, pitchSpeed, bankSpeed, pace = 14.5f, haste = 14.5f, joinAt, turnOff, lead;

        public Way Mode { get; private set; }
        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public float Bank { get; private set; }
        /// <summary>Degrees a second to the right.</summary>
        public float Turning => yawSpeed;
        public Quaternion Rotation => Quaternion.Euler(Pitch, Yaw, Bank);
        public float RestYaw { get; private set; }
        /// <summary>Where on the round it is.</summary>
        public float U { get; private set; }
        /// <summary>Wished speed on the round.</summary>
        public float Cruise = 14.5f;
        /// <summary>Steepest bank. Lower with somebody on its back.</summary>
        public float Lean = 20f;

        public void PutAt(Vector3 at, float yaw)
        {
            legs.Clear();
            trip = null; asked = null; Answer = null;
            Mode = Way.Rest;
            Position = at; Velocity = Vector3.zero;
            Yaw = RestYaw = yaw;
            Pitch = Bank = yawSpeed = pitchSpeed = bankSpeed = 0f;
        }

        public void PutOnRound(float u)
        {
            legs.Clear();
            trip = null; asked = null; Answer = null;
            Mode = Way.Round;
            U = Mathf.Repeat(u, SkyWhaleRoute.Count);
            pace = Cruise;
            Position = SkyWhaleRoute.At(U);
            Velocity = SkyWhaleRoute.Slope(U).normalized * pace;
            Yaw = LandmarkMath.Yaw(Velocity);
            Pitch = Bank = yawSpeed = pitchSpeed = bankSpeed = 0f;
        }

        public void Step(float dt)
        {
            if (dt <= 0f) return;
            switch (Mode)
            {
                case Way.Round:
                    pace = Mathf.MoveTowards(pace, Cruise, dt * 1.1f);
                    // half a step ahead for the slope keeps the speed even in the bends
                    float half = pace * dt * 0.5f / Mathf.Max(SkyWhaleRoute.Slope(U).magnitude, 1f);
                    float was = U;
                    U = Mathf.Repeat(U + pace * dt / Mathf.Max(SkyWhaleRoute.Slope(U + half).magnitude, 1f), SkyWhaleRoute.Count);
                    if (asked != null && Mathf.Repeat(U - turnOff, SkyWhaleRoute.Count) < 1f && Mathf.Repeat(was - turnOff, SkyWhaleRoute.Count) >= 1f && TurnOff()) { Step(1e-4f); return; }
                    Position = SkyWhaleRoute.At(U);
                    Velocity = SkyWhaleRoute.Slope(U).normalized * pace;
                    break;
                case Way.Legs:
                    time += dt;
                    while (time >= leg.Seconds)
                    {
                        time -= leg.Seconds;
                        if (legs.Count > 0) { leg = legs.Dequeue(); continue; }
                        pace = leg.V1.magnitude;
                        Join(time);
                        return;
                    }
                    Position = leg.At(time);
                    Velocity = leg.Speed(time);
                    break;
                case Way.Path:
                    float left = path.Length - along, goal = path.Stops ? Mathf.Min(haste, Mathf.Sqrt(2f * Brake * Mathf.Lerp(1f, 1.85f, Rush) * Mathf.Max(left, 0f)) + 0.05f) : haste;
                    pace = Mathf.MoveTowards(pace, goal, dt * (goal < pace ? 6f : Mathf.Lerp(1.3f, 2.6f, Rush)));
                    along += pace * dt;
                    if (along >= path.Length)
                    {
                        if (!path.Stops) { Join((along - path.Length) / Mathf.Max(pace, 1f)); return; }
                        Position = path.At(path.Length, out _, out _);
                        Velocity = Vector3.zero;
                        Mode = Way.Rest;
                        break;
                    }
                    Position = path.At(along, out Vector3 way, out _);
                    Velocity = way * pace;
                    break;
                default:
                    Velocity = Vector3.zero;
                    break;
            }
            Turn(dt);
        }

        /// <summary>The way has ended on the round: go on there.</summary>
        void Join(float late)
        {
            Mode = Way.Round;
            U = joinAt;
            Position = SkyWhaleRoute.At(U);
            if (late > 1e-4f) Step(late); else Velocity = SkyWhaleRoute.Slope(U).normalized * pace;
        }

        void Turn(float dt)
        {
            float flat = Mathf.Sqrt(Velocity.x * Velocity.x + Velocity.z * Velocity.z);
            // when it almost hangs still, it turns to where it wants to look
            float aim = flat > 0.05f ? Mathf.LerpAngle(RestYaw, LandmarkMath.Yaw(Velocity), Mathf.InverseLerp(0.6f, 3f, flat)) : RestYaw;
            Yaw = Mathf.SmoothDampAngle(Yaw, aim, ref yawSpeed, 0.55f, 60f, dt);
            float nose = Mathf.Clamp(-Mathf.Atan2(Velocity.y, Mathf.Max(flat, 5f)) * Mathf.Rad2Deg * 0.9f, -38f, 38f);
            Pitch = Mathf.SmoothDamp(Pitch, nose, ref pitchSpeed, 0.8f, 60f, dt);
            float roll = Mathf.Clamp(-yawSpeed * flat * 0.10f, -Lean, Lean); // what a plane would do
            Bank = Mathf.SmoothDamp(Bank, roll, ref bankSpeed, 0.85f, 40f, dt);
        }

        // ---------------------------------------------------------------- plans
        /// <summary>A given list of legs, such as the dance of its awakening. Ends on the round at u.</summary>
        public void Follow(List<Leg> way, float u)
        {
            legs.Clear();
            foreach (var l in way) legs.Enqueue(l);
            leg = legs.Dequeue();
            time = 0f;
            Mode = Way.Legs;
            joinAt = u;
        }

        /// <summary>Called: it looks for a place beside the spot while it swims on, and turns off its round a moment later.
        /// Answer says how that went.</summary>
        public void Ask(Vector3 spot, float hurry)
        {
            if (Mode != Way.Round) return;
            haste = hurry;
            Answer = null;
            asker = spot;
            lead = 1.5f; // seconds until it is there, long enough to think
            Think();
        }

        void Think()
        {
            Vector3 spot = asker;
            float u = U;
            for (float t = 0f; t < lead; t += 0.19f) u += pace * 0.19f / Mathf.Max(SkyWhaleRoute.Slope(u).magnitude, 1f);
            turnOff = Mathf.Repeat(u, SkyWhaleRoute.Count);
            Vector3 at = SkyWhaleRoute.At(turnOff), way = SkyWhaleRoute.Slope(turnOff);
            asked = Task.Run(() => SkyWhaleTrip.Plan(at, way, spot));
        }

        Vector3 asker;

        /// <summary>null while it thinks, then whether it comes.</summary>
        public bool? Answer { get; private set; }
        /// <summary>Where it is going to rest, or rests.</summary>
        public SkyWhaleTrip Trip => trip;

        bool TurnOff()
        {
            if (!asked.IsCompleted) { lead = Mathf.Min(lead * 2f, 12f); Think(); return false; } // a slow machine: think again, from further on
            trip = asked.IsFaulted ? null : asked.Result;
            if (asked.IsFaulted) Debug.LogException(asked.Exception);
            asked = null;
            Answer = trip != null;
            if (trip != null) Go(trip.There, trip.Yaw);
            return trip != null;
        }

        /// <summary>The same without waiting, for tests.</summary>
        public bool Come(Vector3 spot, float hurry)
        {
            haste = hurry;
            trip = SkyWhaleTrip.Plan(Position, Velocity, spot);
            if (trip == null) return false;
            Go(trip.There, trip.Yaw);
            return true;
        }

        /// <summary>From its resting place back to the round.</summary>
        public void Leave(float speed)
        {
            if (Mode != Way.Rest || trip == null) return;
            haste = speed;
            joinAt = trip.JoinAt;
            Go(trip.Home, RestYaw);
        }

        void Go(SkyWhalePath way, float restYaw)
        {
            pace = Mode == Way.Rest ? 0f : LandmarkMath.Flat(Velocity).magnitude;
            legs.Clear();
            path = way;
            if (way.Stops && haste >= Calmly) haste = Mathf.Clamp(way.Length / 18f, haste, Rushing);
            along = 0f;
            Mode = Way.Path;
            RestYaw = restYaw;
        }
    }

    /// <summary>A visit: the way to a resting place beside somebody and the way home from there. Works anywhere, also on another thread.</summary>
    public sealed class SkyWhaleTrip
    {
        /// <summary>Metres of the tightest turn.</summary>
        const float Radius = 82f;

        public SkyWhalePath There, Home;
        public Vector3 Rest;
        public float Yaw, JoinAt;
        /// <summary>+1 when the one who called stands to its right.</summary>
        public int Side;

        struct Berth { public Vector3 At; public float Yaw, Cost; public int Side; }

        /// <summary>Where the spot lies in the axes of the resting whale: beside its eye.</summary>
        public static Vector3 Beside(int side) => new Vector3(side * 24f, 0f, 25f);

        /// <summary>Finds a place to hang still beside a spot where somebody waits: close, low, with a free way in and out. null when there is none.</summary>
        public static SkyWhaleTrip Plan(Vector3 from, Vector3 velocity, Vector3 spot)
        {
            float now = LandmarkMath.Yaw(velocity), climb = Mathf.Clamp(velocity.y / Mathf.Max(LandmarkMath.Flat(velocity).magnitude, 0.1f), -0.5f, 0.5f);
            var path = new SkyWhalePath { Stops = true };
            var berths = new List<Berth>(32);
            for (int i = 0; i < 16; i++)
            for (int s = -1; s <= 1; s += 2)
            {
                float y = i * 22.5f;
                Vector3 at = spot - Quaternion.Euler(0f, y, 0f) * Beside(s);
                at.y = SkyWhaleRoute.Lowest(at.x, at.z, y, 13f); // above the trees
                float far = float.MaxValue;
                for (int w = 0; w < 4; w++) if (path.Set(from, now, 0f, at, y, 42f, Radius, w, climb, -0.1f)) far = Mathf.Min(far, path.Length);
                berths.Add(new Berth { At = at, Yaw = y, Side = s, Cost = at.y + far * 0.05f });
            }
            berths.Sort((a, b) => a.Cost.CompareTo(b.Cost));
            var home = new SkyWhalePath();
            foreach (var b in berths)
            {
                if (b.At.y - spot.y > 92f) continue; // no breath reaches that high
                if (!Shortest(path, from, now, 0f, b.At, b.Yaw, 42f, climb, -0.1f, 12f, 20f)) continue;
                if (!Return(home, b.At, b.Yaw, 30f, 0.22f, out float join)) continue; // no way out: do not go in
                return new SkyWhaleTrip { There = path, Home = home, Rest = b.At, Yaw = b.Yaw, Side = b.Side, JoinAt = join };
            }
            return null;
        }

        /// <summary>The shortest free way onto the round.</summary>
        static bool Return(SkyWhalePath path, Vector3 at, float yaw, float outward, float rise, out float join)
        {
            float near = SkyWhaleRoute.Nearest(at), bar = 0f;
            join = 0f;
            for (int tries = 0; tries < 10; tries++)
            {
                // the next longer one
                float best = float.MaxValue, u = 0f;
                for (int i = 0; i < 30; i++)
                {
                    float v = Mathf.Repeat(near + i * 0.2f, SkyWhaleRoute.Count), to = LandmarkMath.Yaw(SkyWhaleRoute.Slope(v)), far = float.MaxValue;
                    Vector3 goal = SkyWhaleRoute.At(v);
                    for (int w = 0; w < 4; w++) if (path.Set(at, yaw, outward, goal, to, 0f, Radius, w, rise, 0f)) far = Mathf.Min(far, path.Length);
                    if (far <= bar + 4f || far >= best) continue;
                    best = far; u = v;
                }
                if (best == float.MaxValue) return false;
                bar = best;
                Vector3 on = SkyWhaleRoute.Slope(u);
                if (!Shortest(path, at, yaw, outward, SkyWhaleRoute.At(u), LandmarkMath.Yaw(on), 0f, rise, on.y / LandmarkMath.Flat(on).magnitude, 11.5f, 15f)) continue;
                join = u;
                return true;
            }
            return false;
        }

        /// <summary>Tries the four ways to turn, shortest first, until one is free. Leaves it in path.</summary>
        static bool Shortest(SkyWhalePath path, Vector3 from, float yaw, float outward, Vector3 to, float yawTo, float inward, float rise, float riseTo, float room, float lean)
        {
            float bar = -1f;
            for (int tries = 0; tries < 4; tries++)
            {
                float best = float.MaxValue;
                int way = -1;
                for (int w = 0; w < 4; w++)
                {
                    if (!path.Set(from, yaw, outward, to, yawTo, inward, Radius, w, rise, riseTo) || path.Length <= bar || path.Length >= best) continue;
                    best = path.Length; way = w;
                }
                if (way < 0) return false;
                bar = best;
                path.Set(from, yaw, outward, to, yawTo, inward, Radius, way, rise, riseTo);
                if (path.Clear(room, lean)) return true;
            }
            return false;
        }
    }
}
