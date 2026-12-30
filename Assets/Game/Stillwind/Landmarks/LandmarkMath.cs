using UnityEngine;

namespace Stillwind
{
    /// <summary>Easing and small-motion maths the landmarks share.</summary>
    internal static class LandmarkMath
    {
        /// <summary>0..1 with a soft start and a soft end.</summary>
        public static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        /// <summary>Soft 0..1 while t runs from one moment to another.</summary>
        public static float Span(float t, float from, float to) => Smooth((t - from) / Mathf.Max(to - from, 1e-4f));
        public static float EaseOut(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }
        public static float EaseIn(float t) { t = Mathf.Clamp01(t); return t * t; }
        /// <summary>0..1, shooting a little past the end before it settles.</summary>
        public static float Overshoot(float t) { t = Mathf.Clamp01(t) - 1f; return 1f + t * t * (2.70158f * t + 1.70158f); }

        public static float Damp(float from, float to, float rate, float dt) => Mathf.Lerp(from, to, 1f - Mathf.Exp(-rate * dt));
        public static Vector3 Damp(Vector3 from, Vector3 to, float rate, float dt) => Vector3.Lerp(from, to, 1f - Mathf.Exp(-rate * dt));

        /// <summary>A slow value between about -1 and 1 that never visibly repeats.</summary>
        public static float Wander(float t, float seed) => (Mathf.PerlinNoise(t + seed * 3.71f, seed * 17.31f + 3.7f) - 0.5f) * 2f;

        public static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        /// <summary>Compass heading of a direction in degrees, 0 = north (+Z), 90 = east (+X).</summary>
        public static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        public static Vector3 FromYaw(float degrees) { float a = degrees * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); }
        public static float FlatDistance(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return Mathf.Sqrt(x * x + z * z); }

        static readonly RaycastHit[] s_Hits = new RaycastHit[12];

        /// <summary>Height of the floor under a point: planks, stones or the ground, whichever is highest below it. The player does not count as floor.</summary>
        public static float Floor(Vector3 p, float above = 0.9f, float below = 3f)
        {
            float ground = Island.Ready ? Island.Height(p.x, p.z) : p.y;
            float best = ground > p.y + above ? p.y - below : ground;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * above, Vector3.down, s_Hits, above + below, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var me = Player.Exists ? Player.Current.Root : null;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.normal.y < 0.5f || h.point.y <= best || h.collider == null) continue;
                if (me != null && h.collider.transform.IsChildOf(me)) continue;
                best = h.point.y;
            }
            return best;
        }
    }

    /// <summary>Feels when a gust arrives at a place: the wind there is clearly stronger than it was a moment ago.</summary>
    internal struct LandmarkGust
    {
        float usual, next;

        /// <summary>0 nothing new, up to 1 for a strong gust. Rests for some seconds after each one.</summary>
        public float Feel(Vector3 at, float dt, float restFrom, float restTo)
        {
            float wind = Wind.GustAt(at);
            if (usual <= 0f) usual = wind;
            float more = wind - usual * 1.2f;
            usual = LandmarkMath.Damp(usual, wind, 0.4f, dt);
            if (more < 0.05f || Time.time < next) return 0f;
            next = Time.time + Random.Range(restFrom, restTo);
            return Mathf.Clamp01(0.3f + more * 2.2f);
        }
    }

    /// <summary>A number on a spring. Ropes, levers and lights use it so that nothing ever snaps.</summary>
    internal struct LandmarkSpring
    {
        public float Value, Speed;

        public void Step(float target, float stiffness, float damping, float dt)
        {
            // Two half steps keep stiff springs calm when the frame rate drops.
            dt *= 0.5f;
            for (int i = 0; i < 2; i++)
            {
                Speed += ((target - Value) * stiffness - Speed * damping) * dt;
                Value += Speed * dt;
            }
        }

        public void Set(float value) { Value = value; Speed = 0f; }
    }

    /// <summary>The player reaches for something, and what follows happens when the hand arrives, or a moment later if the arm is busy.</summary>
    internal struct LandmarkTouch
    {
        System.Action then;
        float by;

        public bool Waiting => then != null;

        public void Begin(IPlayer player, Vector3 point, System.Action arrived, System.Action what)
        {
            then = what;
            by = Time.time + 0.55f;
            player.Reach(point, arrived);
        }

        public void Tick() { if (then != null && Time.time > by) Arrive(); }

        public void Arrive() { var a = then; then = null; a?.Invoke(); }

        public void Forget() => then = null;
    }

    /// <summary>Not everybody can keep a key down for seconds. Whoever only taps it keeps hold until the next tap, a jump or a step away. And whoever is told
    /// to hold the key, and does so after that first tap, holds it like everybody else.</summary>
    internal struct Grasp
    {
        const float Short = 0.35f;
        float pressed, away;
        bool stood;
        public bool Tapped { get; private set; }

        /// <summary>Do the hands still hold on? since: how many seconds ago they took hold.</summary>
        public bool Holds(IPlayer p, float since, float dt)
        {
            bool down = p.InteractHeld;
            if (!Tapped)
            {
                if (!down && since < Short) Tapped = true;
                return down || Tapped;
            }
            bool steers = p.RawInput.sqrMagnitude > 0.25f;
            stood |= !steers; // a direction that was held already when the hands took hold does not count
            away = steers && stood ? away + dt : 0f;
            if (p.JumpPressed || away > 0.25f) return false;
            if (!down) return pressed <= 0f;
            pressed += dt;
            if (pressed > Short) Tapped = false;
            return true;
        }
    }

    /// <summary>Where a person stands while holding on to something. It starts where the player is and glides to its place, so nobody
    /// snaps into position. For seated poses the anchor is the seat, half a metre above the feet.</summary>
    internal sealed class LandmarkStand
    {
        public readonly Transform Anchor, HandR, HandL;
        Vector3 from;
        Quaternion turned;
        float time = 1f, seconds = 0.4f;

        public bool Arrived => time >= 1f;

        public LandmarkStand(Transform parent)
        {
            Anchor = New("Stand here", parent);
            HandR = New("Right hand", parent);
            HandL = New("Left hand", parent);
        }

        static Transform New(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        public void Take(IPlayer player, PlayerPose pose, bool hands = true, float glide = 0.4f)
        {
            if (hands) HandItem.PutAway(); // nobody hauls a rope with an apple in the hand
            bool upright = pose == PlayerPose.Stand || pose == PlayerPose.Push || pose == PlayerPose.PullLever || pose == PlayerPose.Crouch;
            var ahead = LandmarkMath.Flat(player.Forward);
            from = player.Position + Vector3.up * (upright ? 0f : 0.5f);
            turned = ahead.sqrMagnitude > 0.01f ? Quaternion.LookRotation(ahead) : Anchor.rotation;
            time = 0f;
            seconds = glide;
            Anchor.SetPositionAndRotation(from, turned);
            player.Attach(pose, Anchor, hands ? HandR : null, hands ? HandL : null);
        }

        /// <summary>Call every frame with where the body belongs now.</summary>
        public void Move(Vector3 to, Quaternion facing, float dt)
        {
            if (time < 1f)
            {
                time = Mathf.Min(1f, time + dt / Mathf.Max(seconds, 0.01f));
                float e = LandmarkMath.Smooth(time);
                to = Vector3.Lerp(from, to, e);
                facing = Quaternion.Slerp(turned, facing, e);
            }
            Anchor.SetPositionAndRotation(to, facing);
        }
    }
}
