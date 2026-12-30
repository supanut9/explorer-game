using UnityEngine;

namespace Stillwind
{
    /// <summary>The gulls of the harbour, the lighthouse and the beach: where they are now and what they are shouting about.</summary>
    public sealed class Colony : Haunts
    {
        float _cry = 4f;
        public Vector3 Food;
        public float FoodFor;

        public Colony(uint seed) : base(seed, 30f) { }
        public override void StartOver() => FoodFor = 0f;

        public override void Step(float dt)
        {
            base.Step(dt);
            FoodFor -= dt;
            _cry -= dt;
            if (_cry > 0f || All.Count == 0) return;
            _cry = Rng.NextFloat(5f, 17f) / Senses.Lively * (Senses.Night > 0.5f ? 5f : 1f);
            var one = (Gull)All[Rng.NextInt(All.Count)];
            if (!one.Present || one.Detail == Detail.Hidden) return;
            one.Cry();
            if (Rng.NextFloat() < 0.45f) _cry = Rng.NextFloat(0.4f, 1.2f);      // and another, and another
        }

        /// <summary>Something edible fell into the sea.</summary>
        public void Offer(Vector3 at) { if ((at - Here).sqrMagnitude < 70f * 70f) { Food = at; FoodFor = 7f; } }
    }

    /// <summary>Stands on posts, strolls along the pier, hangs in the wind, complains.</summary>
    public sealed class Gull : Bird
    {
        enum State { Perch, Stroll, Circle, Coming, Swoop }

        readonly Colony _colony;
        State _state;
        float _span = 12f, _call, _glance, _preen, _peck, _angle, _round, _high, _way = 1f, _spread;
        int _perch = -1, _cries;
        bool _object;
        Vector3 _look, _ring;

        public Gull(Colony colony, uint seed) : base("gull", "gull", seed, 1f)
        {
            _colony = colony;
            Scale = Rng.NextFloat(0.95f, 1.08f);
            Feet.Radius = 0.15f; Feet.Accel = 2.5f; Feet.Agility = 4f;
            Wings.Cruise = 8.5f; Wings.Agility = 1.05f; Wings.Thrust = 7f; Wings.Approach = 5f;
            if (Exists) colony.All.Add(this);
        }

        public override float Range => 170f;

        public override void Arrive()
        {
            Perches.Leave(ref _perch);
            Fear = 0f;
            _perch = Perches.Choose(_colony.Here, 42f, false, 8f, ref Rng);
            if (_perch >= 0)
            {
                Perches.Take(_perch);
                Set(Perches.At(_perch), Rng.NextFloat(-3f, 3f), true);
                Enter(State.Perch);
                return;
            }
            if (Habitat.TrySpot(_colony.Here, 2f, _colony.Reach, 0.3f, Domain.Land, ref Rng, out Vector3 at)) { Set(at, Rng.NextFloat(-3f, 3f), false); Enter(State.Stroll); return; }
            Set(_colony.Here + Vector3.up * 12f, 0f, false);
            Up(Somewhere());
        }

        void Enter(State s)
        {
            _state = s; Since = 0f;
            float calm = Mathf.Lerp(2.2f, 1f, Senses.Lively);
            _span = s switch { State.Perch => Rng.NextFloat(14f, 45f) * calm, State.Stroll => Rng.NextFloat(12f, 30f), State.Circle => Rng.NextFloat(16f, 45f) / calm, _ => 12f };
        }

        public void Cry()
        {
            _call = 0.75f; _cries = 2;
            Sfx.Play("gull", Rig.HeadAt, 0.75f, Pitch(), 110f);
        }

        public override bool Pecking => _state == State.Stroll && !Flying;
        public override void Alarm(Vector3 from) { if (!Pecking) return; Cry(); Up(AwayFrom(from, 0.5f)); }

