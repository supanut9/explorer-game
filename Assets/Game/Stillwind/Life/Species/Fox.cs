using UnityEngine;

namespace Stillwind
{
    /// <summary>The fox. It watches from the edge of the forest and runs away, twice. The third time it stays, if you let it
    /// come to you. This half is the story of how you become friends, FoxFriend.cs is what happens afterwards.</summary>
    public sealed partial class Fox : Companionable
    {
        const string FirstFlight = "fox_flee_1", SecondFlight = "fox_flee_2", Friend = "fox_friend";

        enum State
        {
            Watch, Startled, LookBack, Vanish, Wary, Sniff, Friends,        // before
            Follow, Ahead, Wait, Nose, Pounce, Beside, Fire, Point, Joy, Gift, Drink     // after
        }

        readonly Vector3 _gate, _forest;
        State _state;
        float _span = 5f, _trust, _pause, _seen, _away, _drop, _wave, _still;
        int _gesture;
        bool _gone, _yipped, _ate, _close, _wet, _toldOnce;
        Vector3 _from, _aside;

        public bool IsFriend => _friend;
        bool _friend;
        // How often it has run away already.
        static int Flights => Progress.Has(SecondFlight) ? 2 : Progress.Has(FirstFlight) ? 1 : 0;

        public Fox(Vector3 gate, Vector3 forest, uint seed) : base("fox", "fox", seed, 1f)
        {
            _gate = gate; _forest = forest;
            Feet.Domain = Domain.LandAndWater;
            Feet.Radius = 0.2f; Feet.Accel = 9f; Feet.Brake = 9f; Feet.Agility = 5.5f;
            if (Exists) _mouth = new Mouth(Body);
        }

        public override float Importance => 3f;
        public override Vector3 Position => Feet.Position + Vector3.up * (_wave - _drop);
        /// <summary>Has slipped away and is nowhere to be found for the moment.</summary>
        public override bool Concealed => _gone;

        public override string FriendlyPrompt => Food.InHand ? "Share it with the fox" : "Pet the fox";
        public override bool Welcomes => _friend && !_gone && _drop < 0.05f && base.Welcomes;
        protected override float Bliss => 5f;

        void Yip(float volume = 0.7f) => Sfx.Play("fox", Rig.HeadAt, volume, Pitch(), 55f);

        void Enter(State s)
        {
            _state = s; Since = 0f; _pause = 0f;
            if (_mouth.Full && s != State.Gift) _mouth.Drop(Feet.Forward * 0.5f);
            _span = s switch { State.LookBack => Rng.NextFloat(1.3f, 2.2f), State.Friends => 4.6f, State.Point => 6.5f, State.Joy => 3.4f, State.Wait => 7f, State.Ahead => 8f, State.Nose => 9f, _ => 10f };
        }

        public override void Arrive()
        {
            StopPetting();
            _mouth.Empty();
            Fear = 0f; _trust = 0f; _drop = _wave = 0f;
            _friend = Progress.Has(Friend);
            _gone = true; _away = 0f;
            Senses.Runner(1, Position, -1f);
            if (_friend) { CatchUp(); return; }
            Appear();
        }

        public override void StartOver()
        {
            base.StartOver();
            _toldOnce = _wet = false; _still = _seen = _lost = 0f; _gesture = 0; _idea = 8f; _point = 30f; _thanks = 0; _thirst = 60f; _owes = 0f;
        }

        // ---------------------------------------------------------------- before

