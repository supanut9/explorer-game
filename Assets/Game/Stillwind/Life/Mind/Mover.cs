using UnityEngine;

namespace Stillwind
{
    /// <summary>Carries an animal over the ground: turns before it runs, speeds up and slows down with weight, goes around
    /// trunks, walls and water, follows the land and jumps. Says nothing about why it moves.</summary>
    public sealed class Mover
    {
        public Vector3 Position, Velocity;
        /// <summary>Heading in radians and how fast it changes.</summary>
        public float Yaw, TurnRate;
        public float Speed { get; private set; }

        public float Radius = 0.3f;
        /// <summary>Metres per second gained and lost each second.</summary>
        public float Accel = 5f, Brake = 7f;
        /// <summary>Fastest turn, radians per second.</summary>
        public float Agility = 4f;
        /// <summary>Angle between where it looks and where it goes. Crabs walk with a quarter turn.</summary>
        public float Sidle;
        public Domain Domain = Domain.Land;
        /// <summary>Set each step by the brain: pushes away from others of the group.</summary>
        public Vector3 Push;

        public bool Going { get; private set; }
        /// <summary>Wants to go on but cannot. The brain should think of something else.</summary>
        public bool Stuck { get; private set; }
        public Vector3 Target { get; private set; }

        // A jump from one spot to another.
        public float Leap { get; private set; } = -1f;
        public float Rise { get; private set; }
        public bool Landed { get; private set; }
        /// <summary>Speed of the last touchdown, for knees and dust.</summary>
        public float Impact { get; private set; }
        /// <summary>Standing on something that is not the ground: a bench, a wall. It can only turn there or jump off.</summary>
        public bool Up { get; private set; }
        /// <summary>The same for the feet, which change over in the middle of a jump.</summary>
        public bool Flat => Leap < 0f ? Up : Leap < 0.5f ? Up : _onto;

        float _pace, _arrive, _face, _side = 1f, _blocked, _probe, _wallFor, _tried;
        bool _facing, _onto, _lost;
        Vector3 _wall, _from, _to, _way, _anchor, _exit;
        float _leapTime, _height, _level, _exitAsked = -9f;
        bool _hasExit;

        public Vector3 Forward => new Vector3(Mathf.Sin(Yaw), 0f, Mathf.Cos(Yaw));
        /// <summary>Where it stands, or in a jump where it will land.</summary>
        public Vector3 Footing => Leap >= 0f ? _to : Position;

        public void Put(Vector3 at, float yaw)
        {
            Position = at; Yaw = yaw; Velocity = Vector3.zero; Speed = 0f; TurnRate = 0f; Leap = -1f; Rise = 0f;
            Going = _facing = Stuck = Up = _onto = _lost = false; _blocked = _tried = 0f;
            _level = Habitat.Level(at.x, at.z, Domain);
            _exitAsked = -9f; _wallFor = 0f; _way = Vector3.zero;
        }

        /// <summary>From now on it stands on the top of an object.</summary>
        public void StandOn(Vector3 top) { Position = top; Up = _onto = true; }

        public void GoTo(Vector3 target, float pace, float arrive = 0.35f)
        {
            Target = target; _pace = pace; _arrive = arrive;
            if (!Going) { _blocked = _tried = 0f; Stuck = _lost = false; _anchor = Position; }
            Going = true; _facing = false;
        }

        public void Halt() { Going = Stuck = _lost = false; _blocked = _tried = 0f; }

        public void Face(Vector3 point)
        {
            Vector3 d = point - Position;
            if (d.x * d.x + d.z * d.z < 1e-4f) return;
            _face = Mathf.Atan2(d.x, d.z);
            _facing = true;
        }

        public void StopFacing() => _facing = false;

        /// <summary>How far it still has to turn to face a point, radians.</summary>
        public float AngleTo(Vector3 point)
        {
            Vector3 d = point - Position;
            return LifeMath.Wrap(Mathf.Atan2(d.x, d.z) - Yaw);
        }