        // Feels along the round, and along the widest and the tightest it can become.
        bool Open(out Vector3 tower)
        {
            tower = _ring;
            float y = Mathf.Max(Habitat.Level(_ring.x, _ring.z, Domain.LandAndWater), 0f) + _high;
            for (int k = -1; k <= 1; k++)
            {
                float r = _round * (1f + 0.2f * k);
                Vector3 last = new Vector3(_ring.x, y, _ring.z + r);
                for (int i = 1; i <= 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    Vector3 at = new Vector3(_ring.x + Mathf.Sin(a) * r, y, _ring.z + Mathf.Cos(a) * r), step = at - last;
                    float far = step.magnitude;
                    if (Physics.Raycast(last, step / far, out var hit, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Habitat.Stands(hit.collider))
                    {
                        Vector3 into = -hit.normal; into.y = 0f;
                        tower = hit.point + into.normalized * 3f;
                        return false;
                    }
                    last = at;
                }
            }
            return true;
        }

        void Up(Vector3 way)
        {
            Perches.Leave(ref _perch);
            TakeOff(way, 2.6f);
            Sfx.Play("wing_flap", Position, 0.5f, 0.85f, 28f);
            _way = Rng.NextBool() ? 1f : -1f;
            _round = Rng.NextFloat(13f, 27f); _high = Rng.NextFloat(8f, 19f);
            _ring = _colony.Here + Somewhere() * Rng.NextFloat(0f, 16f);
            // It turns too wide to dodge a tower. If the round led through one, it goes round the tower instead.
            if (!Open(out Vector3 tower)) { _ring = tower; _round = Mathf.Max(_round, 17f); }
            Vector3 o = Position - _ring;
            _angle = Mathf.Atan2(o.x, o.z);
            Enter(State.Circle);
        }

        void Down()
        {
            _perch = Rng.NextFloat() < 0.78f ? Perches.Choose(_colony.Here, 45f, false, 9f, ref Rng) : -1;
            Vector3 at;
            if (_perch >= 0) { Perches.Take(_perch); at = Perches.At(_perch); }
            else if (!Habitat.TrySpot(_colony.Here, 3f, _colony.Reach, 0.4f, Domain.Land, ref Rng, out at) || Senses.Distance(at) < 9f) { Since = 0f; return; }
            Wings.Land(at);
            Enter(State.Coming);
        }

        protected override void Think(float dt)
        {
            bool night = Senses.Night > 0.6f, storm = Senses.Rain > 0.6f;
            if (!Flying && Frightened(Senses.Dread(Position, 2.1f, 9f), dt)) { if (Rng.NextFloat() < 0.6f) Cry(); Up(AwayFromPlayer(0.6f)); return; }
            if (_colony.FoodFor > 0f && !night && _state != State.Swoop && _state != State.Coming && Chance(0.5f, dt))
            {
                if (!Flying) Up(Vector3.ClampMagnitude(_colony.Food - Position, 1f));
                Enter(State.Swoop);
                Wings.Head(_colony.Food + Vector3.up * 0.7f);
                Cry();
                return;
            }
            switch (_state)
            {
                case State.Perch:
                    if (night || storm) break;
                    if (Since > _span) Up(Feet.Forward);
                    break;
                case State.Stroll:
                    if (Since > _span && !night) { Up(Feet.Forward); break; }
                    if ((!Feet.Going || Feet.Stuck) && Chance(0.5f, dt) && !night)
                    {
                        Feet.Halt();
                        if (Habitat.TryWalk(Position, Position, 0.8f, 4f, 0.2f, Domain.Land, ref Rng, out Vector3 to)) Feet.GoTo(to, Rng.NextFloat(0.3f, 0.6f), 0.15f);
                    }
                    break;
                case State.Circle:
                    if (Since > _span || ((night || storm) && Since > 6f)) Down();
                    break;
                case State.Coming:
                    if (Since > 25f) { Perches.Leave(ref _perch); Enter(State.Circle); }
                    else if (!Wings.Final && Senses.Distance(Wings.Goal) < 5f) { Perches.Leave(ref _perch); Wings.Head(Position + Wings.Velocity + Vector3.up * 5f); Enter(State.Circle); }
                    break;
                case State.Swoop:
                    if ((Position - _colony.Food).sqrMagnitude < 2.2f * 2.2f)
                    {
                        // A wing's breadth above the water, a grab, and off.
                        Fx.Ripple(_colony.Food, 0.6f, 0.8f); Fx.Play(FxKind.Splash, _colony.Food, Vector3.up, 0.4f);
                        Sfx.Play("splash_small", _colony.Food, 0.5f, 1.2f, 30f);
                        _colony.FoodFor = 0f; Enter(State.Circle);
                    }
                    else if (Since > 9f) Enter(State.Circle);
                    break;
            }
        }

        protected override void Act(float dt)
        {
            _call -= dt; _glance -= dt; _peck -= dt; _spread -= dt;
            if (_call < -0.35f && _cries > 0) { _call = 0.5f; _cries--; }
            if (Flying)
            {
                if (_state == State.Circle)
                {
                    // Round and round, wider and tighter, higher and lower, always a little different.
                    float r = _round * (1f + 0.22f * Mathf.Sin(Since * 0.21f + Nerve * 7f));
                    Vector3 o = Position - _ring;
                    _angle = Mathf.Atan2(o.x, o.z) + _way * 0.62f;
                    float floor = Mathf.Max(Habitat.Level(_ring.x, _ring.z, Domain.LandAndWater), 0f);
                    Wings.Head(new Vector3(_ring.x + Mathf.Sin(_angle) * r, floor + _high + 3f * Mathf.Sin(Since * 0.33f + Nerve * 9f), _ring.z + Mathf.Cos(_angle) * r));
                }
                Wings.Step(dt);
                if (Wings.Touched) { _object = _perch >= 0; Alight(_object); Enter(_object ? State.Perch : State.Stroll); _spread = 0.5f; }
            }
            ref BirdPose p = ref Neutral();
            p.Call = _call > 0f ? 1f : 0f;
            if (Flying)
            {
                // Lazy: a few strokes, then a long glide.
                if (!Wings.Final && _state != State.Coming) p.Flap = Mathf.Max(Wings.Velocity.y > 1.2f ? 0.9f : 0f, Mathf.Repeat(Since * 0.21f + Nerve * 3f, 1f) < 0.3f ? 0.7f : 0.04f);
                if (Since < 1.2f && _state == State.Circle) p.Flap = 1f;
                LookAt(_state == State.Swoop ? _colony.Food : Position + Wings.Velocity * 2f + Vector3.down * 4f, 0.6f);
                return;
            }
            float d = Senses.Distance(Position);
            if (_glance <= 0f)
            {
                _glance = Rng.NextFloat(0.5f, 2.4f);
                _look = Senses.There && d < 14f && Rng.NextFloat() < 0.7f ? Senses.At + Vector3.up * 1.3f : Position + Somewhere() * 5f + Vector3.up * Rng.NextFloat(-1.5f, 0.8f);
            }
            LookAt(_look);
            if (_call > 0f) { p.HeadLift = 1f; p.LookWeight = 0f; p.Spread = _cries > 0 ? 0.12f : 0f; }
            if (_spread > 0f) p.Spread = 0.7f;
            bool asleep = Senses.Night > 0.6f && d > 6f;
            p.Sleep = asleep ? 1f : 0f; p.Sit = asleep || Senses.Rain > 0.5f ? 1f : 0f;
            Rig.Eyes.Shut = asleep;
            if ((_preen -= dt) < -14f * Nerve) _preen = Rng.NextFloat(2f, 4.5f);
            p.Preen = _preen > 0f && _call <= 0f && !asleep && Feet.Speed < 0.05f && d > 4f ? 1f : 0f;
            if (_state == State.Stroll)
            {
                if (!Feet.Going && _peck < -2.2f && Chance(0.8f, dt)) _peck = 0.35f;
                p.Peck = _peck > 0f && p.Preen < 0.5f ? 1f : 0f;
            }
            else if (Chance(0.12f, dt)) Feet.Face(Position + Feet.Forward + Somewhere() * 1.4f);
            Feet.Step(dt, false);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f;
            if (Flying && _state != State.Circle || (Position - _colony.Here).sqrMagnitude > 120f * 120f) Arrive();
        }

        public override void Depart() => Perches.Leave(ref _perch);
    }
}
