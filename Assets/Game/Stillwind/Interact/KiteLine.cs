using UnityEngine;

namespace Stillwind
{
    /// <summary>A kite on a long string. While the wind sleeps it lies in the grass; when the wind wakes it climbs and draws
    /// lazy eights. Put this on a post (or anything the string is tied to). It uses its child "kite", or the kite model.</summary>
    [DisallowMultipleComponent]
    public sealed class KiteLine : Thing
    {
        const int Points = 14;
        [Tooltip("Length of the string in metres.")] public float length = 22f;
        [Tooltip("Where the string is tied, in the axes of the model. Zero: the top of the post.")] public Vector3 tie;

        readonly Vector3[] line = new Vector3[Points];
        Transform kite;
        Part tail;
        LineRenderer rope;
        ISoundLoop flutter;
        Breeze wind;
        Vector3 at, was;
        Quaternion hang, flat = Quaternion.identity;
        float fly, phase, loop, tug, slack, low = 0.12f, mow, mowTail;
        System.Action pull;
        System.Func<Vector3> haul;

        public override string Prompt => fly > 0.4f ? "Pull the string" : "Toss the kite up";
        public override float Range => 1.8f;
        public override Vector3 Focus => transform.TransformPoint(tie);
        protected internal override float WakeRadius => 170f;

        void Start()
        {
            bool self = Called("kite") && GetComponentInChildren<MeshFilter>() != null;
            kite = Named(this, "kite", false);
            if (tie == Vector3.zero)
            {
                if (self && kite == null) tie = Peg();
                else tie = Measure(transform, transform, out Bounds box) ? new Vector3(box.center.x, Mathf.Min(box.max.y, 1.5f), box.center.z) : Vector3.up * 0.9f;
            }
            if (kite == null && self) kite = LiftOff();
            if (kite == null)
            {
                kite = ThingShapes.Spawn("kite", transform, "cloth_coral", new Vector3(0.9f, 1.2f, 0.04f)).transform;
                kite.localPosition = tie;
            }
            // The model hangs from the knot of its bridle and leans back from there; a stand-in is just a flat thing.
            bool real = self || ThingShapes.Has("kite");
            low = real ? 0.45f : 0.12f;
            if (real)
            {
                flat = Quaternion.Euler(24f, 0f, 0f);
                // The ribbon hangs down and back from the lower corner. On the grass it has to lie flat, too, or it is stuck in the ground.
                tail = new Part(kite, ThingShapes.Loosen(kite, "tail", new Vector3(0f, -0.65f, -0.066f), p => p.center.y < -0.8f));
            }
            hang = Quaternion.Inverse(transform.rotation) * kite.rotation; // however the model was exported, this is upright and facing +Z
            rope = ThingShapes.Line("kite string", transform, "rope", 0.018f, Points);
            phase = Random.value * 6f;
            fly = Wind.Strength > 0.42f ? 1f : 0f;
            at = was = Goal();
        }

        // Nothing to tie it to: somebody has pushed a peg into the ground.
        Vector3 Peg()
        {
            var g = ThingShapes.Draw("peg", ThingShapes.Lump(0.04f, 5, 12), ThingShapes.Paint("wood"), transform);
            g.transform.localScale = new Vector3(0.035f, 0.34f, 0.035f);
            g.transform.localPosition = Vector3.up * 0.2f;
            return Vector3.up * 0.46f;
        }

