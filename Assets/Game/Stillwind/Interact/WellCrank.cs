using UnityEngine;

namespace Stillwind
{
    /// <summary>The village well. Turn the crank: the bucket goes down, splashes a long way below, and comes back full.
    /// Pushing forward turns faster. Letting go half way sends the bucket down by itself. Children: crank and bucket.</summary>
    [DisallowMultipleComponent]
    public sealed class WellCrank : Mount
    {
        [Tooltip("How deep the bucket goes, in metres.")] public float depth = 3.6f;
        const float PerTurn = 1.1f;  // metres of rope on one turn: once round the drum, and slow enough for two arms
        const float Apart = 0.37f;   // from the axle to the feet: the handle comes close to the belly and goes as far as the arms

        Part crank, bucket;
        Transform grip, outer; // the two halves of the handle
        LineRenderer rope;
        Vector3 axle, arm;
        float down, speed, angle, creak, drink, wade;
        Sway dangle;
        bool full, wet, up, inside;
        Vector3 top;

        public override string Prompt => "Turn the handle";
        public override float Range => 1.9f;
        public override Vector3 Focus => grip != null ? grip.position : transform.position + Vector3.up;
        protected internal override bool Busy => base.Busy || down > 0.001f;

        void Start()
        {
            crank = new Part(this, "crank");
            bucket = new Part(this, "bucket");
            Airy(crank.T);
            Airy(bucket.T);
            grip = Point("grip", crank.Exists ? crank.T : transform);
            outer = Point("grip outside", crank.Exists ? crank.T : transform);
            axle = Vector3.right;
            if (crank.Exists)
            {
                Vector3 pivot = transform.InverseTransformPoint(crank.T.position);
                Vector3 end = pivot + new Vector3(0.15f, 0.25f, 0f), tip = end;
                if (Measure(crank.T, transform, out Bounds b))
                {
                    // The handle is at the end of the arm, on the side away from the well.
                    Vector3 c = b.center - pivot;
                    float side = pivot.x + c.x >= 0f ? 1f : -1f;
                    arm = Handle(side > 0f ? b.max.x : b.min.x, side, out Vector3 found) ? found - pivot : new Vector3(0f, c.y, c.z);
                    arm.x = 0f;
                    float reach = Mathf.Clamp(Mathf.Max(b.max.y - pivot.y, pivot.y - b.min.y, b.max.z - pivot.z, pivot.z - b.min.z) - 0.04f, 0.12f, 0.45f);
                    if (arm.magnitude < 0.1f || arm.magnitude > 0.45f) arm = arm.sqrMagnitude > 1e-5f ? arm.normalized * reach : Vector3.down * reach;
                    tip = new Vector3(side > 0f ? b.max.x - 0.11f : b.min.x + 0.11f, pivot.y + arm.y, pivot.z + arm.z);
                    end = tip - new Vector3(side * 0.17f, 0f, 0f);
                }
                grip.position = transform.TransformPoint(end);
                outer.position = transform.TransformPoint(tip);
            }
            else { grip.localPosition = Vector3.up; outer.localPosition = Vector3.up; }
            if (!bucket.Exists) return;
            top = transform.InverseTransformPoint(bucket.T.position);
            if (Named(this, "rope", false) != null) return;
            rope = ThingShapes.Line("well rope", transform, "rope", 0.028f, 2);
            Rope();
        }

        // The middle of the outermost piece of the crank: that is the wood the hands hold.
        bool Handle(float end, float side, out Vector3 middle)
        {
            middle = Vector3.zero;
            int n = 0;
            foreach (var f in crank.T.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
                foreach (var v in f.sharedMesh.vertices)
                {
                    Vector3 p = transform.InverseTransformPoint(f.transform.TransformPoint(v));
                    if ((end - p.x) * side > 0.1f) continue;
                    middle += p;
                    n++;
                }
            }
            middle /= Mathf.Max(1, n);
            return n > 3;
        }

        public override void Interact(IPlayer player)
        {
            Vector3 g = transform.InverseTransformPoint(crank.Exists ? crank.T.position : grip.position), p = transform.InverseTransformPoint(player.Position);
            float side = p.z >= g.z ? 1f : -1f;
            Vector3 hand = transform.InverseTransformPoint((grip.position + outer.position) * 0.5f);
            Vector3 stand = transform.TransformPoint(new Vector3(hand.x, 0f, g.z + side * Apart));
            stand.y = transform.position.y;
            if (Stand(stand, out Vector3 feet, null, 0.55f, 0.8f)) stand = feet; // on the step beside the well
            else stand.y = player.Position.y;
            up = false;
            drink = 0f;
            // Looking along -Z the right hand is on the side of -X.
            bool swap = (hand.x > 0f) == (side > 0f);
            TakeHold(player, PlayerPose.PullLever, transform, stand, Quaternion.LookRotation(transform.TransformDirection(Vector3.back * side), Vector3.up), swap ? grip : outer, swap ? outer : grip);
            Frame(4.1f, 1.3f, 50f); // low: the roof hangs just above the crank
            Cam.Rig?.Regard(transform.TransformPoint(hand), 2.5f, 58f); // from the side one sees the hands at work
        }

