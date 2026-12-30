using UnityEngine;

namespace Stillwind
{
    /// <summary>The village cat. Sleeps where it is warm, washes, hunts birds it will never catch, and decides for itself when you may be useful.</summary>
    public sealed class Cat : Companionable
    {
        enum State { Nap, Stretch, Groom, Stroll, ToSpot, Greet, Rub, Beside, Stalk, Pounce, Flee, Look, Tag }

        readonly Vector3 _home;
        State _state;
        float _span = 4f, _fond, _angle, _turnSide = 1f, _blink, _loud, _tag, _hunt = 25f;
        int _perch = -1;
        Vector3 _prey;
        Bird _bird;
        ISoundLoop _purr;

        public Cat(Vector3 home, uint seed) : base("cat", "cat", seed, 1f)
        {
            _home = home;
            Feet.Radius = 0.16f; Feet.Accel = 5f; Feet.Brake = 6f; Feet.Agility = 5.5f;
        }

        public override string FriendlyPrompt => _state == State.Nap ? "Stroke the sleeping cat" : "Pet the cat";
        public override float ArmReach => 1.7f;
        public override float Importance => 1.4f;
        protected override float Bliss => 6f;

        public override void Arrive()
        {
            Perches.Leave(ref _perch);
            _bird = null; _tag = 0f;
            Habitat.TrySpot(_home, 4f, 22f, 0.3f, Domain.Land, ref Rng, out Vector3 at);
            Feet.Put(at, Rng.NextFloat(-3f, 3f));
            Enter(Senses.Lively < 0.5f || Rng.NextFloat() < 0.5f ? State.Nap : State.Stroll);
        }

        void Enter(State s)
        {
            _state = s; Since = 0f;
            _span = s switch
            {
                State.Nap => Rng.NextFloat(35f, 80f), State.Stretch => 2.1f, State.Groom => Rng.NextFloat(6f, 11f), State.Stroll => Rng.NextFloat(3f, 8f),
                State.Rub => Rng.NextFloat(7f, 11f), State.Beside => Rng.NextFloat(14f, 26f), State.Look => Rng.NextFloat(1.2f, 2.5f), _ => 12f
            };
            if (s == State.Rub) { Vector3 o = Position - Senses.At; _angle = Mathf.Atan2(o.x, o.z); }
            if (s == State.Greet) { Sfx.Play("cat_meow", Rig.HeadAt, 0.7f, Pitch(), 30f); _turnSide = Rng.NextBool() ? 1f : -1f; }
        }

        public override void StartOver() { base.StartOver(); _fond = _tag = 0f; _hunt = 25f; }

        protected override void OnPetted()
        {
            Progress.Discover("cat");
            _fond = -20f;       // had a taste for it: comes back soon
            _tag = 70f;         // and may happen to walk the same way for a while
        }

        protected override void Delight(ref QuadPose p) { p.Tail = 0.9f; p.Wag = 0.16f; p.WagRate = 0.5f; if (_state == State.Nap) { p.Lie = 1f; p.Curl = 0.5f; p.Tail = 0f; } }

