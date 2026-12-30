using UnityEngine;

namespace Stillwind
{
    /// <summary>The frogs of the lake. One starts, the others answer, all stop when somebody comes.</summary>
    public sealed class Choir : Haunts
    {
        float _next = 5f, _hush;
        int _left, _who;

        public Choir(uint seed) : base(seed, 70f) { }
        public void Hush() => _hush = Rng.NextFloat(5f, 10f);

        public override void Step(float dt)
        {
            base.Step(dt);
            _hush -= dt; _next -= dt;
            if (_next > 0f || _hush > 0f || All.Count == 0) return;
            float mood = Mathf.Clamp01(Senses.Night * 1.2f + Senses.Rain * 0.8f + 0.12f) * Senses.Lively;
            if (_left <= 0) { _left = 1 + Rng.NextInt(0, 1 + (int)(mood * 7f)); _next = Rng.NextFloat(3f, 14f) / Mathf.Max(mood, 0.15f) * 0.4f; return; }
            _left--;
            _next = Rng.NextFloat(0.35f, 1.1f);
            var f = (Frog)All[_who++ % All.Count];
            if (f.Present && f.Detail != Detail.Hidden) f.Croak();
        }
    }

    /// <summary>Sits at the edge of the water and thinks. Then: plop.</summary>
    public sealed class Frog : Small
    {
        enum State { Sit, Hop, Plunge, Swim, Return }

        readonly Choir _choir;
        State _state;
        float _span = 9f, _croak, _sink, _pause, _glance;
        int _hops;
        Vector3 _water, _look;
        bool _heard;

        public Frog(Choir choir, uint seed, float scale) : base("frog", seed, scale)
        {
            _choir = choir;
            Feet.Radius = 0.08f; Feet.Agility = 7f; Feet.Accel = 1.5f;
            if (Exists) choir.All.Add(this);
        }

        public override float Range => 48f;
        public override Vector3 Position => Feet.Position + Vector3.down * _sink;

        public override void Arrive()
        {
            // On the shore the player is walking along, not on the far one.
            Vector3 best = _choir.Here, bestWay = Vector3.forward;
            float score = float.MaxValue;
            for (int i = 0; i < 7; i++)
            {
                if (!Habitat.TryShore(_choir.Here, 95f, Rng.NextFloat(0.1f, 0.5f), ref Rng, out Vector3 shore, out Vector3 way)) continue;
                float d = Senses.Distance(shore), s = Mathf.Abs(d - 26f) + (d < 14f ? 60f : 0f);
                foreach (var a in _choir.All) if (a != this && a.Present && (a.Position - shore).sqrMagnitude < 9f) s += 25f;
                if (s < score) { score = s; best = shore; bestWay = way; }
            }
            _water = bestWay;
            Feet.Domain = Domain.LandAndWater;
            Feet.Put(best, Mathf.Atan2(bestWay.x, bestWay.z) + Rng.NextFloat(-1.2f, 1.2f));
            _sink = 0f; Fear = 0f;
            Enter(State.Sit);
        }

        void Enter(State s) { _state = s; Since = 0f; _span = s == State.Sit ? Rng.NextFloat(6f, 20f) : s == State.Swim ? Rng.NextFloat(6f, 13f) : 9f; }

        public void Croak()
        {
            if (_state != State.Sit && !(_state == State.Swim && _sink < 0.08f)) return;
            _croak = 0.85f;
            Sfx.Play("frog", Rig.HeadAt, 0.6f, Pitch(0.12f), 38f);
        }

        void Plunge()
        {
            bool near = Senses.InView(Position, 10f);
            for (int i = 0; i < 7; i++)
            {
                float a = (i + 1) / 2 * ((i & 1) == 0 ? 0.35f : -0.35f), s = Mathf.Sin(a), c = Mathf.Cos(a), r = Rng.NextFloat(1.1f, 1.7f);
                Vector3 to = Feet.Position + new Vector3(_water.x * c + _water.z * s, 0f, _water.z * c - _water.x * s) * r;
                if (Habitat.Depth(to.x, to.z, out float level) < 0.06f) continue;
                to.y = level;
                Feet.Face(to);
                Feet.Jump(to, 0.42f, 0.46f);
                Enter(State.Plunge);
                _choir.Hush();
                _heard = near;
                return;
            }
            // Water too far for one jump.
            _hops = 6; Enter(State.Hop);
        }

