using UnityEngine;

namespace Stillwind
{
    /// <summary>What the deer of the forest have in common. One raises its head and all listen, one runs and all run the same way.</summary>
    public sealed class Herd : Haunts
    {
        /// <summary>Where they feed at the moment, and where they run to.</summary>
        public Vector3 Glade, Escape;
        public Deer Curious;
        /// <summary>One goes down to the water, the others keep watch.</summary>
        public Deer Thirsty;
        float _drift = 40f, _calm;

        public Herd(uint seed) : base(seed, 26f) { }

        public void Settle() { Glade = Here; Drift(); }
        public override void StartOver() { Curious = Thirsty = null; _calm = 0f; Settle(); }

        public override void Step(float dt)
        {
            Vector3 before = Here;
            base.Step(dt);
            if ((before - Here).sqrMagnitude > 1f) Settle();        // moved house, so the old clearing is forgotten
            _calm += dt;
            if (Curious != null && (!Curious.Present || Curious.Detail == Detail.Hidden || !Curious.Approaching)) Curious = null;
            if (Thirsty != null && (!Thirsty.Present || !Thirsty.Drinking)) Thirsty = null;
            if ((_drift -= dt) <= 0f) Drift();
        }

        void Drift()
        {
            _drift = Rng.NextFloat(50f, 110f) / Senses.Lively;
            // A clearing: room for all of them between the trunks.
            for (int i = 0; i < 6; i++)
                if (Habitat.TrySpot(Here, 0f, Reach, 3.2f - i * 0.4f, Domain.Land, ref Rng, out Vector3 to)) { Glade = to; return; }
        }

        /// <summary>One of them has had enough.</summary>
        public void Bolt(Deer first, Vector3 from)
        {
            if (_calm < 1.2f) return;
            _calm = 0f;
            Vector3 start = first.Position, away = start - from; away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
            if (!Habitat.Free(start.x, start.z, 0.4f, Domain.Land) && Habitat.TryOut(start, 0.4f, Domain.Land, out Vector3 dry)) start = dry;      // it was drinking
            Escape = Habitat.Escape(start, away, 34f, 0.5f, Domain.Land, ref Rng);
            for (int i = 0; i < 12; i++)
            {
                float a = Rng.NextFloat(-1f, 1f) * (0.3f + i * 0.12f), s = Mathf.Sin(a), c = Mathf.Cos(a), r = 42f - i * 1.8f;
                Vector3 way = new Vector3(away.x * c + away.z * s, 0f, away.z * c - away.x * s), to = start + way * r;
                if (!Habitat.Free(to.x, to.z, 1.5f, Domain.Land)) continue;
                to.y = Island.Height(to.x, to.z);
                // Not over a cliff, not across the water. Trees do not matter, they run between them.
                if (Mathf.Abs(to.y - start.y) > 14f || !Crossable(start, way, r)) continue;
                Escape = to;
                break;
            }
            Glade = Escape;
            _drift = Rng.NextFloat(60f, 120f);
            foreach (var a in All) if (a.Present) ((Deer)a).Follow(from);
        }

        static bool Crossable(Vector3 from, Vector3 way, float far)
        {
            for (float r = 2f; r < far; r += 2f) if (!Island.Walkable(from.x + way.x * r, from.z + way.z * r)) return false;
            return true;
        }

        public void Listen(Deer first) { foreach (var a in All) if (a != first && a.Present) ((Deer)a).Prick(); }
    }

    /// <summary>Deer of the forest: gentle, watchful, fast. They come close to those who can wait.</summary>
    public sealed class Deer : Quadruped
    {
        enum State { Graze, Walk, Listen, Bolt, LookBack, Approach, Sniff, Rest, Frolic, Drink }

        readonly Herd _herd;
        readonly Deer _mother;
        readonly bool _stag;
        State _state;
        float _span = 5f, _delay, _head, _headDown = 6f, _step, _trust;
        Vector3 _offset, _danger, _back;
        bool _stamped, _wet, _ate, _off;
        float _thirst, _sip;

        public bool Approaching => _state == State.Approach || _state == State.Sniff;
        public bool Drinking => _state == State.Drink;
        bool Fawn => _mother != null;

