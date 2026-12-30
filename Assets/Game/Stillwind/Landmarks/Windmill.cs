using UnityEngine;

namespace Stillwind
{
    /// <summary>The old windmill. Asleep the brake holds the sails and they only creak. Released, they shudder, find the wind and
    /// build up speed like the heavy things they are; from then on every gust you see in the grass also turns the sails.
    /// Goes on the windmill model (children: sails, brake_lever).</summary>
    public sealed class Windmill : LandmarkSite
    {
        const float Shudder = 1.5f;

        public override Landmark Id => Landmark.Windmill;
        protected override string Page => "windmill";
        protected override float StirRange => 65f;
        protected override bool AtWork => lever.Held;
        static readonly RaycastHit[] s_Hits = new RaycastHit[12];

        LandmarkPart sails;
        WindmillLever lever;
        LandmarkMotes chaff;
        LandmarkSpring sway;
        LandmarkGust gust;
        Vector3 axis, door;
        float reach, turn, speed, nextFlour, dustAt;
        int blade;

        /// <summary>Degrees per second the sails turn right now.</summary>
        public float Speed => speed;
        /// <summary>The brake, for the test bot.</summary>
        public Interactable Lever => lever;
        Vector3 Hub => sails.Exists ? sails.Pivot : transform.position + Vector3.up * 10f;

