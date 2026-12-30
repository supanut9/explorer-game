using UnityEngine;

namespace Stillwind
{
    /// <summary>Juno's gramophone. Wind it up and it plays the island's tune with all its dust, until the spring runs down.</summary>
    [DisallowMultipleComponent]
    public sealed class Gramophone : RoomThing
    {
        const float Spring = 80f, Speed = 230f; // seconds one winding lasts, degrees per second of the record
        const string Tune = "title_loop";
        /// <summary>Where the arm has to go, in degrees from its rest: the rim of the record, and the end of the groove.</summary>
        internal static float Rim = 17.2f, End = 41.8f;

        Part record, arm, crank, horn;
        Transform mouth;
        ISoundLoop song, crackle;
        Vector3 shaft, grip; // the way the crank's shaft points out of the box, and the middle of its handle in the crank's own axes
        float left, wind, turned, speed, cranked, armAt, reach, note;
        int clicks;
        bool playing, told;

        public override float Closely => 5f;
        public override string Prompt => playing ? "Lift the needle" : "Wind up the gramophone";
        public override bool Available => base.Available && wind <= 0f;
        public override float Range => 1.7f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.12f;
        protected internal override bool Busy => playing || wind > 0f || speed > 1f || armAt > 0.1f;
        protected internal override float WakeRadius => 20f;

        void Start()
        {
            record = Piece("gramophone_record");
            arm = Piece("gramophone_arm");
            crank = Piece("gramophone_crank");
            horn = Piece("gramophone_horn", false);
            mouth = new GameObject("Horn's mouth").transform;
            mouth.SetParent(Home.Things, false);
            mouth.position = Home.Spot("gramophone_horn", out Vector3 at, out Quaternion q) ? at : transform.position + Vector3.up * 0.5f;
            mouth.rotation = q;
            shaft = Vector3.right;
            if (crank.Exists && Home.Spot("gramophone_crank", out Vector3 handle, out Quaternion way))
            {
                shaft = Home.transform.InverseTransformDirection(way * Vector3.forward);
                grip = crank.T.InverseTransformPoint(handle);
            }
        }

        public override void Interact(IPlayer player)
        {
            if (playing) { Touch(player, transform.position + Vector3.up * 0.06f, Stop); return; }
            Touch(player, crank.Exists ? crank.T.position : Focus, () => { wind = 1.7f; clicks = 0; });
        }

        void Stop()
        {
            if (!playing) return;
            playing = false;
            left = 0f;
            Sfx.Play("record_needle", transform.position, 0.4f, 1.2f, 10f);
            Quiet();
        }

        void Quiet() { song?.Dispose(); song = null; crackle?.Dispose(); crackle = null; }

        protected override void Tick(float dt)
        {
            if (wind > 0f)
            {
                wind -= dt;
                cranked = Mathf.Repeat(cranked + 640f * dt, 360f);
                crank.Turn(Quaternion.AngleAxis(cranked, shaft));
                if (1.7f - wind > clicks * 0.28f) { clicks++; Sfx.Play("crank", transform.position, 0.4f, 0.9f + clicks * 0.03f, 10f); }
                if (Player.Exists && crank.Exists && Time.time > reach) { reach = Time.time + 0.09f; Player.Current.Reach(crank.T.TransformPoint(grip)); }
                if (wind <= 0f) { left = Spring; playing = true; song = null; }
            }
            left = Mathf.Max(0f, left - dt);
            // A spring that runs down turns slower and slower.
            float force = playing ? Mathf.Clamp01(left / 7f) : 0f, goal = Speed * Mathf.Sqrt(force);
            speed = Mathf.MoveTowards(speed, goal, dt * 190f);
            if (speed > 0f) { turned = Mathf.Repeat(turned + speed * dt, 360f); record.Turn(Quaternion.Euler(0f, turned, 0f)); }

            float along = 1f - left / Spring, want = playing ? speed > Speed * 0.5f || song != null ? Mathf.Lerp(Rim, End, along) : 0f : 0f;
            armAt = Mathf.MoveTowards(armAt, want, dt * (song != null ? 60f : 42f));
            // It is lifted while it swings, and lies in the groove while it plays; a warped record rocks it.
            float lifted = song != null ? 0.0016f * Mathf.Sin(turned * Mathf.Deg2Rad) : armAt > 0.5f ? 0.014f : 0f;
            arm.Turn(Quaternion.Euler(0f, ArmWay * armAt, 0f));
            arm.Shift(Vector3.up * lifted);

            if (!playing) return;
            if (song == null)
            {
                if (armAt < Rim - 0.5f) return;
                Sfx.Play("record_needle", transform.position, 0.5f, 1f, 10f);
                song = Sfx.Loop(Tune, mouth, 0f, 17f);
                crackle = Sfx.Loop("record_crackle", mouth, 0f, 8f);
                if (!told) { told = true; Say("The island's own tune, from before you came."); }
            }
            float even = Mathf.Clamp(speed / Speed, 0.05f, 1f);
            song.Pitch = Mathf.Lerp(0.35f, 1f, even) * (1f + 0.004f * Mathf.Sin(turned * Mathf.Deg2Rad));
            song.Volume = 0.62f * Mathf.Clamp01(even * 1.6f - 0.1f);
            crackle.Volume = 0.30f * even;
            crackle.Pitch = Mathf.Lerp(0.6f, 1f, even);
            horn.Turn(Quaternion.Euler(0.35f * Mathf.Sin(Time.time * 7.5f) * even, 0f, 0.3f * Mathf.Sin(Time.time * 5.2f) * even));
            if ((note -= dt) <= 0f)
            {
                note = Random.Range(0.7f, 1.5f);
                Fx.Play(FxKind.Notes, mouth.position, mouth.forward, 0.45f, Color.HSVToRGB(Random.value * 0.18f, 0.45f, 1f));
            }
            if (left <= 0f && speed < 6f) Stop();
        }

