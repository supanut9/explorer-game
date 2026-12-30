using UnityEngine;

namespace Stillwind
{
    /// <summary>The fox as a companion: keeps you company without ever standing in your way, has its own ideas, and knows
    /// where something is still asleep.</summary>
    public sealed partial class Fox
    {
        static readonly (Landmark, string)[] s_Landmarks =
        {
            (Landmark.Windmill, "windmill"), (Landmark.Stones, "stones"), (Landmark.Sluice, "sluice"),
            (Landmark.GiantTree, "giant_tree"), (Landmark.Lighthouse, "lighthouse"), (Landmark.SummitBell, "summit")
        };

        float _side = 1f, _idea = 8f, _point = 30f, _lost, _glance, _nap, _thirst = 60f, _owes;
        bool _bush, _sniffed;
        int _hops, _thanks;
        readonly Mouth _mouth;
        Vector3 _thing, _look, _seat;

        /// <summary>Out of sight and too far away: comes running from somewhere close by.</summary>
        void CatchUp()
        {
            if (!Senses.There || Senses.Airborne || (Senses.Held && Senses.Speed > 1.5f)) return;
            for (int i = 0; i < 6; i++)
            {
                if (!Habitat.TrySpot(Senses.At, 7f + i, 13f + i * 2f, 0.3f, Senses.Swimming ? Domain.LandAndWater : Domain.Land, ref Rng, out Vector3 at)) continue;
                if (Senses.OnScreen(at, 1.2f) || Mathf.Abs(at.y - Senses.At.y) > 6f) continue;
                Vector3 look = Senses.At - at;
                Feet.Put(at, Mathf.Atan2(look.x, look.z));
                _gone = false; _lost = 0f; Fear = 0f; _drop = _wave = 0f;
                _mouth.Empty();
                Enter(State.Follow);
                return;
            }
        }