        protected override void Think(float dt)
        {
            Notice("frog", 5.5f, dt, 1.5f);
            if (Feet.Leap >= 0f) return;
            float dread = Mathf.Max(Senses.Dread(Position, 1f, 5f), Senses.DreadOfRunners(Position, 1f, 5f, out _));
            switch (_state)
            {
                case State.Sit:
                    if (Frightened(dread, dt)) { Plunge(); break; }
                    if (dread > 0.6f) { _choir.Hush(); Since = Mathf.Min(Since, _span - 2f); break; }
                    if (Since < _span) break;
                    if (Rng.NextFloat() < 0.25f && Senses.Lively > 0.45f) Plunge();
                    else { _hops = Rng.NextInt(1, 4); Enter(State.Hop); }
                    break;
                case State.Hop:
                    if (_hops <= 0) Enter(State.Sit);
                    break;
                case State.Swim:
                    if (Since > _span && dread < 0.7f)
                    {
                        if (Habitat.TryShore(Feet.Position + _water * 2f, 9f, 0.25f, ref Rng, out Vector3 shore, out Vector3 way) && Senses.Distance(shore) > 2.5f)
                        { _water = way; Feet.GoTo(shore, 0.55f, 0.12f); Enter(State.Return); }
                        else Since = _span - 3f;
                    }
                    break;
                case State.Return:
                    if (dread > 1f && _sink > 0.03f) { Feet.Halt(); Enter(State.Swim); }
                    else if (!Feet.Going || Feet.Stuck || Since > 25f) { Feet.Halt(); Enter(State.Sit); }
                    break;
            }
        }

        protected override void Act(float dt)
        {
            _croak -= dt; _pause -= dt; _glance -= dt;
            float depth = Habitat.Depth(Feet.Position.x, Feet.Position.z, out _);
            bool wet = depth > 0.05f && Feet.Leap < 0f;
            ref SmallPose p = ref Neutral();
            p.Act = _croak > 0f ? 1f : 0f;
            p.Swim = wet && (_state != State.Sit) ? 1f : 0f;
            // Dives first, then hangs under the surface with only the eyes out.
            float want = !wet ? 0f : _state == State.Swim ? (Since < 1.8f ? Mathf.Min(0.34f, depth * 0.7f) : 0.035f) : 0.03f;
            _sink = Mathf.Lerp(_sink, want * Scale, LifeMath.Share(_state == State.Swim && Since < 0.6f ? 7f : 1.6f, dt));
            if (_glance <= 0f)
            {
                _glance = Rng.NextFloat(1.5f, 5f);
                _look = Senses.Distance(Position) < 7f ? Senses.At + Vector3.up : Position + Somewhere() * 2f + Vector3.up * 0.3f;
            }
            LookAt(_look, 0.8f);
            Rig.Eyes.Shut = _croak > 0.3f;
            if (_state == State.Hop && Feet.Leap < 0f && _pause <= 0f && _hops > 0)
            {
                _hops--;
                Vector3 way = Fear > 0.8f ? _water : Vector3.Cross(Vector3.up, _water) * (Rng.NextBool() ? 1f : -1f) + _water * Rng.NextFloat(-0.4f, 0.5f);
                if (Habitat.Depth(Feet.Position.x, Feet.Position.z, out _) > 0.02f) way = -_water;
                Feet.Hop(way, Rng.NextFloat(0.2f, 0.38f), 0.13f, 0.3f);
                _pause = 0.3f + (Fear > 0.8f ? 0.08f : Rng.NextFloat(0.4f, 1.4f));
            }
            Feet.Step(dt, false);
            if (!Feet.Landed) return;
            Body.Squash(0.7f);
            if (_state != State.Plunge) return;
            Vector3 at = Feet.Position;
            Sfx.Play("splash_small", at, 0.6f, Rng.NextFloat(1.2f, 1.45f), 28f);
            Fx.Ripple(at, 0.7f, 1f);
            Fx.Play(FxKind.Splash, at, Vector3.up, 0.45f);
            if (_heard) Progress.Discover("frog");
            Fear = 0f;
            Feet.GoTo(at + (_water + Somewhere() * 0.6f).normalized * Rng.NextFloat(1.6f, 3f), 1.1f, 0.4f);
            Enter(State.Swim);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f;
            float d = Senses.Distance(Position);
            if (d > 60f && Vector3.Distance(Senses.At, _choir.Here) < 130f && Rng.NextFloat() < 0.2f || _state != State.Sit) Arrive();
        }
    }
}