        /// <summary>Jumps to a spot in one arc. With onto the spot is the top of an object.</summary>
        public void Jump(Vector3 to, float height, float seconds, bool onto = false)
        {
            _onto = onto; Going = false;
            _from = Position; _to = to; _height = height; _leapTime = Mathf.Max(seconds, 0.05f);
            Leap = 0f; Landed = false;
            Vector3 d = to - Position; d.y = 0f;
            Speed = d.magnitude / _leapTime;
            Velocity = d / _leapTime;
        }

        /// <summary>One hop in a direction, shortened or turned aside when the way is blocked. False when there is nowhere to hop.</summary>
        public bool Hop(Vector3 way, float length, float height, float seconds)
        {
            way.y = 0f;
            if (way.sqrMagnitude < 1e-6f) return false;
            way.Normalize();
            bool caught = !Habitat.Free(Position.x, Position.z, Radius * 0.5f, Domain);
            if (caught && Exit(Radius))
            {
                // Somewhere it should not be: straight out, not on through the next wall.
                way = _exit - Position; way.y = 0f;
                float far = way.magnitude;
                Vector3 to = far > length * 1.4f ? Position + way * (length / far) : _exit;
                to.y = Habitat.Level(to.x, to.z, Domain);
                Jump(to, height, seconds);
                Face(to);
                return true;
            }
            for (int i = 0; i < 9; i++)
            {
                float angle = (i + 1) / 2 * 0.42f * ((i & 1) == 0 ? _side : -_side);
                Vector3 d = Turned(way, angle);
                Vector3 to = Position + d * length;
                if (caught ? !Island.Walkable(to.x, to.z) : !Habitat.Free(to.x, to.z, Radius, Domain) || !Over(d, length) || Walled(d, length)) continue;
                to.y = Habitat.Level(to.x, to.z, Domain);
                if (!caught && Mathf.Abs(to.y - Position.y) > 0.5f + length * 0.8f) continue;       // the edge of a cliff
                Jump(to, height, seconds);
                Face(to);
                return true;
            }
            _side = -_side;
            return false;
        }

        /// <summary>Jumps over something low that stands in the way, a fence or a wall, and goes on. False when it is too high or there is no room behind it.</summary>
        public bool Vault(Vector3 way, float high = 0.95f)
        {
            way.y = 0f;
            if (Leap >= 0f || Up || way.sqrMagnitude < 0.01f) return false;
            way.Normalize();
            if (Habitat.Wall(Position + Vector3.up * high, way, 2.7f, out _)) return false;
            for (float r = 1.7f; r < 2.7f; r += 0.45f)
            {
                Vector3 to = Position + way * r;
                if (!Habitat.Free(to.x, to.z, Radius, Domain)) continue;
                to.y = Habitat.Level(to.x, to.z, Domain);
                if (Mathf.Abs(to.y - Position.y) > 0.9f) continue;
                Vector3 goal = Target;
                bool going = Going;
                Jump(to, high - 0.1f, 0.55f);
                Yaw = Mathf.LerpAngle(Yaw * Mathf.Rad2Deg, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 0.5f) * Mathf.Deg2Rad;
                Face(to);
                if (going) { Going = true; Target = goal; }
                _blocked = 0f; Stuck = false;
                return true;
            }
            return false;
        }

        static Vector3 Turned(Vector3 d, float angle)
        {
            float s = Mathf.Sin(angle), c = Mathf.Cos(angle);
            return new Vector3(d.x * c + d.z * s, 0f, d.z * c - d.x * s);
        }