        // This sits on the kite model itself: the origin stays behind as the place where the string is tied, the rest flies.
        Transform LiftOff()
        {
            var t = Point("flying", transform);
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c != t && c.name != "peg") c.SetParent(t, false);
            }
            var f = GetComponent<MeshFilter>();
            var r = GetComponent<MeshRenderer>();
            if (f == null || r == null) return t;
            var copy = ThingShapes.Draw("skin", f.sharedMesh, r.sharedMaterial, t).GetComponent<MeshRenderer>();
            copy.sharedMaterials = r.sharedMaterials;
            r.enabled = false;
            return t;
        }

        public override void Interact(IPlayer player) => Touch(player, Focus, pull ??= Pull);

        // The hand hauls the string down and lets it run out again.
        Vector3 Haul()
        {
            Vector3 from = Focus, to = Vector3.MoveTowards(from, line[Points - 1], 0.3f);
            return to + (from + Vector3.down * 0.3f - to) * Mathf.Sin(Mathf.Clamp01(tug) * Mathf.PI);
        }

        void Pull()
        {
            Sfx.Play("rope_creak", Focus, 0.4f, 1.5f, 14f);
            if (Player.Exists) { Player.Current.Stroke(haul ??= Haul, 1.1f); }
            Cam.Rig?.Toward(at, 2.4f); // the string is here and the kite somewhere else: nobody would see what it does
            if (fly < 0.4f) { loop = 1f; tug = 0.8f; Fx.Play(FxKind.Grass, at, Vector3.up, 1.2f); Sfx.Play("sail_flap", at, 0.5f, 1.3f * Vary(), 45f); return; }
            tug = 1f;
            loop = 2.6f;
            Sfx.Play("sail_flap", at, 0.6f, 1.2f * Vary(), 45f);
        }

        protected override void Greet() => tug = Mathf.Max(tug, 0.2f);

        /// <summary>Whoever stands right where the string comes down takes half a step aside. Before, it ran through them.</summary>
        void Clear(Vector3 from)
        {
            if (!Player.Exists || (Player.Current.Position - from).sqrMagnitude > 25f) return;
            Vector3 feet = Player.Current.Position, chest = feet + Vector3.up * 0.8f;
            for (int i = 0; i < Points - 1; i++)
            {
                Vector3 way = line[i + 1] - line[i], c = line[i] + way * Mathf.Clamp01(Vector3.Dot(chest - line[i], way) / Mathf.Max(way.sqrMagnitude, 1e-4f)), off = Flat(feet - c);
                if (Mathf.Abs(c.y - chest.y) > 0.8f || off.sqrMagnitude > 0.23f) continue;
                Vector3 side = Vector3.Cross(Vector3.up, Flat(way).normalized) * (Vector3.Dot(off, Vector3.Cross(Vector3.up, way)) < 0f ? -1f : 1f);
                Player.Current.KeepAway(feet - side * Mathf.Max(off.magnitude, 0.06f), 0.52f);
                return;
            }
        }

        // Where it wants to be: downwind, high in a strong wind, on a figure of eight.
        Vector3 Goal()
        {
            Vector3 from = transform.TransformPoint(tie);
            float w = Mathf.Clamp01((wind.Now - 0.12f) * 1.1f);
            float yaw = Yaw(Wind.Direction) + Mathf.Sin(phase) * Mathf.Lerp(12f, 30f, w);
            float high = Mathf.Lerp(24f, 52f, w) + Mathf.Sin(phase * 2f) * Mathf.Lerp(4f, 10f, w) - tug * 22f;
            Vector3 d = Quaternion.Euler(-high, yaw, 0f) * Vector3.forward;
            Vector3 up = from + d * (length * (0.94f - tug * 0.24f));
            Vector3 rest = from + Wind.Direction * Mathf.Min(length * 0.22f, 4.5f);
            rest.y = Island.Height(rest.x, rest.z) + low + Mathf.Max(0f, Mathf.Sin(loop * Mathf.PI)) * 1.7f;
            float e = Ease(fly);
            Vector3 p = Vector3.Lerp(rest, up, e);
            float ground = Island.Height(p.x, p.z) + low;
            if (p.y < ground) p.y = ground;
            return p;
        }

        protected override void Tick(float dt)
        {
            if (kite == null) return;
            wind.Step(at, dt);
            fly = Mathf.MoveTowards(fly, Wind.Strength > 0.42f ? 1f : 0f, dt * 0.16f);
            tug = Mathf.MoveTowards(tug, 0f, dt * 0.8f);
            loop = Mathf.MoveTowards(loop, 0f, dt);
            phase += dt * (0.45f + wind.Now * 0.75f + (fly > 0.4f ? loop * 1.7f : 0f));
            if (phase > 628f) phase -= 628.3185f;

            Vector3 goal = Goal();
            at = Vector3.Lerp(at, goal, 1f - Mathf.Exp(-dt * 2.6f));
            Vector3 v = (at - was) / dt;
            was = at;
            Vector3 from = transform.TransformPoint(tie), pull = (from - at).normalized;

            // The face looks down the string, the nose goes where the kite goes.
            float e = Ease(fly);
            Vector3 side = Vector3.Cross(pull, Vector3.up).normalized;
            Vector3 nose = Vector3.ProjectOnPlane(Vector3.up + v * 0.16f, pull).normalized;
            Quaternion inAir = Quaternion.LookRotation(pull, nose) * Quaternion.Euler(Mathf.PerlinNoise(Time.time * 2.3f, 4f) * 8f - 4f, 0f, 0f);
            Vector3 n = Island.Normal(at.x, at.z);
            Quaternion onGrass = Quaternion.LookRotation(n, Vector3.ProjectOnPlane(Wind.Direction, n)) * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 0.9f) * 3f * wind.Now) * flat;
            Quaternion turn = Quaternion.Slerp(onGrass, inAir, e) * hang;
            kite.SetPositionAndRotation(at, Quaternion.Slerp(kite.rotation, turn, 1f - Mathf.Exp(-dt * 5f)));

            tail.Turn(Quaternion.Euler(-47.5f * (1f - e), 0f, 0f));
            if (e < 0.3f && low > 0.2f)
            {
                // tall grass hides everything that lies in it
                Vector3 toTail = kite.rotation * Quaternion.Inverse(hang) * Quaternion.Euler(-24f, 0f, 0f) * Vector3.down;
                PlayMesh.KeepDown(ref mow, at + toTail * 0.2f, 1.3f);
                PlayMesh.KeepDown(ref mowTail, at + toTail * 1.9f, 1.1f);
            }

            // The string hangs through a little, more when there is slack.
            float far = Vector3.Distance(from, at);
            slack = Mathf.Lerp(slack, Mathf.Lerp(0.5f, 0.05f, e) * far + tug * 1.2f, 1f - Mathf.Exp(-dt * 4f));
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                Vector3 p = Vector3.Lerp(from, at, t) + Vector3.down * (slack * 4f * t * (1f - t) * 0.35f) + side * (Mathf.Sin(Time.time * 7f - t * 9f) * 0.03f * e * Mathf.Sin(t * Mathf.PI));
                if (e < 0.95f && i > 0) p.y = Mathf.Max(p.y, Island.Height(p.x, p.z) + 0.02f);
                line[i] = p;
            }
            rope.SetPositions(line);
            if (e > 0.5f) Clear(from);

            if (e > 0.1f)
            {
                flutter ??= Sfx.Loop("kite_flutter", kite, 0f, 40f);
                flutter.Volume = e * Mathf.Clamp01(0.15f + wind.Now * 0.4f + v.magnitude * 0.03f);
                flutter.Pitch = 0.9f + v.magnitude * 0.02f;
            }
            else Hush();
        }

        void Hush() { flutter?.Dispose(); flutter = null; }
        protected internal override void FellAsleep() => Hush();
        protected override void OnDisable() { Hush(); base.OnDisable(); }
    }
}
