using UnityEngine;

namespace Stillwind
{
    // Feet: each one either stands on a fixed spot of the ground or swings to the next one.
    // Everything lives in world space, so a foot that bears weight cannot slide.
    public sealed partial class HumanRig
    {
        struct Foot
        {
            public bool Down, Wrapped, Aimed;
            public float U, Left, Extra, LastPhase, Roll, LiftRoll, Since;
            public float LandY, Melt, MeltV; // the height it is going to, and what is left of the last time that jumped
            public Vector3 Ground, Normal, Lift, Goal, GoalNormal;
            public float Yaw, GoalYaw;
        }

        readonly Foot[] m_Foot = new Foot[2];
        bool m_Striding;
        float m_Phase, m_Duty = 0.64f, m_StrideRate = 0.8f, m_RestTime, m_StanceSplit, m_StanceWide;
        readonly float[] m_HeelUp = new float[2];

        /// <summary>0..1 through a double step. The left foot lands at 0, the right one at 0.5.</summary>
        public float StridePhase => m_Phase;
        public bool Striding => m_Striding;

        // Steps a second, and how far the body travels over one planted foot, for the explorer's legs.
        static float Cadence(float v)
        {
            if (v < 1f) return Mathf.Lerp(1.6f, 2.3f, v);
            if (v < 1.9f) return Mathf.Lerp(2.3f, 3.1f, (v - 1f) / 0.9f);
            if (v < 5.2f) return Mathf.Lerp(3.1f, 3.6f, (v - 1.9f) / 3.3f);
            return Mathf.Min(3.6f + (v - 5.2f) * 0.2f, 4.5f);
        }

        static float StrideReach(float v)
        {
            if (v < 1f) return Mathf.Lerp(0.16f, 0.52f, v);
            return v < 1.9f ? Mathf.Lerp(0.52f, 0.60f, (v - 1f) / 0.9f) : 0.60f;
        }

        void UpdateFeet(float dt)
        {
            Vector3 v = RigMath.Flat(m_Velocity);
            float speed = v.magnitude, reference = speed / m_RootK;
            bool skate = Skid > 0.5f, go = !skate && reference > (m_Striding ? 0.12f : 0.26f);
            float cadence = Cadence(reference) * Style.tempo / m_RootK;
            float reach = StrideReach(reference) * m_K / Style.tempo;
            float duty = Mathf.Clamp(reach * cadence / Mathf.Max(2f * speed, 0.01f), 0.16f, 0.64f);
            Vector3 dir = speed > 0.01f ? v * (1f / speed) : m_Rot * Vector3.forward;
            m_StrideRate = cadence * 0.5f;
            if (go && !m_Striding) StartStride(dir);
            else if (!go && m_Striding)
            {
                m_Striding = false;
                m_RestTime = 0f;
                for (int i = 0; i < 2; i++) m_Foot[i].Left = Mathf.Min(m_Foot[i].Left, 0.22f);
            }
            m_Duty = m_Striding ? RigMath.To(m_Duty, duty, 0.035f, dt) : 0.64f;
            if (m_Striding) m_Phase = Mathf.Repeat(m_Phase + m_StrideRate * dt, 1f);

            float ahead = Mathf.Lerp(0.46f, 0.38f, m_Run);
            for (int i = 0; i < 2; i++) MoveFoot(i, dt, v, dir, reach, ahead);
            if (!m_Striding && !skate) Shuffle(dt);
            for (int i = 0; i < 2; i++) PlaceFoot(i, dt);
        }

