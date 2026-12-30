using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Paper whales, gulls and one boat on threads. A breath sets them going, and so does the draught of the door.</summary>
    [DisallowMultipleComponent]
    public sealed class PaperMobile : RoomThing
    {
        const int Most = 6;
        Part cross;
        readonly Part[] piece = new Part[Most];
        readonly Sway[] swing = new Sway[Most], spin = new Sway[Most];
        Sway turn; // degrees
        float ajar, breath;
        IPlayer blows;

        public override string Prompt => "Blow on the paper whales";
        public override float Range => 2.4f;
        public override Vector3 Focus => transform.position + Vector3.down * 0.35f;
        protected internal override bool Busy => true;

        void Start()
        {
            cross = Piece("mobile");
            for (int i = 0; i < Most; i++) piece[i] = Piece("mobile_" + (i + 1), false);
        }

        public override void Interact(IPlayer player)
        {
            blows = player;
            breath = 0.7f;
            player.LookAt(Focus, 1.2f);
            Sfx.Play("jump_cloth", player.Head != null ? player.Head.position : Focus, 0.28f, 1.45f * Vary(), 10f);
        }

        void Stir(float hard)
        {
            turn.V += 42f * hard;
            for (int i = 0; i < Most; i++)
            {
                swing[i].V += hard * Random.Range(1.6f, 3.4f);
                spin[i].V += hard * Random.Range(-160f, 160f);
            }
        }

        protected override void Tick(float dt)
        {
            if (breath > 0f)
            {
                breath -= dt;
                if (blows != null && blows.Head != null && Random.value < dt * 20f)
                {
                    Vector3 mouth = blows.Head.position + blows.Forward * 0.18f + Vector3.down * 0.06f;
                    Fx.Play(FxKind.Dust, mouth, (Focus - mouth).normalized, 0.16f, new Color(1f, 1f, 1f, 0.35f));
                }
                Stir(dt * 2.2f);
            }
            // The door lets the wind in.
            float now = Home.Door != null ? Home.Door.Ajar : 0f;
            if (Mathf.Abs(now - ajar) > 0.0005f) Stir(Mathf.Abs(now - ajar) * 0.8f);
            ajar = now;
            float idle = 0.6f * Mathf.Sin(Time.time * 0.31f);
            turn.Step(dt, 0.5f, 0.32f, idle);
            cross.Turn(Quaternion.Euler(1.3f * Mathf.Sin(Time.time * 0.9f), turn.X, 1.1f * Mathf.Sin(Time.time * 0.7f)));
            for (int i = 0; i < Most; i++)
            {
                if (!piece[i].Exists) continue;
                swing[i].Step(dt, 11f + i, 0.55f);
                spin[i].Step(dt, 1.2f, 0.45f, 8f * Mathf.Sin(Time.time * (0.4f + 0.07f * i) + i));
                float a = Mathf.Clamp(swing[i].X * 26f, -38f, 38f);
                piece[i].Turn(Quaternion.Euler(a, spin[i].X, a * 0.4f + 2f * Mathf.Sin(Time.time * 1.1f + i * 2f)));
            }
        }

        protected override void Greet() => Stir(0.10f);
        public override void Bump(Vector3 point, Vector3 velocity) => Stir(Mathf.Clamp(velocity.magnitude * 0.2f, 0.3f, 1.4f));
    }

    /// <summary>Ten metres of track along two walls. The marble is carried up by hand and finds its way down by itself, as fast as the slope allows.
    /// While it rolls one can ride along.</summary>
    [DisallowMultipleComponent]
    public sealed class MarbleRun : RoomThing
    {
        const float Radius = 0.045f, Gravity = 9.81f * 5f / 7f; // a rolling ball keeps two sevenths for its spin

        readonly List<Vector3> path = new List<Vector3>(200);
        readonly List<float> along = new List<float>(200);
        Transform marble, eye;
        Part wheel, bell;
        ISoundLoop roll;
        Vector3 bellAxis, wheelAxis, start;
        Sway ring;
        float s = -1f, v, time, wheelAt = -1f, bellAt = -1f, spin, wheelTurn, clack, drag = 0.3f, resting;
        bool carried, wheeled, rang;
        Quaternion eyeTurn;
        Vector3 rest;

        bool Rolling => s >= 0f;
        public override string Prompt => Rolling ? "Ride along" : "Let the marble run";
        public override bool Available => base.Available && path.Count > 4 && !carried && (Cam.Rig == null || !Cam.Rig.InFilm) && (!Rolling || s < along[along.Count - 1] * 0.7f);
        public override float Range => 2.1f;
        public override Vector3 Focus => Rolling || marble == null ? transform.position : marble.position + Vector3.up * 0.1f;
        protected internal override bool Busy => Rolling || carried || Mathf.Abs(spin) > 1f;

        void Start()
        {
            for (int i = 0; HomeSpots.Find(Home.Id, "run_" + i.ToString("000"), out var p); i++)
            {
                path.Add(Home.World(p));
                along.Add(i == 0 ? 0f : along[i - 1] + (path[i] - path[i - 1]).magnitude);
            }
            marble = Home.Holder("marble");
            wheel = Piece("run_wheel", false);
            bell = Piece("run_bell", false);
            if (marble == null || path.Count < 5) { path.Clear(); return; }
            rest = marble.position;
            start = path[0];
            if (Home.Spot("run_wheel_at", out Vector3 at, out _)) { wheelAt = Nearest(at, out Vector3 way); wheelAxis = Vector3.Cross(Vector3.up, Home.transform.InverseTransformDirection(way)).normalized; }
            if (Home.Spot("run_bell_at", out at, out _)) { bellAt = Nearest(at, out Vector3 way); bellAxis = Vector3.Cross(Vector3.up, Home.transform.InverseTransformDirection(way)).normalized; }
            eye = new GameObject("Marble's eye").transform;
            eye.SetParent(Home.Things, false);
        }

        // How far along the track the point nearest to p lies.
        float Nearest(Vector3 p, out Vector3 way)
        {
            int best = 0;
            for (int i = 1; i < path.Count; i++) if ((path[i] - p).sqrMagnitude < (path[best] - p).sqrMagnitude) best = i;
            way = Flat(path[Mathf.Min(best + 1, path.Count - 1)] - path[Mathf.Max(best - 1, 0)]);
            way = way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.forward;
            return along[best];
        }

        Vector3 At(float where, out Vector3 way)
        {
            int i = 1;
            while (i < along.Count - 1 && along[i] < where) i++;
            float t = Mathf.InverseLerp(along[i - 1], along[i], where);
            way = (path[i] - path[i - 1]).normalized;
            return Vector3.LerpUnclamped(path[i - 1], path[i], t);
        }

        public override void Interact(IPlayer player)
        {
            if (Rolling) { Ride(); return; }
            carried = true;
            resting = 0f;
            Touch(player, marble.position, Up);
        }

        void Up()
        {
            if (!Player.Exists) { carried = false; return; }
            Sfx.Play("marble_drop", marble.position, 0.25f, 1.2f, 8f);
            Touch(Player.Current, start, Go);
        }

        void Go()
        {
            carried = false;
            s = 0f;
            v = Random.Range(0.25f, 0.6f);
            drag = Random.Range(0.26f, 0.36f); // it is never the same twice
            time = 0f;
            wheeled = rang = false;
            clack = 0f;
            eyeTurn = Quaternion.LookRotation(Flat(path[2] - path[0]).normalized, Vector3.up);
            Sfx.Play("marble_drop", start, 0.5f, 1f, 12f);
        }

        void Ride()
        {
            var rig = Cam.Rig;
            if (rig == null || rig.InFilm) return;
            // From just behind the marble, at the height of somebody who is five centimetres tall.
            var shot = new Shot(new Vector3(0f, 0.12f, -0.30f), new Vector3(0f, 0.14f, -0.34f), new Vector3(0f, 0.02f, 0.35f), Left() + 0.9f, 74f) { Track = eye, Rides = true, Alone = true };
            rig.PlayFilm(new[] { shot });
        }

        // How long it still takes, with the same sums as below.
        float Left()
        {
            float t = 0f, at = s, speed = v, end = along[along.Count - 1];
            while (at < end && t < 30f) { Roll(ref at, ref speed, 1f / 60f); t += 1f / 60f; }
            return t;
        }

        void Roll(ref float at, ref float speed, float dt)
        {
            At(at, out Vector3 way);
            speed += (-way.y * Gravity - 0.14f - drag * speed * speed) * dt;
            speed = Mathf.Clamp(speed, 0.22f, 3.2f);
            at += speed * dt;
        }

        protected override void Tick(float dt)
        {
            if (path.Count == 0) return;
            if (carried && Player.Exists && Player.Current.HandR != null)
            {
                // Between two fingers. Whichever hand does it, the marble goes where the reaching one is.
                resting += dt;
                if (resting > 0.25f)
                {
                    var p = Player.Current;
                    Vector3 r = p.HandR.position, l = p.HandL != null ? p.HandL.position : r;
                    Vector3 hand = (r - start).sqrMagnitude < (l - start).sqrMagnitude ? r : l;
                    marble.position = Vector3.Lerp(marble.position, hand, 1f - Mathf.Exp(-dt * 16f));
                }
                if (resting > 2.5f) Go();
            }
            if (Rolling) Run(Mathf.Min(Time.deltaTime, 0.1f)); // as long as the film counts, however slow the computer is
            if (Mathf.Abs(spin) > 0.5f)
            {
                spin *= Mathf.Exp(-dt * 0.8f);
                wheelTurn = Mathf.Repeat(wheelTurn + spin * dt, 360f);
                wheel.Turn(Quaternion.AngleAxis(wheelTurn, wheelAxis));
            }
            if (Mathf.Abs(ring.X) + Mathf.Abs(ring.V) < 0.001f) return;
            ring.Step(dt, 150f, 2.6f);
            bell.Turn(Quaternion.AngleAxis(ring.X * 60f, bellAxis));
        }

        void Run(float dt)
        {
            float end = along[along.Count - 1], before = s;
            time += dt;
            At(s, out Vector3 was);
            Roll(ref s, ref v, dt);
            if (s >= end) { Home_(); return; }
            Vector3 at = At(s, out Vector3 way);
            marble.position = at;
            marble.rotation = Quaternion.AngleAxis((s - before) / Radius * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, way)) * marble.rotation;
            // The seams between the pieces, and every place where it drops.
            clack -= s - before;
            float bend = Vector3.Angle(was, way);
            if (bend > 16f || clack <= 0f)
            {
                clack = 0.62f;
                Sfx.Play("marble_drop", at, Mathf.Clamp01(0.08f + bend * 0.012f + v * 0.05f), 1.05f * Vary(0.08f), 10f);
            }
            roll ??= Sfx.Loop("marble_roll", marble, 0f, 11f);
            roll.Volume = Mathf.Clamp01(0.10f + v * 0.34f);
            roll.Pitch = 0.75f + v * 0.32f;
            if (wheelAt >= 0f && !wheeled && s >= wheelAt) { wheeled = true; spin = 260f + v * 260f; v *= 0.6f; Sfx.Play("wood_creak", at, 0.3f, 1.6f, 10f); }
            if (bellAt >= 0f && !rang && s >= bellAt) { rang = true; ring.V += 7f; Sfx.Play("toy_bell", at, 0.6f, 1f, 16f); Fx.Play(FxKind.Notes, at, Vector3.up, 0.4f); }
            Vector3 flat = Flat(way);
            if (flat.sqrMagnitude > 0.05f) eyeTurn = Quaternion.Slerp(eyeTurn, Quaternion.LookRotation((way + Vector3.up * 0.001f).normalized, Vector3.up), 1f - Mathf.Exp(-dt * 7f));
            eye.SetPositionAndRotation(at + FromTheWall(at + eyeTurn * new Vector3(0f, 0.13f, -0.32f)), eyeTurn);
        }

        /// <summary>The track hangs on the wall. The lens keeps two hands' breadth away from it, or its edge looks through the plaster into the garden.</summary>
        Vector3 FromTheWall(Vector3 lens)
        {
            Vector3 p = Home.transform.InverseTransformPoint(lens) - Home.Floor, q = p, half = Home.Half;
            q.x = Mathf.Clamp(q.x, 0.25f - half.x, half.x - 0.25f);
            q.z = Mathf.Clamp(q.z, 0.25f - half.z, half.z - 0.25f);
            return Home.transform.TransformVector(q - p);
        }

        void Home_()
        {
            s = -1f;
            marble.position = rest;
            roll?.Dispose();
            roll = null;
            Sfx.Play("marble_drop", rest, 0.6f, 0.8f, 12f);
            Fx.Play(FxKind.Sparkle, rest, Vector3.up, 0.5f);
            float old = PersonalBest.Of("marble"), tenths = Mathf.Round(time * 10f) / 10f;
            bool best = PersonalBest.Beat("marble", 60f - tenths);
            string N(float x) => x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            Say(old <= 0f ? $"{N(tenths)} seconds. Pip would like that in writing." : best ? $"{N(tenths)} seconds. A new best!" : $"{N(tenths)} seconds. The best is {N(60f - old)}.", 3.5f);
        }

        protected override void OnDisable() { roll?.Dispose(); roll = null; if (marble != null && Rolling) { s = -1f; marble.position = rest; } carried = false; base.OnDisable(); }
        protected internal override void StartOver() { if (marble == null) return; s = -1f; marble.position = rest; carried = false; roll?.Dispose(); roll = null; }
        protected override void Greet() { if (!Rolling && marble != null) Sfx.Play("marble_drop", marble.position, 0.12f, 1.4f, 6f); }
    }

    /// <summary>Pip's bed is there to be hopped on. Jumping at the right moment goes a little higher every time, until the ceiling says stop.</summary>
    [DisallowMultipleComponent]
    public sealed class HopBed : RoomThing
    {
        const float Low = 3.0f, High = 4.55f; // metres per second: from a tired hop to a head just below the beams

        Transform mattress, model;
        Part pillow;
        Sway squash, fluff;
        Vector3 size, middle, half;
        float top, lastJump = -9f, quiet, airy;
        int hops, most;
        bool playing, told, wasAir;

        public override string Prompt => "Hop on the bed";
        public override bool Available => base.Available && !On(Player.Exists ? Player.Current.Position : Vector3.zero, 0.05f);
        public override float Range => 1.9f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.25f;
        protected internal override bool Busy => playing || Mathf.Abs(squash.X) > 0.001f;

        void Start()
        {
            var part = Home.Piece("bed_mattress", true);
            pillow = Home.Piece("bed_pillow");
            if (!part.Exists || !Measure(part.T, Home.transform, out Bounds b)) return;
            model = Home.transform;
            mattress = part.T;
            size = mattress.localScale;
            middle = b.center;
            half = b.extents;
            top = b.max.y;
        }

        bool On(Vector3 feet, float more)
        {
            if (model == null) return false;
            Vector3 p = model.InverseTransformPoint(feet) - middle;
            return Mathf.Abs(p.x) < half.x + more && Mathf.Abs(p.z) < half.z + more && feet.y > model.TransformPoint(Vector3.up * top).y - 0.16f;
        }

        public override void Interact(IPlayer player)
        {
            if (model == null) return;
            // A run-up of one step, and over the edge.
            Vector3 goal = model.TransformPoint(new Vector3(middle.x, top, middle.z)), d = goal - player.Position;
            float up = Mathf.Sqrt(2f * 20f * (Mathf.Max(d.y, 0f) + 0.28f)), t = up / 20f + Mathf.Sqrt(2f * 0.28f / 27f);
            player.Launch(Flat(d) / t + Vector3.up * up);
            Sfx.Play("jump_cloth", player.Position + Vector3.up, 0.4f, 1.1f, 14f);
            playing = true;
            hops = 0;
        }

        protected override void Tick(float dt)
        {
            if (model == null || !Player.Exists) return;
            var p = Player.Current;
            quiet -= dt;
            if (GameInput.JumpDown && Game.Playing) lastJump = Time.time;
            bool above = On(p.Position, 0.12f);
            airy = p.State == MoveState.Air ? airy + dt : 0f;
            if (above && p.State != MoveState.Attached)
            {
                float over = p.Position.y - model.TransformPoint(Vector3.up * top).y;
                bool lands = over < 0.07f && p.Velocity.y <= 0.3f && (wasAir || playing && p.State == MoveState.Ground);
                if (lands && quiet <= 0f) Bounce(p);
            }
            else if (p.State == MoveState.Ground && playing) Ends();
            wasAir = p.State == MoveState.Air && airy > 0.05f;
            Shape(dt);
        }

        void Bounce(IPlayer p)
        {
            quiet = 0.16f;
            bool helped = Time.time - lastJump < 0.24f || GameInput.JumpHeld;
            hops++;
            playing = true;
            float speed = helped ? Mathf.Min(High, Low + 0.35f * hops) : Low * Mathf.Pow(0.80f, Mathf.Max(0, hops - 1 - most));
            if (helped) most = hops;
            squash.V -= 2.2f + speed * 0.5f;
            fluff.V += 1.2f + 0.25f * speed;
            Sfx.Play("bed_spring", transform.position, 0.55f, 0.92f + 0.035f * Mathf.Min(hops, 9), 18f);
            Fx.Play(FxKind.Feathers, transform.position + Vector3.up * 0.2f, Vector3.up, hops % 3 == 0 ? 0.8f : 0.3f);
            if (speed < 1.7f) { Ends(); return; }
            Vector3 v = Flat(p.Velocity), back = Flat(model.TransformPoint(new Vector3(middle.x, 0f, middle.z)) - p.Position);
            p.Launch(Vector3.ClampMagnitude(v * 0.45f + back * 0.8f, 1.4f) + Vector3.up * speed); // it holds on to its guest
            if (!told && hops == 2) { told = true; Hint("[Jump] in time with the bed: higher"); }
            if (hops == 7) Say("Pip's record is a hundred. Pip says so.", 3f);
        }

        static void Hint(string text) => Hud.Screen?.Hint(text, 4f);

        void Ends() { playing = false; hops = most = 0; }

        void Shape(float dt)
        {
            if (Mathf.Abs(squash.X) + Mathf.Abs(squash.V) > 0.0006f)
            {
                squash.Step(dt, 330f, 9f);
                float s = Mathf.Clamp(squash.X * 2.4f, -0.5f, 0.35f), tall = 1f + s, wide = 1f - 0.12f * s;
                Vector3 up = mattress.InverseTransformDirection(model.up), way = new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z));
                mattress.localScale = Vector3.Scale(size, new Vector3(Mathf.Lerp(wide, tall, way.x), Mathf.Lerp(wide, tall, way.y), Mathf.Lerp(wide, tall, way.z)));
            }
            if (Mathf.Abs(fluff.X) + Mathf.Abs(fluff.V) < 0.0006f) return;
            fluff.Step(dt, 90f, 6f);
            pillow.Shift(Vector3.up * Mathf.Max(0f, fluff.X));
            pillow.Turn(Quaternion.Euler(fluff.X * 60f, fluff.X * 25f, 0f));
        }

        protected override void Greet() { squash.V -= 0.7f; fluff.V += 0.4f; }
        public override void Bump(Vector3 point, Vector3 velocity) { squash.V -= 1.4f; Sfx.Play("bed_spring", point, 0.3f, 1.2f, 14f); }
        protected internal override void StartOver() => Ends();
    }

    /// <summary>A spinning top. It sings while it stands upright, starts to nod, staggers and falls over.</summary>
    [DisallowMultipleComponent]
    public sealed class SpinningTop : RoomThing
    {
        const float Full = 46f; // turns of the hand, in radians per second
        const float Down = 48f; // how far it leans when it lies on its side

        Part body;
        ISoundLoop hum;
        float w, turned, nod, lean, fallen = 1f, goal = 1f, side;

        public override float Closely => 4.5f;
        public override string Prompt => w > 8f ? "Give it another turn" : "Spin the top";
        public override Vector3 Focus => transform.position + Vector3.up * 0.14f;
        protected internal override bool Busy => w > 0f;

        void Start() { body = Piece("top"); Pose(); }

        public override void Interact(IPlayer player) => Touch(player, transform.position + Vector3.up * 0.13f, Spin);

        void Spin()
        {
            w = Full * Random.Range(0.92f, 1.05f);
            goal = 0f;
            Sfx.Play("crank", transform.position, 0.3f, 1.6f, 9f);
        }

        protected override void Tick(float dt)
        {
            if (w <= 0f && Mathf.Abs(fallen - goal) < 0.001f) return;
            fallen = Mathf.MoveTowards(fallen, goal, dt * (goal > 0.5f ? 3.4f : 6f));
            if (w > 0f)
            {
                w = Mathf.Max(0f, w - dt * (1.7f + 0.03f * w));
                float slow = 1f - Mathf.Clamp01(w / Full);
                lean = 1.5f + 24f * slow * slow * slow;
                nod += dt * Mathf.Lerp(1.2f, 7.5f, slow * slow);
                turned = Mathf.Repeat(turned + w * dt * Mathf.Rad2Deg, 360f);
                hum ??= Sfx.Loop("top_hum", transform, 0f, 9f);
                hum.Volume = 0.42f * Mathf.Clamp01(w / 12f) * (1f - 0.35f * slow);
                hum.Pitch = 0.72f + 0.42f * w / Full;
                if (w < 7.5f)
                {
                    w = 0f;
                    goal = 1f;
                    side = nod;
                    Quiet();
                    Sfx.Play("marble_drop", transform.position, 0.5f, 0.6f, 10f);
                }
            }
            Pose();
        }

        // It leans one way, that way goes round, and it turns about itself all the while.
        void Pose()
        {
            float a = fallen > 0f && w <= 0f ? Mathf.Lerp(lean, Down, Ease(fallen)) : Mathf.Lerp(lean, Down, fallen), way = w > 0f ? nod : side;
            Vector3 axis = new Vector3(Mathf.Cos(way), 0f, Mathf.Sin(way));
            body.Turn(Quaternion.AngleAxis(a, axis) * Quaternion.Euler(0f, turned, 0f));
        }

        void Quiet() { hum?.Dispose(); hum = null; }
        protected override void OnDisable() { Quiet(); base.OnDisable(); }
        protected internal override void FellAsleep() => Quiet();
        protected internal override void StartOver() { w = 0f; goal = fallen = 1f; Quiet(); if (body.Exists) Pose(); }
    }

    /// <summary>The slate where the games of tag are counted. Pip's side is full. The other side is yours.</summary>
    [DisallowMultipleComponent]
    public sealed class TagSlate : RoomThing
    {
        const string Count = "tagged";
        const int Rows = 4, Most = 40;
        Transform marks;
        int shown = -1;
        float wide = 0.7f, high = 0.45f;

        /// <summary>How often Pip has been caught.</summary>
        internal static int Caught => Mathf.RoundToInt(PersonalBest.Of(Count));
        internal static void OneMore() => PersonalBest.Beat(Count, Caught + 1);

        public override float Closely => 6f;
        public override string Prompt => "Look at the slate";
        public override Vector3 Focus => transform.position;

        void Start()
        {
            if (HomeSpots.Find(Home.Id, "slate", out var s)) { wide = s.Get(0, wide); high = s.Get(1, high); }
        }

        public override void Interact(IPlayer player)
        {
            player.LookAt(transform.position, 1.5f);
            int n = Caught;
            Say(n == 0 ? "Pip keeps the score. Your side is still empty." : n == 1 ? "One for you. The other side is Pip's." : $"{n} for you. The other side is Pip's.");
        }

        protected override void Tick(float dt)
        {
            int n = Mathf.Min(Caught, Most);
            if (n == shown) return;
            shown = n;
            if (marks != null) { Destroy(marks.GetComponent<MeshFilter>().sharedMesh); Destroy(marks.gameObject); }
            var m = new PlayMesh();
            var dice = new System.Random(7);
            float x = wide * 0.5f, y = high * 0.5f;
            // A head with a cap for Pip, a head with a scarf for the player, a line between them.
            Head(m, dice, new Vector2(-x * 0.52f, y * 0.62f), false);
            Head(m, dice, new Vector2(x * 0.48f, y * 0.62f), true);
            Stroke(m, dice, new Vector2(0f, y * 0.88f), new Vector2(0.004f, -y * 0.88f), 0.005f);
            Tally(m, dice, -x * 0.92f, -0.02f * x, y * 0.22f, 37);
            Tally(m, dice, x * 0.10f, x * 0.95f, y * 0.22f, n);
            var r = PlayMesh.Show("Chalk", m.Finish("Chalk marks"), RoomPaint.Of("chalk", new Color(0.93f, 0.92f, 0.88f), 0.05f), transform);
            marks = r.transform;
            marks.localPosition = Vector3.forward * 0.004f;
        }

        // Four strokes and one across.
        static void Tally(PlayMesh m, System.Random dice, float left, float right, float from, int n)
        {
            const float Gap = 0.0135f, High = 0.036f;
            float group = Gap * 5.6f;
            int across = Mathf.Max(1, Mathf.FloorToInt((right - left) / group));
            for (int i = 0; i < n; i++)
            {
                int g = i / 5, k = i % 5, row = g / across;
                if (row >= Rows + 1) return;
                Vector2 at = new Vector2(left + g % across * group, from - row * (High + 0.012f));
                if (k < 4) Stroke(m, dice, at + new Vector2(k * Gap, 0f), at + new Vector2(k * Gap + 0.002f, -High), 0.0042f);
                else Stroke(m, dice, at + new Vector2(-0.006f, -High * 0.8f), at + new Vector2(Gap * 3.6f, -High * 0.2f), 0.0042f);
            }
        }

        static void Head(PlayMesh m, System.Random dice, Vector2 c, bool scarf)
        {
            const float r = 0.026f;
            Vector2 last = c + new Vector2(r, 0f);
            for (int i = 1; i <= 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f;
                Vector2 p = c + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 1.05f);
                Stroke(m, dice, last, p, 0.004f);
                last = p;
            }
            if (scarf)
            {
                Stroke(m, dice, c + new Vector2(-0.022f, -0.028f), c + new Vector2(0.024f, -0.030f), 0.008f);
                Stroke(m, dice, c + new Vector2(0.018f, -0.030f), c + new Vector2(0.052f, -0.044f), 0.007f);
            }
            else
            {
                Stroke(m, dice, c + new Vector2(-0.026f, 0.012f), c + new Vector2(0.026f, 0.014f), 0.006f);
                Stroke(m, dice, c + new Vector2(0.020f, 0.012f), c + new Vector2(0.044f, 0.008f), 0.006f);
                Stroke(m, dice, c + new Vector2(-0.010f, -0.008f), c + new Vector2(0.012f, -0.009f), 0.003f);
            }
        }

        // One line of chalk, seen from +Z: x runs to the left of whoever looks at it, so it is turned round here.
        static void Stroke(PlayMesh m, System.Random dice, Vector2 a, Vector2 b, float thick)
        {
            float J() => ((float)dice.NextDouble() - 0.5f) * 0.0022f;
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x) * thick * 0.5f;
            Vector3 P(Vector2 p) => new Vector3(-(p.x + J()), p.y + J(), 0f);
            Vector3 p0 = P(a + n), p1 = P(a - n), p2 = P(b - n), p3 = P(b + n);
            m.Face(p0, p1, p2, p3);
            m.Face(p3, p2, p1, p0); // whichever way round the line was drawn
        }
    }
}
