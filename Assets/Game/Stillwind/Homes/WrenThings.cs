using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Wren's rocking chair. It rolls on its runners the way a real one does. W and S lean into it, and left alone it goes on breathing a little.</summary>
    [DisallowMultipleComponent]
    public sealed class RockingChair : Seat
    {
        const float Own = 3.2f, Farthest = 0.25f; // how fast it swings by itself, and the most it leans, in radians
        internal static float Runner = 1.10f;      // radius of its runners

        Sway roll;
        Vector3 rest;
        Quaternion upright;
        float quiet;
        bool ahead, told;

        /// <summary>Where somebody's hips are in it. It goes to and fro with the chair.</summary>
        internal Transform Lap { get; private set; }
        /// <summary>Wren sits in it.</summary>
        internal bool Taken;

        public override string Prompt => "Sit in the rocking chair";
        public override bool Available => base.Available && !Taken;
        public override Vector3 Focus => transform.position + Vector3.up * 0.85f;
        protected override bool WalksOff => false;
        protected override bool BothHands => false; // a cup of tea may come along
        protected override string SitSound => "chair_rock";
        protected internal override bool Busy => base.Busy || Taken || Mathf.Abs(roll.X) + Mathf.Abs(roll.V) > 0.004f;

        internal static RockingChair Make(Home home)
        {
            var model = home.Piece("rocker", true);
            if (!model.Exists || !HomeSpots.Find(home.Id, "rocker_seat", out var s)) return null;
            var chair = home.Put<RockingChair>(model.T.position, home.Facing(s), "Rocking chair");
            model.T.SetParent(chair.transform, true);
            Vector3 at = chair.transform.InverseTransformPoint(home.World(s));
            chair.places = new[] { new Vector4(at.x, at.y, at.z, 0f) };
            chair.Lap = new GameObject("Lap").transform;
            chair.Lap.SetParent(chair.transform, false);
            chair.Lap.localPosition = at;
            return chair;
        }

        protected override void Start()
        {
            base.Start();
            rest = transform.localPosition;
            upright = transform.localRotation;
        }

        protected override void SatDown(IPlayer player)
        {
            roll.V -= 0.32f;
            if (told) return;
            told = true;
            Hint("[Move] forward and back: lean", 6f);
        }

        protected override void Live(float dt)
        {
            float big = Mathf.Sqrt(roll.X * roll.X + roll.V * roll.V / (Own * Own)), goal = Taken ? 0.075f : 0f;
            if (Ridden && Settled)
            {
                float lean = Rider.RawInput.y;
                goal = Mathf.Abs(lean) > 0.3f ? 0.21f : 0.045f;
                roll.V += lean * 0.5f * dt;
            }
            if (goal > big) roll.V += (roll.V >= 0f ? 0.5f : -0.5f) * Mathf.Clamp01((goal - big) / 0.05f) * dt; // legs that push at the right moment
            if (goal <= 0f && big < 0.002f) { if (big > 0f) { roll = default; Place(); } return; }
            roll.Step(dt, Own * Own, Ridden || Taken ? 0.16f : 0.55f);
            if (Mathf.Abs(roll.X) > Farthest) { roll.X = Mathf.Clamp(roll.X, -Farthest, Farthest); roll.V *= -0.3f; }
            Place();
            quiet -= dt;
            if (roll.V > 0f == ahead) return;
            ahead = !ahead;
            if (big < 0.02f || quiet > 0f) return;
            quiet = 0.5f;
            Sfx.Play(ahead ? "chair_rock_1" : "chair_rock_2", transform.position, Mathf.Clamp01(0.10f + big * 2.4f), Vary(0.04f), 14f);
        }

        // The runners roll over the boards without sliding: the chair wanders a little with every swing.
        void Place()
        {
            float a = roll.X;
            transform.localPosition = rest + upright * new Vector3(0f, Runner * (1f - Mathf.Cos(a)), Runner * (a - Mathf.Sin(a)));
            transform.localRotation = upright * Quaternion.Euler(a * Mathf.Rad2Deg, 0f, 0f);
        }

        protected override void Greet() { if (!Ridden) roll.V += 0.18f; }
        public override void Bump(Vector3 point, Vector3 velocity) => roll.V += Mathf.Clamp(Vector3.Dot(velocity, transform.forward) * 0.15f, -0.7f, 0.7f);
        protected internal override void StartOver() { base.StartOver(); roll = default; Place(); }
    }

    /// <summary>The tall clock tells the island's time. Whoever holds on to its hands and turns takes the sun along with them.</summary>
    [DisallowMultipleComponent]
    public sealed class TallClock : RoomThing
    {
        const float Tick_ = 1f; // seconds between tick and tock

        Part pendulum, hour, minute, whale;
        Vector3 face, over, down;
        float beat, hurry, shown = -1f, kick, whirl = -1f, gong;
        int strokes, last = -1;
        bool wish, tock;

        public override float Closely => 4f;
        public override string Prompt => "Turn the hands";
        public override InteractMode Mode => InteractMode.Hold;
        public override float HoldSeconds => 9999f;
        public override float HoldProgress => Mathf.Clamp01(hurry / Seat.Fastest);
        public override Vector3 Focus => transform.position;
        public override Vector3 Label => transform.position + Vector3.down * 0.45f + transform.forward * 0.1f;
        protected internal override bool Busy => hurry > 0f || strokes > 0 || whirl >= 0f;

        void Start()
        {
            pendulum = Piece("clock_pendulum");
            hour = Piece("clock_hour");
            minute = Piece("clock_minute");
            whale = Piece("clock_whale", false);
            face = Home.transform.InverseTransformDirection(transform.forward);
            over = Vector3.Cross(Vector3.up, face).normalized;
            down = face;
            Show(Clock.Hour);
        }

        public override void Interact(IPlayer player) { }

        public override void Holding(IPlayer player, float progress)
        {
            if (Clock.Paused) return;
            wish = true;
            // The finger goes round with the long hand.
            float a = Clock.Hour % 1f * Mathf.PI * 2f;
            Vector3 side = Home.transform.TransformDirection(over);
            player.Reach(transform.position + (Vector3.up * Mathf.Cos(a) - side * Mathf.Sin(a)) * 0.10f + transform.forward * 0.03f);
        }

        protected override void Tick(float dt)
        {
            bool was = hurry > 0f;
            if (was || wish) Seat.Hasten(ref hurry, wish, dt);
            wish = false;

            beat += dt * (1f + 5f * hurry);
            while (beat >= Tick_)
            {
                beat -= Tick_;
                tock = !tock;
                kick = 1f;
                Sfx.Play(tock ? "clock_tick_2" : "clock_tick_1", transform.position + Vector3.down * 0.6f, 0.34f, Vary(0.015f), 9f);
            }
            pendulum.Turn(Quaternion.AngleAxis((tock ? -1f : 1f) * 5.5f * Mathf.Cos(beat / Tick_ * Mathf.PI), down));

            // The long hand moves with every tick, and a little too far at first.
            float goal = Clock.Hour;
            if (shown < 0f || Mathf.Abs(goal - shown) > 1f) shown = goal;
            kick = Mathf.MoveTowards(kick, 0f, dt * 5f);
            if (hurry > 0f) shown = goal; else if (kick > 0f) shown = Mathf.Lerp(shown, goal, 1f - Mathf.Exp(-dt * 26f));
            Show(shown + (hurry > 0f ? 0f : 0.004f * Mathf.Sin(kick * Mathf.PI * 3f) * kick));

            int now = Mathf.FloorToInt(goal);
            if (now != last)
            {
                if (last >= 0)
                {
                    strokes = now % 12 == 0 && hurry <= 0f ? 3 : 1;
                    gong = 0f;
                    whirl = 0f;
                }
                last = now;
            }
            if (strokes > 0 && (gong -= dt) <= 0f)
            {
                strokes--;
                gong = 1.3f;
                Sfx.Play("clock_strike", transform.position + Vector3.down * 0.4f, 0.6f, 1f, 16f);
            }
            if (whirl < 0f) return;
            whirl += dt / 2.6f;
            float e = Ease(whirl);
            whale.Turn(Quaternion.Euler(0f, 360f * e, 0f));
            whale.Shift(Vector3.up * (0.05f * Mathf.Sin(e * Mathf.PI)));
            if (whirl >= 1f) { whirl = -1f; whale.Turn(Quaternion.identity); whale.Shift(Vector3.zero); }
        }

        void Show(float h)
        {
            // Seen from the front it has to go round to the right.
            minute.Turn(Quaternion.AngleAxis(Mathf.Repeat(h, 1f) * 360f, face));
            hour.Turn(Quaternion.AngleAxis(Mathf.Repeat(h, 12f) * 30f, face));
        }

        protected override void OnDisable() { if (hurry > 0f) { hurry = 0f; Seat.Hasten(ref hurry, false, 0f); } base.OnDisable(); }
        protected internal override void StartOver() { last = -1; strokes = 0; shown = -1f; }
        public override void Bump(Vector3 point, Vector3 velocity) { strokes = Mathf.Max(strokes, 1); gong = 0f; }
    }

    /// <summary>A cup. Empty it is a cup; with tea in it, it steams, and it may come along: to the chair, to the door, to the end of the pier.</summary>
    public sealed class TeaCup : HandItem
    {
        Transform tea;
        Rigidbody body;
        SphereCollider ball;
        Vector3 rest;
        Quaternion stands;
        float full, chew, steam, wide = 0.034f, high = 0.075f, gone;
        int sips;
        bool loose;

        public bool Full => full > 0.02f;
        /// <summary>In its place on the table.</summary>
        internal bool Tidy => !loose && !Carried;
        public override string Prompt => Full ? "Take the tea" : "Take the cup";
        public override string HeldPrompt => Full ? "Sip the tea" : "Put the cup down";
        public override Vector3 Focus => transform.position + Vector3.up * 0.16f;
        public override float Range => 1.5f;
        protected override bool TapActs => true;
        protected override bool Packs => !Full;
        protected internal override float WakeRadius => 30f;
        protected internal override bool Busy => Carried || loose;

        internal static TeaCup Make(Home home)
        {
            var part = home.Piece("cup", true);
            if (!part.Exists) return null;
            var c = home.Put<TeaCup>(part.T.position, home.transform.rotation, "Cup");
            part.T.SetParent(c.transform, true);
            return c;
        }

        void Start()
        {
            rest = transform.localPosition;
            stands = transform.localRotation;
            if (Measure(transform, transform, out Bounds b)) { high = b.max.y; wide = Mathf.Min(b.extents.x, b.extents.z); }
            tea = ThingShapes.Draw("tea", RoomPaint.Disc, RoomPaint.Of("tea", new Color(0.42f, 0.17f, 0.05f), 0.9f, 0.4f), transform, false).transform;
            ball = gameObject.AddComponent<SphereCollider>();
            ball.radius = Mathf.Max(0.03f, wide * 0.95f);
            ball.center = Vector3.up * high * 0.5f;
            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 0.25f;
            body.angularDamping = 5f;
            Still();
            Level(0f);
        }

        void Still()
        {
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            body.detectCollisions = false;
            loose = false;
        }

        /// <summary>0 empty, 1 full.</summary>
        internal void Level(float to)
        {
            full = to;
            sips = 0;
            Fill();
        }

        void Fill()
        {
            tea.gameObject.SetActive(full > 0.02f);
            float up = Mathf.Lerp(0.18f, 0.80f, full);
            tea.localPosition = Vector3.up * (high * up);
            float r = wide * Mathf.Lerp(0.52f, 0.72f, full);
            tea.localScale = new Vector3(r, 1f, r);
        }

        /// <summary>Where the tea should go.</summary>
        internal Vector3 Mouth => transform.TransformPoint(Vector3.up * high);

        protected override Vector3 Toss(Vector3 aim, float charge) => aim * Mathf.Lerp(3f, 9f, charge) + Vector3.up * 1.2f;
        protected override void Taken() => Still();
        protected override void Thrown(Vector3 from, Vector3 velocity) => Free(velocity);

        protected override void Dropped(Vector3 at)
        {
            transform.position = at;
            if (Room != null && Home.Now == Room && (Room.Things.TransformPoint(rest) - at).sqrMagnitude < 2.6f) { Back(); Sfx.Play("marble_drop", transform.position, 0.3f, 0.7f, 10f); return; }
            Free(Vector3.up * 0.5f);
        }

        void Free(Vector3 velocity)
        {
            if (Full) { Fx.Play(FxKind.Splash, Mouth, Vector3.up, 0.3f, new Color(0.7f, 0.42f, 0.2f)); Level(0f); }
            loose = true;
            gone = 0f;
            body.isKinematic = false;
            body.detectCollisions = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;
            body.angularVelocity = Random.insideUnitSphere * 5f;
        }

        // A cup knows where it belongs.
        void Back()
        {
            Still();
            transform.SetParent(Room.Things, false);
            transform.localPosition = rest;
            transform.localRotation = stands;
        }

        protected override void Act(IPlayer player)
        {
            if (!Full) { Drop(); return; }
            if (chew > 0f) return;
            chew = 0.9f;
            Cam.Rig?.Regard(player.Position + player.Forward * 0.25f + Vector3.up * 1.15f, 1.7f, 62f); // from behind one only sees a backpack
        }

        protected override void Tick(float dt)
        {
            if (Full && (steam -= dt) <= 0f)
            {
                steam = Random.Range(0.35f, 0.6f);
                Fx.Play(FxKind.Smoke, Mouth, Vector3.up, 0.09f, new Color(1f, 1f, 1f, 0.35f));
            }
            if (chew > 0f) Sip(dt);
            if (!loose) return;
            gone += dt;
            if (gone < 6f || !Player.Exists) return;
            bool away = Home.Now != Room || (Player.Current.Position - transform.position).sqrMagnitude > 9f;
            if (away || gone > 25f) { Fx.Play(FxKind.Sparkle, transform.position, Vector3.up, 0.3f); Back(); }
        }

        void Sip(float dt)
        {
            if (!Carried || !Player.Exists) { chew = 0f; return; }
            var p = Player.Current;
            float t = 1f - (chew -= dt) / 0.9f, up = Mathf.Sin(Mathf.Clamp01(t * 1.15f) * Mathf.PI);
            if (p.Head != null) p.Reach(p.Head.position + p.Forward * (0.20f + 0.10f * (1f - up)) + Vector3.down * (0.15f + 0.14f * (1f - up)));
            if (chew > 0f) return;
            chew = 0f;
            Sfx.Play("splash_small", transform.position, 0.10f, 1.9f, 8f);
            sips++;
            int had = sips;
            Level(Mathf.Max(0f, 1f - had / 3f));
            sips = had;
            if (had < 3) return;
            Hud.Screen?.Caption("Smoke, honey and a little bit of sea.", 3f);
            Progress.Set("had_tea");
        }

        // Upright, whatever the arm does.
        void LateUpdate()
        {
            if (!Carried || !Player.Exists) return;
            Vector3 f = Flat(Player.Current.Forward);
            if (f.sqrMagnitude < 0.01f) return;
            float t = chew > 0f ? Mathf.Sin(Mathf.Clamp01((1f - chew / 0.9f) * 1.15f) * Mathf.PI) : 0f;
            transform.rotation = Quaternion.LookRotation(f, Vector3.up) * Quaternion.Euler(-38f * t * t, 0f, 0f);
        }

        void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (Carried || speed < 0.6f || c.contactCount == 0) return;
            Sfx.Play("marble_drop", c.GetContact(0).point, Mathf.Clamp01(speed * 0.16f), 0.75f * Vary(0.1f), 18f);
        }

        protected internal override void FellAsleep() { if (!Carried && loose) Back(); }
        protected internal override void StartOver() { if (Carried) Drop(); if (loose || transform.parent != Room.Things) Back(); if (tea != null) Level(0f); }
    }

    /// <summary>The fire in the chimney and the kettle above it. A log makes it blaze, the kettle starts to grumble, then it sings, and then there is tea.</summary>
    [DisallowMultipleComponent]
    public sealed class Hearth : Mount
    {
        const float Boils = 13f, Burns = 95f; // seconds until it sings, and how long a log lasts

        internal TeaCup Cup;
        Fire fire;
        ISoundLoop crackle, rattle;
        Part kettle, lid;
        Vector3 spout, way, stand, lift, above; // above: from the kettle's pivot to its lid
        float log, level = 0.3f, heat, sing, steam, spark, tilt, poured, lidAt, hop;
        bool pouring, flowing, cosy, told;
        LineRenderer stream;
        Transform handR, handL;

        bool Sings => heat >= 1f;
        bool WithCup => Cup != null && Cup.Carried && !Cup.Full;
        bool Drinks => Cup != null && Cup.Carried && Cup.Full; // then the same button is for sipping
        public override string Prompt => heat > 0.55f && WithCup ? "Pour some tea" : heat > 0.55f ? "Quiet the kettle" : "Put a log on the fire";
        public override bool Available => base.Available && !pouring && (heat > 0.55f ? WithCup || Sings || cosy && !Drinks : log < Burns * 0.55f && !Drinks);
        public override float Range => 1.9f;
        protected override bool BothHands => false;
        public override Vector3 Focus => heat > 0.55f && kettle.Exists ? kettle.T.position + Vector3.up * 0.25f : transform.position + Vector3.up * 0.25f;
        protected internal override float WakeRadius => 14f;
        /// <summary>Somebody has fed it lately.</summary>
        internal bool Blazing => log > 0f;

        void Start()
        {
            fire = new Fire(transform, Vector3.zero, 0.46f, 4, 3.4f, 5.5f, 1.3f) { Away = transform.forward * 0.35f };
            kettle = Room.Piece("kettle", true);
            lid = Room.Piece("kettle_lid");
            if (lid.Exists && kettle.Exists) above = Room.transform.InverseTransformVector(lid.T.position - kettle.T.position);
            if (!Room.Spot("kettle_spout", out spout, out var q)) { spout = transform.position + Vector3.up * 0.5f; q = transform.rotation; }
            way = q * Vector3.forward;
            lift = Room.transform.InverseTransformDirection(way);
            handR = Point("hand_r", transform);
            handL = Point("hand_l", transform);
            stand = Flat(spout + way * 0.14f + transform.forward * 0.52f) + Vector3.up * Room.transform.TransformPoint(Room.Floor).y;
        }

        public override void Interact(IPlayer player)
        {
            if (heat <= 0.55f) { Touch(player, transform.position + Vector3.up * 0.12f, Feed); return; }
            if (!WithCup)
            {
                Touch(player, kettle.T.position + Vector3.up * 0.2f, Calm);
                return;
            }
            pouring = true;
            poured = 0f;
            Vector3 cup = spout + way * 0.07f + Vector3.down * 0.24f; // where the spout is once the kettle has tilted
            handR.SetPositionAndRotation(cup, Quaternion.LookRotation(-transform.forward, Vector3.up));
            handL.position = kettle.T.position + Vector3.up * 0.26f + transform.forward * 0.02f;
            TakeHold(player, PlayerPose.Stand, transform, stand, Quaternion.LookRotation(-transform.forward, Vector3.up), handR, handL);
            Frame(2.6f, 1.25f, 58f);
        }

        void Feed()
        {
            log = Burns;
            level = Mathf.Max(level, 0.6f);
            Sfx.Play("wood_creak", transform.position, 0.3f, 0.7f, 12f);
            Sfx.Play("fire_start", transform.position, 0.6f, 1.15f * Vary(), 18f);
            Fx.Play(FxKind.Embers, transform.position + Vector3.up * 0.1f, Vector3.up, 2.2f);
        }

        void Calm()
        {
            heat = 0.4f;
            Sfx.Play("kettle_rattle", kettle.T.position, 0.4f, 1.2f, 10f);
            Fx.Play(FxKind.Smoke, spout, Vector3.up, 0.5f, new Color(1f, 1f, 1f, 0.5f));
            if (told) return;
            told = true;
            if (Cup != null && !Cup.Carried) Hud.Screen?.Caption(Cup.Tidy ? "There is a cup on the small table." : "The cup is still where you put it.", 3.5f);
        }

        protected override void Ride(float dt)
        {
            if (Since < 0.55f) return;
            poured += dt;
            tilt = 34f * Ease(poured / 0.55f) * (1f - Ease((poured - 2.3f) / 0.5f));
            if (Cup == null || !Cup.Carried) { Done(); return; }
            bool on = poured > 0.45f && poured < 2.35f;
            if (on && !flowing) Sfx.Play("pour_tea", spout, 0.7f, 1f, 12f);
            flowing = on;
            Rider.LookAt(Cup.Mouth, 0.3f);
            if (on) Cup.Level(Mathf.Clamp01((poured - 0.6f) / 1.7f));
            if (poured < 3f) return;
            Cup.Level(1f);
            Done();
            if (told && Progress.Has("had_tea")) return;
            told = true;
            Hint("[Interact] sip the tea. In the chair: tap [Use].", 6f);
        }

        void Done()
        {
            flowing = false;
            heat = 0.45f;
            Vector3 back = Rider.Position + transform.forward * 0.45f;
            if (Stand(back + Vector3.up * 0.3f, out Vector3 feet, transform) && Fits(feet)) StepOff(feet, Yaw(-transform.forward), 0.4f, 0.03f);
            else if (WayOut(Rider.Position, Yaw(transform.forward), 0.6f, out feet)) StepOff(feet, Yaw(-transform.forward), 0.4f, 0.03f);
            else LetGo();
        }

        protected override void Left() { pouring = flowing = false; }

        protected override void Live(float dt)
        {
            log = Mathf.Max(0f, log - dt);
            float goal = log > 0f ? Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(log / 30f)) : 0.3f;
            level = Mathf.MoveTowards(level, goal, dt * (goal > level ? 0.45f : 0.06f));
            fire.Level = level * (1f + 0.05f * Mathf.Sin(Time.time * 7.3f) + 0.04f * Mathf.Sin(Time.time * 11.9f));
            if (Room.Light != null) Room.Light.Hearth = level;
            crackle ??= Sfx.Loop("fire_crackle", transform, 0f, 12f);
            crackle.Volume = 0.15f + 0.45f * level;
            cosy = level > 0.45f;
            if ((spark -= dt) <= 0f)
            {
                spark = Random.Range(2.5f, 7f) / Mathf.Max(level, 0.3f);
                Fx.Play(FxKind.Embers, transform.position + Vector3.up * 0.15f, Vector3.up, 0.5f + level);
            }

            // First it grumbles, then it sings.
            heat = Mathf.Clamp(heat + (cosy ? dt / Boils : -dt / 60f), 0f, 1.02f);
            float grumble = Mathf.InverseLerp(0.42f, 1f, heat);
            if (grumble > 0f || rattle != null)
            {
                rattle ??= Sfx.Loop("kettle_rattle", transform, 0f, 9f);
                rattle.Volume = grumble * (pouring ? 0.15f : 0.5f);
                rattle.Pitch = 0.9f + 0.25f * grumble;
            }
            if (Sings && !pouring && (sing -= dt) <= 0f) { sing = 6.5f; Sfx.Play("kettle_whistle", spout, 0.5f, Vary(0.02f), 14f); }
            if (!Sings) sing = Mathf.Min(sing, 0.2f);
            if (grumble > 0f && (steam -= dt) <= 0f)
            {
                steam = Mathf.Lerp(0.5f, 0.11f, grumble);
                Fx.Play(FxKind.Smoke, spout, (way + Vector3.up * 1.4f).normalized, 0.10f + 0.16f * grumble, new Color(1f, 1f, 1f, 0.25f + 0.25f * grumble));
            }
            lidAt += dt * (14f + 9f * grumble);
            hop = grumble * grumble * Mathf.Max(0f, Mathf.Sin(lidAt)) * Mathf.PerlinNoise(Time.time * 5f, 2f);
            var over = Quaternion.AngleAxis(tilt, Vector3.Cross(Vector3.up, lift));
            if (!pouring) tilt = Mathf.MoveTowards(tilt, 0f, dt * 60f);
            kettle.Turn(over * Quaternion.Euler(0f, 0f, 1.2f * grumble * Mathf.Sin(lidAt * 0.7f)));
            if (lid.Exists && kettle.Exists)
            {
                // The lid goes along with the kettle: it turns about the same point.
                lid.Turn(over * Quaternion.Euler(4f * hop * Mathf.Sin(lidAt * 0.37f), 0f, 5f * hop));
                lid.Shift(over * above - above + Vector3.up * (0.014f * hop));
            }
            Pour();
        }

        void Pour()
        {
            if (!flowing || Cup == null) { if (stream != null && stream.enabled) stream.enabled = false; return; }
            if (stream == null)
            {
                stream = ThingShapes.Line("Tea", transform, "paper", 0.011f, 9);
                stream.sharedMaterial = RoomPaint.Of("tea", new Color(0.42f, 0.17f, 0.05f), 0.9f, 0.4f);
            }
            stream.enabled = true;
            // The spout has tipped forward and down with the kettle.
            Vector3 pivot = kettle.T.position, q = pivot + Quaternion.AngleAxis(tilt, Vector3.Cross(Vector3.up, way)) * (spout - pivot);
            Vector3 to = Cup.Mouth + Vector3.down * 0.035f, flat = Flat(to - q);
            for (int i = 0; i < 9; i++)
            {
                float t = i / 8f;
                Vector3 p = q + flat * Mathf.Sqrt(t);
                p.y = Mathf.Lerp(q.y, to.y, t);
                stream.SetPosition(i, p);
            }
        }

        protected internal override void WokeUp() { if (fire != null) fire.Follow(); }

        void Hush() { crackle?.Dispose(); crackle = null; rattle?.Dispose(); rattle = null; }
        protected internal override void FellAsleep() => Hush();

        protected override void OnDisable()
        {
            Hush();
            fire?.Forget();
            if (fire != null) fire.Level = 0f;
            if (Room != null && Room.Light != null) Room.Light.Hearth = 0f;
            base.OnDisable();
        }

        protected override void Greet() => Fx.Play(FxKind.Embers, transform.position + Vector3.up * 0.15f, Vector3.up, 0.6f);
        protected internal override void StartOver() { base.StartOver(); log = heat = 0f; level = 0.3f; }
    }

    /// <summary>A ball of wool. It rolls where it is pushed, leaves its thread behind, and can be wound up again.</summary>
    [DisallowMultipleComponent]
    public sealed class WoolBall : RoomThing
    {
        const float Round = 0.11f, Step = 0.09f;
        readonly List<Vector3> path = new List<Vector3>(160);
        readonly RaycastHit[] hits = new RaycastHit[8];
        Transform ball;
        LineRenderer thread;
        Vector3 v, rest, seen;
        Quaternion stands;
        bool winding, first = true;

        public override string Prompt => path.Count > 14 && v.sqrMagnitude < 0.02f ? "Wind up the wool" : "Roll the ball of wool";
        public override bool Available => base.Available && !winding;
        public override Vector3 Focus => ball != null ? ball.position + Vector3.up * 0.15f : transform.position;
        protected internal override bool Busy => winding || v.sqrMagnitude > 0.0001f;

        void Start()
        {
            ball = Home.Holder("wool", Home.Things);
            if (ball == null) return;
            rest = ball.localPosition;
            stands = ball.localRotation;
            thread = ThingShapes.Line("Thread", Home.Things, "cloth_mustard", 0.014f, 2);
            thread.alignment = LineAlignment.View;
            Begin();
        }

        void Begin()
        {
            path.Clear();
            path.Add(ball.position + Vector3.down * (Round - 0.012f));
            Draw();
        }

        public override void Interact(IPlayer player)
        {
            if (ball == null) return;
            bool wind = path.Count > 14 && v.sqrMagnitude < 0.02f;
            Vector3 way = Flat(ball.position - player.Position);
            if (way.sqrMagnitude < 0.01f) way = player.Forward;
            seen = way.normalized;
            Touch(player, ball.position, wind ? (System.Action)Wind : Roll);
        }

        void Wind() { winding = true; v = Vector3.zero; Sfx.Play("jump_cloth", ball.position, 0.3f, 1.3f, 10f); }

        void Roll()
        {
            v = seen * 2.6f;
            Sfx.Play("jump_cloth", ball.position, 0.25f, 1.5f * Vary(), 10f);
        }

        protected override void Tick(float dt)
        {
            if (ball == null) return;
            transform.position = ball.position; // so that it is found where it is
            if (winding) { Rewind(dt); return; }
            // A foot that comes by takes it along.
            if (Player.Exists)
            {
                var p = Player.Current;
                Vector3 d = Flat(ball.position - p.Position);
                float speed = Flat(p.Velocity).magnitude;
                if (p.State == MoveState.Ground && d.sqrMagnitude < 0.36f * 0.36f && speed > 0.5f && Vector3.Dot(p.Velocity, d) > 0f && v.magnitude < speed)
                    v = (d.normalized + Flat(p.Velocity).normalized * 0.6f).normalized * Mathf.Min(speed * 0.95f + 0.5f, 3.4f);
            }
            float fast = v.magnitude;
            if (fast < 0.05f) { v = Vector3.zero; return; }
            v = v / fast * Mathf.Max(0f, fast - dt * (0.55f + fast * 0.35f));
            Vector3 step = v * dt, at = ball.position;
            int n = Physics.SphereCastNonAlloc(at + Vector3.up * 0.03f, Round * 0.8f, step.normalized, hits, step.magnitude + 0.03f, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Vector3 side = Flat(hits[i].normal);
                if (hits[i].distance <= 0f || side.sqrMagnitude < 0.2f || Vector3.Dot(side, v) >= 0f) continue;
                v = Vector3.Reflect(v, side.normalized) * 0.55f;
                step = Vector3.zero;
                break;
            }
            Vector3 to = at + step;
            if (!Home.Holds(to, -0.15f)) { v = -v * 0.4f; to = at; }
            ball.position = to;
            Spin(step);
            if ((path[path.Count - 1] - Low(to)).sqrMagnitude > Step * Step && path.Count < 158) { path.Add(Low(to)); Draw(); }
            else if (thread != null) thread.SetPosition(path.Count, Low(to));
            if (first && path.Count > 60) { first = false; Say("That is a lot of wool for one ball."); }
        }

        Vector3 Low(Vector3 p) => p + Vector3.down * (Round - 0.012f);
        void Spin(Vector3 step) { if (step.sqrMagnitude > 1e-8f) ball.rotation = Quaternion.AngleAxis(step.magnitude / Round * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, step.normalized)) * ball.rotation; }

        // Back the way it came, picking up its thread.
        void Rewind(float dt)
        {
            float go = dt * 3.2f;
            Vector3 at = ball.position;
            while (go > 0f && path.Count > 1)
            {
                Vector3 goal = path[path.Count - 1] + Vector3.up * (Round - 0.012f), d = goal - at;
                float far = d.magnitude;
                if (far > go) { at += d / far * go; Spin(d / far * go); go = 0f; }
                else { at = goal; Spin(d); go -= far; path.RemoveAt(path.Count - 1); }
            }
            ball.position = at;
            Draw();
            if (path.Count > 1) return;
            winding = false;
            Sfx.Play("pick_up", at, 0.35f, 1.2f, 10f);
        }

        void Draw()
        {
            if (thread == null) return;
            thread.positionCount = path.Count + 1;
            for (int i = 0; i < path.Count; i++) thread.SetPosition(i, path[i]);
            thread.SetPosition(path.Count, Low(ball.position));
        }

        protected internal override void StartOver()
        {
            if (ball == null) return;
            v = Vector3.zero;
            winding = false;
            ball.localPosition = rest;
            ball.localRotation = stands;
            transform.position = ball.position;
            Begin();
        }
    }

    /// <summary>The scarf Wren knits for the whale. It has been growing for a while.</summary>
    [DisallowMultipleComponent]
    public sealed class GiantScarf : RoomThing
    {
        Part fold;
        Vector3 axis;
        Sway lift;
        int times;

        public override string Prompt => "Lift the scarf";
        public override Vector3 Focus => transform.position + Vector3.up * 0.1f;
        protected internal override bool Busy => Mathf.Abs(lift.X) + Mathf.Abs(lift.V) > 0.01f;

        void Start()
        {
            fold = Piece("scarf_fold", false);
            axis = Vector3.Cross(Vector3.up, Home.transform.InverseTransformDirection(transform.forward));
        }

        public override void Interact(IPlayer player) => Touch(player, transform.position, Up);

        void Up()
        {
            lift.V += 5.2f;
            Sfx.Play("jump_cloth", transform.position, 0.6f, 0.7f, 12f);
            Fx.Play(FxKind.Dust, transform.position + Vector3.up * 0.1f, Vector3.up, 0.5f, new Color(1f, 0.93f, 1f, 0.6f));
            if (Progress.Has(SkyWhaleScarf.Worn)) { Say("The next one. A tail gets cold too."); return; }
            if (Progress.Now.whaleAwake) { Say("It can finally be tried on."); Progress.Set(SkyWhaleScarf.Worn); return; } // and outside somebody large is wearing it
            Say((times++ % 3) switch
            {
                0 => "A hundred metres so far. Whales are wide.",
                1 => "One corner smells of the sea already.",
                _ => "The label says: do not wash in clouds.",
            });
        }

        protected override void Tick(float dt)
        {
            if (!Busy) return;
            lift.Step(dt, 46f, 7f);
            float a = Mathf.Max(0f, lift.X);
            fold.Turn(Quaternion.AngleAxis(-55f * a, axis)); // the front edge comes up, its back edge stays
            fold.Shift(Vector3.up * (0.05f * a));
        }

        protected override void Greet() => lift.V += 0.9f;
    }
}