        void StartStride(Vector3 dir)
        {
            m_Striding = true;
            int first;
            float phase = m_Duty + 0.001f;
            if (m_Foot[0].Down != m_Foot[1].Down)
            {
                first = m_Foot[0].Down ? 1 : 0; // already stepping: keep that step
                phase = Mathf.Clamp(1f - m_Foot[first].Left * m_StrideRate, 0.4f, 0.97f);
            }
            else
            {
                float lead = Vector3.Dot(m_Foot[0].Ground - m_Foot[1].Ground, dir);
                first = Mathf.Abs(lead) > 0.05f * m_K ? (lead < 0f ? 0 : 1) : Vector3.Dot(dir, m_Rot * Vector3.right) > 0f ? 1 : 0;
            }
            m_Phase = Mathf.Repeat(phase - first * 0.5f, 1f);
            for (int i = 0; i < 2; i++)
            {
                m_Foot[i].LastPhase = Mathf.Repeat(m_Phase + i * 0.5f, 1f);
                m_Foot[i].Wrapped = false;
                m_Foot[i].Extra = 0f;
            }
        }

        void MoveFoot(int i, float dt, Vector3 v, Vector3 dir, float reach, float ahead)
        {
            ref Foot f = ref m_Foot[i];
            float phase = Mathf.Repeat(m_Phase + i * 0.5f, 1f);
            if (f.Down)
            {
                f.Since += dt;
                if (m_Striding)
                {
                    float left = (1f - phase) / m_StrideRate;
                    bool due = phase >= m_Duty && phase < 0.93f;
                    if (!due && f.Since > 0.05f)
                    {
                        // the body ran away from this foot or turned on it: let go early
                        Vector3 home = m_Pos + m_Rot * new Vector3(Side(i) * Track(i), 0f, m_P0[FootL + i * 4].z) * m_Scale;
                        float behind = Vector3.Dot(home - f.Ground, dir) / m_Scale;
                        due = behind > reach * (1f - ahead) + 0.075f * m_K || Mathf.Abs(Mathf.DeltaAngle(f.Yaw, m_Yaw)) > 48f;
                    }
                    if (due) Raise(ref f, left);
                }
                float roll = 0f;
                if (m_Striding)
                {
                    float s = Mathf.Clamp01(phase / m_Duty), gait = RigMath.Smooth(0.1f, 1.1f, m_PoseSpeed);
                    float heelFrom = Mathf.Lerp(0.50f, 0.36f, m_Run);
                    roll = StrikeRoll * (1f - RigMath.Smooth(0f, 0.17f, s)) + gait * Mathf.Lerp(44f, 58f, m_Run) * Mathf.Pow(Mathf.Clamp01((s - heelFrom) / (1f - heelFrom)), 1.6f);
                    if (phase > m_Duty + 0.2f) roll = 0f;
                }
                else roll = m_HeelUp[i];
                if (f.Down) f.Roll = Mathf.MoveTowards(f.Roll, roll, (m_Striding ? 1300f : 160f) * dt);
            }
            if (!f.Down)
            {
                if (m_Striding)
                {
                    if (phase < f.LastPhase - 0.5f) f.Wrapped = true;
                    f.Left = (f.Wrapped ? -phase : 1f - phase) / m_StrideRate + f.Extra;
                }
                else f.Left -= dt;
                f.U += (1f - f.U) * Mathf.Clamp01(dt / Mathf.Max(f.Left + dt, dt));
                Aim(i, ref f, v, dir, reach * ahead);
                if (f.Left <= 0f) Plant(i, ref f);
            }
            f.LastPhase = phase;
        }

        float StrikeRoll => Mathf.Lerp(-15f, -4f, m_Run) * RigMath.Smooth(0.25f, 1.1f, m_PoseSpeed);

        /// <summary>Half the distance between the feet: narrow when running, as real feet are.</summary>
        float Track(int i)
        {
            float rest = Mathf.Abs(m_P0[FootL + i * 4].x) * Style.width;
            return Mathf.Lerp(Mathf.Lerp(rest + m_StanceWide * m_K, rest * 0.70f, m_Walk), rest * 0.38f, m_Run);
        }

