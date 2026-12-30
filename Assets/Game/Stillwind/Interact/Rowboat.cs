using UnityEngine;

namespace Stillwind
{
    /// <summary>The little boat at the harbour. Push a direction and the explorer rows there: both oars for straight on, one for a
    /// gentle turn, one against the other to spin. It glides, bobs, bumps softly and never strands anybody.
    /// Origin at the waterline, bow toward +Z, children oar_l and oar_r with their pivots in the oarlocks.</summary>
    [DisallowMultipleComponent]
    public sealed class Rowboat : Mount
    {
        const float Near = 480f, World = 520f; // metres from the middle of the island where the sea turns you round
        const float Sunk = 0.12f; // metres it sits deeper than the origin of the model, or a wave that drops away shows the bare keel

        [Tooltip("Rowers sit with their back to the bow. Tick this to face the way you go and push the oars instead.")] public bool faceBow;
        [Tooltip("Where the rower sits, in the axes of the model. Zero: worked out from the oarlocks.")] public Vector3 bench;

        struct Oar
        {
            public Part part;
            public Transform grip;
            public Vector3 pivot, rest;          // model space: the oarlock, and the way from it to the blade
            public float side, inside, outside;  // -1 left, 1 right, and the metres of oar on either side of the lock
            public float wish, power;            // -1 backing water .. 1 pulling
            public float sweep, dip;             // radians: toward the bow, and into the water
        }

        readonly Vector3[] ring = new Vector3[6];
        readonly Collider[] touching = new Collider[12];
        Oar left, right;
        BoxCollider hull;
        Vector3 half = new Vector3(0.62f, 0.3f, 1.55f), v, home, park;
        float yaw, spin, homeYaw, phase, drive, use, wake, rowed, knockAgain, strokes, away, told;
        Sway rise, pitch, roll;
        bool built;

        public override string Prompt => "Row the boat";
        public override float Range => 2.7f;
        public override Vector3 Focus => transform.TransformPoint(bench) + Vector3.up * 0.25f;
        protected internal override float WakeRadius => 90f;
        protected internal override bool Busy => base.Busy || away > 0f;

        void Start()
        {
            var body = GetComponent<Rigidbody>();
            if (body == null) body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true; // it moves by its own rules, but moving colliders are cheaper with a body

            var mesh = GetComponent<MeshFilter>();
            if (mesh != null && mesh.sharedMesh != null) half = mesh.sharedMesh.bounds.extents;
            half = new Vector3(Mathf.Clamp(half.x, 0.4f, 1.2f), 0.3f, Mathf.Clamp(half.z, 0.9f, 2.6f));
            if (GetComponentInChildren<Collider>(true) == null)
            {
                var side = gameObject.AddComponent<BoxCollider>();
                side.center = new Vector3(0f, 0.1f, 0f);
                side.size = new Vector3(half.x * 1.8f, 0.55f, half.z * 1.85f);
            }
            var g = new GameObject("hull");
            g.transform.SetParent(transform, false);
            hull = g.AddComponent<BoxCollider>();
            hull.isTrigger = true; // only used to measure how far the boat pushes into things
            hull.center = new Vector3(0f, 0.12f, 0f);
            hull.size = new Vector3(half.x * 1.7f, 0.5f, half.z * 1.8f);

            left = Find("oar_l", -1f);
            right = Find("oar_r", 1f);
            if (bench == Vector3.zero)
            {
                float z = left.part.Exists ? left.pivot.z : -0.26f, y = left.part.Exists ? left.pivot.y - 0.325f : 0.195f;
                // Far enough from the oarlocks that the grips pass in front of the chest.
                bench = new Vector3(0f, y, z + (faceBow ? -0.31f : 0.31f));
                Vector3 from = transform.TransformPoint(bench + Vector3.up * 0.7f);
                foreach (var h in Physics.RaycastAll(from, Vector3.down, 1.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    float high = transform.InverseTransformPoint(h.point).y;
                    if (Mine(h.transform, transform) && high > y - 0.22f && high < y + 0.22f) bench.y = high;
                }
            }
            home = park = transform.position;
            yaw = homeYaw = transform.eulerAngles.y;
            if (WaterSurface.TryGet(home, out float level, out _)) rise.X = level;
            else if (Island.Ready) { Beached(); return; }
            else rise.X = home.y;
            built = true;
        }

        // Pulled up on the sand: it goes nowhere today, but it is a fine place to sit.
        void Beached()
        {
            hull.enabled = false;
            var seat = gameObject.AddComponent<Seat>();
            seat.places = new[] { new Vector4(bench.x, bench.y, bench.z, 0f) };
            enabled = false;
        }

        Oar Find(string name, float side)
        {
            var o = new Oar { side = side, part = new Part(this, name), sweep = 0f, dip = 0f, rest = new Vector3(side, -0.2f, 0f).normalized, inside = 0.6f, outside = 1.4f };
            if (!o.part.Exists) return o;
            o.pivot = transform.InverseTransformPoint(o.part.T.position);
            if (Measure(o.part.T, transform, out Bounds b))
            {
                // An oar is a rod through its lock, and the longer end is the one with the blade.
                Vector3 c = b.center - o.pivot;
                if (c.sqrMagnitude > 1e-4f) o.rest = c.normalized;
                float along = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(o.rest.x), Mathf.Abs(o.rest.y), Mathf.Abs(o.rest.z)));
                o.outside = Mathf.Max(0.8f, along + c.magnitude);
                o.inside = Mathf.Clamp(along - c.magnitude, 0.35f, 0.9f);
            }
            o.grip = Point("grip", o.part.T);
            o.grip.position = transform.TransformPoint(o.pivot - o.rest * (o.inside - 0.07f));
            return o;
        }

