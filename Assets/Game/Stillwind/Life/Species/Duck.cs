using UnityEngine;

namespace Stillwind
{
    /// <summary>The duck family of the lake. The mother decides, the ducklings follow in a line, whatever happens.</summary>
    public sealed class Family : Haunts
    {
        public Vector3 Food;
        /// <summary>Seconds for which there is still something to eat, and for which they remember a kind hand.</summary>
        public float FoodFor, Grateful;
        /// <summary>Counts the handfuls, so that everybody knows which one they have had.</summary>
        public int Serving;
        float _quack = 5f;

        public Family(uint seed) : base(seed, 24f) { }
        public override void StartOver() => FoodFor = Grateful = 0f;
        public Duck Mother => All.Count > 0 ? (Duck)All[0] : null;

        /// <summary>Bread on the water, or on the shore.</summary>
        public void Offer(Vector3 at)
        {
            if (All.Count == 0 || !Mother.Present || (at - Mother.Position).sqrMagnitude > 48f * 48f) return;
            Food = at; FoodFor = 9f; Serving++;
        }

        public override void Step(float dt)
        {
            base.Step(dt);
            FoodFor -= dt; Grateful -= dt;
            _quack -= dt;
            if (_quack > 0f || All.Count == 0) return;
            _quack = Rng.NextFloat(6f, 20f) / Senses.Lively * (Senses.Night > 0.6f ? 4f : 1f);
            if (FoodFor > 0f || Grateful > 0f) _quack = Rng.NextFloat(1.2f, 4f);
            var one = (Duck)All[Rng.NextFloat() < 0.5f ? 0 : Rng.NextInt(All.Count)];
            if (one.Present && one.Detail != Detail.Hidden) one.Quack(0.55f);
        }
    }

    public sealed class Duck : Bird, IFriendly
    {
        enum State { Swim, Dabble, Preen, Ashore, Rest, ToFood, Eat, Follow, Hurry }

        readonly Family _family;
        readonly Duck _ahead;       // the one in front, null for the mother
        State _state;
        float _span = 8f, _float, _call, _wake, _dip, _reached = -1f, _peck, _stretch, _wave;
        int _served;

        bool Leads => _ahead == null;
        bool Afloat => _float > 0.5f;

        public Duck(Family family, uint seed, float scale, Duck ahead) : base("duck", "duck", seed, scale)
        {
            _family = family; _ahead = ahead;
            Feet.Domain = Domain.LandAndWater;
            Feet.Radius = 0.16f * scale; Feet.Accel = Leads ? 1.6f : 3.2f; Feet.Brake = 1.8f; Feet.Agility = Leads ? 2.4f : 5f;
            if (!Exists) return;
            family.All.Add(this);
            if (Leads) { PetSpot.Attach(Object, this); return; }
            // Ducklings are yellow with a smudge of brown.
            Color down = new Color(1f, 0.83f, 0.36f), smudge = new Color(0.66f, 0.49f, 0.24f);
            Rig.Eyes.Paint("feather", down, true); Rig.Eyes.Paint("fur", smudge, true);
            Rig.Eyes.Paint("feather_dark", smudge, true); Rig.Eyes.Paint("feather_teal", new Color(0.93f, 0.72f, 0.3f), true);
        }

        // On the water the body sinks in a little and rides on the waves.
        public override Vector3 Position => Feet.Position + Vector3.up * (_wave - Body.Shape.Draft * Scale * _float);
        public override float Range => Leads ? 110f : 80f;

        // ---------------------------------------------------------------- feeding

        public string FriendlyPrompt => Food.InHand ? "Feed the ducks" : "Share some crumbs";
        public bool Welcomes => Present && _reached < 0f && _family.FoodFor <= 0f && _state != State.Hurry;
        public Vector3 Cheek => Rig.HeadAt + Vector3.up * 0.1f;
        public float ArmReach => 4.2f;

        public void HandComes(IPlayer player) { _reached = 3f; Feet.Halt(); Feet.Face(Senses.At); }

        public void Touched(IPlayer player)
        {
            _reached = -1f;
            Food.Consume();
            // Crumbs between the two.
            Vector3 way = Position - Senses.At; way.y = 0f;
            Vector3 at = Senses.At + Vector3.ClampMagnitude(way, Mathf.Max(way.magnitude - 0.5f, 0.8f));
            at.y = Habitat.Level(at.x, at.z, Domain.LandAndWater);
            _family.Offer(at);
            if (Habitat.Depth(at.x, at.z, out _) > 0.05f) Fx.Ripple(at, 0.35f, 0.6f);
            Thank();
        }

