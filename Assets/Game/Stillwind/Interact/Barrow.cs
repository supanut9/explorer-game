using UnityEngine;

namespace Stillwind
{
    /// <summary>Carts and wheelbarrows. Take the handles and walk: a barrow is pushed, a cart is pulled. It rolls along its own
    /// line, turns about its wheels, leans with the ground, rattles, and presses a track into the grass. Let go and it stands
    /// on its legs again. Front is +Z; children wheel_l and wheel_r (or wheel) turn when they exist.</summary>
    [DisallowMultipleComponent]
    public sealed class Barrow : Mount
    {
        [Tooltip("The right grip in the axes of the model. Zero: known for cart and wheelbarrow, else guessed from the size.")] public Vector3 grip;
        [Tooltip("Middle of the axle. Zero: from the wheels, else guessed.")] public Vector3 axle;

        static readonly Collider[] s_Touch = new Collider[16];
        Part wheelL, wheelR;
        Transform gripR, gripL;
        BoxCollider load;
        static readonly float[] s_Sides = { -1f, 1f };
        Homing home;
        Quaternion ground;
        Vector3 wheel, leg;        // where the wheels touch the ground; what it stands on when nobody holds it (model space)
        Vector3 place;             // where the feet of whoever holds it belong
        float carriedAt;           // how high the grips are then
        float yaw, speed, spin, stand, half = 0.4f, radius = 0.3f, turnL, turnR, squeak, track, quiet;
        Sway up;                   // 0 on its legs, 1 lifted by the handles
        bool cart, built, settled = true;

        public override string Prompt => cart ? "Pull the cart" : "Push the wheelbarrow";
        public override float Range => 1.6f;
        public override Vector3 Focus => transform.TransformPoint(new Vector3(0f, grip.y, grip.z));
        protected internal override float WakeRadius => 45f;
        protected internal override bool Busy => base.Busy || !settled;

        void Start()
        {
            cart = !Called("barrow");
            if (!Measure(transform, transform, out Bounds box)) box = new Bounds(new Vector3(0f, 0.4f, 0f), new Vector3(0.7f, 0.8f, 1.7f));
            var l = Named(this, "wheel_l", false);
            var r = Named(this, "wheel_r", false);
            if (l == null) l = Named(this, "wheel", false);
            if (l == null && !cart) l = Wheel();
            if (!cart) half = 0f; // one wheel turns on the spot without rolling
            wheelL = new Part(transform, l);
            wheelR = new Part(transform, r);
            if (axle == Vector3.zero) axle = l != null ? Vector3.Scale(transform.InverseTransformPoint(l.position), new Vector3(r != null ? 0f : 1f, 1f, 1f)) : cart ? new Vector3(0f, 0.46f, 0f) : new Vector3(0f, 0.225f, 0.70f);
            if (l != null && r != null) half = Mathf.Abs(transform.InverseTransformPoint(r.position).x);
            radius = Mathf.Max(0.1f, axle.y);
            if (grip == Vector3.zero) grip = cart ? new Vector3(0.36f, 0.75f, Mathf.Max(box.max.z - 0.10f, 1f)) : new Vector3(0.288f, 0.575f, Mathf.Min(box.min.z + 0.03f, -0.6f));
            leg = cart ? new Vector3(0f, 0f, 1f) : new Vector3(0f, 0f, -0.33f);
            stand = grip.z - axle.z + (cart ? -0.18f : -0.30f);
            carriedAt = grip.y + Mathf.Abs(grip.z - axle.z) * Mathf.Sin((cart ? 4f : 8.5f) * Mathf.Deg2Rad);

            // The space it needs, bed and wheels. Shafts and handles never fence anybody in.
            foreach (var c in GetComponentsInChildren<Collider>(true)) { c.enabled = false; Destroy(c); }
            if (!TryGetComponent(out Rigidbody body)) body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            load = gameObject.AddComponent<BoxCollider>();
            load.center = cart ? new Vector3(0f, 0.52f, 0f) : new Vector3(0f, 0.40f, 0.2f);
            load.size = cart ? new Vector3(1.44f, 0.98f, 1.74f) : new Vector3(0.62f, 0.68f, 1.36f);
            load.enabled = false; // it only says how much room there must be. Whoever climbs up stands on the hay, not in the air above it
            void Solid(float x, float y, float z, float wide, float high, float along)
            {
                var c = gameObject.AddComponent<BoxCollider>();
                c.center = new Vector3(x, y, z);
                c.size = new Vector3(wide, high, along);
            }
            if (cart)
            {
                Solid(0f, 0.385f, 0f, 1.02f, 0.77f, 1.66f);
                foreach (float s in s_Sides)
                {
                    Solid(s * 0.53f, 0.80f, 0f, 0.07f, 0.36f, 1.66f);
                    Solid(0f, 0.79f, s * 0.80f, 0.98f, 0.32f, 0.06f);
                    Solid(s * 0.68f, 0.46f, 0f, 0.10f, 0.92f, 0.92f);
                }
            }
            else
            {
                Solid(0f, 0.36f, 0.02f, 0.62f, 0.68f, 0.96f);
                Solid(0f, 0.225f, 0.70f, 0.10f, 0.45f, 0.42f);
            }

            gripR = Point("grip_r", transform, grip);
            gripL = Point("grip_l", transform, new Vector3(-grip.x, grip.y, grip.z));
            home.Remember(transform);
            Here();
            built = true;
        }

