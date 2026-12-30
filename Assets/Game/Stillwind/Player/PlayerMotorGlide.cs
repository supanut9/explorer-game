using UnityEngine;

namespace Stillwind
{
    // Gliding: speed is height and height is speed. Pushing forward dives, letting go pulls up and climbs a little.
    sealed partial class PlayerMotor
    {
        /// <summary>Degrees the wing leans, to the right.</summary>
        public float Bank { get; private set; }
        /// <summary>-1 slow and nose up, 1 a full dive.</summary>
        public float Dive { get; private set; }
        /// <summary>0..1, legs out and nose up just before touching down.</summary>
        public float Flare { get; private set; }
        /// <summary>Speed through the air in m/s.</summary>
        public float AirSpeed { get; private set; }
        public float GlideTime { get; private set; }
        /// <summary>Metres won from updrafts in this flight.</summary>
        public float Lifted { get; private set; }
        /// <summary>How strongly an updraft carries right now, in m/s.</summary>
        public float Rising { get; private set; }

        /// <summary>0..1, a breath takes the player somewhere and the stick has little to say.</summary>
        public float Borne { get; private set; }

        float m_BankSpeed, m_DiveSpeed, m_Course, m_Climb, m_ClimbSpeed, m_PitchRate;
        Vector3 m_Slip, m_Gust;

        void OpenGlider()
        {
            Vector3 flat = RigMath.Flat(Velocity);
            float speed = flat.magnitude;
            State = MoveState.Glide;
            m_JumpWish = m_Coyote = 0f;
            m_Rising = m_Thrown = false;
            Circles = false;
            m_Round = GlideTime = Lifted = Rising = Borne = Flare = Bank = m_BankSpeed = Dive = m_DiveSpeed = m_ClimbSpeed = m_PitchRate = 0f;
            m_Course = speed > 1.5f ? RigMath.Yaw(flat) : Yaw;
            // a long fall becomes speed
            AirSpeed = Mathf.Clamp(Mathf.Max(speed, 5.5f) + Mathf.Max(-Velocity.y - 3f, 0f) * 0.4f, 5.5f, m_Feel.glideFast);
            m_Climb = Mathf.Clamp(Velocity.y, -m_Feel.fallMax, 4f);
            m_Slip = Vector3.zero;
            m_Gust = Vector3.zero;
            Body.Hover(PlayerBody.StepAir);
            GliderOpened?.Invoke();
        }

        /// <summary>Puts the wing away. With fall the player drops from here, otherwise the caller says what comes next.</summary>
        void FoldGlider(bool fall)
        {
            if (State != MoveState.Glide) return;
            if (fall) { State = MoveState.Air; AirTime = 0.2f; m_Rising = false; m_Leapt = true; m_Drift = m_Gust; }
            Rising = Flare = 0f;
            GliderClosed?.Invoke();
        }

