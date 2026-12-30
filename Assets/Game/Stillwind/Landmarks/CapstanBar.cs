using UnityEngine;

namespace Stillwind
{
    /// <summary>The bars of the capstan. Take one, lean into it and walk it round. It has not moved for ages, so at first it only groans;
    /// then it comes loose notch by notch. A ratchet holds what has been won, so letting go costs nothing.</summary>
    public sealed class CapstanBar : Interactable
    {
        const float Whole = 900f, Notch = 30f, Behind = 0.46f;

        Sluice sluice;
        LandmarkPart wheel;
        LandmarkStand stand;
        LandmarkSpring sway;
        IPlayer player;
        float barAt = 45f, grip = 1.54f, high = 0.8f; // heading of a bar, where hands go, height over the pivot
        float worked, speed, strain, flex, floor, since, idle, letGoAt;
        int bar, way, notch;
        bool held, done, pressed;

        public override string Prompt => worked > 0f ? "Push the big wheel again" : "Push the big wheel";
        public override float Range => 2.1f;
        public override bool Available => base.Available && sluice != null && !held && !done && !sluice.IsAwake;
        /// <summary>0 shut .. 1 the gate is open.</summary>
        public float Progress01 => Mathf.Clamp01(worked / Whole);
        internal bool Held => held;

        public override Vector3 Focus
        {
            get
            {
                if (held || !Player.Exists) return Grip(bar);
                float at = LandmarkMath.Yaw(Player.Current.Position - wheel.Pivot);
                int best = 0;
                for (int k = 1; k < 4; k++) if (Mathf.Abs(Mathf.DeltaAngle(at, Heading(k))) < Mathf.Abs(Mathf.DeltaAngle(at, Heading(best)))) best = k;
                return Grip(best);
            }
        }

        float Turned => way * worked + flex + sway.Value;
        float Heading(int k) => LandmarkMath.Yaw(wheel.Root.forward) + barAt + 90f * k + Turned;
        Vector3 Grip(int k) => wheel.Pivot + Vector3.up * high + LandmarkMath.FromYaw(Heading(k)) * grip;

        internal void Bind(Sluice owner, LandmarkPart part)
        {
            sluice = owner;
            wheel = part;
            transform.position = wheel.Pivot + Vector3.up * 0.8f;
            stand = new LandmarkStand(transform);
            Study();
        }

        // Finds the bars in the model: whatever reaches furthest from the middle.
        void Study()
        {
            if (!wheel.Exists) return;
            var back = Quaternion.Inverse(wheel.Root.rotation);
            float far = 0f;
            Vector3 tip = Vector3.zero;
            foreach (var f in wheel.Self.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
                foreach (var v in f.sharedMesh.vertices)
                {
                    var p = back * (f.transform.TransformPoint(v) - wheel.Pivot);
                    float r = p.x * p.x + p.z * p.z;
                    if (r <= far) continue;
                    far = r;
                    tip = p;
                }
            }
            far = Mathf.Sqrt(far);
            if (far < 1f) return;
            barAt = Mathf.Round(LandmarkMath.Yaw(tip) / 5f) * 5f; // the outermost point sits a little beside the middle of the bar
            grip = far - 0.36f;
            high = Mathf.Clamp(tip.y, 0.5f, 1.3f);
        }

        internal void Settle(bool open)
        {
            if (held) Free();
            done = open;
            worked = open ? Whole : 0f;
            notch = open ? Mathf.RoundToInt(Whole / Notch) : 0;
            way = open ? 1 : 0;
            speed = strain = flex = 0f;
            sway.Set(0f);
            wheel.Turn(Quaternion.AngleAxis(Turned, Vector3.up));
        }

        /// <summary>The water leans on the gate, and the drum feels it.</summary>
        internal void Nudge() { if (!held) sway.Speed -= 9f; }

        public override void Interact(IPlayer p)
        {
            if (!Available || p == null) return;
            // Whichever side of a bar is nearest decides the way round; after that the rope is wound one way.
            float at = LandmarkMath.Yaw(p.Position - wheel.Pivot), gap = Mathf.Atan2(Behind, grip) * Mathf.Rad2Deg, best = 1000f;
            int side = way;
            for (int d = -1; d <= 1; d += 2)
            {
                if (way != 0 && worked > 0f && d != way) continue;
                for (int k = 0; k < 4; k++)
                {
                    float off = Mathf.Abs(Mathf.DeltaAngle(at, Heading(k) - d * gap));
                    if (off >= best) continue;
                    best = off;
                    bar = k;
                    side = d;
                }
            }
            way = side;
            player = p;
            held = pressed = true;
            since = idle = strain = 0f;
            floor = LandmarkMath.Floor(p.Position);
            Hands();
            stand.Take(p, PlayerPose.Push);
            Cam.Rig?.Frame(6.2f, 2.1f, 58f);
            Sfx.Play("wood_creak", Focus, 0.5f, 0.85f, 35f);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || wheel == null) return;
            bool swings = Mathf.Abs(sway.Value) > 0.003f || Mathf.Abs(sway.Speed) > 0.02f;
            bool moving = held || swings || Mathf.Abs(flex) > 0.002f || speed > 0.01f;
            if (!moving) return;
            if (swings) sway.Step(0f, 60f, 6f, dt); else sway.Set(0f);
            if (held) Work(dt);
            else Rest(dt);
            wheel.Turn(Quaternion.AngleAxis(Turned, Vector3.up));
            if (held) { Hands(); Stand(dt); }
        }