        void Raise(ref Foot f, float seconds)
        {
            f.Down = f.Wrapped = f.Aimed = false;
            f.U = f.Melt = f.MeltV = 0f; // Lift is where it was seen last
            f.Extra = Mathf.Max(0f, 0.13f - seconds);
            f.Left = seconds + f.Extra;
            f.LiftRoll = f.Roll;
            f.Goal = f.Ground;
            f.GoalNormal = f.Normal;
            f.GoalYaw = f.Yaw;
            m_RestTime = 0f;
        }

        void Plant(int i, ref Foot f)
        {
            f.Down = true;
            f.Since = 0f;
            f.Ground = f.Goal;
            f.Normal = f.GoalNormal;
            f.Yaw = f.GoalYaw;
            f.Roll = m_Striding ? StrikeRoll : 0f;
            m_RestTime = 0f;
            Footfall?.Invoke(i, f.Ground, m_Striding ? Mathf.Clamp01(0.25f + m_PoseSpeed * 0.105f) : 0.12f);
        }

        /// <summary>Keep choosing the landing spot until the foot is there: where the hip will be, plus a bit ahead.</summary>
        void Aim(int i, ref Foot f, Vector3 v, Vector3 dir, float ahead)
        {
            float time = Mathf.Max(f.Left, 0f);
            float turn = Mathf.Clamp(m_TurnRate * (time + (m_Striding ? 0.05f : 0f)), -65f, 65f);
            float yaw = m_Yaw + turn;
            Vector3 at = m_Pos;
            if (m_Striding) at += RigMath.Y(turn * 0.5f) * v * time + RigMath.Y(turn) * dir * (ahead * m_Scale);
            float straight = -Side(i) * 5f * m_Run; // running feet point forward, resting feet a little out
            at += RigMath.Y(yaw) * new Vector3(Side(i) * Track(i), 0f, m_P0[FootL + i * 4].z + Split(i)) * m_Scale;
            f.GoalYaw = yaw + straight;
            if (Ground(at, out Vector3 p, out Vector3 n) && Mathf.Abs(p.y - m_Pos.y) < 0.55f * m_K * m_Scale)
            {
                // a step right in front of the toes: stand on it instead of kicking it
                Vector3 toes = RigMath.Y(f.GoalYaw) * m_FootFwd[i] * (0.15f * m_K * m_Scale);
                if (n.y > 0.2f && Ground(p + toes, out Vector3 q, out Vector3 qn))
                {
                    float expected = p.y - (n.x * toes.x + n.z * toes.z) / n.y;
                    if (q.y - expected > 0.05f * m_K * m_Scale && q.y - m_Pos.y < 0.55f * m_K * m_Scale) { p.y = q.y; n = qn; }
                }
                f.Goal = p;
                f.GoalNormal = Sole(n, f.GoalYaw);
            }
            else { f.Goal = at; f.GoalNormal = Vector3.up; }
        }

        float Split(int i) => m_Striding ? 0f : (i == 0 ? 0.5f : -0.5f) * m_StanceSplit * m_K;

        /// <summary>Standing: small steps whenever a foot is no longer under the body, one at a time.</summary>
        void Shuffle(float dt)
        {
            if (!m_Foot[0].Down || !m_Foot[1].Down) return;
            m_RestTime += dt;
            int worst = -1;
            float most = 0f;
            for (int i = 0; i < 2; i++)
            {
                Vector3 home = m_Pos + m_Rot * new Vector3(Side(i) * Track(i), 0f, m_P0[FootL + i * 4].z + Split(i)) * m_Scale;
                float off = RigMath.Flat(home - m_Foot[i].Ground).magnitude / (m_K * m_Scale);
                float score = off / 0.12f + Mathf.Abs(Mathf.DeltaAngle(m_Foot[i].Yaw, m_Yaw)) / 36f;
                if (score > most) { most = score; worst = i; }
            }
            if (worst >= 0 && most > (m_RestTime > 0.3f ? 0.45f : 1f)) Raise(ref m_Foot[worst], Mathf.Lerp(0.30f, 0.16f, (most - 0.8f) * 0.5f));
        }