        public override void Interact(IPlayer player)
        {
            if (!built) return;
            // The right hand takes the oar on the rower's own right, which is the left one when sitting backward.
            Transform r = faceBow ? right.grip : left.grip, l = faceBow ? left.grip : right.grip;
            Quaternion facing = transform.rotation * Quaternion.Euler(0f, faceBow ? 0f : 180f, 0f);
            Vector3 from = transform.InverseTransformPoint(player.Position);
            TakeHold(player, PlayerPose.Row, transform, transform.TransformPoint(bench), facing, r, l);
            roll.V += Mathf.Clamp(from.x, -1f, 1f) * 0.9f; // stepping in tips it toward you
            rise.V -= 0.5f;
            phase = 0f;
            strokes = 0f;
            Sfx.Play("wood_creak", transform.position, 0.7f, 0.9f, 24f);
            Sfx.Play("splash_small", transform.position, 0.4f, Vary(), 24f);
            Fx.Ripple(Flatten(transform.position), 1.6f, 0.6f);
            Frame(8.2f, 2.5f, 56f);
            Hint("[Move] row   [Sprint] row faster", 5f);
        }

        Vector3 Flatten(Vector3 p) => new Vector3(p.x, rise.X, p.z);

        protected override void Ride(float dt)
        {
            if (WantsOff) { Ashore(); return; }
            Vector3 wish = Rider.MoveInput;
            float push = Mathf.Clamp01(wish.magnitude);
            left.wish = right.wish = 0f;
            if (push < 0.12f) return;
            float off = Mathf.DeltaAngle(yaw + spin * Mathf.Rad2Deg * 0.45f, Yaw(wish)); // aims a little ahead, so it stops turning in time
            float inner = Mathf.Clamp(1f - Mathf.Max(0f, Mathf.Abs(off) - 4f) / 34f, -1f, 1f);
            left.wish = push * (off >= 0f ? 1f : inner);
            right.wish = push * (off >= 0f ? inner : 1f);
        }

