using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What the sheep of a flock have in common: where they graze and whose turn it is to say something.</summary>
    public sealed class Flock
    {
        public readonly List<Animal> All = new List<Animal>();
        public readonly Vector3 Home;
        public Vector3 Centre;
        public int Followers;
        /// <summary>At night and in the rain they lie down close together, under a tree if there is one.</summary>
        public bool Camping { get; private set; }
        Vector3 _camp;
        float _drift = 30f, _voice = 6f;
        Unity.Mathematics.Random _rng;

        public Flock(Vector3 home, uint seed) { Home = Centre = home; _rng = Unity.Mathematics.Random.CreateFromIndex(seed); }

        public void Step(float dt)
        {
            Followers = 0;
            foreach (var a in All) if (a.Present && ((Sheep)a).Following) Followers++;
            _drift -= dt;
            if (Senses.Night > (Camping ? 0.4f : 0.62f) || Senses.Rain > (Camping ? 0.15f : 0.4f))
            {
                if (!Camping)
                {
                    Camping = true;
                    _camp = Centre;
                    if (Senses.Rain > 0.3f && Habitat.NearestTree(Centre, 24f, 0.9f, out Vector3 dry) && SameSide(dry)) _camp = dry;
                }
            }
            else Camping = false;
            if (_drift <= 0f)
            {
                _drift = _rng.NextFloat(45f, 90f) / Senses.Lively;
                if (Senses.Night < 0.6f && Habitat.TryWalk(Home, Home, 2f, 24f, 1.5f, Domain.Land, ref _rng, out Vector3 spot))
                {
                    bool far = (spot - Centre).sqrMagnitude > 64f;
                    Centre = spot;
                    if (far && !Camping) March();
                }
            }
            _voice -= dt;
            if (_voice > 0f || All.Count == 0) return;
            _voice = _rng.NextFloat(7f, 22f) * Mathf.Lerp(1f, 3f, Senses.Night) / Senses.Lively;
            var speaker = (Sheep)All[_rng.NextInt(All.Count)];
            if (speaker.Present && speaker.Detail != Detail.Hidden) { speaker.Baa(); if (_rng.NextFloat() < 0.4f) _voice = _rng.NextFloat(0.7f, 1.6f); }   // somebody answers
        }

        /// <summary>Another journey begins.</summary>
        public void StartOver() { Centre = Home; _drift = 30f; Camping = false; }

        // Of the fence.
        bool SameSide(Vector3 to)
        {
            Vector3 way = to - Home; way.y = 0f;
            float far = way.magnitude;
            return far < 1f || Habitat.Room(Home, way / far, far, 0.4f, Domain.Land) > far - 0.8f;
        }

        // The grass is greener over there. The oldest goes first, the others one behind the other.
        void March()
        {
            Sheep ahead = null;
            foreach (var a in All)
            {
                var s = (Sheep)a;
                if (!s.Present || !s.Loose) continue;
                s.Join(ahead);
                ahead = s;
            }
        }

        /// <summary>A place of its own in the heap for everybody.</summary>
        public Vector3 Slot(Sheep who)
        {
            int n = Mathf.Max(All.Count, 1);
            for (int k = Mathf.Max(All.IndexOf(who), 0); k < n * 4; k += n)
            {
                float r = 0.8f * Mathf.Sqrt(k), a = k * 2.4f;
                Vector3 at = new Vector3(_camp.x + Mathf.Sin(a) * r, 0f, _camp.z + Mathf.Cos(a) * r);
                if (!Habitat.Free(at.x, at.z, 0.4f, Domain.Land)) continue;
                at.y = Island.Height(at.x, at.z);
                return at;
            }
            return _camp;
        }

        /// <summary>One bolts, all feel it.</summary>
        public void Alarm(Sheep from) { foreach (var a in All) if (a != from) ((Sheep)a).Worry(0.55f); }
    }

    /// <summary>Slow, woolly and sociable. Grazes, drifts with the flock, follows calm people and trots off from loud ones.</summary>
    public sealed class Sheep : Companionable
    {
        enum State { Graze, Walk, Look, Follow, Trot, Rest, Play, File, Gather, Snuggle }

        readonly Flock _flock;
        readonly Sheep _mother;
        State _state;
        float _span = 5f, _bored, _headUp, _fence;
        bool _wet, _led, _called;
        int _leaps;
        Sheep _ahead;
        Vector3 _danger;

        bool Lamb => _mother != null;
        public bool Following => _state == State.Follow;
        /// <summary>On its feet and with nothing better to do.</summary>
        public bool Loose => _state == State.Graze || _state == State.Walk || _state == State.Look || _state == State.File;

        public Sheep(Flock flock, uint seed, float scale, Sheep mother = null) : base("sheep", "sheep", seed, scale)
        {
            _flock = flock;
            _mother = mother;
            if (!Exists) return;
            flock.All.Add(this);
            Feet.Radius = 0.42f * scale; Feet.Accel = 3.5f; Feet.Brake = 5f; Feet.Agility = Lamb ? 4.5f : 2.4f;
        }

        public override string FriendlyPrompt => Lamb ? "Pet the lamb" : "Pet the sheep";
        public override float ArmReach => 2f;

        public override void Arrive()
        {
            // Inside the fence, if there is one around the middle of the pasture.
            if (!Habitat.TryWalk(_flock.Home, _mother != null ? _mother.Position : _flock.Centre, 1.2f, _mother != null ? 3f : 9f, 0.5f, Domain.Land, ref Rng, out Vector3 at)) at = _flock.Home;
            if (_flock.Camping) at = _flock.Slot(this);
            Feet.Put(at, Rng.NextFloat(-3f, 3f));
            Enter(_flock.Camping || Senses.Night > 0.5f ? State.Rest : State.Graze);
        }

        void Enter(State s) { _state = s; Since = 0f; _span = s == State.Look ? Rng.NextFloat(1.5f, 4f) : Rng.NextFloat(5f, 14f); }

        /// <summary>The flock moves on. Behind the one in front, or first if there is none.</summary>
        public void Join(Sheep ahead)
        {
            _ahead = ahead; _led = false;
            Feet.Halt();
            Enter(State.File);
            if (ahead == null) Baa();
        }

        public void Worry(float fear) => Fear = Mathf.Max(Fear, fear * Nerve);
        public override void StartOver() { base.StartOver(); _bored = _fence = 0f; }
        public void Baa() => Sfx.Play("sheep", Rig.HeadAt, 0.75f, Pitch(), 45f);

        protected override void OnPetted()
        {
            Baa();
            Progress.Discover("sheep");
        }

        protected override void Delight(ref QuadPose p) { p.Wag = 0.7f; p.WagRate = 5f; }

        protected override void Think(float dt)
        {
            if (Petting) return;
            float d = Senses.Distance(Position);
            // Walking up to a sheep is fine, running at it is not.
            float dread = Senses.Dread(Position, 0.7f, 8f), dogs = Senses.DreadOfRunners(Position, 0.9f, 9f, out Vector3 runner);
            if (Frightened(Mathf.Max(dread, dogs), dt) && _state != State.Trot)
            {
                if (_state != State.Rest || Fear > 1.1f) _flock.Alarm(this);
                Body.Flinch(0.7f);
                Enter(State.Trot);
                bool dog = dogs > dread;
                _danger = dog ? runner : Senses.At;
                Vector3 way = ((dog ? AwayFrom(runner, 0.5f) : AwayFromPlayer(0.35f)) + (_flock.Centre - Position).normalized * 0.3f).normalized;
                Feet.GoTo(Habitat.Escape(Position, way, Rng.NextFloat(12f, 18f), 0.5f, Domain.Land, ref Rng), Rng.NextFloat(3f, 4.2f), 1f);
                return;
            }

            _bored -= dt; _fence -= dt;
            bool treat = Food.InHand && d < 20f && _fence <= 0f, company = Senses.There && Senses.Noise < 0.6f && d < 7f && _bored <= 0f && _fence <= 0f;
            switch (_state)
            {
                case State.Graze:
                    if (treat || (company && _flock.Followers < 3 && Chance(0.25f, dt))) { Enter(State.Follow); if (Rng.NextFloat() < 0.5f) Baa(); break; }
                    if (Camp()) break;
                    if (Chance(0.012f / Senses.Lively, dt) && d > 6f) { Enter(State.Rest); break; }
                    // Somebody who has sat down for good is warm, and does not walk away in the middle of a dream.
                    if (Lamb && Senses.Resting && Senses.StillFor > 8f && d < 13f && Chance(0.12f, dt) && Beside(0.95f, out Vector3 seat)) { Feet.GoTo(seat, 0.9f, 0.2f); Enter(State.Snuggle); break; }
                    if (Lamb && Senses.Lively > 0.45f && Senses.Rain < 0.3f && Chance(0.05f, dt)) { Enter(State.Play); _leaps = Rng.NextInt(3, 7); break; }
                    if (Since > _span) Stroll();
                    break;
                case State.Walk:
                    if (!Feet.Going || Feet.Stuck) { Feet.Halt(); Enter(State.Graze); }
                    break;
                case State.Look:
                    if (Since > _span) Enter(State.Graze);
                    break;
                case State.File: InFile(); break;
                case State.Gather:
                    if (Feet.Going && !Feet.Stuck && Since < 45f) break;
                    Feet.Halt(); Enter(State.Rest);
                    break;
                case State.Snuggle:
                    if (Senses.Speed > 0.6f || !Senses.Resting && Senses.StillFor < 1f || d > 4f && Since > 12f) { Feet.Halt(); Enter(State.Look); break; }
                    if (Feet.Stuck) Feet.Halt();
                    break;
                case State.Follow:
                    if (d > 24f || (!treat && Since > _span + 14f)) { _bored = 30f; Feet.Halt(); Enter(State.Graze); break; }
                    if (Feet.Stuck) { _fence = Rng.NextFloat(6f, 12f); Feet.Halt(); Feet.Face(Senses.At); if (treat) Baa(); Enter(State.Look); break; }     // a fence is a fence
                    float keep = treat ? 1.5f : 2.4f;
                    if (d > keep + 0.8f) Feet.GoTo(Senses.At, Mathf.Clamp((d - keep) * 0.55f, 0.55f, treat ? 2.6f : 1.8f), keep);
                    break;
                case State.Trot:
                    if (Feet.Stuck || !Feet.Going || Since > 6f)
                    {
                        // Stop, turn round and see what that was.
                        Feet.Halt(); Feet.Face(_danger); Fear = 0.45f; Enter(State.Look);
                    }
                    break;
                case State.Rest:
                    if (!_flock.Camping) _called = false;
                    else if (!_called && Since > 6f * Nerve && (_flock.Slot(this) - Position).sqrMagnitude > 9f && Camp()) break;       // the others lie over there
                    if (!_flock.Camping && Senses.Night < 0.4f && Since > 25f && Chance(0.06f * Senses.Lively, dt)) Enter(State.Look);
                    break;
                case State.Play:
                    if (_leaps <= 0) Enter(State.Graze);
                    break;
            }
        }

        // Everybody to the heap.
        bool Camp()
        {
            if (!_flock.Camping) { _called = false; return false; }
            _called = true;
            Vector3 slot = _flock.Slot(this);
            float far = Vector3.Distance(slot, Position);
            if (far < 0.6f || far > 60f) { Enter(State.Rest); return true; }
            Feet.GoTo(slot, Mathf.Clamp(far * 0.15f, 0.65f, Senses.Rain > 0.4f ? 1.8f : 1.1f), 0.25f);
            Enter(State.Gather);
            return true;
        }

        void InFile()
        {
            if (Since > 75f || _flock.Camping) { Feet.Halt(); Enter(State.Graze); return; }
            if (_ahead == null)
            {
                if (!_led) { _led = true; Feet.GoTo(_flock.Centre, 0.8f, 1.2f); return; }
                if (!Feet.Going || Feet.Stuck) { Feet.Halt(); Enter(State.Graze); }
                return;
            }
            Vector3 gap = _ahead.Position - _ahead.Feet.Forward * (0.72f * (Scale + _ahead.Scale)) - Position; gap.y = 0f;
            float far = gap.magnitude;
            if (Feet.Stuck && Since > 5f || _ahead._state != State.File && far < 3f) { Feet.Halt(); Enter(State.Graze); return; }
            if (far > 0.3f) Feet.GoTo(Position + gap, Mathf.Clamp(_ahead.Feet.Speed + (far - 0.3f) * 0.4f, 0.35f, 1.6f), 0.2f);
        }

        void Stroll()
        {
            Vector3 centre = Lamb && _mother.Present ? _mother.Position : _flock.Centre;
            if (Rng.NextFloat() < 0.3f && Lamb == false) { Enter(State.Look); Feet.Face(Position + Somewhere() * 3f); return; }
            if (!Habitat.TryWalk(Position, centre, 0.8f, Lamb ? 2.4f : 8f, 0.5f, Domain.Land, ref Rng, out Vector3 to)) return;
            Enter(State.Walk);
            Feet.GoTo(to, Rng.NextFloat(0.5f, 0.85f), 0.4f);
        }

        protected override void Act(float dt)
        {
            bool close = _state == State.Gather || _state == State.File || _state == State.Snuggle;
            Feet.Push = Spread(this, _flock.All, (close ? 0.7f : 1.25f) * Scale) * 1.6f + (_state == State.Snuggle ? Vector3.zero : MakeWay(0.75f * Scale));
            if (Petting) { if (!EnjoyPetting(dt)) { Enter(State.Follow); _bored = 0f; } Feet.Step(dt, false); return; }
            ref QuadPose p = ref Neutral();
            bool asleep = false;
            if (_state == State.Rest) Feet.Push = Vector3.zero;     // lying sheep are rocks, walk around them
            bool near = Senses.There && Senses.Distance(Position) < 9f;
            switch (_state)
            {
                case State.Graze:
                    // Chew, chew, look up, chew.
                    _headUp -= dt;
                    bool up = _headUp > 0f;
                    if (_headUp < -Mathf.Lerp(4f, 9f, Nerve - 0.75f)) _headUp = Rng.NextFloat(0.8f, 2.2f);
                    p.Graze = up || Feet.Speed > 0.15f ? 0f : 1f;
                    if (up && near) LookAtPlayer(0.8f);
                    break;
                case State.Look:
                    p.HeadLift = 0.4f; p.Ears = 0.6f;
                    if (Fear > 0.2f && (_danger - Senses.At).sqrMagnitude > 9f) LookAt(_danger + Vector3.up * 0.4f);
                    else if (near || Fear > 0.2f) LookAtPlayer();
                    break;
                case State.Follow:
                    p.Ears = 0.7f; p.HeadLift = Food.InHand ? 0.5f : 0.2f;
                    LookAtPlayer(0.9f);
                    if (!Feet.Going) Feet.Face(Senses.At);
                    if (Food.InHand && Senses.Distance(Position) < 2f) { p.HeadLift = 0.3f + 0.3f * Mathf.Sin(Since * 4f); p.Wag = 0.6f; p.WagRate = 5f; }
                    break;
                case State.File:
                    p.HeadLift = -0.15f; p.Ears = 0.1f;
                    if (_ahead != null) LookAt(_ahead.Position + Vector3.up * (0.6f * _ahead.Scale), 0.6f);
                    break;
                case State.Snuggle:
                    if (Feet.Going) { LookAtPlayer(0.8f); break; }
                    p.Lie = 1f; p.HeadLift = Since > 9f ? -1f : 0f; p.Ears = -0.2f;
                    if (Since < 9f) LookAtPlayer(0.8f);
                    asleep = Since > 11f;
                    break;
                case State.Trot:
                    p.Ears = -0.5f; p.HeadLift = 0.5f; p.Panting = 0.6f;
                    break;
                case State.Rest:
                    p.Lie = 1f;
                    float doze = Mathf.Clamp01(Senses.Night * 1.4f + (1f - Senses.Lively) * 0.4f);
                    p.HeadLift = near ? 0f : -doze;
                    Rig.Eyes.Shut = !near && doze > 0.5f && Since > 3f;
                    if (near) LookAtPlayer(0.7f);
                    break;
                case State.Play:
                    // Lambs hop straight up and sideways, for joy.
                    p.Tail = 0.8f;
                    if (Feet.Leap < 0f && Since > 0.12f)
                    {
                        Vector3 way = _mother.Position - Position; way.y = 0f;
                        way = way.magnitude > 3.5f ? way.normalized : Somewhere();
                        Since = 0f; _leaps--;
                        if (!Feet.Hop(way, Rng.NextFloat(0.5f, 1.3f), Rng.NextFloat(0.22f, 0.42f), Rng.NextFloat(0.34f, 0.44f))) _leaps = 0;
                        if (Rng.NextFloat() < 0.25f) Baa();
                    }
                    break;
            }
            if (_state != State.Rest) Rig.Eyes.Shut = asleep;
            if (_state != State.Trot) p.Panting = Mathf.MoveTowards(p.Panting, 0f, dt * 0.15f);
            // After the rain, shake the wool out.
            if (Senses.Rain > 0.4f) _wet = true;
            else if (_wet && Senses.Rain < 0.08f && Chance(0.3f, dt)) { _wet = false; Body.Shake(); Sfx.Play("fur_shake", Rig.ChestAt, 0.5f, 0.88f, 22f); Fx.Play(FxKind.Splash, Rig.ChestAt, Vector3.up, 0.35f); }
            Feet.Step(dt, Detail <= Detail.Near);
            if (Feet.Landed) Body.Land(Feet.Impact);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f; StopPetting();
            if (_state == State.Follow || _state == State.Trot || _state == State.File || _state == State.Gather || _state == State.Snuggle || (Position - _flock.Centre).sqrMagnitude > 400f) Arrive();
            else if (_flock.Camping && _state != State.Rest) Arrive();
            else if (!_flock.Camping && Senses.Night < 0.4f && _state == State.Rest) Enter(State.Graze);
        }
    }
}