        protected override void Think(float dt)
        {
            if (Petting || Feet.Leap >= 0f) return;
            _fond -= dt; _hunt -= dt; _tag -= dt;
            float d = Senses.Distance(Position);
            if (Frightened(Senses.Dread(Position, 0.25f, 4.5f), dt) && _state != State.Flee)
            {
                Body.Flinch(1.2f);
                _fond = 25f; _tag = 0f; _bird = null;
                Down(AwayFromPlayer(0.4f));
                Enter(State.Flee);
                Feet.GoTo(Habitat.Escape(Feet.Footing, AwayFromPlayer(0.5f), Rng.NextFloat(7f, 11f), 0.2f, Domain.Land, ref Rng), 5f, 0.6f);
                return;
            }
            bool wet = Senses.Rain > 0.35f, calm = Senses.There && (Senses.StillFor > 2.5f || Senses.Low) && d < 10f && Mathf.Abs(Senses.At.y - Position.y) < 1.5f;
            switch (_state)
            {
                case State.Nap:
                    if ((wet && !Habitat.Roofed(Position)) || (Since > _span && Chance(0.2f, dt))) Enter(State.Stretch);
                    break;
                case State.Stretch:
                    if (Since > _span) { Down(Somewhere()); Enter(Rng.NextFloat() < 0.4f && !Feet.Up ? State.Groom : State.Stroll); }
                    break;
                case State.Groom:
                    if (calm && _fond < 0f && Chance(0.3f, dt)) { Enter(State.Greet); break; }
                    if (Since > _span) Enter(State.Stroll);
                    break;
                case State.Look:
                    if (Since > _span) { _bird = null; Enter(State.Groom); }        // nothing has happened, nobody has seen anything
                    break;
                case State.Stroll:
                    if (wet) { if (!SeekRoof()) Amble(); break; }
                    if (calm && _fond < 0f) { Enter(State.Greet); break; }
                    if (_hunt <= 0f && Hunt()) break;
                    if (Since > _span && !Feet.Going) Choose();
                    else if (!Feet.Going || Feet.Stuck) Amble();
                    break;
                case State.ToSpot:
                    if (Feet.Stuck || Since > 25f) { Perches.Leave(ref _perch); Feet.Halt(); Enter(State.Stroll); break; }
                    if (Feet.Going) break;
                    if (_perch < 0) { Enter(State.Nap); break; }
                    Vector3 top = Perches.At(_perch), to = top - Position; to.y = 0f;
                    if (to.magnitude > 1.9f || Senses.Distance(top) < 0.8f) { Perches.Leave(ref _perch); Enter(State.Stroll); break; } // or somebody sits there
                    if (Mathf.Abs(Feet.AngleTo(top)) > 0.35f) { Feet.Face(top); break; }
                    Feet.Jump(top, Mathf.Max(top.y - Position.y, 0f) * 0.45f + 0.16f, 0.46f, true);
                    Enter(State.Nap);
                    break;
                case State.Greet:
                    if (!calm && Senses.Speed > 1.2f || d > 14f || Since > 14f || Feet.Stuck) { _fond = 12f; Feet.Halt(); Enter(State.Stroll); break; }
                    if (d < 0.95f) Enter(State.Rub);
                    else Feet.GoTo(Senses.At, Mathf.Clamp(d * 0.5f, 0.75f, 1.6f), 0.7f);
                    break;
                case State.Rub:
                    if (Senses.Speed > 0.9f || d > 1.6f) { _fond = 6f; Feet.Halt(); Enter(State.Beside); }
                    else if (Since > _span) { _fond = 40f; Feet.Halt(); Enter(State.Beside); }
                    break;
                case State.Beside:
                    if (d > 3.5f && _tag > 0f) { _fond = Mathf.Max(_fond, 8f); Enter(State.Tag); }
                    else if (d > 3.5f || Since > _span && !(Senses.Resting && d < 2f)) { _fond = Mathf.Max(_fond, 8f); Enter(State.Stroll); }
                    break;
                case State.Tag:
                    if (_tag <= 0f || wet || d > 18f || Feet.Stuck || Senses.Swimming || (Position - _home).sqrMagnitude > 60f * 60f) { Feet.Halt(); Enter(State.Groom); break; }
                    if (Senses.StillFor > 1.2f && d < 3.2f) { Feet.Halt(); Enter(State.Beside); break; }
                    if (d > 2.6f) Feet.GoTo(Senses.At, Mathf.Clamp((d - 1.4f) * 0.8f, 0.7f, 4.4f), 1.7f);
                    break;
                case State.Stalk:
                    if (Feet.Stuck || Since > (_bird != null ? 24f : 9f) || d < 1.6f) { Feet.Halt(); Enter(State.Look); break; }
                    if (_bird != null)
                    {
                        // Belly on the ground, a few steps, freeze, a few steps. Now it is gone. It is always gone.
                        if (!_bird.Present || !_bird.Pecking) { Feet.Halt(); Feet.Face(_bird.Position); Enter(State.Look); break; }
                        _prey = _bird.Position;
                        Vector3 gap = _prey - Position; gap.y = 0f;
                        if (gap.magnitude > 1.7f)
                        {
                            _span = Since + 0.9f;
                            if (Mathf.Repeat(Since, 3.4f) > 2.3f) Feet.Halt();
                            else Feet.GoTo(Vector3.MoveTowards(_prey, Position, 1.45f), gap.magnitude > 5f ? 0.75f : 0.42f, 0.12f);
                            break;
                        }
                        if (Feet.Going) { Feet.Halt(); _span = Since + 0.9f; }
                    }
                    // Creep, stop, wiggle, pounce.
                    if (!Feet.Going && Since > _span)
                    {
                        Vector3 leap = _prey - Position; leap.y = 0f;
                        if (Feet.Hop(leap, Mathf.Min(leap.magnitude, 1.5f), 0.38f, 0.42f)) { Enter(State.Pounce); _bird?.Alarm(Position); } else Enter(State.Look);
                    }
                    else if (Feet.Going) _span = Since + 1.1f;
                    break;
                case State.Pounce:
                    if (Since > 1.1f) Enter(_bird != null || Rng.NextFloat() < 0.4f ? State.Look : State.Groom);
                    break;
                case State.Flee:
                    if (Feet.Stuck || !Feet.Going || Since > 5f) { Feet.Halt(); Feet.Face(Senses.At); Fear = 0.2f; Enter(State.Look); }
                    break;
            }
        }

