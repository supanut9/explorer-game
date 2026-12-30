using UnityEngine;

namespace Stillwind
{
    /// <summary>Walks sideways, eats sand, threatens giants, and when that does not help, digs itself in.</summary>
    public sealed class Crab : Small
    {
        enum State { Stroll, Eat, Threaten, Scuttle, Buried, Peek }

        readonly Haunts _beach;
        State _state;
        float _span = 5f, _hide, _wave, _sand;
        bool _sprayed;

        public Crab(Haunts beach, uint seed, float scale) : base("crab", seed, scale)
        {
            _beach = beach;
            Feet.Radius = 0.12f * scale; Feet.Accel = 6f; Feet.Brake = 9f; Feet.Agility = 5f; Feet.Domain = Domain.LandAndWater;
            if (Exists) beach.All.Add(this);
        }

        public override float Range => 45f;

        public override void Arrive()
        {
            Vector3 at = _beach.Here;
            float best = float.MaxValue;
            for (int i = 0; i < 12; i++)
            {
                // A strip of dry sand above the water line, close to where somebody may come by.
                if (!Habitat.TryShore(_beach.Here, 60f, Rng.NextFloat(0.8f, 5f), ref Rng, out Vector3 shore, out _) || !Sand(shore)) continue;
                float d = Senses.Distance(shore), score = Mathf.Abs(d - 17f) + (d < 9f || (d < 45f && Senses.OnScreen(shore, 0.5f)) ? 100f : 0f);
                if (score < best) { best = score; at = shore; }
            }
            Feet.Put(at, Rng.NextFloat(-3f, 3f));
            Fear = 0f; _hide = 0f;
            Enter(State.Eat);
        }

        // The walk map ends well above the water. Crabs do not.
        static bool Sand(Vector3 at) => Island.Surface(at.x, at.z) == GroundKind.Sand && Island.Height(at.x, at.z) > 0.02f && Habitat.Free(at.x, at.z, 0.1f, Domain.LandAndWater);

        void Enter(State s)
        {
            _state = s; Since = 0f; _sprayed = false;
            _span = s switch { State.Stroll => Rng.NextFloat(2f, 5f), State.Eat => Rng.NextFloat(4f, 11f), State.Threaten => Rng.NextFloat(2.4f, 5f), State.Buried => Rng.NextFloat(7f, 15f), State.Peek => Rng.NextFloat(2.5f, 5f), _ => 4f };
        }

        void Walk(Vector3 to, float pace)
        {
            // Whichever flank points there goes first.
            Vector3 d = to - Position;
            float off = LifeMath.Wrap(Mathf.Atan2(d.x, d.z) - Yaw);
            Feet.Sidle = off > 0f ? Mathf.PI * 0.5f : -Mathf.PI * 0.5f;
            Feet.GoTo(to, pace, 0.1f);
        }

        protected override void Think(float dt)
        {
            float d = Senses.Distance(Position), dread = Mathf.Max(Senses.Dread(Position, 0.75f, 3.4f), Senses.DreadOfRunners(Position, 1f, 3.5f, out _));
            if (_state != State.Buried) Notice("crab", 5f, dt, 1.6f);
            if (Frightened(dread, dt) && _state != State.Buried && (_state != State.Scuttle || d < 1f))
            {
                Feet.Halt();
                if (d > 1.5f && _state != State.Scuttle && Rng.NextFloat() < 0.6f)
                {
                    Walk(Habitat.Escape(Position, AwayFromPlayer(0.9f), Rng.NextFloat(1.8f, 3.2f), 0.1f, Domain.LandAndWater, ref Rng), 1.9f);
                    Enter(State.Scuttle);
                }
                else Enter(State.Buried);
                return;
            }
            switch (_state)
            {
                case State.Eat:
                case State.Stroll:
                    if (d < 3.6f && Senses.There && Mathf.Abs(Senses.At.y - Position.y) < 1.5f && _wave <= 0f) { Feet.Halt(); Enter(State.Threaten); break; }
                    if (Senses.Night > 0.7f && Chance(0.1f, dt) || Senses.Rain > 0.6f && Chance(0.3f, dt)) { Feet.Halt(); Enter(State.Buried); _span *= 4f; break; }
                    if (Since < _span && !Feet.Stuck) break;
                    Feet.Halt();
                    if (_state == State.Stroll) { Enter(State.Eat); break; }
                    Enter(State.Stroll);
                    for (int i = 0; i < 6; i++)
                    {
                        Vector3 to = Position + Somewhere() * Rng.NextFloat(0.6f, 1.8f);
                        if (!Sand(to)) continue;
                        Walk(to, Rng.NextFloat(0.25f, 0.5f));
                        break;
                    }
                    break;
                case State.Threaten:
                    // Two small steps sideways, claws up: "This is my beach."
                    if (d > 4.6f || Since > _span) { _wave = Rng.NextFloat(4f, 9f); Enter(State.Eat); break; }
                    if (!Feet.Going && Chance(0.9f, dt))
                    {
                        Vector3 away = AwayFromPlayer(), side = new Vector3(away.z, 0f, -away.x) * (Rng.NextBool() ? 1f : -1f);
                        Vector3 step = Position + side * Rng.NextFloat(0.15f, 0.4f) + away * 0.08f;
                        if (Sand(step)) Walk(step, 0.7f);
                    }
                    break;
                case State.Scuttle:
                    if (!Feet.Going || Feet.Stuck || Since > 3f) { Feet.Halt(); Fear = Mathf.Min(Fear, 0.5f); Enter(d < 4f ? State.Threaten : State.Eat); }
                    break;
                case State.Buried:
                    if (Since > _span && dread < 0.8f) Enter(State.Peek);
                    break;
                case State.Peek:
                    if (dread > 0.9f) Enter(State.Buried);
                    else if (Since > _span) { Fear = 0f; Enter(State.Eat); }
                    break;
            }
        }

        protected override void Act(float dt)
        {
            _wave -= dt;
            Feet.Push = _state == State.Buried ? Vector3.zero : Spread(this, _beach.All, 0.4f);
            if (_state != State.Stroll && _state != State.Scuttle && _state != State.Threaten) Feet.Sidle = 0f;
            ref SmallPose p = ref Neutral();
            _hide = _state == State.Buried ? (Since > 2.5f ? 1.05f : 1.5f) : _state == State.Peek ? 0.75f : 0f;
            p.Hide = _hide;
            p.Act = _state == State.Threaten ? 0.75f + 0.25f * Mathf.Sin(Since * 5.5f) : 0f;
            p.Busy = _state == State.Eat ? 1f : 0f;
            if (_state == State.Threaten && !Feet.Going) Feet.Face(Senses.At);
            if (_state == State.Buried && !_sprayed)
            {
                _sprayed = true;
                Fx.Play(FxKind.Sand, Position, Vector3.up, 0.5f);
                Sfx.Play("foot_sand", Position, 0.35f, 1.6f, 14f);
            }
            if (_state == State.Scuttle && Detail == Detail.Full && (_sand -= dt) <= 0f) { _sand = 0.16f; Fx.Play(FxKind.Sand, Position, -Feet.Velocity.normalized + Vector3.up, 0.18f); }
            Feet.Step(dt, false);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f;
            if (_state == State.Buried || Senses.Distance(Position) > 50f && Senses.Distance(_beach.Here) < 100f && Rng.NextFloat() < 0.15f) Arrive();
        }
    }
}