        public Deer(Herd herd, bool stag, uint seed, float scale, Deer mother = null) : base("deer", stag ? "stag" : "deer", seed, scale)
        {
            _herd = herd; _stag = stag; _mother = mother;
            Feet.Radius = 0.42f * scale; Feet.Accel = 7f; Feet.Brake = 6f; Feet.Agility = stag ? 2.6f : 3.2f;
            _offset = Somewhere() * Rng.NextFloat(2.5f, 6f);
            _thirst = Rng.NextFloat(25f, 90f);
            if (Exists) herd.All.Add(this);
        }

        public override float Importance => 1.2f;

        public override void Arrive()
        {
            Vector3 centre = Fawn ? _mother.Position : _herd.Here;
            Habitat.TrySpot(centre, 1.5f, Fawn ? 3f : 10f, 0.6f, Domain.Land, ref Rng, out Vector3 at);
            Feet.Put(at, Rng.NextFloat(-3f, 3f));
            Fear = 0f; _trust = 0f; Feet.Domain = Domain.Land;
            Enter(Senses.Night > 0.6f || Rng.NextFloat() > Senses.Lively + 0.2f ? State.Rest : State.Graze);
        }

        void Enter(State s)
        {
            _state = s; Since = 0f;
            // The walk map ends a step before the water. Those who drink may go on, and come back.
            Feet.Domain = s == State.Drink || !Habitat.Free(Position.x, Position.z, 0.2f, Domain.Land) ? Domain.LandAndWater : Domain.Land;
            _span = s switch { State.Graze => Rng.NextFloat(6f, 16f), State.Listen => Rng.NextFloat(2.2f, 4.5f), State.LookBack => Rng.NextFloat(3f, 6f), State.Rest => Rng.NextFloat(30f, 80f), _ => 10f };
        }

        /// <summary>A neighbour has heard something.</summary>
        public void Prick() { if (_state == State.Graze || _state == State.Walk || _state == State.Rest) { Feet.Halt(); Enter(State.Listen); Since = -Rng.NextFloat(0f, 0.35f); } }

        /// <summary>The herd runs. Everyone needs a different moment to understand.</summary>
        public void Follow(Vector3 from)
        {
            _danger = from;
            _off = false;
            if (_state == State.Bolt) { _delay = 0f; Since = 0f; return; }      // already running: only the direction changes
            _delay = Fear >= 1f ? 0f : Rng.NextFloat(0.06f, 0.42f) * Nerve;
            Body.Flinch(1f);
            Enter(State.Bolt);
        }

