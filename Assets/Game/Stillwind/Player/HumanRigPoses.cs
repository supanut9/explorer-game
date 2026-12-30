using UnityEngine;

namespace Stillwind
{
    // Poses: what every state looks like, in degrees and metres of the explorer's body (scaled by m_K for others).
    public sealed partial class HumanRig
    {
        /// <summary>Middle of the glider's grip bar, relative to the model.</summary>
        public Vector3 GlideGrip => new Vector3(0f, 1.37f, 0.37f) * m_K;
        public const float GripHalfWidth = 0.22f;

        float m_Shift, m_ShiftV, m_ShiftGoal, m_ShiftTime, m_Breath;
        float m_SwimPhase, m_RowPhase, m_SeatGround, m_SeatCheck, m_Pump;
        int m_Lead; // the leg in front during a jump
        Vector3 m_LegSwing, m_LegSwingV;

        void Pose(float dt)
        {
            m_BalanceNow = RigMath.To(m_BalanceNow, Balance, 0.13f, dt);
            m_SkidNow = RigMath.To(m_SkidNow, Skid, Skid > m_SkidNow ? 0.03f : 0.09f, dt);
            m_WindedNow = RigMath.To(m_WindedNow, Winded, 0.35f, dt);
            m_Idle = RigMath.To(m_Idle, m_Gesture >= 0 || m_Reach[0].Goal > 0f || m_Reach[1].Goal > 0f ? 0f : 1f, 0.06f, dt);
            m_Breath += dt * (Mathf.Lerp(1.45f, 3.4f, m_Run) + 3.6f * m_WindedNow);
            RigMath.Spring(ref m_LegSwing, ref m_LegSwingV, new Vector3(m_Lean.x, 0f, m_Lean.z), 6.5f, 0.32f, dt);
            if (OnFeet(State) && !Grounded) { PoseAir(); return; }
            switch (State)
            {
                case HumanMotion.Jump:
                case HumanMotion.Fall: PoseAir(); break;
                case HumanMotion.Glide: PoseGlide(); break;
                case HumanMotion.Swim: PoseSwim(dt); break;
                case HumanMotion.SitBench: PoseBench(dt); break;
                case HumanMotion.SitGround: PoseSitGround(dt); break;
                case HumanMotion.LieDown: PoseLie(); break;
                case HumanMotion.Sleep: PoseSleep(); break;
                case HumanMotion.Row: PoseRow(dt); break;
                case HumanMotion.Swing: PoseSwing(dt); break;
                case HumanMotion.Ride: PoseRide(dt); break;
                case HumanMotion.Tow: PoseTow(dt); break;
                default: PoseGait(dt); break;
            }
        }

        void EnterState(HumanMotion from)
        {
            switch (State)
            {
                case HumanMotion.Jump:
                case HumanMotion.Fall:
                    Vector3 v = m_InvRot * m_Velocity;
                    if (from != HumanMotion.Jump && from != HumanMotion.Fall) m_Lead = Vector3.Dot(m_P[FootL] - m_P[FootR], RigMath.Flat(v)) >= 0f ? 0 : 1;
                    if (State == HumanMotion.Jump) m_SquashV += 0.5f;
                    break;
                case HumanMotion.Swim: m_SwimPhase = 0.6f; break;
                case HumanMotion.Row: m_RowPhase = 0f; break;
                case HumanMotion.SitBench: m_SeatCheck = 0f; break;
            }
        }

        /// <summary>Pick a value for walking, running and sprinting; nothing while standing.</summary>
        float Gait(float walk, float run, float sprint) => m_Walk * Mathf.Lerp(Mathf.Lerp(walk, run, m_Run), sprint, m_Sprint);

        void PutHips(Vector3 at) => m_HipShift = at - m_P0[Hips];

        /// <summary>Turn chest numbers given relative to the body into numbers relative to the hips.</summary>
        void SetChest(float yaw, float pitch, float roll)
        {
            m_ChestYaw = yaw - m_HipYaw;
            m_ChestPitch = pitch - m_HipPitch;
            m_ChestRoll = roll - m_HipRoll;
        }

