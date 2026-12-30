using UnityEngine;

namespace Stillwind
{
    /// <summary>The village dog. Everybody is a friend, every smell is news, and rabbits are for running after, never for catching.
    /// Brings back what you throw, jumps at butterflies and believes that it can herd sheep.</summary>
    public sealed class Dog : Companionable
    {
        enum State { Sniff, Lie, Perk, Greet, Follow, Sit, Chase, Proud, Farewell, Home, Scared, Flutter, Fetch, Grab, Bring, Give }

        readonly Vector3 _home;
        State _state;
        float _span = 5f, _company, _missed, _side = 1f, _chaseAgain, _tilt, _rub, _shore, _flyAgain = 15f, _held, _dry;
        int _barks, _moth = -1, _leaps;
        bool _bowed, _wet, _far;
        Rabbit _rabbit;
        Sheep _sheep;
        Food _thrown;
        Vector3 _fly;
        readonly Mouth _mouth;

        public Dog(Vector3 home, uint seed) : base("dog", "dog", seed, 1f)
        {
            _home = home;
            Feet.Radius = 0.26f; Feet.Accel = 7f; Feet.Brake = 9f; Feet.Agility = 5f;
            if (Exists) _mouth = new Mouth(Body);
        }

        /// <summary>Lying down with nothing left to do today. The cat likes that.</summary>
        public bool Dozing => _state == State.Lie && Since > 3f && !Petting;
        // Whoever has petted it may take it along for a real walk, as far as the pasture and back.
        float Leash => _far ? 210f : 95f;
        Vector3 Quarry => _rabbit != null ? _rabbit.Position : _sheep.Position;

        public override string FriendlyPrompt => "Pet the dog";
        public override float Importance => 1.4f;

        public override void Arrive()
        {
            Habitat.TrySpot(_home, 5f, 24f, 0.4f, Domain.Land, ref Rng, out Vector3 at);
            Feet.Put(at, Rng.NextFloat(-3f, 3f));
            _rabbit = null; _sheep = null; _thrown = null; _moth = -1; _far = false;
            _mouth.Empty();
            Enter(Senses.Night > 0.6f ? State.Lie : State.Sniff);
        }

        public override void StartOver()
        {
            base.StartOver();
            _company = _missed = _chaseAgain = _held = _shore = _dry = 0f; _flyAgain = 15f; _wet = false;
        }

        void Enter(State s)
        {
            _state = s; Since = 0f;
            if (_mouth.Full && s != State.Bring && s != State.Give) _mouth.Drop(Feet.Forward * 0.5f);
            _span = s switch { State.Sniff => Rng.NextFloat(20f, 45f), State.Lie => Rng.NextFloat(15f, 40f), State.Perk => 0.55f, State.Greet => 4.5f, State.Proud => 3f, State.Farewell => 5f, _ => 10f };
            if (s == State.Greet) { _barks = 2; _bowed = false; _side = Rng.NextBool() ? 1f : -1f; }
        }

        void Bark(float volume = 0.8f) => Sfx.Play("dog", Rig.HeadAt, volume, Pitch(), 60f);

        protected override void OnPetted() { _company = Mathf.Min(_company + 90f, 240f); _missed = 60f; _far = true; }

        protected override void Delight(ref QuadPose p)
        {
            p.Wag = 1f; p.WagRate = 3.4f; p.Panting = 0.35f; p.Tail = 0.4f;
            if (_state == State.Lie || _state == State.Sit) p.Sit = 1f;
        }