        protected override void Live(float dt)
        {
            if (!built) return;
            if (!Ridden) left.wish = right.wish = 0f;
            Row(dt);
            Drift(dt);
            Vector3 p = transform.position + v * dt;
            Keep(ref p, dt);
            Bob(ref p, dt);
            yaw += spin * Mathf.Rad2Deg * dt;
            transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-pitch.X * Mathf.Rad2Deg, 0f, roll.X * Mathf.Rad2Deg));
            Wake(dt);
            if (Ridden) Watch(dt); else GoHome(dt);
        }

        // ---------------------------------------------------------------- oars
        void Row(float dt)
        {
            bool hard = Ridden && Rider.Hurries;
            left.power = Mathf.MoveTowards(left.power, left.wish, dt * 4f);
            right.power = Mathf.MoveTowards(right.power, right.wish, dt * 4f);
            float most = Mathf.Max(Mathf.Abs(left.power), Mathf.Abs(right.power));
            use = Mathf.MoveTowards(use, Ridden ? 1f : 0f, dt * 2f);
            drive = 0f;
            float before = phase;
            if (most > 0.02f)
            {
                phase += dt * (hard ? 0.86f : 0.66f) * (0.45f + 0.55f * most);
                if (phase >= 1f) phase -= 1f;
                if (phase < 0.44f) drive = Mathf.Sin(phase / 0.44f * Mathf.PI);
                if (before > phase || before == 0f) Catch(most);
                if (before < 0.44f && phase >= 0.44f) Drip();
            }
            else phase = 0f; // the next stroke starts with a pull, at once

            Vector3 bow = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float ahead = Vector3.Dot(v, bow), strong = hard ? 2.9f : 2.1f;
            float l = Pull(left, ahead) * strong, r = Pull(right, ahead) * strong;
            v += bow * ((l + r) * dt);
            spin += (l - r) * 0.55f * dt;
            pitch.V += (l + r) * 0.035f * dt * 10f;
            Pose(ref left, dt);
            Pose(ref right, dt);
        }

        // A blade only bites when it moves faster than the water.
        float Pull(in Oar o, float ahead) => o.power * drive * Mathf.Clamp01(1f - ahead * Mathf.Sign(o.power) / 6f);

        void Pose(ref Oar o, float dt)
        {
            if (!o.part.Exists) return;
            float much = Mathf.Abs(o.power), sin = Mathf.Max(0f, o.pivot.y - Sunk);
            float wet = Mathf.Asin(Mathf.Clamp((sin + 0.13f) / o.outside, 0f, 0.8f)), dry = Mathf.Asin(Mathf.Clamp((sin - 0.16f) / o.outside, -0.3f, 0.7f));
            // Pull with the blade under water, swing back with it in the air.
            float t = phase < 0.44f ? Ease(phase / 0.44f) : 1f - Ease((phase - 0.44f) / 0.56f);
            float sweep = Mathf.Lerp(0.42f, -0.40f, t) * Mathf.Sign(o.power), dip = phase < 0.44f ? wet : Mathf.Lerp(wet, dry, Mathf.Sin((phase - 0.44f) / 0.56f * Mathf.PI));
            float k = Mathf.Clamp01(much * 1.6f), quick = 1f - Mathf.Exp(-dt * 14f);
            o.sweep += (Mathf.Lerp(-0.12f, sweep, k) - o.sweep) * quick;
            o.dip += (Mathf.Lerp(dry * 0.75f + 0.04f, dip, k) - o.dip) * quick;
            float c = Mathf.Cos(o.dip);
            var way = new Vector3(o.side * c * Mathf.Cos(o.sweep), -Mathf.Sin(o.dip), c * Mathf.Sin(o.sweep));
            o.part.Turn(Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(o.rest, way), Ease(use)));
        }

        Vector3 Blade(in Oar o) => o.part.Exists ? transform.TransformPoint(o.pivot + new Vector3(o.side * Mathf.Cos(o.sweep), 0f, Mathf.Sin(o.sweep)) * (o.outside * 0.88f)) : transform.position + transform.right * (o.side * 1.6f);

        void Catch(float most)
        {
            Catch(left);
            Catch(right);
            Sfx.Play("oar", transform.position + Vector3.up * 0.2f, 0.35f + 0.35f * most, Vary(), 34f);
            if (Random.value < 0.3f) Sfx.Play("wood_creak", transform.position, 0.18f, 1.25f, 16f);
            if (++strokes == 4f) Progress.Discover("boat");
        }

        void Catch(in Oar o)
        {
            if (Mathf.Abs(o.power) < 0.15f) return;
            Vector3 p = Flatten(Blade(o));
            Fx.Ripple(p, 0.55f, 0.75f);
            Fx.Play(FxKind.Splash, p, Vector3.up, 0.32f);
        }

        void Drip()
        {
            if (Mathf.Abs(left.power) > 0.15f) Fx.Ripple(Flatten(Blade(left)), 0.35f, 0.35f);
            if (Mathf.Abs(right.power) > 0.15f) Fx.Ripple(Flatten(Blade(right)), 0.35f, 0.35f);
        }

        // ---------------------------------------------------------------- water
        void Drift(float dt)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 bow = turn * Vector3.forward, side = turn * Vector3.right;
            float f = Vector3.Dot(v, bow), s = Vector3.Dot(v, side);
            // A keel: it slides ahead easily and sideways hardly at all.
            f -= (0.10f + 0.075f * Mathf.Abs(f)) * f * dt;
            s *= Mathf.Exp(-dt * 2.4f);
            v = bow * f + side * s;
            spin *= Mathf.Exp(-dt * (Mathf.Abs(left.wish) + Mathf.Abs(right.wish) > 0.1f ? 0.95f : 1.5f));
            if (Ridden) v += Wind.Direction * (Wind.Strength * 0.035f * dt);
            else
            {
                // Left alone it stays about where it was left.
                Vector3 back = Flat(park - transform.position);
                v += back * (0.22f * dt);
                v *= Mathf.Exp(-dt * 0.7f);
                if (park == home) spin += Mathf.DeltaAngle(yaw, homeYaw) * Mathf.Deg2Rad * 0.25f * dt;
            }
            float r = Flat(transform.position).magnitude;
            if (r <= Near) return;
            Vector3 inward = -Flat(transform.position) / r;
            v += inward * ((r - Near) / (World - Near) * 3.2f * dt);
            if (r > World - 4f) { float outward = -Vector3.Dot(v, inward); if (outward > 0f) v += inward * outward; }
            if (Ridden && Time.time > told) { told = Time.time + 25f; Hud.Screen?.Caption("The sea is too strong out here. Back we go.", 4f); }
        }

        // Shallow water and solid things push back. It can always leave toward deeper water, however it got there.
        void Keep(ref Vector3 p, float dt)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            ring[0] = new Vector3(0f, 0f, half.z);
            ring[1] = new Vector3(0f, 0f, -half.z);
            ring[2] = new Vector3(half.x, 0f, half.z * 0.5f);
            ring[3] = new Vector3(-half.x, 0f, half.z * 0.5f);
            ring[4] = new Vector3(half.x, 0f, -half.z * 0.5f);
            ring[5] = new Vector3(-half.x, 0f, -half.z * 0.5f);
            Vector3 now = transform.position;
            for (int i = 0; i < ring.Length; i++)
            {
                Vector3 arm = turn * ring[i], q = p + arm;
                float deep = Deep(q);
                if (deep > 0.3f) continue;
                Vector3 n = -arm.normalized;
                float into = -Vector3.Dot(v, n);
                if (into > 0f && deep < Deep(now + arm) + 1e-4f)
                {
                    v += n * into;
                    if (into > 0.7f) Bumped(q, into, "foot_sand");
                }
                p += n * (Mathf.Min(0.3f - deep, 0.4f) * 0.8f * dt);
            }
            if (v.sqrMagnitude < 0.0004f && !Ridden) return;
            int hits = Physics.OverlapBoxNonAlloc(p + turn * hull.center, hull.size * 0.5f, touching, turn, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Transform self = Player.Exists ? Player.Current.Root : null;
            for (int i = 0; i < hits; i++)
            {
                Collider c = touching[i];
                if (c == null || Mine(c.transform, transform) || Mine(c.transform, self)) continue;
                if (!Physics.ComputePenetration(hull, p, turn, c, c.transform.position, c.transform.rotation, out Vector3 way, out float far)) continue;
                if (Mathf.Abs(way.y) > 0.7f) continue; // that was the sea floor
                Vector3 n = Flat(way).normalized;
                p += n * Mathf.Min(far, 0.5f);
                float into = -Vector3.Dot(v, n);
                if (into <= 0f) continue;
                Vector3 at = p - n * half.x;
                Knock(c, at, v);
                v += n * (into * 1.25f);
                spin += Vector3.Dot(Vector3.Cross(p - now, n), Vector3.up) * 0.1f;
                if (into > 0.5f) Bumped(at, into, "foot_wood");
            }
        }

        static float Deep(Vector3 q)
        {
            float level = Island.WaterLevel(q.x, q.z, out var kind);
            return kind == WaterKind.None ? -1f : level - Island.Height(q.x, q.z);
        }

        void Bumped(Vector3 at, float hard, string sound)
        {
            if (Time.time < knockAgain) return;
            knockAgain = Time.time + 0.6f;
            Sfx.Play(sound, at, Mathf.Clamp01(0.3f + hard * 0.25f), 0.6f, 30f);
            if (Ridden) Cam.Rig?.Shake(Mathf.Clamp01(hard * 0.08f), 0.25f);
            pitch.V -= hard * 0.12f;
        }

        void Bob(ref Vector3 p, float dt)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 bow = turn * Vector3.forward * half.z, side = turn * Vector3.right * half.x;
            if (!WaterSurface.TryGet(p, out float mid, out _)) mid = rise.X;
            float f = Level(p + bow, mid), b = Level(p - bow, mid), r = Level(p + side, mid), l = Level(p - side, mid);
            float level = (f + b + r + l) * 0.25f, along = Mathf.Atan2(f - b, 2f * half.z), across = Mathf.Atan2(r - l, 2f * half.x);
            rise.Step(dt, 30f, 6.5f, level * 30f);
            pitch.Step(dt, 24f, 4.2f, along * 24f);
            roll.Step(dt, 20f, 3.2f, across * 20f + Mathf.Clamp(spin * v.magnitude, -2f, 2f) * 0.6f);
            pitch.X = Mathf.Clamp(pitch.X, -0.4f, 0.4f);
            roll.X = Mathf.Clamp(roll.X, -0.4f, 0.4f);
            if (rise.X < mid - 0.5f) { rise.X = mid - 0.5f; rise.V = 0f; }
            p.y = rise.X - Sunk;
        }

        static float Level(Vector3 p, float other) => WaterSurface.TryGet(p, out float h, out _) ? Mathf.Clamp(h, other - 1f, other + 1f) : other;

        void Wake(float dt)
        {
            float speed = v.magnitude;
            if (speed < 0.45f) return;
            wake -= speed * dt;
            if (wake > 0f) return;
            wake = 0.8f;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 stern = transform.position - turn * Vector3.forward * half.z, bow = transform.position + turn * Vector3.forward * (half.z * 0.8f);
            Fx.Ripple(Flatten(stern), 0.7f + speed * 0.1f, Mathf.Clamp01(speed * 0.22f));
            Fx.Ripple(Flatten(bow + turn * Vector3.right * (half.x * ((strokes + Time.frameCount) % 2f < 1f ? 0.8f : -0.8f))), 0.5f, Mathf.Clamp01(speed * 0.14f));
            if (speed > 2.7f) Fx.Play(FxKind.Splash, Flatten(bow), v.normalized * 0.5f + Vector3.up, 0.25f);
        }

        // ---------------------------------------------------------------- getting out and coming home
        void Watch(float dt)
        {
            rowed += v.magnitude * dt;
            if (Since > 25f && rowed > 60f && transform.position.y < 5f && !Progress.Has("hint_islet") && Island.HasPlace("islet") && !Progress.Found("islet"))
            {
                Progress.Set("hint_islet"); // once in a journey is enough
                Hud.Screen?.Caption("South-west of the pier there is a very small island.", 4f);
            }
        }

        // The nearest dry place wins: pier, beach, rock. Far from everything there is still the water.
        void Ashore()
        {
            Vector3 c = Rider.Position, best = c;
            float bestAt = float.MaxValue;
            for (float r = half.x + 0.35f; r <= 4.8f; r += 0.45f)
            {
                for (int i = 0; i < 20; i++)
                {
                    float a = (yaw + i * 18f) * Mathf.Deg2Rad;
                    var p = new Vector3(c.x + Mathf.Sin(a) * r, rise.X + 0.3f, c.z + Mathf.Cos(a) * r);
                    if (!Stand(p, out Vector3 feet, transform, 2.2f, 0.75f) || Wet(feet, 0.35f) || !Fits(feet, transform)) continue;
                    float cost = r + Mathf.Abs(feet.y - rise.X) * 0.5f;
                    if (cost < bestAt) { bestAt = cost; best = feet; }
                }
                if (bestAt < r) break;
            }
            Sfx.Play("wood_creak", transform.position, 0.6f, 1.05f, 20f);
            if (bestAt < float.MaxValue)
            {
                Vector3 way = Flat(best - c);
                v -= way.normalized * 0.5f; // the boat slides away under the feet
                roll.V += Vector3.Dot(way.normalized, transform.right) * -0.9f;
                StepOff(best, Yaw(way), 0.45f + way.magnitude * 0.09f, 0.28f + Mathf.Max(0f, best.y - c.y) * 0.35f);
                return;
            }
            Vector3 over = transform.right * (Rider.MoveInput.sqrMagnitude > 0.1f && Vector3.Dot(Rider.MoveInput, transform.right) < 0f ? -1f : 1f);
            roll.V += 1.1f * Vector3.Dot(over, transform.right);
            LetGo(over * 4.6f + Vector3.up * 4.4f); // clear of the side: the air slows them down, and with less they stood on the rim
        }

        protected override void Left()
        {
            float d = Flat(transform.position - home).magnitude;
            park = d < 9f ? home : transform.position;
            away = d < 9f ? 0f : 1f;
        }

        // Nobody has to swim home for it: once it is out of everybody's sight, somebody brings it back.
        void GoHome(float dt)
        {
            if (away <= 0f || !Player.Exists) return;
            Vector3 to = transform.position - Player.Current.Position;
            if (to.sqrMagnitude < 80f * 80f) { away = 1f; return; }
            if (Eye(out var eye) && Vector3.Dot((transform.position - eye.position).normalized, eye.forward) > 0.45f) return;
            away += dt;
            if (away > 6f) Reset();
        }

        void Reset()
        {
            away = 0f;
            park = home;
            v = Vector3.zero;
            spin = 0f;
            yaw = homeYaw;
            if (!built) return;
            rise = new Sway { X = WaterSurface.TryGet(home, out float level, out _) ? level : home.y };
            pitch = roll = default;
            transform.SetPositionAndRotation(new Vector3(home.x, rise.X - Sunk, home.z), Quaternion.Euler(0f, yaw, 0f));
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            v += Flat(velocity) * 0.04f;
            roll.V += Vector3.Dot(velocity, transform.right) * 0.05f;
            Sfx.Play("foot_wood", point, Mathf.Clamp01(velocity.magnitude * 0.07f), 0.75f, 28f);
        }

        protected override void Greet() { if (!Ridden) roll.V += 0.18f; }
        protected internal override void StartOver() { base.StartOver(); rowed = strokes = 0f; if (built) Reset(); }
    }
}