        // ---------------------------------------------------------------- standing, walking, running
        void PoseGait(float dt)
        {
            m_StanceSplit = m_StanceWide = 0f;
            float k = m_K, rest = 1f - m_Walk, a = m_Phase * RigMath.Tau, sway = Style.sway, bounce = Style.bounce;
            float swing = Mathf.Cos(a + 0.19f);                    // 1 when the left leg is furthest forward
            float late = Mathf.Cos(a - 0.14f);                     // the shoulders follow the hips a moment later
            float side = Mathf.Cos(a - Mathf.PI * m_Duty);         // 1 while the left leg carries the body, -1 for the right
            float bob = Mathf.Cos(2f * a - RigMath.Tau * m_Duty);  // 1 in the middle of every step
            float breath = Mathf.Sin(m_Breath + Seed) * (1f + 1.9f * m_WindedNow);
            Fidget(dt);
            float shift = m_Shift * rest, lx = m_Lean.x, lz = m_Lean.z;

            m_HipYaw = swing * Gait(7f, 9f, 12f) * sway + shift * 4f;
            m_HipRoll = -side * Gait(3.8f, 3.4f, 2.4f) * sway + shift * 3.6f - lx * 0.50f;
            m_HipPitch = Gait(1.5f, 7f, 11f) + lz * 0.45f;
            m_HipShift = new Vector3(
                -side * Gait(0.021f, 0.010f, 0.006f) * sway + shift * 0.032f + Mathf.Sin(lx * Mathf.Deg2Rad) * 0.24f,
                bob * Gait(0.010f, -0.030f, -0.026f) * bounce - Gait(0.010f, 0.036f, 0.046f) - (0.009f + 0.006f * Mathf.Abs(shift) - 0.0025f * breath) * rest + m_Squash - m_Heavy * 0.10f,
                Mathf.Sin(lz * Mathf.Deg2Rad) * 0.22f - m_Squash * -0.12f) * k;
            SetChest(-late * Gait(6f, 11f, 13f) + shift * 2f,
                Gait(2.5f, 10f, 15f) + lz * 0.95f + Style.stoop - breath * 0.9f * rest - m_Squash * 95f + m_Heavy * 17f + bob * Gait(0.4f, 1.6f, 1.2f),
                side * Gait(1.2f, 1.8f, 1.3f) * sway - lx * 0.85f - shift * 2.4f);
            m_HeadPitch = -m_Squash * 40f + m_Heavy * 8f;
            m_HeadRoll = -lx * 0.22f - shift * 1.2f;

            float arms = Style.arms, open = -m_Squash * 170f + m_Heavy * 22f;
            for (int s = 0; s < 2; s++)
            {
                float d = Side(s), sign = s == 0 ? -1f : 1f; // left arm goes with the right leg
                float up = sign * Mathf.Cos(a + 0.05f), fore = sign * Mathf.Cos(a - 0.42f), hand = sign * Mathf.Cos(a - 0.95f);
                float still = 1f - m_Walk;
                Arm walk = new Arm(4f + 23f * up * arms, 7.5f, 10f, 17f + 11f * Mathf.Max(fore, -0.3f) * arms, 7f + 4f * hand, 0f);
                Arm run = new Arm(-13f + 41f * up * arms, 13f, 24f + 9f * up, 90f + 15f * fore, 10f + 5f * hand, 4f);
                Arm fast = new Arm(-7f + 57f * up * arms, 12f, 21f + 10f * up, 92f + 25f * fore, 6f + 5f * hand, 4f);
                Arm idle = new Arm(-2f + breath * 0.7f - shift * d * 2f, 7f + breath * 0.6f + shift * d * 1.5f, 14f, 13f + breath * 0.6f, 8f, 0f);
                Arm m = Arm.Mix(idle, Arm.Mix(Arm.Mix(walk, run, m_Run), fast, m_Sprint), m_Walk);
                m.Pitch -= lz * 0.75f;                        // arms are late for starts and stops
                m.Spread += Mathf.Abs(lx) * 0.45f + open - d * lx * 0.35f;
                m.Elbow += open * 0.6f;
                m_Arm[s] = m;
                m_ShoulderFwd[s] = Gait(4f, 8f, 11f) * up;
                m_ShoulderUp[s] = Gait(0f, 3f, 5f) + (breath * 1.1f) * still - m_Squash * 40f;
                // the leg that rests lets its heel come up
                m_HeelUp[s] = Mathf.Max(0f, -d * shift - 0.55f) * 26f * Style.life;
            }

            if (Plain(State)) PoseEffort(rest);
            if (State == HumanMotion.Push) PosePush();
            else if (State == HumanMotion.Pull) PosePull();
            else if (State == HumanMotion.Crouch) PoseCrouch();
        }

        float m_BalanceNow, m_SkidNow, m_WindedNow, m_Idle; // idle: 1 while the hands have nothing better to do