        protected override void Think(float dt)
        {
            _missed -= dt; _chaseAgain -= dt; _flyAgain -= dt; _dry -= dt;
            _held = HandItem.Current is Food ? 1.6f : _held - dt;
            if (Petting || Feet.Leap >= 0f) return;
            float d = Senses.Distance(Position), fromHome = (Position - _home).magnitude;
            if (Frightened(0f, dt) && _state != State.Scared)
            {
                Body.Flinch(1.2f);
                Enter(State.Scared);
                Feet.GoTo(Habitat.Escape(Position, Senses.There ? AwayFromPlayer(0.8f) : Somewhere(), 6f, 0.3f, Domain.Land, ref Rng), 4.5f, 0.6f);
                return;
            }
            if (_held > 0f && _held < 1.6f && d < 24f && !Fetching && _state != State.Scared && _state != State.Farewell && Thrown())
            {
                _held = 0f;
                Feet.Halt();
                Enter(State.Fetch);
                return;
            }
            bool near = Senses.There && d < 17f && Mathf.Abs(Senses.At.y - Position.y) < 6f && !Senses.Swimming;
            switch (_state)
            {
                case State.Sniff:
                    if (near && _missed <= 0f && (d < 9f || Senses.Noise > 0.03f)) { Feet.Halt(); Enter(State.Perk); break; }
                    // Half a minute of looking for a roof, then it gives up for a while.
                    if (Senses.Rain > 0.4f && !Feet.Going && Habitat.Roofed(Position)) { Enter(State.Lie); break; }
                    if (Senses.Rain > 0.4f && (_dry <= 0f || _dry > 30f))
                    {
                        if (_dry <= 0f) _dry = 60f;
                        if (!Feet.Going && Habitat.TryWalk(Position, Position, 1f, 14f, 0.3f, Domain.Land, ref Rng, out Vector3 dry) && Habitat.Roofed(dry)) Feet.GoTo(dry, 3f, 0.3f);
                        if (Feet.Going) break;
                    }
                    if (Since > _span || Senses.Night > 0.7f) { Feet.Halt(); Enter(State.Lie); break; }
                    if (_flyAgain <= 0f && Chance(0.15f, dt) && Moth()) break;
                    if (!Feet.Going || Feet.Stuck)
                    {
                        Vector3 centre = fromHome > 38f ? _home : Position;
                        if (Habitat.TryWalk(Position, centre, 1.5f, 8f, 0.4f, Domain.Land, ref Rng, out Vector3 to)) Feet.GoTo(to, Rng.NextFloat() < 0.25f ? 2.4f : 0.9f, 0.4f);
                    }
                    break;
                case State.Lie:
                    if (near && _missed <= 0f && d < (Senses.Night > 0.6f ? 5f : 12f)) { Enter(State.Perk); break; }
                    if (Since > _span && Senses.Night < 0.5f || _dry <= 0f && Since > 5f && Senses.Rain > 0.4f && !Habitat.Roofed(Position)) Enter(State.Sniff);
                    break;
                case State.Perk:
                    if (Since > _span) Enter(State.Greet);
                    break;
                case State.Greet:
                    if (_barks > 0 && Since > (2 - _barks) * 0.42f + 0.15f) { _barks--; Bark(); }
                    if (d > 26f || Feet.Stuck && Since > 3f) { Enter(State.Home); break; }
                    if (d > 2f && !_bowed) Feet.GoTo(Senses.At, Mathf.Clamp(d * 1.1f, 2f, 5.5f), 1.4f);
                    else if (!_bowed) { _bowed = true; Feet.Halt(); Since = 0f; }
                    if (_bowed && Since > _span) { _company = Mathf.Max(_company, 55f); _missed = 90f; Enter(State.Follow); }
                    break;
                case State.Follow:
                case State.Sit:
                    _company -= dt;
                    if (fromHome > Leash) { _missed = 90f; Feet.Halt(); Enter(State.Farewell); break; }
                    if (_company < 0f || d > 40f) { _missed = 90f; Enter(State.Farewell); break; }
                    if (_chaseAgain <= 0f && Game()) { Enter(State.Chase); Bark(); break; }
                    if (_flyAgain <= 0f && Chance(0.12f, dt) && Moth()) break;
                    if (_state == State.Sit)
                    {
                        if ((_shore -= dt) > 0f) break;
                        if (Senses.Speed > 0.7f || d > 4f) Enter(State.Follow);
                        break;
                    }
                    // A lake or a fence in between: sits down where it is, and tries again in a while.
                    if (Senses.Swimming && d > 2.5f || Feet.Stuck && d > 3f) { Feet.Halt(); _shore = 5f; Enter(State.Sit); break; }
                    if (Rng.NextFloat() < 0.02f) _side = -_side;
                    // Runs a little ahead when you run, trots behind when you walk.
                    float off = Accompany(_side * 1.5f, Senses.Speed > 3f ? 1.8f : -0.9f, 7f);
                    if (Senses.StillFor > 1.4f && off < 1.4f) { Feet.Halt(); Enter(State.Sit); }
                    break;
                case State.Chase:
                    if (_rabbit == null && _sheep == null || _rabbit != null && _rabbit.Gone || _sheep != null && (!_sheep.Present || (_sheep.Position - Position).sqrMagnitude < 4.5f * 4.5f)
                        || Since > 7.5f || Feet.Stuck || (Quarry - Position).sqrMagnitude > 35f * 35f)
                    {
                        // The sheep are where sheep ought to be: somewhere else.
                        _chaseAgain = _sheep != null ? 80f : 35f;
                        _rabbit = null; _sheep = null; Feet.Halt(); Enter(State.Proud);
                        break;
                    }
                    if (_sheep != null) { Feet.GoTo(_sheep.Position, 5.2f, 3f); if (Chance(0.6f, dt)) Bark(0.7f); break; }
                    Vector3 r = _rabbit.Position, ahead = r + _rabbit.Feet.Velocity * 0.3f;
                    float gap = Vector3.Distance(r, Position);
                    if (gap < 1.6f) _rabbit.Scare();
                    // Always a bit slower than the rabbit when it gets close. It is a game.
                    Feet.GoTo(ahead, Mathf.Lerp(3.6f, 7f, (gap - 1.5f) / 5f), 0.9f);
                    if (Chance(0.45f, dt)) Bark(0.7f);
                    break;
                case State.Proud:
                    if (Since > _span) Enter(_company > 0f ? State.Follow : State.Home);
                    break;
                case State.Farewell:
                    if (Since > _span) { _company = 0f; _far = false; Enter(State.Home); }
                    break;
                case State.Home:
                    if (near && _missed <= 0f && d < 10f) { Enter(State.Perk); break; }
                    if (fromHome < 20f || Since > 90f) { Enter(State.Sniff); break; }
                    if (!Feet.Going || Feet.Stuck) { Habitat.TrySpot(_home, 2f, 12f, 0.4f, Domain.Land, ref Rng, out Vector3 back); Feet.Halt(); Feet.GoTo(back, 2.9f, 1f); }
                    break;
                case State.Scared:
                    if (!Feet.Going || Feet.Stuck || Since > 4f) { Feet.Halt(); Fear = 0.2f; Bark(0.6f); Enter(State.Perk); }
                    break;
                case State.Flutter: Snap(); break;
                case State.Fetch:
                    if (_thrown == null || !_thrown.isActiveAndEnabled || _thrown.Carried || Since > 14f) { _thrown = null; Feet.Halt(); Enter(State.Sit); break; }
                    Vector3 to_ = _thrown.transform.position - Position;
                    float high = to_.y; to_.y = 0f;
                    float left = to_.magnitude;
                    if (left < 0.75f && Mathf.Abs(high) < 0.6f) { Feet.Halt(); Enter(State.Grab); break; }
                    if (Feet.Stuck) { _thrown = null; Feet.Halt(); Bark(0.6f); Enter(State.Sit); _shore = 3f; break; }     // in the lake, or on a roof
                    Feet.GoTo(Position + to_, Mathf.Clamp(left * 1.5f, 1.4f, 7.2f), 0.5f);
                    break;
                case State.Grab:
                    if (_thrown == null || !_thrown.isActiveAndEnabled || _thrown.Carried) { _thrown = null; Enter(State.Sit); break; }
                    if (Since < 0.4f) break;
                    _mouth.Take(_thrown.What);
                    _thrown.FellAsleep();
                    _thrown = null;
                    Enter(State.Bring);
                    break;
                case State.Bring:
                    if (d > 45f || Since > 30f) { Feet.Halt(); Enter(State.Sit); break; }
                    if (d < 1.9f || Feet.Stuck) { Feet.Halt(); Enter(State.Give); break; }
                    Feet.GoTo(Senses.At, Mathf.Clamp(d * 0.9f, 1.4f, 5f), 1.4f);
                    break;
                case State.Give:
                    // Here. And now again, please.
                    if (_mouth.Full) { if (Since > 0.7f) { _mouth.Drop(Feet.Forward * 0.6f); Bark(0.6f); } }
                    else if (Since > 2.6f) { _company = Mathf.Max(_company, 45f); _missed = 90f; Enter(State.Sit); }
                    break;
            }
        }

