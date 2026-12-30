using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Always hungry, always listening. Hops, nibbles, sits up to look around, and is gone in a blink.</summary>
    public sealed class Rabbit : Quadruped
    {
        enum State { Nibble, Hop, Upright, Wash, Freeze, Bolt, InBush, Play, Loaf }

        static readonly List<Rabbit> s_All = new List<Rabbit>();
        static float s_Thump;      // nobody thumps before that

        readonly Haunts _warren;
        State _state;
        float _span = 3f, _pause, _zig = 1f, _stay;
        int _hops;
        Vector3 _to, _danger;
        bool _bush, _snug;

        /// <summary>Safe in a bush.</summary>
        public bool Gone => _state == State.InBush || !Present;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Forget() { s_All.Clear(); s_Thump = 0f; }

        public static Rabbit Nearest(Vector3 at, float reach)
        {
            Rabbit best = null;
            reach *= reach;
            foreach (var r in s_All)
            {
                if (r.Gone || r.Detail == Detail.Hidden) continue;
                float d = (r.Position - at).sqrMagnitude;
                if (d < reach) { reach = d; best = r; }
            }
            return best;
        }

        public Rabbit(Haunts warren, uint seed, float scale) : base("rabbit", "rabbit", seed, scale)
        {
            _warren = warren;
            Feet.Radius = 0.14f; Feet.Agility = 9f;
            if (!Exists) return;
            warren.All.Add(this);
            s_All.Add(this);
        }

        public override float Range => 85f;

        public override void Arrive()
        {
            Habitat.TrySpot(_warren.Here, 2f, _warren.Reach, 0.3f, Domain.Land, ref Rng, out Vector3 at);
            Feet.Put(at, Rng.NextFloat(-3f, 3f));
            Show(true);
            Fear = 0f;
            Enter(State.Nibble);
        }

        void Show(bool on) { if (Rig.Bones.Skin != null) Rig.Bones.Skin.enabled = on; }

        void Enter(State s)
        {
            _state = s; Since = 0f;
            _span = s switch { State.Nibble => Rng.NextFloat(3f, 9f), State.Upright => Rng.NextFloat(2f, 4.5f), State.Wash => Rng.NextFloat(3f, 5f), State.Freeze => Rng.NextFloat(1.5f, 3.5f), State.Loaf => Rng.NextFloat(12f, 30f), _ => 8f };
        }

        /// <summary>Somebody is right behind it.</summary>
        public void Scare() { if (_state != State.InBush) Fear = 1.4f; }

        protected override void Think(float dt)
        {
            if (_state == State.InBush)
            {
                if (Since > _stay && Senses.Distance(Position) > 7f && Senses.DreadOfRunners(Position, 3f, 9f, out _) < 1f) ComeOut();
                return;
            }
            Notice("rabbit", 12f, dt, 1.2f); // nobody gets to look at one for long
            float dread = Senses.Dread(Position, 1.9f, 13f), dogs = Senses.DreadOfRunners(Position, 2.5f, 13f, out Vector3 dog);
            bool chased = dogs > dread;
            if (Frightened(Mathf.Max(dread, dogs), dt) && _state != State.Bolt)
            {
                _danger = chased ? dog : Senses.There ? Senses.At : Position + Somewhere();
                Bolt(true);
                return;
            }
            float worry = Mathf.Max(dread, dogs);
            switch (_state)
            {
                case State.Bolt: return;
                case State.Freeze:
                    if (worry > 0.5f) Since = Mathf.Min(Since, 1f);
                    if (Since > _span) Enter(Rng.NextFloat() < 0.5f ? State.Wash : State.Nibble);
                    return;
                case State.Play: return;
            }
            if (worry > 0.62f && Fear < 0.9f) { Enter(State.Freeze); if (Senses.Now > s_Thump) Thump(chased ? dog : Senses.At); return; }
            if (Since < _span) return;
            float r = Rng.NextFloat();
            if (Senses.Rain > 0.4f || Senses.Night > 0.75f || Senses.Lively < 0.45f && r < 0.4f)
            {
                // Bad weather and small hours are spent as a loaf of bread, best beside another loaf.
                if (_snug || !Snug()) { _snug = false; Enter(State.Loaf); }
            }
            else if (r < 0.14f) Enter(State.Upright);
            else if (r < 0.26f) Enter(State.Wash);
            else if (r < 0.34f && Senses.Lively > 0.5f) { _hops = Rng.NextInt(2, 6); Enter(State.Play); }
            else
            {
                // Someone who has sat still for long becomes part of the meadow, and the best clover is always there.
                bool curious = Senses.StillFor > 9f && Senses.Distance(Position) < 18f && Rng.NextFloat() < 0.6f;
                Vector3 centre = curious ? Senses.At : (Position - _warren.Here).sqrMagnitude > _warren.Reach * _warren.Reach ? _warren.Here : Position;
                if (Habitat.TryWalk(Position, centre, curious ? 2.1f : 0.8f, curious ? 3.5f : 4f, 0.2f, Domain.Land, ref Rng, out _to)) { _hops = Rng.NextInt(2, 9); Enter(State.Hop); }
                else Enter(State.Nibble);
            }
        }

        // The hind foot says: somebody is coming. Some sit up to see who, the shy ones are in the bush already.
        void Thump(Vector3 danger)
        {
            s_Thump = Senses.Now + 16f;
            Feet.Hop(Feet.Forward, 0.03f, 0.05f, 0.16f);
            Sfx.Play("foot_dirt", Position, 0.7f, 0.62f, 26f);
            if (Detail <= Detail.Near) Fx.Play(FxKind.Dust, Position - Feet.Forward * 0.12f, Vector3.up, 0.3f);
            foreach (var a in _warren.All)
            {
                var r = (Rabbit)a;
                if (r == this || !r.Present || (r.Position - Position).sqrMagnitude > 18f * 18f || r._state == State.Bolt || r._state == State.InBush || r.Feet.Leap >= 0f) continue;
                if (r.Nerve < 1f) { r.Enter(State.Upright); continue; }
                r._danger = danger;
                r.Bolt(false);
            }
        }

        // One hop to the side of a friend who already lies there, or under the edge of a bush when it rains.
        bool Snug()
        {
            Vector3 to = default;
            bool found = false;
            foreach (var a in _warren.All)
            {
                var r = (Rabbit)a;
                if (r == this || !r.Present || r._state != State.Loaf) continue;
                float far = (r.Position - Position).sqrMagnitude;
                if (far < 0.36f * 0.36f) return false;      // already there
                if (far > 12f * 12f) continue;
                to = r.Position + new Vector3(r.Feet.Forward.z, 0f, -r.Feet.Forward.x) * (Nerve < 1f ? 0.24f : -0.24f);
                found = true;
                break;
            }
            if (!found && Senses.Rain > 0.4f && Habitat.NearestBush(Position, Position + (Position - _warren.Here), 9f, out Vector3 bush))
            {
                Vector3 way = Position - bush; way.y = 0f;
                if (way.magnitude < 0.75f) return false;
                to = bush + way.normalized * 0.6f;
                found = true;
            }
            if (!found || !Habitat.Free(to.x, to.z, 0.1f, Domain.Land)) return false;
            _to = to; _hops = 30; _snug = true;
            Enter(State.Hop);
            return true;
        }

        void Bolt(bool first)
        {
            Vector3 away = Position - _danger; away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Somewhere();
            _bush = Habitat.NearestBush(Position, _danger, first ? 17f : 25f, out Vector3 bush);
            _to = _bush ? bush : Position + away * 16f;
            _zig = Rng.NextBool() ? 1f : -1f; _hops = 0; _pause = 0f;
            Enter(State.Bolt);
            if (!first) return;
            Body.Flinch(0.6f);
            Sfx.Play("rabbit", Rig.HeadAt, 0.5f, Pitch(), 22f);
            foreach (var a in _warren.All)
                if (a != this && (a.Position - Position).sqrMagnitude < 14f * 14f) ((Rabbit)a).Fear += 0.55f;
        }

        void ComeOut()
        {
            Show(true);
            Fear = 0.35f;
            Vector3 way = Senses.There ? Senses.At - Position : Somewhere();
            if (!Feet.Hop(way, 0.75f, 0.14f, 0.34f)) Feet.Hop(-way, 0.75f, 0.14f, 0.34f);
            Fx.Shake(Position, 0.7f);
            Enter(State.Freeze);
        }

        protected override void Act(float dt)
        {
            Feet.Push = Vector3.zero;
            _pause -= dt;
            bool grounded = Feet.Leap < 0f;
            ref QuadPose p = ref Neutral();
            float d = Senses.Distance(Position);
            switch (_state)
            {
                case State.Nibble:
                    // Nibble, nibble, one ear always up.
                    p.Graze = Mathf.Repeat(Since + Nerve * 5f, 3.1f) < 2.3f ? 1f : 0f;
                    if (p.Graze < 0.5f && d < 12f) LookAtPlayer(0.7f);
                    p.Ears = 0.25f;
                    break;
                case State.Hop:
                    p.Ears = 0.4f;
                    if (!grounded || _pause > 0f) break;
                    Vector3 way = _to - Position; way.y = 0f;
                    float left = way.magnitude;
                    if (_snug && left < 0.12f || !_snug && left < 0.3f || _hops-- <= 0 || !Feet.Hop(way, Mathf.Min(left, Rng.NextFloat(0.32f, 0.52f) * Scale), 0.09f, 0.27f)) { Enter(State.Nibble); break; }
                    _pause = 0.27f + (Rng.NextFloat() < 0.3f ? Rng.NextFloat(0.3f, 0.8f) : Rng.NextFloat(0.06f, 0.16f));
                    break;
                case State.Upright:
                    p.Rear = 1f; p.Ears = 1f; p.HeadLift = 0.3f;
                    if (d < 26f) LookAtPlayer(0.9f);
                    break;
                case State.Wash:
                    p.Sit = 1f; p.Rear = 0.35f; p.Paw = 0.75f + 0.25f * Mathf.Sin(Since * 17f); p.HeadLift = -0.35f + 0.12f * Mathf.Sin(Since * 8.5f);
                    p.HeadTilt = 0.25f * Mathf.Sin(Since * 4.2f); p.Ears = -0.3f;
                    break;
                case State.Freeze:
                    p.Ears = 1f; p.HeadLift = 0.65f; p.Crouch = 0.25f;
                    if (d < 40f) LookAtPlayer();
                    break;
                case State.Loaf:
                    p.Lie = 1f; p.Ears = -0.5f; p.HeadLift = -0.3f;
                    break;
                case State.Play:
                    // Binky: straight up, a twist in the air, for no reason but joy.
                    p.Ears = 0.2f; p.Lean = grounded ? 0f : 0.35f * _zig;
                    if (!grounded || _pause > 0f) break;
                    if (_hops-- <= 0) { Enter(State.Freeze); break; }
                    _zig = -_zig;
                    Feet.Hop(Somewhere(), Rng.NextFloat(0.3f, 0.9f), Rng.NextFloat(0.28f, 0.45f), 0.42f);
                    _pause = 0.42f + Rng.NextFloat(0.02f, 0.15f);
                    break;
                case State.Bolt:
                    p.Ears = -0.9f; p.Tail = 1f;
                    if (grounded && _pause <= 0f) NextBound();
                    break;
            }
            Rig.Eyes.Shut = _state == State.Loaf && d > 5f && Since > 4f;
            Feet.Step(dt, Detail == Detail.Full);
            if (!Feet.Landed) return;
            if (_state == State.InBush) return;
            Body.Land(Feet.Impact);
            if (_state == State.Bolt && Detail <= Detail.Near) Fx.Trample(Position, 0.25f, 0.35f);
        }

        void NextBound()
        {
            Vector3 way = _to - Position; way.y = 0f;
            float left = way.magnitude;
            if (_bush && left < 1.7f) { Dive(); return; }
            if (!_bush && left < 1.5f || Since > 9f)
            {
                if (Senses.Distance(Position) < 10f && Since < 14f) { _danger = Senses.At; Bolt(false); return; }
                Fear = 0.4f;
                Enter(State.Freeze);
                return;
            }
            // Zig, zag: two bounds this way, two that way, less the nearer the bush is.
            if (++_hops % 2 == 0) _zig = -_zig;
            float a = _zig * Mathf.Lerp(0.25f, 0.75f, left / 12f), s = Mathf.Sin(a), c = Mathf.Cos(a);
            way /= Mathf.Max(left, 0.01f);
            way = new Vector3(way.x * c + way.z * s, 0f, way.z * c - way.x * s);
            float length = Mathf.Min(Rng.NextFloat(1.15f, 1.5f) * Mathf.Sqrt(Scale), left);
            if (Feet.Hop(way, length, 0.17f, 0.235f)) return;
            _pause = 0.1f;
            _to = Position + Somewhere() * 8f;
            _bush = false;
        }

        void Dive()
        {
            float d = Senses.Distance(Position);
            Vector3 to = _to; to.y = Island.Height(to.x, to.z);
            Feet.Face(to);
            Feet.Jump(to, 0.26f, 0.26f);
            _state = State.InBush; Since = 0f; _stay = Rng.NextFloat(7f, 16f);
            _pause = 0.2f;
            Fx.Play(FxKind.Leaves, to + Vector3.up * 0.4f, Vector3.up, 0.6f);
            Fx.Shake(to, 1.3f);
            Sfx.Play("leaves_shake", to, 0.6f, Rng.NextFloat(1f, 1.2f), 25f);
        }

        protected override void Dress(float dt)
        {
            // The leaves close behind it.
            if (_state == State.InBush && Feet.Leap < 0f && Since > 0.3f) Show(false);
            base.Dress(dt);
        }

        protected override void Elsewhere(float dt)
        {
            Fear = 0f;
            float far = _warren.Reach + 12f;
            if ((Position - _warren.Here).sqrMagnitude > far * far) Arrive();       // fled a long way, home again while nobody looks
            else if (_state == State.InBush || _state == State.Bolt) { Show(true); Enter(State.Nibble); }
        }
    }
}