        /// <summary>Narrow edges, skids, high drops and a lack of breath. rest: 1 standing still, 0 on the way, so nobody who walks on is held up.</summary>
        void PoseEffort(float rest)
        {
            if (m_BalanceNow > 0.01f)
            {
                float on = m_BalanceNow * (1f - 0.45f * m_Run), tip = RigMath.Drift(m_Time * 2.1f, Seed);
                for (int s = 0; s < 2; s++)
                {
                    m_Arm[s] = Arm.Mix(m_Arm[s], new Arm(7f + 5f * RigMath.Drift(m_Time * 1.7f, s * 3f), 74f + Side(s) * 11f * tip, -12f, 16f, -8f), on);
                    m_ShoulderUp[s] += 5f * on;
                }
                m_HipRoll -= 1.6f * tip * on;
                m_ChestRoll += 4.5f * tip * on;
            }
            if (m_SkidNow > 0.01f)
            {
                m_HipPitch -= 9f * m_SkidNow;
                m_HipShift += new Vector3(0f, -0.075f, -0.05f) * (m_K * m_SkidNow);
                m_ChestPitch += 5f * m_SkidNow;
                for (int s = 0; s < 2; s++) m_Arm[s] = Arm.Mix(m_Arm[s], new Arm(s == 0 ? 26f : -18f, 58f, -6f, 38f, -6f), 0.85f * m_SkidNow);
            }
            rest *= m_Idle;
            float knees = RigMath.Smooth(0.45f, 0.8f, m_WindedNow) * rest, drop = RigMath.Smooth(0.5f, 1f, m_Heavy) * rest;
            if (knees > 0.01f)
            {
                m_HipPitch += 17f * knees;
                m_ChestPitch += 29f * knees;
                m_HipShift += new Vector3(0f, -0.090f, -0.085f) * (m_K * knees);
                for (int s = 0; s < 2; s++)
                {
                    m_PoseHand[s] = new Vector3(Side(s) * 0.105f, 0.370f, 0.125f) * m_K;
                    m_PoseHandGoal[s] = s == 1 ? knees * (1f - m_Hold) : knees;
                    m_Elbow[s] = new Vector3(Side(s) * 0.9f, -0.3f, -0.35f);
                    m_ShoulderUp[s] += 5f * knees;
                }
            }
            if (drop > 0.01f)
            {
                // from high up: deep into the knees, one hand down to the ground
                m_HipShift.y -= 0.13f * m_K * drop;
                m_ChestPitch += 26f * drop;
                m_HeelUp[1] = Mathf.Max(m_HeelUp[1], 26f * drop);
                m_PoseHand[1] = new Vector3(0.19f, 0.065f, 0.27f) * m_K;
                m_PoseHandGoal[1] = Mathf.Max(m_PoseHandGoal[1], drop * (1f - m_Hold));
                m_Arm[0] = Arm.Mix(m_Arm[0], new Arm(-34f, 46f, 0f, 24f), drop);
            }
        }

        /// <summary>Weight wanders from one leg to the other while standing.</summary>
        void Fidget(float dt)
        {
            m_ShiftTime -= dt;
            if (m_ShiftTime <= 0f)
            {
                float r = Chance();
                m_ShiftGoal = Detail == 0 ? 0f : (m_ShiftGoal > 0f ? -1f : 1f) * Mathf.Lerp(0.25f, 1f, r) * Mathf.Min(Style.life, 1.2f);
                m_ShiftTime = Mathf.Lerp(2.8f, 7.5f, Chance());
            }
            RigMath.Follow(ref m_Shift, ref m_ShiftV, m_Striding ? 0f : m_ShiftGoal, 0.28f, dt);
        }

        uint m_Random = 1;
        float Chance()
        {
            if (m_Random <= 1) m_Random = (uint)(Seed * 7919f + 12345f) | 1u;
            m_Random ^= m_Random << 13; m_Random ^= m_Random >> 17; m_Random ^= m_Random << 5;
            return (m_Random & 0xFFFFFF) * (1f / 0x1000000);
        }

        void PosePush()
        {
            float work = Mathf.Sin(m_Phase * RigMath.Tau * 2f) * m_Walk;
            m_StanceSplit = 0.26f;
            m_HipPitch += 17f;
            m_HipShift += new Vector3(0f, -0.055f, -0.085f) * m_K;
            SetChest(m_HipYaw * 0.5f, 37f + work * 2f, -m_HipRoll * 0.4f);
            m_HeadPitch += 6f;
            for (int s = 0; s < 2; s++)
            {
                m_PoseHand[s] = new Vector3(Side(s) * 0.17f, 0.86f, 0.45f) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(Side(s) * 0.85f, -0.55f, -0.15f);
                m_ShoulderFwd[s] = 9f;
                m_ShoulderUp[s] = 5f;
            }
        }

        void PosePull()
        {
            float strain = Mathf.Sin(m_Time * 7f) * 0.6f;
            m_StanceSplit = 0.24f; m_StanceWide = 0.02f;
            m_HipPitch = -4f;
            m_HipShift += new Vector3(0f, -0.050f, -0.075f) * m_K;
            SetChest(0f, -13f + strain, 0f);
            m_HeadPitch += 4f;
            for (int s = 0; s < 2; s++)
            {
                m_PoseHand[s] = new Vector3(Side(s) * 0.07f, 0.80f, 0.30f) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(Side(s) * 0.7f, -0.7f, -0.3f);
                m_ShoulderFwd[s] = 7f;
            }
        }

        void PoseCrouch()
        {
            m_StanceSplit = 0.20f;
            m_HeelUp[1] = 40f;
            m_HipPitch = 12f;
            m_HipShift.y = -0.235f * m_K;
            m_HipShift.z = -0.045f * m_K;
            SetChest(3f, 27f + Mathf.Sin(m_Breath + Seed), 0f);
            for (int s = 0; s < 2; s++)
            {
                m_PoseHand[s] = new Vector3(Side(s) * 0.115f, 0.375f, s == 0 ? 0.24f : 0.17f) * m_K; // on the knees
                m_PoseHandGoal[s] = 1f;
                m_Knee[s] += new Vector3(Side(s) * 0.25f, 0f, 0f);
            }
        }