        bool Fetching => _state == State.Fetch || _state == State.Grab || _state == State.Bring;

        // What has just left the hand and is still on its way.
        bool Thrown()
        {
            foreach (var i in Interactable.All)
            {
                if (!(i is Food f) || f.Carried || !Mouth.Fits(f.What)) continue;
                Vector3 p = f.transform.position;
                float out_ = Senses.Distance(p);
                if (out_ < 2.5f || out_ > 30f || !f.TryGetComponent(out Rigidbody body) || body.linearVelocity.sqrMagnitude < 2f) continue;
                _thrown = f;
                return true;
            }
            return false;
        }

        // Something to run after.
        bool Game()
        {
            _sheep = null;
            _rabbit = Rabbit.Nearest(Position, 22f);
            if (_rabbit == null) _sheep = WildlifeSystem.Nearest<Sheep>(Position, 15f, s_Loose);
            return _rabbit != null || _sheep != null;
        }
        static readonly System.Func<Sheep, bool> s_Loose = s => s.Loose;

        bool Moth()
        {
            if (Senses.Night > 0.3f || Senses.Rain > 0.2f || WildlifeSystem.Meadow == null) return false;
            _moth = WildlifeSystem.Meadow.Nearest(Position, 8f);
            if (_moth < 0) return false;
            _leaps = Rng.NextInt(2, 4);
            Feet.Halt();
            Enter(State.Flutter);
            return true;
        }

