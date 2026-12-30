using UnityEngine;

namespace Stillwind
{
    /// <summary>The brake of the windmill. Dry wood sticks, then gives: strain builds up under the hands until the next notch slips free
    /// with a creak, each one higher than the last. Let go early and it slides back a little, but no work is lost.</summary>
    public sealed class WindmillLever : Interactable
    {
        const float Sweep = 52f;
        static readonly float[] s_Stick = { 0.42f, 0.46f, 0.50f, 0.56f, 0.62f, 0.50f }; // seconds each notch resists

        Windmill mill;
        LandmarkPart lever;
        LandmarkStand stand;
        Vector3 top, feet;
        Quaternion facing = Quaternion.identity;
        LandmarkSpring pull; // 0 brake on .. 1 brake off
        IPlayer player;
        float side = 1f, sweep = Sweep, floor, strain, since, letGoAt;
        int notch;
        bool held, done;
        Grasp grasp;

        public override string Prompt => "Pull the lever";
        public override InteractMode Mode => InteractMode.Hold;
        public override float HoldSeconds => 3.1f;
        public override float Range => 2.4f;
        public override Vector3 Focus => lever.Point(top, Turned);
        public override bool Available => base.Available && lever != null && !held && !done && !mill.IsAwake;
        internal bool Held => held;

        /// <summary>Where the player stands to pull, and which way they face.</summary>
        internal Vector3 Stand => feet;
        internal Vector3 Facing => facing * Vector3.forward;

        Quaternion Turned => Quaternion.AngleAxis(side * sweep * pull.Value + (held && !done ? Mathf.Sin(Time.time * 47f) * strain * 0.55f : 0f), Vector3.right);

        internal void Bind(Windmill owner, LandmarkPart part)
        {
            mill = owner;
            lever = part;
            transform.position = lever.Pivot;
            // The pivot is at the foot, so the middle of the box is half way up the lever.
            top = lever.Exists && lever.Box.center.sqrMagnitude > 0.04f ? lever.Box.center * 1.86f : Vector3.up * 1.2f;
            top.x = 0f;
            // It is pulled toward someone standing in front, unless it already leans that way.
            float lean = Mathf.Atan2(top.z, top.y) * Mathf.Rad2Deg;
            side = lean > 14f ? -1f : 1f;
            sweep = Mathf.Clamp(62f - side * lean, 25f, Sweep);
            stand = new LandmarkStand(transform);
            floor = transform.position.y;
            Place();
        }

        /// <summary>Puts the lever where it belongs. With atOnce false it swings there.</summary>
        internal void Settle(bool released, bool atOnce = true)
        {
            if (held && atOnce) Free();
            done = released;
            notch = released ? s_Stick.Length : 0;
            strain = 0f;
            if (atOnce) pull.Set(released ? 1f : 0f);
            Place();
        }

        public override void Focused(bool on) { if (on && Available) pull.Speed += 0.35f; } // it gives a little: yes, this moves
        public override void Interact(IPlayer p) => Take(p);
        public override void Holding(IPlayer p, float progress) => Take(p);

        void Take(IPlayer p)
        {
            if (!Available || p == null) return;
            player = p;
            held = true;
            grasp = default;
            since = 0f;
            strain = 0f;
            floor = LandmarkMath.Floor(Focus + lever.Root.forward * (side * 0.5f));
            Place();
            stand.Take(p, PlayerPose.PullLever);
            Cam.Rig?.Frame(5.6f, 1.5f, 58f);
            Sfx.Play("rope_creak", Focus, 0.4f, 0.9f, 30f);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || lever == null) return;
            if (held) Work(dt);
            float n = s_Stick.Length;
            float goal = done ? 1f : held ? (notch + 0.24f * strain) / n : Mathf.Max(notch - 0.35f, 0f) / n;
            if (held) stand.Move(feet, facing, dt);
            bool still = !held && Mathf.Abs(pull.Value - goal) < 0.0005f && Mathf.Abs(pull.Speed) < 0.002f;
            if (still) return;
            pull.Step(goal, held || done ? 190f : 45f, held || done ? 17f : 6f, dt);
            Place();
        }

        void Work(float dt)
        {
            since += dt;
            if (done)
            {
                if (Time.time < letGoAt) return;
                Free();
                mill.WakeUp();
                return;
            }
            bool lost = since > 0.6f && player.State != MoveState.Attached;
            if (lost || !grasp.Holds(player, since, dt))
            {
                Free();
                if (notch > 0 || strain > 0.3f) Sfx.Play("lever_creak", Focus, 0.5f, 0.68f, 40f);
                return;
            }
            strain += dt / s_Stick[notch];
            if (strain < 1f) return;
            strain = 0f;
            notch++;
            float k = notch / (float)s_Stick.Length;
            Sfx.Play("lever_creak", Focus, 0.65f + 0.35f * k, 0.74f + 0.5f * k, 48f);
            Cam.Rig?.Shake(0.04f + 0.10f * k, 0.2f);
            Fx.Play(FxKind.Dust, lever.Pivot + Vector3.up * 0.1f, Vector3.up, 0.6f + 0.5f * k);
            mill.Tug(k);
            if (notch < s_Stick.Length) return;
            done = true;
            letGoAt = Time.time + 0.42f;
            Sfx.Play("wood_creak", Focus, 1f, 0.6f, 60f);
            Fx.Play(FxKind.Dust, Focus, Vector3.up, 1.2f);
            Hud.Screen?.ClearPrompt();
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

        void LateUpdate()
        {
            if (held && !done) Hud.Screen?.Prompt(grasp.Tapped ? "Press [Interact] to let go" : "Hold [Interact] and keep pulling", Focus, (notch + strain) / s_Stick.Length);
        }

        void Place()
        {
            var turn = Turned;
            lever.Turn(turn);
            var toMill = lever.Root.forward * -side;
            toMill = LandmarkMath.Flat(toMill).normalized;
            var up = lever.Root.rotation * (turn * top.normalized);
            var grip = lever.Point(top, turn);
            stand.HandR.SetPositionAndRotation(grip, Quaternion.LookRotation(toMill, up));
            stand.HandL.SetPositionAndRotation(lever.Point(top * 0.82f, turn), Quaternion.LookRotation(toMill, up));
            // The body leans back with the lever and steps along behind it.
            feet = grip - toMill * (0.42f + 0.10f * pull.Value);
            feet.y = floor;
            facing = Quaternion.LookRotation(toMill);
        }

        protected override void OnDisable()
        {
            if (held) Free();
            base.OnDisable();
        }
    }
}