        void Soar(float dt, in Wish w)
        {
            GlideTime += dt;
            AirTime += dt;
            if (w.Jump && GlideTime > 0.15f)
            {
                Wish still = w;
                still.Jump = false;
                FoldGlider(true);
                Fall(dt, still);
                return;
            }

            // how close is the ground, here and where the flight leads
            Clearance = PlayerBody.Air(Position, 12f, out bool water);
            Vector3 ahead = RigMath.Heading(m_Course);
            float room = Clearance;
            if (Clearance < 9f && !water) room = Mathf.Min(room, PlayerBody.Air(Position + ahead * (AirSpeed * 0.45f) + Vector3.up * 2f, 14f, out bool wet) - 2f + (wet ? 9f : 0f));
            float touch = water ? 0f : RigMath.Smooth(2.6f, 0.7f, room + Mathf.Max(m_Climb, 0f) * 0.5f) * RigMath.Smooth(0.2f, 0.6f, GlideTime);
            Flare = RigMath.To(Flare, touch, 0.09f, dt);

            float lift = Updraft.At(Position, out Vector3 inward, out float wide);
            // Hands off in rising air: the wing goes round and round in it by itself, as a buzzard does. Alone nobody would manage a circle that tight.
            Vector3 middle = inward * wide;
            bool free = Flare < 0.1f && Borne < 0.1f && Mathf.Abs(w.Stick.x) < 0.1f && w.Stick.y < 0.1f;
            Circles = free && (lift > 0.6f || m_Round != 0f && Updraft.Beside(Position, 2.2f, out middle, out wide)); // too fast to stay in it at once: round, and back in
            Steer(dt, w, middle, wide);
            Trim(dt, w);
            Rising = RigMath.To(Rising, lift, 0.16f, dt);

            float v = AirSpeed, slow = m_Feel.glideSlow, trim = m_Feel.glideTrim, fast = m_Feel.glideFast;
            float sink = m_Feel.glideSink * (v < trim ? Mathf.Lerp(0.76f, 1f, Mathf.InverseLerp(slow, trim, v)) : Mathf.Lerp(1f, 1.4f, Mathf.InverseLerp(trim, fast, v)));
            sink += Mathf.Max(slow - v, 0f) * 0.45f + (1f - Mathf.Cos(Bank * Mathf.Deg2Rad)) * 2.4f;
            sink *= 1f - 0.45f * Flare;
            float climb = -sink - v * m_PitchRate / 14f * (1f - Flare) + Rising;
            RigMath.Follow(ref m_Climb, ref m_ClimbSpeed, climb, Mathf.Lerp(0.10f, 0.17f, GlideTime / 0.6f), dt);

            m_Slip *= Mathf.Exp(-3f * dt);
            m_Gust = RigMath.To(m_Gust, Wind.At(Position) * (1.7f * (1f - Flare)), 0.45f, dt);
            ahead = RigMath.Heading(m_Course);
            Velocity = ahead * AirSpeed + m_Slip + m_Gust + inward * Rising * 0.12f + Homeward(Position) * 19f + Vector3.up * m_Climb;
            Borne = RigMath.To(Borne, Updraft.Carry(Position, out Vector3 breath), 0.25f, dt);
            if (Borne > 0.01f && breath != Vector3.zero)
            {
                Velocity = Vector3.Lerp(Velocity, breath, Borne);
                m_Climb = Mathf.Lerp(m_Climb, breath.y, Borne);
                // face where it goes, lean into the spiral
                float turn = Mathf.DeltaAngle(m_Course, RigMath.Yaw(RigMath.Flat(breath)));
                m_Course = Mathf.Repeat(m_Course + turn * Mathf.Min(3.5f * dt * Borne, 1f) + 180f, 360f) - 180f;
                Bank = Mathf.Lerp(Bank, Mathf.Clamp(turn * 0.6f, -24f, 24f), Mathf.Min(4f * dt * Borne, 1f));
                AirSpeed = Mathf.Lerp(AirSpeed, Mathf.Max(RigMath.Flat(breath).magnitude, 6f), Mathf.Min(3f * dt * Borne, 1f));
            }
            Vector3 to = Body.Slide(Position, Velocity * dt, false, ref Velocity);
            Unstick(ref to);
            Lifted += Mathf.Max(to.y - Position.y, 0f) * Mathf.Clamp01(Rising);

            if (Submerged(to)) { FoldGlider(false); Position = to; Velocity.y = m_Climb; StartSwimming(); return; }
            bool ground = Body.Probe(to, 0.05f, out Footing f) && to.y <= f.Y + 0.03f;
            Position = to;
            if (ground && m_Climb < 1f) { TouchDown(f); return; }
            if (Body.HitSpeed > 0.5f) Bump(Body.HitNormal, Body.HitSpeed);
        }

        /// <summary>Riding up in a column without being steered.</summary>
        public bool Circles { get; private set; }
        float m_Round;

        /// <summary>The lean that takes the wing round a middle that lies so far off.</summary>
        float Circle(Vector3 middle, float wide)
        {
            Vector3 way = RigMath.Heading(m_Course);
            float far = middle.magnitude, round = Mathf.Min(wide * 0.55f, 5.2f);
            Vector3 to = far > 0.2f ? middle * (1f / far) : way;
            if (m_Round == 0f) m_Round = way.z * to.x - way.x * to.z >= 0f ? 1f : -1f; // the shorter way round
            var along = new Vector3(-to.z, 0f, to.x) * m_Round; // the middle at the right hand when it turns right
            float off = Mathf.DeltaAngle(m_Course, RigMath.Yaw(along + to * Mathf.Clamp((far - round) * 0.32f, -0.9f, 1.4f)));
            float keep = m_Round * AirSpeed / round * Mathf.Rad2Deg / (m_Feel.glideTurn * Mathf.Sqrt(m_Feel.glideTrim / Mathf.Max(AirSpeed, 6f))) * m_Feel.glideBank;
            return Mathf.Clamp(keep + off * 0.9f, -m_Feel.glideBank, m_Feel.glideBank);
        }