        void Thank()
        {
            _family.Grateful = 75f;
            Quack(0.8f);
            Fx.Play(FxKind.Hearts, Rig.HeadAt + Vector3.up * 0.2f, default, 0.8f);
        }

        // ---------------------------------------------------------------- life

        public override void Arrive()
        {
            _reached = -1f; Fear = 0f; _served = _family.Serving - 1;
            if (Leads)
            {
                bool night = Senses.Night > 0.6f;
                if (night && Habitat.TryShore(_family.Here, 60f, 0.9f, ref Rng, out Vector3 shore, out _)) { Set(shore, Rng.NextFloat(-3f, 3f), false); _float = 0f; Enter(State.Rest); return; }
                if (!Habitat.TrySpot(_family.Here, 0f, _family.Reach, 0.3f, Domain.Water, ref Rng, out Vector3 at)) at = _family.Here;
                Set(at, Rng.NextFloat(-3f, 3f), false);
                _float = 1f;
                Enter(State.Swim);
                return;
            }
            Vector3 behind = _ahead.Feet.Position - _ahead.Feet.Forward * Gap;
            behind.y = Habitat.Level(behind.x, behind.z, Domain.LandAndWater);
            Set(behind, _ahead.Yaw, false);
            _float = Habitat.Depth(behind.x, behind.z, out _) > 0.05f ? 1f : 0f;
            Enter(State.Swim);
        }

        float Gap => _ahead._ahead == null ? 0.62f : 0.4f;

        void Enter(State s)
        {
            _state = s; Since = 0f;
            _span = s switch { State.Swim => Rng.NextFloat(18f, 40f), State.Dabble => Rng.NextFloat(6f, 12f), State.Preen => Rng.NextFloat(4f, 9f), State.Rest => Rng.NextFloat(25f, 60f), State.Eat => Rng.NextFloat(5f, 7f), _ => 25f };
        }

        public void Quack(float volume)
        {
            _call = 0.42f;
            Sfx.Play("duck", Rig.HeadAt, volume * (Leads ? 1f : 0.55f), (Leads ? 1f : 1.75f) * Rng.NextFloat(0.94f, 1.07f), 40f);
        }