        // The wheelbarrow came in one piece: its wheel is cut free, so that it can roll.
        Transform Wheel()
        {
            var f = GetComponentInChildren<MeshFilter>();
            if (f == null) return null;
            Matrix4x4 to = transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            return ThingShapes.Split(f, "wheel", f.transform.InverseTransformPoint(transform.TransformPoint(new Vector3(0f, 0.225f, 0.7f))),
                v => { Vector3 p = to.MultiplyPoint3x4(v); return Mathf.Abs(p.x) < 0.05f && (p.y - 0.225f) * (p.y - 0.225f) + (p.z - 0.7f) * (p.z - 0.7f) < 0.0567f; });
        }

        // Reads the state back from how the model stands.
        void Here()
        {
            ground = transform.rotation;
            yaw = transform.eulerAngles.y;
            wheel = transform.TransformPoint(axle) - ground * Vector3.up * axle.y;
            speed = spin = 0f;
            up = default;
            settled = true;
        }

        public override void Interact(IPlayer player)
        {
            if (!built) return;
            Vector3 feet = Feet(wheel, yaw, out bool found);
            if (!found) feet.y = player.Position.y;
            place = feet;
            // The feet walk over the ground, not along with the shafts: tied to those, they would sink while the handles come up.
            TakeHold(player, PlayerPose.Push, transform.parent, feet, Quaternion.Euler(0f, yaw, 0f), gripR, gripL);
            speed = spin = 0f;
            settled = false;
            home.Moved();
            Sfx.Play("wood_creak", Focus, 0.6f, 0.85f, 20f);
            Frame(6.4f, 1.9f, 54f);
            Hint(cart ? "Off we go" : "Careful with the young plants", 2.5f);
        }

        Vector3 Feet(Vector3 at, float heading, out bool found)
        {
            Vector3 way = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            found = Stand(at + way * stand + Vector3.up * 0.1f, out Vector3 feet, transform, 0.8f, 0.9f);
            if (!found) return feet;
            // On a slope the handles lean downhill. Whoever holds them comes nearer or steps back, or the arms are too short.
            float rise = feet.y - at.y, lean = Mathf.Clamp(carriedAt * rise / Mathf.Sqrt(stand * stand + rise * rise), -0.35f, 0.35f);
            if (Mathf.Abs(lean) < 0.02f) return feet;
            bool there = Stand(at + way * (stand - Mathf.Sign(stand) * lean) + Vector3.up * 0.1f, out Vector3 better, transform, 0.8f, 0.9f);
            return there ? better : feet;
        }

        protected override void Ride(float dt)
        {
            if (WantsOff) { Down(); return; }
            if (!Settled) return;
            Vector3 wish = Rider.MoveInput;
            float push = Mathf.Clamp01(wish.magnitude), goal = 0f, turn = 0f;
            if (push > 0.1f)
            {
                float off = Mathf.DeltaAngle(yaw, Yaw(wish));
                Vector3 d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float hill = Mathf.Clamp(1f - (Island.Height(wheel.x + d.x, wheel.z + d.z) - Island.Height(wheel.x, wheel.z)) * 1.1f, 0.35f, 1.35f);
                if (Mathf.Abs(off) > 130f) { goal = -1.1f * push; turn = Mathf.Clamp(-Mathf.DeltaAngle(off, 180f), -25f, 25f); } // straight back
                else
                {
                    goal = push * (Rider.Hurries ? 3.7f : 2.6f) * hill * Mathf.Clamp01(Mathf.Cos(off * Mathf.Deg2Rad) + 0.1f);
                    turn = Mathf.Clamp(off * 2.6f, -72f, 72f);
                }
            }
            speed = Mathf.MoveTowards(speed, goal, dt * (Mathf.Abs(goal) > Mathf.Abs(speed) ? 3.2f : 5f));
            spin += (turn - spin) * (1f - Mathf.Exp(-dt * 7f));
            Step(dt);
            home.Moved();
            Vector3 feet = Feet(wheel, yaw, out bool found);
            if (!found) feet.y = Anchor.position.y;
            place = feet;
            Vector3 was = Anchor.position;
            feet.y = Mathf.Lerp(was.y, feet.y, 1f - Mathf.Exp(-dt * 16f));
            Anchor.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
        }