        /// <param name="feel">True close to the camera, where walls and fences are felt out with rays.</param>
        public void Step(float dt, bool feel)
        {
            Landed = false;
            if (Leap >= 0f) { Fly(dt); return; }
            if (Up) { Turn(_facing ? _face : Yaw, 0f, dt); Speed = 0f; Velocity = Vector3.zero; Going = false; return; }
            Vector3 want = Vector3.zero;
            float pace = 0f;
            if (Going)
            {
                Vector3 d = Target - Position; d.y = 0f;
                float left = d.magnitude;
                if (left < _arrive) { Going = false; _blocked = 0f; Stuck = false; }
                else { want = d / left; pace = Mathf.Min(_pace, 0.12f + Mathf.Sqrt(1.4f * Brake * Mathf.Max(left - _arrive * 0.6f, 0f))); }
            }
            float push = Push.magnitude;
            if (push > 0.05f)
            {
                want += Push;
                if (!Going) pace = Mathf.Min(push, 1f) * 0.5f;
            }

            float wish = Yaw;
            if (want.sqrMagnitude > 1e-4f)
            {
                want = Around(want.normalized, pace, dt, feel);
                wish = Mathf.Atan2(want.x, want.z) - Sidle;
            }
            else if (_facing) wish = _face;

            float off = Turn(wish, pace, dt);

            // Turn first, then go: speed waits until it looks roughly the right way.
            float goal = pace * Mathf.Clamp01(1.25f - Mathf.Abs(off) * 0.85f);
            Speed = Mathf.MoveTowards(Speed, goal, (goal > Speed ? Accel : Brake) * dt);
            float way = Yaw + Sidle;
            Velocity = new Vector3(Mathf.Sin(way) * Speed, 0f, Mathf.Cos(way) * Speed);

            Vector3 before = Position;
            bool free = Speed < 1e-3f || Advance(Velocity * dt);
            if (!free) { Speed = Mathf.MoveTowards(Speed, 0f, 20f * dt); Velocity = Vector3.zero; }
            else if (Position != before + Velocity * dt)
            {
                Velocity = (Position - before) / Mathf.Max(dt, 1e-4f);
                Speed = Mathf.MoveTowards(Speed, new Vector2(Velocity.x, Velocity.z).magnitude, 20f * dt);
            }
            // Up and down with the land at once. Only what is left over, after a landing for example, is eased away.
            float level = Habitat.Level(Position.x, Position.z, Domain), over = Position.y - _level;
            Position.y = Mathf.Abs(over) > 1.5f ? level : level + over * (1f - LifeMath.Share(14f, dt));
            _level = level;

            // Pushing against something without getting on.
            if (Going && pace > 0.1f && Speed < pace * 0.25f && Mathf.Abs(off) < 1f || (Going && !free)) _blocked += dt; else _blocked = Mathf.Max(0f, _blocked - dt * 2f);
            // Nor does running up and down in front of a fence count as getting on.
            if (!Going || pace < 0.15f) { _tried = 0f; _anchor = Position; _lost = false; }
            else if ((_tried += dt) > 2.4f)
            {
                float least = Mathf.Min(pace, 1f) * 0.4f;
                _lost = (Position - _anchor).sqrMagnitude < least * least;
                _tried = 0f; _anchor = Position;
            }
            Stuck = _blocked > 1.1f || _lost;
        }

        // Nothing to run into between here and the landing.
        bool Over(Vector3 d, float length)
        {
            for (float r = 0.6f; r < length - 0.3f; r += 0.6f)
            {
                float x = Position.x + d.x * r, z = Position.z + d.z * r;
                if (!Habitat.ClearOfTrunks(x, z, Radius * 0.7f) || Habitat.Solid(x, z)) return false;
            }
            return true;
        }

        // Looks for the nearest open ground, not in every step.
        bool Exit(float radius)
        {
            if (Senses.Now - _exitAsked < 0.8f && Senses.Now >= _exitAsked) return _hasExit;
            _exitAsked = Senses.Now;
            return _hasExit = Habitat.TryOut(Position, radius, Domain, out _exit);
        }

        // One step. Against a wall or a trunk it slides along instead of stopping dead.
        bool Advance(Vector3 step)
        {
            float r = Radius * 0.8f;
            Vector3 to = Position + step;
            if (Habitat.Free(to.x, to.z, r, Domain)) { Position = to; return true; }
            if (!Habitat.Free(Position.x, Position.z, r, Domain))
            {
                // Something was built or closed around it, or a jump ended badly. There is one way: out.
                if (!Exit(r)) { Position = to; return true; }
                Vector3 way = _exit - Position; way.y = 0f;
                float left = way.magnitude;
                Position += left > 1e-3f ? way * Mathf.Min(step.magnitude / left, 1f) : Vector3.zero;
                return true;
            }
            for (int i = 0; i < 6; i++)
            {
                float angle = (i / 2 + 1) * 0.52f;
                to = Position + Turned(step, (i & 1) == 0 ? angle * _side : -angle * _side) * Mathf.Max(Mathf.Cos(angle), 0.35f);
                if (!Habitat.Free(to.x, to.z, r, Domain)) continue;
                Position = to;
                return true;
            }
            return false;
        }

