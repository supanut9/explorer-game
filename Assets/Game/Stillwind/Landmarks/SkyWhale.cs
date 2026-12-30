using UnityEngine;

namespace Stillwind
{
    /// <summary>The rock that floats above the island, and what it really is. It sleeps until all six landmarks are awake. Then it wakes in
    /// front of the player, swims around the island, comes when it is called, lifts whoever waits below onto its back with a long breath,
    /// and takes them along.</summary>
    public sealed class SkyWhale : MonoBehaviour
    {
        public enum Doing { Asleep, Waking, Swimming, Coming, Waiting, Leaving }

        [Tooltip("Where it sleeps: the middle of its back.")] public Vector3 sleepsAt = new Vector3(100f, 118f, 62f);
        [Tooltip("The harbour sees its long side.")] public float sleepsFacing = 285f;

        const float ColumnWidth = 7f, WaitsFor = 50f, RollSeconds = 9.5f;

        public static SkyWhale Current { get; private set; }
        /// <summary>Somebody stands or sits on its back, and it is awake.</summary>
        public static bool Ridden { get; private set; }

        public Doing Now { get; private set; }
        /// <summary>The model. Its origin is the middle of the back, forward is where the head is.</summary>
        public Transform Body => body != null ? body.Root : null;
        public SkyWhaleFlight Flight => flight;
        /// <summary>The knot of its scarf, when it wears one.</summary>
        public Vector3? Scarf => scarf != null && scarf.Done ? scarf.At : (Vector3?)null;
        /// <summary>Seconds since it began to wake.</summary>
        public float Seconds => clock;
        /// <summary>The rising air under its breath while it waits for somebody.</summary>
        public Updraft Column => column;
        public bool PlayerOnBack => onBack;

        readonly SkyWhaleFlight flight = new SkyWhaleFlight();
        SkyWhaleBody body;
        SkyWhaleCrust crust;
        Light lamp;
        float glow;
        SkyWhaleShadow shadow;
        SkyWhaleOmen omen;
        LandmarkMotes threads, pollen;
        SkyWhaleBreath mist;
        SkyWhaleButterflies guests;
        SkyWhaleGulls gulls;
        Transform eyeAt; // rides on the eye without turning with it, for the camera of the film
        float nextPetals;
        LandmarkStand hold;
        Updraft column;
        ISoundLoop hum, rush;
        Transform here;
        float clock, awakeFor, hintFor = -1f, time, waited, boarded, onBackFor, breath, nextSong = 50f, nextBlink = 6f, blink = 1f, singing, nextLift, nextWind, steer, headYaw, headPitch, stroke;
        SkyWhaleBirds birds;
        SkyWhaleScarf scarf;
        System.Collections.IEnumerator knitting;
        float scarfSeen;
        int lastMorning = -1;
        float offFor, nextCheer, nextRoll, nextBlow = 20f, rollIn = -1f, rollAge = 100f, rollSize, joinsAt = -1f, heardAt;
        int heard;
        bool onBack, holding, showsCall, asking, again, aside, hears;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Current = null; Ridden = false; }

        void Awake()
        {
            Current = this;
            here = new GameObject("Whale").transform; // the model hangs below it, so its own scale never matters
            here.SetParent(transform, false);
            here.SetPositionAndRotation(sleepsAt, Quaternion.Euler(0f, sleepsFacing, 0f));
            body = new SkyWhaleBody(here);
            if (!body.Whole) { enabled = false; return; }
            body.Pose(0f);
            crust = new SkyWhaleCrust(transform, body);
            body.Plant();
            shadow = new SkyWhaleShadow(transform);
            omen = new SkyWhaleOmen(transform);
            birds = new SkyWhaleBirds();
            guests = new SkyWhaleButterflies(body.Flowers);
            gulls = new SkyWhaleGulls(body.Back, body.Perches);
            eyeAt = new GameObject("Where its eye is").transform;
            eyeAt.SetParent(here, false);
            mist = new SkyWhaleBreath(transform);
            threads = new LandmarkMotes("Threads of its breath", transform, sleepsAt, 70, MoteShape.Drop, new Vector3(4.6f, 14f, 4.6f), true, 30f)
                .Paint(new Color(0.94f, 1f, 1f, 0.5f), new Color(0.80f, 0.96f, 1f, 0.32f), 0.5f).Live(2.4f, 0.03f, 0.06f, 1.3f, 34f, 170f)
                .Move(new Vector3(0f, 9f, 0f), 0.6f, 0f, 0f, 0.1f).Drift(0.7f, 1.7f);
            pollen = new LandmarkMotes("Pollen over its meadow", here, sleepsAt, 60, MoteShape.Dot, new Vector3(6.5f, 1.1f, 15f), false, 4f)
                .Paint(new Color(1.15f, 1.05f, 0.72f, 0.7f), new Color(0.75f, 1.15f, 1.0f, 0.7f), 0.8f, 0.6f).Live(7f, 0.022f, 0.05f, 1f, 1f, 70f)
                .Move(new Vector3(0f, 0.16f, 0f), 0.12f, 0f, 0f, 0f).Drift(0.5f, 0.5f);
            pollen.Transform.localPosition = new Vector3(0f, 1.4f, 14f); // it hangs over the moss and travels along
            pollen.Transform.localRotation = Quaternion.identity;
            lamp = LandmarkFx.Lamp(transform, new Color(0.82f, 0.96f, 1f), 9f);
            var go = new GameObject("Its rising breath");
            go.transform.SetParent(transform, false);
            column = go.AddComponent<Updraft>();
            column.radius = ColumnWidth;
            column.strength = 8.4f;
            column.active = false;
        }