        protected override void Think(float dt)
        {
            Notice("deer", 9f, dt);
            float d = Senses.Distance(Position), dogs = Senses.DreadOfRunners(Position, 3f, 14f, out Vector3 runner);
            // Close friends may walk slowly beside a deer that has come by itself.
            float dread = Senses.Dread(Position, Mathf.Lerp(3.4f, 0.9f, _trust), _stag ? 24f : 21f);
            bool dog = dogs > dread;
            dread = Mathf.Max(dread, dogs);
            if (Frightened(dread, dt) && _state != State.Bolt)
            {
                _trust = 0f;
                if (d < 40f) Sfx.Play("deer", Rig.HeadAt, 0.6f, Pitch() * (_stag ? 0.85f : 1.05f), 45f);
                _herd.Bolt(this, dog ? runner : Senses.There ? Senses.At : Position + Somewhere());
                if (_state != State.Bolt) Follow(Senses.At);
                return;
            }
            bool patient = Senses.There && Senses.StillFor > (Food.InHand || Senses.Low ? 2.5f : 6f) && d < 27f && Mathf.Abs(Senses.At.y - Position.y) < 7f;
            _thirst -= dt;
            _trust = Mathf.MoveTowards(_trust, patient ? 1f : 0f, dt * (patient ? 0.09f : 0.05f));

            // A fawn beside its mother, who is having her nose stroked, need not warn the whole forest for that.
            bool used = patient && _trust > 0.5f;
            if (dread > (used ? 0.85f : 0.52f) && !Approaching && _state != State.Bolt && _state != State.LookBack && _state != State.Listen)
            {
                Feet.Halt(); _stamped = false;
                Enter(State.Listen);
                _herd.Listen(this);
                return;
            }
            switch (_state)
            {
                case State.Graze:
                    if (patient && !_stag && _herd.Curious == null && Chance(0.35f, dt)) { _herd.Curious = this; _step = 0f; _ate = false; Enter(State.Approach); break; }
                    if (Senses.Night > 0.7f || Chance(0.006f, dt)) { Enter(State.Rest); break; }
                    // Somebody they trust has sat down for good: then one can lie down as well, a few steps away.
                    if (_trust > 0.8f && Senses.Resting && d < 9f && d > 2.5f && Chance(0.08f, dt)) { Enter(State.Rest); break; }
                    if (_thirst <= 0f && !Fawn && _herd.Thirsty == null && Senses.Rain < 0.3f) { _thirst = 15f; if (ToWater()) break; }
                    if (Fawn && Senses.Lively > 0.5f && Senses.Rain < 0.3f && Chance(0.05f, dt)) { _step = 4f; Enter(State.Frolic); break; }
                    if (Since > _span) Wander();
                    break;
                case State.Walk:
                    if (Feet.Stuck || !Feet.Going) { Feet.Halt(); Enter(State.Graze); }
                    break;
                case State.Listen:
                    if (dread > 0.6f && Since > 0f) Since = Mathf.Min(Since, 1.4f);
                    if (Since > _span) Enter(Rng.NextFloat() < 0.3f ? State.Walk : State.Graze);
                    break;
                case State.Bolt:
                    if (Since < _delay) break;
                    if (!_off || Feet.Stuck) { _off = true; Feet.Halt(); Run(); break; }
                    if (!Feet.Going && Feet.Leap < 0f || Since > 11f)
                    {
                        Feet.Halt();
                        Fear = d < 13f ? 0.8f : 0.3f;
                        Enter(State.LookBack);
                    }
                    break;
                case State.LookBack:
                    if (Since > _span) Enter(State.Graze);
                    break;
                case State.Approach:
                    if (!patient && Senses.Speed > 0.4f || d > 30f || Feet.Stuck) { Retreat(); break; }
                    if (Feet.Going) break;
                    // Three steps, wait, smell the air. Three more.
                    if (d < 2.1f) { Enter(State.Sniff); break; }
                    if ((_step -= dt) > 0f) break;
                    _step = Rng.NextFloat(1f, 2.8f) * Mathf.Lerp(1.4f, 0.8f, _trust);
                    Vector3 way = (Senses.At - Position); way.y = 0f;
                    Feet.GoTo(Position + way.normalized * Mathf.Min(Rng.NextFloat(1.4f, 3.2f), d - 1.55f), Mathf.Lerp(0.55f, 0.95f, d / 15f), 0.15f);
                    break;
                case State.Sniff:
                    if (Senses.Speed > 0.5f || d > 3.2f) { Retreat(); break; }
                    if (Food.InHand && !_ate && Since > 1.6f && d < 2.4f)
                    {
                        _ate = true;
                        Food.Consume();
                        Fx.Play(FxKind.Hearts, Rig.HeadAt + Vector3.up * 0.2f);
                    }
                    if (Since > 22f && Chance(0.1f, dt)) Retreat();
                    break;
                case State.Rest:
                    if (Senses.Night < 0.5f && Since > _span && Chance(0.05f * Senses.Lively, dt)) Enter(State.Graze);
                    break;
                case State.Frolic:
                    if (_step <= 0f) Enter(State.Graze);
                    break;
                case State.Drink:
                    if (Feet.Going && !Feet.Stuck && Since < 60f) { _sip = Since; break; }
                    if (Feet.Going) Feet.Halt();
                    if (Since < _sip + 11f && Habitat.Depth(Position.x + Feet.Forward.x, Position.z + Feet.Forward.z, out _) > 0.01f) break;
                    _thirst = Rng.NextFloat(120f, 260f);
                    Enter(State.Walk);
                    Feet.GoTo(_back, 1.2f, 0.6f);      // and back to the others
                    break;
            }
        }

        // Most of all when the light is low, as deer do.
        bool ToWater()
        {
            bool low = Senses.Night > 0.05f && Senses.Night < 0.7f;
            if (!low && Rng.NextFloat() > 0.35f || !Habitat.TryDrink(Position, 55f, 0.4f, ref Rng, out Vector3 edge) || Senses.Distance(edge) < 12f) return false;
            _herd.Thirsty = this; _back = Position; _sip = 0f;
            Enter(State.Drink);
            Feet.GoTo(edge, (edge - Position).sqrMagnitude > 400f ? 1.7f : 0.95f, 0.45f * Scale);
            return true;
        }