        // Go and turn if there is room, else only one of the two, else stop with a bump.
        void Step(float dt)
        {
            Vector3 d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, to = wheel + d * (speed * dt);
            float heading = yaw + spin * dt;
            if (Mathf.Abs(speed) < 0.001f && Mathf.Abs(spin) < 0.05f) return;
            bool stuck = !Free(wheel, yaw, false) && Sunk(to) <= Mathf.Max(0.3f, Sunk(wheel)); // whoever put it here, it must be able to get out, but never further into the water
            if (stuck || Free(to, heading, true)) { }
            else if (Free(to, yaw, false)) { heading = yaw; spin = 0f; }
            else if (Free(wheel, heading, false)) { to = wheel; Hit(d); }
            else { to = wheel; heading = yaw; spin = 0f; Hit(d); }
            float far = Vector3.Dot(to - wheel, d), around = Mathf.DeltaAngle(yaw, heading) * Mathf.Deg2Rad * half;
            wheel = new Vector3(to.x, wheel.y, to.z);
            yaw = heading;
            Roll(far, around, dt);
        }

        void Hit(Vector3 d)
        {
            if (Mathf.Abs(speed) > 0.9f && Time.time > quiet)
            {
                quiet = Time.time + 0.5f;
                Sfx.Play("foot_wood", wheel + Vector3.up * 0.4f, Mathf.Clamp01(Mathf.Abs(speed) * 0.25f), 0.65f, 26f);
                up.V -= 1.2f;
            }
            speed = 0f;
        }

        float Sunk(Vector3 at)
        {
            Stand(new Vector3(at.x, wheel.y + 0.1f, at.z), out Vector3 f, transform, 0.55f, 0.6f);
            return Still(f);
        }

