using UnityEngine;

namespace Stillwind
{
    /// <summary>The log that rings the great bell. Take the rope and hold to haul it back, heave by heave, then let go: it swings, meets
    /// the bronze and bounces. Log and bell are two real pendulums, so a small pull gives a small note.</summary>
    public sealed class BellStriker : Interactable
    {
        const float Back = 27f, LogPull = 6.2f, BellPull = 4.4f, Boss = 1.4f; // degrees; pendulum strengths; where it hits, below the bell's pivot

        SummitBell shrine;
        LandmarkPart log, bell;
        LandmarkStand stand;
        IPlayer player;
        Vector3 toBell = Vector3.back, axis = Vector3.right, grip = new Vector3(0f, -1.9f, 1.04f);
        float meets = 11.5f, lever = 0.92f, full = 60f;
        float angle, speed, tilt, tiltSpeed, drag = 0.12f; // degrees: the log is negative when pulled back, the bell positive when knocked away
        float pull, floor, since, calm, comes = 0.4f; // comes: seconds until the hands are on the rope
        int heave;
        bool held;
        Grasp grasp;

        public override string Prompt => shrine != null && shrine.IsAwake ? "Ring the bell" : "Pull the log back";
        public override InteractMode Mode => InteractMode.Hold;
        public override float HoldSeconds => 6f;
        public override float Range => 2.8f;
        /// <summary>From anywhere behind or beside the log, but not from the bell's side: the way to the rope would lead through the log.</summary>
        public override bool From(Vector3 feet) => log == null || !log.Exists || Vector3.Dot(LandmarkMath.Flat(feet - log.Pivot), Ahead) < 0.35f;
        public override Vector3 Focus => log != null ? log.Point(grip, Turned) : transform.position;
        public override bool Available => base.Available && shrine != null && !held && Time.time > calm;
        /// <summary>0 hangs straight .. 1 all the way back. Let go above 0.6 for the full note.</summary>
        public float Pull => pull;
        internal bool Held => held;
        internal float Moving => Mathf.Abs(speed) + Mathf.Abs(tiltSpeed) + Mathf.Abs(angle) + Mathf.Abs(tilt);

        Quaternion Turned => Quaternion.AngleAxis(angle, axis);
        Vector3 Ahead => LandmarkMath.Flat(log.Root.rotation * toBell).normalized;