        // A bird on the ground is the most interesting thing in the world.
        bool Hunt()
        {
            _hunt = 4f;
            if (Senses.Rain > 0.3f || Senses.Night > 0.6f) return false;
            _bird = WildlifeSystem.Nearest<Bird>(Position, 13f, s_Pecking);
            if (_bird == null) return false;
            if ((_bird.Position - Position).sqrMagnitude < 4f || Mathf.Abs(_bird.Position.y - Position.y) > 1.5f) { _bird = null; return false; }
            _hunt = Rng.NextFloat(80f, 170f);
            _prey = _bird.Position;
            Feet.Halt();
            Enter(State.Stalk);
            _span = 99f;
            return true;
        }
        static readonly System.Func<Bird, bool> s_Pecking = b => b.Pecking;
        static readonly System.Func<Dog, bool> s_Dozing = d => d.Dozing;

        void Choose()
        {
            float r = Rng.NextFloat();
            _bird = null;
            if (Senses.Night > 0.5f && r < 0.6f)
            {
                // By day they do not know each other. At night the dog is the warmest place in the village.
                var dog = WildlifeSystem.Nearest<Dog>(Position, 40f, s_Dozing);
                if (dog != null)
                {
                    Vector3 side = new Vector3(dog.Feet.Forward.z, 0f, -dog.Feet.Forward.x) * (Vector3.Dot(Position - dog.Position, new Vector3(dog.Feet.Forward.z, 0f, -dog.Feet.Forward.x)) < 0f ? -0.42f : 0.42f), warm = dog.Position + side;
                    if (Habitat.Free(warm.x, warm.z, 0.16f, Domain.Land)) { Enter(State.ToSpot); Feet.GoTo(warm, 0.8f, 0.12f); return; }
                }
            }
            if (r < 0.5f)
            {
                // Somewhere warm: a sunny bench or wall first, else a sunny patch of ground.
                _perch = Perches.ChooseLow(Position, 28f, ref Rng);
                if (_perch >= 0)
                {
                    Perches.Take(_perch);
                    Vector3 top = Perches.At(_perch), from = Position - top; from.y = 0f; from.Normalize();
                    for (int i = 0; i < 8; i++)
                    {
                        float a = (i + 1) / 2 * ((i & 1) == 0 ? 0.8f : -0.8f), s = Mathf.Sin(a), c = Mathf.Cos(a);
                        Vector3 foot = top + new Vector3(from.x * c + from.z * s, 0f, from.z * c - from.x * s) * 1.05f;
                        if (!Habitat.Free(foot.x, foot.z, 0.18f, Domain.Land) || top.y - Island.Height(foot.x, foot.z) > 1.4f) continue;
                        Enter(State.ToSpot);
                        Feet.GoTo(foot, 0.9f, 0.25f);
                        return;
                    }
                    Perches.Leave(ref _perch);
                }
                for (int i = 0; i < 5; i++)
                {
                    if (!Habitat.TryWalk(Position, Position, 3f, 16f, 0.3f, Domain.Land, ref Rng, out Vector3 patch) || (patch - _home).sqrMagnitude > 45f * 45f) continue;
                    if (i < 4 && !Habitat.Sunny(patch)) continue;
                    Enter(State.ToSpot);
                    Feet.GoTo(patch, 0.85f, 0.3f);
                    return;
                }
            }
            else if (r < 0.68f) { Enter(State.Groom); return; }
            else if (r < 0.85f && Senses.Lively > 0.4f)
            {
                _prey = Position + Somewhere() * Rng.NextFloat(3f, 4.5f);
                Vector3 near = Vector3.MoveTowards(_prey, Position, 1.3f);
                if (Habitat.Free(_prey.x, _prey.z, 0.3f, Domain.Land)) { Enter(State.Stalk); _span = 99f; Feet.GoTo(near, 0.38f, 0.15f); return; }
            }
            Enter(State.Stroll);
            Amble();
        }

