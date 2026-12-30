using UnityEngine;

namespace Stillwind
{
    /// <summary>Carries a bird through the air: it leans into turns, works to climb, glides down and comes in to land with a flare.</summary>
    public sealed class Flight
    {
        public Vector3 Position, Velocity;
        public float Yaw, TurnRate;
        /// <summary>Body angles and wing work for the rig.</summary>
        public float Pitch, Bank, Work, Flare;
        public bool Aloft { get; private set; }
        /// <summary>True in the step in which the feet touched down.</summary>
        public bool Touched { get; private set; }

        /// <summary>Usual speed, m/s, how fast it can change it and how sharply it turns, radians per second.</summary>
        public float Cruise = 7f, Thrust = 9f, Agility = 2.4f;
        /// <summary>Distance at which it begins to brake for a landing.</summary>
        public float Approach = 3.5f;

        Vector3 _to, _from, _fromSpeed, _landSpeed;
        float _final = -1f, _finalTime, _aloftFor, _feel, _over;
        bool _landing;
        Vector3 _aside;

        public Vector3 Goal => _to;
        public bool Landing => _landing;
        /// <summary>Committed to a landing: the last few metres.</summary>
        public bool Final => _final >= 0f;

        public void TakeOff(Vector3 at, float yaw, Vector3 push)
        {
            Position = at; Yaw = yaw; Velocity = push;
            Aloft = true; Touched = false; _landing = false; _final = -1f; _aloftFor = _feel = _over = 0f; Work = 1f; Flare = 0f; Pitch = 0f; Bank = 0f; TurnRate = 0f;
            _to = at + push * 2f;
        }

        /// <summary>Not in the air any more, wherever it was.</summary>
        public void Stop() { Aloft = Touched = _landing = false; _final = -1f; Velocity = Vector3.zero; Pitch = Bank = Work = Flare = TurnRate = 0f; }

        /// <summary>Fly toward a point without landing there.</summary>
        public void Head(Vector3 point) { _to = point; _landing = false; _final = -1f; }

        /// <summary>Fly to a point and settle on it.</summary>
        public void Land(Vector3 perch) { _to = perch; _landing = true; _final = -1f; }

        public void Step(float dt)
        {
            Touched = false;
            if (!Aloft) return;
            _aloftFor += dt;
            Vector3 to = _to - Position;
            float left = to.magnitude;

            if (_landing && _final < 0f && left < Approach && _aloftFor > 0.5f)
            {
                // The rest of the way is one smooth curve from here to the perch, so it never misses.
                _final = 0f;
                _from = Position; _fromSpeed = Velocity;
                _finalTime = Mathf.Clamp(left / Mathf.Max(Velocity.magnitude * 0.55f, 1.2f), 0.45f, 2.2f);
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                _landSpeed = (flat.sqrMagnitude > 0.01f ? flat.normalized * 0.7f : Vector3.zero) + Vector3.down * 0.8f;
            }

            Vector3 before = Velocity;
            if (_final >= 0f)
            {
                _final += dt / _finalTime;
                float t = Mathf.Min(_final, 1f), t2 = t * t, t3 = t2 * t;
                Vector3 p = (2f * t3 - 3f * t2 + 1f) * _from + (t3 - 2f * t2 + t) * _finalTime * _fromSpeed
                          + (3f * t2 - 2f * t3) * _to + (t3 - t2) * _finalTime * _landSpeed;
                p.y = Mathf.Max(p.y, Mathf.Min(Habitat.Level(p.x, p.z, Domain.LandAndWater) + 0.02f, Mathf.Max(_to.y, _from.y)));     // over the dune, not through it
                Velocity = (p - Position) / Mathf.Max(dt, 1e-4f);
                Position = p;
                Flare = Mathf.SmoothStep(0f, 1f, (t - 0.35f) / 0.4f);
                if (_final >= 1f)
                {
                    Position = _to; Velocity = Vector3.zero; Aloft = false; Touched = true; _final = -1f; _landing = false; Flare = 0f;
                    Pitch = Bank = Work = TurnRate = 0f;
                    return;
                }
            }
            else
            {
                Vector3 wish = left > 0.05f ? to / left : Velocity.normalized;
                if (_landing) wish = (wish + Vector3.up * Mathf.Clamp(left * 0.02f - 0.02f, 0f, 0.22f)).normalized;    // come in from above
                wish = Past(wish, left, dt);
                float speed = Mathf.Max(Velocity.magnitude, 0.5f), pace = _landing ? Mathf.Lerp(Cruise * 0.55f, Cruise, (left - Approach) / 8f) : Cruise;
                Vector3 now = Velocity / speed;
                // Limited turning keeps the paths round. Steep climbs cost speed.
                now = Vector3.RotateTowards(now, wish, Agility * dt * Mathf.Lerp(1.6f, 1f, _aloftFor), 0f);
                pace *= 1f - 0.35f * Mathf.Max(now.y, 0f);
                speed = Mathf.MoveTowards(speed, pace, Thrust * dt);
                Velocity = now * speed;
                Position += Velocity * dt;
                float floor = Habitat.Level(Position.x, Position.z, Domain.LandAndWater) + (_landing && left < Approach * 1.5f ? 0.1f : 0.6f);
                if (Position.y < floor) { Position.y = Mathf.Lerp(Position.y, floor, LifeMath.Share(6f, dt)); Velocity.y = Mathf.Max(Velocity.y, 0.5f); }
                Flare = Mathf.MoveTowards(Flare, 0f, dt * 3f);
            }

            Lean(before, dt);
        }