        void Keep(float dt, float d)
        {
            Progress.Discover("fox"); // it may have made friends during a film, when nothing is written down
            _idea -= dt; _point -= dt; _thirst -= dt; _owes -= dt;
            Fear = 0f;
            Senses.Heard(Position, ref HeardFrights, out _);

            // Never lost. Far away and unseen it takes a short cut nobody knows.
            bool unseen = !Senses.OnScreen(Position, 1f) || d > 85f;
            _lost = d > 30f && unseen || d > 13f && Feet.Stuck && unseen ? _lost + dt : 0f;
            if (_lost > 0.7f) { CatchUp(); if (_lost <= 0f) return; }
            if (Feet.Stuck && Feet.Going && Feet.Vault(Feet.Target - Position)) return;

            bool quick = d > 16f && _state != State.Follow && _state != State.Ahead && _state != State.Wait && _state != State.Joy && _state != State.Gift;
            if (quick) { Feet.Halt(); Enter(State.Follow); }
            switch (_state)
            {
                case State.Follow:
                    if (Senses.StillFor > 1.5f && d < 5f && !Senses.Swimming) { SitDown(); break; }
                    if (_idea <= 0f && Senses.Speed > 0.5f && d < 7f && !Senses.Swimming && !Senses.Airborne) { HaveIdea(); if (_state != State.Follow) break; }
                    if (Chance(0.05f, dt)) _side = -_side;
                    Accompany(_side * (Senses.Swimming ? 1.5f : 1.9f), Senses.Speed > 3.5f ? 1.2f : -0.6f, 8.6f);
                    break;
                case State.Ahead:
                    if (Feet.Stuck || Since > _span) { Feet.Halt(); Enter(State.Follow); }
                    else if (!Feet.Going) { Enter(State.Wait); if (Rng.NextFloat() < 0.6f) Yip(0.5f); }
                    break;
                case State.Wait:
                    // Waits until you have come up, or have gone another way.
                    if (Since > 1.2f && d < 2.6f || d > 22f || Since > _span) { _idea = Rng.NextFloat(5f, 14f); Enter(State.Follow); }
                    break;
                case State.Nose:
                    if (Feet.Stuck || Since > _span + 6f || Senses.Speed > 4f && d > 9f) { Feet.Halt(); Enter(State.Follow); break; }
                    if (Feet.Going) break;
                    if (!_sniffed) { _sniffed = true; Since = 0f; _span = Rng.NextFloat(1.8f, 3.4f); break; }
                    if (Since < _span) break;
                    _idea = Rng.NextFloat(8f, 20f);
                    // Something moved in there!
                    Vector3 in_ = _thing - Position; in_.y = 0f;
                    if (_bush && (_thanks > 0 || Rng.NextFloat() < 0.65f) && Mathf.Abs(Feet.AngleTo(_thing)) < 0.7f && Feet.Hop(in_, Mathf.Clamp(in_.magnitude * 0.7f, 0.9f, 1.7f), 0.75f, 0.62f)) Enter(State.Pounce);
                    else Enter(State.Follow);
                    break;
                case State.Pounce:
                    if (Since < 2.3f) break;
                    if (_thanks <= 0 || Senses.Swimming) { Enter(State.Follow); break; }
                    // It has not come out of that bush with empty teeth. For you.
                    _thanks--;
                    Enter(State.Gift);
                    _mouth.Take(Food.Kind.Apple);
                    _hops = 0;
                    break;
                case State.Gift:
                    if (_hops == 0)
                    {
                        if (Since > 25f || d > 40f) { Feet.Halt(); Enter(State.Follow); break; }
                        if (d > 1.7f && !Feet.Stuck) { Feet.GoTo(Senses.At, Mathf.Clamp(d * 0.9f, 1.2f, 6f), 1.3f); break; }
                        Feet.Halt(); _hops = 1; Since = 0f;
                    }
                    else if (_hops == 1) { if (Since > 0.7f) { _hops = 2; _mouth.Drop(Feet.Forward * 0.5f); Yip(0.4f); } }
                    else if (Since > 4f) { _idea = Rng.NextFloat(10f, 18f); Enter(State.Follow); }
                    break;
                case State.Drink:
                    if (d > 15f || Senses.Speed > 3.5f || Since > 16f || !Feet.Going && Since > _nap + 6f) { Feet.Halt(); Enter(State.Follow); break; }
                    if (Feet.Going && !Feet.Stuck) _nap = Since; else if (Feet.Going) Feet.Halt();
                    break;
                case State.Beside:
                case State.Fire:
                    if (Senses.Speed > 0.7f && Senses.StillFor <= 0f || d > 6.5f || Senses.Swimming) { Feet.Halt(); Enter(State.Follow); break; }
                    if (Feet.Stuck) Feet.Halt();        // near enough
                    if (_state == State.Beside && Since > 5f && _point <= 0f && _nap < 0.5f) Show();
                    else if (_state == State.Beside && Since > 2f && FindFire(out Vector3 warm)) { _seat = warm; Feet.GoTo(warm, 0.9f, 0.2f); Enter(State.Fire); }
                    break;
                case State.Point:
                    if (Since > _span || d > 9f) { _point = Rng.NextFloat(70f, 130f); Enter(State.Follow); }
                    break;
                case State.Friends:
                    if (Since > _span) { _idea = Rng.NextFloat(6f, 12f); _point = 25f; Enter(State.Follow); }
                    break;
                case State.Joy:
                    if (Since > _span) Enter(State.Follow);
                    break;
                default: Enter(State.Follow); break;
            }
        }

        void SitDown()
        {
            _nap = 0f; _glance = 0f;
            Vector3 way = new Vector3(Senses.Forward.x, 0f, Senses.Forward.z).normalized, right = new Vector3(way.z, 0f, -way.x);
            // Next to you, on the side where there is room.
            for (int i = 0; i < 4; i++)
            {
                float s = (i & 1) == 0 ? _side : -_side;
                _seat = Senses.At + right * (s * (i < 2 ? 0.95f : 0.7f)) + way * (i < 2 ? (Senses.Held ? 0.35f : 0.1f) : 1f);
                Vector3 to = _seat - Senses.At;
                if (!Habitat.Free(_seat.x, _seat.z, 0.22f, Domain.Land) || Habitat.Wall(Senses.At + Vector3.up * 0.35f, to.normalized, to.magnitude + 0.2f, out _)) continue;
                _side = s;
                break;
            }
            Feet.GoTo(_seat, Mathf.Clamp(Senses.Distance(Position) * 0.6f, 0.8f, 2.4f), 0.22f);
            if (_point <= 0f && Rng.NextFloat() < 0.5f) _point = Rng.NextFloat(3f, 8f);
            Enter(State.Beside);
        }

        // ---------------------------------------------------------------- ideas

