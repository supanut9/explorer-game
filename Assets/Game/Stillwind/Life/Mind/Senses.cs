using UnityEngine;

namespace Stillwind
{
    /// <summary>What every animal knows about the world this frame: where the player is and how it behaves, the light, the rain, loud noises.
    /// Read once a frame, so forty animals can ask for free.</summary>
    public static class Senses
    {
        public static bool There { get; private set; }
        /// <summary>The player's root object, so rays can ignore it.</summary>
        public static Transform Body { get; private set; }
        public static Vector3 At { get; private set; }
        public static Vector3 Velocity { get; private set; }
        public static Vector3 Forward { get; private set; }
        public static float Speed { get; private set; }
        /// <summary>0 silent, 1 sprinting.</summary>
        public static float Noise { get; private set; }
        /// <summary>Seconds without moving.</summary>
        public static float StillFor { get; private set; }
        /// <summary>Crouching, sitting or lying: less of a threat.</summary>
        public static bool Low { get; private set; }
        /// <summary>Holding on to something and not going anywhere: a bench, the grass, a swing.</summary>
        public static bool Resting { get; private set; }
        /// <summary>Held by something: a seat, a swing, a boat, the whale.</summary>
        public static bool Held { get; private set; }
        public static bool Swimming { get; private set; }
        public static bool Airborne { get; private set; }

        public static Vector3 Eye { get; private set; }
        public static Vector3 EyeForward { get; private set; } = Vector3.forward;
        static float s_EyeCos = 0.7f;

        /// <summary>0 by day, 1 in deep night. 0 dry, 1 pouring.</summary>
        public static float Night { get; private set; }
        public static float Rain { get; private set; }
        /// <summary>How awake the island is: a third with no landmark woken, 1 with all of them.</summary>
        public static float Lively { get; private set; } = 0.35f;
        public static float Now { get; private set; }

        struct Fright { public Vector3 At; public float Radius, When; }
        static readonly Fright[] s_Frights = new Fright[16];
        static int s_FrightCount;
        static float s_StandingHead = 1.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            There = Held = Swimming = Airborne = Low = Resting = false; StillFor = 0f; Now = 0f; s_FrightCount = 0; s_StandingHead = 1.5f;
            Body = null; Noise = Speed = 0f; Velocity = Vector3.zero;
            for (int i = 0; i < s_RunnerSpeed.Length; i++) s_RunnerSpeed[i] = -1f;
        }

        public static void Clear()
        {
            Forget();
            Settle();
        }

        /// <summary>Takes light, rain and the mood of the island as they are now. For the start and for another journey.</summary>
        public static void Settle()
        {
            Night = Clock.IsNight ? 1f : 0f;
            Rain = Weather.Rain;
            Lively = Mathf.Lerp(0.35f, 1f, Progress.WokenCount / 6f);
        }

        /// <summary>A loud event. Everything within the radius takes fright, nearer animals more.</summary>
        public static void Startle(Vector3 at, float radius) => s_Frights[s_FrightCount++ & 15] = new Fright { At = at, Radius = radius, When = Now };

        /// <summary>How many frights there have been, so a newcomer does not run from old ones.</summary>
        public static int FrightCount => s_FrightCount;

        /// <summary>Checks the frights an animal has not heard yet. Returns the strongest one, 0..1.</summary>
        public static float Heard(Vector3 at, ref int heard, out Vector3 from)
        {
            from = at;
            float worst = 0f;
            heard = Mathf.Max(heard, s_FrightCount - 16);
            for (; heard < s_FrightCount; heard++)
            {
                var f = s_Frights[heard & 15];
                if (Now - f.When > 1.5f) continue;      // long over, it was busy or up in the air
                float power = 1f - Vector3.Distance(at, f.At) / Mathf.Max(f.Radius, 0.1f);
                if (power > worst) { worst = power; from = f.At; }
            }
            return worst;
        }