        protected override void Think(float dt)
        {
            float d = Senses.Distance(Position);
            float dread = Mathf.Max(Senses.Dread(Position, 0.5f, 6.5f), Senses.DreadOfRunners(Position, 1f, 7f, out _));
            if (Leads && _family.Grateful > 0f) dread *= 0.45f;
            if (Frightened(dread, dt) && _state != State.Hurry)
            {
                Quack(0.8f);
                Sfx.Play("wing_flap", Position, 0.4f, Leads ? 1.2f : 1.6f, 22f);
                Vector3 way = AwayFromPlayer(0.5f);
                // To the water, always to the water.
                Vector3 lake = _family.Here - Position; lake.y = 0f;
                if (!Afloat) way = (way * 0.6f + lake.normalized).normalized;
                Feet.Halt();
                Feet.GoTo(Position + way * Rng.NextFloat(7f, 10f), 3.4f, 0.6f);
                Enter(State.Hurry);
                return;
            }
            if (_state == State.Hurry)
            {
                if (!Feet.Going || Feet.Stuck || Since > 4f) { Feet.Halt(); Fear = 0.2f; Enter(State.Swim); }
                return;
            }
            // Food beats everything.
            if (_family.FoodFor > 0f && _state != State.ToFood && (_state != State.Eat || Since > 1.5f) && _served != _family.Serving) { Enter(State.ToFood); Since = -Rng.NextFloat(0f, 0.5f); }
            if (_state == State.ToFood)
            {
                if (_family.FoodFor <= 0f || Feet.Stuck) { if (Feet.Stuck) _served = _family.Serving; Feet.Halt(); Enter(State.Swim); return; }      // out of reach, never mind
                if (Since < 0f) return;
                Vector3 to = _family.Food; to.y = Position.y;
                if ((to - Position).sqrMagnitude > 0.5f + 0.25f * Scale) { Feet.GoTo(_family.Food, Leads ? 1.7f : 2.1f, 0.45f + 0.2f * (Nerve - 0.75f)); return; }
                Feet.Halt(); _served = _family.Serving; Enter(State.Eat);
                if (Leads && d < 14f) { _family.Grateful = Mathf.Max(_family.Grateful, 75f); Progress.Discover("ducks"); }
                return;
            }
            if (_state == State.Eat) { if (Since > _span) Enter(Leads && _family.Grateful > 0f ? State.Follow : State.Swim); return; }
            if (!Leads) { InLine(); return; }

            float away = (Position - _family.Here).magnitude;
            switch (_state)
            {
                case State.Swim:
                    if (Senses.There && _family.Grateful > 0f && d < 16f) { Enter(State.Follow); break; }
                    // Somebody by the water with bread in the hand is worth a visit.
                    if (Food.InHand && d < 22f && Senses.Speed < 2f) { Enter(State.Follow); _family.Grateful = Mathf.Max(_family.Grateful, 12f); break; }
                    if (Senses.Night > 0.65f || Since > _span)
                    {
                        float r = Rng.NextFloat();
                        if (Senses.Night > 0.65f || r < 0.28f)
                        {
                            if (Habitat.TryShore(_family.Here, 60f, 0.7f, ref Rng, out Vector3 shore, out _) && (shore - Position).sqrMagnitude < 45f * 45f && Senses.Distance(shore) > 5f) { Feet.GoTo(shore, 0.62f, 0.3f); Enter(State.Ashore); }
                            break;
                        }
                        Feet.Halt();
                        Enter(r < 0.75f ? State.Dabble : State.Preen);
                        break;
                    }
                    if (!Feet.Going || Feet.Stuck)
                    {
                        if (Habitat.TrySpot(_family.Here, 0f, _family.Reach, 0.6f, Domain.Water, ref Rng, out Vector3 to)) { Feet.Halt(); Feet.GoTo(to, Rng.NextFloat(0.42f, 0.62f), 0.6f); }
                    }
                    break;
                case State.Dabble:
                case State.Preen:
                    if (Since > _span) Enter(State.Swim);
                    break;
                case State.Ashore:
                    if (Feet.Going && !Feet.Stuck && Since < 60f) break;
                    Feet.Halt();
                    Enter(State.Rest);
                    break;
                case State.Rest:
                    if (_family.Grateful > 0f && d < 9f) { Enter(State.Follow); break; }
                    if (Since > _span && Senses.Night < 0.5f) Enter(State.Swim);
                    break;
                case State.Follow:
                    // "They followed me."
                    if (_family.Grateful <= 0f || d > 26f || away > 62f || Senses.Swimming && d < 1.5f || Feet.Stuck) { Feet.Halt(); _family.Grateful = Mathf.Min(_family.Grateful, 0f); Enter(State.Swim); break; }
                    if (d > 2.3f) Feet.GoTo(Senses.At, Mathf.Clamp((d - 1.4f) * 0.7f, 0.35f, 2.1f), 1.7f);
                    break;
            }
        }

        // Ducklings know one rule: stay behind the one in front.
        void InLine()
        {
            Duck a = _ahead, mother = _family.Mother;
            Vector3 spot = a.Feet.Position - a.Feet.Forward * Gap;
            if (mother._state == State.Rest)
            {
                // Bedtime. No line any more, everybody wants to be close to her.
                float round = mother.Yaw + Mathf.PI * (0.45f + 0.37f * (_family.All.IndexOf(this) - 1));
                Vector3 nest = mother.Feet.Position + new Vector3(Mathf.Sin(round), 0f, Mathf.Cos(round)) * 0.3f, off = nest - Feet.Position; off.y = 0f;
                if (off.magnitude > 0.12f && _state != State.Rest && mother.Since < 25f) { Feet.GoTo(nest, 0.5f, 0.08f); return; }
                Feet.Halt();
                if (_state != State.Rest) Enter(State.Rest);
                return;
            }
            Vector3 gap = spot - Feet.Position; gap.y = 0f;
            float far = gap.magnitude, lead = a.Feet.Speed;
            if (lead > 0.08f || far > 0.5f)
            {
                Feet.GoTo(lead > 0.08f ? a.Feet.Position - a.Feet.Forward * (Gap * 0.7f) : spot, Mathf.Clamp(lead + (far - 0.12f) * 1.3f, 0.15f, 2.4f), 0.12f);
                if (_state != State.Swim) Enter(State.Swim);
                return;
            }
            Feet.Halt();
            State mood = a._state == State.Rest || a._state == State.Dabble || a._state == State.Preen ? a._state : State.Swim;
            if (mood != _state) Enter(mood);
        }