        float Turn(float wish, float pace, float dt)
        {
            float off = LifeMath.Wrap(wish - Yaw), most = Agility * (0.75f + 0.25f * Mathf.Min(pace, 4f));
            float rate = Mathf.Clamp(off * 5f, -most, most);
            TurnRate += Mathf.Clamp(rate - TurnRate, -most * 7f * dt, most * 7f * dt);
            Yaw = LifeMath.Wrap(Yaw + TurnRate * dt);
            return off;
        }

        void Fly(float dt)
        {
            float t = Mathf.Min(Leap + dt / _leapTime, 1f);
            Leap = t;
            Vector3 p = Vector3.LerpUnclamped(_from, _to, t);
            p.y += 4f * _height * t * (1f - t);
            if (Domain != Domain.Water && !Up && !_onto) p.y = Mathf.Max(p.y, Island.Height(p.x, p.z));     // over the crest of a bump
            Rise = (4f * _height * (1f - 2f * t) + _to.y - _from.y) / _leapTime;
            Position = p;
            if (_facing)
            {
                float off = LifeMath.Wrap(_face - Yaw), most = Mathf.Max(Agility, Mathf.Abs(off) / (_leapTime * 0.6f));
                TurnRate = Mathf.Clamp(off * 12f, -most, most);
                Yaw = LifeMath.Wrap(Yaw + TurnRate * dt);
            }
            if (t < 1f) return;
            Impact = Mathf.Abs(Rise);
            Leap = -1f; Rise = 0f; Landed = true; TurnRate = 0f; Up = _onto;
            _level = Habitat.Level(_to.x, _to.z, Domain);
            if (!Up) Position.y = _level;
        }

        Vector3 Around(Vector3 want, float pace, float dt, bool feel)
        {
            float look = Radius + 0.45f + pace * 0.42f;
            _wallFor -= dt;
            _probe -= dt;
            if (feel && _probe <= 0f && pace > 0.05f)
            {
                _probe = 0.16f;
                Vector3 ahead = _way.sqrMagnitude > 0.1f ? _way : want;
                if (Habitat.Wall(Position + Vector3.up * Mathf.Clamp(Radius * 1.3f, 0.22f, 0.6f), ahead, look + 0.25f, out Vector3 normal))
                {
                    _wall = normal;
                    _wallFor = 0.45f;
                }
            }
            if (_wallFor > 0f)
            {
                float into = Vector3.Dot(want, _wall);
                if (into < 0f)
                {
                    Vector3 along = want - _wall * into;
                    if (along.sqrMagnitude < 0.02f) along = new Vector3(_wall.z, 0f, -_wall.x) * _side;
                    want = (along.normalized + _wall * 0.25f).normalized;
                }
            }
            float best = 0.3f;
            Vector3 pick = want;
            for (int i = 0; i < 13; i++)
            {
                float angle = (i + 1) / 2 * 0.4f * ((i & 1) == 1 ? _side : -_side);
                Vector3 d = i == 0 ? want : Turned(want, angle);
                float clear = Ahead(d, look);
                if (clear < look)
                {
                    // Nothing is open all the way: then at least the longest way.
                    float score = clear - Mathf.Abs(angle) * 0.12f;
                    if (score > best) { best = score; pick = d; }
                    continue;
                }
                if (i > 0 && angle * _side < 0f) _side = -_side;      // remember which way round worked
                return _way = d;
            }
            return _way = pick;
        }

        float Ahead(Vector3 d, float look)
        {
            float before = 0f;
            for (float r = 0.35f + Radius * 0.5f; ; r += 0.55f)
            {
                if (r > look) r = look;
                if (!Habitat.Free(Position.x + d.x * r, Position.z + d.z * r, Radius, Domain)) return before;
                if (r >= look) return look;
                before = r;
            }
        }

        bool Walled(Vector3 d, float length) => Habitat.Wall(Position + Vector3.up * 0.2f, d, length + Radius, out _);
    }
}
