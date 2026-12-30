using UnityEngine;

namespace Stillwind
{
    /// <summary>A handful of songbirds that do everything together: feed on the ground, fly up as one, sing from the trees.</summary>
    public sealed class Flutter : Haunts
    {
        /// <summary>Where they feed at the moment, and which song they know.</summary>
        public Vector3 Patch;
        public readonly string Song;
        public bool Up { get; private set; }
        float _since, _span = 20f, _sing = 3f;
        int _next;

        public Flutter(string song, uint seed) : base(seed, 14f) { Song = song; }

        public void Settle() { NewPatch(); }

        void NewPatch() { if (!Habitat.TrySpot(Here, 0f, Reach, 0.6f, Domain.Land, ref Rng, out Patch)) Patch = Here; }

        /// <summary>One flies, all fly.</summary>
        public void Burst(Songbird first, Vector3 from)
        {
            if (Up) return;
            Up = true; _since = 0f; _span = Rng.NextFloat(12f, 26f);
            Sfx.Play("wing_burst", first.Position, 0.7f, Rng.NextFloat(1.05f, 1.25f), 35f);
            foreach (var a in All) if (a.Present) ((Songbird)a).FlyUp(from, a == first ? 0f : Rng.NextFloat(0.02f, 0.3f));
        }

        public override void Step(float dt)
        {
            Vector3 before = Here;
            base.Step(dt);
            if ((before - Here).sqrMagnitude > 1f) { Up = false; _since = 0f; NewPatch(); foreach (var a in All) if (a.Present) a.Arrive(); return; }
            _since += dt;
            bool bad = Senses.Night > 0.45f || Senses.Rain > 0.35f;
            if (!Up)
            {
                // Sometimes they leave without any reason at all.
                if (bad || _since > _span * 3f) { if (All.Count > 0) foreach (var a in All) if (a.Present) { Burst((Songbird)a, a.Position); break; } }
            }
            else if (_since > _span && !bad)
            {
                NewPatch();
                bool quiet = !Senses.There || Vector3.Distance(Patch, Senses.At) > 10f || (Senses.StillFor > 5f && Vector3.Distance(Patch, Senses.At) > 3.5f);
                if (!quiet) _since = _span - 3f;
                else { Up = false; _since = 0f; foreach (var a in All) if (a.Present) ((Songbird)a).ComeDown(Rng.NextFloat(0f, 1.6f)); }
            }
            _sing -= dt;
            if (_sing > 0f || All.Count == 0) return;
            _sing = Rng.NextFloat(2.5f, 9f) / Senses.Lively;
            if (Senses.Night > 0.35f || Senses.Rain > 0.5f) return;
            var singer = (Songbird)All[_next++ % All.Count];
            if (singer.Present && singer.Detail != Detail.Hidden) singer.Sing();
        }
    }

    public sealed class Songbird : Bird
    {
        enum State { Feed, Rising, Perch, Coming }

        readonly Flutter _flutter;
        State _state = State.Feed;
        float _pause, _delay = -1f, _peck, _glance, _call, _preen;
        int _perch = -1;
        Vector3 _look, _from;

        public Songbird(Flutter flutter, uint seed) : base("songbird", "songbird", seed, 1f)
        {
            _flutter = flutter;
            Scale = Rng.NextFloat(0.94f, 1.1f);
            Feet.Radius = 0.06f; Feet.Agility = 12f;
            Wings.Cruise = 7.5f; Wings.Agility = 3.4f; Wings.Thrust = 14f; Wings.Approach = 2.6f;
            if (Exists) flutter.All.Add(this);
        }

        public override float Range => 75f;

        public override void Arrive()
        {
            Perches.Leave(ref _perch);
            _delay = -1f; Fear = 0f; Since = 0f;
            if (_flutter.Up || Senses.Night > 0.45f)
            {
                _perch = Perches.Choose(_flutter.Patch, 45f, true, 6f, ref Rng);
                if (_perch >= 0) { Perches.Take(_perch); Set(Perches.At(_perch), Rng.NextFloat(-3f, 3f), true); _state = State.Perch; return; }
            }
            Habitat.TrySpot(_flutter.Patch, 0.2f, 1.8f, 0.1f, Domain.Land, ref Rng, out Vector3 at);
            Set(at, Rng.NextFloat(-3f, 3f), false);
            _state = State.Feed;
        }

        public void FlyUp(Vector3 from, float delay) { _from = from; if (_state == State.Feed || _state == State.Coming) _delay = delay; }
        public override bool Pecking => _state == State.Feed && !Flying && _delay < 0f;
        public override void Alarm(Vector3 from) { if (Pecking) _flutter.Burst(this, from); }

        /// <summary>A tree was shaken. Those who sat in it look for another one.</summary>
        public void Shaken(Vector3 crown)
        {
            Vector3 off = Position - crown;
            if (_state != State.Perch || _delay >= 0f || off.y > 8f || off.y < -8f || off.x * off.x + off.z * off.z > 16f) return;
            _state = State.Feed;
            FlyUp(crown, Rng.NextFloat(0f, 0.25f));
        }

        public void ComeDown(float delay) { if (_state == State.Perch || _state == State.Rising) { _delay = delay; } }

        public void Sing()
        {
            _call = 0.9f;
            Sfx.Play(_flutter.Song, Rig.HeadAt, Flying ? 0.35f : 0.65f, Pitch(0.05f), 55f);
        }

