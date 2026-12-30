using UnityEngine;

namespace Stillwind
{
    /// <summary>The owl of the forest gate. Sleeps through the day, and at night turns its head after you, all the way round.</summary>
    public sealed class Owl : Bird
    {
        enum State { Sleep, Watch, Glide }

        readonly Vector3 _home;
        State _state;
        float _hoot = 8f, _call, _glance, _span = 30f, _awake, _wait;
        int _perch = -1, _hoots;
        Vector3 _look;
        Animal _mark;

        public Owl(Vector3 home, uint seed) : base("owl", "owl", seed, 1.15f)
        {
            _home = home;
            Feet.Agility = 2f;
            Wings.Cruise = 6.5f; Wings.Agility = 1.7f; Wings.Thrust = 6f; Wings.Approach = 4.5f;
        }

        public override float Importance => 1.3f;
        public override float Range => 95f;

        public override void Arrive()
        {
            Perches.Leave(ref _perch);
            _perch = Pick(0f);
            Vector3 at = _perch >= 0 ? Perches.At(_perch) : _home;
            Perches.Take(_perch);
            Set(at, Mathf.Atan2(Senses.At.x - at.x, Senses.At.z - at.z), _perch >= 0);
            _wait = _perch >= 0 ? 0f : 3f;      // the survey of the scene is still going on
            _state = Senses.Night > 0.4f ? State.Watch : State.Sleep;
            Fear = 0f; Since = 0f; _awake = 0f;
        }

        static readonly System.Func<Animal, bool> s_Mark = a => !(a is Bird) && a.Feet.Speed > 0.15f;

        // The old arch first, where everybody can see it, then trees that are not too tall.
        int Pick(float clear)
        {
            int p = Perches.Choose(_home, 14f, false, clear, ref Rng);
            return p >= 0 ? p : Perches.Choose(_home, 38f, null, clear, ref Rng);
        }

        void Leave()
        {
            int next = Pick(8f);
            if (next < 0) return;
            Perches.Leave(ref _perch);
            _perch = next;
            Perches.Take(next);
            Vector3 to = Perches.At(next) - Position; to.y = 0f;
            TakeOff(to.normalized, 1.4f);       // owls make no sound at all
            Wings.Land(Perches.At(next));
            _state = State.Glide; Since = 0f;
        }

        protected override void Think(float dt)
        {
            if (_wait > 0f && (_wait -= dt) <= 0f && !Senses.OnScreen(Position, 1f)) { Arrive(); return; }
            float d = Senses.Distance(Position);
            bool night = Senses.Night > 0.35f;
            if (_state == State.Watch || _awake > 0f) Notice("owl", 15f, dt);
            if (Frightened(Senses.Dread(Position, 1.6f, 4.5f), dt) && _state != State.Glide) { Leave(); return; }
            switch (_state)
            {
                case State.Sleep:
                    if (night) { _state = State.Watch; Since = 0f; Body.Shake(); break; }
                    // One look at whoever makes that noise.
                    if (d < 11f && Senses.Noise > 0.12f && _awake <= -6f) _awake = Rng.NextFloat(3f, 6f);
                    break;
                case State.Watch:
                    if (!night) { _state = State.Sleep; break; }
                    if (Since > _span) { Since = 0f; _span = Rng.NextFloat(35f, 80f); if (Senses.Rain < 0.5f) Leave(); break; }
                    _hoot -= dt;
                    if (_hoot > 0f) break;
                    _hoot = Rng.NextFloat(11f, 26f) / Senses.Lively;
                    _call = 1.6f; _hoots++;
                    Sfx.Play("owl", Rig.HeadAt, 0.8f, Pitch(0.04f), 90f);
                    break;
            }
        }

        protected override void Act(float dt)
        {
            _call -= dt; _glance -= dt; _awake -= dt;
            if (Flying)
            {
                Wings.Step(dt);
                if (Wings.Touched) { Alight(true); _state = State.Watch; Since = 0f; }
            }
            ref BirdPose p = ref Neutral();
            if (Flying)
            {
                p.Flap = Wings.Velocity.y > 0.6f || Since < 0.8f ? 0.75f : Mathf.Min(Wings.Work, 0.2f);
                LookAt(Wings.Goal, 0.6f);
                return;
            }
            bool open = _state == State.Watch || _awake > 0f;
            float d = Senses.Distance(Position);
            p.Sit = 0.35f;
            p.Sleep = open ? 0f : 1f;
            Rig.Eyes.Shut = !open;
            if (open)
            {
                if (_glance <= 0f)
                {
                    // Slow and exact: it looks at one thing for a long time.
                    _glance = Rng.NextFloat(1.6f, 4.5f);
                    bool you = Senses.There && d < 32f && Rng.NextFloat() < 0.8f;
                    // Something small on four legs down there? The head goes with it, the body does not.
                    _mark = !you || Rng.NextFloat() < 0.3f ? WildlifeSystem.Nearest<Animal>(Position, 28f, s_Mark) : null;
                    if (_mark != null) { you = false; _glance += 2.5f; }
                    _look = you ? Vector3.zero : Position + Somewhere() * 8f + Vector3.up * Rng.NextFloat(-3f, 1f);
                }
                if (_mark != null) { if (_mark.Present && _mark.Detail != Detail.Hidden) _look = _mark.Position + Vector3.up * 0.1f; else _mark = null; }
                Vector3 at = _look == Vector3.zero ? Senses.At + Vector3.up * 1.3f : _look;
                LookAt(at);
                // Head on one side: how far away are you exactly?
                p.HeadTilt = _look == Vector3.zero && d < 14f ? 0.45f * Mathf.Sin(Since * 0.7f) * Mathf.Clamp01(Mathf.Sin(Since * 0.23f) * 3f) : 0f;
                if (_call > 0f) { p.HeadLift = -0.3f; p.Call = 0.35f; }
            }
            Feet.Step(dt, false);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f;
            // Until the survey has found the arch it sits in some tree. Nobody saw that.
            if (_wait > 0f || _state == State.Glide || (_perch >= 0 && Perches.IsTree(_perch) && Rng.NextFloat() < 0.15f)) Arrive();
        }

        public override void Depart() => Perches.Leave(ref _perch);
    }
}