        void HaveIdea()
        {
            _idea = Rng.NextFloat(6f, 14f);
            if (_thanks > 0 && Curious(true)) return;
            if (_thirst <= 0f)
            {
                _thirst = 25f;
                if (Senses.Speed < 3f && Habitat.TryDrink(Position, 11f, 0.2f, ref Rng, out Vector3 edge)) { _thirst = Rng.NextFloat(150f, 300f); _nap = 0f; Enter(State.Drink); Feet.GoTo(edge, 2.6f, 0.26f); return; }
            }
            if (_point <= 0f && Rng.NextFloat() < 0.35f) { Show(); return; }
            if (Rng.NextFloat() < 0.5f && Curious()) return;
            // Runs ahead, a little toward the place that is still asleep.
            Vector3 way = new Vector3(Senses.Velocity.x, 0f, Senses.Velocity.z).normalized;
            if (Sleeping(out Vector3 there))
            {
                Vector3 to = there - Senses.At; to.y = 0f; to.Normalize();
                if (Vector3.Dot(way, to) > 0.25f) way = (way + to * 0.6f).normalized;
            }
            float pace = Mathf.Clamp(Senses.Speed * 1.25f + 3.2f, 4.2f, 9.4f);
            Vector3 goal = Position + way * (9f + Senses.Speed * 2.6f);
            if (!Habitat.TryWalk(Position, goal, 0f, 3f, 0.4f, Domain.Land, ref Rng, out goal) || Mathf.Abs(goal.y - Position.y) > 5f) return;
            Feet.GoTo(goal, pace, 0.6f);
            Enter(State.Ahead);
        }

        // Something to put the nose into: a thing you could use, or a bush.
        bool Curious(bool bushes = false)
        {
            float best = 12f * 12f;
            Interactable found = null;
            if (!bushes) foreach (var i in Interactable.All)
            {
                if (i == null || i is PetSpot || !i.Available) continue;
                Vector3 f = i.Focus;
                float d = (f - Position).sqrMagnitude;
                if (d > best || d < 2f || Mathf.Abs(f.y - Position.y) > 1.6f) continue;
                best = d; found = i;
            }
            _bush = found == null;
            if (found != null) _thing = found.Focus;
            else if (Habitat.NearestBush(Position + Somewhere() * 3f, Senses.At, 10f, out Vector3 bush)) _thing = bush;
            else return false;
            Vector3 way = Position - _thing; way.y = 0f;
            Vector3 stand = _thing + way.normalized * (_bush ? 1.5f : 0.75f);
            if (!Habitat.Free(stand.x, stand.z, 0.2f, Domain.Land)) return false;
            Feet.GoTo(stand, 3.2f, 0.25f);
            _sniffed = false;
            Enter(State.Nose);
            return true;
        }

        static bool Sleeping(out Vector3 at)
        {
            at = default;
            float best = float.MaxValue;
            foreach (var (mark, place) in s_Landmarks)
            {
                if (Progress.IsAwake(mark) || !Island.HasPlace(place)) continue;
                Vector3 p = Island.Place(place);
                float d = Senses.Distance(p);
                if (d < best && d > 24f) { best = d; at = p; }
            }
            return best < float.MaxValue;
        }

        // Nose toward the nearest place that still sleeps.
        void Show()
        {
            if (!Sleeping(out _thing)) { _point = 120f; return; }
            Feet.Halt();
            _hops = 0;
            Enter(State.Point);
        }

        static bool FindFire(out Vector3 seat)
        {
            seat = default;
            foreach (var i in Interactable.All)
            {
                if (!(i is Campfire fire) || !fire.Burning) continue;
                Vector3 at = fire.transform.position, to = Senses.At - at; to.y = 0f;
                if (to.sqrMagnitude > 7f * 7f || Mathf.Abs(Senses.At.y - at.y) > 2f) continue;
                // Close to the warmth, a little beside you.
                float a = Mathf.Atan2(to.x, to.z);
                for (int k = 1; k < 7; k++)
                {
                    float b = a + (k + 1) / 2 * ((k & 1) == 0 ? 0.6f : -0.6f);
                    seat = at + new Vector3(Mathf.Sin(b), 0f, Mathf.Cos(b)) * 1.45f;
                    if (Habitat.Free(seat.x, seat.z, 0.2f, Domain.Land) && !Habitat.Wall(at + Vector3.up * 0.7f, (seat - at).normalized, 1.9f, out _)) { seat.y = Island.Height(seat.x, seat.z); return true; }
                }
            }
            return false;
        }

