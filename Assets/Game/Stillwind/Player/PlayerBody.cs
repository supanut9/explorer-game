using UnityEngine;

namespace Stillwind
{
    /// <summary>What is under the feet.</summary>
    struct Footing
    {
        public bool Found;
        /// <summary>Too steep to stand on.</summary>
        public bool Steep;
        public float Y;
        public Vector3 Point, Normal;
        /// <summary>Null on the bare height map.</summary>
        public Collider Collider;
    }

    /// <summary>The solid part of the player: an upright capsule that hovers a step height above the feet, so kerbs, roots and
    /// stairs never stop it. It slides along walls, finds the floor and gets itself out of things. It knows nothing about walking.</summary>
    sealed class PlayerBody
    {
        public const float Radius = 0.24f, Height = 1.5f;
        /// <summary>How high the capsule hovers: anything lower is stepped on instead of bumped into.</summary>
        public const float StepUp = 0.4f, StepAir = 0.22f;
        /// <summary>normal.y of a 50 degree slope.</summary>
        public const float Flattest = 0.643f;
        const float Skin = 0.02f, Slim = 0.015f, Ball = 0.19f;
        const int Solid = 1; // the default layer

        readonly CapsuleCollider m_Shape;
        readonly RaycastHit[] m_Hits = new RaycastHit[16];
        readonly Collider[] m_Near = new Collider[16];
        float m_Lift = StepUp;

        /// <summary>The hardest bump of the last Slide: how fast, and which way the wall faces.</summary>
        public float HitSpeed { get; private set; }
        public Vector3 HitNormal { get; private set; }
        public Vector3 HitPoint { get; private set; }

        public PlayerBody(Transform root)
        {
            var g = new GameObject("Body") { layer = 2 }; // others may bump into it, but nobody's rays hit it
            g.transform.SetParent(root, false);
            m_Shape = g.AddComponent<CapsuleCollider>();
            m_Shape.radius = Radius;
            Hover(StepUp, true);
            var r = g.AddComponent<Rigidbody>();
            r.isKinematic = true;
            r.useGravity = false;
        }

        public void Hover(float lift, bool force = false)
        {
            if (!force && Mathf.Approximately(lift, m_Lift)) return;
            m_Lift = lift;
            m_Shape.height = Height - lift;
            m_Shape.center = new Vector3(0f, (Height + lift) * 0.5f, 0f);
        }

        /// <summary>Whether others bump into the player. Off while the player sits in something.</summary>
        public bool Touchable { set => m_Shape.enabled = value; }

        Vector3 Low(Vector3 feet) => new Vector3(feet.x, feet.y + m_Lift + Radius, feet.z);
        static Vector3 High(Vector3 feet) => new Vector3(feet.x, feet.y + Height - Radius, feet.z);

        /// <summary>Apples and stones get pushed aside, they do not stop anybody.</summary>
        public static bool Loose(Collider c)
        {
            Rigidbody r = c.attachedRigidbody;
            return r != null && !r.isKinematic && r.mass < 60f;
        }

        bool Nearest(int count, out RaycastHit best)
        {
            int k = -1;
            float near = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                float d = m_Hits[i].distance;
                if (d <= 0f || d >= near || Loose(m_Hits[i].collider)) continue; // distance 0: started inside of it
                near = d;
                k = i;
            }
            best = k >= 0 ? m_Hits[k] : default;
            return k >= 0;
        }

        bool Sweep(Vector3 feet, Vector3 dir, float far, out RaycastHit hit) =>
            Nearest(Physics.CapsuleCastNonAlloc(Low(feet), High(feet), Radius - Slim, dir, m_Hits, far + Skin * 2f, Solid, QueryTriggerInteraction.Ignore), out hit);

