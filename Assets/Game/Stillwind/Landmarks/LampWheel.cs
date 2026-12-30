using UnityEngine;

namespace Stillwind
{
    /// <summary>The brass hand wheel on the gallery of the lighthouse. Hold to turn it, hand over hand: it squeals, the lamp spits and dies,
    /// spits again, and at last it catches.</summary>
    public sealed class LampWheel : Interactable
    {
        const float Whole = 540f, Notch = 45f, Reach = 100f, Holds = 0.72f, Cycle = Reach / Holds;

        Lighthouse house;
        LandmarkPart wheel;
        LandmarkStand stand;
        IPlayer player;
        float rim = 0.42f, turned, slip, speed, floor, since, strain;
        int notch;
        bool held, done;
        Grasp grasp;

        public override string Prompt => turned > 1f ? "Turn it further" : "Turn the lamp wheel";
        public override InteractMode Mode => InteractMode.Hold;
        public override float HoldSeconds => 5f;
        public override float Range => 2.2f;
        public override Vector3 Focus => wheel != null ? wheel.Pivot : transform.position;
        public override bool Available => base.Available && house != null && !held && !done && !house.IsAwake;
        internal bool Held => held;

        Vector3 Front => LandmarkMath.Flat(wheel.Root.forward).normalized;

        internal void Bind(Lighthouse owner, LandmarkPart part)
        {
            house = owner;
            wheel = part;
            if (wheel.Exists) { transform.position = wheel.Pivot; rim = Mathf.Clamp(wheel.Box.extents.x * 0.68f, 0.2f, 0.9f); }
            else transform.position = wheel.Root.position + wheel.Root.up * 21f + wheel.Root.forward * 2.4f;
            stand = new LandmarkStand(transform);
        }

        internal void Settle(bool lit)
        {
            if (held) Free();
            done = lit;
            turned = lit ? Mathf.Max(turned, Whole) : 0f; // lit by hand it has run on a little, and stays there
            notch = lit ? Mathf.RoundToInt(Whole / Notch) : 0;
            speed = strain = slip = 0f;
            Pose();
        }

        public override void Interact(IPlayer p) => Take(p);
        public override void Holding(IPlayer p, float progress) => Take(p);

        void Take(IPlayer p)
        {
            if (!Available || p == null) return;
            player = p;
            held = true;
            grasp = default;
            since = strain = 0f;
            floor = LandmarkMath.Floor(new Vector3(Focus.x, p.Position.y, Focus.z) + Front * 0.6f);
            Hands();
            stand.Take(p, PlayerPose.Stand);
            Cam.Rig?.Frame(4.6f, 1.5f, 60f);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || wheel == null) return;
            if (held) Work(dt);
            else if (slip > 0.01f) { float back = slip * (1f - Mathf.Exp(-5f * dt)); slip -= back; turned = Mathf.Max(0f, turned - back); Pose(); }
            if (!held) return;
            Pose();
            Hands();
            var feet = Focus + Front * 0.46f;
            feet.y = floor;
            stand.Move(feet, Quaternion.LookRotation(-Front), dt);
        }

        void Work(float dt)
        {
            since += dt;
            if (done)
            {
                speed = LandmarkMath.Damp(speed, 0f, 6f, dt);
                turned += speed * dt;
                if (speed > 6f) return;
                Free();
                house.WakeUp();
                return;
            }
            bool lost = since > 0.7f && player.State != MoveState.Attached;
            if (lost || !grasp.Holds(player, since, dt))
            {
                slip = turned > 12f ? 14f : 0f; // it runs back a little
                notch = Mathf.Min(notch, Mathf.FloorToInt(Mathf.Max(0f, turned - slip) / Notch));
                Free();
                return;
            }
            if (since < 0.35f) return; // the hands arrive first
            float k = turned / Whole;
            if (strain < 1f)
            {
                if (strain <= 0f) Sfx.Play("lever_creak", Focus, 0.4f, 1.15f, 30f);
                strain += dt / (turned < 1f ? 0.6f : 0.2f);
                return;
            }
            speed = LandmarkMath.Damp(speed, Mathf.Lerp(105f, 165f, k), 3f, dt);
            turned += speed * dt;
            int now = Mathf.FloorToInt(turned / Notch);
            if (now <= notch) return;
            notch = now;
            speed *= 0.72f; // a sticky spot at every notch
            Sfx.Play("lever_creak", Focus, 0.3f + 0.15f * k, 1.25f + 0.4f * k, 32f);
            if (now == 4 || now == 7 || now == 10) house.Sputter(0.35f + 0.5f * k);
            if (turned < Whole) return;
            done = true;
            Hud.Screen?.ClearPrompt();
        }

        void Pose()
        {
            float tremble = held && strain < 1f ? Mathf.Sin(Time.time * 55f) * 0.5f * strain : 0f;
            wheel.Turn(Quaternion.AngleAxis(turned + tremble, Vector3.forward)); // clockwise for whoever stands in front of it
        }

        // Each hand rides down with the rim, lets go, and reaches back for the next hold. They take turns, so one always holds.
        void Hands()
        {
            float u = turned / Cycle;
            Place(stand.HandR, 50f, u); // the top of the rim is higher than a hand reaches
            Place(stand.HandL, 230f, u + 0.5f);
        }

        void Place(Transform hand, float from, float u)
        {
            u -= Mathf.Floor(u);
            float at = u < Holds ? from + Reach * u / Holds : from + Reach * (1f - LandmarkMath.Smooth((u - Holds) / (1f - Holds)));
            float off = u < Holds ? 0f : Mathf.Sin((u - Holds) / (1f - Holds) * Mathf.PI) * 0.11f;
            Vector3 front = Front, right = Vector3.Cross(Vector3.up, -front);
            float a = at * Mathf.Deg2Rad;
            var way = right * Mathf.Sin(a) + Vector3.up * Mathf.Cos(a);
            hand.SetPositionAndRotation(Focus + way * rim + front * (0.03f + off), Quaternion.LookRotation(-front, way));
        }

        void LateUpdate()
        {
            if (held && !done) Hud.Screen?.Prompt(grasp.Tapped ? "Press [Interact] to let go" : "Hold [Interact] and keep turning", Focus, turned / Whole);
        }

        void Free()
        {
            held = false;
            speed = 0f;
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