        protected override void Ride(float dt)
        {
            if (WantsOff) { GetOff(); return; }
            if (!Settled) return;
            float goal = 0.85f + Mathf.Clamp01(Rider.MoveInput.magnitude) * 0.7f;
            if (drink > 0f)
            {
                speed = Mathf.MoveTowards(speed, 0f, dt * 6f);
                if ((drink -= dt) > 0f) return;
                full = false;
                dangle.V += 1.5f;
                Fx.Play(FxKind.Splash, Bucket, Vector3.up, 0.5f);
                Sfx.Play("splash_small", Bucket, 0.5f, 1.2f, 20f);
                Hud.Screen?.Caption("Cold all the way down.", 3f);
                GetOff();
                return;
            }
            speed = Mathf.MoveTowards(speed, up ? -goal * 0.82f : goal, dt * 3.4f); // a full bucket is heavier
        }

        Vector3 Bucket => bucket.Exists ? bucket.T.position : transform.position + Vector3.up;

        void GetOff()
        {
            Vector3 p = Rider.Position;
            StepOff(Stand(p, out Vector3 feet, null, 0.55f, 0.8f) ? feet : p, Yaw(Rider.Forward), 0.2f, 0f);
        }

        // Somebody has jumped in. The water there is a painted disc, so the feet bring the splash along.
        void Dip(float dt)
        {
            wade -= dt;
            if (!Player.Exists) return;
            var p = Player.Current;
            Vector3 q = transform.InverseTransformPoint(p.Position);
            bool now = q.x * q.x + q.z * q.z < 0.42f && q.y > -0.2f && q.y < 0.5f && p.State == MoveState.Ground;
            if (now && (!inside || wade <= 0f && Flat(p.Velocity).sqrMagnitude > 0.2f))
            {
                wade = 0.35f;
                Fx.Play(FxKind.Splash, p.Position + Vector3.up * 0.05f, Vector3.up, inside ? 0.35f : 1f);
                Fx.Play(FxKind.Ripple, p.Position + Vector3.up * 0.03f, Vector3.up, 0.7f);
                Sfx.Play(inside ? "splash_small" : "splash_big", p.Position, inside ? 0.35f : 0.6f, 1.15f * Vary(), 20f);
                if (!inside) Hud.Screen?.Caption("Cold feet. Very cold feet.", 3f);
            }
            inside = now;
        }

        protected override void Live(float dt)
        {
            Dip(dt);
            bool hands = Ridden && !SteppingOff;
            if (!hands)
            {
                if (down <= 0f && Mathf.Abs(dangle.X) + Mathf.Abs(dangle.V) < 0.003f) { speed = 0f; return; }
                // Nobody holds the crank: the bucket runs down, or a nearly raised one settles at the top.
                if (down > 0.02f && down < depth) speed = Mathf.Min(speed + 6.5f * dt, 5.5f);
                else speed = down > 0f && down <= 0.02f ? -0.1f : 0f;
                if (down >= depth - 0.01f && !Near() && !Senses.OnScreen(transform.position)) { down = 0f; full = wet = false; } // somebody has wound it up
            }
            float was = down;
            down = Mathf.Clamp(down + speed * dt, 0f, depth);
            float moved = down - was;
            angle += moved / PerTurn * 360f;
            crank.Turn(Quaternion.AngleAxis(angle, axle));

            if (!wet && down > depth - 0.3f)
            {
                wet = full = true;
                Vector3 at = Bucket;
                Sfx.Play("splash_big", at, hands ? 0.55f : 0.9f, 0.82f, 30f); // from far below
                Fx.Play(FxKind.Splash, at, Vector3.up, 0.8f);
                dangle.V += 1f;
            }
            if (down < depth - 0.5f) wet = false;
            if (hands && !up && down >= depth) { up = true; speed = 0f; }
            if (hands && up && down <= 0f && drink <= 0f) drink = 0.9f;

            creak -= dt * Mathf.Abs(speed);
            if (creak <= 0f && Mathf.Abs(speed) > 0.2f)
            {
                creak = 0.75f;
                Sfx.Play(up ? "capstan_creak" : "rope_creak", crank.Exists ? crank.T.position : transform.position, 0.35f, (up ? 0.9f : 1.15f) * Vary(), 18f);
                if (up && down < depth * 0.6f) Sfx.Play("splash_small", Bucket, 0.12f, 1.6f, 10f); // it spills a little
            }
            dangle.Step(dt, 14f, 0.9f, Mathf.Sin(Time.time * 3.1f) * Mathf.Abs(speed) * 0.35f);
            if (!bucket.Exists) return;
            bucket.Shift(Vector3.down * down / Mathf.Max(0.01f, transform.lossyScale.y));
            bucket.Turn(Quaternion.Euler(dangle.X * 14f, angle * 0.05f, dangle.X * 9f));
            Rope();
        }

        bool Near() => Player.Exists && (Player.Current.Position - transform.position).sqrMagnitude < 81f;

        void Rope()
        {
            if (rope == null) return;
            // From the roller straight down to the handle of the bucket.
            float high = crank.Exists ? transform.InverseTransformPoint(crank.T.position).y : top.y + 0.5f;
            rope.SetPosition(0, transform.TransformPoint(new Vector3(top.x, Mathf.Max(high, top.y + 0.1f), top.z)));
            rope.SetPosition(1, bucket.T.position);
        }

        protected override void Greet() { if (!Ridden) dangle.V += 0.6f; }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            dangle.V += 1.2f;
            Sfx.Play("wood_creak", point, 0.4f, 1.1f, 20f);
        }

        protected internal override void StartOver()
        {
            base.StartOver();
            down = speed = 0f;
            full = wet = up = false;
            dangle = default;
            bucket.Shift(Vector3.zero);
            if (bucket.Exists) Rope();
        }
    }
}
