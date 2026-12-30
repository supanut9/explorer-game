using UnityEngine;

namespace Stillwind
{
    /// <summary>A real swing. Lean with it in rhythm and it goes higher, let go near the top and it throws you.
    /// Needs a child "seat" whose pivot is up at the beam; it swings toward +Z.</summary>
    [DisallowMultipleComponent]
    public sealed class SwingSeat : Mount
    {
        const float Highest = 1.24f; // 71 degrees

        Part seat;
        Transform ropeR, ropeL;
        Breeze wind;
        ISoundLoop ears;
        Vector3 cameFrom, leapFrom;
        float a, w, length = 2.2f, lean, creak, flying, idle;
        bool forward;
        string windSound;

        public override string Prompt => "Swing";
        public override float Range => 1.7f;
        public override Vector3 Focus => SeatAt + Vector3.up * 0.35f;
        protected internal override float WakeRadius => 45f;
        protected internal override bool Busy => base.Busy || flying > 0f;
        Vector3 SeatAt => seat.Exists ? seat.T.position + Hang(a) : transform.position + Vector3.up * 0.5f;
        // From the beam to the middle of the board, in the world.
        Vector3 Hang(float angle) => transform.rotation * new Vector3(0f, -Mathf.Cos(angle), Mathf.Sin(angle)) * length;

        void Start()
        {
            seat = new Part(this, "seat");
            windSound = "wind_glide";
            if (!seat.Exists) return;
            Airy(seat.T);
            float half = 0.26f;
            if (Measure(seat.T, transform, out Bounds box))
            {
                // The board is the lowest thing on the ropes.
                length = Mathf.Max(0.8f, transform.InverseTransformPoint(seat.T.position).y - box.min.y - 0.05f) * transform.lossyScale.y;
                half = Mathf.Clamp(box.extents.x - 0.03f, 0.18f, 0.36f);
            }
            Vector3 board = seat.T.position + Hang(0f);
            ropeR = Point("hand_r", seat.T);
            ropeL = Point("hand_l", seat.T);
            ropeR.position = board + transform.right * half + transform.up * 0.52f + transform.forward * 0.03f;
            ropeL.position = board - transform.right * half + transform.up * 0.52f + transform.forward * 0.03f;
        }

        public override void Interact(IPlayer player)
        {
            cameFrom = player.Position;
            if (!seat.Exists) { TakeHold(player, PlayerPose.SitBench, transform, SeatAt, transform.rotation); return; }
            Quaternion facing = transform.rotation * Quaternion.AngleAxis(-a * Mathf.Rad2Deg, Vector3.right);
            TakeHold(player, PlayerPose.Swing, seat.T, SeatAt, facing, ropeR, ropeL);
            w += 0.35f; // the weight of somebody hopping on
            lean = 0f;
            idle = 0f;
            Sfx.Play("rope_creak", SeatAt, 0.8f, Vary(), 24f);
            Frame(6.2f, 1.7f, 54f);
            ShareView(transform.eulerAngles.y, 36f); // one sees the ropes, the feet and where they fly
        }

        protected override void Ride(float dt)
        {
            if (WantsOff) { JumpOff(); return; }
            if (!seat.Exists) return;
            // Any direction works by its share along the swing: forward with the camera behind, sideways with the camera beside it.
            float push = Mathf.Clamp(Vector3.Dot(Rider.MoveInput, transform.forward), -1f, 1f);
            float raw = Rider.RawInput.y;
            if (Mathf.Abs(raw) > Mathf.Abs(push)) push = raw;
            lean = Mathf.MoveTowards(lean, push, dt * 5f);
            bool rhythm = push * w > 0f || Mathf.Abs(w) < 0.05f;
            float room = Mathf.Clamp01((Highest - Mathf.Abs(a)) / 0.35f) * Mathf.Clamp01((Highest - Top()) / 0.2f);
            w += push * (rhythm ? 0.42f * room : 0.25f) * dt;

            float speed = Mathf.Abs(w) * length;
            ears ??= Sfx.Loop(windSound, transform, 0f, 30f);
            ears.Volume = Mathf.Clamp01((speed - 1.2f) / 4.5f) * 0.75f;
            ears.Pitch = 0.8f + speed * 0.07f;
            float rush = Comfort.CalmCamera ? 0f : speed; // a lens that opens and closes with every swing makes some people sick
            Frame(6.2f + rush * 0.12f, 1.7f, 54f + rush * 2.6f);
            idle = Mathf.Abs(push) > 0.2f ? 0f : idle + dt;
            if (idle > 2.5f && Top() < 0.3f) { Tell("[Move] swing forward and back", SeatAt + Vector3.up * 1.1f); }
            else if (Top() > 0.85f && a > 0.25f && w > 0f) Tell("[Jump] jump off!", SeatAt + Vector3.up * 1.2f);
            else Quiet();
        }

