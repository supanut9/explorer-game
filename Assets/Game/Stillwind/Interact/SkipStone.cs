using UnityEngine;

namespace Stillwind
{
    /// <summary>One flat stone. Thrown low and fast it skips: every touch costs speed, a steep touch costs a lot, and below a
    /// certain speed the water keeps it.</summary>
    public sealed class SkipStone : HandItem
    {
        const float Slowest = 3.2f, Steepest = 42f;
        static readonly float[] s_Scale = { 1f, 1.122f, 1.26f, 1.498f, 1.682f }; // the island's five notes, so a good throw is a tune

        enum Way { Lying, Flying, Sinking, Gone }
        internal StoneSkipper Home;
        protected override bool Packs => true;
        Way way;
        Vector3 v, size;
        float turn, sink, grow = 1f, lost, glance, curve;
        int skips;

        internal bool Lost => way == Way.Gone;
        public override string Prompt => "Pick up the flat stone";
        public override string HeldPrompt => "Hold [Interact] to throw it over the water";
        protected override bool InteractThrows => true;
        public override bool Available => base.Available && way == Way.Lying;
        protected internal override bool Busy => way == Way.Flying || way == Way.Sinking;
        public override float Range => 1.5f;

        internal static SkipStone Make(StoneSkipper home, int seed)
        {
            var g = ThingShapes.Draw("flat stone", ThingShapes.Lump(0.07f, 11 + seed % 3, 14), ThingShapes.Paint(seed % 2 == 0 ? "stone" : "stone_dark"), null);
            var s = g.AddComponent<SkipStone>();
            s.Home = home;
            s.size = new Vector3(0.066f, 0.02f, 0.054f) * (1f + (seed % 4) * 0.08f);
            return s;
        }

        /// <summary>Lies on the shore, ready to be found.</summary>
        internal void Lie(Vector3 at, bool slowly)
        {
            way = Way.Lying;
            Vector3 n = Island.Ready ? Island.Normal(at.x, at.z) : Vector3.up;
            transform.SetPositionAndRotation(at + n * 0.014f, Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0f, Random.value * 360f, 0f));
            grow = slowly ? 0f : 1f;
            transform.localScale = size * Mathf.Max(0.01f, grow);
            lost = 0f;
            gameObject.SetActive(true);
        }

        // Flat stones want a flat throw: most of the aim is direction, only a little of it is height.
        protected override Vector3 Toss(Vector3 aim, float charge)
        {
            float pitch = Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
            pitch = pitch > 25f ? pitch : (pitch - 12f) * 0.35f;
            return Quaternion.Euler(-pitch, Yaw(aim), 0f) * Vector3.forward * Mathf.Lerp(7f, 16.5f, charge);
        }

        protected override void Taken() { grow = 1f; transform.localScale = size; }

        protected override void Dropped(Vector3 at)
        {
            if (Stand(at, out Vector3 feet, null, 1f, 4f) && !Wet(feet, 0.05f)) Lie(feet, false);
            else { v = Vector3.zero; way = Way.Flying; skips = 0; transform.position = at; }
        }

        protected override void Thrown(Vector3 from, Vector3 velocity)
        {
            v = velocity;
            way = Way.Flying;
            skips = 0;
            turn = Random.value * 360f;
            curve = Random.Range(-2.5f, 3.5f);
        }

        protected override void Tick(float dt)
        {
            if (Carried) return;
            switch (way)
            {
                case Way.Lying:
                    if (grow < 1f) { grow = Mathf.Min(1f, grow + dt * 1.6f); transform.localScale = size * Mathf.Max(0.01f, Ease(grow)); }
                    break;
                case Way.Flying:
                    for (int i = 0; i < 3 && way == Way.Flying; i++) Fly(dt / 3f);
                    turn += dt * 900f;
                    transform.rotation = Quaternion.LookRotation(Flat(v).sqrMagnitude > 0.01f ? Flat(v) : Vector3.forward) * Quaternion.Euler(-9f, 0f, 6f) * Quaternion.Euler(0f, turn, 0f);
                    if ((glance -= dt) <= 0f && Player.Exists) { glance = 0.25f; Player.Current.LookAt(transform.position, 0.6f); }
                    if ((lost += dt) > 12f) Go();
                    break;
                case Way.Sinking:
                    sink += dt;
                    v *= Mathf.Exp(-dt * 3f);
                    transform.position += (v * 0.3f + Vector3.down * 0.6f) * dt;
                    if (sink > 1.4f) Go();
                    break;
            }
        }