        // Steps out where it can be seen, but never while somebody is looking at the spot.
        void Appear()
        {
            int flights = Flights;
            float gate = Vector3.Distance(Senses.At, _gate);
            if (gate > 125f && Vector3.Distance(Senses.At, _forest) > 120f) return;
            for (int i = 0; i < 10; i++)
            {
                Vector3 at;
                if (flights == 0 || gate > 70f && Vector3.Distance(Senses.At, _forest) > 95f)
                {
                    // Beside the old arch, in the open, where the path goes in.
                    if (!Habitat.TrySpot(_gate, 3f, 13f, 0.6f, Domain.Land, ref Rng, out at)) continue;
                }
                else if (!Habitat.TrySpot(Senses.At, 15f, 27f, 0.6f, Domain.Land, ref Rng, out at) || (Island.BiomeAt(at) != Biome.Forest && Vector3.Distance(at, _gate) > 45f)) continue;
                float d = Senses.Distance(at);
                if (d < 14f || (d < 90f && Senses.OnScreen(at, 1f)) || Mathf.Abs(at.y - Senses.At.y) > 9f && d < 40f) continue;
                Vector3 look = Senses.At - at;
                Feet.Put(at, Mathf.Atan2(look.x, look.z));
                _gone = false; _yipped = false; _seen = 0f; _trust = 0f; Fear = 0f;
                Enter(flights < 2 ? State.Watch : State.Wary);
                return;
            }
        }

        protected override void Think(float dt)
        {
            if (Petting || Feet.Leap >= 0f) return;
            if (!_friend && Progress.Has(Friend)) { _friend = true; Senses.Runner(1, Position, -1f); }       // a saved game was loaded
            else if (_friend && !Progress.Has(Friend)) { Arrive(); return; }    // a new one was started
            if (Game.Mode == GameMode.Title) return;                            // nobody is there to be trusted
            float d = Senses.Distance(Position);
            if (_friend) { Keep(dt, d); return; }

            Senses.Runner(1, Position, Feet.Speed);
            if (Senses.InView(Rig.ChestAt, 38f)) _seen += dt;
            switch (_state)
            {
                case State.Watch:
                    int flights = Flights;
                    if (!_yipped && d < 30f) { _yipped = true; Yip(0.6f); }     // "I see you"
                    if (d > 140f) { Slip(5f); break; }
                    bool run = Frightened(Senses.Dread(Position, flights == 0 ? 6.5f : 4.8f, flights == 0 ? 17f : 14f), dt);
                    // Somebody who waits is interesting. Two steps closer, then courage runs out all the same.
                    if (!run && Senses.StillFor > 6f && d < 20f)
                    {
                        if (_gesture == 0) { _gesture = 1; Vector3 near = Vector3.MoveTowards(Feet.Position, Senses.At, 2.4f); Feet.GoTo(near, 0.8f, 0.2f); _still = 0f; }
                        _still += dt;
                        run = _still > (flights == 0 ? 6f : 9f);
                    }
                    if (!run) break;
                    Bolt(13f);
                    if (_seen > 0.4f || d < 14f) Progress.Set(flights == 0 ? FirstFlight : SecondFlight);
                    break;
                case State.Startled:
                    if (Since < 0.22f) break;
                    if (Feet.Stuck && !Feet.Vault(Feet.Target - Position)) Feet.Halt();
                    if (!Feet.Going || Since > 5f) { Feet.Halt(); Enter(State.LookBack); }
                    break;
                case State.LookBack:
                    if (Since < _span && Senses.Dread(Position, 3f, 11f) < 1f) break;
                    if (Flights >= 2 && _still < 0f) { _still = 0f; Fear = 0.2f; Enter(State.Wary); break; }
                    Feet.GoTo(Deep(26f), 5.2f, 1f);
                    Enter(State.Vanish);
                    break;
                case State.Vanish:
                    if (Since > 1f && (!Senses.OnScreen(Position, 0.6f) || d > 55f || Since > 14f && d > 30f)) { Slip(Rng.NextFloat(9f, 16f)); Hint(); break; }
                    if (!Feet.Going || Feet.Stuck) { Feet.Halt(); Feet.GoTo(Deep(22f), 4.6f, 1f); }
                    break;
                case State.Wary: Trust(dt, d); break;
                case State.Sniff:
                    if (Senses.Speed > 1.4f || d > 3.6f) { _trust = 0.6f; Bolt(4f); _still = -1f; break; }
                    // The last steps are the longest ones.
                    if (d > 1.2f && !_close) { Feet.GoTo(Senses.At, Mathf.Lerp(0.28f, 0.6f, Mathf.Repeat(Since, 1.1f) < 0.7f ? 1f : 0f), 1.1f); if (Since < 5f && !Feet.Stuck) break; }
                    if (!_close) { _close = true; Since = 0f; Feet.Halt(); break; }
                    if (!_ate && Food.InHand && Since > 1.3f) { _ate = true; Food.Consume(); }
                    if (Since > (_ate ? 3.4f : 2.6f)) Befriend();
                    break;
            }
        }

