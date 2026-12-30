using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A ball of snow that wants to be bigger. Push it over snow and it grows and leaves a track; let go on a slope and
    /// it leaves on its own, until something stops it. Rest a smaller one on a bigger one and somebody looks back at you.</summary>
    public sealed class Snowball : Mount
    {
        const float Smallest = 0.2f, Biggest = 1.5f, Large = 0.8f; // radius in metres: 1.6 m across is the one for the journal
        const int Most = 12; // three snowmen, one of them of three balls, and still a few to play with
        static readonly List<Snowball> s_All = new List<Snowball>(Most);
        static string s_Thud;

        Transform skin, handR, handL;
        SphereCollider solid;
        ISoundLoop roll;
        Vector3 v;                 // over the ground
        float r, lift, heading, pace, track, slide, age, under, still;
        float widest, news; // the radius it once had, and a record nobody has been told about yet
        bool free, statue, gone;
        Snowball hat;              // the ball resting on top of this one

        internal static string Thud => s_Thud ??= ThingShapes.Sound("snow_burst", "land_soft");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_All.Clear(); s_Thud = null; }

        public override string Prompt => "Roll the snowball";
        public override bool Available => base.Available && !free && !statue && hat == null;
        public override float Range => 1.3f + r;
        public override Vector3 Focus => transform.position + Vector3.up * (r * 0.4f);
        protected internal override float WakeRadius => 70f;
        protected internal override bool Busy => base.Busy || free;

        /// <summary>A new small ball in the snow, with the player already behind it.</summary>
        internal static void Begin(IPlayer player, Vector3 at)
        {
            if (s_All.Count >= Most)
            {
                Snowball old = null;
                foreach (var b in s_All) if (!b.Ridden && (old == null || b.Spare > old.Spare)) old = b;
                if (old != null) { if (old.Seen) old.Burst(Vector3.zero); else old.Gone(); }
            }
            var g = new GameObject("snowball");
            var s = g.AddComponent<Snowball>();
            s.Make(at);
            s.Interact(player);
        }

        bool Seen => Senses.OnScreen(transform.position, r + 1f);
        // How gladly it is given up for a new one: first the oldest of those nobody looks at, last of all a snowman.
        float Spare => age + (Seen ? 0f : 1e4f) + (statue || hat != null ? 0f : 1e5f);

        void Make(Vector3 at)
        {
            s_All.Add(this);
            skin = ThingShapes.Draw("skin", ThingShapes.Lump(0.035f, 7, 26), ThingShapes.Paint("snow"), transform).transform;
            handR = Point("hand_r", transform);
            handL = Point("hand_l", transform);
            solid = gameObject.AddComponent<SphereCollider>();
            Size(Smallest);
            under = Floor(at);
            transform.position = new Vector3(at.x, under + r, at.z);
        }

        void Size(float radius)
        {
            r = Mathf.Clamp(radius, 0.05f, Biggest);
            widest = Mathf.Max(widest, r);
            skin.localScale = Vector3.one * r;
            solid.radius = r * 0.96f;
        }

        bool OnSnow(Vector3 p) => SnowPatch.Snowy(new Vector3(p.x, p.y - r, p.z)); // asked at its foot: the middle of a big one is far above the snow

        float Floor(Vector3 p) => Stand(p + Vector3.up * 0.3f, out Vector3 f, transform, 0.6f, 3f) ? f.y : Island.Height(p.x, p.z);

        public override void Interact(IPlayer player)
        {
            heading = Yaw(Flat(transform.position - player.Position).sqrMagnitude > 0.04f ? Flat(transform.position - player.Position) : player.Forward);
            pace = 0f;
            free = false;
            v = Vector3.zero;
            TakeHold(player, PlayerPose.Push, transform, Behind(), Quaternion.Euler(0f, heading, 0f), handR, handL);
            Frame(5.2f + r, 1.6f, 54f);
        }

        // Where the feet of somebody pushing belong.
        Vector3 Behind()
        {
            Vector3 d = Quaternion.Euler(0f, heading, 0f) * Vector3.forward, p = transform.position - d * (r * 0.92f + 0.42f);
            p.y = Stand(new Vector3(p.x, transform.position.y - r + 0.2f, p.z), out Vector3 f, transform, 1.2f, 1.6f) ? f.y : transform.position.y - r;
            return p;
        }

        protected override void Ride(float dt)
        {
            if (!Game.Playing) Weigh(false); // whoever opens the menu now may well go home from there
            Vector3 d = Quaternion.Euler(0f, heading, 0f) * Vector3.forward, right = new Vector3(d.z, 0f, -d.x);
            if (WantsOff) { Release(d); return; }
            Vector3 wish = Rider.MoveInput;
            float push = Mathf.Clamp01(wish.magnitude), slope = Slope(d), was = heading;
            if (push > 0.1f && Settled) // before the hands are on it, whoever made it would swing round it through a fence
            {
                float to = Mathf.DeltaAngle(heading, Yaw(wish));
                // Pulling back means letting go: nobody can get a big ball back up by its front.
                if (Mathf.Abs(to) > 140f && Since > 1f && pace < 0.6f) { slide += dt; if (slide > 0.35f) { Release(d); return; } }
                else slide = 0f;
                heading += Mathf.Clamp(to, -dt * 150f / (0.7f + r), dt * 150f / (0.7f + r));
            }
            if (Caught(Behind())) heading = was; // nobody swings round the ball through a fence
            float best = Mathf.Lerp(3f, 1.5f, Mathf.InverseLerp(Smallest, 1.2f, r)) * Mathf.Clamp(1f - slope * 1.5f, 0.12f, 1.7f);
            float goal = push * best * Mathf.Clamp01(1f - Mathf.Abs(Mathf.DeltaAngle(heading, push > 0.1f ? Yaw(wish) : heading)) / 110f);
            if (slope < -0.12f) goal = Mathf.Max(goal, -slope * 3.2f * Mathf.InverseLerp(0.3f, 0.9f, r)); // a heavy ball leans into the slope
            pace = Mathf.MoveTowards(pace, goal, dt * (goal > pace ? 3.2f : 5f));
            d = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 step = d * (pace * dt);
            if (Blocked(d, pace * dt + 0.05f, out RaycastHit hit))
            {
                var other = hit.collider.GetComponentInParent<Snowball>();
                if (other != null && Stack(other)) return;
                if (pace > 0.6f) { Knock(hit.collider, hit.point, d * pace); Sfx.Play(Thud, hit.point, 0.4f, 0.8f, 25f); }
                pace = 0f;
                step = Vector3.zero;
            }
            Vector3 next = transform.position + step;
            if (Still(new Vector3(next.x, Island.Height(next.x, next.z), next.z)) > 0.3f || Caught(Behind() + step)) { pace = 0f; step = Vector3.zero; }
            Move(step, dt, true);
            if (gone) return;
            transform.position += Vector3.ClampMagnitude(PushedOut(solid, r * 0.96f, transform), 0.06f); // it grew against a fence
            // Hands and feet follow the ball as it grows.
            float high = Mathf.Min(r * 0.55f, 1.05f - r), back = Mathf.Sqrt(Mathf.Max(0.02f, r * r - high * high));
            Vector3 c = transform.position;
            handR.position = c - d * back + right * Mathf.Min(0.2f, r * 0.5f) + Vector3.up * high;
            handL.position = c - d * back - right * Mathf.Min(0.2f, r * 0.5f) + Vector3.up * high;
            if (Settled) Anchor.SetPositionAndRotation(Vector3.Lerp(Anchor.position, Behind(), Mathf.Min(1f, dt * 16f)), Quaternion.Euler(0f, heading, 0f));
            Frame(5.2f + r * 1.6f, 1.6f + r * 0.4f, 54f);
            if (slope < -0.16f && r > 0.4f) Tell("Let it go!", c + Vector3.up * (r + 0.3f)); else Quiet();
        }

        // Whether something stands between whoever pushes and where they belong next. The body has to get past it as well as the ball.
        bool Caught(Vector3 to)
        {
            Vector3 way = Flat(to - Anchor.position);
            float far = way.magnitude;
            return Settled && far > 1e-4f && InTheWay(Anchor.position + Vector3.up * 0.7f, way / far, far + 0.1f, 0.14f, transform);
        }

        void Release(Vector3 d)
        {
            Vector3 feet = Behind();
            bool still = pace < 0.3f && Slope(d) > -0.16f && Steep(transform.position) < 0.45f; // put down, not sent on its way: it stays, even on a hillside
            v = still ? Vector3.zero : d * Mathf.Max(pace, Slope(d) < -0.05f ? 0.8f : 0f);
            free = !still && (v.sqrMagnitude > 0.05f || Steep(transform.position) > 0.1f);
            lift = 0f;
            StepOff(feet, heading, 0.2f, 0f);
        }

        protected override void Left()
        {
            if (!free) { pace = 0f; Weigh(); }
        }

        protected override void Live(float dt)
        {
            age += dt;
            float speed = Ridden ? pace : v.magnitude;
            if (speed > 0.15f && (Ridden || free))
            {
                roll ??= Sfx.Loop("snow_roll", transform, 0f, 45f);
                roll.Volume = Mathf.Clamp01(speed * 0.28f + r * 0.15f);
                roll.Pitch = Mathf.Clamp(1.25f - r * 0.4f + speed * 0.03f, 0.6f, 1.6f);
            }
            else Hush();
            if (free && !SteppingOff) Tumble(dt);
        }

        // On its own: downhill, faster and faster, until something is in the way.
        void Tumble(float dt)
        {
            Vector3 p = transform.position, n = Island.Normal(p.x, p.z, Mathf.Max(0.5f, r));
            bool ground = p.y - r < Floor(p) + 0.05f;
            if (ground)
            {
                Vector3 down = new Vector3(n.x, 0f, n.z);
                v += down * (9.81f * 0.71f * n.y * dt);
                float drag = (OnSnow(p) ? 0.55f : 1.1f) + 0.02f * v.sqrMagnitude;
                v = Vector3.MoveTowards(v, Vector3.zero, drag * dt);
            }
            float speed = v.magnitude;
            if (speed > 14f) v *= 14f / speed;
            if (speed > 0.05f && Blocked(v / speed, speed * dt + 0.05f, out RaycastHit hit))
            {
                var other = hit.collider.GetComponentInParent<Snowball>();
                if (speed > 2.4f || other != null && speed > 1.5f) { Knock(hit.collider, hit.point, v); Burst(v); return; }
                v = Vector3.Reflect(v, Flat(hit.normal).normalized) * 0.25f;
            }
            if (Player.Exists && Player.Current.State != MoveState.Attached)
            {
                // It bowls people over, gently.
                Vector3 to = Player.Current.Position + Vector3.up * 0.7f - transform.position;
                if (to.sqrMagnitude < (r + 0.35f) * (r + 0.35f) && speed > 2f && Vector3.Dot(Flat(to), v) > 0f)
                {
                    Player.Current.Launch(v * 0.7f + Vector3.up * 4f);
                    Cam.Rig?.Shake(0.3f, 0.4f);
                    Burst(v);
                    return;
                }
            }
            Move(v * dt, dt, ground);
            if (!free) return;
            if (WaterSurface.TryGet(transform.position, out float level, out _) && transform.position.y < level)
            {
                Vector3 at = new Vector3(transform.position.x, level, transform.position.z);
                Fx.Play(FxKind.SplashBig, at, Vector3.up, 0.5f + r);
                Fx.Ripple(at, 1f + r, 1f);
                Sfx.Play("splash_big", at, 0.8f, Vary(), 60f);
                Weigh();
                Gone();
                return;
            }
            // It has come to rest: on a gentle place, or because grass or a fence hold it on a steeper one.
            still = ground && speed < 0.25f ? still + dt : 0f;
            if (ground && speed < 0.12f && Steep(p) < 0.12f || still > 0.7f) { v = Vector3.zero; still = 0f; free = false; Weigh(); }
        }

        void Move(Vector3 step, float dt, bool ground)
        {
            Vector3 p = transform.position + step;
            float ground0 = Floor(p), floor = ground0 + r, far = new Vector2(step.x, step.z).magnitude;
            if (Ridden)
            {
                // Two hands hold it: down a slope or a step it goes with the ground, it never drops.
                lift = 0f;
                p.y = Mathf.MoveTowards(p.y, floor, dt * 2.5f + far * 1.8f);
            }
            else
            {
                // How fast the ground itself falls away under a rolling ball. Only what the ball falls beyond that is a blow.
                float sink = Mathf.Clamp(ground0 - under, -1.3f * far, 0f) / Mathf.Max(dt, 1e-3f);
                lift -= 9.81f * dt;
                p.y += lift * dt;
                if (p.y <= floor + 0.01f)
                {
                    p.y = floor;
                    float blow = lift - sink;
                    lift = sink;
                    Land(blow);
                    if (gone) return;
                }
            }
            under = ground0;
            transform.position = p;
            if (far < 1e-5f) return;
            skin.rotation = Quaternion.AngleAxis(far / r * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, step).normalized) * skin.rotation;
            if (!ground) return;
            bool snow = OnSnow(p);
            bool was = r >= Large;
            Size(r + (snow ? 0.0175f / (r + 0.3f) : -0.012f) * far);
            if (r <= 0.12f) { Burst(step / Mathf.Max(dt, 1e-3f)); return; }
            if (!was && r >= Large)
            {
                Progress.Discover("snowball");
                Fx.Play(FxKind.Sparkle, p + Vector3.up * r, Vector3.up, 1.4f);
            }
            track += far;
            if (track < r * 0.35f) return;
            track = 0f;
            Vector3 foot = new Vector3(p.x, p.y - r, p.z);
            Fx.Trample(foot, Mathf.Max(0.25f, r * 0.75f), 1f, snow ? 1f : 0.2f);
            if (snow && far / Mathf.Max(dt, 1e-3f) > 2.5f) Fx.Play(FxKind.Snow, foot - step.normalized * r * 0.5f, Vector3.up - step.normalized, 0.4f + r * 0.5f);
        }

        void Land(float blow)
        {
            if (blow < -7f) { Burst(v); return; }
            if (blow < -2f) { Sfx.Play(Thud, transform.position, 0.5f, 0.7f, 40f); Fx.Play(FxKind.Snow, transform.position + Vector3.down * r, Vector3.up, 0.6f + r); }
        }

        static float Slope(Vector3 p, Vector3 d) => (Island.Height(p.x + d.x, p.z + d.z) - Island.Height(p.x - d.x * 0.3f, p.z - d.z * 0.3f)) / 1.3f;
        float Slope(Vector3 d) => Slope(transform.position, d);
        static float Steep(Vector3 p) { Vector3 n = Island.Normal(p.x, p.z); return Mathf.Sqrt(n.x * n.x + n.z * n.z); }

        bool Blocked(Vector3 d, float far, out RaycastHit hit)
        {
            Vector3 from = transform.position + Vector3.up * (r * 0.15f);
            Transform self = Player.Exists ? Player.Current.Root : null;
            if (!Physics.SphereCast(from, r * 0.8f, d, out hit, r * 0.15f + far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            return hit.normal.y < 0.6f && !Mine(hit.transform, self) && !Mine(hit.transform, transform);
        }

        void Burst(Vector3 way)
        {
            Vector3 p = transform.position;
            float far = Player.Exists ? (Player.Current.Position - p).magnitude : 50f;
            Fx.Play(FxKind.Snow, p, Vector3.up + way * 0.06f, 1.2f + r * 3f);
            Fx.Play(FxKind.Dust, p, Vector3.up, 0.6f + r * 1.5f, new Color(0.95f, 0.97f, 1f));
            Fx.Shake(p, 2f + r * 2f);
            Sfx.Play(Thud, p, Mathf.Clamp01(0.4f + r * 0.5f), Mathf.Lerp(1.2f, 0.6f, r), 70f);
            if (r > 0.4f && far < 25f) Cam.Rig?.Shake(Mathf.Clamp01(r * 0.35f) * (1f - far / 25f), 0.35f);
            Weigh();
            Gone();
        }

        // However the rolling ends, the biggest one is remembered, and at its biggest: on bare ground it melts away again.
        // In tenths, as it is told: the same ball is not a record twice.
        void Weigh(bool aloud = true)
        {
            float wide = Mathf.Round(widest * 20f) / 10f;
            if (widest >= Large && PersonalBest.Beat("snowball", wide)) news = wide;
            if (!aloud || news <= 0f) return;
            Hud.Screen?.Hint($"Your biggest snowball yet: {news:0.0} metres", 3.5f);
            news = 0f;
        }

        void Gone()
        {
            Hush();
            free = false;
            gone = true;
            s_All.Remove(this);
            if (hat != null) { var h = hat; hat = null; h.statue = false; h.free = true; h.transform.SetParent(null, true); Veil.Again(h.transform); }
            foreach (var b in s_All) if (b.hat == this) b.hat = null;
            Destroy(gameObject);
        }

        void Hush() { roll?.Dispose(); roll = null; }

        /// <summary>A snowman, if this ball is the smaller one.</summary>
        bool Stack(Snowball big)
        {
            if (big == this || big.free || big.statue || big.hat != null || big.r < 0.42f || r < big.r * 0.45f || r > big.r * 0.92f || r < 0.25f) return false;
            var rider = Rider;
            Vector3 feet = Behind();
            Vector3 look = Flat(rider.Position - big.transform.position).normalized;
            StepOff(feet, heading, 0.25f, 0f);
            big.hat = this;
            statue = true;
            free = false;
            v = Vector3.zero;
            transform.SetPositionAndRotation(big.transform.position + Vector3.up * (big.r * 0.88f + r * 0.82f), Quaternion.LookRotation(look, Vector3.up));
            Face();
            transform.SetParent(big.transform, true); // one snowman: whatever happens to it happens to both
            Veil.Again(transform);
            Fx.Play(FxKind.Snow, transform.position, Vector3.up, 1f);
            Fx.Play(FxKind.Hearts, transform.position + Vector3.up * r, Vector3.up, 0.8f);
            Sfx.Play(Thud, transform.position, 0.6f, 1.1f, 30f);
            Hud.Screen?.Caption("It looks like it knows something.", 3.5f);
            rider.Emote("cheer");
            return true;
        }

        void Face()
        {
            Bit("stone_dark", new Vector3(-0.32f, 0.28f, 0.9f), Vector3.one * 0.12f);
            Bit("stone_dark", new Vector3(0.32f, 0.28f, 0.9f), Vector3.one * 0.12f);
            Bit("fruit_red", new Vector3(0f, 0.04f, 1.12f), new Vector3(0.1f, 0.1f, 0.34f));
            for (int i = -2; i <= 2; i++) Bit("stone_dark", new Vector3(i * 0.15f, -0.34f + i * i * 0.035f, 0.93f), Vector3.one * 0.065f);
        }

        void Bit(string paint, Vector3 at, Vector3 size)
        {
            var t = ThingShapes.Draw("face", ThingShapes.Lump(0.05f, 4, 10), ThingShapes.Paint(paint), transform).transform;
            t.localPosition = at * r;
            t.localScale = size * r;
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            if (Ridden || velocity.magnitude < 3f) return;
            Fx.Play(FxKind.Snow, point, -velocity.normalized, 0.7f);
            if (!statue && hat == null && Steep(transform.position) > 0.1f) { free = true; v = Flat(velocity) * 0.1f; }
        }

        protected internal override void FellAsleep() => Hush();
        protected override void OnDisable() { Hush(); base.OnDisable(); }
        void OnDestroy() => s_All.Remove(this);
        protected internal override void StartOver() { free = true; base.StartOver(); Gone(); } // not put down, so that a new journey does not begin with an old record
    }
}