        // Runs after a butterfly, jumps, misses, jumps, misses. Then sits down and looks after it.
        void Snap()
        {
            var meadow = WildlifeSystem.Meadow;
            if (_leaps <= 0) { if (Since > 3.4f) { _moth = -1; Enter(_company > 0f ? State.Follow : State.Sniff); } return; }
            Vector3 to = default;
            bool there = meadow != null && meadow.Where(_moth, out to);
            to -= Position; to.y = 0f;
            float gap = to.magnitude;
            if (!there || Since > 11f || Feet.Stuck || gap > 13f) { _leaps = 0; _flyAgain = Rng.NextFloat(50f, 110f); Feet.Halt(); Enter(State.Flutter); return; }
            if (gap > 1.25f) { Feet.GoTo(Position + to, Mathf.Lerp(1.6f, 4.6f, gap / 5f), 0.9f); return; }
            if (Mathf.Abs(Feet.AngleTo(Position + to)) > 0.6f) { Feet.Halt(); Feet.Face(Position + to); return; }
            Feet.Halt();
            if (!Feet.Hop(to, Mathf.Clamp(gap, 0.35f, 0.95f), 0.42f, 0.46f)) { _leaps = 0; Enter(State.Flutter); return; }
            meadow.Shoo(_moth, Position);
            if (--_leaps > 0) return;
            _flyAgain = Rng.NextFloat(50f, 110f);
            Enter(State.Flutter);
        }