        void Bolt(float far)
        {
            _from = Senses.At; _gesture = 0;
            Body.Flinch(1f);
            Feet.Halt();
            Vector3 way = AwayFromPlayer(0.4f), forest = _forest - Position; forest.y = 0f;
            if (Vector3.Dot(forest.normalized, way) > -0.3f) way = (way + forest.normalized * 0.5f).normalized;
            Vector3 to = Position + way * far;
            if (!Habitat.Free(to.x, to.z, 0.3f, Domain.Land)) Habitat.TrySpot(to, 0f, 7f, 0.4f, Domain.Land, ref Rng, out to);
            Feet.GoTo(to, 6.8f, 0.8f);
            Enter(State.Startled);
        }

        // Into the wood, away from the player.
        Vector3 Deep(float far)
        {
            Vector3 way = AwayFromPlayer(0.5f), forest = _forest - Position; forest.y = 0f;
            way = (way + forest.normalized * 0.35f).normalized;
            return Habitat.TrySpot(Position + way * far, 0f, 9f, 0.4f, Domain.Land, ref Rng, out Vector3 to) ? to : Position + way * 6f;
        }

        void Slip(float seconds) { _gone = true; _away = seconds; Feet.Halt(); Senses.Runner(1, Position, -1f); }

        // A thought, not an instruction. Once.
        void Hint()
        {
            if (Flights != 2 || _toldOnce) return;
            _toldOnce = true;
            Hud.Screen?.Caption("The fox keeps running away. Maybe it comes if I stand still and wait.", 6f);
        }

        /// <summary>Third meeting: it wants to come closer and does not dare to. Stillness, sitting low and food help.</summary>
        void Trust(float dt, float d)
        {
            if (Frightened(Senses.Dread(Position, Mathf.Lerp(4.2f, 0.7f, _trust), 13f), dt))
            {
                // Only a few jumps this time. It has already decided that it likes you.
                _trust *= 0.35f; _still = -1f;
                Bolt(8f);
                return;
            }
            float rate = -0.015f;
            if (Senses.StillFor > 0.8f) rate = 0.075f;
            if (Senses.Low && Senses.Speed < 1f) rate += 0.07f;
            if (Food.InHand && Senses.Noise < 0.4f) rate += 0.1f;
            if (Senses.Noise > 0.45f && d < 16f) rate = -0.3f;
            _trust = Mathf.Clamp01(_trust + rate * dt * (d < 24f ? 1f : 0f));
            if (d > 48f && !Senses.OnScreen(Position, 1f)) { Slip(4f); return; }
            if (_trust >= 1f && d < 2.6f) { Feet.Halt(); _ate = _close = false; Enter(State.Sniff); return; }
            if (Feet.Going) { if (Feet.Stuck) { Feet.Halt(); _pause = 0.4f; } return; }
            if (_pause > 0f) return;

            float ease = _trust * _trust * (3f - 2f * _trust), want = Mathf.Lerp(12f, 1.55f, ease);
            Vector3 to = Senses.At - Position; to.y = 0f;
            Vector3 way = to / Mathf.Max(to.magnitude, 0.01f);
            if (d > want + 0.7f)
            {
                // A few steps in a small curve, then stop and think again.
                Vector3 side = new Vector3(way.z, 0f, -way.x) * Rng.NextFloat(-0.35f, 0.35f);
                Feet.GoTo(Position + (way + side).normalized * Mathf.Min(d - want, Rng.NextFloat(1f, 3f) + (d > 18f ? 4f : 0f)), Mathf.Lerp(0.7f, 1.5f, (d - 3f) / 12f), 0.15f);
            }
            else if (d < want - 1.6f) Feet.GoTo(Position - way * 2f, 1.5f, 0.3f);
            _pause = Rng.NextFloat(0.9f, 2.6f) * Mathf.Lerp(1.2f, 0.6f, _trust);
            _gesture = Rng.NextInt(0, 5);
            Vector3 off = Somewhere() * 6f;
            _aside = Position + off + Vector3.up * 0.6f;
        }