        protected override void Think(float dt)
        {
            if (_state == State.Feed)
            {
                float dread = Mathf.Max(Senses.Dread(Position, 1.7f, 9f), Senses.DreadOfRunners(Position, 2f, 9f, out Vector3 runner));
                if (Frightened(dread, dt)) { _flutter.Burst(this, Senses.Dread(Position, 1.7f, 9f) >= dread ? Senses.At : runner); return; }
            }
            if (_state == State.Perch && Senses.Distance(Position) < 2.2f && _delay < 0f && Senses.Noise > 0.1f) { _state = State.Feed; FlyUp(Senses.At, 0f); }     // somebody climbed up here
        }

        void Leap()
        {
            _delay = -1f;
            if (_state == State.Feed || _state == State.Coming)
            {
                Perches.Leave(ref _perch);
                _perch = Perches.Choose(Position, 48f, true, 7f, ref Rng);
                Vector3 away = Position - _from; away.y = 0f;
                away = (away.sqrMagnitude > 0.01f ? away.normalized : Somewhere()) + Somewhere() * 0.5f;
                if (!Flying) TakeOff(away.normalized, 3.6f);
                if (_perch >= 0) { Perches.Take(_perch); Wings.Land(Perches.At(_perch)); }
                else Wings.Land(Ground(Position + away.normalized * 22f));
                _state = State.Rising;
            }
            else
            {
                if (Flying && Wings.Final) { _delay = 0.4f; return; }
                Perches.Leave(ref _perch);
                if (!Flying) TakeOff(Vector3.ClampMagnitude(_flutter.Patch - Position, 1f), 1.2f);
                Habitat.TrySpot(_flutter.Patch, 0.2f, 1.9f, 0.1f, Domain.Land, ref Rng, out Vector3 spot);
                Wings.Land(spot);
                _state = State.Coming;
            }
            if (Detail <= Detail.Near && Rng.NextFloat() < 0.5f) Sfx.Play("wing_flap", Position, 0.3f, Rng.NextFloat(1.3f, 1.6f), 18f);
            Since = 0f;
        }

        Vector3 Ground(Vector3 near)
            => Habitat.TrySpot(near, 0f, 6f, 0.2f, Domain.Land, ref Rng, out Vector3 at) ? at : _flutter.Patch;

        protected override void Act(float dt)
        {
            if (_delay >= 0f && (_delay -= dt) < 0f) Leap();
            _call -= dt; _pause -= dt; _peck -= dt; _glance -= dt;
            if (Flying)
            {
                Wings.Step(dt);
                if (Wings.Touched)
                {
                    bool tree = _state == State.Rising && _perch >= 0;
                    Alight(tree);
                    _state = tree ? State.Perch : State.Feed;
                    _pause = Rng.NextFloat(0.2f, 0.7f); Since = 0f;
                    Body.FlickTail(1.3f);
                }
            }
            ref BirdPose p = ref Neutral();
            p.Call = _call > 0f ? 0.55f + 0.45f * Mathf.Sin(_call * 41f) : 0f;
            if (Flying)
            {
                // Small birds fly in bows: a few beats, then a moment with folded wings.
                if (Wings.Work < 0.75f && !Wings.Landing) p.Flap = Mathf.Repeat(Since + Nerve, 0.9f) < 0.55f ? 1f : 0.1f;
                else p.Flap = Mathf.Max(0.55f, Wings.Work);
                return;
            }
            if (_glance <= 0f)
            {
                // Birds look in jerks. The danger is looked at most.
                _glance = Rng.NextFloat(0.25f, 1.3f);
                bool you = Senses.There && Senses.Distance(Position) < 16f && Rng.NextFloat() < 0.55f;
                _look = you ? Senses.At + Vector3.up * 1.2f : Position + Somewhere() * 3f + Vector3.up * Rng.NextFloat(-0.4f, 1.2f);
                p.HeadTilt = 0f;
            }
            LookAt(_look);
            p.HeadTilt = 0.35f * Mathf.Sin(_look.x * 9f);
            if (_call > 0f) { p.HeadLift = 1f; p.LookWeight = 0.3f; }
            if (_state == State.Perch)
            {
                bool asleep = Senses.Night > 0.6f, wet = Senses.Rain > 0.35f;
                p.Sit = asleep || wet ? 1f : 0.25f; p.Sleep = asleep ? 1f : 0f;
                if ((_preen -= dt) < -9f * Nerve) _preen = Rng.NextFloat(1.5f, 3f);
                p.Preen = _preen > 0f && !asleep && _call <= 0f ? 1f : 0f;
                if (_pause <= 0f) { _pause = Rng.NextFloat(1.5f, 5f); Feet.Face(Position + Somewhere()); Body.Bob(0.5f); }
                Rig.Eyes.Shut = asleep;
                Feet.Step(dt, false);
                return;
            }
            Rig.Eyes.Shut = false;
            p.Peck = _peck > 0f ? 1f : 0f;
            if (Feet.Leap < 0f && _pause <= 0f)
            {
                float r = Rng.NextFloat();
                if (r < 0.52f)
                {
                    Vector3 way = (Position - _flutter.Patch).sqrMagnitude > 5f ? _flutter.Patch - Position : Somewhere() + Feet.Forward * 0.7f;
                    way += Spread(this, _flutter.All, 0.35f) * 4f;
                    Feet.Hop(way, Rng.NextFloat(0.1f, 0.2f), 0.045f, 0.15f);
                    _pause = 0.15f + (Rng.NextFloat() < 0.6f ? 0.05f : Rng.NextFloat(0.2f, 0.8f));
                }
                else if (r < 0.9f) { _peck = 0.13f; _pause = Rng.NextFloat(0.26f, 0.5f); }
                else { _pause = Rng.NextFloat(0.5f, 1.5f); Body.FlickTail(1f); }
            }
            Feet.Step(dt, false);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f;
            if (Flying || _delay >= 0f || (_state == State.Perch) != _flutter.Up) Arrive();
        }

        public override void Depart() => Perches.Leave(ref _perch);
    }
}