        void Amble()
        {
            Vector3 centre = (Position - _home).sqrMagnitude > 34f * 34f ? _home : Position;
            if (Habitat.TryWalk(Position, centre, 3f, 12f, 0.3f, Domain.Land, ref Rng, out Vector3 to)) Feet.GoTo(to, Rng.NextFloat(0.6f, 0.95f), 0.35f);
        }

        bool SeekRoof()
        {
            if (!Feet.Going && Habitat.Roofed(Position)) { Enter(State.Nap); return true; }
            for (int i = 0; i < 4; i++)
                if (Habitat.TryWalk(Position, Position, 1f, 16f, 0.25f, Domain.Land, ref Rng, out Vector3 dry) && Habitat.Roofed(dry))
                {
                    Enter(State.ToSpot);
                    Feet.GoTo(dry, 2.2f, 0.25f);
                    return true;
                }
            return false;
        }

        // Off the bench again, toward a side where there is room.
        void Down(Vector3 way)
        {
            Perches.Leave(ref _perch);
            if (!Feet.Up) return;
            float start = Mathf.Atan2(way.x, way.z);
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i < 9; i++)
                {
                    float a = start + (i + 1) / 2 * ((i & 1) == 0 ? 0.7f : -0.7f), r = 1f + ring * 0.6f;
                    Vector3 to = Position + new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                    if (!Habitat.Free(to.x, to.z, 0.18f, Domain.Land)) continue;
                    to.y = Island.Height(to.x, to.z);
                    Feet.Face(to);
                    Feet.Jump(to, 0.12f, 0.42f);
                    return;
                }
            Vector3 p = Position; p.y = Island.Height(p.x, p.z);
            Feet.Jump(p, 0.15f, 0.4f);
        }

