using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A front door or a garden gate. At a door the explorer knocks, it opens inward, and it closes softly once nobody
    /// stands in it. A gate just swings away from whoever comes. Needs a child "door" or "gate" with its pivot at the hinge.</summary>
    [DisallowMultipleComponent]
    public sealed class Door : Thing
    {
        static string s_Knock;
        Part leaf;
        Vector3 middle, inward, hinge; // model space
        float wide = 98f, turn = 1f, sign = 1f, angle, speed, knock = -1f, stay, width, waits; // turn: +1 when a positive angle goes inward
        int knocks;
        bool open, gate, moving, stands; // stands: wide open, and solid again
        Collider[] solid;
        Action start;
        static readonly HashSet<Collider> s_Leaves = new HashSet<Collider>();

        /// <summary>The leaf of a front door that is shut. It belongs to the wall then, however narrow it is: no lens looks through it.</summary>
        internal static bool Leaf(Collider c) => s_Leaves.Contains(c);

        public bool IsOpen => open;
        /// <summary>0 shut, 1 wide open.</summary>
        public float Ajar => Mathf.Clamp01(angle / wide);
        public override string Prompt => gate ? "Open the gate" : Inside ? "Open the door" : "Knock";
        public override bool Available => base.Available && leaf.Exists && !open && (gate ? !moving : angle < 8f) && knock < 0f && waits <= 0f;
        public override bool Regarded => false;
        public override float Range => gate ? 1.7f : 1.5f;
        public override Vector3 Focus => transform.TransformPoint(middle);
        internal const float Seen = 70f; // from here one still sees who goes in
        protected internal override float WakeRadius => gate ? base.WakeRadius : Seen;
        protected internal override bool Busy => open || moving || knock >= 0f || waits > 0f;
        bool Inside => Player.Exists && Vector3.Dot(Player.Current.Position - Focus, transform.TransformDirection(inward)) > 0f;
        // Just in front of the wood, on the side people knock on.
        Vector3 Wood => Focus - transform.TransformDirection(inward) * 0.08f;

        void Start()
        {
            var t = Named(this, "gate", false);
            gate = t != null && t != transform;
            leaf = gate ? new Part(transform, t) : new Part(this, "door");
            if (!leaf.Exists) return;
            hinge = transform.InverseTransformPoint(leaf.T.position);
            middle = Measure(leaf.T, transform, out Bounds d) ? d.center : hinge + Vector3.up;
            middle.y = Mathf.Lerp(d.min.y, d.max.y, gate ? 0.8f : 0.55f);
            Vector3 c = Flat(middle - hinge);
            width = c.magnitude * 2f;
            Measure(transform, transform, out Bounds house);
            // Inward is square to the leaf, on the side where the house is.
            inward = c.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, c).normalized : Vector3.back;
            if (Vector3.Dot(inward, Flat(house.center - middle)) < 0f) inward = -inward;
            sign = turn = Vector3.Dot(Vector3.Cross(Vector3.up, c), inward) >= 0f ? 1f : -1f;
            if (gate) wide = 84f;
            solid = leaf.T.GetComponentsInChildren<Collider>(true);
            Solid(true);
            s_Knock ??= ThingShapes.Sound("door_knock", "foot_wood");
        }

        /// <summary>Where the leaf stands when it is wide open: from its hinges to its edge.</summary>
        internal void Swung(out Vector3 from, out Vector3 to) => Line(turn * wide, out from, out to);

        /// <summary>Where the leaf stands at this moment.</summary>
        public void Now(out Vector3 from, out Vector3 to) => Line(sign * angle, out from, out to);

        void Line(float turned, out Vector3 from, out Vector3 to)
        {
            from = transform.TransformPoint(hinge);
            to = transform.TransformPoint(hinge + Quaternion.AngleAxis(turned, Vector3.up) * (Flat(middle - hinge) * 2f));
        }

        public override void Interact(IPlayer player)
        {
            knocks = 0;
            Touch(player, Inside || gate ? Focus : Wood, start ??= Begin);
        }

        void Begin()
        {
            if (gate) sign = Inside ? -turn : turn; // away from the person
            if (gate) Open();
            else if (!Inside) knock = 0f;
            else if (Swept) waits = 0.45f; // it opens towards them: half a step back first
            else Open();
        }

        /// <summary>The explorer stands where the leaf will pass.</summary>
        bool Swept
        {
            get
            {
                if (gate || !Player.Exists) return false;
                Vector3 me = Player.Current.Position;
                if (Mathf.Abs(me.y - transform.TransformPoint(middle).y) > 2.2f || Vector3.Dot(me - Focus, transform.TransformDirection(inward)) < -0.05f) return false;
                return Flat(me - transform.TransformPoint(hinge)).magnitude < width + Girth;
            }
        }

        const float Girth = 0.29f; // half the shoulders of the explorer, with a scarf

        /// <summary>How far the leaf may open now: up to the back of whoever stands behind it.</summary>
        float Gap()
        {
            Vector3 to = Flat(Player.Current.Position - transform.TransformPoint(hinge)), shut = Flat(transform.TransformDirection(middle - hinge));
            float r = to.magnitude;
            if (r < 0.05f) return angle;
            float at = Vector3.SignedAngle(shut, to, Vector3.up) * turn, half = Mathf.Asin(Mathf.Min(1f, Girth / r)) * Mathf.Rad2Deg;
            return at - half < angle - 3f ? wide : Mathf.Clamp(at - half, angle, Mathf.Max(angle, wide)); // it has passed them already, or never reaches them
        }

        /// <summary>Opens without knocking. Villagers going home may use it too.</summary>
        public void Open(float seconds = 3f)
        {
            if (!leaf.Exists) return;
            stay = Mathf.Max(stay, seconds);
            if (open) return;
            open = moving = true;
            Solid(false);
            Sfx.Play(gate ? "wood_creak" : "door_open", Focus, 0.8f, Vary(0.04f), 26f);
        }

        void Solid(bool on)
        {
            stands = on && open;
            if (solid == null) return;
            foreach (var c in solid) if (c != null) c.enabled = on;
            if (gate) return;
            if (on && !open) s_Leaves.UnionWith(solid); else s_Leaves.ExceptWith(solid);
        }

        protected override void Tick(float dt)
        {
            if (!leaf.Exists) return;
            if (knock >= 0f) Knocking(dt);
            if (waits > 0f)
            {
                if (Swept) StepBack(); else waits = Mathf.Min(waits, 0.08f);
                if ((waits -= dt) <= 0f) Open();
            }
            if (open)
            {
                if (Game.Mode != GameMode.Photo) stay -= dt; // for a photograph people stand still, also on the threshold
                if (Held) stay = Mathf.Max(stay, 0.35f);
                if (stay <= 0f) { open = false; Sfx.Play("wood_creak", Focus, 0.25f, 1.15f, 16f); }
            }
            else if (moving && !gate && Held) { open = true; stay = 0.35f; } // somebody turns round on the threshold
            if (!moving) return;
            // Opening swings, closing is somebody's gentle hand. A gate has only its own weight and rattles shut.
            float goal = open ? wide : 0f;
            bool behind = open && !gate && !stands && Swept && (goal = Gap()) < wide;
            if (behind) StepBack();
            speed += ((goal - angle) * (open ? 16f : gate ? 12f : 7f) - speed * (open ? 5.6f : gate ? 3.2f : 5.4f)) * dt;
            angle += speed * dt;
            if (behind && angle > goal) { angle = goal; speed = 0f; } // a hand on it, not a blow in the back
            if (!open && angle <= 0.35f && speed <= 0f)
            {
                if (!gate || speed < -2f) Sfx.Play("door_close", Focus, gate ? 0.35f : 0.6f, (gate ? 1.35f : 1f) * Vary(0.04f), 24f);
                bool again = gate && speed < -25f;
                speed = again ? speed * -0.3f : 0f;
                angle = 0f;
                if (!again) { moving = false; Solid(true); }
            }
            leaf.Turn(Quaternion.AngleAxis(sign * angle, Vector3.up));
            // Wide open it is as solid as shut, but it never closes round anybody: they step out of it first. Once it stands it stays like that until it closes.
            if (gate) return;
            if (stands ? !open : open && angle > wide - 9f && !Touched) Solid(!stands);
        }

        /// <summary>Out of the circle of the leaf and into the middle of the doorway: whoever goes on straight ahead then goes out. The shortest way out of the
        /// circle led beside the doorway, and every fifth time one ran against the wall next to it.</summary>
        void StepBack()
        {
            float round = width + Girth + 0.05f;
            Vector3 me = Player.Current.Position, go = Flat(Focus + transform.TransformDirection(inward) * Mathf.Sqrt(round * round - width * width * 0.25f) - me);
            float far = go.magnitude;
            if (far > 0.05f) Player.Current.KeepAway(me - go / far, 1f + far);
        }

        /// <summary>The open leaf goes through the explorer right now.</summary>
        bool Touched
        {
            get
            {
                if (!Player.Exists) return false;
                Swung(out Vector3 a, out Vector3 b);
                Vector3 leafway = Flat(b - a), me = Flat(Player.Current.Position - a);
                return (me - leafway * Mathf.Clamp01(Vector3.Dot(me, leafway) / leafway.sqrMagnitude)).magnitude < 0.2f; // a little less than touching: that much it may push
            }
        }

        /// <summary>Never on anybody's heels, and never between the explorer and whoever looks after them through the doorway.</summary>
        bool Held => Player.Exists && (Flat(Player.Current.Position - Focus).sqrMagnitude < 1.9f * 1.9f || !gate && LookedThrough());

        bool LookedThrough()
        {
            Camera lens = Cam.Rig?.Camera;
            if (lens == null) return false;
            Vector3 way = transform.TransformDirection(inward), me = Player.Current.Position + Vector3.up - Focus, eye = lens.transform.position - Focus;
            float a = Vector3.Dot(me, way), b = Vector3.Dot(eye, way);
            return a * b < 0f && Mathf.Abs(a) < 5f && Mathf.Abs(b) < 5f && Flat(Vector3.Lerp(me, eye, a / (a - b))).sqrMagnitude < 0.8f * 0.8f;
        }

        void OnDestroy() { if (solid != null) s_Leaves.ExceptWith(solid); }

        void Knocking(float dt)
        {
            knock += dt;
            if (knocks < 3 && knock > knocks * 0.19f)
            {
                knocks++;
                Sfx.Play(s_Knock, Focus, 0.75f, 0.95f + knocks * 0.03f, 22f);
            }
            // Between two knocks the knuckles leave the wood. The arm is always a little late, so it hears of it earlier.
            if (knock < 0.45f && Player.Exists && (Player.Current.Position - Wood).sqrMagnitude < 3f)
                Player.Current.Reach(Wood - transform.TransformDirection(inward) * (knock < 0.34f ? 0.19f * Mathf.Sin((knock + 0.04f) / 0.19f % 1f * Mathf.PI) : 0f));
            if (knock < 1.05f) return;
            knock = -1f;
            Open(4f);
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            if (open || !leaf.Exists || (point - Focus).sqrMagnitude > 1.6f) return;
            Sfx.Play(s_Knock, point, Mathf.Clamp01(velocity.magnitude * 0.08f), 0.85f, 22f);
            if (velocity.magnitude < 5f || knock >= 0f) return;
            if (gate) Open(1.5f); else { knock = 0.5f; knocks = 3; } // that counts as a knock
        }

        protected internal override void StartOver()
        {
            open = moving = false;
            knock = -1f;
            angle = speed = stay = waits = 0f;
            leaf.Turn(Quaternion.identity);
            Solid(true);
        }
    }
}