        // The water is measured without its waves: a line that comes and goes would let the cart through in every trough.
        bool Free(Vector3 at, float heading, bool nudge)
        {
            if (!Stand(new Vector3(at.x, wheel.y + 0.1f, at.z), out Vector3 f, transform, 0.55f, 0.6f) || Still(f) > 0.3f) return false;
            Vector3 feet = Feet(new Vector3(at.x, f.y, at.z), heading, out bool found);
            if (!found || Still(feet) > 0.55f || !Fits(feet, transform)) return false;
            // The bed itself, a hand above the ground.
            Quaternion turn = Quaternion.LookRotation(cart ? feet - f : f - feet, Vector3.up);
            Vector3 c = load.center - axle, e = load.size * 0.5f;
            Vector3 middle = f + Vector3.up * radius + turn * new Vector3(c.x, c.y + 0.16f, c.z);
            int n = Physics.OverlapBoxNonAlloc(middle, new Vector3(e.x * 0.96f, Mathf.Max(0.12f, e.y - 0.2f), e.z * 0.97f), s_Touch, turn, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Transform self = Player.Exists ? Player.Current.Root : null;
            bool free = true;
            for (int i = 0; i < n; i++)
            {
                var other = s_Touch[i];
                if (Mine(other.transform, transform) || Mine(other.transform, self) || other is TerrainCollider) continue;
                var body = other.attachedRigidbody;
                if (body != null && !body.isKinematic)
                {
                    // Loose things get out of the way.
                    if (nudge && Mathf.Abs(speed) > 0.3f && Time.time > quiet) { quiet = Time.time + 0.25f; Knock(other, other.bounds.center, Quaternion.Euler(0f, heading, 0f) * Vector3.forward * (speed * 1.8f)); }
                    continue;
                }
                free = false;
            }
            return free;
        }

        void Roll(float far, float around, float dt)
        {
            turnL += (far + around) / radius * Mathf.Rad2Deg;
            turnR += (far - around) / radius * Mathf.Rad2Deg;
            if (turnL > 3600f || turnL < -3600f) turnL %= 360f;
            if (turnR > 3600f || turnR < -3600f) turnR %= 360f;
            wheelL.Turn(Quaternion.AngleAxis(turnL, Vector3.right));
            wheelR.Turn(Quaternion.AngleAxis(turnR, Vector3.right));
            float moved = Mathf.Abs(far) + Mathf.Abs(around) * 0.5f;
            squeak += moved;
            track += moved;
            if (squeak > 1.25f)
            {
                squeak = Random.Range(0f, 0.35f);
                Sfx.Play("wood_creak", wheel + Vector3.up * radius, 0.16f + Mathf.Abs(speed) * 0.05f, 1.45f * Vary(0.05f), 20f); // that wheel wants oil
            }
            if (track < 0.3f) return;
            track = 0f;
            Vector3 side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right * half;
            if (cart) { Fx.Trample(wheel - side, 0.16f, 1f, 0.5f); Fx.Trample(wheel + side, 0.16f, 1f, 0.5f); } else Fx.Trample(wheel, 0.14f, 1f, 0.5f);
            if (Mathf.Abs(speed) > 2f) Fx.Play(FxKind.Dust, wheel, Vector3.up, 0.25f);
        }

        void Down()
        {
            Vector3 feet = Anchor.position;
            // Out of the shafts, or one step back from the handles.
            Vector3 p = feet + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (cart ? 0.55f : -0.2f);
            if (!Stand(p + Vector3.up * 0.1f, out Vector3 to, transform, 0.7f, 0.9f) || Wet(to) || !Fits(to, transform)) to = feet;
            StepOff(to, yaw, cart ? 0.4f : 0.25f, 0f);
        }

        protected override void Left() { speed = spin = 0f; home.Moved(); }
        protected internal override void Dream() { if (built && settled && !Ridden && home.Due(transform.position)) { home.Return(transform); Here(); } }

        protected override void Live(float dt)
        {
            if (!built) return;
            if (settled) { if (home.Due(transform.position)) { home.Return(transform); Here(); } return; }
            bool held = Ridden && !SteppingOff;
            up.Step(dt, 120f, held ? 17f : 9f, held ? 120f : 0f);
            if (up.X < 0f)
            {
                if (up.V < -1.6f) { Sfx.Play("foot_wood", transform.TransformPoint(leg), 0.55f, 0.75f, 22f); Fx.Play(FxKind.Dust, transform.TransformPoint(leg), Vector3.up, 0.5f); }
                up.X = 0f;
                up.V *= -0.25f;
            }
            Pose(dt, held);
            if (!Ridden && up.X < 0.004f && Mathf.Abs(up.V) < 0.05f && Quaternion.Angle(ground, Level(false)) < 0.3f) settled = true;
        }

        // The line from the wheels to whatever carries the other end, and for a cart the line between the wheels.
        Quaternion Level(bool held)
        {
            Quaternion h = Quaternion.Euler(0f, yaw, 0f);
            float s = held ? stand : leg.z - axle.z;
            Vector3 d = h * Vector3.forward, side = h * Vector3.right;
            if (held) s = Mathf.Sign(stand) * Mathf.Max(0.3f, Flat(place - wheel).magnitude);
            float far = held ? place.y : Under(wheel + d * s), slope = (far - wheel.y) / s;
            float bank = cart ? Mathf.Atan2(Under(wheel + side * half) - Under(wheel - side * half), half * 2f) * Mathf.Rad2Deg : 0f;
            return Quaternion.LookRotation(d + Vector3.up * Mathf.Clamp(slope, -0.7f, 0.7f), Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Clamp(bank, -20f, 20f));
        }

        float Under(Vector3 p) => Stand(new Vector3(p.x, wheel.y + 0.1f, p.z), out Vector3 f, transform, 0.6f, 0.9f) ? f.y : wheel.y;

        void Pose(float dt, bool held)
        {
            float high = cart ? (Under(wheel + ground * Vector3.right * half) + Under(wheel - ground * Vector3.right * half)) * 0.5f : Under(wheel);
            wheel.y = Mathf.Lerp(wheel.y, high, 1f - Mathf.Exp(-dt * 20f));
            Quaternion goal = Level(held);
            float rough = Mathf.Clamp01(Mathf.Abs(speed) * 0.4f);
            if (rough > 0.05f) goal *= Quaternion.Euler((Mathf.PerlinNoise(turnL * 0.021f, 1f) - 0.5f) * 2.6f * rough, 0f, (Mathf.PerlinNoise(4f, turnL * 0.017f) - 0.5f) * 3f * rough);
            // Turning is exact, leaning is soft.
            ground = Quaternion.Slerp(Quaternion.Euler(0f, Mathf.DeltaAngle(ground.eulerAngles.y, yaw), 0f) * ground, goal, 1f - Mathf.Exp(-dt * 13f));
            Quaternion q = ground * Quaternion.Euler((cart ? -4f : 8.5f) * up.X, 0f, 0f);
            transform.SetPositionAndRotation(wheel + ground * Vector3.up * axle.y - q * Vector3.Scale(axle, transform.lossyScale), q);
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            if (!built) return;
            settled = false;
            up.V += Mathf.Clamp(velocity.magnitude * 0.25f, 0.4f, 2f);
            Sfx.Play("foot_wood", point, Mathf.Clamp01(velocity.magnitude * 0.08f), 0.7f, 24f);
        }

        protected override void Greet() { if (!Ridden && built) { settled = false; up.V += 0.5f; } }

        protected internal override void StartOver()
        {
            base.StartOver();
            if (!built) return;
            home.Return(transform);
            Here();
        }
    }
}