        protected override void Build()
        {
            sails = new LandmarkPart(transform, "sails", this).Moves(false);
            // The sails turn about their own Z. If the file format twisted that away, the model's front is the next best thing.
            axis = sails.Exists && Mathf.Abs(sails.RestForward.z) > 0.86f ? sails.RestForward : Vector3.forward;
            reach = Mathf.Clamp(Mathf.Max(sails.Box.extents.x, sails.Box.extents.y), 3f, 12f);
            if (sails.Exists)
                foreach (var r in sails.Self.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            var go = new GameObject("Brake");
            go.transform.SetParent(transform, false);
            lever = go.AddComponent<WindmillLever>();
            lever.Bind(this, new LandmarkPart(transform, "brake_lever", this).Moves(false));

            chaff = new LandmarkMotes("Chaff", transform, transform.position + Vector3.up * 3f + Wind.Direction * 5f, 110, MoteShape.Petal, new Vector3(8f, 3f, 8f), true, 26f)
                .Paint(new Color(1f, 0.84f, 0.42f, 0.95f), new Color(0.80f, 0.60f, 0.28f, 0.9f)).Live(5.5f, 0.035f, 0.085f, 1f, 1f, 75f)
                .Move(Vector3.zero, 0.35f, -0.28f, 0f, 4.2f).Drift(0.55f, 1.5f, 3f, true);
        }

        protected override void Settle(bool awake)
        {
            turn = 0f;
            sway.Set(0f);
            speed = awake ? Pace : 0f;
            chaff.Amount = awake ? 1f : 0f;
            lever.Settle(awake);
            Pose();
        }

        // A gentle breeze already moves the sails; a gust front makes them hurry.
        float Pace => 11f + 50f * Wind.GustAt(Hub);

        protected override void OnWake()
        {
            lever.Settle(true, false);
            dustAt = 0f;
            Sfx.Play("wood_creak", Hub, 1f, 0.7f, 70f);
            Player.Current?.LookAt(Hub, 5f);
        }

        protected override void Stir()
        {
            sway.Speed += Random.value < 0.5f ? 8f : -8f;
            Sfx.Play("wood_creak", Hub, 0.55f, Random.Range(0.8f, 0.95f), 65f);
            Fx.Play(FxKind.Dust, Tip(Random.Range(0, 4)), Vector3.down, 0.8f);
        }

        /// <summary>The brake gave a little: the whole wheel jerks against it.</summary>
        internal void Tug(float strength)
        {
            sway.Speed -= 6f + 11f * strength;
            Sfx.Play("wood_creak", Hub, 0.35f + 0.3f * strength, 0.8f + 0.25f * strength, 60f);
            Fx.Play(FxKind.Dust, Tip(Random.Range(0, 4)), Vector3.down, 1f + strength);
        }

        /// <summary>A breath of wind out of nowhere, just for the sails.</summary>
        internal void Puff()
        {
            sway.Speed += 9f;
            if (IsAwake) speed += 46f;
        }

        Vector3 Tip(int which)
        {
            var arm = Quaternion.AngleAxis(-turn + 45f + which * 90f, axis) * Vector3.up;
            return Hub + transform.rotation * arm * (reach * 0.72f);
        }

        protected override void Tick(float dt)
        {
            sway.Step(0f, 9f, 1.3f, dt);
            if (IsAwake)
            {
                if (Since < Shudder)
                {
                    // Years of rust break loose before anything turns.
                    if (Since > dustAt) { dustAt += 0.28f; for (int i = 0; i < 4; i++) Fx.Play(FxKind.Dust, Tip(i), Vector3.down, 1.6f); }
                }
                else
                {
                    float goal = Pace * (1f + 0.6f * Mathf.Exp(-Since * 0.12f));
                    speed = LandmarkMath.Damp(speed, goal, goal > speed ? 0.24f : 0.13f, dt);
                }
                turn = Mathf.Repeat(turn + speed * dt, 360f);
                Pass();
                Flour();
                Answer(dt);
                chaff.Amount = Mathf.MoveTowards(chaff.Amount, Mathf.Clamp01(speed / 26f), dt * 0.25f);
            }
            if (Distance < 420f) Pose();
        }

        void Pose()
        {
            float rattle = IsAwake && Since < Shudder ? Mathf.Sin(Since * 43f) * 1.3f * LandmarkMath.Span(Since, 0f, 0.3f) * (1f - LandmarkMath.Span(Since, 1f, Shudder)) : 0f;
            sails.Turn(Quaternion.AngleAxis(-(turn + sway.Value + rattle), axis));
        }

        // A gust runs into the sails: they lean on it, groan, and shake off what had caught in the lattice.
        void Answer(float dt)
        {
            if (Since < 14f || Distance > 110f) return;
            float k = gust.Feel(Hub, dt, 8f, 14f);
            if (k <= 0f) return;
            sway.Speed += 7f + 9f * k;
            Sfx.Play("wood_creak", Hub, 0.28f + 0.3f * k, Random.Range(0.70f, 0.84f), 62f);
            var with = (Wind.Direction + Vector3.down * 0.25f).normalized;
            for (int i = 0; i < 2; i++) Fx.Play(i == 0 ? FxKind.Petals : FxKind.Leaves, Tip(Random.Range(0, 4)), with, 1.1f + k);
        }

        void Pass()
        {
            int now = Mathf.FloorToInt(turn / 90f);
            if (now == blade) return;
            blade = now;
            if (Distance > 60f || speed < 3f) return;
            float k = Mathf.Clamp01(speed / 62f);
            Sfx.Play("sail_whoosh", Hub + Vector3.down * (reach * 0.65f), 0.22f + 0.6f * k, 0.78f + 0.4f * k + Random.Range(-0.12f, 0.12f), 58f);
        }

        void Flour()
        {
            if (Distance > 55f || speed < 9f || Time.time < nextFlour) return;
            nextFlour = Time.time + Random.Range(2.2f, 5f);
            if (door == Vector3.zero)
            {
                var front = transform.forward;
                var from = transform.position + front * 9f + Vector3.up * 1.4f;
                door = transform.position + front * 3f + Vector3.up * 1.4f;
                float near = 9f;
                int n = Physics.RaycastNonAlloc(from, -front, s_Hits, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) // only the mill itself, not whoever stands in front of it
                {
                    if (s_Hits[i].distance >= near || !s_Hits[i].collider.transform.IsChildOf(transform)) continue;
                    near = s_Hits[i].distance;
                    door = s_Hits[i].point + front * 0.15f;
                }
            }
            Fx.Play(FxKind.Dust, door, transform.forward + Vector3.up * 0.4f, 1.5f, new Color(1.12f, 1.2f, 1.42f, 0.8f));
        }

        private protected override void Shoot(LandmarkFilm film)
        {
            Vector3 stand = lever.Stand, toMill = lever.Facing, right = Vector3.Cross(Vector3.up, toMill), hub = Hub;
            // the lever just pulled, and up to what it held
            film.Glide(stand - toMill * 2.3f + right * 1.5f + Vector3.up * 1.75f, stand - toMill * 3.1f + right * 2f + Vector3.up * 1.2f, lever.Focus, hub + Vector3.down * (reach * 0.25f), 2.6f, 54f, 60f);
            // the sails find the wind
            film.Around(hub, LandmarkMath.Yaw(transform.forward) + 30f, reach * 2.3f + 5f, -4.5f, 3.2f, 48f, 16f, 0.16f, null, reach);
            // and the wind finds the island
            var away = LandmarkMath.Flat((Island.Ready ? Island.Place("stones") : transform.position + Vector3.forward * 100f) - transform.position).normalized;
            var back = hub - away * 32f;
            film.Glide(back + Vector3.up * 9f, back + away * 7f + Vector3.up * 15f, hub + away * 20f, Island.Ground(transform.position + away * 85f), 4.2f, 54f, 60f, "The hill breathes out.");
        }

        protected override void OnDestroy() { base.OnDestroy(); chaff?.Dispose(); }
    }
}