        // Not a flight, just a little more room.
        void Retreat()
        {
            Feet.Halt();
            _herd.Curious = null;
            if (Senses.Speed > 2.2f) { _herd.Bolt(this, Senses.At); return; }
            Feet.GoTo(Habitat.Escape(Position, AwayFromPlayer(0.4f), Rng.NextFloat(4f, 7f), 0.5f, Domain.Land, ref Rng), 1.6f, 0.5f);
            Enter(State.Walk);
        }

        void Run()
        {
            Vector3 to = _herd.Escape + _offset * 0.8f;
            if (!Habitat.Free(to.x, to.z, 0.5f, Domain.Land)) to = _herd.Escape;
            Feet.GoTo(to, (_stag ? 7.6f : 8.4f) * Mathf.Lerp(0.8f, 1f, Scale) * Rng.NextFloat(0.94f, 1.05f), 2.5f);
        }

        void Wander()
        {
            Vector3 centre = Fawn && _mother.Present ? _mother.Position : _herd.Glade + _offset;
            if (Senses.Rain > 0.4f && Habitat.NearestTree(centre, 14f, 0.8f, out Vector3 dry)) centre = dry;
            if (!Habitat.TryWalk(Position, centre, 0.5f, Fawn ? 2.6f : 5f, 0.6f, Domain.Land, ref Rng, out Vector3 to)) return;
            Enter(State.Walk);
            Feet.GoTo(to, (to - Position).sqrMagnitude > 250f ? 2.8f : Rng.NextFloat(0.8f, 1.15f), 0.5f);
        }

