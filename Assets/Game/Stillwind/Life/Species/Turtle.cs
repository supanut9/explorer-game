using UnityEngine;

namespace Stillwind
{
    /// <summary>An old sea turtle. Glides through the bay, comes up for air, and may swim beside someone who does not splash.</summary>
    public sealed class Turtle : Small
    {
        enum State { Glide, Rise, Breathe, Beside, Away }

        readonly Haunts _bay;
        State _state;
        float _depth = 1.2f, _want = 1.2f, _air, _span = 30f, _climb, _side = 1f, _met;

        public Turtle(Haunts bay, uint seed, float scale) : base("turtle", seed, scale)
        {
            _bay = bay;
            _air = Rng.NextFloat(8f, 30f);
            Feet.Domain = Domain.Water; Feet.Radius = 0.7f; Feet.Accel = 0.5f; Feet.Brake = 0.5f; Feet.Agility = 0.75f;
            if (Exists) bay.All.Add(this);
        }

        public override float Range => 70f;
        public override float Importance => 1.3f;
        public override Vector3 Position => Feet.Position + Vector3.down * _depth;

        public override void Arrive()
        {
            if (!Spot(0f, _bay.Reach, out Vector3 at)) at = _bay.Here;
            Feet.Put(at, Rng.NextFloat(-3f, 3f));
            _depth = _want = Mathf.Min(1.3f, Room(at));
            Fear = 0f;
            Enter(State.Glide);
        }

        // Water over sand, deep enough to turn round in.
        bool Spot(float min, float max, out Vector3 at)
        {
            for (int i = 0; i < 8; i++)
                if (Habitat.TrySpot(_bay.Here, min, max, 0.7f, Domain.Water, ref Rng, out at) && Habitat.Depth(at.x, at.z, out _) > 1.4f && Senses.Distance(at) > 7f) return true;
            at = _bay.Here;
            return false;
        }

        static float Room(Vector3 at) => Mathf.Max(Habitat.Depth(at.x, at.z, out _) - 0.45f, 0.12f);

        void Enter(State s) { _state = s; Since = 0f; _span = s == State.Breathe ? Rng.NextFloat(4f, 7f) : Rng.NextFloat(20f, 35f); }

        protected override void Think(float dt)
        {
            _air -= dt; _met -= dt;
            Notice("turtle", 13f, dt);
            float d = Vector3.Distance(Position, Senses.At);
            if (Frightened(Senses.Dread(Position, 0.7f, 6f), dt) && _state != State.Away)
            {
                Feet.Halt(); Feet.Agility = 1.6f;
                Vector3 to = Position + AwayFromPlayer(0.4f) * 14f;
                if (!Habitat.Free(to.x, to.z, 0.7f, Domain.Water)) Spot(0f, _bay.Reach, out to);
                Feet.GoTo(to, 2.1f, 2f);
                _want = 2.4f;
                Enter(State.Away);
                return;
            }
            switch (_state)
            {
                case State.Glide:
                    if (_air <= 0f) { Enter(State.Rise); break; }
                    if (Senses.Swimming && Senses.Speed < 2.4f && d < 13f && _met <= 0f) { _side = Rng.NextBool() ? 1f : -1f; Enter(State.Beside); break; }
                    if (Feet.Going && !Feet.Stuck) break;
                    Feet.Halt();
                    if (Spot(4f, _bay.Reach, out Vector3 at)) Feet.GoTo(at, Rng.NextFloat(0.45f, 0.75f), 1.6f);
                    _want = Rng.NextFloat(0.9f, 2f);
                    break;
                case State.Rise:
                    _want = 0.02f;
                    if (_depth < 0.12f)
                    {
                        Enter(State.Breathe);
                        Vector3 top = Feet.Position + Feet.Forward * 0.35f;
                        Fx.Ripple(top, 0.7f, 0.9f);
                        Sfx.Play("splash_small", top, 0.4f, 0.75f, 30f);
                    }
                    else if (Since > 12f) { _air = 10f; Enter(State.Glide); }
                    break;
                case State.Breathe:
                    if (Since < _span) break;
                    _air = Rng.NextFloat(24f, 42f); _want = Rng.NextFloat(1f, 1.8f);
                    Enter(State.Glide);
                    break;
                case State.Beside:
                    // Swims along for a while, one fin's length away.
                    if (!Senses.Swimming || d > 16f || Since > _span || Feet.Stuck) { _met = 40f; Feet.Halt(); Enter(State.Glide); break; }
                    Vector3 way = Senses.Speed > 0.3f ? new Vector3(Senses.Velocity.x, 0f, Senses.Velocity.z).normalized : Feet.Forward;
                    Vector3 spot = Senses.At + new Vector3(way.z, 0f, -way.x) * (2.3f * _side) + way * 1.6f;
                    if (Habitat.Free(spot.x, spot.z, 0.7f, Domain.Water)) Feet.GoTo(spot, Mathf.Clamp(Vector3.Distance(spot, Feet.Position) * 0.6f, 0.3f, 2f), 0.4f);
                    _want = _air <= 0f ? 0.03f : 0.75f;
                    if (_air < -4f) _air = Rng.NextFloat(20f, 35f);
                    break;
                case State.Away:
                    if (Since > 7f || !Feet.Going || Feet.Stuck) { Feet.Agility = 0.75f; Feet.Halt(); Fear = 0f; _met = 25f; Enter(State.Glide); }
                    break;
            }
        }

        protected override void Act(float dt)
        {
            Feet.Push = Spread(this, _bay.All, 3f) * 0.6f;
            Feet.Step(dt, false);
            float before = _depth, want = Mathf.Min(_want, Room(Feet.Position));
            // Up and down like a glider, never like a lift.
            _climb = Mathf.Lerp(_climb, Mathf.Clamp((want - _depth) * 0.9f, -0.42f, 0.42f), LifeMath.Share(1.5f, dt));
            _depth = Mathf.Max(_depth + _climb * dt, 0f);
            float rate = dt > 0f ? (_depth - before) / dt : 0f;
            ref SmallPose p = ref Neutral();
            p.Swim = 1f;
            p.Pitch = Mathf.Clamp(Mathf.Atan2(rate, Mathf.Max(Feet.Speed, 0.45f)), -0.6f, 0.6f) - (_state == State.Breathe ? 0.16f : 0f);
            p.Bank = Mathf.Clamp(-Feet.TurnRate * 0.9f, -0.5f, 0.5f);
            p.Act = _state == State.Away ? 1f : _state == State.Breathe ? 0.1f : Mathf.Clamp01(Feet.Speed * 0.5f);
            if (_state == State.Beside || Senses.Distance(Position) < 6f) LookAt(Senses.At + Vector3.up * 0.6f, 0.9f);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f; _air -= dt;
            if (_state != State.Glide) Enter(State.Glide);
            if (_air < 0f) _air = Rng.NextFloat(10f, 30f);
        }
    }
}