        /// <summary>+1 when the arm swings to the record with the clock, seen from above.</summary>
        internal static float ArmWay = 1f;

        protected override void OnDisable() { Quiet(); playing = false; left = wind = 0f; base.OnDisable(); }
        protected internal override void StartOver() { Quiet(); playing = false; left = wind = 0f; }
        protected override void Greet() { if (!playing && speed < 1f) speed = 24f; }
    }

    /// <summary>A metronome that knows the island's beat. It can be stopped, but it does not like it.</summary>
    [DisallowMultipleComponent]
    public sealed class Metronome : RoomThing
    {
        Part needle;
        Vector3 face;
        double next;
        float wide, before;
        bool going, other;

        public override float Closely => 3.5f;
        public override string Prompt => going ? "Stop the metronome" : "Start the metronome";
        public override Vector3 Focus => transform.position + Vector3.up * 0.05f;
        protected internal override bool Busy => going || wide > 0.01f;

        void Start()
        {
            needle = Piece("metronome_needle");
            face = Home.transform.InverseTransformDirection(transform.forward);
        }

        public override void Interact(IPlayer player) => Touch(player, transform.position, () => { going = !going; next = 0.0; Sfx.Play("clock_tick", transform.position, 0.3f, 1.4f, 8f); });

        protected override void Tick(float dt)
        {
            wide = Mathf.MoveTowards(wide, going ? 1f : 0f, dt * (going ? 1.6f : 0.8f));
            if (wide <= 0f) { needle.Turn(Quaternion.identity); return; }
            var music = AudioDirector.Current != null ? AudioDirector.Current.Music : null;
            float beat = music != null ? music.Beat : Mathf.Repeat(Time.time / (float)MusicDirector.BeatSeconds, 1f);
            if (beat < before - 0.5f) other = !other;
            before = beat;
            needle.Turn(Quaternion.AngleAxis((other ? -27f : 27f) * wide * Mathf.Sin((beat - 0.5f) * Mathf.PI), face));
            if (!going || music == null) return;
            double soon = music.NextBeat();
            if (soon < next + 0.2 || soon - AudioSettings.dspTime > 0.12) return;
            next = soon;
            AudioDirector.PlayAt(other ? "clock_tick_1" : "clock_tick_2", transform.position, soon, 0.42f, 1.35f, 12f);
        }

        protected override void OnDisable() { going = false; base.OnDisable(); }
        protected internal override void StartOver() => going = false;
    }

    /// <summary>A lute on its nail. It answers to one stroke of the thumb, and goes on trembling for a while.</summary>
    [DisallowMultipleComponent]
    public sealed class WallLute : RoomThing
    {
        Part lute;
        Vector3 face;
        Sway swing;
        float hum;
        bool up;

        public override float Closely => 2.5f;
        public override string Prompt => "Strum the lute";
        public override float Range => 1.7f;
        protected internal override bool Busy => hum > 0f || Mathf.Abs(swing.X) + Mathf.Abs(swing.V) > 0.002f;

        void Start()
        {
            lute = Piece("lute");
            face = Home.transform.InverseTransformDirection(transform.forward);
        }

        public override void Interact(IPlayer player) => Touch(player, transform.position, Strum);

        void Strum()
        {
            up = !up;
            Sfx.Play(up ? "lute_strum_1" : "lute_strum_2", transform.position, 0.8f, 1f, 18f);
            Fx.Play(FxKind.Notes, transform.position + transform.forward * 0.1f, transform.forward + Vector3.up, 0.7f);
            swing.V += up ? 0.9f : -0.9f;
            hum = 1.2f;
        }

        protected override void Tick(float dt)
        {
            if (!Busy) return;
            hum = Mathf.Max(0f, hum - dt);
            swing.Step(dt, 17f, 1.2f);
            lute.Turn(Quaternion.AngleAxis(swing.X * 26f + 0.25f * hum * Mathf.Sin(Time.time * 60f), face));
        }

        protected override void Greet() { swing.V += 0.25f; Sfx.Play("lute_strum_1", transform.position, 0.08f, 1.1f, 6f); }
        public override void Bump(Vector3 point, Vector3 velocity) => Strum();
    }
}
