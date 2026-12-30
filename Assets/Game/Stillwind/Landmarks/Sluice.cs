using UnityEngine;

namespace Stillwind
{
    /// <summary>The gate that keeps the lake from the river. Every notch of the capstan lifts it a hand's breadth and more water squeezes
    /// through underneath; when it stands open the river runs again, down the falls and past the mill to the sea.
    /// Goes on the sluice model (child: gate). It finds the capstan (child: wheel) by itself.</summary>
    public sealed class Sluice : LandmarkSite
    {
        [Tooltip("The dam with the child 'gate'. Empty: this object.")] public Transform dam;
        [Tooltip("The capstan with the child 'wheel'. Empty: looked up by name.")] public Transform capstan;

        const float Lift = 3f, FillAt = 1.2f, FillSeconds = 9f, Pinion = 0.145f;

        LandmarkPart gate, shaft;
        CapstanBar bar;
        LandmarkRiver river;
        LandmarkSpring rise;
        LandmarkMotes spray, mist;
        Transform rushAt;
        ISoundLoop rush;
        Vector3 down, sill;
        float goal, opening, shut, lake, burstAt, dripAt;
        WaterWheel mill;
        float swell = -1f, swellAt, swellFx, millAt; // metres from the dam, below 0 while there is none
        bool milled;

        public override Landmark Id => Landmark.Sluice;
        protected override string Page => "sluice";
        protected override float StirRange => 60f;
        protected override bool AtWork => bar.Held;
        /// <summary>The bars of the capstan, for the test bot.</summary>
        public CapstanBar Bar => bar;

        protected override void Build()
        {
            if (dam == null) dam = transform;
            river = LandmarkRiver.Find();
            gate = new LandmarkPart(dam, "gate", this).Moves();
            if (Bank.Child(dam, "shaft") != null) shaft = new LandmarkPart(dam, "shaft", this).Moves(false);

            down = dam.forward;
            if (river != null && Vector3.Dot(river.Along(1f), down) < 0f) down = -down;
            opening = Mathf.Clamp(gate.Box.size.x, 1.5f, 8f);
            shut = gate.Pivot.y + gate.Box.min.y; // lowest edge of the closed gate
            sill = gate.Pivot + down * (gate.Box.extents.z + 0.06f);
            sill.y = shut;
            if (Island.Ready) sill.y = Mathf.Max(shut, Island.Height(sill + down * 0.8f) - 0.03f); // sand has drifted against it
            lake = Island.Ready ? Island.Data.lakeLevel : sill.y + 1.8f;

            spray = new LandmarkMotes("Spray", transform, sill + down * 0.2f + Vector3.up * 0.1f, 130, MoteShape.Drop, new Vector3(opening * 0.46f, 0.1f, 0.15f))
                .Paint(new Color(0.86f, 0.96f, 1f, 0.85f), new Color(0.66f, 0.86f, 0.92f, 0.7f)).Live(0.8f, 0.03f, 0.085f, 0.8f, 2.4f, 80f)
                .Move(new Vector3(0f, 2.0f, 3.4f), 1.5f, -9.5f, 0.4f);
            mist = new LandmarkMotes("Mist", transform, sill + down * 2.2f + Vector3.up * 0.4f, 26, MoteShape.Puff, new Vector3(opening * 0.5f, 0.2f, 1.2f))
                .Paint(new Color(0.92f, 0.98f, 1f, 0.17f), new Color(0.82f, 0.93f, 0.97f, 0.12f)).Live(2.2f, 0.7f, 1.5f, 2.1f, 1f, 90f)
                .Move(new Vector3(0f, 0.5f, 1.4f), 0.4f, 0f, 0.5f, 0.6f);
            spray.Transform.rotation = mist.Transform.rotation = Quaternion.LookRotation(down);

            rushAt = new GameObject("First water").transform;
            rushAt.SetParent(transform, false);
            rushAt.position = sill;

            FindCapstan();
            var go = new GameObject("Bars");
            go.transform.SetParent(capstan, false);
            bar = go.AddComponent<CapstanBar>();
            bar.Bind(this, new LandmarkPart(capstan, "wheel", this).Moves());
        }

        void FindCapstan()
        {
            if (capstan != null) return;
            foreach (var n in new[] { "Capstan", "capstan" })
            {
                var g = GameObject.Find(n);
                if (g != null && Bank.Child(g.transform, "wheel") != null) { capstan = g.transform; return; }
            }
            // Nobody placed one: put it on the drier bank.
            var side = Vector3.Cross(Vector3.up, down);
            var at = dam.position + side * 9f - down * 5f;
            if (Island.Ready && !Island.Walkable(at.x, at.z)) at = dam.position - side * 9f - down * 5f;
            if (Island.Ready) at = Island.Ground(at);
            var made = Bank.Spawn("capstan", at, Quaternion.identity, transform);
            capstan = made != null ? made.transform : transform;
        }

