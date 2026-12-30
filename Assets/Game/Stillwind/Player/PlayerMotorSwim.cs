using UnityEngine;

namespace Stillwind
{
    // Swimming: the body hangs from the surface like a cork, bobs with the waves and walks out where it gets shallow.
    sealed partial class PlayerMotor
    {
        /// <summary>The feet hang this far below the surface.</summary>
        public const float FloatDepth = 1.1f;
        const float Chest = 0.86f, Wade = 0.74f; // water to the chest lifts the feet off the ground, water to the hips lets them back

        /// <summary>World height of the water around the swimmer, waves included.</summary>
        public float Surface { get; private set; }
        /// <summary>0..1, how hard the arms pull right now. The body surges with every stroke.</summary>
        public float Pull;
        /// <summary>Speed through the water, without the river.</summary>
        public Vector3 Stroke { get; private set; }
        public float SwimTime { get; private set; }

        static bool Submerged(Vector3 feet) => WaterSurface.Depth(feet) > Chest;

        void StartSwimming()
        {
            float hit = Mathf.Max(-Velocity.y, 0f);
            Vector3 flat = RigMath.Flat(Velocity) + (State == MoveState.Ground ? RigMath.Flat(Frame) : Vector3.zero);
            State = MoveState.Swim;
            SwimTime = m_Against = m_Drip = 0f;
            Sliding = Skidding = m_Skid = m_Rising = m_Thrown = false;
            m_Coyote = m_JumpWish = 0f;
            Frame = m_Drift = Vector3.zero;
            Floor = default;
            m_On = null;
            Body.Hover(PlayerBody.StepUp);
            Velocity = Vector3.ClampMagnitude(flat, 6f) + Vector3.up * Mathf.Max(Velocity.y, -6.5f);
            Stroke = Vector3.ClampMagnitude(flat, 4.5f);
            if (WaterSurface.TryGet(Position, out float h, out _)) Surface = h;
            EnteredWater?.Invoke(hit);
        }

        void Paddle(float dt, in Wish w)
        {
            SwimTime += dt;
            if (!WaterSurface.TryGet(Position, out float surface, out WaterKind kind)) { Dry(); return; }
            Surface = surface;
            float rest = surface - FloatDepth;
            if (m_JumpWish > 0f && SwimTime > 0.2f && Position.y > rest - 0.4f) { Hop(w); return; }

            float push = Mathf.Min(w.Move.magnitude, 1f);
            Vector3 flow = Vector3.zero;
            if (kind == WaterKind.River && Island.Ready && Island.RiverAt(Position.x, Position.z, out _, out Vector3 run, out _)) flow = run * 1.1f;
            Vector3 goal = Vector3.zero;
            if (push > 0.02f)
            {
                float top = (w.Sprint ? m_Feel.crawl : m_Feel.swim * push) * (0.86f + 0.28f * Pull);
                goal = w.Move.normalized * top;
                TurnTo(RigMath.Yaw(w.Move), 0.13f, dt);
            }
            else TurnTo(m_FaceTime > 0f ? m_FaceYaw : Yaw, 0.12f, dt);
            float speed = Stroke.magnitude;
            Stroke = Vector3.MoveTowards(Stroke, goal, (goal.sqrMagnitude < speed * speed ? 1.6f + speed * 0.9f : 5f) * dt); // water carries on a while

            float y = Position.y, vy = Velocity.y;
            RigMath.Spring(ref y, ref vy, rest, 5.2f, 0.5f, dt);
            Velocity = Stroke + flow + Homeward(Position) * 5f + Vector3.up * vy;
            Vector3 step = new Vector3(Velocity.x * dt, y - Position.y, Velocity.z * dt), drift = Velocity - Stroke;
            Vector3 to = Body.Slide(Position, step, false, ref Velocity);
            Unstick(ref to);
            Stroke = RigMath.Flat(Velocity - drift);

            if (Body.Probe(to, 0.02f, out Footing f) && f.Y > to.y - 0.02f)
            {
                to.y = Mathf.Max(to.y, f.Y);
                if (Velocity.y < 0f) Velocity.y = 0f;
                if (surface - f.Y < Wade && !f.Steep && SwimTime > 0.35f)
                {
                    // solid sand under the feet: stand up and walk on
                    Position = to;
                    Stand(f);
                    Velocity = RigMath.Flat(Velocity);
                    LeftWater?.Invoke();
                    return;
                }
            }
            Position = to;

            // swimming on against a ladder, a pier or a rock: up and out of the water, without a button
            bool against = push > 0.5f && SwimTime > 0.5f && Vector3.Dot(Stroke, w.Move) < 0.3f * push;
            m_Against = against ? m_Against + dt : 0f;
            if (m_Against < 0.3f) return;
            m_Against = 0.1f; // and look again a little later
            if (Ledge(w.Move.normalized, out Vector3 edge) && edge.y > surface + 0.1f && PlayerBody.Fits(new Vector3(to.x, edge.y + 0.05f, to.z)) && WayUp(to, edge.y)) Hop(w);
        }

        /// <summary>Nothing overhead either. Under a pier the edge in front is the deck above, and one would only knock the head on it.</summary>
        static bool WayUp(Vector3 feet, float edge) =>
            !Physics.CheckCapsule(feet + Vector3.up * 0.9f, new Vector3(feet.x, Mathf.Max(edge + 0.5f, feet.y + 0.95f), feet.z), 0.2f, 1, QueryTriggerInteraction.Ignore);

        /// <summary>Is there something to climb onto, close in front? Nothing that swims or rolls itself.</summary>
        bool Ledge(Vector3 way, out Vector3 edge)
        {
            edge = default;
            for (int i = 0; i < 2; i++)
            {
                Vector3 at = Position + way * (0.45f + i * 0.3f);
                at.y = Surface + 1.55f;
                if (!Physics.Raycast(at, Vector3.down, out RaycastHit h, 1.7f, 1, QueryTriggerInteraction.Ignore) || h.normal.y < PlayerBody.Flattest) continue;
                if (PlayerBody.Loose(h.collider) || !PlayerBody.Fits(h.point + Vector3.up * 0.05f)) continue;
                edge = h.point;
                return true;
            }
            return false;
        }

        /// <summary>The water went away: a river bed running dry, or a swim over the edge of a pool.</summary>
        void Dry()
        {
            Vector3 v = Velocity;
            Takeoff();
            Velocity = v;
            LeftWater?.Invoke();
        }

        /// <summary>Up out of the water, just high enough for a ledge when there is one in front.</summary>
        void Hop(in Wish w)
        {
            Vector3 way = w.Move.sqrMagnitude > 0.01f ? w.Move.normalized : RigMath.Heading(Yaw), v = RigMath.Flat(Velocity);
            float up = 6.2f;
            bool climbs = Ledge(way, out Vector3 edge);
            if (climbs)
            {
                up = Mathf.Sqrt(2f * m_Feel.gravityUp * Mathf.Max(edge.y - Position.y + 0.18f, 0.1f));
                v = way * Mathf.Max(Vector3.Dot(v, way), 2.6f);
            }
            Takeoff();
            m_Leapt = true;
            if (climbs) m_Drip = 1.7f; // the first steps are slow: who still holds the key would run off the other side of the pier
            m_JumpWish = 0f;
            Velocity = v + Vector3.up * up;
            LeftWater?.Invoke();
            Jumped?.Invoke();
        }
    }
}