        void OnEnable()
        {
            Progress.Reset += Restore;
            Progress.WhaleWoken += Woken;
            SummitBell.Rung += Rung;
            SingingStones.Sung += Rung;
            Instrument.Played += Listen;
        }

        void OnDisable()
        {
            Progress.Reset -= Restore;
            Progress.WhaleWoken -= Woken;
            SummitBell.Rung -= Rung;
            SingingStones.Sung -= Rung;
            Instrument.Played -= Listen;
            WakeZones.Gale = 0f;
            Ridden = false;
        }

        void Start()
        {
            Restore();
        }

        void OnDestroy()
        {
            hum?.Dispose(); rush?.Dispose();
            mist?.Dispose(); threads?.Dispose(); pollen?.Dispose();
            scarf?.Dispose();
            crust?.Dispose(); shadow?.Dispose(); omen?.Dispose(); body?.Dispose(); birds?.Dispose(); guests?.Dispose(); gulls?.Dispose();
            if (Current == this) Current = null;
        }

        /// <summary>Puts it where the journey remembers it: asleep in its shell, or somewhere on its round.</summary>
        void Restore()
        {
            if (!body.Whole) return;
            LetPlayerGo();
            Quiet();
            WakeZones.Gale = 0f;
            omen.Forget();
            awakeFor = clock = 0f;
            hintFor = -1f;
            showsCall = asking = again = false;
            offFor = 0f;
            rollIn = joinsAt = -1f;
            rollAge = 100f;
            birds.Away();
            lastMorning = -1;
            if (Progress.Now.whaleAwake) Rove(0.55f);
            else
            {
                Now = Doing.Asleep;
                flight.PutAt(sleepsAt, sleepsFacing);
                body.Fold = body.Shut = 1f;
                body.Stroke = body.Arch = body.Mouth = body.HeadYaw = body.HeadPitch = body.Steer = stroke = headYaw = headPitch = steer = 0f;
                crust.Set(true);
            }
            Place(0f);
            body.Pose(0f);
            crust.Drift(time);
            Dress(0f, true);
        }

        /// <summary>The scarf from Wren's house. It is worn from the moment on when it was lifted there after the whale woke, or from the next morning
        /// if nobody has made it an errand, but nobody sees it being put on.</summary>
        void Dress(float dt, bool atOnce = false)
        {
            bool awake = Progress.Now.whaleAwake && Now != Doing.Asleep && Now != Doing.Waking;
            int mornings = Mathf.FloorToInt(Clock.Day + (Clock.Real - 5f) / 24f); // counted, because a night in a bed is over in one step
            if (Game.Mode == GameMode.Title) lastMorning = -1; // the title has its own hour
            else
            {
                if (awake && lastMorning >= 0 && mornings > lastMorning && !NextPlace.Waits(NextPlace.Errand)) Progress.Set(SkyWhaleScarf.Worn); // who is on the way to fetch it shall be the one who does
                lastMorning = awake ? mornings : -1;
            }
            bool worn = awake && Progress.Has(SkyWhaleScarf.Worn);
            if (scarf != null && !worn) { scarf.Dispose(); body.TakeOff(); scarf = null; knitting = null; }
            if (scarf == null && worn && (atOnce || Unseen))
            {
                Vector3 way = SkyWhaleRoute.Slope(flight.U), home = Vector3.zero - SkyWhaleRoute.At(flight.U);
                scarf = new SkyWhaleScarf(body, Vector3.Dot(home, Vector3.Cross(Vector3.up, way)) > 0f);
                knitting = scarf.Make();
            }
            if (scarf == null) return;
            while (knitting != null)
            {
                if (!knitting.MoveNext()) knitting = null;
                else if (!atOnce) return;
            }
            scarf.Tick(flight.Velocity, dt);
            if (Progress.Found("scarf")) return;
            scarfSeen = dt > 0f && Sees(scarf.At) ? scarfSeen + dt : 0f;
            if (scarfSeen > 1.2f) Progress.Discover("scarf");
        }

        /// <summary>Between walls, or with the back to it, or too far away.</summary>
        bool Unseen
        {
            get
            {
                if (Home.Now != null) return true;
                var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
                if (cam == null || Ridden || !Game.Playing) return false;
                Vector3 to = here.position - cam.transform.position;
                return to.magnitude > 620f || Vector3.Angle(cam.transform.forward, to) > cam.fieldOfView * 0.5f * Mathf.Max(cam.aspect, 1f) + 32f;
            }
        }

        static readonly int s_Hills = 1;
        /// <summary>Large enough and in the middle of the view, with no hill or wall before it.</summary>
        static bool Sees(Vector3 at)
        {
            var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
            if (cam == null || !Game.Playing || Home.Now != null) return false;
            Vector3 v = cam.WorldToViewportPoint(at), eye = cam.transform.position, to = at - eye;
            if (v.z <= 0f || v.z > 300f || v.x < 0.12f || v.x > 0.88f || v.y < 0.08f || v.y > 0.92f) return false;
            float free = to.magnitude - 26f; // its own back is no hill
            return free < 1f || !Physics.Raycast(eye, to.normalized, free, s_Hills, QueryTriggerInteraction.Ignore);
        }

