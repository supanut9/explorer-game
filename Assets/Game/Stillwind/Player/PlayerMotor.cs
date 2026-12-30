using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The numbers that decide how moving feels. Metres, seconds and degrees.</summary>
    [Serializable]
    public sealed class PlayerFeel
    {
        [Header("On foot")]
        public float walk = 1.9f;
        public float run = 5.2f, sprint = 7.6f;
        [Tooltip("Speeding up and stopping, in m/s per second.")] public float push = 26f, brake = 32f;
        [Tooltip("How sharply the path can bend, in degrees a second, when strolling and when sprinting.")] public float turnSlow = 900f, turnFast = 330f;

        [Header("In the air")]
        [Tooltip("Upward speed of a jump. 7.2 carries 1.3 m high.")] public float jump = 7.2f;
        public float gravityUp = 20f, gravityDown = 27f, airControl = 15f, fallMax = 26f;
        [Tooltip("Seconds a jump still counts after an edge, and before the ground.")] public float coyote = 0.12f, buffer = 0.14f;

        [Header("Gliding")]
        public float glideSlow = 9f;
        public float glideTrim = 10.5f, glideFast = 15f, glideSink = 1.5f, glideBank = 42f;
        [Tooltip("Degrees a second at full bank.")] public float glideTurn = 80f;

        [Header("In the water")]
        public float swim = 1.7f;
        public float crawl = 2.9f;
    }

    /// <summary>What the player wants this frame.</summary>
    struct Wish
    {
        /// <summary>Where to go in the world, length 0..1.</summary>
        public Vector3 Move;
        public Vector2 Stick;
        /// <summary>Yaw of the camera, in degrees.</summary>
        public float View;
        public bool Sprint, Stroll, Jump, JumpHeld;
    }

    /// <summary>Moves the player: walking, jumping and falling here, gliding and swimming in the files next to it.
    /// Position is always the feet. On the ground Velocity is relative to the ground, which may itself be moving.</summary>
    sealed partial class PlayerMotor
    {
        public readonly PlayerBody Body;
        readonly PlayerFeel m_Feel;

        public Vector3 Position, Velocity;
        /// <summary>Velocity of the ground under the feet, for boats, lifts and whales.</summary>
        public Vector3 Frame { get; private set; }
        public float Yaw, TurnRate;
        public MoveState State { get; private set; } = MoveState.Ground;
        public Footing Floor { get; private set; }
        /// <summary>Slipping down something too steep to stand on.</summary>
        public bool Sliding { get; private set; }
        /// <summary>Heels in the ground because the stick went the other way.</summary>
        public bool Skidding { get; private set; }
        /// <summary>The feet are here, but the eye still sees the body this much lower or higher: it melts away after every step.</summary>
        public float StepOffset { get; private set; }
        public float AirTime { get; private set; }
        public float GroundTime { get; private set; }
        /// <summary>Metres of water around the legs.</summary>
        public float Wading { get; private set; }
        /// <summary>Metres of air under the feet, known while in the air.</summary>
        public float Clearance { get; private set; }
        /// <summary>Fell out of the world or got stuck for good. Somebody has to call Teleport.</summary>
        public bool Lost { get; private set; }
        public Vector3 SafeSpot { get; private set; }
        public float SafeYaw { get; private set; }
        public Vector3 WorldVelocity => State == MoveState.Ground ? Velocity + Frame : Velocity;

        public event Action Jumped, Vaulted, Skidded, GliderOpened, GliderClosed, LeftWater;
        /// <summary>How hard, in m/s.</summary>
        public event Action<float> Landed, EnteredWater, Bumped;

        float m_StepSpeed, m_JumpWish, m_Coyote, m_Grip, m_Wedged, m_Caught, m_Buried, m_SafeTime, m_FaceTime, m_FaceYaw, m_WalkTime, m_Loose;
        bool m_Rising, m_Leapt, m_Thrown, m_Skid, m_GroundMoved, m_JustLanded, m_Vaulted;
        float m_Vault;        // seconds left of getting over an edge
        float m_Against;      // seconds of swimming on against something
        float m_Drip;         // seconds left of the slow first steps after climbing out of the water
        Vector3 m_VaultWay;
        Vector3 m_Drift, m_WalkTo, m_Before, m_SpareSpot, m_LooseAt, m_Crack = Vector3.down * 1e4f;
        float m_SpareYaw;
        Transform m_On;
        Vector3 m_OnPoint, m_OnWorld;
        Quaternion m_OnTurn;

        public PlayerMotor(PlayerBody body, PlayerFeel feel) { Body = body; m_Feel = feel; }

        // ---------------------------------------------------------------- orders from outside
        public void Teleport(Vector3 feet, float yaw)
        {
            FoldGlider(false);
            Position = feet;
            Yaw = yaw;
            Velocity = Frame = m_Drift = Vector3.zero;
            TurnRate = StepOffset = m_StepSpeed = AirTime = m_Coyote = m_JumpWish = m_Caught = m_Buried = m_Grip = m_Vault = m_Against = m_Drip = m_SafeTime = m_FaceTime = m_WalkTime = 0f;
            Sliding = Skidding = m_Skid = Lost = m_Rising = m_Thrown = m_Vaulted = false;
            m_On = null;
            SafeSpot = m_SpareSpot = feet; // also when it is in the water
            SafeYaw = m_SpareYaw = yaw;
            State = MoveState.Air;
            Body.Touchable = true;
            Physics.SyncTransforms();
            Body.Hover(PlayerBody.Step(Position));
            Body.Free(ref Position);
            if (Submerged(Position)) { StartSwimming(); return; }
            if (Body.Probe(Position, 1.6f, out Footing f) && !f.Steep) { Position.y = f.Y; Stand(f); }
            else Body.Hover(PlayerBody.StepAir);
            SafeSpot = m_SpareSpot = Position;
        }

        /// <summary>Thrown into the air by a mushroom, a swing or a snowball.</summary>
        public void Launch(Vector3 velocity)
        {
            FoldGlider(true);
            Takeoff();
            Velocity = velocity;
            m_Drift = Vector3.zero;
            m_Thrown = true;
            m_Rising = false;
            m_Coyote = 0f;
            Position.y += 0.02f;
        }

        /// <summary>Something else moves the player from now on.</summary>
        public void Grab()
        {
            FoldGlider(true);
            State = MoveState.Attached;
            Body.Touchable = false;
            Velocity = Frame = m_Drift = Vector3.zero;
            StepOffset = m_StepSpeed = TurnRate = 0f;
            Sliding = Skidding = m_Skid = false;
            m_On = null;
        }

        /// <summary>Where that something has put the player.</summary>
        public void Carried(Vector3 feet, float yaw, float dt)
        {
            Vector3 moved = feet - Position;
            float turned = Mathf.DeltaAngle(Yaw, yaw);
            Position = feet;
            Yaw = yaw;
            if (dt < 1e-5f) return;
            Velocity = RigMath.To(Velocity, Vector3.ClampMagnitude(moved * (1f / dt), 40f), 0.05f, dt);
            TurnRate = RigMath.To(TurnRate, turned / dt, 0.05f, dt);
        }

        public void LetGo(Vector3 velocity)
        {
            if (State != MoveState.Attached) return;
            Takeoff();
            Velocity = velocity;
            m_Thrown = velocity.sqrMagnitude > 4f;
            m_Rising = false;
            m_Coyote = 0f;
            Physics.SyncTransforms();
            Vector3 free = Position;
            Body.Hover(PlayerBody.Step(Position));
            Body.Free(ref free);
            if ((free - Position).sqrMagnitude < 1f) Position = free;
            if (Submerged(Position)) { StartSwimming(); return; }
            if (velocity.y < 1f && Body.Probe(Position, 0.4f, out Footing f) && !f.Steep)
            {
                Settle(Position, f, 0f);
                Stand(f);
                // let go at rest is at rest on this ground, even when the ground is a whale at full speed
                m_JustLanded = velocity.sqrMagnitude > 0.01f;
                StepOnto(f.Collider != null ? f.Collider.transform : null);
            }
            else Body.Hover(PlayerBody.StepAir);
        }

        /// <summary>Turn this way while the player does not steer.</summary>
        public void Face(float yaw) { m_FaceYaw = yaw; m_FaceTime = 0.08f; }
        /// <summary>Walk like this while the player does not steer, in m/s.</summary>
        public void StepTo(Vector3 velocity) { m_WalkTo = velocity; m_WalkTime = 0.06f; }

        // ---------------------------------------------------------------- every frame
        public void Tick(float dt, in Wish w)
        {
            if (State == MoveState.Attached || dt <= 0f || Lost) { m_JumpWish = 0f; return; }
            dt = Mathf.Min(dt, 0.05f);
            if (m_GroundMoved) { Physics.SyncTransforms(); m_GroundMoved = false; }
            m_JumpWish = w.Jump ? m_Feel.buffer : m_JumpWish - dt;
            m_Grip -= dt;
            m_FaceTime -= dt;
            m_WalkTime -= dt;
            m_Before = Position;
            switch (State)
            {
                case MoveState.Ground: if (Sliding) Slip(dt, w); else Walk(dt, w); break;
                case MoveState.Air: Fall(dt, w); break;
                case MoveState.Glide: Soar(dt, w); break;
                case MoveState.Swim: Paddle(dt, w); break;
            }
            float offset = StepOffset;
            RigMath.Follow(ref offset, ref m_StepSpeed, 0f, 0.055f, dt);
            StepOffset = offset;
            Wading = State == MoveState.Swim ? 0f : Mathf.Max(0f, WaterSurface.Depth(Position));
            Watch(dt);
            StepOnto(State == MoveState.Ground && Floor.Collider != null ? Floor.Collider.transform : null);
        }

        /// <summary>Nobody falls out of this world, and nobody stays stuck in it.</summary>
        void Watch(float dt)
        {
            if (float.IsNaN(Position.x + Position.y + Position.z)) { Position = SafeSpot; Velocity = Vector3.zero; Lost = true; return; }
            if (Position.y < -20f) { Lost = true; return; }
            // Falling without getting anywhere: wedged between rocks. Let the next jump count, and give up after a while.
            bool still = State == MoveState.Air && (Position - m_Before).sqrMagnitude < 0.09f * dt * dt && AirTime > 0.2f;
            m_Caught = still ? m_Caught + dt : 0f;
            if (m_Caught > 0.3f) { m_Coyote = 0.2f; m_Thrown = false; Velocity = Vector3.down; }
            // Slipping and falling by turns on one spot is the same. There one can stand.
            if (State != MoveState.Air && !(State == MoveState.Ground && Sliding) || (Position - m_LooseAt).sqrMagnitude > 0.09f) { m_LooseAt = Position; m_Loose = 0f; }
            else if ((m_Loose += dt) > 1.2f) { m_Loose = 0f; m_Crack = Position; m_Grip = 0.8f; Sliding = false; Velocity = Vector3.zero; }
            m_Buried = m_Depth > 0.06f ? m_Buried + dt : 0f;
            m_Depth = 0f;
            if (m_Caught > 4f || m_Buried > 1.5f) { Lost = true; return; }

            if (State != MoveState.Ground || Sliding || m_Grip > 0f || Floor.Normal.y < 0.8f || Frame.sqrMagnitude > 0.0025f || Wading > 0.4f) return;
            m_SafeTime += dt;
            if (m_SafeTime < 0.8f) return;
            m_SafeTime = 0f;
            SafeSpot = m_SpareSpot; // the one before the last: the last may be right at an edge
            SafeYaw = m_SpareYaw;
            m_SpareSpot = Position;
            m_SpareYaw = Yaw;
        }
        float m_Depth;

        void Unstick(ref Vector3 p) => m_Depth = Mathf.Max(m_Depth, Body.Free(ref p));

        // ---------------------------------------------------------------- on foot
        void Walk(float dt, in Wish w)
        {
            GroundTime += dt;
            m_Drip = Mathf.Max(0f, m_Drip - dt);
            if (m_JumpWish > 0f) { Jump(); Fall(dt, w); return; }

            float push = Mathf.Min(w.Move.magnitude, 1f);
            bool steered = push > 0.02f;
            Vector3 way = steered ? w.Move.normalized : Vector3.zero, flat = RigMath.Flat(Velocity);
            WindingStair stair = steered ? WindingStair.At(Position) : null;
            if (stair != null) way = stair.Round(Position, way);
            float speed = flat.magnitude, top = 0f;
            if (steered) top = stair != null && Comfort.CalmCamera ? Mathf.Min(Pace(push, w), 2.5f) : Pace(push, w); // the view goes round with the climber
            else if (m_WalkTime > 0f && m_WalkTo.sqrMagnitude > 0.01f) { top = m_WalkTo.magnitude; way = m_WalkTo * (1f / top); }
            bool go = top > 0f;
            Vector3 going = speed > 0.05f ? flat * (1f / speed) : go ? way : RigMath.Heading(Yaw);

            float off = go ? Vector3.SignedAngle(going, way, Vector3.up) : 0f;
            if (!go) m_Skid = false;
            else if (!m_Skid && speed > 3.4f && Mathf.Abs(off) > 118f) { m_Skid = true; Skidded?.Invoke(); }
            Skidding = m_Skid;
            if (m_Skid)
            {
                speed -= 40f * dt;
                if (Mathf.Abs(off) < 70f || speed < 1.2f) { m_Skid = false; going = way; speed = Mathf.Max(speed, 1f); }
            }
            else
            {
                if (go)
                {
                    top *= Climb(way) * (1f - 0.42f * RigMath.Smooth(0.08f, 0.8f, Wading)) * (1f - 0.7f * RigMath.Smooth(0f, 0.9f, m_Drip));
                    // Whoever has slid out of a corner would have to turn back through the wall, and ran on along it, away from where the stick points.
                    bool wrong = Body.HitSpeed > 0f && Mathf.Abs(off) > 95f;
                    if (wrong) speed = Mathf.Min(speed, 0.8f);
                    if (speed < 0.8f || wrong) going = way;
                    else
                    {
                        float rate = Mathf.Lerp(m_Feel.turnSlow, m_Feel.turnFast, Mathf.InverseLerp(m_Feel.walk, m_Feel.sprint, speed)) * dt;
                        going = RigMath.Y(Mathf.Clamp(off, -rate, rate)) * going;
                        top *= Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(35f, 120f, Mathf.Abs(off))); // a sharp turn costs speed
                    }
                }
                // the last bit from running to sprinting takes longer than the first step
                float up = speed > m_Feel.run ? m_Feel.push * 0.42f : m_Feel.push;
                speed = Approach(speed, top, up, m_Feel.brake, 14f, dt);
                if (!go && speed < 0.04f) speed = 0f;
            }

            float face = m_Skid ? RigMath.Yaw(going) : steered && speed > 0.05f ? RigMath.Yaw(way) : m_FaceTime > 0f ? m_FaceYaw : go && speed > 0.05f ? RigMath.Yaw(way) : Yaw; // a step back is done backwards
            TurnTo(face, Mathf.Lerp(0.048f, 0.07f, speed / m_Feel.sprint), dt);
            Velocity = steered ? VillagerSystem.Around(Position, going * speed, dt) : going * speed;
            Stride(dt, speed);
        }

        /// <summary>From the stick to metres a second: a gentle push strolls, a full one runs.</summary>
        float Pace(float push, in Wish w)
        {
            float v = push < 0.55f ? Mathf.Lerp(0.45f, m_Feel.walk, push / 0.55f) : Mathf.Lerp(m_Feel.walk, m_Feel.run, (push - 0.55f) / 0.45f);
            if (w.Stroll) return Mathf.Min(v, m_Feel.walk);
            return w.Sprint && push > 0.5f ? m_Feel.sprint : v;
        }

        /// <summary>Uphill is slower, a gentle way down a little faster.</summary>
        float Climb(Vector3 way)
        {
            Vector3 n = Floor.Found ? Floor.Normal : Vector3.up;
            float a = Mathf.Atan2(-(n.x * way.x + n.z * way.z), n.y) * Mathf.Rad2Deg;
            return a >= 0f ? 1f - 0.55f * RigMath.Smooth(12f, 50f, a) - 0.17f * RigMath.Smooth(47f, 54f, a) : 1f + 0.06f * RigMath.Smooth(4f, 18f, -a) - 0.28f * RigMath.Smooth(26f, 50f, -a);
        }

        static float Approach(float x, float goal, float up, float down, float ease, float dt) =>
            x + Mathf.Clamp((goal - x) * (1f - Mathf.Exp(-ease * dt)), -down * dt, up * dt);

        void TurnTo(float yaw, float halfLife, float dt)
        {
            float goal = Yaw + Mathf.Clamp(Mathf.DeltaAngle(Yaw, yaw), -75f, 75f);
            RigMath.Follow(ref Yaw, ref TurnRate, goal, halfLife, dt);
            Yaw = Mathf.Repeat(Yaw + 180f, 360f) - 180f;
        }

        /// <summary>Moves over the ground, up and down with it, and notices when there is none left.</summary>
        void Stride(float dt, float speed)
        {
            Body.Hover(PlayerBody.Step(Position));
            int parts = Mathf.Clamp(Mathf.CeilToInt(speed * dt / 0.16f), 1, 4);
            float h = dt / parts, reach = 0.28f + speed * h * 1.3f;
            for (int i = 0; i < parts; i++)
            {
                Vector3 step = RigMath.Flat(Velocity) * h, to = Body.Slide(Position, step, true, ref Velocity);
                Unstick(ref to);
                if (!Body.Probe(to, reach, out Footing f)) { Leave(to); return; }
                f.Steep = Barred(f);
                if (f.Steep && m_Grip <= 0f && (Position - m_Crack).sqrMagnitude < 0.07f) m_Grip = 0.3f; // there is no way down from here
                if (f.Steep && m_Grip <= 0f && Lip(to, step)) m_Grip = 0.35f;
                if (f.Steep && m_Grip <= 0f)
                {
                    // Seen from below, something too steep is a wall. Seen from above, it is a slide.
                    Vector3 wall = RigMath.Square(new Vector3(f.Normal.x, 0f, f.Normal.z), Vector3.zero, Vector3.zero);
                    float into = -Vector3.Dot(step, wall);
                    if (into <= 1e-5f || f.Y < Position.y - 0.05f) { Settle(to, f, h); StartSliding(f); return; }
                    step += wall * into;
                    Vector3 wish = RigMath.Flat(Velocity);
                    float push = -Vector3.Dot(Velocity, wall);
                    if (push > 0f) Velocity += wall * push;
                    to = Body.Slide(Position, step, true, ref Velocity);
                    Unstick(ref to);
                    if (!Body.Probe(to, reach, out f)) { Leave(to); return; }
                    f.Steep = Barred(f);
                    if (f.Steep && !Skirt(wish, wall, h, reach, ref to, ref f))
                    {
                        to = Position;
                        Velocity = Vector3.zero;
                        if (!Body.Probe(to, reach, out f)) { Leave(to); return; }
                        if (f.Steep) { Settle(to, f, h); StartSliding(f); return; }
                    }
                }
                Settle(to, f, h);
                Floor = f;
            }
            if (Submerged(Position)) StartSwimming();
        }

        /// <summary>normal.y of a 55 degree slope.</summary>
        const float Brink = 0.574f;

        /// <summary>Too steep to walk on? Between 50 and 55 degrees one gets along, slowly, in every direction. For a while that was a wall for whoever ran
        /// straight up it, and they ran on the spot at the foot of slopes that a few short jumps took them over.</summary>
        static bool Barred(in Footing f) => f.Steep && f.Normal.y < Brink;

        /// <summary>Where a slope becomes too steep need not be a line along it: the next step sideways can be too steep as well, and one stood there as if
        /// before a pane of glass. Beside the wish there is mostly a way on, a little lower.</summary>
        bool Skirt(Vector3 wish, Vector3 wall, float h, float reach, ref Vector3 to, ref Footing f)
        {
            float speed = wish.magnitude;
            if (speed < 0.05f) return false;
            Vector3 way = wish * (1f / speed);
            float side = way.z * wall.x - way.x * wall.z >= 0f ? 1f : -1f; // first the side on which it is less steep
            for (int i = 0; i < 8; i++)
            {
                float a = (i / 2 + 1) * 20f;
                Vector3 v = RigMath.Y((i & 1) == 0 ? a * side : -a * side) * way * (speed * Mathf.Cos(a * Mathf.Deg2Rad)), step = v * h;
                Vector3 there = Body.Slide(Position, step, true, ref v);
                if ((there - Position).sqrMagnitude < step.sqrMagnitude * 0.25f || !Body.Probe(there, reach, out Footing g) || g.Steep) continue;
                Unstick(ref there);
                (to, f, Velocity) = (there, g, v);
                return true;
            }
            return false;
        }

        static float Climbs(Vector3 n, Vector3 way) => n.y > 0.3f ? -(n.x * way.x + n.z * way.z) / n.y : 0f;

        /// <summary>Too steep to stand on, but no higher than a step, and there is level ground on top.</summary>
        bool Lip(Vector3 at, Vector3 step)
        {
            Vector3 way = RigMath.Square(new Vector3(step.x, 0f, step.z), Vector3.zero, Vector3.zero);
            return way != Vector3.zero && Body.Probe(at + way * 0.4f, PlayerBody.StepUp, out Footing top) && !top.Steep && Mathf.Abs(top.Y - Position.y) < PlayerBody.StepUp;
        }

        /// <summary>Puts the feet on the ground. Whatever a slope does not explain is a step, and the body follows steps softly.</summary>
        void Settle(Vector3 to, in Footing f, float dt)
        {
            float rise = f.Y - Position.y, slope = 0f;
            if (dt > 0f)
            {
                // The bevel of a kerb is steep but only as wide as a finger. A slope is what the ground before it was as well, and it never explains more than the feet really rose.
                Vector3 d = to - Position;
                float way = Mathf.Sign(rise), was = Climbs(Floor.Normal, d) * way, now = Climbs(f.Normal, d) * way;
                slope = Mathf.Clamp(Mathf.Min(was, now), 0f, Mathf.Abs(rise)) * way;
            }
            float step = rise - slope;
            if (Mathf.Abs(step) > 0.012f) StepOffset = Mathf.Clamp(StepOffset - step, -0.5f, 0.5f);
            Position = new Vector3(to.x, f.Y, to.z);
        }

        void Stand(in Footing f)
        {
            State = MoveState.Ground;
            Floor = f;
            Sliding = false;
            GroundTime = AirTime = 0f;
            m_JustLanded = true;
            Body.Hover(PlayerBody.Step(Position));
        }

        void Takeoff()
        {
            if (State == MoveState.Attached) Body.Touchable = true;
            State = MoveState.Air;
            AirTime = GroundTime = 0f;
            Clearance = 0f;
            Sliding = Skidding = m_Skid = m_Thrown = m_Rising = m_Leapt = m_Vaulted = false;
            m_Vault = 0f;
            Floor = default;
            m_On = null;
            Body.Hover(PlayerBody.StepAir);
        }

        /// <summary>The ground ends: over the edge with whatever speed the slope gave.</summary>
        void Leave(Vector3 to)
        {
            Vector3 n = Floor.Found ? Floor.Normal : Vector3.up, frame = Frame;
            float rise = n.y > 0.3f ? -(n.x * Velocity.x + n.z * Velocity.z) / n.y : 0f;
            Position = to;
            Takeoff();
            m_Coyote = m_Feel.coyote;
            Velocity = RigMath.Flat(Velocity) + frame + Vector3.up * Mathf.Clamp(rise, -5f, 2.5f);
            m_Drift = RigMath.Flat(frame);
        }

        void Jump()
        {
            bool grounded = State == MoveState.Ground;
            Vector3 frame = grounded ? Frame : Vector3.zero, n = Floor.Normal;
            Vector3 v = RigMath.Flat(Velocity) + RigMath.Flat(frame);
            if (Sliding) v += RigMath.Flat(n) * 4f; // off the wall
            if (grounded) m_Drift = RigMath.Flat(frame);
            Takeoff();
            m_JumpWish = m_Coyote = 0f;
            m_Rising = m_Leapt = true;
            v.y = m_Feel.jump + Mathf.Min(RigMath.Flat(v).magnitude * 0.06f, 0.45f) + Mathf.Max(frame.y, 0f);
            Velocity = v;
            Jumped?.Invoke();
        }

        // ---------------------------------------------------------------- too steep
        void StartSliding(in Footing f)
        {
            State = MoveState.Ground;
            Sliding = true;
            m_Wedged = 0f;
            Skidding = m_Skid = false;
            Floor = f;
            Velocity -= f.Normal * Vector3.Dot(Velocity, f.Normal);
        }

        void Slip(float dt, in Wish w)
        {
            GroundTime = 0f;
            if (m_JumpWish > 0f) { Jump(); Fall(dt, w); return; }
            Vector3 n = Floor.Normal, down = RigMath.Square(Vector3.down, n, Vector3.down);
            float steep = Mathf.Sqrt(Mathf.Max(1f - n.y * n.y, 0f));
            Velocity -= n * Vector3.Dot(Velocity, n);
            Velocity += down * (Mathf.Max(27f * steep - 7f * n.y, 6f) * dt);
            Vector3 along = RigMath.Square(new Vector3(-n.z, 0f, n.x), Vector3.zero, Vector3.right);
            Velocity += along * (Vector3.Dot(w.Move, along) * 11f * dt);
            Velocity = Vector3.ClampMagnitude(Velocity * Mathf.Exp(-0.35f * dt), 13f);
            Vector3 to = Body.Slide(Position, Velocity * dt, false, ref Velocity);
            Unstick(ref to);
            Vector3 flat = RigMath.Flat(Velocity);
            TurnTo(flat.sqrMagnitude > 0.2f ? RigMath.Yaw(flat) : RigMath.Yaw(n), 0.1f, dt);
            if (!Body.Probe(to, 0.35f, out Footing f)) { Vector3 v = Velocity; Leave(to); Velocity = v; return; }
            bool stuck = (to - Position).sqrMagnitude < 0.04f * dt * dt;
            Settle(to, f, dt);
            Floor = f;
            if (Submerged(Position)) { StartSwimming(); return; }
            if (!f.Steep)
            {
                Sliding = false;
                Velocity = Vector3.ClampMagnitude(RigMath.Flat(Velocity), m_Feel.sprint);
            }
            else if (!stuck) m_Wedged = 0f;
            else if ((m_Wedged += dt) > 0.15f) { Sliding = false; m_Grip = 0.8f; m_Crack = Position; Velocity = Vector3.zero; } // the bottom of a crack: stand there
        }

        // ---------------------------------------------------------------- in the air
        void Fall(float dt, in Wish w)
        {
            AirTime += dt;
            m_Coyote -= dt;
            Clearance = PlayerBody.Air(Position, 12f, out _);
            if (w.Jump)
            {
                if (m_Coyote > 0f) Jump();
                else if (AirTime > 0.1f && !SoonDown() && Home.Now == null) { OpenGlider(); Soar(dt, w); return; } // no wing opens under a ceiling
            }

            // thrown up by a breath that wants to carry the player: the wing opens by itself at the top
            if (m_Thrown && AirTime > 0.3f && Velocity.y < 3f && Updraft.Carry(Position, out _) > 0.5f) { OpenGlider(); Soar(dt, w); return; }

            float push = Mathf.Min(w.Move.magnitude, 1f);
            m_Drift *= Mathf.Exp(-0.28f * dt);
            Vector3 v = RigMath.Flat(Velocity) - m_Drift;
            if (push > 0.02f)
            {
                float top = Mathf.Max(m_Feel.run, v.magnitude);
                v = Vector3.MoveTowards(v, w.Move * top, (m_Thrown ? 0.5f : 1f) * m_Feel.airControl * dt);
                TurnTo(RigMath.Yaw(w.Move), 0.11f, dt);
            }
            else
            {
                v = Vector3.MoveTowards(v, Vector3.zero, 1.5f * dt);
                TurnTo(m_FaceTime > 0f ? m_FaceYaw : Yaw, 0.1f, dt);
            }

            if (m_Vault > 0f) { m_Vault -= dt; v = m_VaultWay * 2.7f; }
            float before = Velocity.y, g = before > 0f ? m_Feel.gravityUp : m_Feel.gravityDown;
            if (m_Rising && !w.JumpHeld && before > 2.4f) g = 52f;     // let go early, jump lower
            else if (w.JumpHeld && Mathf.Abs(before) < 1.3f) g *= 0.62f; // hang at the top for a moment
            Velocity = v + m_Drift;
            Velocity.y = Mathf.Max(before - g * dt, -m_Feel.fallMax);
            Vector3 step = new Vector3(Velocity.x, (before + Velocity.y) * 0.5f, Velocity.z) * dt;
            Vector3 to = Body.Slide(Position, step, false, ref Velocity);
            Unstick(ref to);
            if (Velocity.y < 0.5f && Submerged(to)) { Position = to; StartSwimming(); return; }
            Position = to;
            if (m_Leapt && !m_Vaulted && !m_Thrown && push > 0.4f && Velocity.y < 3f && Velocity.y > -5f && Body.HitSpeed > 0.12f) Vault(w.Move * (1f / push));
            if (!Body.Probe(to, 0.03f, out Footing f) || to.y > f.Y + 0.02f) return;
            if (Velocity.y > 0.01f)
            {
                if (to.y < f.Y) Settle(to, f, 0f); // brushed over an edge on the way up
                return;
            }
            float hit = Mathf.Max(-Mathf.Min(before, Velocity.y), 0f);
            Settle(to, f, 0f);
            if (f.Steep && (Position - m_Crack).sqrMagnitude > 0.07f) { StartSliding(f); return; }
            Stand(f);
            Velocity = RigMath.Flat(Velocity) * (hit > 13f ? 0.55f : 1f);
            Landed?.Invoke(hit);
        }

        /// <summary>The jump ends just below the top of a rail, a wall or a rock: hands on it, and over. Only after a real jump or a glide: whoever just ran over
        /// a bump beside a railing was over the railing as well.</summary>
        void Vault(Vector3 way)
        {
            if (Vector3.Dot(way, Body.HitNormal) > -0.5f || !Body.Over(Position, way, 0.65f, out float lift)) return;
            m_Vaulted = true;
            m_Rising = false;
            m_Vault = 0.42f;
            m_VaultWay = way;
            Velocity = way * 2.7f + Vector3.up * Mathf.Sqrt(2f * m_Feel.gravityUp * (lift + 0.06f));
            Vaulted?.Invoke();
        }

        /// <summary>True when the ground arrives so soon that a press must mean the next jump, not the glider.</summary>
        bool SoonDown()
        {
            if (Velocity.y > 0f) return false;
            float v = -Velocity.y, g = m_Feel.gravityDown;
            return (Mathf.Sqrt(v * v + 2f * g * Clearance) - v) / g < m_Feel.buffer + 0.03f;
        }

        // ---------------------------------------------------------------- ground that moves
        void StepOnto(Transform on)
        {
            m_On = on;
            if (on == null) return;
            m_OnPoint = on.InverseTransformPoint(Position);
            m_OnTurn = on.rotation;
            m_OnWorld = Position;
        }

        /// <summary>Called late in the frame, when everything has moved: go where the ground went. Returns true when it did move,
        /// and how, for everything that hangs on the player.</summary>
        public bool RideGround(float dt, out Vector3 pivot, out Vector3 move, out Quaternion turn)
        {
            pivot = move = Vector3.zero;
            turn = Quaternion.identity;
            if (State != MoveState.Ground || m_On == null || dt <= 0f)
            {
                if (State == MoveState.Ground && dt > 0f) Frame = RigMath.To(Frame, Vector3.zero, 0.04f, dt);
                return false;
            }
            pivot = m_OnWorld;
            move = m_On.TransformPoint(m_OnPoint) - m_OnWorld;
            turn = m_On.rotation * RigMath.Inv(m_OnTurn);
            bool moved = move.sqrMagnitude > 1e-7f || Mathf.Abs(turn.x) + Mathf.Abs(turn.y) + Mathf.Abs(turn.z) > 1e-5f;
            if (!moved || move.sqrMagnitude > 9f)
            {
                Frame = RigMath.To(Frame, Vector3.zero, 0.03f, dt);
                m_JustLanded = false;
                StepOnto(m_On);
                return false;
            }
            m_GroundMoved = true;
            Position += move;
            float yaw = RigMath.Yaw(turn * Vector3.forward);
            Yaw += yaw;
            Vector3 v = move * (1f / dt);
            if (m_JustLanded) { Velocity -= RigMath.Flat(v); Velocity = Vector3.ClampMagnitude(Velocity, m_Feel.sprint); Frame = v; }
            else { Velocity = RigMath.Y(yaw) * Velocity; Frame = RigMath.To(Frame, v, 0.04f, dt); }
            m_JustLanded = false;
            StepOnto(m_On);
            return true;
        }
    }
}