        // Runs after every Awake, so a mill that already has its wheel keeps it.
        void OnMill()
        {
            if (mill != null) return;
            mill = FindAnyObjectByType<WaterWheel>();
            if (mill != null) return;
            var millHouse = GameObject.Find("Mill");
            if (millHouse != null && Bank.Child(millHouse.transform, "wheel") != null) mill = millHouse.AddComponent<WaterWheel>();
        }

        protected override void Settle(bool awake)
        {
            OnMill();
            Island.RiverFill = awake ? 1f : 0f;
            goal = awake ? Lift : 0f;
            rise.Set(goal);
            bar.Settle(awake);
            swell = -1f;
            swellAt = Time.time + 12f;
            Silence();
            Show();
            Pour(0f);
        }

        protected override void OnWake()
        {
            bar.Settle(true);
            burstAt = 0f;
            Sfx.Play("gate_rise", gate.Pivot + Vector3.up * 2f, 1f, 0.92f, 90f);
            Player.Current?.LookAt(sill, 4f);
        }

        /// <summary>A notch of the capstan has caught: the rope jerks, the wood groans, water spits. How high the gate stands it asks the
        /// capstan itself. k: 0 shut .. 1 open.</summary>
        internal void Raise(float k, int notch)
        {
            rise.Speed += 0.25f;
            var at = gate.Pivot + Vector3.up * 2f;
            if (notch % 5 == 1) Sfx.Play("gate_rise", at, 0.45f + 0.35f * k, 0.86f + 0.16f * k, 70f);
            Fx.Play(FxKind.Dust, at + Vector3.up * 1.5f, Vector3.down, 0.9f);
            Fx.Play(FxKind.Splash, sill + dam.right * (Random.Range(-0.4f, 0.4f) * opening), down + Vector3.up, 0.9f + 0.8f * k);
        }

        protected override void Stir()
        {
            // The lake leans on the gate.
            rise.Speed += 0.5f;
            bar.Nudge();
            Sfx.Play("capstan_creak", capstan.position + Vector3.up, 0.34f, 0.8f, 55f);
            Fx.Play(FxKind.Splash, sill + dam.right * (Random.Range(-0.4f, 0.4f) * opening) + Vector3.up * 0.1f, down + Vector3.up * 0.5f, 0.7f);
        }

        protected override void Tick(float dt)
        {
            if (IsAwake)
            {
                goal = Lift;
                if (Since < FillAt + FillSeconds + 1f)
                {
                    Island.RiverFill = LandmarkMath.Smooth((Since - FillAt) / FillSeconds);
                }
                else if (Island.RiverFill < 1f) Island.RiverFill = 1f;
                if (Since < FillAt + FillSeconds + 5f) Run(Since - FillAt - 0.15f);
                if (Since > 24f) Breathe(dt);
            }
            else goal = Lift * bar.Progress01; // only as high as the rope is really wound
            if (Distance > 170f && Since > 14f) return;
            rise.Step(goal, IsAwake ? 14f : 95f, IsAwake ? 5f : 12f, dt);
            Show();
            Pour(dt);
        }

        // Now and then the lake lets a little more through. The swell runs down the river and hurries the mill along.
        void Breathe(float dt)
        {
            if (river == null) return;
            float now = Time.time;
            if (swell < 0f)
            {
                if (now < swellAt) return;
                swell = 0f;
                milled = mill == null;
                millAt = mill != null ? river.Near(mill.Hub) : 0f;
                rise.Speed += 0.45f; // the gate gives a little under the push
                if (Distance < 80f)
                {
                    Sfx.Play("wood_creak", gate.Pivot + Vector3.up, 0.4f, 0.7f, 50f);
                    Fx.Play(FxKind.SplashBig, sill + down * 1.2f, down + Vector3.up * 0.7f, 1.1f);
                }
                return;
            }
            swell += dt * 5.5f;
            if (!milled && swell > millAt) { milled = true; mill.Surge(); }
            if (swell >= river.Length) { swell = -1f; swellAt = now + Random.Range(18f, 34f); return; }
            if (now < swellFx) return;
            swellFx = now + 0.14f;
            var at = river.At(swell);
            var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
            if (cam == null || LandmarkMath.FlatDistance(cam.transform.position, at) > 70f) return;
            Vector3 along = river.Along(swell), side = Vector3.Cross(Vector3.up, along);
            Fx.Ripple(at + side * Random.Range(-1.6f, 1.6f), 1.2f, 0.75f);
            if (Random.value < 0.35f) Fx.Play(FxKind.Splash, at + side * Random.Range(-1.8f, 1.8f), along + Vector3.up * 0.8f, 0.75f);
        }

        void Show()
        {
            float up = Mathf.Max(0f, rise.Value);
            gate.Slide(Vector3.up * up);
            shaft?.Turn(Quaternion.AngleAxis(-up / Pinion * Mathf.Rad2Deg * Mathf.Sign(Vector3.Dot(dam.forward, down)), Vector3.right));
        }