        // Let go: the drum rolls on a little, never past the next notch, and the ratchet holds it there.
        void Rest(float dt)
        {
            flex = LandmarkMath.Damp(flex, 0f, 7f, dt);
            speed = LandmarkMath.Damp(speed, 0f, 9f, dt);
            float to = Mathf.Min(worked + speed * dt, Mathf.Min((notch + 1) * Notch - 0.5f, Whole));
            if (to <= worked || speed < 0.5f) speed = 0f;
            else worked = to;
        }

        void Work(float dt)
        {
            since += dt;
            if (done)
            {
                speed = LandmarkMath.Damp(speed, 0f, 9f, dt);
                flex = LandmarkMath.Damp(flex, 0f, 5f, dt);
                if (Time.time < letGoAt) return;
                Free();
                sluice.WakeUp();
                return;
            }
            bool lost = since > 0.7f && player.State != MoveState.Attached, press = player.InteractHeld || player.JumpPressed, off = press && !pressed && since > 0.3f;
            pressed = press;
            if (lost || off) { Free(); return; }

            // Any push of the stick walks on: nobody should have to steer in circles. Only a clear pull backwards rests.
            Vector2 raw = player.RawInput;
            Vector3 move = player.MoveInput, ahead = Ahead;
            float push = Mathf.Clamp01(Mathf.Max(raw.magnitude, move.magnitude));
            if (push < 0.15f || raw.y < -0.35f && Vector3.Dot(move, ahead) < 0.2f) push = 0f;
            idle = push > 0f ? 0f : idle + dt;

            float loose = LandmarkMath.Span(worked, 0f, Whole * 0.6f), goal = 0f;
            if (push > 0f && speed < 4f && strain < 1f)
            {
                // Stuck. The bar bends, the wood trembles, and then it gives.
                float need = worked <= 0f ? 0.95f : 0.28f;
                if (strain <= 0f) Sfx.Play("rope_creak", Focus, 0.6f, 0.85f + 0.3f * loose, 40f);
                strain += dt / need;
                flex = way * (1.5f * LandmarkMath.EaseOut(strain) + 0.18f * Mathf.Sin(Time.time * 52f) * strain);
                if (strain >= 1f) { speed = worked <= 0f ? 46f : 30f; if (worked <= 0f) Give(); }
            }
            else if (push > 0f) goal = push * Mathf.Lerp(62f, 104f, loose);
            else strain = Mathf.Max(0f, strain - dt * 3f);

            speed = LandmarkMath.Damp(speed, goal, goal > speed ? 2.4f : 6f, dt);
            if (strain >= 1f || push <= 0f) flex = LandmarkMath.Damp(flex, 0f, 8f, dt);
            if (speed < 1f && push <= 0f) speed = 0f;
            worked = Mathf.Min(worked + speed * dt, Whole);
            int now = Mathf.FloorToInt(worked / Notch + 0.001f);
            if (now > notch) Click(now);
        }

        void Give()
        {
            Cam.Rig?.Shake(0.12f, 0.25f);
            Fx.Play(FxKind.Dust, wheel.Pivot + Vector3.up * 0.2f, Vector3.up, 1.3f);
            Sfx.Play("wood_creak", wheel.Pivot, 0.9f, 0.7f, 45f);
        }

        void Click(int now)
        {
            notch = now;
            float k = worked / Whole;
            speed *= 0.84f; // felt in the hands
            Sfx.Play("capstan_creak", wheel.Pivot + Vector3.up * 0.8f, 0.5f + 0.25f * k, 0.86f + 0.3f * k, 42f);
            Cam.Rig?.Shake(0.02f + 0.03f * k, 0.12f);
            sluice.Raise(k, now);
            if (worked < Whole) return;
            done = true;
            letGoAt = Time.time + 0.5f;
            Cam.Rig?.Shake(0.16f, 0.35f);
            Hud.Screen?.ClearPrompt();
        }

        Vector3 Ahead => Vector3.Cross(Vector3.up, LandmarkMath.FromYaw(Heading(bar))) * way;

        void Hands()
        {
            Vector3 to = LandmarkMath.FromYaw(Heading(bar)), at = Grip(bar), ahead = Ahead;
            var facing = Quaternion.LookRotation(ahead);
            stand.HandR.SetPositionAndRotation(at - to * (0.18f * way), facing);
            stand.HandL.SetPositionAndRotation(at + to * (0.18f * way), facing);
        }

        void Stand(float dt)
        {
            var feet = Grip(bar) - Ahead * (Behind - 0.10f * Mathf.Clamp01(strain) * (speed < 4f ? 1f : 0f)); // leaning in while it is stuck
            feet.y = stand.Anchor.position.y;
            floor = LandmarkMath.Damp(floor, LandmarkMath.Floor(feet), 14f, dt);
            feet.y = floor;
            stand.Move(feet, Quaternion.LookRotation(Ahead), dt);
        }

        void LateUpdate()
        {
            if (!held || done) return;
            Hud.Screen?.Prompt(worked <= 0f || idle > 1.2f ? "[Move] walk to push the wheel" : "[Move] keep walking", Focus, Progress01);
        }

        void Free()
        {
            held = false;
            strain = 0f;
            Hud.Screen?.ClearPrompt();
            Cam.Rig?.Relax();
            if (player != null && player.State == MoveState.Attached) player.Detach();
            player = null;
        }

        protected override void OnDisable()
        {
            if (held) Free();
            base.OnDisable();
        }
    }
}