        void Rove(float from)
        {
            Now = Doing.Swimming;
            crust.Set(false);
            body.Fold = body.Shut = body.Arch = body.Mouth = 0f;
            stroke = 0.6f;
            flight.PutOnRound(from);
        }

        // Somebody else woke it through Progress, for example a test: skip the film.
        void Woken() { if (Now == Doing.Asleep) Rove(0.55f); }

        void Rung() => Asked(true);

        /// <summary>Somebody waved, or rang the bell. On its way home it turns round as soon as it is back on its round.</summary>
        void Asked(bool rang = false)
        {
            if (Now == Doing.Swimming) { Call(rang); return; }
            if (Now == Doing.Asleep || Now == Doing.Waking) return;
            hears = rang; // a wave after the bell is a wave
            if (Now == Doing.Leaving && !Ridden) again = true;
            bool flies = Player.Exists && (Player.Current.State == MoveState.Air || Player.Current.State == MoveState.Glide);
            if (Now == Doing.Waiting && !Ridden && Player.Exists && !flies) // whoever waves on the way up to it gets a song
            {
                // It waits already. Close by it shows where, too far away it comes round once more.
                Vector3 me = Player.Current.Position, foot = column.transform.position;
                if (LandmarkMath.FlatDistance(me, foot) > 40f || Mathf.Abs(me.y - foot.y) > 12f)
                {
                    again = true;
                    Tell(rang ? "It has heard you. It is on its way." : "It has seen you. It swims round to you, that takes a moment.");
                    Leave();
                    return;
                }
                Point();
            }
            if (time > nextCheer) Cheer();
        }

        // Somebody plays an instrument. It listens to a few notes first, lets the phrase end, and joins in.
        void Listen(int note)
        {
            if (Now == Doing.Asleep || Now == Doing.Waking || !Player.Exists) return;
            heard = time - heardAt < 6f ? heard + 1 : 1;
            heardAt = time;
            if (heard < 5 || time < nextCheer || Vector3.Distance(here.position, Player.Current.Position) > 430f) return;
            heard = 0;
            joinsAt = time + 1.2f;
        }

        /// <summary>It answers: a song, the birds rise, a breath, and it leans over and back like somebody who waves with a whole wing.</summary>
        void Cheer()
        {
            nextCheer = time + 14f;
            if (singing <= 0f) Sing(0.9f);
            birds.Rise();
            gulls.Rise();
            if (Ridden) for (int i = -1; i <= 1; i += 2) Fx.Play(FxKind.Petals, here.TransformPoint(new Vector3(4.5f * i, 1.2f, 17f)), Vector3.up, 1.5f); // its meadow joins in
            if (Now != Doing.Swimming || Ridden && !Calm) return; // not low over the trees, and nobody is tipped off their feet
            rollIn = 2.4f; // first the song, then the lean
            rollSize = (Ridden ? 8f : 17f) * (Random.value < 0.5f ? -1f : 1f);
            if (!Ridden) Blow(0.5f, 0.35f);
        }

        /// <summary>The rider sits, or stands still near the middle of the back.</summary>
        bool Calm => Player.Exists && (Player.Current.State == MoveState.Attached || Player.Current.State == MoveState.Ground && Player.Current.MoveInput.sqrMagnitude < 0.05f && Mathf.Abs(here.InverseTransformPoint(Player.Current.Position).x) < 6f);

        float Roll(float dt)
        {
            if (rollIn > 0f && (rollIn -= dt) <= 0f) rollAge = 0f;
            if (rollAge >= RollSeconds) return 0f;
            rollAge += dt;
            float u = Mathf.Clamp01(rollAge / RollSeconds);
            return rollSize * Mathf.Sin(u * 2f * Mathf.PI) * Mathf.Sin(u * Mathf.PI) * (1f - 0.6f * Mathf.Clamp01(Mathf.Abs(flight.Bank) / 9f));
        }