        void Steer(float dt, in Wish w, Vector3 middle, float wide)
        {
            float x = w.Stick.x, y = Mathf.Max(w.Stick.y, 0f), push = Mathf.Min(Mathf.Sqrt(x * x + y * y), 1f), goal = 0f;
            if (push > 0.06f)
            {
                float off = Mathf.DeltaAngle(m_Course, w.View + Mathf.Atan2(x, y) * Mathf.Rad2Deg);
                goal = Mathf.Clamp(off * 1.35f, -m_Feel.glideBank, m_Feel.glideBank) * RigMath.Smooth(0f, 0.8f, push);
            }
            if (Circles) goal = Circle(middle, wide); else m_Round = 0f;
            // Past the edge of the map the wind takes the wing round, at last whatever the stick says.
            Vector3 home = Homeward(Position);
            if (home != Vector3.zero)
                goal = Mathf.Lerp(goal, Mathf.Clamp(Mathf.DeltaAngle(m_Course, RigMath.Yaw(home)) * 1.35f, -m_Feel.glideBank, m_Feel.glideBank), push > 0.06f ? RigMath.Smooth(0.35f, 0.7f, home.magnitude) : RigMath.Smooth(0f, 0.1f, home.magnitude));
            goal *= 1f - 0.7f * Flare;
            float bank = Bank;
            RigMath.Follow(ref bank, ref m_BankSpeed, goal, 0.15f, dt);
            Bank = bank;
            float rate = m_Feel.glideTurn * Mathf.Sin(Bank * Mathf.Deg2Rad) / Mathf.Sin(m_Feel.glideBank * Mathf.Deg2Rad) * Mathf.Sqrt(m_Feel.glideTrim / Mathf.Max(AirSpeed, 6f));
            m_Course = Mathf.Repeat(m_Course + rate * dt + 180f, 360f) - 180f;
            TurnTo(m_Course, 0.045f, dt);
        }

        void Trim(float dt, in Wish w)
        {
            float y = w.Stick.y, dive = Dive;
            RigMath.Follow(ref dive, ref m_DiveSpeed, Mathf.Clamp(y, -1f, 1f), 0.10f, dt);
            Dive = dive;
            float goal = y > 0f ? Mathf.Lerp(m_Feel.glideTrim, m_Feel.glideFast, y) : Mathf.Lerp(m_Feel.glideTrim, m_Feel.glideSlow, -y);
            if (Circles) goal = 7.4f;
            goal = Mathf.Lerp(goal, 6.5f, Flare);
            float up = AirSpeed < m_Feel.glideTrim ? 4.5f : 3.6f, down = Mathf.Lerp(4.6f, 9f, Flare);
            float change = Mathf.Clamp((goal - AirSpeed) * 2.4f, -down, up);
            AirSpeed += change * dt;
            m_PitchRate = RigMath.To(m_PitchRate, change, 0.10f, dt);
        }

        void TouchDown(in Footing f)
        {
            float hit = Mathf.Max(-m_Climb, 0f);
            Vector3 run = RigMath.Flat(Velocity);
            FoldGlider(false);
            Settle(Position, f, 0f);
            if (f.Steep) { Velocity = run + Vector3.up * m_Climb; StartSliding(f); return; }
            Stand(f);
            Velocity = Vector3.ClampMagnitude(run, m_Feel.sprint);
            Landed?.Invoke(hit);
        }

        /// <summary>A wall in the way: a glancing touch turns the flight along it, a hard one ends it.</summary>
        void Bump(Vector3 wall, float speed)
        {
            Vector3 flat = RigMath.Flat(wall);
            if (wall.y < -0.5f) { m_Climb = Mathf.Min(m_Climb, 0f); return; } // a ceiling
            if (flat.sqrMagnitude < 0.02f) return;
            flat = flat.normalized;
            if (speed > 4.5f)
            {
                Bumped?.Invoke(speed);
                FoldGlider(true);
                m_Drift = Vector3.zero;
                Velocity = flat * 2.6f + Vector3.up * Mathf.Clamp(m_Climb, -2f, 1.5f);
                return;
            }
            Vector3 along = RigMath.Square(RigMath.Heading(m_Course), flat, flat);
            AirSpeed = Mathf.Max(AirSpeed * Mathf.Max(Vector3.Dot(along, RigMath.Heading(m_Course)), 0.4f), 5f);
            m_Course = RigMath.Yaw(along + flat * 0.12f);
            m_Slip = flat * 1.8f;
        }

        /// <summary>Past the edge of the map the sea pushes back, softly at first. Length 0..1.</summary>
        internal static Vector3 Homeward(Vector3 p)
        {
            float far = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) - 370f;
            return far <= 0f ? Vector3.zero : RigMath.Flat(-p).normalized * RigMath.Smooth(0f, 70f, far);
        }
    }
}