        void Befriend()
        {
            _friend = true;
            Progress.Set(Friend);
            Progress.Discover("fox");
            Yip(0.9f);
            Fx.Play(FxKind.Hearts, Rig.HeadAt + Vector3.up * 0.25f, default, 1.2f);
            Fx.Play(FxKind.Sparkle, Rig.ChestAt, Vector3.up, 0.8f);
            Senses.Runner(1, Position, -1f);
            _side = Rng.NextBool() ? 1f : -1f;
            Enter(State.Friends);
        }

        // ---------------------------------------------------------------- how it looks

        protected override void Act(float dt)
        {
            _pause -= dt;
            Water(dt);
            if (Petting)
            {
                Feet.Push = Vector3.zero;
                if (!EnjoyPetting(dt)) Enter(State.Beside);
                Feet.Step(dt, false);
                return;
            }
            float d = Senses.Distance(Position);
            Feet.Push = _friend ? MakeWay(0.6f) : Vector3.zero;
            ref QuadPose p = ref Neutral();
            p.Swim = _drop > Body.Leg * 0.75f ? 1f : 0f;
            p.Panting = Mathf.MoveTowards(p.Panting, Feet.Speed > 5f ? 0.7f : 0f, dt * 0.1f);
            bool shut = false;
            switch (_state)
            {
                case State.Watch:
                    p.Sit = Feet.Going || _gesture == 1 ? 0f : 1f;
                    p.Ears = 1f; p.HeadLift = 0.55f; p.Wag = 0.1f; p.WagRate = 0.4f;
                    if (d < 60f) { LookAtPlayer(); if (!Feet.Going) Feet.Face(Senses.At); }
                    if (_gesture == 1 && !Feet.Going) { p.HeadLift = -0.15f; p.Paw = 0.7f; p.Crouch = 0.25f; }
                    else p.HeadTilt = Mathf.Repeat(Since, 7f) > 5.2f ? 0.3f : 0f;
                    break;
                case State.Startled:
                    p.Ears = -0.6f; p.Tail = 0.2f; p.Crouch = Since < 0.22f ? 1f : 0f;
                    break;
                case State.LookBack:
                    p.Ears = 1f; p.HeadLift = 0.8f; p.Tail = 0.2f;
                    if (Since > 0.15f) Feet.Face(Position + (Senses.At - Position) + new Vector3(0f, 0f, 0.01f));
                    LookAtPlayer();
                    p.Paw = Since > 0.6f ? 0.6f : 0f;
                    break;
                case State.Vanish:
                    p.Tail = 0.3f; p.Crouch = 0.15f;
                    break;
                case State.Wary: Hesitate(ref p); break;
                case State.Sniff:
                    // A long thin neck toward the hand, ready to jump back.
                    p.Ears = 0.7f; p.HeadLift = -0.2f + 0.1f * Mathf.Sin(Since * 9f); p.Crouch = _close ? Mathf.Lerp(0.35f, 0f, Since / 2f) : 0.4f; p.Tail = -0.2f;
                    Vector3 hand = Player.Exists && Player.Current.HandR != null ? Player.Current.HandR.position : Senses.At + Vector3.up * 0.8f;
                    LookAt(hand);
                    Feet.Face(Senses.At);
                    shut = _ate && Mathf.Repeat(Since, 0.5f) < 0.2f;
                    break;
                case State.Friends:
                    p.Wag = 1f; p.WagRate = 3f; p.Ears = 0.5f; p.Tail = 0.5f;
                    LookAtPlayer();
                    if (Since < 1.7f) { p.Bow = Since > 0.2f && Since < 1.5f ? 1f : 0f; p.HeadLift = 0.7f; Feet.Face(Senses.At); }
                    else Circle(1.5f, 3f);
                    break;
                default: Companion(ref p, dt, d, ref shut); break;
            }
            if (Senses.Rain > 0.4f && _state != State.Fire) { p.Ears = Mathf.Min(p.Ears, 0.1f); _wet = true; }
            if (_wet && Senses.Rain < 0.08f && _drop < 0.02f && Feet.Speed < 2f && Chance(0.9f, dt)) { _wet = false; Body.Shake(); Sfx.Play("fur_shake", Rig.ChestAt, 0.4f, 1.18f, 22f); Fx.Play(FxKind.Splash, Rig.ChestAt, Vector3.up, 0.5f); }
            Rig.Eyes.Shut = shut;
            Feet.Step(dt, Detail <= Detail.Near);
            if (Feet.Landed) Body.Land(Feet.Impact);
        }