        /// <summary>How far this swing will go, in radians.</summary>
        float Top()
        {
            float c = Mathf.Cos(a) - w * w * length / (2f * 9.81f);
            return Mathf.Acos(Mathf.Clamp(c, -1f, 1f));
        }

        void JumpOff()
        {
            float top = Top(), power = Mathf.Sqrt(2f * 9.81f * length * Mathf.Max(0f, 1f - Mathf.Cos(top)));
            if (power < 1.5f || a < -0.1f && w <= 0f)
            {
                // Hardly moving, or on the way back: just get off.
                float yaw = transform.eulerAngles.y;
                if (Mathf.Abs(a) < 0.45f && Stand(Rider.Position + transform.forward * 0.6f, out Vector3 feet, transform) && Fits(feet)) StepOff(feet, yaw, 0.45f, 0.1f);
                else LetGo(transform.forward * 1.5f + Vector3.up * 2f);
                w -= 0.5f;
                return;
            }
            // The nearer to the top, the better the throw: the best one carries about eight metres.
            float good = Mathf.Clamp01(a / Mathf.Max(0.2f, top)), up = Mathf.Clamp(a * Mathf.Rad2Deg + 8f, 26f, 46f) * Mathf.Deg2Rad;
            Vector3 v = (transform.forward * Mathf.Cos(up) + Vector3.up * Mathf.Sin(up)) * (power * (1.2f + 0.6f * good * good)) + Vector3.up * 1.6f;
            leapFrom = Rider.Position;
            flying = 6f;
            if (power > 2.4f) Progress.Discover("swing");
            Sfx.Play("rope_creak", SeatAt, 1f, 1.25f, 30f);
            Fx.Play(FxKind.WindRing, Rider.Position + Vector3.up * 0.7f, v.normalized, 0.8f);
            Cam.Rig?.Shake(0.12f, 0.25f);
            Fling(v);
            w = -Mathf.Abs(w) * 0.4f - 0.6f; // the empty board kicks back
        }

        protected override void Left() { ears?.Dispose(); ears = null; }

        protected override void Live(float dt)
        {
            if (flying > 0f) Watch(dt);
            if (!seat.Exists) return;
            wind.Step(transform.position, dt);
            float breath = Vector3.Dot(Wind.Direction, transform.forward) * wind.Now * (Ridden ? 0.05f : 0.55f) * (0.3f + 1.4f * Mathf.PerlinNoise(Time.time * 0.5f, 9f));
            // Two half steps keep the swing honest at low frame rates.
            for (int i = 0; i < 2; i++)
            {
                w += (-(9.81f / length) * Mathf.Sin(a) - w * (Ridden ? 0.09f : 0.32f) + breath) * dt * 0.5f;
                a += w * dt * 0.5f;
            }
            if (Mathf.Abs(a) > 1.35f) { a = Mathf.Sign(a) * 1.35f; w *= -0.2f; }
            seat.Turn(Quaternion.AngleAxis(-a * Mathf.Rad2Deg, Vector3.right));
            if (Ridden && Settled) Anchor.rotation = transform.rotation * Quaternion.AngleAxis(-a * Mathf.Rad2Deg - lean * Mathf.Sign(w) * 3f, Vector3.right);

            creak -= dt;
            if (w > 0f == forward) return;
            forward = !forward;
            float reach = Mathf.Abs(a);
            if (reach < 0.07f || creak > 0f) return;
            creak = 0.35f;
            Sfx.Play("rope_creak", seat.T.position, Mathf.Clamp01(reach * 0.8f) * (Ridden ? 1f : 0.45f), (forward ? 1.05f : 0.93f) * Vary(0.03f), 26f);
        }

        // Follows a leap to its end to tell how far it went.
        void Watch(float dt)
        {
            flying -= dt;
            if (!Player.Exists || flying > 5.6f) return;
            var p = Player.Current;
            if (p.State == MoveState.Glide || p.State == MoveState.Attached) { flying = 0f; return; }
            if (p.State == MoveState.Air) return;
            flying = 0f;
            float far = Flat(p.Position - leapFrom).magnitude;
            if (p.State == MoveState.Swim) { Hint("A leap with a splash", 3f); return; }
            if (far < 2.5f) return;
            Hint($"A leap of {far:0.0} metres", 3.5f);
            if (far > 6f) p.Emote("cheer");
        }

        protected override void Greet() { if (Mathf.Abs(w) < 0.4f) w += 0.22f; }
        public override void Bump(Vector3 point, Vector3 velocity) => w += Mathf.Clamp(Vector3.Dot(velocity, transform.forward) * 0.18f, -1.2f, 1.2f);

        protected internal override void StartOver()
        {
            base.StartOver();
            a = w = flying = 0f;
            seat.Turn(Quaternion.identity);
        }
    }
}