        /// <summary>Something wonderful has happened.</summary>
        public void Rejoice()
        {
            if (!_friend || Detail == Detail.Hidden || Petting) return;
            Feet.Halt(); _hops = 4;
            Enter(State.Joy);
        }

        protected override void OnPetted()
        {
            _idea = Mathf.Max(_idea, 8f);
            bool fed = Food.InHand && Food.Consume();
            // Every now and then it feels that it ought to give something back.
            if (_owes <= 0f && (fed || Rng.NextFloat() < 0.4f)) { _thanks = 1; _owes = 150f; }
            if (Rng.NextFloat() < 0.6f) Yip(0.4f);
        }

        protected override void Delight(ref QuadPose p) { p.Wag = 0.8f; p.WagRate = 2.2f; p.Sit = _state == State.Beside ? 1f : 0f; }

        // ---------------------------------------------------------------- how it looks

        void Companion(ref QuadPose p, float dt, float d, ref bool shut)
        {
            _glance -= dt;
            switch (_state)
            {
                case State.Follow:
                    p.Tail = 0.25f; p.Ears = 0.3f; p.Wag = 0.2f; p.WagRate = 1.2f;
                    float beat = Mathf.Repeat(Since, 6f);
                    if (beat < 1.5f) LookAtPlayer(0.9f);        // still there? good
                    else if (beat > 3.5f && beat < 4.6f) LookAt(Position + Feet.Forward * 5f + Vector3.up * 0.4f, 0.8f);
                    break;
                case State.Ahead:
                    p.Tail = 0.5f; p.Ears = 0.6f;
                    break;
                case State.Wait:
                    // Looks back over the shoulder first, then turns round and sits.
                    p.Ears = 0.9f; p.HeadLift = 0.6f; p.Wag = 0.4f; p.WagRate = 1.6f;
                    LookAtPlayer();
                    if (Since > 1.1f) Feet.Face(Senses.At);
                    p.Sit = Since > 2.2f ? 1f : 0f;
                    p.HeadTilt = Since > 3.5f && Since < 5f ? 0.32f * _side : 0f;
                    break;
                case State.Nose:
                    p.Ears = 0.9f; p.Tail = 0.3f;
                    LookAt(_thing);
                    if (Feet.Going) break;
                    Feet.Face(_thing);
                    if (_bush && Since > _span - 0.9f) { p.Crouch = 1f; p.HeadTilt = 0.35f * Mathf.Sin(Since * 5f); p.Wag = 0.4f; p.WagRate = 3f; }
                    else { p.HeadLift = -0.3f + 0.12f * Mathf.Sin(Since * 10f); p.Graze = _thing.y - Position.y < 0.5f ? 0.8f : 0f; }
                    break;
                case State.Pounce:
                    // Up high, nose first, and a surprised face afterwards.
                    p.Tail = Feet.Leap >= 0f ? 0.9f : 0.3f;
                    if (Feet.Leap < 0f && Since < 1.3f) { p.Graze = 1f; p.Bow = 0.3f; }
                    else if (Since >= 1.3f) { p.HeadLift = 0.7f; p.Ears = 1f; LookAtPlayer(); p.HeadTilt = 0.3f; }
                    if (Feet.Leap > 0.93f && _sniffed) { _sniffed = false; Fx.Play(FxKind.Leaves, Position + Feet.Forward * 0.4f, Vector3.up, 0.6f); Fx.Shake(_thing, 1.2f); Sfx.Play("leaves_shake", Position, 0.5f, 1.15f, 20f); }
                    break;
                case State.Beside:
                    _nap = Senses.StillFor > (Senses.Night > 0.5f ? 12f : 26f) && _point > 5f ? 1f : 0f;
                    if (Feet.Going) { LookAtPlayer(0.6f); break; }
                    p.Sit = 1f; p.Lie = _nap; p.Curl = _nap > 0f && Senses.StillFor > 34f ? 1f : 0f;
                    p.Wag = Since < 4f ? 0.35f : 0.08f; p.WagRate = Since < 4f ? 1.8f : 0.5f; p.Ears = 0.4f; p.HeadLift = 0.25f;
                    if (Since > 0.5f && Since < 6f) Feet.Face(Senses.At + Senses.Forward * 5f);
                    if (p.Curl > 0f) { p.HeadLift = -1f; shut = Senses.StillFor > 38f; break; }
                    Look();
                    break;
                case State.Fire:
                    if (Feet.Going) break;
                    // Warm belly, tail over the nose.
                    p.Lie = 1f; p.Curl = Since > 2.5f ? 1f : 0f; p.HeadLift = Since > 5f ? -1f : 0f; p.Ears = -0.2f;
                    shut = Since > 6.5f && Mathf.Repeat(Since, 23f) > 1.6f;
                    if (Mathf.Repeat(Since, 23f) < 1.6f) LookAtPlayer(0.7f);
                    break;
                case State.Point:
                    // One paw up, nose like an arrow. A look back at you: do you see it? There!
                    Feet.Face(_thing);
                    if (Since < 0.5f) break;
                    if (_hops == 0) { _hops = 1; Yip(0.6f); }
                    p.Paw = 1f; p.Ears = 1f; p.Tail = 0.9f; p.HeadLift = 0.15f;
                    bool back = Since > 2.4f && Since < 3.7f;
                    if (back) LookAtPlayer(); else LookAt(new Vector3(_thing.x, Position.y + 0.6f + Mathf.Clamp((_thing.y - Position.y) * 0.1f, -2f, 6f), _thing.z));
                    if (_hops == 1 && Since > 3.9f) { _hops = 2; Yip(0.45f); }
                    break;
                case State.Gift:
                    p.Tail = 0.7f; p.Wag = _hops < 2 ? 0.4f : 0.9f; p.WagRate = 2.6f; p.Ears = 0.5f; p.HeadLift = 0.5f;
                    if (_hops > 0) Feet.Face(Senses.At);
                    if (_hops == 1) { p.HeadLift = -0.8f; p.Graze = Since > 0.2f ? 0.7f : 0f; break; }
                    LookAtPlayer(_hops == 0 ? 0.5f : 1f);
                    if (_hops == 2) { p.Sit = Since > 1.2f ? 1f : 0f; p.HeadTilt = Since > 1.8f && Since < 3.4f ? 0.32f * _side : 0f; }
                    break;
                case State.Drink:
                    p.Ears = 0.4f;
                    if (Feet.Going) break;
                    p.Crouch = 0.2f; p.Graze = Since > _nap + 0.3f && Since < _nap + 5f ? 1f : 0f;
                    if (p.Graze > 0f && Detail == Detail.Full && Chance(2f, dt)) { Vector3 at = Position + Feet.Forward * 0.42f; if (Habitat.Depth(at.x, at.z, out float level) > 0.01f) Fx.Ripple(new Vector3(at.x, level, at.z), 0.16f, 0.35f); }
                    break;
                case State.Joy:
                    p.Wag = 1f; p.WagRate = 3.4f; p.Tail = 0.8f; p.Ears = 0.6f; p.HeadLift = 0.7f;
                    LookAtPlayer(0.6f);
                    if (Feet.Leap < 0f && _pause <= 0f && _hops > 0)
                    {
                        if (_hops-- % 2 == 0) Yip(0.7f);
                        Vector3 o = Position - Senses.At, turn = new Vector3(o.z, 0f, -o.x) * _side - o * 0.2f;
                        Feet.Hop(turn, Rng.NextFloat(0.5f, 1f), Rng.NextFloat(0.4f, 0.6f), 0.46f);
                        _pause = 0.5f;
                    }
                    break;
            }
        }

        // Sits and lets its eyes wander: you, the view, whatever walks or flies by.
        void Look()
        {
            if (_glance <= 0f)
            {
                _glance = Rng.NextFloat(1.8f, 5f);
                float r = Rng.NextFloat();
                Animal other = r > 0.4f && r < 0.68f ? WildlifeSystem.Nearest(Position, 24f, this) : null;
                _look = other != null ? other.Position + Vector3.up * 0.3f
                    : r < 0.45f ? Vector3.zero
                    : r < 0.8f ? Senses.At + Senses.Forward * 12f + Vector3.up
                    : Position + Somewhere() * 6f + Vector3.up * 0.5f;
            }
            if (_look == Vector3.zero) LookAtPlayer(0.95f); else LookAt(_look, 0.85f);
        }
    }
}