        // Over a roof, a tower or a hill in the way, or past it when it is too high. One ray now and then.
        Vector3 Past(Vector3 wish, float left, float dt)
        {
            _feel -= dt; _over -= dt;
            float near = _landing ? Approach + 1f : 1.5f;
            if (_feel <= 0f && _aloftFor > 0.4f)
            {
                _feel = 0.16f;
                float reach = Mathf.Min(Mathf.Max(Cruise * 1.3f, 5f), left - near);
                Vector3 way = Velocity.sqrMagnitude > 0.5f ? Velocity.normalized : wish;
                if (reach > 0.5f && Physics.Raycast(Position, way, out var hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Habitat.Stands(hit.collider))
                {
                    Vector3 side = Vector3.ProjectOnPlane(wish, hit.normal);
                    side.y = 0f;
                    if (side.sqrMagnitude < 0.01f) side = new Vector3(hit.normal.z, 0f, -hit.normal.x);
                    _aside = (side.normalized * 0.8f + Vector3.up * 1.1f + hit.normal * 0.5f).normalized;
                    _over = 0.5f;
                }
            }
            return _over > 0f && left > near ? Vector3.Lerp(wish, _aside, Mathf.Clamp01(_over * 5f) * 0.9f).normalized : wish;
        }

        // Body angles and wing work from how the path bends.
        void Lean(Vector3 before, float dt)
        {
            float flatSpeed = new Vector2(Velocity.x, Velocity.z).magnitude;
            float yaw = flatSpeed > 0.25f ? Mathf.Atan2(Velocity.x, Velocity.z) : Yaw;
            float turn = LifeMath.Wrap(yaw - Yaw), step = Mathf.Clamp(turn, -7f * dt, 7f * dt);
            Yaw = LifeMath.Wrap(Yaw + step);
            float rate = dt > 1e-4f ? step / dt : 0f, soft = LifeMath.Share(6f, dt);
            TurnRate = Mathf.Lerp(TurnRate, rate, soft);
            Bank = Mathf.Lerp(Bank, Mathf.Clamp(-Mathf.Atan(flatSpeed * TurnRate / 9.81f), -1f, 1f), soft);
            Pitch = Mathf.Lerp(Pitch, Mathf.Clamp(-Mathf.Atan2(Velocity.y, Mathf.Max(flatSpeed, 1f)) * 0.6f, -0.7f, 0.6f), soft);
            float climb = Velocity.y / Mathf.Max(Cruise, 1f), gain = (Velocity.magnitude - before.magnitude) / Mathf.Max(dt, 1e-4f) / Thrust;
            float work = _aloftFor < 0.9f ? 1f : Mathf.Clamp01(0.35f + climb * 2.6f + gain * 0.5f + (_final >= 0f ? 0.5f : 0f));
            Work = Mathf.Lerp(Work, work, LifeMath.Share(3.5f, dt));
        }
    }
}