        // ---------------------------------------------------------------- every frame
        // At the usual time: after the player has walked and before late updates, which carry the player along with the ground.
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (!body.Whole) return;
            if (dt <= 0f) { Flock(0f); Guests(0f); return; } // time stands still for a photo, and the birds should be in it
            time += dt;
            Feel(dt);
            if (Game.Playing && Now != Doing.Asleep && Now != Doing.Waking && Player.Exists && GameInput.EmoteDown && Player.Current.State != MoveState.Attached) Asked();
            if (joinsAt > 0f && time > joinsAt) { joinsAt = -1f; if (time > nextCheer) Cheer(); }
            switch (Now)
            {
                case Doing.Asleep: Sleep(dt); break;
                case Doing.Waking: Wake(dt); break;
                case Doing.Swimming: Swim(dt); break;
                case Doing.Coming: if (flight.Mode == SkyWhaleFlight.Way.Rest) Arrived(); else { Move(dt, 0.55f); Sweep(0.15f); } break;
                case Doing.Waiting: Wait(dt); break;
                case Doing.Leaving:
                    Move(dt, 0.9f);
                    Sweep(0.15f);
                    if (flight.Mode != SkyWhaleFlight.Way.Round) break;
                    Now = Doing.Swimming;
                    if (again) { again = false; Call(hears); }
                    break;
            }
            flight.Step(dt);
            Place(dt);
            body.Pose(dt);
            eyeAt.position = here.position + body.OnHead(SkyWhaleBody.Eye) - here.TransformPoint(SkyWhaleBody.Eye);
            Eyes(dt);
            body.Blow(Now != Doing.Asleep && clock >= 0f || crust.Overlooked, flight.Velocity);
            body.Shine(Now == Doing.Asleep ? 0f : 1f);
            Dress(dt);
            crust.Drift(time);
            crust.Tick(dt);
            mist.Tick(body.OnHead(SkyWhaleBody.Blowhole), here.up, flight.Velocity, dt);
            shadow.Tick(body.Root, Now == Doing.Asleep ? 0.55f : 0.9f);
            omen.Tick(Now == Doing.Asleep, dt);
            Flock(dt);
            var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
            bool close = Now != Doing.Asleep && cam != null && (cam.transform.position - here.position).sqrMagnitude < 75f * 75f;
            pollen.Amount = Mathf.MoveTowards(pollen.Amount, close ? 1f : 0f, dt * 0.4f);
            Guests(dt);
            Light(dt);
            if (close && time > nextPetals)
            {
                // the flight plucks at the cherry tree
                nextPetals = time + Random.Range(0.5f, 1.3f);
                Fx.Play(FxKind.Petals, body.Crown + Random.insideUnitSphere * 1.2f, here.up * 0.35f - flight.Velocity.normalized, 1.1f);
            }
            Hold(dt);
            Voice(dt);
        }

        /// <summary>Butterflies and gulls on its back.</summary>
        void Guests(float dt)
        {
            bool free = Now != Doing.Asleep && Now != Doing.Waking, visitor = Player.Exists && onBack;
            Vector3 stands = visitor && body.Back != null ? body.Back.InverseTransformPoint(Player.Current.Position + Vector3.up * 0.6f) : Vector3.zero;
            guests.Tick(body.Back, free, visitor, stands, dt);
            if (dt > 0f) gulls.Tick(body.Back, free, visitor, stands, flight.Velocity.magnitude, dt);
        }

        // At dusk the flowers around whoever rides along light up. This is what they do for the figure between them, on the side that the camera sees.
        void Light(float dt)
        {
            bool on = onBack && Now != Doing.Asleep && Now != Doing.Waking && Player.Exists;
            glow = Mathf.MoveTowards(glow, on ? Mathf.Clamp01(1.05f - 1.2f * Clock.Daylight) : 0f, dt * 0.7f);
            if (glow > 0f && Player.Exists)
            {
                Vector3 me = Player.Current.Position;
                lamp.transform.position = me + here.up * 1.9f + Vector3.ProjectOnPlane(SkySystem.View() - me, here.up).normalized * 1.6f;
            }
            LandmarkFx.Dim(lamp, glow * 2.6f);
        }

        void Flock(float dt) { if (Now != Doing.Asleep && (Now != Doing.Waking || clock > 30f)) birds.Tick(here, flight.Velocity, dt); }

        void Place(float dt)
        {
            float still = Now == Doing.Asleep || Now == Doing.Waiting || flight.Mode == SkyWhaleFlight.Way.Rest ? 1f : 0f;
            breath = Mathf.MoveTowards(breath, still, dt * 0.35f);
            float sway = Mathf.Sin(time * 2f * Mathf.PI / 9f) * 0.5f * LandmarkMath.Smooth(breath);
            here.SetPositionAndRotation(flight.Position + Vector3.up * sway, flight.Rotation * Quaternion.Euler(0f, 0f, Roll(dt)));
        }

        /// <summary>Is somebody on its back?</summary>
        void Feel(float dt)
        {
            bool on = false;
            if (Player.Exists)
            {
                var p = Player.Current;
                Vector3 at = here.InverseTransformPoint(p.Position);
                bool within = Mathf.Abs(at.x) < 19f && at.z > -36f && at.z < 45f && at.y > -9f && at.y < 7f;
                on = within && at.y < 5f && (p.State == MoveState.Ground || p.State == MoveState.Attached);
                // a jump on its back is still a ride
                offFor = on ? 0f : offFor + dt;
                if (!on && onBack && within && p.State == MoveState.Air && offFor < 1.5f) on = true;
            }
            onBack = on;
            onBackFor = on ? onBackFor + dt : 0f;
            Ridden = on && Now != Doing.Asleep;
            if (Ridden && onBackFor > 0.7f && Game.Playing) Progress.Discover("sky_back"); // while it sleeps it is a rock, and nobody shall know better
            float lean = Ridden ? 9f : 20f;
            flight.Lean = Mathf.MoveTowards(flight.Lean, lean, dt * 4f);
            flight.Cruise = Ridden ? 12f : 14.5f;
        }

        // ---------------------------------------------------------------- asleep
        void Sleep(float dt)
        {
            if (!Progress.AllAwake) { awakeFor = 0f; return; }
            awakeFor += dt;
            if (!omen.Told && awakeFor > 11.5f && hintFor < 0f && Free(true)) omen.Begin(here.position);
            if (awakeFor < 20f || omen.Coming) return;
            if (hintFor < 0f)
            {
                if (!Free(false)) return;
                hintFor = 0f;
                if (Settings.Hints) Hud.Screen?.Hint("Something in the sky is singing. Look up at the big rock.", 7f);
                Sfx.Play2D("whale_song_4", 0.3f, 0.75f);
                return;
            }
            hintFor += dt;
            if (hintFor < 2.5f || !Free(hintFor > 100f)) return;
            if (hintFor > 60f || onBack || Seen()) WakeUp();
        }

        /// <summary>Nobody talks, sits, films or takes a picture right now.</summary>
        static bool Free(bool evenSeated) => Game.Playing && Player.Exists && (Cam.Rig == null || !Cam.Rig.InFilm) && !VillagerSystem.Talking
            && Home.Now == null && (evenSeated || Player.Current.State != MoveState.Attached); // the finale waits until somebody comes out of a house

        bool Seen()
        {
            var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
            if (cam == null) return false;
            Vector3 eye = cam.transform.position, way = here.position + Vector3.down * 8f - eye;
            float far = way.magnitude - 60f; // its skin is about that much nearer than its middle
            if (far <= 1f) return true;
            if (Vector3.Angle(cam.transform.forward, way) > 14f) return false;
            return !Physics.Raycast(eye, way.normalized, out var hit, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(transform);
        }

        // ---------------------------------------------------------------- the awakening
        /// <summary>Starts the ending of the game.</summary>
        public void WakeUp()
        {
            if (Now != Doing.Asleep || !body.Whole) return;
            Now = Doing.Waking;
            clock = -0.22f; // the film dips to black for a moment first
            Progress.WakeWhale();
            WeatherDirector.Current?.Clear(600f, 5f);
            if (Clock.Hour > 18.4f || Clock.Hour < 6.6f) WeatherDirector.Current?.SetHour(7.1f, 6f); // it wakes with the sun
            Sfx.Play2D("wake_whale", 0.95f); // a chord in the key of the finale, which begins under it; its great breath falls on the breaking of the shell
            Cam.Rig?.Shake(0.10f, 9f);
            if (onBack && Player.Current.State == MoveState.Ground) TakePlayer();
            Cam.Rig?.PlayFilm(SkyWhaleFilm.Shots(here, eyeAt), LetPlayerGo);
        }

        void Wake(float dt)
        {
            float was = clock;
            clock += dt;
            float t = clock;
            crust.Break(t);
            if (Passed(was, 12.2f)) crust.Set(false);
            if (Passed(was, SkyWhaleFilm.Leaves)) flight.Follow(SkyWhaleFilm.Dance(flight.Position, flight.Yaw), SkyWhaleFilm.HomeAt);

            body.Shut = SkyWhaleFilm.Read(SkyWhaleFilm.Shut, t);
            body.Fold = SkyWhaleFilm.Read(SkyWhaleFilm.Fold, t);
            body.Arch = SkyWhaleFilm.Read(SkyWhaleFilm.Arch, t);
            body.Stroke = stroke = SkyWhaleFilm.Read(SkyWhaleFilm.Stroke, t);
            body.Beat = SkyWhaleFilm.Read(SkyWhaleFilm.Beat, t);
            body.Mouth = SkyWhaleFilm.Read(SkyWhaleFilm.Mouth, t);
            body.Steer = steer = LandmarkMath.Damp(steer, Mathf.Clamp(flight.Turning / 13f, -1f, 1f), 1.4f, dt);
            body.HeadYaw = headYaw = SkyWhaleFilm.Read(SkyWhaleFilm.Look, t) + steer * 7f;

            if (Passed(was, 15.7f)) Blow(1f, 1.5f); // the first breath, seen from above
            if (Passed(was, 14.7f)) Sfx.Play2D("whale_song_3", 1f, 1f);
            if (Passed(was, 21.2f)) Sfx.Play("sail_whoosh", here.position, 0.9f, 0.5f, 260f);
            if (Passed(was, 26.4f)) Sfx.Play2D("ice_wind_gust", 0.8f, 0.7f);
            if (Passed(was, 27.8f)) { Sfx.Play2D("ice_wind_gust", 1f, 0.55f); Cam.Rig?.Shake(0.22f, 2.6f); }
            if (Passed(was, 33.4f)) Sfx.Play2D("whale_song_1", 0.9f, 1f);
            if (Passed(was, 36.6f)) Progress.Discover("whale", true);
            WakeZones.Gale = SkyWhaleFilm.Read(SkyWhaleFilm.Gale, t);
            Sweep();
            if (t > SkyWhaleFilm.Home - 0.5f && flight.Mode == SkyWhaleFlight.Way.Round) { WakeZones.Gale = 0f; Now = Doing.Swimming; nextSong = time + 25f; }
        }

        bool Passed(float was, float moment) => was < moment && clock >= moment;

        /// <summary>The wind under its belly when it passes low: the grass lies down, leaves and petals fly, trees shake.</summary>
        void Sweep(float every = 0.07f)
        {
            Vector3 at = here.position;
            float ground = Mathf.Max(Island.Height(at.x, at.z), 0f), low = Mathf.InverseLerp(70f, 42f, at.y - ground) * Mathf.InverseLerp(6f, 18f, flight.Velocity.magnitude);
            if (low <= 0f || time < nextWind) return;
            nextWind = time + every;
            var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
            Vector3 eye = Game.Mode == GameMode.Film && cam != null ? cam.transform.position : Player.Exists ? Player.Current.Position : at;
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = here.TransformPoint(new Vector3(Random.Range(-34f, 34f), 0f, Random.Range(-30f, 34f)));
                p.y = Island.Height(p.x, p.z);
                if (LandmarkMath.FlatDistance(p, eye) < 24f) Fx.Trample(p, Random.Range(2.5f, 5.5f), low);
                if (p.y > 0.4f && LandmarkMath.FlatDistance(p, eye) < 75f) Fx.Play(i == 0 ? FxKind.Petals : i == 1 ? FxKind.Leaves : FxKind.Grass, p + Vector3.up * 0.6f, (flight.Velocity.normalized + Vector3.up * 0.5f).normalized, 1.6f + 1.4f * low);
            }
            Vector3 trees = here.TransformPoint(new Vector3(Random.Range(-30f, 30f), 0f, Random.Range(0f, 30f)));
            trees.y = Island.Height(trees.x, trees.z);
            Fx.Shake(trees, 15f);
        }

        // ---------------------------------------------------------------- awake
        void Swim(float dt)
        {
            Move(dt, 1f);
            Hear();
            if (Game.Playing && !Progress.Found("whale") && (clock > 0f || Seen())) Progress.Discover("whale"); // whoever saw it wake has seen it
            if (showsCall || time < 5f || !Game.Playing) { }
            else if (Progress.Has("hint_whale")) showsCall = true;
            else if (Hud.Screen != null && Settings.Hints)
            {
                showsCall = true;
                Progress.Set("hint_whale");
                Hud.Screen.Hint(Player.Exists && !OpenSky.Above(Player.Current.Position) ? "Go out into the open and wave with [Emote]. It will come down to you." : "Wave with [Emote] and it will come down to you.", 9f);
            }
        }

        /// <summary>Bends the body to what the flight does. calm 1: long glides between the strokes.</summary>
        void Move(float dt, float effort)
        {
            float climb = Mathf.Clamp(flight.Velocity.y / 4f, -1f, 1f), pulse = LandmarkMath.Smooth(0.5f + 1.3f * LandmarkMath.Wander(time * 0.055f, 3f));
            float goal = Ridden ? 0.2f + 0.08f * climb : Mathf.Clamp01(0.32f + 0.5f * pulse + 0.4f * climb) * effort;
            stroke = LandmarkMath.Damp(stroke, goal, 0.6f, dt);
            body.Stroke = stroke;
            body.Beat = LandmarkMath.Damp(body.Beat, 0.085f + 0.05f * Mathf.Max(climb, 0f) + 0.02f * pulse, 0.5f, dt);
            steer = LandmarkMath.Damp(steer, Mathf.Clamp(flight.Turning / 11f, -1f, 1f), 0.8f, dt);
            body.Steer = steer;
            body.Arch = LandmarkMath.Damp(body.Arch, Ridden ? 0f : 0.25f * climb, 0.5f, dt);
            Face(steer * 9f, -4f * climb, dt);
            Blink(dt);
            if (time > nextSong && Now != Doing.Asleep) Sing(0.75f);
            // now and then it lies over for whoever rides along, and says so first
            if (Ridden && Now == Doing.Swimming && onBackFor > 25f && time > nextRoll && Calm) { nextRoll = time + Random.Range(55f, 90f); Cheer(); }
            if (time < nextBlow || Now == Doing.Waking) return;
            nextBlow = time + Random.Range(26f, 48f);
            Blow(0.9f, 0.6f);
            Sfx.Play("ice_wind_gust", body.OnHead(SkyWhaleBody.Blowhole), 0.4f, 1.3f, 170f);
        }

        void Face(float yaw, float pitch, float dt)
        {
            headYaw = LandmarkMath.Damp(headYaw, yaw, 0.7f, dt);
            headPitch = LandmarkMath.Damp(headPitch, Ridden ? 0f : pitch, 0.7f, dt);
            body.HeadYaw = headYaw;
            body.HeadPitch = headPitch;
        }

        void Blink(float dt)
        {
            if (time > nextBlink) { nextBlink = time + Random.Range(5f, 12f); blink = 0f; }
            blink = Mathf.Min(blink + dt / 0.62f, 1f);
            body.Shut = blink < 1f ? Mathf.Sin(blink * Mathf.PI) : 0f;
        }

        /// <summary>It comes, or has come, because somebody waved, and not because the bell or the stones rang.</summary>
        internal bool Waved => !hears && (Now == Doing.Coming || Now == Doing.Waiting);

        /// <summary>It heard somebody wave, or the bell. Comes when there is a place for it near the player.</summary>
        public void Call(bool rang = false)
        {
            if (!body.Whole || Now == Doing.Asleep || Now == Doing.Waking) return;
            if (Ridden) { if (time > nextCheer) Cheer(); return; }
            if (singing <= 0f) Sing(1f); // a song already on its way says yes as well
            if (Now != Doing.Swimming || !Player.Exists) return;
            var p = Player.Current;
            Vector3 spot = p.Position;
            bool stands = p.State == MoveState.Ground || p.State == MoveState.Attached, high = Island.Ready && spot.y - Island.Height(spot) > 14f;
            if (!stands || high) { Tell("It has seen you. Stand on the ground, then it can come."); return; }
            if (asking) return;
            if (!OpenSky.Find(spot, out spot)) { Tell("It cannot come close enough here. Try a more open place."); return; } // under a roof its breath would only press them against the beams
            asking = true;
            hears = rang;
            aside = LandmarkMath.FlatDistance(spot, p.Position) > ColumnWidth * 0.5f;
            column.transform.position = spot;
            flight.Ask(spot, 23f);
        }

        /// <summary>The answer to somebody who has called. Also for those who want no tips: they have asked.</summary>
        static void Tell(string text) => Hud.Screen?.Hint(text, 6f);

        /// <summary>It has thought about it.</summary>
        void Hear()
        {
            if (!asking || flight.Answer == null) return;
            asking = false;
            if (flight.Answer == false) { Tell("It cannot come close enough here. Try a more open place."); return; }
            Now = Doing.Coming;
            if (Progress.Has("whale_came") && !aside) { Tell(hears ? "It has heard you. It is on its way." : "It has seen you. It is on its way."); return; }
            Tell(aside ? hears ? "It has heard you. Go out into the open, there it can reach you." : "It has seen you. Go out into the open, there it can reach you."
                : hears ? "It has heard you. Wait here, the wind will come for you." : "It has seen you. Wait here, the wind will come for you.");
        }

        /// <summary>Whoever stands there goes up with its breath: close enough, and no roof in between.</summary>
        bool Lifts(Vector3 me)
        {
            Vector3 foot = column.transform.position;
            return LandmarkMath.FlatDistance(me, foot) < ColumnWidth * 0.72f && Mathf.Abs(me.y - foot.y) < 3f
                && !Physics.CheckCapsule(me + Vector3.up * 2.2f, me + Vector3.up * 14f, 0.6f, 1, QueryTriggerInteraction.Ignore); // a sweep would overlook the roof whose post one leans against
        }

        /// <summary>Shows whoever is not standing in it where its breath rises.</summary>
        void Point()
        {
            if (!Player.Exists || Lifts(Player.Current.Position)) return;
            if (LandmarkMath.FlatDistance(Player.Current.Position, column.transform.position) < 60f && Player.Current.State != MoveState.Glide) // a turning view turns the way of whoever has gone on
                Cam.Rig?.Toward(column.transform.position + Vector3.up * 5f, 4f);
            Tell("Walk into the rising wind beside its eye. It carries you up.");
            nextLift = Mathf.Max(nextLift, time);
        }

        void Arrived()
        {
            Now = Doing.Waiting;
            waited = boarded = 0f;
            nextLift = time + 1.6f;
            Vector3 foot = column.transform.position;
            column.height = Mathf.Max(flight.Position.y + 13f - foot.y, 24f);
            column.carriesTo = here;
            float side = Mathf.Sign(here.InverseTransformPoint(foot).x); // the wing glides on a little after it is let go, and comes down next to the bench
            column.carriesOnto = new Vector3(5f * side, body.Floor(5f * side, 14f, 0f), 14f);
            column.active = true;
            threads.Transform.position = foot + Vector3.up * 13f;
            Blow(1f);
            Sfx.Play("ice_wind_gust", foot, 0.9f, 0.7f, 90f);
            Fx.Play(FxKind.WindRing, foot + Vector3.up * 0.3f, Vector3.up, 4f);
            Point();
        }

        void Wait(float dt)
        {
            waited += dt;
            body.Stroke = stroke = LandmarkMath.Damp(stroke, Ridden ? 0.05f : 0.14f, 0.6f, dt);
            body.Beat = LandmarkMath.Damp(body.Beat, 0.07f, 0.5f, dt);
            body.Arch = LandmarkMath.Damp(body.Arch, 0f, 0.6f, dt);
            body.Steer = steer = LandmarkMath.Damp(steer, 0f, 0.8f, dt);
            Blink(dt);
            threads.Amount = Mathf.MoveTowards(threads.Amount, 1f, dt);
            Vector3 foot = column.transform.position, me = Player.Exists ? Player.Current.Position : foot, seen = here.InverseTransformPoint(me);
            Face(Ridden ? 0f : Mathf.Clamp(Mathf.Atan2(seen.x, Mathf.Max(seen.z, 10f)) * Mathf.Rad2Deg * 0.3f, -11f, 11f), Mathf.Clamp(-seen.y * 0.2f, 0f, 7f), dt);
            Fx.Trample(foot, 4.5f, 0.5f);
            if (time > nextSong) Sing(0.6f);

            boarded = Ridden ? boarded + dt : 0f;
            bool near = LandmarkMath.FlatDistance(me, foot) < 60f && Player.Exists;
            // whoever is in the air beside it is on the way up
            bool rises = near && waited < 4f * WaitsFor && (Player.Current.State == MoveState.Air || Player.Current.State == MoveState.Glide);
            if (boarded > 4f || waited > WaitsFor && !Ridden && !rises && (!near || waited > 2.2f * WaitsFor)) { Leave(); return; }
            if (!near || Ridden || time < nextLift || !Game.Playing) return;
            var p = Player.Current;
            if (p.State != MoveState.Ground || !Lifts(me))
            {
                if (p.State == MoveState.Ground && waited > 6f && time > nextLift + 9f) { nextLift = time; if (Settings.Hints) Hud.Screen?.Hint("Walk into the rising wind beside its eye. It carries you up.", 5f); }
                return;
            }
            nextLift = time + 3.2f;
            Blow(0.6f);
            Fx.Play(FxKind.WindRing, me + Vector3.up * 0.2f, Vector3.up, 3f);
            Fx.Play(FxKind.Leaves, me, Vector3.up, 1.6f);
            Sfx.Play("wing_burst", me, 0.7f, 0.8f, 40f);
            p.Launch(Vector3.up * 10.5f);
            if (Settings.Hints) Hud.Screen?.Hint("The wind carries you up.", 5f);
        }

        void Leave()
        {
            Quiet();
            if (Ridden) Progress.Set("whale_came");
            Now = Doing.Leaving;
            flight.Leave(Ridden ? 12f : 14.5f);
        }

        void Quiet()
        {
            if (column != null) { column.active = false; column.carriesTo = null; }
            if (threads != null) threads.Amount = 0f;
        }

        // ---------------------------------------------------------------- voice and breath
        void Sing(float volume)
        {
            nextSong = time + Random.Range(42f, 88f);
            singing = 5.5f;
            Sfx.Play("whale_song", body.HeadAt, volume, 1f, 340f);
        }

        void Blow(float power, float seconds = 1.1f) => mist.Blow(power, seconds);

        /// <summary>In the film its eye finds the one who looks into it. Later it keeps an eye on the player whenever they are near its head.</summary>
        void Eyes(float dt)
        {
            if (Now == Doing.Waking)
            {
                var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
                body.Watch(cam != null && clock > SkyWhaleFilm.Finds, cam != null ? cam.transform.position : Vector3.zero, dt);
                return;
            }
            Vector3 at = Player.Exists ? Player.Current.Position + Vector3.up * 1.2f : Vector3.zero;
            body.Watch(Player.Exists && Now != Doing.Asleep && (at - body.HeadAt).sqrMagnitude < 120f * 120f, at, dt);
        }

        void Voice(float dt)
        {
            if (hum == null && Sfx.Backend != null)
            {
                hum = Sfx.Loop("whale_hum", here, 0f, 190f);
                rush = Sfx.Loop("wind_strong", here, 0f, 150f);
            }
            singing -= dt;
            if (Now != Doing.Waking && Now != Doing.Asleep) body.Mouth = LandmarkMath.Damp(body.Mouth, singing > 0f ? 0.7f : 0f, 1.6f, dt);
            if (hum != null) hum.Volume = LandmarkMath.Damp(hum.Volume, Now == Doing.Asleep ? (Progress.AllAwake ? 1f : 0.5f) : 0.42f, 0.8f, dt);
            if (rush != null) rush.Volume = LandmarkMath.Damp(rush.Volume, Now == Doing.Asleep || Ridden ? 0f : 0.55f * Mathf.InverseLerp(9f, 26f, flight.Velocity.magnitude), 1.5f, dt);
        }

        // ---------------------------------------------------------------- somebody stood on the rock when it woke
        void TakePlayer()
        {
            holding = true;
            hold ??= new LandmarkStand(body.Back != null ? body.Back : here);
            hold.Take(Player.Current, PlayerPose.Crouch, false, 0.3f);
            heldAt = here.InverseTransformPoint(Player.Current.Position);
            heldFloor = body.Floor(heldAt.x, heldAt.z, heldAt.y);
            heldTurn = Quaternion.Inverse(here.rotation) * Quaternion.LookRotation(LandmarkMath.Flat(Player.Current.Forward + here.forward * 0.01f).normalized);
        }

        Vector3 heldAt;
        Quaternion heldTurn;
        float heldFloor;

        void Hold(float dt)
        {
            if (!holding) return;
            if (!Player.Exists || Player.Current.State != MoveState.Attached) { holding = false; return; }
            // the shell under the feet dissolves: sink onto the moss below it
            if (clock > 4f) heldAt.y = Mathf.MoveTowards(heldAt.y, heldFloor, dt * 1.2f);
            hold.Move(here.TransformPoint(heldAt), here.rotation * heldTurn, dt);
        }

        void LetPlayerGo()
        {
            if (!holding) return;
            holding = false;
            if (Player.Exists && Player.Current.State == MoveState.Attached) Player.Current.Detach();
        }
    }

    /// <summary>Its shadow on the land. The pipeline's own shadows end long before they get there.</summary>
    internal sealed class SkyWhaleShadow
    {
        static readonly int Body_ = Shader.PropertyToID("_Body"), Half_ = Shader.PropertyToID("_Half"), Strength_ = Shader.PropertyToID("_Strength"), Sun_ = Shader.PropertyToID("_SwSunDir");
        readonly Material look;
        readonly MeshRenderer box;

        public SkyWhaleShadow(Transform parent)
        {
            look = LandmarkFx.Make("SkyShadow");
            box = LandmarkFx.Show("Shadow of the whale", parent, LandmarkFx.Box, look, new Bounds(Vector3.zero, Vector3.one));
            if (look != null) look.SetVector(Half_, new Vector4(15f, 42f, 30f, 0.34f));
        }

        public void Tick(Transform whale, float strength)
        {
            if (look == null) return;
            Vector3 sun = Shader.GetGlobalVector(Sun_), at = whale.position;
            bool on = strength > 0.004f && sun.y > 0.1f && Island.Ready;
            if (box.enabled != on) box.enabled = on;
            if (!on) return;
            // The shader itself stretches the box from the whale along the light down to the sea. Here Unity only learns where that is.
            const float round = 74f, low = -4f; // from the middle to the farthest corner; the floor of the box
            Vector3 lid = at + Vector3.down * 8f, floor = lid - sun * ((lid.y - low) / Mathf.Max(sun.y, 0.2f));
            floor.y = low;
            var all = new Bounds(lid, Vector3.zero);
            all.Encapsulate(floor);
            all.Expand(new Vector3(2f * round, 2f, 2f * round));
            box.bounds = all;
            look.SetVector(Body_, new Vector4(lid.x, lid.y, lid.z, whale.eulerAngles.y * Mathf.Deg2Rad));
            look.SetFloat(Strength_, Mathf.Min(0.8f * strength, 1f));
        }

        public void Dispose() { if (look != null) Object.Destroy(look); }
    }
}