        void Fly(float dt)
        {
            v.y -= 9.81f * dt;
            v *= 1f - 0.05f * dt;
            Vector3 p = transform.position, q = p + v * dt;
            Transform self = Player.Exists ? Player.Current.Root : null;
            if (Physics.Raycast(p, v, out RaycastHit hit, v.magnitude * dt + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !Mine(hit.transform, self))
            {
                Knock(hit.collider, hit.point, v);
                Sfx.Play("foot_stone", hit.point, Mathf.Clamp01(v.magnitude * 0.08f), 1.5f, 30f);
                Fx.Play(FxKind.Dust, hit.point, hit.normal, 0.3f);
                v = Vector3.Reflect(v, hit.normal) * 0.32f;
                transform.position = hit.point + hit.normal * 0.04f;
                if (v.sqrMagnitude < 1.2f && hit.normal.y > 0.6f) Stay(hit.point);
                return;
            }
            transform.position = q;
            if (WaterSurface.TryGet(q, out float level, out WaterKind kind))
            {
                if (q.y <= level && v.y < 0f) Meet(new Vector3(q.x, level, q.z), kind);
            }
            else if (Island.Ready && q.y < Island.Height(q.x, q.z)) Stay(Island.Ground(q));
        }

        void Meet(Vector3 at, WaterKind kind)
        {
            float flat = Mathf.Sqrt(v.x * v.x + v.z * v.z), angle = Mathf.Atan2(-v.y, flat);
            if (flat < Slowest || angle * Mathf.Rad2Deg > Steepest) { Plunge(at, flat); return; }
            skips++;
            float s = Mathf.Sin(angle), rough = kind == WaterKind.Lake ? 1f : kind == WaterKind.Sea ? 1.35f : 1.2f;
            float left = flat * flat * (1f - 0.05f * rough) - (7f + 40f * s * s) * rough;
            float now = Mathf.Sqrt(Mathf.Max(left, 4f));
            Vector3 dir = Quaternion.Euler(0f, curve, 0f) * new Vector3(v.x / flat, 0f, v.z / flat); // spin pulls the path into a gentle curve
            v = dir * now;
            v.y = Mathf.Clamp(flat * s * 0.42f + now * 0.05f, 0.6f, 2.3f) * Random.Range(0.92f, 1.08f);
            transform.position = at + Vector3.up * 0.01f;

            float loud = Mathf.Clamp01(0.45f + flat * 0.035f);
            int step = skips - 1;
            Sfx.Play("skip_plip", at, loud, s_Scale[step % 5] * (step >= 10 ? 2f : step >= 5 ? 1.5f : 1f) * 0.9f, 70f);
            Fx.Ripple(at, 0.45f, 0.9f);
            Fx.Play(FxKind.Splash, at, dir * 0.6f + Vector3.up, 0.3f + flat * 0.02f);
            Hud.Screen?.Hint(skips == 1 ? "1 skip" : skips + " skips", 2.5f);
            if (skips >= 3) Progress.Discover("skip_stone");
        }

        void Plunge(Vector3 at, float flat)
        {
            Sfx.Play("splash_small", at, 0.45f, 1.1f, 45f);
            Fx.Play(FxKind.Splash, at, Vector3.up, 0.55f);
            Fx.Ripple(at, 0.8f, 1f);
            way = Way.Sinking;
            sink = 0f;
            v.y = 0f;
            if (skips == 0) { Hud.Screen?.Hint(flat < Slowest ? "Plop. Faster!" : "Plop. Throw it flatter.", 2.5f); return; }
            Score();
        }

        // Sunk or landed on the other bank: a throw is a throw.
        void Score()
        {
            bool best = PersonalBest.Beat("skip", skips);
            string line = skips == 1 ? "1 skip" : skips + " skips";
            Hud.Screen?.Hint(best && skips > 2 ? line + ", your best yet" : line, 3.5f);
            if (best && skips > 4 && Player.Exists) Player.Current.Emote("cheer");
        }

        void Stay(Vector3 at)
        {
            Sfx.Play("foot_stone", at, 0.3f, 1.6f, 20f);
            if (skips > 0) Score();
            skips = 0;
            Lie(at, false);
        }

        void Go()
        {
            way = Way.Gone;
            gameObject.SetActive(false);
        }

        /// <summary>Takes it away, for instance when a new game starts.</summary>
        internal void Remove() { Empty(); Go(); }
    }
}
