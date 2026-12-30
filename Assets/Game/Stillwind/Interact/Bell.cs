using UnityEngine;

namespace Stillwind
{
    /// <summary>Anything bronze that hangs: a push makes it swing, and it sings each time it passes the middle, softer and
    /// softer. A buoy bell also floats, leans with the waves and rings itself awake now and then.</summary>
    [DisallowMultipleComponent]
    public sealed class Bell : Thing
    {
        public enum Kind { Auto, Small, Buoy }
        [Tooltip("Auto: a buoy when the model's name says so.")] public Kind kind = Kind.Auto;

        Part swing;
        Vector2 x, v;              // radians: x to the right, y to the front
        Vector3 focus, home;
        Quaternion rest;
        Breeze wind;
        Sway bob, pitch, roll;
        float quiet, was, reach = 1f;
        bool buoy;
        System.Action push;

        public override string Prompt => "Ring the bell";
        public override float Range => buoy ? 3.6f : 1.9f; // a swimmer is quickly past it
        public override Vector3 Focus => transform.TransformPoint(focus);
        protected internal override float WakeRadius => buoy ? 130f : 45f;
        string Sound => buoy ? "buoy_bell" : "bell_small";

        void Start()
        {
            buoy = kind == Kind.Buoy || kind == Kind.Auto && Called("buoy");
            home = transform.position;
            rest = transform.rotation;
            Transform t = null;
            foreach (var n in new[] { "bell", "bell_body", "bell_swing", "swing", "clapper" })
            {
                t = Named(this, n, false);
                if (t != null && t != transform) break;
                t = null;
            }
            bool any = Measure(transform, transform, out Bounds box);
            // Without a moving part the whole thing swings, but only when it hangs from its own origin.
            if (t == null && !(any && box.center.y < -0.02f)) reach = 0.06f;
            if (buoy) { Airy(t); Bodied(transform); }
            else Bodied(t != null ? t : transform); // the bell itself stays solid, so that stones can hit it
            if (t != null) swing = new Part(transform, t);
            else if (!buoy)
            {
                var holder = Point("swing", transform.parent);
                holder.SetPositionAndRotation(transform.position, transform.rotation);
                transform.SetParent(holder, true);
                swing = new Part(holder, transform);
            }
            if (Measure(t != null ? t : transform, transform, out box)) focus = box.center;
            if (transform.TransformPoint(focus).y > home.y + 1.9f) focus.y = 1.6f;
        }

        public override void Interact(IPlayer player) => Touch(player, Focus, push ??= Push);

        void Push()
        {
            Vector3 way = Player.Exists ? Flat(Focus - Player.Current.Position) : transform.forward;
            Hit(way.normalized * 3.2f);
            Ring(0.9f);
        }

        void Hit(Vector3 world)
        {
            Vector3 l = Quaternion.Inverse(rest) * world;
            v += new Vector2(l.x, l.z);
            v = Vector2.ClampMagnitude(v, 5.5f);
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            Hit(velocity * 0.5f);
            if (buoy) { pitch.V += velocity.z * 0.08f; roll.V -= velocity.x * 0.08f; }
            Ring(Mathf.Clamp01(0.25f + velocity.magnitude * 0.09f));
        }

        void Ring(float loud)
        {
            if (Time.time < quiet || loud < 0.03f) return;
            quiet = Time.time + 0.16f;
            Sfx.Play(Sound, transform.TransformPoint(focus), loud, 0.99f + loud * 0.02f, buoy ? 110f : 60f);
            if (buoy && loud > 0.4f && WaterSurface.TryGet(transform.position, out float level, out _))
                Fx.Ripple(new Vector3(transform.position.x, level, transform.position.z), 1.2f, 0.5f);
        }

        protected override void Tick(float dt)
        {
            wind.Step(home, dt);
            Vector2 lean = Vector2.zero;
            if (buoy) lean = Float(dt);
            Vector3 w = Quaternion.Inverse(rest) * Wind.Direction * (wind.Now * wind.Now * (buoy ? 0.6f : 1.3f) * Mathf.PerlinNoise(Time.time * 0.8f, home.x));
            float stiff = buoy ? 16f : 27f, damp = buoy ? 0.5f : 0.42f;
            v += (new Vector2(w.x, w.z) - (x - lean) * stiff - v * damp) * dt;
            x += v * dt;
            x = Vector2.ClampMagnitude(x, 0.95f);
            if (swing.Exists) swing.Turn(Quaternion.Euler(-x.y * reach * Mathf.Rad2Deg, 0f, x.x * reach * Mathf.Rad2Deg));

            // Moving away from the middle after moving toward it: that was the middle.
            float now = Vector2.Dot(x, v);
            if (was < 0f && now >= 0f && v.sqrMagnitude > 0.16f) Ring(Mathf.Clamp01((v.magnitude - 0.35f) * 0.27f));
            was = now;
        }

        Vector2 Float(float dt)
        {
            Vector3 p = transform.position;
            if (!WaterSurface.TryGet(home, out float here, out _)) return Vector2.zero;
            WaterSurface.TryGet(home + Vector3.right * 0.9f, out float east, out _);
            WaterSurface.TryGet(home + Vector3.forward * 0.9f, out float north, out _);
            float sea = here;
            bob.Step(dt, 14f, 2.4f, (sea - home.y) * 14f);
            pitch.Step(dt, 9f, 1.1f, (north - here) / 0.9f * 9f);
            roll.Step(dt, 9f, 1.1f, (here - east) / 0.9f * 9f);
            float px = Mathf.Clamp(pitch.X, -0.45f, 0.45f), rz = Mathf.Clamp(roll.X, -0.45f, 0.45f);
            transform.SetPositionAndRotation(new Vector3(home.x, home.y + bob.X, home.z), Quaternion.Euler(-px * Mathf.Rad2Deg, 0f, -rz * Mathf.Rad2Deg) * rest);
            Vector3 l = Quaternion.Inverse(rest) * new Vector3(rz, 0f, px);
            return new Vector2(-l.x, -l.z) * 1.4f; // the bell hangs straight while its frame leans
        }

        protected override void Greet() { if (v.sqrMagnitude < 0.2f) Hit((Player.Exists ? Flat(Focus - Player.Current.Position).normalized : Vector3.forward) * 0.33f); }
        protected internal override void StartOver() { x = v = Vector2.zero; }
    }
}