        public static void Refresh(float dt)
        {
            Now += dt;
            float ease = LifeMath.Share(0.4f, dt);
            Night = Mathf.Lerp(Night, 1f - Mathf.Clamp01(Clock.Daylight * 1.6f), ease);
            Rain = Mathf.Lerp(Rain, Weather.Rain, ease);
            Lively = Mathf.Lerp(Lively, Mathf.Lerp(0.35f, 1f, Progress.WokenCount / 6f), LifeMath.Share(0.2f, dt));

            var cam = Cam.Rig != null && Cam.Rig.Camera != null ? Cam.Rig.Camera : Camera.main;
            if (cam != null)
            {
                Eye = cam.transform.position;
                EyeForward = cam.transform.forward;
                s_EyeCos = Mathf.Cos(Mathf.Min(cam.fieldOfView * 0.62f, 80f) * Mathf.Deg2Rad);
            }

            There = Player.Exists;
            Body = There ? Player.Current.Root : null;
            if (!There)
            {
                Noise = Speed = StillFor = 0f; Velocity = Vector3.zero;
                Low = Resting = Held = Swimming = Airborne = false;
                if (cam != null) At = Eye;
                return;
            }
            var p = Player.Current;
            At = p.Position;
            Velocity = p.Velocity;
            Forward = p.Forward;
            Speed = new Vector2(Velocity.x, Velocity.z).magnitude;
            Noise = Mathf.Clamp01(p.Noise);
            var state = p.State;
            Swimming = state == MoveState.Swim;
            Airborne = state == MoveState.Air || state == MoveState.Glide;
            bool held = Held = state == MoveState.Attached;
            StillFor = Speed < 0.15f && !Airborne && (held || Noise < 0.12f) ? StillFor + dt : 0f;

            // Nobody tells us about crouching, but the head does.
            float head = p.Head != null ? p.Head.position.y - At.y : s_StandingHead;
            if (state == MoveState.Ground && Speed > 1f) s_StandingHead = Mathf.Lerp(s_StandingHead, Mathf.Clamp(head, 1f, 2f), LifeMath.Share(0.5f, dt));
            Low = !Airborne && !Swimming && head < s_StandingHead * 0.8f;
            Resting = held && StillFor > 0.8f;
        }

        public static float Distance(Vector3 p) => Vector3.Distance(p, At);

        /// <summary>How uncomfortable the player is at this spot: 1 means too close. A quiet player may come as near as calm,
        /// a sprinting one scares from as far as loud. Coming straight at an animal counts for more than walking past.</summary>
        public static float Dread(Vector3 at, float calm, float loud)
        {
            if (!There) return 0f;
            Vector3 to = at - At;
            float d = Mathf.Max(to.magnitude, 0.3f), range = Mathf.Lerp(calm, loud, Noise * (2f - Noise));
            if (Speed > 0.3f) range *= 1f + 0.3f * Vector3.Dot(Velocity / Speed, to / d);
            if (Low) range *= 0.65f;
            if (Airborne) range *= 1.3f;
            return range / d;
        }

        // Dog and fox: small animals run from them as well.
        static readonly Vector3[] s_Runners = new Vector3[2];
        static readonly float[] s_RunnerSpeed = new float[2];

        public static void Runner(int i, Vector3 at, float speed) { s_Runners[i] = at; s_RunnerSpeed[i] = speed; }

        /// <summary>The same measure for the dog and the fox. from is the one that worries most.</summary>
        public static float DreadOfRunners(Vector3 at, float calm, float loud, out Vector3 from)
        {
            float worst = 0f;
            from = at;
            for (int i = 0; i < s_Runners.Length; i++)
            {
                if (s_RunnerSpeed[i] < 0f) continue;
                float dread = Mathf.Lerp(calm, loud, s_RunnerSpeed[i] / 5f) / Mathf.Max(Vector3.Distance(at, s_Runners[i]), 0.3f);
                if (dread > worst) { worst = dread; from = s_Runners[i]; }
            }
            return worst;
        }

        /// <summary>True when a point is in the middle part of the picture, so the player can be said to look at it.</summary>
        public static bool InView(Vector3 at, float within)
        {
            Vector3 to = at - Eye;
            float d = to.magnitude;
            return Distance(at) < within && d > 0.05f && Vector3.Dot(to / d, EyeForward) > s_EyeCos;
        }

        /// <summary>In view, and no wall, hill or trunk before it.</summary>
        public static bool InSight(Vector3 at, float within)
        {
            if (!InView(at, within)) return false;
            Vector3 to = Eye - at;
            float d = to.magnitude;
            return d < 1.6f || !Physics.Linecast(at + to * (0.8f / d), Eye - to * (0.5f / d), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>True when the camera could see something of this size here. Used to come and go unseen.</summary>
        public static bool OnScreen(Vector3 at, float size = 2f)
        {
            Vector3 to = at - Eye;
            float d = to.magnitude;
            return d < size * 2f || (d < 160f && Vector3.Dot(to / d, EyeForward) > s_EyeCos * 0.62f - size / d);
        }
    }
}