        // What it does while it cannot decide: lifts a paw, smells the air, tilts its head, pretends to look at something else.
        void Hesitate(ref QuadPose p)
        {
            p.Ears = 0.9f; p.Tail = -0.15f + 0.3f * _trust;
            LookAtPlayer();
            if (Feet.Going) { p.HeadLift = -0.25f; p.Crouch = Mathf.Lerp(0.5f, 0.05f, _trust); return; }
            Feet.Face(Senses.At);
            switch (_gesture)
            {
                case 0: p.Paw = 0.9f; p.HeadLift = 0.1f; break;
                case 1: p.HeadLift = 0.45f + 0.12f * Mathf.Sin(Since * 11f); break;
                case 2: p.HeadTilt = 0.38f; p.HeadLift = 0.4f; break;
                case 3: p.Sit = 1f; p.Wag = 0.25f * _trust; p.WagRate = 1.2f; break;
                default: LookAt(_aside); p.Ears = 0.4f; break;
            }
        }

        void Circle(float radius, float pace)
        {
            Vector3 o = Position - Senses.At;
            float a = Mathf.Atan2(o.x, o.z) + _side * 0.9f;
            Feet.GoTo(Senses.At + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius, pace, 0.1f);
        }

        // Wades while its legs are long enough, then swims with the back above the water.
        void Water(float dt)
        {
            Vector3 at = Feet.Position;
            float depth = Feet.Leap >= 0f || Feet.Up ? 0f : Habitat.Depth(at.x, at.z, out _), before = _drop;
            _drop = Mathf.Lerp(_drop, Mathf.Min(depth, Body.Leg * 0.95f), LifeMath.Share(9f, dt));
            if (_drop < 1e-3f) _drop = 0f;
            float lift = 0f;
            bool afloat = _drop > Body.Leg * 0.75f;
            if (afloat) { _wet = true; if (Detail == Detail.Full && WaterSurface.TryGet(at, out float level, out _)) lift = Mathf.Clamp(level - at.y, -0.35f, 0.35f); }
            _wave = Mathf.Lerp(_wave, lift, LifeMath.Share(7f, dt));
            if (depth > 0.04f && before < 0.03f && _drop >= 0.03f && Detail == Detail.Full) { Fx.Ripple(at, 0.5f, 0.8f); Sfx.Play("splash_small", at, 0.35f, 1.2f, 20f); }
            if (depth > 0.04f && Detail == Detail.Full && Feet.Speed > 0.3f && (_wake -= dt) <= 0f) { _wake = 0.32f; Fx.Ripple(at, 0.3f, 0.45f); }
        }
        float _wake;

        protected override void Elsewhere(float dt)
        {
            StopPetting();
            if (Progress.Has(Friend) != _friend) { Arrive(); return; }
            if (_friend) { CatchUp(); return; }
            Senses.Runner(1, Position, -1f);
            if (!_gone) { if (Senses.Distance(Position) > 150f) Slip(2f); return; }
            // When the light goes it is out and about, and sometimes one can hear it from the path.
            bool dusk = Senses.Night > 0.15f && Senses.Night < 0.85f;
            _away -= dusk ? dt * 1.7f : dt;
            if (dusk && Senses.Rain < 0.3f && Chance(0.012f, dt) && Senses.Distance(_gate) < 130f) Sfx.Play("fox", Vector3.Lerp(_gate, _forest, 0.25f) + Vector3.up, 0.45f, Pitch(), 150f);
            if (_away <= 0f) Appear();
        }
    }
}
