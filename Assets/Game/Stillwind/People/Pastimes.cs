using UnityEngine;

namespace Stillwind
{
    sealed class Story : Pastime
    {
        float wait;
        int line;
        public Story(Villager v) : base(v) { }
        public override bool Busy => line > 0;
        public override bool Pause => Busy;

        public override void Tick(float dt, IPlayer player, ref Stop plan, ref float pace)
        {
            if (!v.At(Activity.Bench) || v.Distance > 2.2f || player == null ||
                player.State != MoveState.Attached || Progress.Has("legend"))
            { Reset(); return; }
            if (v.Speech.Telling) return;
            wait += dt;
            var story = Progress.Now.whaleAwake ? VillagerBook.LegendAwake : VillagerBook.Legend;
            if (wait < (line == 0 ? 1.65f : Stay(story[line - 1]) + 1f)) return; // one line fades before the next one comes, and that second is not for reading
            wait = 0f;
            v.Speech.Close(); // one thing to read at a time
            v.Rig.Gesture(line == 3 ? "think" : "nod");
            Hud.Screen?.Caption(story[line], Stay(story[line]));
            line++;
            if (line == story.Length) { Progress.Set("legend"); Reset(); }
        }
        static float Stay(string text) => Mathf.Max(4.5f, VillagerSpeech.Reading(text)); // it is told only once
        public override void Reset() { wait = 0f; line = 0; }
    }

    sealed class Flour : Pastime
    {
        readonly GameObject sack;
        float nearby, toss, glance;
        int listened = -1;
        bool ready = true;

        public Flour(Villager v) : base(v)
        {
            sack = VillagerSystem.Spawn("sack", v.Position, v.transform);
            if (sack == null) return;
            sack.transform.localScale *= 0.58f;
            sack.SetActive(false);
        }

        public override bool Pause => toss > 0f;
        public override void Tick(float dt, IPlayer player, ref Stop plan, ref float pace)
        {
            glance += dt;
            bool awake = Progress.IsAwake(Landmark.Windmill);
            if (!awake || Mathf.Sin(glance * 1.5f) > 0.25f)
                v.Rig.LookAt(new Vector3(-93f, 34f, -181.5f));
            if (!awake) return;
            if (v.Distance > 6f) { ready = true; nearby = 0f; }
            if (ready && v.Distance < 3f && player != null)
            {
                nearby += dt;
                if (nearby >= 0.4f && listened != Clock.Day && !VillagerSystem.Loud && v.Speech.Met && !v.Speech.Showing && Game.Playing && player.State == MoveState.Ground)
                {
                    listened = Clock.Day;
                    v.Speech.Say(VillagerBook.Listen, null, Mention.You, true);
                }
                if (nearby > 2.5f)
                {
                    ready = false; toss = 1.25f;
                    v.Rig.Gesture("throw");
                }
            }
            if (toss > 0f)
            {
                toss -= dt;
                if (toss <= 0.76f && toss + dt > 0.76f)
                {
                    Vector3 at = v.Rig.Bound ? v.Rig.Palm(HumanRig.Right) : v.Position + Vector3.up;
                    Vector3 breeze = Wind.Direction + Vector3.up * 0.4f;
                    Fx.Play(FxKind.Dust, at, breeze, 0.65f, new Color(1f, 0.94f, 0.76f));
                    Fx.Play(FxKind.Sparkle, at + breeze * 0.5f, breeze, 0.42f);
                }
            }
            else if (plan.Act == Activity.Wheat || plan.Act == Activity.Mill) v.Rig.Holding = 1f;
        }

        public override void AfterPose()
        {
            if (sack == null) return;
            bool carry = v.Rig.Holding > 0f && v.Rig.Bound && !v.Walk.Seated;
            if (sack.activeSelf != carry) sack.SetActive(carry);
            if (carry) sack.transform.position = v.Rig.Palm(HumanRig.Right) - Vector3.up * 0.33f;
        }

        public override void Reset() { ready = true; nearby = toss = 0f; listened = -1; }
    }

    sealed class Stars : Pastime
    {
        float greeting;
        string named;
        public Stars(Villager v) : base(v) { Reset(); }

        public override void Reset()
        {
            named = null;
            foreach (string star in VillagerBook.Stars) if (Progress.Has(star)) named = star;
        }

        public override string Offer => Progress.IsAwake(Landmark.Lighthouse) && named == null && (Clock.Hour > 17.5f || Clock.Hour < 7f) ? VillagerBook.NameStar : null;

        public override void Accept(IPlayer player)
        {
            var names = VillagerBook.Stars;
            named = names[Mathf.FloorToInt(Clock.Hour * 4f) % names.Length];
            Progress.Set(named);
            Hud.Screen?.Caption(named, 5f);
            v.Speech.Say(VillagerBook.NamedStar, "point", Mention.Sky);
            player.LookAt(v.Position + new Vector3(4f, 15f, -12f), 3.5f);
        }

