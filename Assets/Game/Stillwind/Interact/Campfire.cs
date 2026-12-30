using UnityEngine;

namespace Stillwind
{
    /// <summary>A ring of stones and some logs. Strike a light, then sit down: flames, embers, crackle, warm light, and smoke
    /// that goes where the wind goes. Rain makes it struggle, never drown.</summary>
    [DisallowMultipleComponent]
    public sealed class Campfire : Thing
    {
        [Tooltip("Burns when the game starts.")] public bool lit;
        [Tooltip("Height of the flames in metres.")] public float flames = 0.95f;

        const float Ring = 0.54f, Tall = 0.85f; // the stones, and a fence up to the hips: a body climbs over whatever ends lower

        Fire fire;
        GlowSwitch glow;
        ISoundLoop crackle;
        Breeze wind;
        float level, flare, smoke, ember, struck, pop, hot, leapt;
        int leaps;
        Vector3 at;
        bool burning;

        public bool Burning => burning;
        public override string Prompt => burning ? "Put the fire out" : "Light the fire";
        public override InteractMode Mode => InteractMode.Hold;
        public override float HoldSeconds => burning ? 0.9f : 1.1f;
        public override float Range => 2.1f;
        public override Vector3 Focus => transform.TransformPoint(at) + Vector3.up * 0.55f;
        protected internal override float WakeRadius => 90f;

        void Start()
        {
            glow = new GlowSwitch(transform);
            Measure(transform, transform, out Bounds box);
            at = glow.Any ? glow.Where.center : new Vector3(0f, Mathf.Lerp(Mathf.Max(0f, box.min.y), box.max.y, 0.3f), 0f); // the model stands around its origin
            fire = new Fire(transform, at, flames, 5, 5.2f, 14f, 4f);
            // Nobody walks through a fire.
            var fence = Point("fence", transform).gameObject.AddComponent<MeshCollider>();
            fence.sharedMesh = ThingShapes.Fence(Ring, Tall + Rise());
            Settle();
        }

        // On a slope the feet above the fire are higher than it, and the fence has to be tall enough for them too.
        float Rise()
        {
            float most = 0f;
            Vector3 c = transform.position;
            for (int i = 0; i < 8 && Island.Ready; i++)
            {
                float a = i * Mathf.PI * 0.25f, r = Ring + 0.24f;
                most = Mathf.Max(most, Island.Height(c.x + Mathf.Cos(a) * r, c.z + Mathf.Sin(a) * r) - c.y);
            }
            return Mathf.Min(most, 0.5f);
        }

        void Settle()
        {
            burning = lit;
            level = lit ? 1f : 0f;
            fire.Level = glow.Level = level;
            Hush();
        }

        protected internal override void StartOver() { leaps = 0; if (fire != null) Settle(); }
        protected internal override void FellAsleep() => Hush();
        protected override void OnDisable() { Hush(); fire?.Forget(); base.OnDisable(); }

        void Hush() { crackle?.Dispose(); crackle = null; }

        /// <summary>Sparks from the flint while the button is held.</summary>
        public override void Holding(IPlayer player, float progress)
        {
            float beat = Mathf.Clamp01(1f - (struck - Time.time) / 0.32f); // the hand goes up, and down on the flint
            player.Reach(Edge(player) + Vector3.up * (0.13f * Mathf.Sin(beat * Mathf.PI)));
            if (Time.time < struck) return;
            struck = Time.time + 0.32f;
            Vector3 p = fire.Where;
            if (burning) { Fx.Play(FxKind.Dust, p, Vector3.up, 0.6f); Sfx.Play("stone_throw", p, 0.35f, 0.7f, 15f); return; }
            Fx.Play(FxKind.Embers, p, Vector3.up, 0.5f + progress);
            Sfx.Play("foot_stone", p, 0.5f, 1.7f + progress * 0.3f, 18f); // flint on steel
        }

        // The hand goes to the near side of the logs, so the feet stay outside the stones.
        Vector3 Edge(IPlayer player)
        {
            Vector3 p = fire.Where, to = Flat(player.Position - p);
            return p + (to.sqrMagnitude > 0.04f ? to.normalized : Flat(-player.Forward).normalized) * 0.38f;
        }