        internal void Bind(SummitBell owner, LandmarkPart striker, LandmarkPart hanging)
        {
            shrine = owner;
            log = striker;
            bell = hanging;
            stand = new LandmarkStand(transform);
            if (log.Exists && bell.Exists)
            {
                var way = LandmarkMath.Flat(Quaternion.Inverse(log.Root.rotation) * (bell.Pivot - log.Pivot));
                float apart = way.magnitude;
                if (apart > 0.3f) toBell = way / apart;
                float drop = log.Pivot.y - (bell.Pivot.y - Boss);
                // Where the tip of the log touches the bronze.
                if (log.Furthest(toBell, -10f, 10f, out var tip) && bell.Furthest(-toBell, -Boss - 0.17f, -Boss + 0.17f, out var boss))
                {
                    float reach = Vector3.Dot(tip, toBell), gap = apart - Vector3.Dot(boss, -toBell), low = Mathf.Max(-tip.y, 0.5f);
                    meets = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(gap / Mathf.Sqrt(reach * reach + low * low), -1f, 1f)) * Mathf.Rad2Deg - Mathf.Atan2(reach, low) * Mathf.Rad2Deg, 2f, 25f);
                }
                lever = Boss / Mathf.Max(drop, 0.5f);
                grip = -toBell * (Rear() - 0.16f) + Vector3.up * (log.Box.min.y + 0.42f); // the pull rope, above its tassel
            }
            axis = Vector3.Cross(Vector3.down, toBell);
            full = Mathf.Sqrt(LogPull * Mathf.Max(Back * Back - meets * meets, 100f));
            Place();
        }

        // How far the log sticks out behind its pivot.
        float Rear()
        {
            var b = log.Box;
            return Mathf.Max(Vector3.Dot(b.center, -toBell) + Mathf.Abs(toBell.x) * b.extents.x + Mathf.Abs(toBell.z) * b.extents.z, 0.5f);
        }

        internal void Settle()
        {
            if (held) Free();
            angle = speed = tilt = tiltSpeed = pull = 0f;
            Place();
        }

        public override void Interact(IPlayer p) => Take(p);
        public override void Holding(IPlayer p, float progress) => Take(p);
        public override void Focused(bool on) { if (on && Available && Mathf.Abs(angle) < 1f) speed -= 5f; }

        void Take(IPlayer p)
        {
            if (!Available || p == null) return;
            player = p;
            held = true;
            grasp = default;
            since = 0f;
            pull = Mathf.Clamp01(-angle / Back); // a swinging log can be caught
            speed = 0f;
            heave = 0;
            floor = LandmarkMath.Floor(p.Position);
            Hands();
            comes = Mathf.Clamp(LandmarkMath.FlatDistance(p.Position, Focus - Ahead * 0.44f) / 3.6f, 0.4f, 0.75f);
            stand.Take(p, PlayerPose.PullLever, true, comes);
            Cam.Rig?.Frame(5.4f, 1.6f, 60f);
        }

        void Haul(float dt)
        {
            since += dt;
            bool lost = since > 0.7f && player.State != MoveState.Attached;
            if (lost || !grasp.Holds(player, since, dt)) { Loose(); return; }
            if (since < comes - 0.1f) return; // take hold first
            const float beat = 0.86f;
            float work = since - comes + 0.1f, k = work / beat;
            int now = Mathf.FloorToInt(k);
            if (now >= heave && pull < 0.99f)
            {
                heave = now + 1;
                Sfx.Play("rope_creak", Focus, 0.45f + 0.35f * pull, 0.80f + 0.45f * pull, 40f);
                if (now > 0) Sfx.Play("wood_creak", log.Pivot, 0.25f + 0.3f * pull, 0.8f + 0.2f * pull, 40f);
                Cam.Rig?.Shake(0.02f + 0.04f * pull, 0.2f);
            }
            // It comes in heaves and gets heavier the further it goes.
            float swing = Mathf.Sin((k - now) * Mathf.PI);
            pull = Mathf.Min(1f, pull + (0.66f - 0.40f * pull) * 1.55f * swing * swing * dt + (pull > 0.97f ? dt : 0f));
            float strain = pull * pull, goal = -Back * pull + strain * (0.25f * Mathf.Sin(Time.time * 47f) + 0.5f * LandmarkMath.Wander(Time.time * 2.4f, 4f));
            angle = LandmarkMath.Damp(angle, goal, 11f, dt);
            speed = 0f;
        }

        // Off it goes.
        void Loose()
        {
            held = false;
            drag = 0.12f;
            calm = Time.time + 1.1f;
            if (pull > 0.15f) { Sfx.Play("sail_whoosh", log.Pivot + Vector3.down, 0.25f + 0.4f * pull, 1.35f, 35f); Sfx.Play("rope_creak", log.Pivot, 0.4f, 1.3f, 30f); }
            Free();
            pull = 0f;
        }

        /// <summary>Moves log and bell. The shrine calls this every frame while anybody can see it.</summary>
        internal void Swing(float dt)
        {
            if (held) Haul(dt);
            float breeze = Wind.GustAt(bell.Pivot) * LandmarkMath.Wander(Time.time * 0.45f, 8f);
            const int steps = 3;
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                if (!held)
                {
                    speed += (-LogPull * angle - drag * speed + 3.5f * breeze) * h;
                    angle += speed * h;
                }
                tiltSpeed += (-BellPull * tilt - 0.24f * tiltSpeed + 2.2f * breeze) * h;
                tilt += tiltSpeed * h;
                float touch = meets + tilt * lever;
                if (angle <= touch) continue;
                angle = touch;
                float hit = speed - tiltSpeed * lever;
                if (hit <= 0f) continue;
                speed -= hit * 1.28f; // the bell weighs far more, so the log bounces
                tiltSpeed += hit * 0.31f;
                drag = 1.35f;
                if (hit > 9f) shrine.Struck(Mathf.Clamp01(hit / full));
            }
            Place();
            if (!held) return;
            Hands();
            var feet = Focus - Ahead * (0.44f + 0.14f * pull);
            feet.y = stand.Anchor.position.y;
            floor = LandmarkMath.Damp(floor, LandmarkMath.Floor(feet), 9f, dt); // the steps of the platform
            feet.y = floor;
            stand.Move(feet, Quaternion.LookRotation(Ahead), dt);
        }

        /// <summary>Knocks the bell without the log, for when something else wakes it.</summary>
        internal void Knock(float strength) => tiltSpeed += 18f * strength;

        void Place()
        {
            log.Turn(Turned);
            bell.Turn(Quaternion.AngleAxis(tilt, axis));
            transform.position = Focus;
        }

        void Hands()
        {
            var up = log.Root.rotation * (Turned * Vector3.up);
            var facing = Quaternion.LookRotation(Ahead, up);
            Vector3 at = Focus;
            stand.HandR.SetPositionAndRotation(at + up * 0.11f, facing);
            stand.HandL.SetPositionAndRotation(at - up * 0.09f, facing);
        }

        void LateUpdate()
        {
            if (!held || since <= 0.3f) return;
            Hud.Screen?.Prompt(grasp.Tapped ? pull > 0.97f ? "Press [Interact] now!" : "Press [Interact] to let go"
                : pull > 0.97f ? "Let go of [Interact] now!" : pull > 0.75f ? "Pull more, or let go of [Interact]" : "Hold [Interact] and keep pulling", Focus, pull);
        }

        void Free()
        {
            held = false;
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