        public override void Tick(float dt, IPlayer player, ref Stop plan, ref float pace)
        {
            if (v.Speech.Showing) return; // turned to the player, with the telescope behind
            if (v.At(Activity.Scope))
            {
                v.Rig.LookAt(new Vector3(251f, 18.5f, -237f));
                v.Rig.Reach(HumanRig.Left, new Vector3(250.2f, 19.2f, -223.25f), 0.75f);
            }
            if (!Progress.IsAwake(Landmark.Lighthouse)) return;
            greeting -= dt;
            if (greeting <= 0f && v.Walk.Arrived && v.Distance > 7f)
            {
                greeting = 24f + 9f * Mathf.Sin(Clock.Hour * 7f);
                v.Rig.Gesture("wave");
            }
        }
    }

    sealed class Duet : Pastime
    {
        readonly string[] pan = new string[8], wood = new string[8];
        float beat, interval = 0.6f, since = 10f, hit;
        int answer, count, hand;
        bool joining;
        Vector3 contact;

        public Duet(Villager v) : base(v)
        {
            for (int i = 0; i < 8; i++) { pan[i] = "handpan_" + (i + 1); wood[i] = "marimba_" + (i + 1); }
        }

        public override bool Pause => joining;

        public void Note(int note)
        {
            if (Instrument.Current == null || !Player.Exists || Player.Current.State != MoveState.Attached ||
                (Player.Current.Position - v.Position).sqrMagnitude > 100f) return;
            if (since > 0.25f && since < 1.2f) interval = Mathf.Lerp(interval, since, 0.55f);
            answer = (note + 2) % 8;
            since = 0f;
            if (!joining || beat <= 0f) beat = interval * 0.5f;
            else beat = Mathf.Min(beat, interval * 0.5f);
        }

        public override void Tick(float dt, IPlayer player, ref Stop plan, ref float pace)
        {
            since += dt;
            joining = since < 2.4f && v.Distance <= 10f && Instrument.Current != null;
            bool seated = v.At(Activity.Pan);
            bool playing = seated || v.At(Activity.Marimba);
            if (joining && v.Speech.Showing && !v.Speech.Telling && !v.Speech.Aside) v.Speech.Close(); // whoever plays along has heard enough
            // On their feet they are turned to whoever they talk to, and the marimba is behind them. Sitting, they go on as soon as it is said.
            if ((seated ? v.Speech.Telling : v.Speech.Showing) && !v.Speech.Aside || !playing && !joining) return;
            beat -= dt;
            double at = 0.0;
            var music = joining || AudioDirector.Current == null ? null : AudioDirector.Current.Music;
            bool strikes = beat <= 0f;
            if (strikes && music != null)
            {
                // Alone Juno plays in the time of the island's song, and waits for the next half beat.
                at = music.NextBeat(0.03, 2);
                strikes = at - AudioSettings.dspTime < 0.09 || beat < -1f; // or no sound runs on this computer
            }
            if (strikes)
            {
                int awake = Progress.WokenCount;
                const float Half = (float)(MusicDirector.BeatSeconds * 0.5);
                bool rests = !joining && ++count % (3 + awake) == 0;
                // In half beats: two for each note, and with more places awake a livelier one, two, two. A little less, for the rest is waited for.
                beat = joining ? interval : Half * ((awake < 3 || count % 3 == 0 ? 2 : 1) + (rests ? Mathf.Max(2, 6 - awake) : 0)) - 0.2f;
                int key = joining ? answer : (count * 3 + count / 3 + awake) % 8;
                hand = key < 4 ? HumanRig.Left : HumanRig.Right;
                Vector3 centre = !playing ? v.Position + Vector3.up : seated ?
                    new Vector3(-11.6f, 5.65f, -212.2f) : new Vector3(-8.6f, 5.88f, -219.6f);
                contact = centre + v.transform.right * ((key - 3.5f) * (seated ? 0.04f : 0.14f));
                hit = 0.27f;
                if (joining || (count & 3) == 0) v.Rig.Gesture("nod");
                if (player != null) AudioDirector.PlayAt((seated ? pan : wood)[key], contact, at, // the title has its own music
                    joining ? 0.48f : 0.28f + 0.045f * awake, 1f, 36f);
                Fx.Play(FxKind.Notes, contact, Vector3.up, 0.38f);
            }
            hit -= dt;
            if (playing && hit > 0f) v.Rig.Reach(hand, contact + Vector3.up * (0.27f - hit), 1f);
        }

        public override void Reset() { since = 10f; count = 0; beat = hit = 0f; joining = false; }
    }
}