        protected override void Act(float dt)
        {
            bool still = _state == State.Rest || _state == State.Sniff || _state == State.Drink && !Feet.Going;
            Feet.Push = still ? Vector3.zero : Spread(this, _herd.All, _state == State.Bolt ? 2.2f : 1.7f) * 1.2f + MakeWay(1f);
            ref QuadPose p = ref Neutral();
            float d = Senses.Distance(Position);
            bool shut = false;
            p.Panting = Mathf.MoveTowards(p.Panting, Feet.Speed > 5f ? 0.8f : 0f, dt * 0.12f);
            switch (_state)
            {
                case State.Graze:
                    // Somebody always has the head up. It is never the same one.
                    _head -= dt;
                    if (_head < -_headDown) { _head = Rng.NextFloat(1.2f, 3.2f); _headDown = Rng.NextFloat(4f, 13f); }
                    p.Graze = _head > 0f || Feet.Speed > 0.12f ? 0f : 1f;
                    if (_head > 0f) { p.HeadLift = 0.5f; p.Ears = 0.7f; if (d < 40f) LookAtPlayer(0.7f); }
                    if (Senses.Rain > 0.4f) { p.Ears = -0.5f; p.HeadLift = -0.2f; }
                    break;
                case State.Walk:
                    p.HeadLift = 0.2f; p.Ears = 0.3f;
                    if (Senses.Distance(Position) < 16f) LookAtPlayer(0.4f);
                    break;
                case State.Listen:
                    // Frozen, ears like dishes, one hoof ready.
                    p.HeadLift = 1f; p.Ears = 1f; p.Tail = 0.5f;
                    if (d < 60f) LookAtPlayer();
                    if (Since > 1.3f && Since < 1.75f && d < 25f)
                    {
                        p.Paw = 0.8f;
                        if (!_stamped && Since > 1.65f) { _stamped = true; Fx.Play(FxKind.Dust, Position + Feet.Forward * 0.5f * Scale, Vector3.up, 0.35f); }
                    }
                    if (Since > 0.8f && Fear > 0.4f && Mathf.Abs(Feet.AngleTo(Senses.At)) > 1.4f) Feet.Face(Senses.At);
                    break;
                case State.Bolt:
                    p.Ears = -0.5f; p.Tail = 1f; p.HeadLift = 0.5f;
                    if (Since < _delay) { p.Crouch = 0.6f; p.HeadLift = 1f; p.Ears = 1f; }
                    // Over the ferns in high jumps, not through them.
                    else if (Feet.Leap < 0f && Feet.Speed > 6f && Detail != Detail.Far && Chance(0.75f, dt) && Mathf.Abs(Feet.TurnRate) < 0.6f)
                    {
                        Vector3 way = Feet.Velocity.normalized, goal = Feet.Target;
                        float pace = Feet.Speed;
                        if (Feet.Hop(way, pace * 0.52f, 0.62f * Scale, 0.52f)) Feet.GoTo(goal, pace, 2.5f);
                    }
                    break;
                case State.LookBack:
                    p.HeadLift = 1f; p.Ears = 1f; p.Tail = 0.3f;
                    if (Since > 0.4f) Feet.Face(_danger);
                    LookAt(d < 80f ? Senses.At + Vector3.up : _danger + Vector3.up);
                    break;
                case State.Approach:
                    p.Ears = 1f; p.HeadLift = Feet.Going ? 0.1f : 0.6f * Mathf.Sin(Since * 1.1f);
                    p.Crouch = Feet.Going ? 0f : 0.12f;
                    LookAtPlayer();
                    if (!Feet.Going) Feet.Face(Senses.At);
                    break;
                case State.Sniff:
                    // A long neck and a wet nose toward the hand.
                    p.Ears = 0.8f; p.HeadLift = -0.45f + 0.12f * Mathf.Sin(Since * 5f); p.Tail = 0.15f;
                    LookAt(Senses.At + Vector3.up * (Senses.Low ? 0.65f : 0.95f));
                    Feet.Face(Senses.At);
                    shut = _ate && Since > 2f && Mathf.Repeat(Since, 2.4f) < 1f;
                    break;
                case State.Drink:
                    if (Feet.Going) { p.HeadLift = 0.1f; p.Ears = 0.5f; break; }
                    // A long drink, then the head comes up and water runs from the chin.
                    bool sip = Mathf.Repeat(Since - _sip, 5.2f) < 3.9f && Since > _sip + 0.6f;
                    p.Graze = sip ? 1f : 0f; p.Ears = sip ? 0.2f : 0.9f; p.HeadLift = sip ? 0f : 0.5f;
                    if (!sip && d < 45f) LookAtPlayer(0.8f);
                    if (sip && Detail == Detail.Full && Chance(1.1f, dt)) { Vector3 at = Position + Feet.Forward * (0.75f * Scale); if (Habitat.Depth(at.x, at.z, out float level) > 0.01f) Fx.Ripple(new Vector3(at.x, level, at.z), 0.25f, 0.45f); }
                    break;
                case State.Rest:
                    p.Lie = 1f;
                    bool watch = d < 24f && Senses.Noise > 0.05f;
                    p.HeadLift = watch ? 0.4f : Senses.Night > 0.5f && !_stag ? -1f : -0.1f;
                    p.Ears = watch ? 1f : 0f;
                    if (watch) LookAtPlayer();
                    shut = !watch && Since > 6f && !_stag;
                    break;
                case State.Frolic:
                    p.Tail = 1f; p.Ears = 0.4f;
                    if (Feet.Leap < 0f && Since > 0.1f)
                    {
                        Vector3 back = _mother.Position - Position; back.y = 0f;
                        Since = 0f; _step -= 1f;
                        if (!Feet.Hop(back.magnitude > 5f ? back : Somewhere(), Rng.NextFloat(0.9f, 1.9f), Rng.NextFloat(0.25f, 0.45f), 0.42f)) _step = 0f;
                    }
                    break;
            }
            if (Senses.Rain > 0.4f) _wet = true;
            else if (_wet && Senses.Rain < 0.08f && _state != State.Bolt && Chance(0.25f, dt)) { _wet = false; Body.Shake(0.8f); }
            Rig.Eyes.Shut = shut;
            Feet.Step(dt, Detail == Detail.Full && _state != State.Rest);
            if (Feet.Landed) Body.Land(Feet.Impact);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f; _trust = 0f;
            if (_state != State.Graze && _state != State.Rest) { Feet.Halt(); Enter(State.Graze); }
            Vector3 centre = _herd.Glade + _offset;
            if ((Position - centre).sqrMagnitude > 30f * 30f && !Senses.OnScreen(Position, 4f) && Habitat.TrySpot(centre, 0f, 5f, 0.6f, Domain.Land, ref Rng, out Vector3 at)) Feet.Put(at, Yaw);
        }
    }
}