        protected override void Act(float dt)
        {
            float depth = Habitat.Depth(Feet.Position.x, Feet.Position.z, out _);
            _float = Mathf.MoveTowards(_float, depth > Body.Shape.Draft * Scale * 0.7f ? 1f : 0f, dt * 3f);
            _call -= dt; _reached -= dt; _peck -= dt; _stretch -= dt;
            Feet.Push = _state == State.Rest ? Vector3.zero : Spread(this, _family.All, 0.36f * (Scale + 0.35f)) * 0.8f + (Leads ? Vector3.zero : MakeWay(0.5f));
            if (_reached > 0f) { Feet.Halt(); Feet.Face(Senses.At); }
            float d = Senses.Distance(Position);
            ref BirdPose p = ref Neutral();
            p.Swim = _float;
            p.Call = _call > 0f ? 1f : 0f;
            bool asleep = false;
            switch (_state)
            {
                case State.Swim:
                case State.Ashore:
                    if (d < 9f) LookAt(Senses.At + Vector3.up, 0.55f);
                    break;
                case State.Dabble:
                    // Bottoms up.
                    _dip -= dt;
                    if (_dip < -Rng.NextFloat(1.5f, 2.5f) && Afloat) { _dip = Rng.NextFloat(1.2f, 2.4f); if (Detail == Detail.Full) Fx.Ripple(Feet.Position, 0.3f, 0.5f); }
                    p.Dabble = _dip > 0f && Afloat ? 1f : 0f;
                    p.Peck = !Afloat && Mathf.Repeat(Since, 1.1f) < 0.25f ? 1f : 0f;
                    break;
                case State.Preen:
                    p.Preen = Mathf.Repeat(Since + Nerve, 4f) < 3f ? 1f : 0f;
                    if (Since > _span - 0.8f && _stretch < -4f) { _stretch = 0.7f; Body.Shake(); }
                    break;
                case State.Rest:
                    bool night = Senses.Night > 0.5f;
                    p.Sit = Since > 1f ? 1f : 0f;
                    asleep = Since > 5f && (night || Mathf.Repeat(Since * 0.05f + Nerve, 1f) < 0.6f) && d > 4f;
                    p.Sleep = asleep ? 1f : 0f;
                    if (!asleep && d < 9f) LookAt(Senses.At + Vector3.up, 0.8f);
                    break;
                case State.ToFood:
                    LookAt(_family.Food);
                    if (!Leads || (_family.Food - Position).sqrMagnitude > 25f) p.Spread = 0.35f + 0.3f * Mathf.Sin(Since * 22f);
                    break;
                case State.Eat:
                    LookAt(_family.Food);
                    if (_peck < -0.28f) { _peck = 0.16f; if (Detail == Detail.Full && Afloat && Rng.NextFloat() < 0.4f) Fx.Ripple(_family.Food + Somewhere() * 0.2f, 0.2f, 0.4f); }
                    p.Peck = _peck > 0f ? 1f : 0f;
                    break;
                case State.Follow:
                    LookAt(Senses.At + Vector3.up * 1.2f, 0.9f);
                    if (d < 3f) { p.HeadLift = 0.7f; p.HeadTilt = 0.3f * Mathf.Sin(Since * 1.4f); }
                    break;
                case State.Hurry:
                    p.Spread = 0.8f + 0.2f * Mathf.Sin(Since * 26f); p.HeadLift = 0.5f;
                    break;
            }
            if (_call > 0f) p.HeadLift = Mathf.Max(p.HeadLift, 0.6f);
            if (_stretch > 0f) p.Spread = 1f;
            Rig.Eyes.Shut = asleep;
            Feet.Step(dt, Detail == Detail.Full && !Afloat);
            // The wake: rings that grow behind them.
            float lift = 0f;
            if (Detail == Detail.Full && Afloat && WaterSurface.TryGet(Feet.Position, out float level, out _)) lift = Mathf.Clamp(level - Feet.Position.y, -0.25f, 0.25f);
            _wave = Mathf.Lerp(_wave, lift, LifeMath.Share(8f, dt));
            if (Detail != Detail.Full || !Afloat || Feet.Speed < 0.15f) return;
            _wake -= dt * (0.6f + Feet.Speed);
            if (_wake > 0f) return;
            _wake = Leads ? 0.42f : 0.8f;
            Fx.Ripple(Feet.Position, 0.2f + 0.16f * Scale, 0.3f * Scale + 0.12f * Feet.Speed);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f;
            if (Leads && _state != State.Rest && _state != State.Swim) Arrive();
            else if (!Leads && (_ahead.Feet.Position - Feet.Position).sqrMagnitude > 9f) Arrive();
        }
    }
}
