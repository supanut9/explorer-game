using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Lamps on posts, stone lanterns and braziers. A touch lights them or puts them out, hanging lamps swing in the
    /// wind, and the village ones light themselves at dusk (see LampLighter).</summary>
    [DisallowMultipleComponent]
    public sealed class Lantern : Thing
    {
        public enum Dusk { Auto, Always, Never }

        [Tooltip("Lights itself at dusk. Auto: yes when it stands within 70 m of the plaza, or at the camp.")] public Dusk atDusk = Dusk.Auto;
        internal static readonly List<Lantern> Lamps = new List<Lantern>();

        Part lamp;
        Fire fire;
        GlowSwitch glow;
        Sway x, z;
        Breeze wind;
        bool brazier, built;
        float level, flare, ember, size, gust, glimmer;
        Vector3 focus;
        System.Action toggle;

        public bool Burning { get; private set; }
        internal float FromPlaza { get; private set; }
        internal bool Village { get; private set; }
        internal Vector3 FlameAt => fire.Where;

        public override string Prompt => brazier ? Burning ? "Put out the fire" : "Light the fire" : Burning ? "Put out the lantern" : "Light the lantern";
        /// <summary>Nobody needs a lamp in bright daylight, and it should not be the first thing the island offers.</summary>
        public override bool Available => base.Available && (Burning || brazier || Clock.Hour > 16f || Clock.Hour < 8f || Weather.Rain > 0.4f);
        public override Vector3 Focus => transform.TransformPoint(focus);
        public override Vector3 Label => built && !brazier ? fire.Where + Vector3.down * 0.12f : Focus;
        public override float Range => 1.9f;
        protected internal override float WakeRadius => 55f;

        protected override void OnEnable() { base.OnEnable(); Lamps.Add(this); }
        protected override void OnDisable() { Lamps.Remove(this); fire?.Forget(); base.OnDisable(); }

        void Start()
        {
            brazier = Called("brazier");
            bool stone = Called("stone");
            lamp = new Part(this, "lamp", !brazier && !stone);
            Airy(lamp.T);
            Transform holder = lamp.Exists ? lamp.T : transform;
            glow = new GlowSwitch(holder);
            Measure(holder, holder, out Bounds box);
            size = brazier ? 0.8f : stone ? 0.24f : 0.2f;
            Vector3 at = glow.Any ? glow.Where.center : new Vector3(box.center.x, brazier ? box.max.y : Mathf.Lerp(box.min.y, box.max.y, 0.55f), box.center.z);
            if (brazier) at.y = glow.Any ? glow.Where.max.y - 0.05f : box.max.y - 0.17f; // among the logs
            else at.y -= size * 0.42f;
            fire = brazier ? new Fire(holder, at, size, 4, 5f, 12f, 3f) : stone ? new Fire(holder, at, size, 1, 3.6f, 6.5f, 1.3f) : new Fire(holder, at, size, 1, 5f, 8.5f, 1.7f);
            focus = transform.InverseTransformPoint(holder.TransformPoint(at));
            focus.y = Mathf.Min(focus.y, 1.75f); // for the hand; the prompt hangs on the glass itself

            FromPlaza = Island.Ready ? Island.FlatDistance("plaza", transform.position) : 0f;
            bool camp = Island.Ready && Island.HasPlace("camp") && Island.FlatDistance("camp", transform.position) < 16f; // or one walks past the tents in the dark
            Village = atDusk == Dusk.Always || atDusk == Dusk.Auto && (FromPlaza < 70f || camp);
            built = true;
            Settle();
        }

        /// <summary>How it should be at this hour, at once and without a sound.</summary>
        void Settle()
        {
            Burning = Village && LampLighter.Dark;
            level = Burning ? 1f : 0f;
            flare = 0f;
            Show();
        }

        protected internal override void StartOver() { if (built) Settle(); }

        // Every lamp has a note of its own: when they go on one after the other at dusk, it is a small tune.
        float Tone => AudioMath.Note(Mathf.FloorToInt(transform.position.x * 1.7f) * 31 + Mathf.FloorToInt(transform.position.z * 2.3f));

        /// <summary>Lights it or puts it out, with sound and a spark.</summary>
        internal void Set(bool on)
        {
            if (!built || on == Burning) return;
            Burning = on;
            glimmer = 0f;
            Vector3 p = fire.Where;
            Sfx.Play(on && brazier ? "fire_start" : "lantern_light", p, on ? 0.7f : 0.4f, !on ? AudioMath.Up(-5) : brazier ? Vary() : Tone, 26f);
            if (on) { flare = 1f; Fx.Play(brazier ? FxKind.Embers : FxKind.Sparkle, p, Vector3.up, brazier ? 1.6f : 0.4f); }
            else Fx.Play(FxKind.Smoke, p + Vector3.up * 0.1f, Vector3.up, brazier ? 0.8f : 0.3f);
            if (!IsAwake) { level = on ? 1f : 0f; flare = 0f; Show(); }
        }

        public override void Interact(IPlayer player)
        {
            Vector3 hand = Focus, to = Flat(player.Position - hand);
            if (lamp.Exists) hand = Vector3.Lerp(fire.Where, player.Position + Vector3.up * 1.4f, 0.12f);
            else hand += (to.sqrMagnitude > 0.01f ? to.normalized : -Flat(player.Forward).normalized) * (brazier ? 0.26f : 0.15f); // the near side: nobody leans over the flames
            Touch(player, hand, toggle ??= Toggle);
        }

        void Toggle()
        {
            Set(!Burning);
            Vector3 from = Player.Exists ? Player.Current.Position : transform.position - transform.forward;
            Push(Flat(fire.Where - from).normalized * 1.1f);
            if (Burning) LampLighter.ByHand(this);
        }

        /// <summary>A short glow, as if it wanted to be the next one.</summary>
        internal void Glimmer()
        {
            if (!built || Burning || level > 0f || !IsAwake) return;
            glimmer = 1f;
            Sfx.Play("lantern_light", fire.Where, 0.12f, Tone, 16f);
        }

        protected override void Greet() { if (Player.Exists) Push(Flat(fire.Where - Player.Current.Position).normalized * 0.35f); }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            Push(Flat(velocity) * 0.35f);
            Sfx.Play(lamp.Exists ? "rope_creak" : "wood_creak", point, 0.5f, 1.4f, 20f);
            gust = 1f;
            if (Burning && velocity.sqrMagnitude > 64f) Set(false); // a good throw blows it out
        }

        void Push(Vector3 world)
        {
            Vector3 v = transform.InverseTransformDirection(world);
            x.V += v.x * 1.8f;
            z.V += v.z * 1.8f;
        }

        protected override void Tick(float dt)
        {
            if (!built) return;
            if (lamp.Exists)
            {
                wind.Step(transform.position, dt);
                Vector3 w = transform.InverseTransformDirection(Wind.Direction) * (wind.Now * (0.7f + 1.5f * Mathf.PerlinNoise(Time.time * 0.65f, FromPlaza)));
                x.Step(dt, 19f, 0.6f, w.x * 1.6f);
                z.Step(dt, 19f, 0.6f, w.z * 1.6f);
                lamp.Turn(Quaternion.Euler(-Mathf.Clamp(z.X, -0.9f, 0.9f) * Mathf.Rad2Deg, 0f, Mathf.Clamp(x.X, -0.9f, 0.9f) * Mathf.Rad2Deg));
                gust = Mathf.Max(gust, Mathf.Clamp01((Mathf.Abs(x.V) + Mathf.Abs(z.V)) * 0.4f - 0.3f)); // a lamp that swings has a nervous flame
            }
            if (glimmer > 0f)
            {
                glimmer = Mathf.Max(0f, glimmer - dt / 1.3f);
                float g = 0.32f * Mathf.Sin(glimmer * Mathf.PI);
                glow.Level = g;
                fire.Level = g * 0.8f;
            }
            if (level <= 0f && !Burning) { gust = 0f; return; }
            float goal = Burning ? 1f : 0f;
            if (level != goal || flare > 0f || gust > 0f)
            {
                gust = Mathf.MoveTowards(gust, 0f, dt * 1.1f);
                level = Mathf.MoveTowards(level, goal, dt * (Burning ? 1.6f : 3.2f));
                flare = Mathf.MoveTowards(flare, 0f, dt * 1.2f);
                Show();
            }
            if (!Burning) return;
            fire.Follow();
            if (!brazier || (ember -= dt) > 0f) return;
            ember = Random.Range(0.5f, 1.3f);
            Fx.Play(FxKind.Embers, fire.Where + Vector3.up * 0.2f, Vector3.up + Wind.Direction * wind.Now, 1f);
        }

        void Show()
        {
            glow.Level = level;
            fire.Level = Ease(level) * (1f + 0.35f * Mathf.Sin(flare * Mathf.PI)) * (1f - gust * (0.15f + 0.5f * Mathf.PerlinNoise(Time.time * 9f, FromPlaza)));
            if (Burning) fire.Follow();
        }
    }
}