        /// <summary>How much of the way up or down to its next place a foot has done: up early, down late.</summary>
        static float Climb(float way, float u) => way * (way > 0f ? RigMath.Smooth(0f, 0.6f, u) : RigMath.Smooth(0.3f, 1f, u));

        void PlaceFoot(int i, float dt)
        {
            ref Foot f = ref m_Foot[i];
            Vector3 ankle;
            Quaternion rot;
            RigMath.Follow(ref f.Melt, ref f.MeltV, 0f, f.Melt > 0f ? 0.06f : 0.035f, dt);
            if (f.Down)
            {
                Contact(i, f.Ground, f.Normal, f.Yaw, f.Roll, out ankle, out rot);
                if (f.Aimed && Mathf.Abs(ankle.y - f.LandY) > 0.03f * m_K * m_Scale) f.Melt += f.LandY - ankle.y; // it slipped in the last moment
                f.Aimed = false;
                ankle.y += f.Melt;
                m_Toe[i] = Mathf.Max(f.Roll, 0f) * 0.9f;
                f.Lift = ankle;
            }
            else
            {
                float u = f.U, e = Mathf.Lerp(u * u * (3f - 2f * u), u, m_Striding ? Mathf.Lerp(0.12f, 0.46f, m_Run) : 0.12f);
                float strike = m_Striding ? StrikeRoll : 0f;
                Contact(i, f.Goal, f.GoalNormal, f.GoalYaw, strike, out Vector3 land, out _);
                ankle = Vector3.Lerp(f.Lift, land, e);
                // the landing spot slipped over the edge of a step: the foot goes there, but not in one frame
                if (f.Aimed && Mathf.Abs(land.y - f.LandY) > 0.03f * m_K * m_Scale) f.Melt += Climb(f.LandY - f.Lift.y, u) - Climb(land.y - f.Lift.y, u);
                f.LandY = land.y;
                f.Aimed = true;
                float high = m_Striding ? Mathf.Lerp(0.030f + 0.022f * Mathf.Min(m_PoseSpeed, 2f), Mathf.Lerp(0.18f, 0.23f, m_Sprint), m_Run) : 0.045f;
                ankle.y = f.Lift.y + Climb(land.y - f.Lift.y, u) + f.Melt
                    + high * Mathf.Lerp(1f, Style.bounce, 0.6f) * m_K * m_Scale * Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.78f));