        // Whoever comes down into the flames from above does not stay long.
        void Scorch(Vector3 p)
        {
            if ((hot -= Time.deltaTime) > 0f || !Player.Exists || level < 0.4f) return;
            var player = Player.Current;
            Vector3 to = player.Position - p;
            if (player.State != MoveState.Ground || to.y > 0.7f || to.y < -0.6f || to.x * to.x + to.z * to.z > 0.42f * 0.42f) return;
            hot = 1.2f;
            to = Flat(to).sqrMagnitude > 0.01f ? Flat(to).normalized : player.Forward;
            player.Launch(to * 3.4f + Vector3.up * 4.2f);
            flare = 1f;
            Fx.Play(FxKind.Embers, p, Vector3.up, 3f);
            Fx.Play(FxKind.Smoke, player.Position + Vector3.up * 0.4f, Vector3.up, 0.8f);
            Sfx.Play("fire_start", p, 0.7f, 1.4f, 25f);
            Hud.Screen?.Caption("Warm feet. Very warm feet.", 2.8f);
        }

        // Somebody jumps over it: the flames reach after them.
        void Dared(Vector3 p)
        {
            if ((leapt -= Time.deltaTime) > 0f || !Player.Exists || level < 0.4f) return;
            var player = Player.Current;
            Vector3 to = player.Position - p;
            if (player.State != MoveState.Air || to.y < 0.2f || to.y > 2.4f || to.x * to.x + to.z * to.z > 0.55f * 0.55f) return;
            leapt = 1.2f;
            leaps++;
            flare = 1f;
            Fx.Play(FxKind.Embers, p + Vector3.up * 0.4f, (Vector3.up + Flat(player.Velocity) * 0.22f).normalized, 4f);
            Sfx.Play("fire_start", p, 0.55f, 1.3f, 25f);
            if (leaps == 1) Hud.Screen?.Caption("The fire tried. Too slow.", 2.8f);
            else if (leaps == 3) Hud.Screen?.Caption("Three times over the fire brings luck. Or warm socks.", 3.4f);
        }

        public override void Interact(IPlayer player)
        {
            Vector3 p = fire.Where;
            burning = !burning;
            if (burning)
            {
                flare = 1f;
                Sfx.Play("fire_start", p, 1f, Vary(), 35f);
                Fx.Play(FxKind.Embers, p, Vector3.up, 3f);
                Fx.Play(FxKind.Smoke, p + Vector3.up * 0.4f, Vector3.up, 1.2f);
            }
            else
            {
                Sfx.Play("splash_small", p, 0.45f, 1.7f, 20f); // a hiss
                Fx.Play(FxKind.Smoke, p, Vector3.up, 1.8f);
                Fx.Play(FxKind.Dust, p, Vector3.up, 1f);
            }
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            if (!burning) return;
            flare = 1f;
            Fx.Play(FxKind.Embers, fire.Where, Vector3.up, 4f);
            Sfx.Play("fire_start", fire.Where, 0.6f, 1.3f, 25f);
        }

        protected override void Tick(float dt)
        {
            if (fire == null || !burning && level <= 0f) return;
            wind.Step(transform.position, dt);
            float rain = Mathf.Clamp01(Weather.Rain), goal = burning ? 1f - 0.55f * rain : 0f;
            level = Mathf.MoveTowards(level, goal, dt * (burning ? 0.55f : 1.6f));
            flare = Mathf.MoveTowards(flare, 0f, dt * 0.9f);
            fire.Level = Ease(level) * (1f + 0.45f * Mathf.Sin(flare * Mathf.PI));
            glow.Level = level;
            if (level <= 0.02f) { Hush(); return; }

            Vector3 p = fire.Where;
            Scorch(p);
            Dared(p);
            float day = Clock.Daylight;
            crackle ??= Sfx.Loop("fire_crackle", transform, 0f, 26f);
            crackle.Volume = level * 0.85f;
            if ((smoke -= dt) <= 0f)
            {
                // Against a bright sky smoke has to be darker and thicker to be seen at all.
                smoke = Random.Range(0.35f, 0.55f) / (1f + rain + 0.5f * day);
                float grey = Mathf.Lerp(1f, 0.66f, day);
                Fx.Play(FxKind.Smoke, p + Vector3.up * flames * level, Vector3.up + Wind.Direction * (wind.Now * 1.1f), 0.8f + rain * 0.6f + 0.25f * day, new Color(grey, grey, grey * 1.02f, 0.45f + rain * 0.5f + 0.75f * day));
            }
            if ((ember -= dt) <= 0f)
            {
                ember = Random.Range(0.25f, 0.8f);
                Fx.Play(FxKind.Embers, p + Vector3.up * 0.2f, Vector3.up + Wind.Direction * (wind.Now * 0.6f), 1f);
            }
            if ((pop -= dt) <= 0f)
            {
                // Now and then a log gives way.
                pop = Random.Range(7f, 18f);
                flare = 0.7f;
                Fx.Play(FxKind.Embers, p, Vector3.up, 2.4f);
            }
            if (burning && Clock.IsNight && !Clock.Borrowed && Player.Exists && (Player.Current.Position - p).sqrMagnitude < 49f) Progress.Discover("campfire");
        }
    }
}