        // ---------------------------------------------------------------- in the air
        void PoseAir()
        {
            float vy = m_Velocity.y / m_RootK, t = m_StateTime, k = m_K;
            float fall = RigMath.Smooth(2.0f, -5.5f, vy), fast = RigMath.Smooth(-9f, -20f, vy), run = RigMath.Smooth(1.2f, 4.5f, m_PoseSpeed);
            float tuck = State == HumanMotion.Jump ? RigMath.Smooth(0.03f, 0.21f, t) : 1f;
            float land = fall * (1f - RigMath.Smooth(0.03f, 0.10f + Mathf.Max(-vy, 0f) * 0.15f, GroundDistance / k));
            float wave = Mathf.Sin(m_Time * 11f + Seed), lead = Side(m_Lead);

            m_HipPitch = Mathf.Lerp(Mathf.Lerp(-3f, 9f, run), 3f, fall) - fast * 4f + m_Lean.z * 0.4f;
            m_HipYaw = -lead * Mathf.Lerp(3f, 9f, run) * (1f - fall * 0.6f) * tuck;
            m_HipRoll = -m_Lean.x * 0.7f;
            m_HipShift = new Vector3(0f, 0.012f + m_Squash * 0.6f, 0f) * k;
            SetChest(-m_HipYaw * 0.8f, Mathf.Lerp(Mathf.Lerp(0f, 13f, run) * tuck, 8f, fall) + fast * 12f + land * 6f, -m_Lean.x * 0.9f);
            m_HeadPitch = Mathf.Lerp(-4f, 12f, fall) + fast * 8f;

            for (int s = 0; s < 2; s++)
            {
                float side = Side(s);
                bool front = s == m_Lead;
                Vector3 push = new Vector3(side * 0.085f, -0.500f, -0.06f - 0.10f * run * (front ? 0f : 1f));
                Vector3 leap = front ? new Vector3(side * 0.080f, Mathf.Lerp(-0.330f, -0.345f, run), Mathf.Lerp(0.075f, 0.180f, run))
                                     : new Vector3(side * 0.075f, Mathf.Lerp(-0.385f, -0.365f, run), Mathf.Lerp(-0.100f, -0.250f, run));
                Vector3 drop = new Vector3(side * 0.105f, front ? -0.445f : -0.430f, front ? 0.095f : -0.085f);
                drop.z += fast * 0.09f * Mathf.Sin(m_Time * 8.5f + s * Mathf.PI);
                drop.y += fast * 0.05f * Mathf.Cos(m_Time * 8.5f + s * Mathf.PI);
                Vector3 touch = new Vector3(side * 0.095f, -0.482f, front ? 0.075f : -0.035f * (1f - run));
                Vector3 at = Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(push, leap, tuck), drop, fall), touch, land);
                m_AnkleGoal[s] = m_P0[Hips] + m_HipShift + at * k;
                float toe = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(52f, front ? 16f : 64f * Mathf.Max(run, 0.5f), tuck), front ? 14f : 30f, fall), front ? -7f : 5f, land);
                m_FootGoal[s] = RigMath.About(m_RollAxis[s], toe);

                bool forward = s != m_Lead; // opposite arm
                Arm hop = new Arm(26f, 62f, -26f, 58f, -6f);
                Arm bound = forward ? new Arm(70f, 16f, 18f, 72f) : new Arm(-44f, 20f, 8f, 58f);
                Arm glide = new Arm(10f + wave * 3f, 64f + wave * 5f * side, -14f, 34f, -4f);
                Arm mill = new Arm(14f + 34f * Mathf.Sin(m_Time * 9.5f + s * 1.7f), 96f + 14f * Mathf.Cos(m_Time * 9.5f + s * 1.7f), -20f, 26f, -8f);
                Arm m = Arm.Mix(Arm.Mix(hop, bound, run), Arm.Mix(glide, mill, fast), fall);
                m_Arm[s] = Arm.Mix(new Arm(10f, 14f, 8f, 30f), m, Mathf.Lerp(0.35f, 1f, RigMath.Smooth(0f, 0.12f, t)));
                m_ShoulderUp[s] = 5f + fall * 9f;
            }
        }

        void PoseGlide()
        {
            float k = m_K, pace = Mathf.Clamp01((m_Velocity.magnitude / m_RootK - 8.5f) / 6.5f), flare = RigMath.Smooth01(Flare);
            float torso = Mathf.Lerp(Mathf.Lerp(30f, 60f, pace), -7f, flare);
            float flutter = Mathf.Sin(m_Time * 1.9f + Seed), quick = Mathf.Sin(m_Time * 6.3f);
            Vector3 shoulders = new Vector3(0f, Mathf.Lerp(1.155f, 1.13f, flare), 0.035f) * k;
            m_HipPitch = torso;
            m_HipRoll = -m_LegSwing.x * 0.8f;
            m_HipYaw = m_LegSwing.x * 0.5f;
            SetChest(0f, torso - 7f * (1f - flare), 0f);
            Vector3 spine = m_P0[ArmL] - m_P0[Hips];
            spine.x = 0f;
            PutHips(shoulders - RigMath.X(torso - 4f) * spine);
            Vector3 hips = m_P0[Hips] + m_HipShift;
            // the legs hang behind and swing late
            float trail = Mathf.Lerp(Mathf.Lerp(17f, 66f, pace), -31f, flare) - m_LegSwing.z * 1.6f + flutter * 3.5f;
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s), scissor = (s == 0 ? 1f : -1f) * (3.5f * flutter + 6f * (1f - pace)) * (1f - flare * 0.6f);
                Quaternion leg = RigMath.Z(m_LegSwing.x * 1.7f + side * 5f) * RigMath.X(trail + scissor);
                float length = Mathf.Lerp(0.485f, 0.435f, s == 0 ? 0.25f + 0.15f * flutter : 0.8f) - flare * 0.02f;
                m_AnkleGoal[s] = hips + leg * new Vector3(side * 0.07f, -length, 0f) * k;
                m_FootGoal[s] = RigMath.About(m_RollAxis[s], Mathf.Lerp(trail + 34f + quick * 2f * pace, -14f, flare));
                m_Knee[s] = new Vector3(side * 0.12f, 0.35f * pace, 1f);
                Vector3 grip = GlideGrip;
                m_PoseHand[s] = grip + new Vector3(side * GripHalfWidth * k, 0f, 0f);
                m_PoseHandGoal[s] = 1f;
                m_PoseHandWeight[s] = Mathf.Max(m_PoseHandWeight[s], RigMath.Smooth(0f, 0.12f, m_StateTime));
                m_Elbow[s] = new Vector3(side * 0.9f, -0.35f, 0.1f);
                m_Arm[s] = new Arm(120f, 14f, 0f, 20f);
                m_ShoulderUp[s] = 13f;
                m_ShoulderFwd[s] = 8f;
            }
            m_HeadPitch = Mathf.Lerp(8f, 14f, flare);
        }

        // ---------------------------------------------------------------- in the water
        // Hand and foot paths of one stroke: time, out, along the spine toward the head, toward the chest side.
        static readonly float[] s_BreastHand = { 0f, .05f, .41f, .05f, .14f, .30f, .27f, .09f, .29f, .30f, .00f, .15f, .42f, .08f, .03f, .20f, .60f, .05f, .38f, .09f, 1f, .05f, .41f, .05f };
        static readonly float[] s_BreastFoot = { 0f, .06f, -.47f, .00f, .34f, .06f, -.46f, -.01f, .53f, .13f, -.27f, -.11f, .62f, .25f, -.36f, -.05f, .72f, .06f, -.47f, .01f, 1f, .06f, -.47f, .00f };
        static readonly float[] s_CrawlHand = { 0f, .10f, .42f, .03f, .24f, .12f, .20f, .26f, .46f, .13f, -.20f, .17f, .60f, .19f, -.24f, -.04f, .76f, .27f, .04f, -.19f, .90f, .16f, .32f, -.12f, 1f, .10f, .42f, .03f };

        /// <summary>Smooth closed path through rows of (time, x, y, z).</summary>
        static Vector3 Path(float[] key, float t)
        {
            int rows = key.Length / 4, i = 1;
            t = Mathf.Repeat(t, 1f);
            while (i < rows - 1 && key[i * 4] < t) i++;
            Vector3 a = Row(key, i - 1), b = Row(key, i);
            float ta = key[(i - 1) * 4], tb = key[i * 4], h = tb - ta, u = (t - ta) / h;
            int before = i >= 2 ? i - 2 : rows - 2, after = i + 1 < rows ? i + 1 : 1;
            float tz = i >= 2 ? key[before * 4] : key[before * 4] - 1f, tc = i + 1 < rows ? key[after * 4] : key[after * 4] + 1f;
            Vector3 ma = (b - Row(key, before)) * (h / (tb - tz)), mb = (Row(key, after) - a) * (h / (tc - ta));
            float u2 = u * u, u3 = u2 * u;
            return a * (2f * u3 - 3f * u2 + 1f) + ma * (u3 - 2f * u2 + u) + b * (3f * u2 - 2f * u3) + mb * (u3 - u2);
        }
        static Vector3 Row(float[] key, int i) => new Vector3(key[i * 4 + 1], key[i * 4 + 2], key[i * 4 + 3]);
        static float Pulse(float x, float from, float to) { float t = Mathf.Clamp01((x - from) / (to - from)); return Mathf.Sin(t * Mathf.PI); }

        void PoseSwim(float dt)
        {
            float k = m_K, water = (WaterLevel - m_Pos.y) / m_Scale;
            float go = RigMath.Smooth(0.25f, 1.0f, m_PoseSpeed), crawl = RigMath.Smooth(1.95f, 2.6f, m_PoseSpeed);
            float before = m_SwimPhase;
            m_SwimPhase += dt * Mathf.Lerp(Mathf.Lerp(0.75f, 0.90f + 0.12f * m_PoseSpeed, go), 1.15f, crawl);
            float c = Mathf.Repeat(m_SwimPhase, 1f), spin = m_SwimPhase * RigMath.Tau;
            if (go > 0.3f)
            {
                bool left = Passed(before, m_SwimPhase, 0.02f), right = Passed(before, m_SwimPhase, 0.52f);
                if (left) Stroke?.Invoke(0, Palm(0));
                if (right && crawl > 0.5f || left && crawl <= 0.5f) Stroke?.Invoke(1, Palm(1));
            }
            StrokePower = go * Mathf.Lerp(Mathf.Max(Pulse(c, 0.03f, 0.34f) * 0.7f, Pulse(c, 0.52f, 0.78f)), 0.75f + 0.25f * Mathf.Cos(2f * spin), crawl);

            float lift = Pulse(c, 0.10f, 0.52f) * (1f - crawl) * go;
            float torso = Mathf.Lerp(Mathf.Lerp(12f, 68f, go), 81f, crawl) - lift * 15f;
            m_HipPitch = torso + lift * 9f - m_Lean.z * 0.3f;
            m_HipTwist = crawl * 27f * Mathf.Cos(spin - 0.5f);
            m_HipRoll = -m_Lean.x * 0.6f * go;
            SetChest(m_HipYaw, torso - 5f * go, m_HipRoll);
            m_ChestYaw += crawl * 9f * Mathf.Cos(spin - 0.2f);
            float under = Mathf.Lerp(Mathf.Lerp(0.425f, 0.175f, go), 0.135f, crawl) - lift * 0.035f;
            PutHips(new Vector3(0f, water / k - under, Mathf.Lerp(-0.02f, -0.15f, go)) * k);

            Quaternion body = RigMath.Ypr(m_HipYaw, torso, m_HipRoll) * RigMath.Y(m_HipTwist);
            Vector3 hips = m_P0[Hips] + m_HipShift, spine = m_P0[ArmL] - m_P0[Hips];
            spine.x = 0f;
            Vector3 shoulders = hips + body * spine;
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s), off = s * 0.5f, scull = spin * 1.4f;
                Vector3 tread = new Vector3(0.27f + 0.09f * Mathf.Cos(scull), -0.13f + 0.025f * Mathf.Sin(2f * scull), 0.19f + 0.05f * Mathf.Sin(scull));
                Vector3 hand = Vector3.Lerp(Vector3.Lerp(tread, Path(s_BreastHand, c), go), Path(s_CrawlHand, c + off), crawl);
                m_PoseHand[s] = shoulders + body * RigMath.Mirror(hand, side) * k;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = Vector3.Lerp(new Vector3(side * 0.9f, -0.2f, -0.35f), new Vector3(side * 0.8f, 0.1f, -0.8f), crawl);

                float kick = Mathf.Sin(spin * 3f + s * Mathf.PI), egg = spin * 1.25f + s * Mathf.PI;
                Vector3 pedal = new Vector3(0.12f + 0.05f * Mathf.Cos(egg), -0.40f + 0.035f * Mathf.Sin(egg), 0.05f + 0.07f * Mathf.Sin(egg));
                Vector3 foot = Vector3.Lerp(Vector3.Lerp(pedal, Path(s_BreastFoot, c), go), new Vector3(0.065f, -0.455f, 0.075f * kick), crawl);
                m_AnkleGoal[s] = hips + body * RigMath.Mirror(foot, side) * k;
                float bent = Pulse(c, 0.36f, 0.66f) * (1f - crawl) * go;
                m_FootGoal[s] = body * RigMath.About(m_RollAxis[s], Mathf.Lerp(Mathf.Lerp(28f, 58f, go), 52f + 16f * kick, crawl) - bent * 62f);
                m_Knee[s] = body * new Vector3(side * (0.35f + 0.5f * bent), 0f, 1f);
                m_ShoulderUp[s] = 6f + crawl * 8f;
            }
            m_HeadPitch = Mathf.Lerp(-3f, 26f, crawl) - lift * 5f;
            // every other stroke the face turns out of the water for air
            float air = crawl * Pulse(Mathf.Repeat(m_SwimPhase * 0.5f, 1f), 0.28f, 0.52f);
            m_HeadYaw = 58f * air; m_HeadRoll = -22f * air;
            m_NeckLimit = 60f;
            m_LookFree = 1f - crawl * 0.75f;
        }

        static bool Passed(float before, float now, float mark) => Mathf.Floor(now - mark) > Mathf.Floor(before - mark);

        // ---------------------------------------------------------------- resting. The model stands on the point the body rests on.
        void Sit(float dt, float hipPitch, float chestPitch, float height)
        {
            float breath = Mathf.Sin(m_Breath + Seed);
            Fidget(dt);
            m_HipPitch = hipPitch;
            m_HipRoll = m_Shift * 1.6f - m_Lean.x * 0.5f;
            SetChest(m_Shift * 4f, chestPitch + Style.stoop - breath * 1.1f + m_Lean.z * 0.7f, -m_Shift * 1.8f - m_Lean.x);
            PutHips(new Vector3(m_Shift * 0.008f, height + breath * 0.0015f, 0f) * m_K);
            for (int s = 0; s < 2; s++) m_ShoulderUp[s] = breath * 1.2f;
        }

        void PoseBench(float dt)
        {
            Sit(dt, -7f, 3f, 0.112f);
            m_SeatCheck -= dt;
            if (m_SeatCheck <= 0f)
            {
                m_SeatCheck = 0.6f;
                Vector3 probe = World(new Vector3(0f, -0.27f, 0.29f) * m_K);
                m_SeatGround = Ground(probe, out Vector3 p, out _) ? Body(p).y / m_K : -9f;
                // villagers know the lie of the land but not every stone step in front of a door: whatever lies higher carries the feet
                probe = World(new Vector3(0f, -0.05f, 0.29f) * m_K);
                if (Physics.Raycast(probe, Vector3.down, out RaycastHit h, 0.42f * m_K * m_Scale, 1, QueryTriggerInteraction.Ignore)) m_SeatGround = Mathf.Max(m_SeatGround, Body(h.point).y / m_K);
            }
            bool rests = m_SeatGround > -0.37f && m_SeatGround < -0.05f;
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s), kick = Mathf.Sin(m_Time * 2.3f + Seed + s * 2.6f) * (0.6f + 0.4f * Mathf.Sin(m_Time * 0.37f + Seed));
                Vector3 at = rests ? new Vector3(side * 0.095f, m_SeatGround + 0.098f, 0.285f + (s == 0 ? 0.02f : -0.02f)) : new Vector3(side * 0.09f, -0.155f + 0.012f * Mathf.Abs(kick), 0.265f + 0.055f * kick);
                m_AnkleGoal[s] = at * m_K;
                m_FootGoal[s] = RigMath.About(m_RollAxis[s], rests ? 0f : 13f - kick * 13f);
                m_Knee[s] = new Vector3(side * 0.16f, 0.9f, 1f);
                m_PoseHand[s] = new Vector3(side * (0.10f + Lap.x), 0.158f + Lap.y, 0.165f + Lap.z + (s == 0 ? 0.012f : 0f)) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(side * 0.9f, -0.35f, -0.45f);
            }
        }

        void PoseSitGround(float dt)
        {
            Sit(dt, -15f, 13f, 0.120f);
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s), rock = 0.004f * Mathf.Sin(m_Time * 0.9f + Seed);
                m_AnkleGoal[s] = new Vector3(side * 0.088f, 0.100f, 0.300f + (s == 0 ? 0.015f : -0.01f)) * m_K;
                m_FootGoal[s] = Quaternion.identity;
                m_Knee[s] = new Vector3(side * 0.20f, 1f, 0.12f);
                m_PoseHand[s] = new Vector3(side * 0.035f, 0.215f + rock + (s == 0 ? 0.03f : 0f), 0.285f) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(side * 0.95f, -0.3f, 0f);
            }
        }

        void PoseLie()
        {
            float breath = Mathf.Sin(m_Breath * 0.8f + Seed);
            m_HipPitch = -76f;
            SetChest(0f, -57f - breath * 0.9f, 0f);
            PutHips(new Vector3(0f, 0.125f, 0f) * m_K);
            m_HeadPitch = -47f;
            m_NeckLimit = 42f; m_LookFree = 0.45f; m_LookSpeed = 0.5f;
            Quaternion chest = RigMath.X(-63f);
            Vector3 hips = m_P0[Hips] + m_HipShift, spine = m_P0[ArmL] - m_P0[Hips];
            spine.x = 0f;
            Vector3 shoulders = hips + chest * spine;
            if (!m_Fresh)
            {
                // on the way down the hands stay with the back as it is now, or they would reach through the body for where the head is going to be
                chest = m_T[Chest];
                shoulders = (m_P[ArmL] + m_P[ArmR]) * 0.5f;
            }
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s);
                bool up = s == 1; // one knee up, the other leg stretched out
                float tap = up ? 0f : Mathf.Max(0f, Mathf.Sin(m_Time * 3.1f)) * Mathf.Max(0f, Mathf.Sin(m_Time * 0.4f + Seed)) * 9f;
                m_AnkleGoal[s] = (up ? new Vector3(0.095f, 0.100f, 0.270f) : new Vector3(-0.115f, 0.066f, 0.455f)) * m_K;
                m_FootGoal[s] = up ? Quaternion.identity : RigMath.Y(-14f) * RigMath.About(m_RollAxis[s], -66f + tap);
                m_Knee[s] = new Vector3(side * 0.15f, 1f, 0f);
                m_PoseHand[s] = shoulders + chest * new Vector3(side * 0.075f, 0.265f, -0.135f) * m_K; // behind the head
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(side * 1f, 0.35f, 0.15f);
                m_ShoulderUp[s] = 10f;
            }
        }

        /// <summary>In a bed: flat on the back, legs stretched out, hands on the belly and the head deep in the pillow.</summary>
        void PoseSleep()
        {
            float breath = Mathf.Sin(m_Breath * 0.55f + Seed);
            m_HipPitch = -85f;
            SetChest(0f, -79f - breath * 1.3f, 0f);
            PutHips(new Vector3(0f, 0.115f, 0f) * m_K);
            m_HeadPitch = -66f;
            m_NeckLimit = 30f; m_LookFree = 0.35f; m_LookSpeed = 0.35f;
            Quaternion chest = m_Fresh ? RigMath.X(-79f) : m_T[Chest];
            Vector3 spine = m_P0[ArmL] - m_P0[Hips];
            spine.x = 0f;
            Vector3 shoulders = m_Fresh ? m_P0[Hips] + m_HipShift + chest * spine : (m_P[ArmL] + m_P[ArmR]) * 0.5f;
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s);
                m_AnkleGoal[s] = new Vector3(side * 0.080f, 0.070f, 0.470f) * m_K;
                m_FootGoal[s] = RigMath.Y(side * 16f) * RigMath.About(m_RollAxis[s], -72f);
                m_Knee[s] = new Vector3(side * 0.10f, 1f, 0f);
                m_PoseHand[s] = shoulders + chest * new Vector3(side * 0.040f, -0.180f + side * 0.012f, 0.190f + breath * 0.005f) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(side * 1f, 0.05f, 0.25f);
            }
        }

        void PoseRow(float dt)
        {
            // the oars lead when there are any; otherwise the arms row by themselves
            float reach;
            if (m_Reach[0].Handle != null || m_Reach[1].Handle != null)
            {
                Vector3 hand = m_Reach[1].Handle != null ? m_Reach[1].Handle.position : m_Reach[0].Handle.position;
                reach = Mathf.Clamp((Body(hand).z / m_K - 0.27f) / 0.14f, -1f, 1f);
            }
            else
            {
                m_RowPhase += dt * Mathf.Lerp(1.6f, 3.4f, Mathf.Clamp01(m_PoseSpeed));
                reach = Mathf.Cos(m_RowPhase);
            }
            Sit(dt, -4f + reach * 9f, reach * 21f, 0.112f);
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s);
                m_AnkleGoal[s] = new Vector3(side * 0.10f, -0.075f, 0.385f - reach * 0.012f) * m_K;
                m_FootGoal[s] = RigMath.About(m_RollAxis[s], -22f);
                m_Knee[s] = new Vector3(side * 0.25f, 1f, 0.3f);
                m_PoseHand[s] = new Vector3(side * 0.16f, 0.235f + 0.045f * Mathf.Sin(m_RowPhase), 0.27f + 0.14f * reach) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(side * 0.6f, -0.75f, -0.4f);
                m_ShoulderFwd[s] = reach * 9f;
            }
        }

        void PoseSwing(float dt)
        {
            float along = Vector3.Dot(m_Velocity, m_Rot * Vector3.forward) / m_RootK;
            m_Pump = RigMath.To(m_Pump, Mathf.Clamp(along / 2.4f, -1f, 1f), 0.09f, dt);
            float out01 = 0.5f + 0.5f * m_Pump;
            Sit(dt, -7f - m_Pump * 9f, -5f - m_Pump * 17f, 0.112f);
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s), late = s == 0 ? 0.015f : 0f;
                m_AnkleGoal[s] = Vector3.Lerp(new Vector3(side * 0.075f, -0.185f, 0.115f + late), new Vector3(side * 0.075f, 0.010f, 0.430f - late), out01) * m_K;
                m_FootGoal[s] = RigMath.About(m_RollAxis[s], Mathf.Lerp(38f, -8f, out01));
                m_Knee[s] = new Vector3(side * 0.10f, 1f, 0.8f);
                m_PoseHand[s] = new Vector3(side * 0.235f, 0.50f, 0.05f) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(side * 0.6f, -0.8f, -0.1f);
                m_ShoulderUp[s] = 6f;
            }
            m_HeadPitch = -m_Pump * 6f;
        }

        void PoseRide(float dt)
        {
            float pace = Mathf.Clamp01(m_PoseSpeed / 8f);
            Sit(dt, -2f + pace * 9f, 5f + pace * 14f, 0.115f);
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s);
                m_AnkleGoal[s] = new Vector3(side * 0.255f, -0.235f, 0.055f) * m_K;
                m_FootGoal[s] = RigMath.Y(side * 12f) * RigMath.About(m_RollAxis[s], 8f + m_Lean.z);
                m_Knee[s] = new Vector3(side * 0.9f, 0.45f, 0.9f);
                m_PoseHand[s] = new Vector3(side * 0.10f, 0.165f, 0.265f) * m_K;
                m_PoseHandGoal[s] = 1f;
                m_Elbow[s] = new Vector3(side * 0.8f, -0.6f, -0.3f);
            }
        }
    }
}
