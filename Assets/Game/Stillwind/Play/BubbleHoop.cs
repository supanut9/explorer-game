using UnityEngine;

namespace Stillwind
{
    /// <summary>A hoop on a stick. Press for a handful of bubbles, hold for one big one, and mind the greed. Whoever runs, leaps or glides
    /// with it leaves a trail of them, and a thrown one draws a spiral. It finds its way back to its bowl by itself.</summary>
    [DefaultExecutionOrder(60)] // the hand has to be where it belongs
    public sealed class BubbleHoop : HandItem
    {
        const float Stick = 0.27f, Ring = 0.062f, Biggest = 0.46f;

        internal SoapBowl Home;
        Vector3 v, before, moved;
        float spin, away, trail, blowing, flying;
        int live = -1, burst;
        bool lying, breath, warned;

        public override string Prompt => "Take the bubble hoop";
        public override bool Available => base.Available && (Home == null || !Home.Leaning);
        protected internal override bool Roams => Home != null && Home.Leaning; // at home the bowl speaks for it
        public override string HeldPrompt => blowing > 0f ? "Hold [Interact] longer: bigger" : "Hold [Interact] to blow a big bubble";
        protected internal override bool Busy => flying > 0f || burst > 0 || blowing > 0f || Carried;
        Vector3 Middle => transform.TransformPoint(new Vector3(0f, Stick + Ring, 0f));

        internal static BubbleHoop Make(SoapBowl home)
        {
            var g = ThingShapes.Draw("bubble hoop", PlayMesh.Get("Bubble hoop", m =>
            {
                m.Paint = new Color(1f, 0.6f, 0.2f, 0f);
                m.Tube(0.0075f, 8, false, new Vector3(0f, -0.05f, 0f), new Vector3(0f, 0.1f, 0f), new Vector3(0f, Stick, 0f));
                m.NextPart();
                m.Tube(0.0062f, 7, true, PlayMesh.Ring(new Vector3(0f, Stick + Ring, 0f), Vector3.right * Ring, Vector3.up * Ring, 20));
                m.Tube(0.0088f, 8, true, PlayMesh.Ring(new Vector3(0f, Stick - 0.004f, 0f), Vector3.right * 0.004f, Vector3.forward * 0.004f, 6));
            }), null, null);
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("wood"), ThingShapes.Paint("cloth_coral") };
            r.enabled = true;
            var h = g.AddComponent<BubbleHoop>();
            h.Home = home;
            return h;
        }

        /// <summary>Back in the bowl, leaning on its rim.</summary>
        internal void Rest()
        {
            if (Home == null || Home.Top == null) return;
            transform.SetPositionAndRotation(Home.Top.TransformPoint(new Vector3(-0.09f, 0.10f, 0.02f)), Home.Top.rotation * Quaternion.Euler(8f, 35f, 38f));
            lying = false;
            flying = away = 0f;
        }

        protected override Vector3 Toss(Vector3 aim, float charge) => aim * Mathf.Lerp(5f, 11f, charge) + Vector3.up * 1.5f;

        protected override void Taken()
        {
            lying = false;
            flying = blowing = 0f;
            live = -1;
            before = Middle;
        }

        protected override void Dropped(Vector3 at)
        {
            LetGo();
            v = Vector3.zero;
            flying = 0.01f;
            transform.position = at;
        }

        protected override void Thrown(Vector3 from, Vector3 velocity)
        {
            LetGo();
            v = velocity;
            flying = 0.01f;
            spin = 0f;
        }

        protected override void OnDisable() { LetGo(); base.OnDisable(); }
        protected internal override void FellAsleep() { if (!Carried) Rest(); }

        protected override void Act(IPlayer player)
        {
            if (blowing > 0f) return;
            blowing = 0.001f;
            breath = true;
            warned = false;
            player.LookAt(Middle, 1.2f);
            Sfx.Play("jump_cloth", Middle, 0.22f, 1.5f * Vary(), 14f);
        }

        protected override void Tick(float dt)
        {
            var air = SoapBubbles.Here();
            if (Carried && Player.Exists)
            {
                away = 0f;
                if (blowing > 0f) Blow(Player.Current, air, dt); else Trail(Player.Current, air, dt);
            }
            else if (flying > 0f) Fly(air, dt);
            else if (lying && Home != null && Player.Exists)
            {
                away += dt;
                bool far = (Player.Current.Position - transform.position).sqrMagnitude > 196f;
                if (far && away > 3f || away > 40f) Rest();
            }
            if (burst > 0 && air != null && (trail -= dt) <= 0f)
            {
                burst--;
                trail = 0.06f;
                Vector3 way = Player.Exists ? Player.Current.Forward : transform.forward;
                air.Blow(Middle, way * Random.Range(1.2f, 2.4f) + Random.insideUnitSphere * 0.5f + moved * 0.8f, Random.Range(0.035f, 0.095f));
            }
        }

        // Upright in the hand, a little ahead, whatever the arm does.
        void LateUpdate()
        {
            if (!Carried || !Player.Exists) return;
            Vector3 f = Player.Current.Forward;
            float lift = Mathf.Clamp01(blowing * 5f);
            transform.rotation = Quaternion.LookRotation(f, Vector3.up) * Quaternion.Euler(Mathf.Lerp(24f, 8f, lift), 0f, Mathf.Lerp(-6f, -34f, lift));
            Vector3 now = Middle;
            float dt = Time.deltaTime;
            if (dt > 0f) moved = Vector3.Lerp(moved, Vector3.ClampMagnitude((now - before) / dt, 20f), 1f - Mathf.Exp(-dt * 12f));
            before = now;
        }