        /// <summary>Moves the feet by step, sliding along whatever is in the way. velocity loses the part that ran into it.
        /// While walking, everything too steep to stand on counts as an upright wall.</summary>
        public Vector3 Slide(Vector3 feet, Vector3 step, bool walking, ref Vector3 velocity)
        {
            HitSpeed = 0f;
            Vector3 first = Vector3.zero;
            for (int i = 0; i < 4; i++)
            {
                float far = step.magnitude;
                if (far < 1e-5f) break;
                Vector3 dir = step * (1f / far);
                if (!Sweep(feet, dir, far, out RaycastHit hit)) { feet += step; break; }
                Vector3 n = hit.normal;
                if (walking && n.y < Flattest) n = RigMath.Square(new Vector3(n.x, 0f, n.z), Vector3.zero, -dir);
                float into = Mathf.Max(-Vector3.Dot(dir, n), 0f);
                float go = Mathf.Clamp(hit.distance - Skin / Mathf.Max(into, 0.12f), 0f, far);
                feet += dir * go;
                if (go >= far) break;

                float speed = -Vector3.Dot(velocity, n);
                if (speed > HitSpeed) { HitSpeed = speed; HitNormal = n; HitPoint = hit.point; }
                if (speed > 0f) velocity += n * speed;
                step = dir * (far - go);
                step -= n * Vector3.Dot(step, n);
                if (i > 0 && Vector3.Dot(step, first) < -1e-6f)
                {
                    // caught in a corner: only the line where both walls meet is left
                    Vector3 edge = Vector3.Cross(first, n);
                    float m = edge.sqrMagnitude;
                    step = m > 1e-5f ? edge * (Vector3.Dot(step, edge) / m) : Vector3.zero;
                    velocity = m > 1e-5f ? edge * (Vector3.Dot(velocity, edge) / m) : Vector3.zero;
                }
                first = n;
            }
            return feet;
        }

        /// <summary>How much higher the feet must be to get over what is in the way there. False when it is too much or something hangs above.</summary>
        public bool Over(Vector3 feet, Vector3 way, float most, out float lift)
        {
            for (lift = 0.08f; lift <= most; lift += 0.12f)
            {
                Vector3 up = feet + Vector3.up * lift;
                if (!Fits(up)) return false;
                if (!Sweep(up, way, 0.5f, out _)) return true;
            }
            return false;
        }

        /// <summary>Gets out of anything the body is inside of. Returns how deep it was.</summary>
        public float Free(ref Vector3 feet)
        {
            float deepest = 0f;
            for (int pass = 0; pass < 3; pass++)
            {
                int n = Physics.OverlapCapsuleNonAlloc(Low(feet), High(feet), Radius, m_Near, Solid, QueryTriggerInteraction.Ignore);
                float worst = 0f;
                for (int i = 0; i < n; i++)
                {
                    Collider c = m_Near[i];
                    if (Loose(c)) continue;
                    c.transform.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
                    if (!Physics.ComputePenetration(m_Shape, feet, Quaternion.identity, c, at, turn, out Vector3 way, out float depth)) continue;
                    feet += way * (depth + 0.0005f);
                    worst = Mathf.Max(worst, depth);
                }
                deepest = Mathf.Max(deepest, worst);
                if (worst < 0.001f) break;
            }
            return deepest;
        }

        /// <summary>How high the feet get in one step. Outside they climb any low rock, but between four walls nobody walks over a stool or an armchair.</summary>
        public static float Step(Vector3 feet) => Home.Now != null && Home.Now.Holds(feet, 0.1f) ? StepAir : StepUp;

        /// <summary>True when a person can stand here without touching anything but the ground.</summary>
        public static bool Fits(Vector3 feet) => !Physics.CheckCapsule(new Vector3(feet.x, feet.y + Step(feet) + Radius, feet.z), High(feet), Radius, Solid, QueryTriggerInteraction.Ignore);