        // Water through the gap: first it only seeps, then it shoots. The river draws it itself, so that gate, stream and river are one.
        void Pour(float dt)
        {
            float up = Mathf.Max(0f, rise.Value), head = Mathf.Max(lake - sill.y, 0.3f), gap = Mathf.Clamp(shut + up - sill.y, 0f, head * 0.94f);
            float drowned = LandmarkMath.Span(Island.RiverFill, 0.35f, 0.92f), force = Mathf.Clamp01(gap / (head * 0.7f));
            WaterSystem.GateGap = gap;
            float leak = up > 0.03f ? 0.18f + 0.82f * force : 0f;
            spray.Amount = leak * (1f - drowned);
            mist.Amount = Mathf.Max(force * (1f - 0.75f * drowned), 0f);

            float loud = Mathf.Max(leak * 0.75f, IsAwake && Since < FillAt + FillSeconds ? 1f : 0f) * (1f - (IsAwake ? LandmarkMath.Span(Since, FillAt + FillSeconds - 2f, FillAt + FillSeconds) : 0f));
            if (loud > 0.01f && Distance < 170f)
            {
                rush ??= Sfx.Loop("river_flow", rushAt, 0f, 75f);
                rush.Volume = loud;
                rush.Pitch = 0.92f + 0.14f * force;
            }
            else Silence(); // from here on the river's own sound carries on
            if (dt <= 0f || leak <= 0f || Time.time < dripAt || Distance > 70f) return;
            dripAt = Time.time + 0.18f;
            Fx.Ripple(sill + down * Random.Range(0.8f, 3f) + dam.right * (Random.Range(-0.4f, 0.4f) * opening), 0.7f, 0.5f + force);
        }

        void Silence()
        {
            rush?.Dispose();
            rush = null;
            if (rushAt != null) rushAt.position = sill;
        }

        // The first water runs down the dry bed: white, loud, and in a hurry.
        void Run(float seconds)
        {
            if (river == null || seconds < 0f) return;
            float s = river.Front(seconds);
            var at = river.At(s);
            at.y -= 0.7f * (1f - Island.RiverFill);
            rushAt.position = at;
            if (s >= river.Length - 1f || Time.time < burstAt) return;
            burstAt = Time.time + 0.09f;
            if (s > river.Lip - 1f && s < river.Foot + 1f) return; // in the air: the waterfall itself shows it
            var along = river.Along(s);
            var side = Vector3.Cross(Vector3.up, along);
            Fx.Play(FxKind.Splash, at + side * Random.Range(-1.6f, 1.6f) - along * Random.Range(0f, 2.5f), along * 1.4f + Vector3.up, 0.9f);
            Fx.Shake(at + side * 5f, 4f);
        }

        private protected override void Shoot(LandmarkFilm film)
        {
            var side = Vector3.Cross(Vector3.up, down);
            float bed = river != null ? river.At(9f).y : sill.y;
            // the gate that was just lifted, from the river bed
            Vector3 a = sill + down * 8.5f + side * 1.5f, b = sill + down * 11f + side * 1.9f;
            a.y = bed + 1.0f;
            b.y = bed + 1.7f;
            film.Glide(a, b, sill + Vector3.up * 1.6f, sill + Vector3.up * 1.1f, 2.1f, 56f, 60f, null, 0.9f);
            if (river == null) return;
            // over the edge
            Vector3 lip = river.At(river.Lip), pool = river.At(river.Foot), away = river.Along(river.Foot + 8f), beside = Vector3.Cross(Vector3.up, away);
            film.Glide(river.At(river.Foot + 19f) + Vector3.up * 2.6f + beside * 2.4f, river.At(river.Foot + 14f) + Vector3.up * 1.9f + beside * 1.4f, lip + Vector3.up * 0.4f, Vector3.Lerp(pool, lip, 0.35f), 3.1f, 58f, 52f, null, 1.3f);
            // and down to the mill
            Vector3 hub = mill != null ? mill.Hub : Island.Place("mill") + Vector3.up * 2f;
            float by = river.Near(hub);
            var across = LandmarkMath.Flat(hub - (mill != null ? mill.transform.position : Island.Place("mill"))).normalized; // from the water's side, where the wheel shows its spokes
            float yaw = LandmarkFilm.FreeSide(hub, LandmarkMath.Yaw(across - river.Along(by) * 0.7f), 11f, 1.5f, 3.4f);
            film.Glide(river.At(by - 46f) + Vector3.up * 9f, LandmarkFilm.Spot(hub, yaw, 11f, 1.5f), river.At(by - 16f), hub + Vector3.down * 0.4f, 4.6f, 58f, 48f, "The water remembers the way.", 1.6f);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            Silence();
            spray?.Dispose();
            mist?.Dispose();
            WaterSystem.GateGap = 0f;
        }
    }
}