        void Blow(IPlayer player, SoapBubbles air, float dt)
        {
            blowing += dt;
            Cam.Rig?.Regard(Middle + player.Forward * 0.4f, 1.6f, 52f); // or the explorer stands before all the bubbles
            bool on = player.InteractHeld && player.State == MoveState.Ground && Game.Playing;
            if (air == null) { blowing = 0f; return; }
            if (breath && blowing < 0.24f)
            {
                if (on) return;
                breath = false;
                blowing = 0f;
                burst = 6;
                trail = 0f;
                return;
            }
            float t = blowing - 0.24f, r = 0.05f + 0.42f * (1f - Mathf.Exp(-t * 0.62f)), greed = Mathf.Clamp01((r - 0.34f) / (Biggest - 0.34f));
            Vector3 way = player.Forward, at = Middle + way * (r * 0.92f);
            if (breath) { breath = false; live = air.Blow(at, Vector3.zero, r, true); }
            if (!air.Keep(live, at, r, 0.02f + 0.13f * greed * (0.6f + 0.4f * Mathf.Sin(Time.time * 17f)))) { live = -1; blowing = 0f; return; }
            if (greed > 0.35f && !warned) { warned = true; Sfx.Play("rope_creak", at, 0.12f, 2.4f, 12f); }
            if (greed > 0.97f)
            {
                air.Pop(live);
                live = -1;
                blowing = 0f;
                Hud.Screen?.Hint("Too big!", 2f);
                return;
            }
            if (on) return;
            air.LetGo(live, way * 0.9f + Vector3.up * 0.35f + Flat(player.Velocity));
            live = -1;
            blowing = 0f;
            Sfx.Play("mushroom_boing", at, 0.14f, 1.9f - r * 1.6f, 18f);
            if (r > 0.38f) Hud.Screen?.Hint(PersonalBest.Beat("bubble", Mathf.RoundToInt(r * 200f)) ? $"{r * 200f:0} centimetres, your best yet" : $"{r * 200f:0} centimetres", 2.6f);
        }

        void LetGo()
        {
            if (live >= 0) SoapBubbles.Here()?.LetGo(live, Vector3.up * 0.3f);
            live = -1;
            blowing = 0f;
            burst = 0;
        }

        // Air through the ring makes bubbles, no matter who moves, the player or the wind.
        void Trail(IPlayer player, SoapBubbles air, float dt)
        {
            if (air == null || burst > 0) return;
            float speed = (moved - Wind.Direction * Wind.GustAt(Middle) * 1.5f).magnitude;
            if (speed < 2.7f || (trail -= dt * speed) > 0f) return;
            trail = Random.Range(0.8f, 1.7f);
            air.Blow(Middle, moved * 0.25f + Random.insideUnitSphere * 0.4f, Random.Range(0.03f, 0.10f));
            if (player.State == MoveState.Glide) trail *= 0.8f;
        }

        void Fly(SoapBubbles air, float dt)
        {
            flying += dt;
            v.y -= 9.81f * dt;
            v *= 1f - 0.25f * dt;
            Vector3 p = transform.position + v * dt;
            spin += dt * 760f * Mathf.Clamp01(v.magnitude * 0.12f);
            Vector3 flat = Flat(v);
            transform.rotation = Quaternion.LookRotation(flat.sqrMagnitude > 0.01f ? flat : Vector3.forward) * Quaternion.Euler(spin, 0f, 0f);
            if (air != null && v.sqrMagnitude > 9f && (trail -= dt) <= 0f)
            {
                trail = 0.055f;
                air.Blow(Middle, v * 0.12f + Random.insideUnitSphere * 0.3f, Random.Range(0.03f, 0.08f));
            }
            float floor = Island.Ready ? Island.Height(p.x, p.z) : 0f;
            bool wet = WaterSurface.TryGet(p, out float level, out _) && level > floor;
            if (Physics.Raycast(transform.position, v, out RaycastHit hit, v.magnitude * dt + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !Mine(hit.transform, Player.Exists ? Player.Current.Root : null))
            {
                if (hit.normal.y > 0.6f) { Lie(hit.point, hit.normal); return; }
                v = Vector3.Reflect(v, hit.normal) * 0.3f;
                p = transform.position;
                Sfx.Play("foot_wood", hit.point, 0.4f, 1.6f, 20f);
            }
            transform.position = p;
            if (p.y > (wet ? level : floor) + 0.02f && flying < 8f) return;
            if (!wet) { Lie(new Vector3(p.x, floor, p.z), Island.Ready ? Island.Normal(p.x, p.z) : Vector3.up); return; }
            Sfx.Play("splash_small", p, 0.35f, 1.4f, 24f);
            Fx.Play(FxKind.Splash, p, Vector3.up, 0.4f);
            Fx.Ripple(p, 0.5f, 0.8f);
            Rest(); // nobody has to swim for it
        }

        void Lie(Vector3 at, Vector3 n)
        {
            flying = away = 0f;
            lying = true;
            Vector3 way = Vector3.ProjectOnPlane(Flat(v).sqrMagnitude > 0.01f ? Flat(v) : transform.forward, n).normalized;
            transform.SetPositionAndRotation(at + n * 0.012f - way * 0.1f, Quaternion.LookRotation(n, way));
            Sfx.Play("foot_wood", at, 0.3f, 1.7f, 18f);
        }

        protected internal override void StartOver()
        {
            Empty();
            LetGo();
            Rest();
        }
    }
}
