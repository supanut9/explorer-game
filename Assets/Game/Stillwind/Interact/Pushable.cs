using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Crates, barrels, buckets, sacks, pumpkins, coconuts: walk into them and they slide or roll, use them and they get
    /// a proper shove. They float, knock on doors, and settle back to sleep. On a cart or wheelbarrow this makes a Barrow.
    /// It brings its own simple collision shape and Rigidbody; the model must not be static.</summary>
    [DisallowMultipleComponent]
    public sealed class Pushable : Thing
    {
        enum Shape { Box, Ball, Drum }

        [Tooltip("Kilograms. 0: worked out from size and name.")] public float mass;

        static PhysicsMaterial s_Slides, s_Rolls;
        Rigidbody body;
        Collider solid;
        Homing home;
        Shape shape;
        Vector3 middle, size;      // in the axes of the model
        string knock, prompt = "Push";
        float quick = 2.4f, lift = 2f, went, quiet, splash, scale = 1f, pitch = 1f, pushed = -1000f;
        bool wet, bucket, sack, holds;
        int kicks, rattles;
        float rattleAt;
        static float s_SpillAt;
        Action shove;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_SpillAt = 0f;

        public override string Prompt => prompt;
        public override float Range => 1.15f + 0.4f * Mathf.Max(size.x, size.z) * scale;
        public override Vector3 Focus => transform.TransformPoint(middle) + Vector3.up * (size.y * 0.5f * scale + 0.1f);
        public override bool Available => base.Available && body != null;
        protected internal override float WakeRadius => 34f;
        // What was sent rolling down a road rolls to its end, however far away that is.
        protected internal override bool Busy => body != null && !body.isKinematic && !body.IsSleeping() && Time.time - pushed < 60f;

        void Start()
        {
            if (Called("cart") || Called("barrow"))
            {
                if (GetComponent<Barrow>() == null) gameObject.AddComponent<Barrow>();
                enabled = false;
                return;
            }
            bucket = Called("bucket");
            bool pumpkin = Called("pumpkin"), nut = Called("coconut") || Called("ball") || Called("melon");
            sack = Called("sack");
            shape = pumpkin || nut ? Shape.Ball : bucket || Called("barrel") ? Shape.Drum : Shape.Box;
            prompt = shape == Shape.Ball ? "Roll it" : bucket ? "Kick the bucket" : sack ? "Push the sack" : Called("barrel") ? "Push the barrel" : Called("crate") ? "Push the crate" : "Push";
            knock = shape == Shape.Ball ? "fruit_drop" : sack ? "land_soft" : "foot_wood";
            pitch = nut ? 0.85f : pumpkin ? 0.7f : bucket ? 1.15f : 0.68f;
            quick = shape == Shape.Ball ? 3.4f : bucket ? 3f : sack ? 1.5f : 2f;
            lift = sack ? 0.7f : bucket ? 1.5f : 2f;

            if (!Measure(transform, transform, out Bounds box)) box = new Bounds(Vector3.up * 0.25f, Vector3.one * 0.5f);
            middle = box.center;
            size = box.size;
            scale = transform.lossyScale.y;
            foreach (var c in GetComponentsInChildren<Collider>(true)) { c.enabled = false; Destroy(c); }
            Shapes();
            float litres = size.x * size.y * size.z * scale * scale * scale * 1000f;
            if (!TryGetComponent(out body)) body = gameObject.AddComponent<Rigidbody>();
            // From 60 kg on the explorer is stopped by it and can stand on it; lighter things are kicked aside.
            bool stout = shape == Shape.Box || shape == Shape.Drum && !bucket;
            holds = stout && !sack;
            body.mass = mass > 0f ? mass : stout ? 64f : Mathf.Clamp(litres * 0.12f, 0.6f, 22f);
            body.linearDamping = 0.05f;
            body.angularDamping = shape == Shape.Ball ? 0.5f : 0.35f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            home.Remember(transform);
            Rest();
        }

        void Shapes()
        {
            if (s_Slides == null) s_Slides = new PhysicsMaterial("Slides") { dynamicFriction = 0.42f, staticFriction = 0.5f, bounciness = 0.05f };
            if (s_Rolls == null) s_Rolls = new PhysicsMaterial("Rolls") { dynamicFriction = 0.7f, staticFriction = 0.7f, bounciness = 0.22f };
            float round = (size.x + size.z) * 0.25f;
            if (shape == Shape.Ball)
            {
                var c = gameObject.AddComponent<SphereCollider>();
                c.center = middle;
                c.radius = Mathf.Lerp(round, size.y * 0.5f, 0.5f);
                solid = c;
            }
            else if (shape == Shape.Drum)
            {
                // A new collider takes the visible mesh by itself and would work out a hull of all its triangles, only to be given another one.
                var look = GetComponent<MeshFilter>();
                Mesh seen = look != null ? look.sharedMesh : null;
                if (look != null) look.sharedMesh = null;
                var c = gameObject.AddComponent<MeshCollider>();
                if (look != null) look.sharedMesh = seen;
                c.convex = true;
                // The handle of a bucket is thin air as far as the ground is concerned.
                c.sharedMesh = ThingShapes.Drum(round * (bucket ? 0.92f : 0.98f), size.y * (bucket ? 0.68f : 1f), new Vector3(middle.x, bucket ? middle.y - size.y * 0.16f : middle.y, middle.z));
                solid = c;
            }
            else
            {
                var c = gameObject.AddComponent<BoxCollider>();
                c.center = middle;
                c.size = size * 0.97f;
                solid = c;
            }
            solid.sharedMaterial = shape == Shape.Box ? s_Slides : s_Rolls;
        }

        void Rest()
        {
            if (body == null) return;
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.Sleep(); }
        }

        // Far away it is only a picture. It comes back asleep, exactly as it was left.
        protected internal override void FellAsleep() { if (body != null) { Rest(); body.isKinematic = true; } }
        protected internal override void Dream() { if (body != null && home.Due(transform.position)) home.Return(transform); }
        protected internal override void WokeUp()
        {
            if (body == null) return;
            body.isKinematic = false;
            Rest();
        }

        protected internal override void StartOver() { if (body != null) { home.Return(transform); Rest(); } }

        public override void Interact(IPlayer player)
        {
            Touch(player, solid.ClosestPoint(player.Position + Vector3.up), shove ??= Shove);
        }

        void Shove()
        {
            if (!Player.Exists || body.isKinematic) return;
            var p = Player.Current;
            Vector3 d = (Flat(transform.TransformPoint(middle) - p.Position).normalized + p.Forward).normalized;
            if (d.sqrMagnitude < 0.1f) d = p.Forward;
            Go(d * (quick * 1.5f) + Vector3.up * (bucket ? 2.6f : shape == Shape.Ball ? 0.8f : 0.4f), shape == Shape.Box ? 0.25f : bucket ? 3f : 2.6f);
            Sound(0.7f);
            Vector3 top = transform.TransformPoint(middle) + Vector3.up * (size.y * 0.5f * scale + 0.1f);
            if (sack) Fx.Play(FxKind.Dust, top, Vector3.up, 0.8f, s_Flour);
            if (holds) { rattles = 2; rattleAt = Time.time + 0.16f; Spill(top, d); }
            if (!bucket) return;
            string say = ++kicks switch { 1 => "Not like that.", 4 => "All right. A little like that.", 10 => "It's a sport now.", _ => null };
            if (say != null) Hud.Screen?.Caption(say, 2.5f);
        }

        static readonly Color s_Flour = new Color(0.96f, 0.93f, 0.86f);

        // Now and then there is still something good inside.
        static void Spill(Vector3 top, Vector3 way)
        {
            if (Time.time < s_SpillAt || UnityEngine.Random.value > 0.2f) return;
            s_SpillAt = Time.time + 75f;
            bool apple = UnityEngine.Random.value < 0.7f;
            Food.Make(apple ? Food.Kind.Apple : Food.Kind.Bread, top, Vector3.up * 2.4f + Vector3.Cross(Vector3.up, way) * 0.9f);
            Sfx.Play("fruit_drop", top, 0.5f, 1.2f, 20f);
            Hud.Screen?.Caption(apple ? "One left at the bottom." : "Somebody's lunch.", 2.8f);
        }

        // Whatever is in there moves a moment later than the crate does.
        void Rattle()
        {
            rattles--;
            rattleAt = Time.time + UnityEngine.Random.Range(0.08f, 0.15f);
            Sfx.Play("foot_wood", transform.TransformPoint(middle), 0.16f, 1.75f * Vary(0.12f), 16f);
        }

        // spin: how much of the push goes into tipping it over the far edge.
        void Go(Vector3 v, float spin)
        {
            body.WakeUp();
            body.AddForce(v, ForceMode.VelocityChange);
            body.AddTorque(Vector3.Cross(Vector3.up, Flat(v).normalized) * spin, ForceMode.VelocityChange);
            home.Moved();
            pushed = Time.time;
        }

        void Sound(float loud)
        {
            Vector3 p = transform.TransformPoint(middle);
            Sfx.Play(knock, p, loud, pitch * Vary(0.08f), 26f);
            if (shape != Shape.Ball && loud > 0.45f) Sfx.Play("wood_creak", p, loud * 0.35f, 1.2f * Vary(), 18f);
        }

        protected override void Tick(float dt)
        {
            if (body == null || body.isKinematic) return;
            quiet -= dt;
            if (rattles > 0 && Time.time > rattleAt) Rattle();
            Lean(dt);
            Float(dt);
            if (body.IsSleeping())
            {
                if (home.Due(transform.position)) { home.Return(transform); Rest(); }
                return;
            }
            Vector3 v = body.linearVelocity;
            float speed = Flat(v).magnitude;
            if (speed > 0.15f) home.Moved();
            if (wet || Mathf.Abs(v.y) > 1.5f) return;
            went += speed * dt;
            if (went < (shape == Shape.Box ? 0.5f : 0.8f)) return;
            went = 0f;
            Vector3 low = new Vector3(transform.position.x, solid.bounds.min.y, transform.position.z);
            Sfx.Play(knock, low, Mathf.Clamp01(0.10f + speed * 0.06f), pitch * Vary(0.15f), 16f);
            if (speed > 1.2f) Fx.Play(FxKind.Dust, low, Vector3.up, 0.3f);
            Fx.Trample(low, Mathf.Clamp(size.x * 0.5f * scale, 0.15f, 0.5f), 0.7f);
        }

        // The explorer's own body does the pushing: walk against it and it goes.
        void Lean(float dt)
        {
            if (!Player.Exists) return;
            var p = Player.Current;
            if (p.State == MoveState.Attached || p.MoveInput.sqrMagnitude < 0.05f) return;
            Vector3 feet = p.Position;
            if ((feet - transform.position).sqrMagnitude > 9f) return;
            Bounds b = solid.bounds;
            if (feet.y > b.max.y - 0.08f || feet.y + 1.5f < b.min.y) return; // standing on it, or it is overhead
            Vector3 chest = new Vector3(feet.x, Mathf.Clamp(feet.y + 0.5f, b.min.y, b.max.y), feet.z);
            Vector3 to = Flat(solid.ClosestPoint(chest) - chest);
            float d = to.magnitude;
            if (d > 0.46f) return;
            Vector3 way = d > 0.02f ? to / d : Flat(b.center - chest).normalized;
            float push = Vector3.Dot(p.MoveInput, way);
            if (push < 0.25f) return;
            // Mostly where the person goes, a little where the thing would rather go: corners slide off instead of sticking.
            way = (way + Flat(p.MoveInput).normalized).normalized;
            float now = Vector3.Dot(body.linearVelocity, way), missing = push * quick - now;
            if (missing <= 0f) return;
            body.AddForce(way * Mathf.Min(missing, 15f * dt), ForceMode.VelocityChange);
            home.Moved();
            pushed = Time.time;
        }

        void Float(float dt)
        {
            Bounds b = solid.bounds;
            Vector3 p = b.center;
            float deep = WaterSurface.TryGet(p, out float level, out var water) ? level - b.min.y : 0f;
            if (deep <= 0.02f) { wet = false; return; }
            if (body.IsSleeping())
            {
                if (deep < 0.12f || lift < 1f) return; // standing in a puddle, or lying on the bottom
                body.WakeUp();
            }
            Vector3 v = body.linearVelocity;
            if (!wet)
            {
                wet = true;
                if (v.y < -0.8f && Time.time > splash)
                {
                    splash = Time.time + 0.7f;
                    Vector3 top = new Vector3(p.x, level, p.z);
                    bool big = size.x * scale > 0.45f && v.y < -2.5f;
                    Sfx.Play(big ? "splash_big" : "splash_small", top, Mathf.Clamp01(-v.y * 0.16f), Vary(0.08f), 40f);
                    Fx.Play(big ? FxKind.SplashBig : FxKind.Splash, top, Vector3.up, 0.6f);
                    Fx.Ripple(top, 0.6f + size.x * scale, 0.8f);
                }
            }
            float under = Mathf.Clamp01(deep / Mathf.Max(0.05f, b.size.y));
            v += Vector3.up * (9.81f * lift * under * dt);
            v *= Mathf.Exp(-dt * 2.2f * under);
            v += Wind.Direction * (Wind.Strength * 0.1f * dt);
            // A river takes along whatever floats.
            if (water == WaterKind.River && lift >= 1f && Island.Ready && Island.RiverAt(p.x, p.z, out _, out Vector3 flow, out _)) v += Flat(flow * 0.9f - v) * (1f - Mathf.Exp(-dt * 0.9f * under));
            body.linearVelocity = v;
            body.angularVelocity *= Mathf.Exp(-dt * 1.8f * under);
        }

        void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (speed < 1f || quiet > 0f || c.contactCount == 0) return;
            quiet = 0.12f;
            Vector3 at = c.GetContact(0).point;
            Sfx.Play(knock, at, Mathf.Clamp01(speed * 0.16f), pitch * Vary(0.1f), 30f);
            if (holds && speed > 2f && rattles == 0) { rattles = 1; rattleAt = Time.time + 0.09f; }
            if (speed > 2.6f) { Knock(c.collider, at, -c.relativeVelocity * 0.7f); Fx.Play(FxKind.Dust, at, Vector3.up, 0.45f); }
        }

        /// <summary>Snowballs, skipping stones and the boat push it too.</summary>
        public override void Bump(Vector3 point, Vector3 velocity)
        {
            if (body == null || body.isKinematic) return;
            Vector3 v = Vector3.ClampMagnitude(velocity * 0.45f, 5f);
            Go(v + Vector3.up * (v.magnitude * 0.25f), v.magnitude);
            Sound(Mathf.Clamp01(velocity.magnitude * 0.1f));
        }

        // A small shiver, too small to move it from its place.
        protected override void Greet() { if (body != null && !body.isKinematic) Sfx.Play(knock, transform.position, 0.06f, pitch * 1.3f, 8f); }
    }
}