        protected override void Act(float dt)
        {
            Feet.Push = Petting ? Vector3.zero : MakeWay(0.65f);
            Senses.Runner(0, Position, _state == State.Chase ? 5f : Feet.Speed * 0.5f);
            if (Petting) { if (!EnjoyPetting(dt)) Enter(State.Sit); Feet.Step(dt, false); return; }
            ref QuadPose p = ref Neutral();
            p.Panting = Mathf.MoveTowards(p.Panting, Feet.Speed > 3f ? 1f : 0f, dt * 0.18f);
            float d = Senses.Distance(Position);
            bool shut = false;
            _tilt -= dt;
            if (_thrown != null) _fly = _thrown.transform.position;
            else if (_moth >= 0 && WildlifeSystem.Meadow != null && WildlifeSystem.Meadow.Where(_moth, out Vector3 moth)) _fly = moth;
            switch (_state)
            {
                case State.Sniff:
                    // Nose on the ground, and now and then a pause at something very interesting.
                    p.Graze = Mathf.Repeat(Since, 7f) < 5f && Feet.Speed < 1.4f ? 0.85f : 0f;
                    p.Tail = 0.3f; p.Wag = 0.25f; p.WagRate = 1.6f;
                    if (p.Graze < 0.5f && d < 15f) LookAtPlayer(0.6f);
                    break;
                case State.Lie:
                    p.Lie = 1f;
                    bool notice = d < 8f;
                    p.HeadLift = notice ? 0f : -1f;
                    if (notice) { LookAtPlayer(0.9f); p.Wag = 0.5f; p.WagRate = 1.5f; }
                    shut = !notice && Since > 4f;
                    break;
                case State.Perk:
                    Feet.Face(Senses.At);
                    p.Ears = 1f; p.HeadLift = 0.7f; p.Tail = 0.6f; p.HeadTilt = Since > 0.25f ? 0.25f * _side : 0f;
                    LookAtPlayer();
                    break;
                case State.Greet:
                    p.Wag = 1f; p.WagRate = 4f; p.Tail = 0.6f; p.Ears = 0.4f;
                    LookAtPlayer();
                    if (!_bowed) break;
                    if (Since < 1.5f) { Feet.Face(Senses.At); p.Bow = Since > 0.15f && Since < 1.25f ? 1f : 0f; p.HeadLift = 0.6f; }
                    else
                    {
                        // One happy lap around the friend.
                        Vector3 o = Position - Senses.At;
                        float a = Mathf.Atan2(o.x, o.z) + _side * 0.9f;
                        Feet.GoTo(Senses.At + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 1.5f, 2.6f, 0.1f);
                        p.Lean = -_side * 0.05f;
                    }
                    break;
                case State.Follow:
                    p.Tail = 0.5f; p.Wag = 0.5f; p.WagRate = 2f; p.Ears = 0.2f;
                    if (Mathf.Repeat(Since, 5f) < 1.6f) LookAtPlayer(0.8f);
                    break;
                case State.Sit:
                    p.Sit = 1f; p.Lie = Senses.StillFor > 14f ? 1f : 0f;
                    p.Wag = Senses.StillFor < 8f ? 0.6f : 0.15f; p.WagRate = 2.4f; p.Ears = 0.4f;
                    if (!Feet.Going) Feet.Face(Senses.At);
                    LookAtPlayer(p.Lie > 0f ? 0.6f : 1f);
                    // "What did you say?"
                    if (_tilt < -5f) { _tilt = Rng.NextFloat(1f, 1.8f); _side = -_side; }
                    p.HeadTilt = _tilt > 0f && p.Lie < 0.5f ? 0.34f * _side : 0f;
                    break;
                case State.Chase:
                    p.Ears = 0.3f; p.Tail = 0.4f; p.Wag = 0.3f; p.WagRate = 3f;
                    if (_rabbit != null || _sheep != null) LookAt(Quarry + Vector3.up * 0.15f);
                    break;
                case State.Proud:
                    p.HeadLift = 0.8f; p.Tail = 0.8f; p.Wag = 0.9f; p.WagRate = 3f;
                    if (Since > 0.8f) { Feet.Face(Senses.At); LookAtPlayer(); }
                    break;
                case State.Farewell:
                    p.Sit = 1f; p.Wag = 0.4f; p.WagRate = 1.4f; p.HeadLift = 0.3f; p.Ears = 0.5f;
                    Feet.Face(Senses.At); LookAtPlayer();
                    p.HeadTilt = Since > 1.6f && Since < 3.2f ? 0.3f * _side : 0f;
                    break;
                case State.Home:
                    p.Tail = 0.3f; p.Wag = 0.3f; p.WagRate = 1.8f;
                    break;
                case State.Scared:
                    p.Ears = -1f; p.Tail = -1f; p.Crouch = 0.5f;
                    break;
                case State.Flutter:
                    p.Ears = 0.8f; p.Tail = 0.6f; p.Wag = 0.7f; p.WagRate = 3.2f; p.HeadLift = 0.5f;
                    LookAt(_fly);
                    if (_leaps > 0 || Feet.Leap >= 0f || Feet.Going) break;
                    p.Sit = 1f; p.Wag = 0.25f; p.HeadTilt = Since > 1.2f ? 0.3f * _side : 0f;
                    Feet.Face(_fly);
                    break;
                case State.Fetch:
                    p.Ears = 0.5f; p.Tail = 0.5f; p.Wag = 0.4f; p.WagRate = 3f;
                    LookAt(_fly);
                    break;
                case State.Grab:
                    p.Graze = 1f; p.Tail = 0.6f; p.Wag = 0.8f; p.WagRate = 3.2f;
                    Feet.Face(_fly);
                    break;
                case State.Bring:
                    p.HeadLift = 0.7f; p.Tail = 0.7f; p.Wag = 0.6f; p.WagRate = 2.6f; p.Ears = 0.2f;
                    if (d < 6f) LookAtPlayer(0.6f);
                    break;
                case State.Give:
                    p.Tail = 0.7f; p.Wag = 1f; p.WagRate = 3.8f; p.Ears = 0.5f;
                    Feet.Face(Senses.At);
                    if (_mouth.Full) { p.HeadLift = -0.8f; p.Graze = Since > 0.2f ? 0.7f : 0f; }
                    else { p.Bow = Since > 1f && Since < 2.3f ? 1f : 0f; p.HeadLift = 0.6f; LookAtPlayer(); }
                    break;
            }
            // Out of the rain or out of the lake: shake, and everyone nearby gets some.
            if (Senses.Rain > 0.4f) _wet = true;
            else if (_wet && Senses.Rain < 0.1f && Chance(0.4f, dt)) { _wet = false; Body.Shake(); Sfx.Play("fur_shake", Rig.ChestAt, 0.5f, 1f, 22f); Fx.Play(FxKind.Splash, Rig.ChestAt, Vector3.up, 0.5f); }
            if (_state == State.Sniff && !Feet.Going && _rub <= 0f && Chance(0.03f, dt)) _rub = 2.4f;
            if ((_rub -= dt) > 0f && _state == State.Sniff) { p.Sit = 1f; p.Scratch = _rub < 2f && _rub > 0.4f ? 1f : 0f; p.Graze = 0f; }
            Rig.Eyes.Shut = shut;
            Feet.Step(dt, Detail <= Detail.Near);
            if (Feet.Landed) Body.Land(Feet.Impact);
        }

        protected override void Elsewhere(float dt)
        {
            StopPetting(); Fear = 0f;
            Senses.Runner(0, Position, -1f);
            if (_state != State.Sniff && _state != State.Lie || (Position - _home).sqrMagnitude > 40f * 40f) Arrive();
            else if (Senses.Night > 0.7f != (_state == State.Lie)) Enter(Senses.Night > 0.7f ? State.Lie : State.Sniff);
        }

        public override void Depart() { Senses.Runner(0, Position, -1f); _mouth.Empty(); _thrown = null; }
    }
}
