using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Five standing stones that remember the island's song. They play it with lights when somebody steps into the circle and
    /// wait to hear it back. There is no way to fail: a wrong note only makes them play it again, and after three tries the next
    /// stone hums. Goes on an empty object at the place "stones"; it brings the stones itself.</summary>
    public sealed class SingingStones : LandmarkSite
    {
        enum Stage { Quiet, Song, Listen, Nod, Done }

        const float Ring = 9f, Enter = 11.5f, Leave = 17f, Beat = 60f / 72f, Patience = 11f, ChordAt = 0.1f, BloomStart = 0.9f;
        const float Meadow = 298f; // rising ground full of flowers and without a tree in the way: along it the film follows the wave
        const float Swell = 0.25f, Early = 0.4f; // a tone is heard as a note this long after it starts; the first one is asked for this long before its beat
        static readonly int[] s_Song = { 0, 1, 3, 2, 4 }; // D E A F# B, the tune the whole island is built on
        static readonly float[] s_Beats = { 1.5f, 0.5f, 2f, 1f, 3f };
        static readonly string[] s_Models = { "chime_stone_a", "chime_stone_b", "chime_stone_c", "chime_stone_d", "chime_stone_e" };
        static readonly int Color_ = Shader.PropertyToID("_Color"), Radius_ = Shader.PropertyToID("_Radius"), Width_ = Shader.PropertyToID("_Width"), Fill_ = Shader.PropertyToID("_Fill"), Power_ = Shader.PropertyToID("_Power");

        /// <summary>Somebody has played the whole song on the stones that are awake. The whale knows it too.</summary>
        internal static event Action Sung;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => Sung = null;

        /// <summary>A ring of light running out through the grass.</summary>
        sealed class Wave
        {
            public MeshRenderer On;
            public Material Look;
            public Color Tint;
            public Vector3 At;
            public float Age = -1f, Wait, Seconds, Reach, Power;
        }

        readonly SingingStone[] stones = new SingingStone[5];
        readonly Wave[] waves = new Wave[4];
        LandmarkMotes specks;
        MeshRenderer bloom;
        Material petals;
        LandmarkTouch touch;
        SingingStone reached;
        Action arrived, hit;
        Stage stage;
        Vector3 centre;
        float next, humAt, petalAt, fresh, toldAt, turnAt;
        int note, step, misses, rounds, waking, nextWave;
        bool inside, early;
        // afterwards
        readonly bool[] close = new bool[5];
        float greetAt, rested, songAt, songNext;
        int songNote = -1, echo;
        // the first time, seen from outside the circle
        bool shown, showing, framed;
        Action seen;

        public override Landmark Id => Landmark.Stones;
        protected override string Page => "stones";
        /// <summary>The stone that continues the song, for the test bot. Null once they are awake.</summary>
        public SingingStone NextStone => IsAwake || step >= 5 ? null : stones[s_Song[step]];
        internal bool Listening => stage != Stage.Done && !touch.Waiting && (!IsAwake || Since > 4f);

        protected override void Build()
        {
            if (Island.Ready) transform.SetPositionAndRotation(Island.Place("stones"), Quaternion.identity);
            centre = transform.position;
            // The tallest stone has the deepest voice. The notes rise clockwise, starting left of the way in from the village.
            var found = new (GameObject stone, float tall)[5];
            for (int i = 0; i < 5; i++)
            {
                var go = Bank.Spawn(s_Models[i], centre, Quaternion.identity, transform);
                if (go == null) { go = new GameObject(s_Models[i]); go.transform.SetParent(transform, false); }
                found[i] = (go, LandmarkPart.Measure(go.transform, Quaternion.identity, centre).max.y);
            }
            Array.Sort(found, (a, b) => b.tall.CompareTo(a.tall));
            for (int i = 0; i < 5; i++)
            {
                var way = LandmarkMath.FromYaw(216f + 72f * i);
                var at = centre + way * Ring;
                if (Island.Ready)
                {
                    at.y = Island.Height(at);
                    for (int k = 0; k < 6; k++) at.y = Mathf.Min(at.y, Island.Height(at + LandmarkMath.FromYaw(60f * k) * 0.55f));
                    at.y -= 0.05f;
                }
                found[i].stone.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-way));
                LandmarkPart.MakeSolid(found[i].stone);
                stones[i] = found[i].stone.AddComponent<SingingStone>();
                stones[i].Bind(this, i);
            }
            for (int i = 0; i < waves.Length; i++)
            {
                var look = LandmarkFx.Make("Pulse");
                waves[i] = new Wave { Look = look, On = LandmarkFx.Show("Wave", transform, LandmarkFx.Plate, look, new Bounds(Vector3.zero, new Vector3(100f, 20f, 100f))) };
                waves[i].On.enabled = false;
            }
            petals = LandmarkFx.Make("BloomWave");
            bloom = LandmarkFx.Show("Flowers far away", transform, LandmarkFx.Meadow, petals, new Bounds(Vector3.zero, new Vector3(330f, 90f, 330f)));
            bloom.transform.SetPositionAndRotation(centre, Quaternion.identity);
            bloom.enabled = false;
            specks = new LandmarkMotes("Specks", transform, centre + Vector3.up * 0.4f, 80, MoteShape.Dot, new Vector3(9.5f, 0.3f, 9.5f), true, 5f)
                .Paint(new Color(0.60f, 1.5f, 1.35f, 0.9f), new Color(1.6f, 1.2f, 0.6f, 0.9f), 1f, 0.5f).Live(6.5f, 0.03f, 0.075f, 0.6f, 1f, 60f)
                .Move(new Vector3(0f, 0.32f, 0f), 0.12f, 0f, 0f, 0.35f).Drift(0.35f, 0.8f);
        }

        protected override void Settle(bool awake)
        {
            touch.Forget();
            stage = Stage.Quiet;
            step = misses = rounds = 0;
            inside = false;
            waking = 2;
            foreach (var s in stones) s.Quiet();
            foreach (var w in waves) { w.Age = -1f; w.On.enabled = false; }
            specks.Amount = awake ? 1f : 0f;
            shown = showing = bloom.enabled = false;
            LetGo();
            songNote = -1;
            echo = 0;
            rested = 0f;
            songAt = Time.time + 20f;
            fresh = 2f;
        }

        protected override void OnWake()
        {
            touch.Forget();
            stage = Stage.Quiet;
            step = 0;
            waking = 0;
            petalAt = 0f;
            showing = false;
            LetGo();
        }

        protected override void Stir()
        {
            if (stage != Stage.Quiet) return;
            var s = stones[UnityEngine.Random.Range(0, 5)];
            s.Ring(0.24f, false);
            Fx.Play(FxKind.Sparkle, s.Rune, Vector3.up, 0.5f);
        }

        // ---------------------------------------------------------------- touch
        internal void Touch(SingingStone stone, IPlayer player)
        {
            if (!Listening || player == null) return;
            reached = stone;
            songNote = -1; // whoever plays has the floor
            touch.Begin(player, stone.Focus, arrived ??= () => touch.Arrive(), hit ??= Hit);
        }

        void Hit()
        {
            var s = reached;
            if (s == null) return;
            if (stage == Stage.Song)
            {
                // Whoever knows the song need not wait for it. For everybody else a hand that is too early is no mistake: the song goes on.
                bool first = s.Tone == s_Song[0];
                if (Settings.Hints && (Time.time > toldAt || first && early)) // "wait" is not true any more once they have begun
                {
                    toldAt = Time.time + 6f;
                    early = !first;
                    Hud.Screen?.Hint(first ? "Yes, that one is first. Now the next one." : "They are still singing. Watch and listen first, then it is your turn.", 3.5f);
                }
                if (!first) { s.Blink(0.3f, 0f); return; }
            }
            s.Ring(1f, true);
            Send(s.Foot, s.Light, 1f, 11f, 1.8f);
            if (IsAwake)
            {
                Fx.Play(FxKind.Petals, s.Rune + Vector3.up * 0.4f, Vector3.up, 0.9f);
                echo = s.Tone == s_Song[echo] ? echo + 1 : s.Tone == s_Song[0] ? 1 : 0;
                if (echo < 5) return;
                echo = 0;
                for (int i = 0; i < 5; i++) stones[i].Blink(0.7f, 0.5f + 0.13f * i);
                Send(centre, LandmarkFx.Aqua, 1.1f, 26f, 2.6f, 0.5f);
                Fx.Play(FxKind.Petals, centre + Vector3.up * 0.6f, Vector3.up, 2.4f);
                Sung?.Invoke();
                return;
            }

            stage = Stage.Listen;
            humAt = Time.time + 2.2f;
            if (s.Tone == s_Song[step]) step++;
            else if (s.Tone == s_Song[0]) step = 1; // starting over is always fine
            else
            {
                misses++;
                step = 0;
                stage = Stage.Nod;
                next = Time.time + 1.2f;
            }
            if (step > 0) next = Time.time + Patience;
            Remember();
            if (step < 5) return;
            stage = Stage.Done;
            next = Time.time + 1.5f; // let the last note open
        }

        // Stones that were right stay lit.
        void Remember()
        {
            foreach (var s in stones) s.Keep = 0f;
            for (int i = 0; i < step; i++) stones[s_Song[i]].Keep = 0.46f;
        }

        // ---------------------------------------------------------------- every frame
        protected override void Tick(float dt)
        {
            touch.Tick();
            if (IsAwake) { Rejoice(dt); Remain(dt); }
            else if (Game.Playing || showing) Teach(dt);
            fresh -= dt; // a loaded or a new journey shows from any distance how the stones stand
            if (Distance > 150f && fresh < 0f) return;
            foreach (var s in stones) s.Tick(dt);
            foreach (var w in waves) Roll(w, dt);
            float want = IsAwake ? 1f : inside ? 0.4f : 0f;
            if (specks.Amount != want) specks.Amount = Mathf.MoveTowards(specks.Amount, want, dt * 0.3f);
        }

        void Teach(float dt)
        {
            float now = Time.time;
            if (stage == Stage.Done) { if (now > next) WakeUp(); return; }
            bool here = false;
            if (Player.Exists)
            {
                var p = Player.Current.Position;
                here = Mathf.Abs(p.y - centre.y) < 7f && LandmarkMath.FlatDistance(p, centre) < (inside ? Leave : Enter)
                    && (inside || shown || Player.Current.State != MoveState.Glide); // a film stops a glider in mid air: the question waits until the feet are down
            }
            if (here != inside)
            {
                inside = here;
                step = 0;
                Remember();
                if (!here) { stage = Stage.Quiet; rounds = 0; LetGo(); }
                else if (shown) Begin(0.8f);
                else { Begin(2.2f); Introduce(); }
            }
            if (!inside) return;
            StepBack(stage == Stage.Song && !showing);
            ComeRound();

            switch (stage)
            {
                case Stage.Song:
                    if (now < next) return;
                    note++;
                    if (note < 5)
                    {
                        bool inTime = InTime && misses == 0; // with the island's music, until somebody needs it slower
                        Perform(note, 0.66f, 0.45f, 6f, inTime);
                        next = now + s_Beats[note] * Beat * (inTime ? 1f : 1.12f + 0.16f * Mathf.Min(misses, 3));
                        return;
                    }
                    stage = Stage.Listen;
                    next = now + Patience;
                    humAt = now + 1.5f;
                    rounds++;
                    if ((rounds == 1 || early) && !showing) YourTurn(); // "they are still singing" is not true any more
                    early = false;
                    return;
                case Stage.Nod:
                    if (now < next) return;
                    // Close! A soft chord and a glance of light from stone to stone, and they begin again.
                    Sfx.Play("stone_tone_1", stones[0].Rune, 0.3f, 1f, 50f);
                    Sfx.Play("stone_tone_4", stones[3].Rune, 0.26f, 1f, 50f);
                    for (int i = 0; i < 5; i++) stones[i].Blink(0.4f, 0.13f * i);
                    if (misses == 1 && Settings.Hints) Hud.Screen?.Hint("Almost. Watch and listen again, then touch them in the same order.", 3.5f);
                    Begin(2.9f);
                    return;
                case Stage.Listen:
                    // Some have a long way from stone to stone. Whoever is walking gets more time, and the more often they had to hear the song, the more.
                    if (step > 0 && Player.Exists && Player.Current.Velocity.sqrMagnitude > 0.1f) next += Time.deltaTime * (1f - 1f / (1 + Mathf.Min(rounds, 3)));
                    if (now > next && !touch.Waiting) { step = 0; Remember(); Begin(0.2f); return; }
                    if (misses < 3 && rounds < 3) return;
                    var hint = stones[s_Song[step]]; // three tries are enough: the next one hums
                    hint.Keep = 0.34f + 0.20f * Mathf.Sin(now * 3.4f);
                    if (now < humAt) return;
                    humAt = now + 3.2f;
                    hint.Ring(0.2f, false);
                    return;
            }
        }

        void Begin(float delay)
        {
            stage = Stage.Song;
            note = -1;
            next = Time.time + (misses == 0 ? Lead(delay) : delay);
            AudioDirector.Duck(delay + 9f); // the music steps back while the stones sing
            turnAt = shown && !showing ? Time.time + 0.7f : 0f;
        }

        // Whoever stands at a stone has the others behind their back. The view rises above that stone and comes round, so that all five are in the
        // picture when they sing again.
        void ComeRound()
        {
            if (turnAt <= 0f || Time.time < turnAt) return;
            turnAt = 0f;
            var to = Player.Exists ? LandmarkMath.Flat(centre - Player.Current.Position) : Vector3.zero;
            if (to.magnitude > 2.5f) Cam.Rig?.Behind(LandmarkMath.Yaw(to), 45f);
        }

        // The first song is a question, so it is asked properly: from behind the player one sees all five, and is told what comes next.
        void Introduce()
        {
            shown = true;
            if (Cam.Rig == null || !Player.Exists) return;
            float notes = 0f;
            for (int i = 0; i < 4; i++) notes += s_Beats[i] * Beat;
            showing = true;
            var film = new LandmarkFilm();
            film.Around(centre + Vector3.up * 0.8f, LandmarkMath.Yaw(LandmarkMath.Flat(Player.Current.Position - centre)), 17.5f, 6.4f, next - Time.time + notes + 1.9f, 56f, 20f, 0.10f, "Watch and listen. Then touch the stones in the same order.", 12f);
            film.Play(seen ??= Seen);
        }

        void Seen()
        {
            if (!showing) return;
            showing = false;
            if (stage == Stage.Listen) { next = Time.time + Patience; YourTurn(); }
        }

        void YourTurn() { if (Settings.Hints) Hud.Screen?.Hint("Now touch the stones in the same order as the song.", 5f); }

        // While they sing again, the camera takes a step back and leaves room for all of them.
        void StepBack(bool wanted)
        {
            if (!wanted) { LetGo(); return; }
            framed = true;
            Cam.Rig?.Frame(10.5f, 4.4f, 60f);
        }

        void LetGo()
        {
            if (!framed) return;
            framed = false;
            Cam.Rig?.Relax();
        }

        static bool InTime => AudioDirector.Current != null && AudioDirector.Current.Music != null;

        // From now until the first note is asked for: at least the delay, and a little before the next beat after it.
        static float Lead(float delay)
        {
            if (!InTime) return delay;
            double beat = AudioDirector.Current.Music.NextBeat(delay + Early);
            return Mathf.Clamp((float)(beat - AudioSettings.dspTime) - Early, 0f, delay + 1.2f);
        }

        /// <summary>One note of the song. inTime: on its beat of the island's music.</summary>
        void Perform(int i, float volume, float power, float reach, bool inTime)
        {
            var s = stones[s_Song[i]];
            float wait = 0f;
            if (inTime) wait = s.Sing(volume, AudioDirector.MotifNote(i) - Swell);
            else s.Ring(volume, false);
            Send(s.Foot, s.Light, power, reach, 1.5f, wait);
        }

        // ---------------------------------------------------------------- afterwards
        // Awake they greet whoever walks past, each with its own voice, and hum the whole song to anybody who stays a while.
        void Remain(float dt)
        {
            if (Since < 10f || !Game.Playing || !Player.Exists) { songNote = -1; rested = 0f; return; }
            float now = Time.time;
            if (songNote >= 0)
            {
                if (now < songNext) return;
                Perform(songNote, 0.34f, 0.25f, 5f, InTime);
                songNext = now + s_Beats[songNote] * Beat;
                if (++songNote >= 5) { songNote = -1; songAt = now + UnityEngine.Random.Range(45f, 75f); }
                return;
            }
            var p = Player.Current;
            var me = p.Position;
            bool level = Mathf.Abs(me.y - centre.y) < 5f;
            for (int i = 0; i < 5; i++)
            {
                var s = stones[i];
                if (!level || LandmarkMath.FlatDistance(me, s.Foot) > (close[i] ? 4.6f : 2.9f)) { close[i] = false; continue; }
                if (close[i]) continue;
                close[i] = true;
                if (now < greetAt || touch.Waiting) continue;
                greetAt = now + 1.4f;
                float wait = s.Sing(0.26f, InTime ? AudioDirector.Current.Music.NextBeat(0.12) - Swell : 0.0);
                Send(s.Foot, s.Light, 0.3f, 4f, 1.6f, wait);
            }
            bool stays = level && !touch.Waiting && LandmarkMath.FlatDistance(me, centre) < Enter && p.Velocity.sqrMagnitude < 0.25f;
            rested = stays ? rested + dt : 0f;
            if (rested < 8f || now < songAt) return;
            rested = 0f;
            songNote = 0;
            songNext = now + Lead(0.5f);
        }

        // The five ring together, then the flowers open.
        void Rejoice(float dt)
        {
            if (waking == 0 && Since > ChordAt)
            {
                waking = 1;
                foreach (var s in stones) { s.Ring(0.85f, true); Fx.Play(FxKind.GlowBurst, s.Rune, Vector3.up, 1f, s.Light); }
                Send(centre, LandmarkFx.Aqua, 1.5f, 42f, 3f);
            }
            if (waking == 1 && Since > BloomStart)
            {
                waking = 2;
                WakeZones.Bloom(centre);
                Sfx.Play("bloom", centre + Vector3.up * 1.5f, 1f, 1f, 140f);
                Fx.Play(FxKind.Petals, centre + Vector3.up, Vector3.up, 3f);
            }
            float breathe = 0.34f + 0.12f * Mathf.Sin(Time.time * 0.7f);
            for (int i = 0; i < 5; i++) stones[i].Keep = Since < 6f ? 0.8f : breathe + 0.10f * Mathf.Sin(Time.time * 0.9f - i * 1.257f); // light wanders round the circle
            bool runs = petals != null && Since > BloomStart && Since < 20f;
            if (bloom.enabled != runs) bloom.enabled = runs;
            if (runs) petals.SetFloat(Power_, LandmarkMath.Span(Since, BloomStart, BloomStart + 0.6f) * (1f - LandmarkMath.Span(Since, 14f, 20f)));
            if (Since < BloomStart || Since > 11f || Since < petalAt) return;
            petalAt = Since + 0.05f; // petals fly up where the wave passes, most of them where the film looks
            float turn = UnityEngine.Random.value < 0.8f ? Meadow + UnityEngine.Random.Range(-14f, 18f) : UnityEngine.Random.value * 360f;
            var at = centre + LandmarkMath.FromYaw(turn) * Mathf.Max(WakeZones.BloomAt(Since - BloomStart) - 3f, 1f);
            if (Island.Ready) at = Island.Ground(at);
            Fx.Play(FxKind.Petals, at + Vector3.up * 0.3f, Vector3.up, 1.6f);
        }

        // ---------------------------------------------------------------- rings in the grass
        void Send(Vector3 from, Color tint, float power, float reach, float seconds, float wait = 0f)
        {
            var w = waves[nextWave];
            nextWave = (nextWave + 1) % waves.Length;
            w.At = from;
            w.Tint = tint;
            w.Power = power;
            w.Reach = reach;
            w.Seconds = seconds;
            w.Age = 0f;
            w.Wait = wait;
        }

        void Roll(Wave w, float dt)
        {
            if (w.Age < 0f) return;
            if (w.Wait > 0f) { w.Wait -= dt; w.On.enabled = false; return; }
            w.Age += dt;
            float t = w.Age / w.Seconds;
            if (t >= 1f) { w.Age = -1f; w.On.enabled = false; return; }
            float r = 0.7f + (w.Reach - 0.7f) * LandmarkMath.EaseOut(t), fade = (1f - t) * (1f - t) * LandmarkMath.Span(t, 0f, 0.06f), wide = 0.45f + 0.035f * w.Reach + 0.6f * t;
            if (w.Look != null)
            {
                w.On.enabled = true;
                w.On.transform.position = w.At;
                w.Look.SetColor(Color_, new Color(w.Tint.r, w.Tint.g, w.Tint.b, w.Power * fade * 1.5f));
                w.Look.SetFloat(Radius_, r);
                w.Look.SetFloat(Width_, wide);
                w.Look.SetFloat(Fill_, 0.3f);
            }
            if (w.Power < 0.9f || r > 14f) return;
            float turn = UnityEngine.Random.value * 36f; // and the grass bows as it passes
            for (int i = 0; i < 10; i++)
            {
                var p = w.At + LandmarkMath.FromYaw(turn + 36f * i) * r;
                Fx.Trample(p, 0.75f, 0.5f * (1f - t));
            }
        }

        // ---------------------------------------------------------------- film
        private protected override void Shoot(LandmarkFilm film)
        {
            Vector3 way = LandmarkMath.FromYaw(Meadow);
            // everybody sings
            film.Around(centre + Vector3.up * 1.5f, Meadow + 170f, 13.5f, 2.6f, 2.8f, 56f, 30f, 0.18f, null, 11f);
            // The flowers run up the slope, and the eye flies backward just ahead of them, as fast as they are, so that they open in the lower third of the
            // picture, and run past the lens at the end. See WakeZones.BloomAt: 16 m from the stones when this shot begins, 64 m when it ends.
            film.Glide(On(centre + way * 17.5f, 2.5f), On(centre + way * 61.5f, 3.0f), On(centre + way * -6.5f, 0.2f), On(centre + way * 37.5f, 0.2f), 3.2f, 56f, 60f, null, 2f).Clear(centre, 4f, 22f).Rest(0.22f);
            // From high above, with the sun behind: the colour spreads over the whole meadow, up to the forest of the old tree.
            film.Glide(On(centre + way * 4f, 27f), On(centre + way * 27f, 33f), On(centre + way * 74f, 0f), On(centre + way * 104f, 0f), 4.4f, 58f, 52f, "The meadow answered.");
        }

        Vector3 On(Vector3 p, float above) { if (Island.Ready) p.y = Island.Height(p); p.y += above; return p; }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            specks?.Dispose();
            foreach (var w in waves) if (w != null && w.Look != null) Destroy(w.Look);
            if (petals != null) Destroy(petals);
        }
    }
}