        protected override void Act(float dt)
        {
            float d = Senses.Distance(Position);
            Feet.Push = _state == State.Rub || _state == State.Nap || Petting ? Vector3.zero : MakeWay(0.5f);
            float purr = Petting ? 1f : _state == State.Rub ? 0.75f : _state == State.Beside ? 0.4f : _state == State.Nap && d < 2.5f ? 0.35f : 0f;
            Purr(purr, dt);
            if (Petting)
            {
                bool asleep = _state == State.Nap;
                if (!EnjoyPetting(dt))
                {
                    if (!asleep) Down(Quaternion.Euler(0f, 60f, 0f) * -AwayFromPlayer()); // beside somebody's legs, not on the bench, and the place there is free again
                    Enter(asleep ? State.Nap : State.Rub);
                }
                Feet.Step(dt, false);
                return;
            }
            ref QuadPose p = ref Neutral();
            bool shut = false;
            switch (_state)
            {
                case State.Nap:
                    p.Lie = Feet.Leap >= 0f ? 0f : 1f;
                    p.Curl = Since > 3f ? 1f : 0f;
                    bool awake = d < 2.4f && Senses.Noise > 0.05f;
                    _blink = awake ? 2f : _blink - dt;
                    if (_blink > 0f && Since > 3f) { p.Curl = 0.55f; p.HeadLift = 0f; LookAtPlayer(0.8f); shut = _blink < 1.4f && _blink > 0.5f; }
                    else { p.HeadLift = -1f; shut = Since > 2f; }
                    break;
                case State.Stretch:
                    // Front down, rear up, then the other way round.
                    p.Bow = Since < 1.2f ? 1f : 0f;
                    p.HeadLift = Since < 1.2f ? 0.3f : 0.9f;
                    p.Tail = 0.8f; shut = Since > 0.3f && Since < 1.3f;
                    break;
                case State.Groom:
                    p.Sit = 1f;
                    bool ear = Since > _span * 0.72f;
                    float lick = Mathf.Sin(Since * 7.5f);
                    if (ear) p.Scratch = Since < _span - 0.8f ? 1f : 0f;
                    else if (Since > 1f)
                    {
                        // Lick the paw a few times, then look up as if someone had called.
                        bool pause = Mathf.Repeat(Since, 3.6f) > 2.9f;
                        p.Paw = pause ? 0.4f : 0.85f + 0.1f * lick;
                        p.HeadLift = pause ? 0.3f : -0.45f + 0.1f * lick;
                        p.HeadTilt = pause ? 0f : 0.22f;
                        shut = !pause;
                        if (pause && d < 10f) LookAtPlayer(0.7f);
                    }
                    break;
                case State.Look:
                    p.Ears = 0.9f; p.HeadLift = 0.4f;
                    if (_bird != null) LookAt(_bird.Position);
                    else if (d < 14f) LookAtPlayer();
                    break;
                case State.Stroll:
                case State.ToSpot:
                    p.Tail = 0.35f; p.Wag = 0.1f; p.WagRate = 0.4f;
                    if (_perch >= 0) LookAt(Perches.At(_perch), 0.9f);
                    else if (d < 7f) LookAtPlayer(0.5f);
                    p.Crouch = _perch >= 0 && !Feet.Going && Feet.Leap < 0f ? 0.7f : 0f;
                    break;
                case State.Tag:
                    p.Tail = 0.9f; p.Wag = 0.1f; p.WagRate = 0.7f; p.Ears = 0.4f;
                    if (Mathf.Repeat(Since, 7f) < 2f) LookAtPlayer(0.7f);
                    break;
                case State.Greet:
                    p.Tail = 1f; p.Wag = 0.12f; p.WagRate = 1.2f; p.Ears = 0.7f; p.HeadLift = 0.4f;
                    LookAtPlayer();
                    break;
                case State.Rub:
                    // Round and round the legs, leaning into them, tail up.
                    _angle += _turnSide * dt * 1.35f;
                    Vector3 on = Senses.At + new Vector3(Mathf.Sin(_angle + _turnSide * 0.5f), 0f, Mathf.Cos(_angle + _turnSide * 0.5f)) * 0.36f;
                    if (Feet.Leap < 0f) Feet.GoTo(on, 0.55f, 0.02f); // still in the air it looks where it lands
                    float touch = Mathf.Clamp01(1.6f - d * 1.8f) * (0.6f + 0.4f * Mathf.Sin(Since * 1.9f));
                    p.Lean = -_turnSide * 0.26f * touch;
                    p.HeadTilt = -_turnSide * 0.3f * touch;
                    p.HeadLift = 0.55f; p.Tail = 1f; p.Wag = 0.15f; p.WagRate = 0.8f; p.Ears = 0.2f;
                    shut = touch > 0.7f;
                    break;
                case State.Beside:
                    p.Sit = 1f;
                    if (Since < 0.3f && d < 0.7f) Feet.GoTo(Senses.At + (Position - Senses.At).normalized * 0.9f, 0.6f, 0.2f);
                    if (!Feet.Going) Feet.Face(Senses.At + Senses.Forward * 4f);
                    // A slow blink is how cats say they like you.
                    float t = Mathf.Repeat(Since, 6.5f);
                    if (t > 2f) LookAtPlayer(0.9f);
                    shut = t > 3.4f && t < 4.5f;
                    p.HeadLift = 0.1f; p.Wag = 0.12f; p.WagRate = 0.35f;
                    // Whoever sits down for longer gets a cat.
                    if (!Senses.Resting || Since < 7f || Feet.Going) break;
                    p.Lie = 1f; p.Curl = Since > 10f ? 1f : 0f; p.HeadLift = Since > 12f ? -1f : 0f; shut |= Since > 13f;
                    break;
                case State.Stalk:
                    p.Crouch = 1f; p.Ears = 1f; p.HeadLift = -0.2f;
                    LookAt(_prey, 1f);
                    if (Feet.Going) break;
                    Feet.Face(_prey);
                    // The famous wiggle, but only right before the jump.
                    if (_bird != null && (_prey - Position).sqrMagnitude > 3.4f) { p.Wag = 0.35f; p.WagRate = 1.4f; break; }
                    p.Lean = 0.07f * Mathf.Sin(Since * 19f); p.Wag = 0.5f; p.WagRate = 3f;
                    break;
                case State.Pounce:
                    p.Ears = 1f; p.Crouch = Since > 0.42f ? 0.8f : 0f;
                    LookAt(_bird != null && Since > 0.5f ? _bird.Position : _prey, 1f);
                    break;
                case State.Flee:
                    p.Ears = -1f; p.Tail = -0.4f; p.Crouch = 0.3f;
                    break;
            }
            Rig.Eyes.Shut = shut;
            Feet.Step(dt, Detail <= Detail.Near);
            if (!Feet.Landed) return;
            Body.Land(Feet.Impact);
            if (_state == State.Pounce) Fx.Play(FxKind.Grass, Position + Feet.Forward * 0.15f, Vector3.up, 0.45f);
        }

        void Purr(float want, float dt)
        {
            _loud = Mathf.MoveTowards(_loud, want, dt * 1.2f);
            if (_loud > 0.02f && _purr == null) _purr = Sfx.Loop("cat_purr", Root, _loud * 0.7f, 9f);
            if (_purr == null) return;
            if (_loud <= 0.02f && want <= 0f) { _purr.Dispose(); _purr = null; }
            else _purr.Volume = _loud * 0.7f;
        }

        protected override void Elsewhere(float dt)
        {
            StopPetting(); Fear = 0f; _bird = null;
            Purr(0f, 10f);
            if (_state != State.Nap && Since > 20f) { Since = 0f; if (Rng.NextFloat() < 0.4f) Arrive(); }
        }

        public override void Depart() { Purr(0f, 10f); Perches.Leave(ref _perch); }
        public override void Dispose() { _purr?.Dispose(); _purr = null; base.Dispose(); }
    }
}