                float mid = m_Striding ? Mathf.Lerp(20f, Mathf.Lerp(66f, 82f, m_Sprint), m_Run) * Mathf.Max(m_Walk, 0.3f) : 14f;
                float end = m_Striding ? Mathf.Lerp(-17f, -9f, m_Run) * m_Walk : -4f;
                float roll = u < 0.32f ? Mathf.Lerp(f.LiftRoll, mid, RigMath.Smooth01(u / 0.32f))
                    : u < 0.80f ? Mathf.Lerp(mid, end, RigMath.Smooth01((u - 0.32f) / 0.48f)) : Mathf.Lerp(end, strike, RigMath.Smooth01((u - 0.80f) / 0.2f));
                Vector3 n = Vector3.Lerp(f.Normal, f.GoalNormal, e);
                float yaw = f.Yaw + Mathf.DeltaAngle(f.Yaw, f.GoalYaw) * RigMath.Smooth01(u * 1.15f);
                rot = Upright(n) * RigMath.Y(yaw) * RigMath.About(m_RollAxis[i], roll);
                m_Toe[i] = Mathf.Max(f.LiftRoll, 0f) * 0.9f * (1f - RigMath.Smooth(0f, 0.3f, u));
                f.Roll = roll;
            }
            m_AnkleGoal[i] = Body(ankle);
            if (!f.Down)
            {
                // a free leg never stretches out sideways or like a goose, however sharp the turn
                Vector3 hip = m_P[ThighL + i * 4], d = m_AnkleGoal[i] - hip;
                float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z), far = 0.32f * m_K, soft = 0.06f * m_K;
                if (flat > far)
                {
                    float keep = (far + soft * (1f - Mathf.Exp((far - flat) / soft))) / flat;
                    m_AnkleGoal[i].x = hip.x + d.x * keep;
                    m_AnkleGoal[i].z = hip.z + d.z * keep;
                }
            }
            m_FootGoal[i] = m_InvRot * rot;
            m_Knee[i] = m_FootGoal[i] * m_FootFwd[i];
            m_Knee[i].y = 0f;
            m_Knee[i] = m_Knee[i].normalized * 0.6f + new Vector3(Side(i) * 0.09f, 0f, 0.5f);
        }

        /// <summary>A sole lies on the slope as far as an ankle can follow: far up or down, less to the side. With less than the whole slope, whoever stood on
        /// the root of the old tree seemed to hang there by the toes.</summary>
        static Vector3 Sole(Vector3 n, float yaw)
        {
            Vector3 flat = RigMath.Flat(n);
            float along = flat.sqrMagnitude > 1e-6f ? Mathf.Abs(Vector3.Dot(flat.normalized, RigMath.Y(yaw) * Vector3.forward)) : 0f;
            return Vector3.RotateTowards(Vector3.up, n, Mathf.Lerp(0.62f, 0.86f, along), 0f);
        }

        static Quaternion Upright(Vector3 normal) => normal.y > 0.9998f ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, normal);

        /// <summary>Ankle for a foot on the ground. roll above 0 lifts the heel around the ball of the foot, below 0 the toes around the heel.</summary>
        void Contact(int i, Vector3 ground, Vector3 normal, float yaw, float roll, out Vector3 ankle, out Quaternion rot)
        {
            Quaternion flat = Upright(normal) * RigMath.Y(yaw);
            rot = flat * RigMath.About(m_RollAxis[i], roll);
            Vector3 pivot = roll > 0f ? m_Toe0[i] : m_Heel0[i];
            ankle = ground + (flat * pivot + rot * (m_Ankle0[i] - pivot)) * m_Scale;
        }

        /// <summary>As high as the pose wants, but never higher than the legs can reach. The rounded limit is what makes the hips
        /// dip into every step, down slopes and over stairs.</summary>
        float HipHeight(Vector3 hip, float dt)
        {
            float y = hip.y;
            for (int i = 0; i < 2; i++)
            {
                Vector3 joint = m_T[Hips] * m_O[ThighL + i * 4];
                float dx = m_AnkleGoal[i].x - hip.x - joint.x, dz = m_AnkleGoal[i].z - hip.z - joint.z;
                float leg = (m_Thigh[i] + m_Shin[i]) * 0.985f;
                float top = m_AnkleGoal[i].y + Mathf.Sqrt(Mathf.Max(leg * leg - dx * dx - dz * dz, leg * leg * 0.2f)) - joint.y;
                if (!m_Foot[i].Down) top += RigMath.Smooth(0f, 0.3f, m_Foot[i].U) * (1f - RigMath.Smooth(0.62f, 1f, m_Foot[i].U)) * 0.4f * m_K;
                y = RigMath.SoftMin(y, top, 0.035f * m_K);
            }
            float low = m_P0[Hips].y * 0.30f;
            y = Mathf.Max(y, low);
            // The dips of every gait pass through here. What is quicker or more sudden than those is an edge under a foot: the hips have weight and take their time over it.
            float drop = hip.y - y, speed = (drop - m_Drop) / Mathf.Max(dt, 1e-4f), most = (0.9f + 0.17f * m_PoseSpeed) * m_K, turn = 70f * m_K * dt;
            m_Drop = drop;
            if (m_Fresh) m_DropMelt = m_DropMeltV = m_DropV = 0f;
            else
            {
                m_DropV = Mathf.Clamp(Mathf.Clamp(speed, m_DropV - turn, m_DropV + turn), -most, most);
                m_DropMelt -= (speed - m_DropV) * dt;
            }
            RigMath.Follow(ref m_DropMelt, ref m_DropMeltV, 0f, 0.07f, dt);
            return Mathf.Max(y - m_DropMelt, low);
        }
        float m_Drop, m_DropV, m_DropMelt, m_DropMeltV;

        // ---------------------------------------------------------------- getting onto the feet
        void StandStill()
        {
            for (int i = 0; i < 2; i++)
            {
                ref Foot f = ref m_Foot[i];
                f = default;
                Vector3 at = m_Pos + m_Rot * new Vector3(Side(i) * Track(i), 0f, m_P0[FootL + i * 4].z) * m_Scale;
                if (!Ground(at, out f.Ground, out f.Normal)) { f.Ground = at; f.Normal = Vector3.up; }
                f.Normal = Sole(f.Normal, m_Yaw);
                f.Yaw = f.GoalYaw = m_Yaw;
                f.Goal = f.Ground;
                f.GoalNormal = f.Normal;
                f.Down = true;
                f.Since = 1f;
                m_AnkleGoal[i] = m_FootOut[i] = m_FootOut2[i] = m_P0[FootL + i * 4];
                m_FootGoal[i] = m_FootRotOut[i] = Quaternion.identity;
            }
            m_Striding = false;
            m_Duty = 0.64f;
        }

        /// <summary>Back on the ground: stand where the feet are, and run on without a stumble when still moving.</summary>
        void FindFeet()
        {
            Vector3 v = RigMath.Flat(m_Velocity);
            float speed = v.magnitude, reference = speed / m_RootK;
            for (int i = 0; i < 2; i++)
            {
                ref Foot f = ref m_Foot[i];
                Vector3 at = World(m_P[FootL + i * 4]);
                at.y = m_Pos.y;
                if (!Ground(at, out f.Ground, out f.Normal)) { f.Ground = at; f.Normal = Vector3.up; }
                f.Normal = Sole(f.Normal, m_Yaw);
                f.Yaw = Mathf.MoveTowardsAngle(m_Yaw, RigMath.Yaw(m_Rot * (m_T[FootL + i * 4] * m_FootFwd[i])) - RigMath.Yaw(m_FootFwd[i]), 25f);
                f.Goal = f.Ground; f.GoalNormal = f.Normal; f.GoalYaw = f.Yaw;
                f.Roll = f.U = f.Extra = f.Since = f.Melt = f.MeltV = 0f;
                f.Wrapped = f.Aimed = false;
                f.Down = true;
                Contact(i, f.Ground, f.Normal, f.Yaw, 0f, out f.Lift, out _);
            }
            m_Striding = false;
            m_RestTime = 0f;
            if (reference < 1.1f) return;
            m_Striding = true;
            float cadence = Cadence(reference) * Style.tempo / m_RootK;
            m_StrideRate = cadence * 0.5f;
            m_Duty = Mathf.Clamp(StrideReach(reference) * m_K / Style.tempo * cadence / (2f * speed), 0.16f, 0.64f);
            int front = Vector3.Dot(m_Foot[0].Ground - m_Foot[1].Ground, v) > 0f ? 0 : 1;
            m_Phase = Mathf.Repeat(0.02f - front * 0.5f, 1f);
            for (int i = 0; i < 2; i++) m_Foot[i].LastPhase = Mathf.Repeat(m_Phase + i * 0.5f, 1f);
            ref Foot back = ref m_Foot[1 - front];
            back.Lift = World(m_P[FootL + (1 - front) * 4]);
            Raise(ref back, 0.48f / m_StrideRate);
            back.LiftRoll = 20f;
        }
    }
}