        /// <summary>Looks for ground, from the capsule's lower end down to reach below the feet. A ray finds the true slope, a ball
        /// around it finds edges and steps, so the feet roll over them.</summary>
        public bool Probe(Vector3 feet, float reach, out Footing f)
        {
            f = default;
            Vector3 from = Low(feet);
            float down = m_Lift + Radius + reach;
            bool ray = Nearest(Physics.RaycastNonAlloc(from, Vector3.down, m_Hits, down, Solid, QueryTriggerInteraction.Ignore), out RaycastHit r);
            bool ball = Nearest(Physics.SphereCastNonAlloc(from, Ball, Vector3.down, m_Hits, down - Ball, Solid, QueryTriggerInteraction.Ignore), out RaycastHit b);
            float ballY = from.y - b.distance - Ball;
            Vector3 point = r.point, normal = r.normal;
            Collider on = ray ? r.collider : null;

            // The land is where the height map says, for that is what one sees; its collider lies up to 24 cm beside it. What is buried in it does not count.
            if (Island.Ready)
            {
                float ground = Island.Height(feet.x, feet.z);
                if (ground >= feet.y - reach && (!ray || point.y < ground) && (ground < feet.y + Cellar || !ray && !ball))
                {
                    ray = true;
                    point = new Vector3(feet.x, ground, feet.z);
                    normal = Island.Normal(feet.x, feet.z, 0.4f);
                    on = null;
                }
                if (ball) ball = !Buried(b.point);
            }

            if (ray && normal.y >= Flattest)
            {
                f.Found = true;
                f.Y = point.y;
                f.Normal = normal;
                f.Point = point;
                f.Collider = on;
                if (!ball) return true;
                float edge = ballY - Ball * (1f / normal.y - 1f); // on an even slope this is the ray's height again
                if (edge > f.Y + 0.02f && Face(b, feet).y >= Flattest)
                {
                    f.Y = edge;
                    f.Point = b.point;
                    f.Collider = b.collider;
                }
                return true;
            }
            if (ball)
            {
                Vector3 face = Face(b, feet);
                float dx = b.point.x - feet.x, dz = b.point.z - feet.z;
                if (face.y >= Flattest && dx * dx + dz * dz < Ball * Ball * 0.72f)
                {
                    // hanging a little over an edge, or in a narrow place between rocks
                    f.Found = true;
                    f.Y = ballY;
                    f.Normal = face;
                    f.Point = b.point;
                    f.Collider = b.collider;
                    return true;
                }
            }
            if (!ray && !ball) return false;
            f.Found = f.Steep = true;
            f.Y = ray ? point.y : ballY;
            f.Normal = ray ? normal : b.normal;
            f.Point = ray ? point : b.point;
            f.Collider = ray ? on : b.collider;
            if (f.Normal.y >= Flattest) f.Normal = RigMath.Square(new Vector3(feet.x - b.point.x, 0.05f, feet.z - b.point.z), Vector3.zero, Vector3.forward);
            return true;
        }

        const float Cellar = 0.6f; // a floor deeper under the land than this is a room, not a buried stone

        /// <summary>Inside the land, where nobody can touch it.</summary>
        public static bool Buried(Vector3 p)
        {
            if (!Island.Ready) return false;
            float deep = Island.Height(p.x, p.z) - p.y;
            return deep > 0.01f && deep < Cellar;
        }

        /// <summary>The real slope of what the ball touched. On an edge its own normal points anywhere.</summary>
        static Vector3 Face(in RaycastHit b, Vector3 feet)
        {
            if (b.normal.y > 0.999f) return b.normal;
            Vector3 outward = RigMath.Square(new Vector3(b.point.x - feet.x, 0f, b.point.z - feet.z), Vector3.zero, Vector3.zero);
            return Physics.Raycast(b.point + outward * 0.012f + Vector3.up * 0.05f, Vector3.down, out RaycastHit h, 0.12f, Solid, QueryTriggerInteraction.Ignore) ? h.normal : b.normal;
        }

        /// <summary>Metres of air under the feet, down to ground or water, at most max.</summary>
        public static float Air(Vector3 feet, float max, out bool water)
        {
            float d = max;
            water = false;
            bool hit = Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, out RaycastHit h, max + 0.3f, Solid, QueryTriggerInteraction.Ignore);
            if (hit) d = h.distance - 0.3f;
            if (Island.Ready)
            {
                float land = feet.y - Island.Height(feet.x, feet.z);
                if (!hit || land > -Cellar) d = Mathf.Min(d, land);
            }
            float deep = -WaterSurface.Depth(feet);
            if (deep < d) { d = deep; water = true; }
            return Mathf.Clamp(d, 0f, max);
        }
    }
}
