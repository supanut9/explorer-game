using UnityEngine;

namespace Stillwind
{
    /// <summary>The wheel of the watermill. It is heavy: when the river comes back it creaks, gives, and slowly finds the pace of the
    /// water. Goes on the watermill model (child: wheel).</summary>
    public sealed class WaterWheel : MonoBehaviour
    {
        const float Full = 44f;
        LandmarkPart wheel;
        Vector3 axis, flow;
        float sign = 1f, radius, turn, speed, splashAt, creakAt, surge, at;
        bool settle;

        /// <summary>Degrees per second.</summary>
        public float Speed => speed;
        internal Vector3 Hub => wheel != null ? wheel.Pivot : transform.position;

        void OnEnable() => Progress.Reset += Restore;
        void OnDisable() => Progress.Reset -= Restore;
        // The dam sets the river on the same signal, maybe after this, so the wheel looks at it in its next frame.
        void Restore() => settle = true;

        void Start()
        {
            wheel = new LandmarkPart(transform, "wheel", this).Moves();
            axis = LandmarkPart.ThinAxis(wheel.Box);
            radius = Mathf.Max(wheel.Box.extents.y, 1f);
            var river = LandmarkRiver.Find();
            at = river != null ? river.Near(Hub) : 0f;
            flow = river != null ? river.Along(at) : transform.forward;
            // The lowest paddles go with the water.
            sign = Vector3.Dot(Vector3.Cross(transform.rotation * axis, Vector3.down), flow) >= 0f ? 1f : -1f;
            speed = Goal;
        }

        /// <summary>A swell comes down the river, and for a moment the wheel is in a hurry.</summary>
        internal void Surge()
        {
            surge = 1f;
            Sfx.Play("wood_creak", Hub, 0.4f, 0.78f, 45f);
            Fx.Play(FxKind.SplashBig, Hub + Vector3.down * radius + flow * 0.4f, Vector3.up + flow, 0.9f);
        }

        // It turns when the water reaches it, not when the gate opens far up the valley.
        float Goal => Full * LandmarkMath.Span(RiverCourse.Current != null ? RiverCourse.Current.FillAt(at) : Island.RiverFill, 0.30f, 0.92f);

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f), goal = Goal;
            if (settle) { settle = false; speed = goal; surge = 0f; }
            if (dt <= 0f || !wheel.Exists || goal <= 0f && speed < 0.01f) return;
            if (speed < 0.5f && goal > 2f) Sfx.Play("wood_creak", Hub, 1f, 0.7f, 60f);
            surge = LandmarkMath.Damp(surge, 0f, 0.3f, dt);
            speed = LandmarkMath.Damp(speed, goal * (1f + 0.45f * surge + 0.06f * LandmarkMath.Wander(Time.time * 0.3f, 5f)), 0.55f, dt);
            turn = Mathf.Repeat(turn + speed * dt, 360f);
            var rig = Cam.Rig;
            float far = rig != null && rig.Camera != null ? Vector3.Distance(rig.Camera.transform.position, Hub) : 0f;
            if (far > 320f) return;
            wheel.Turn(Quaternion.AngleAxis(turn * sign, axis));
            if (far > 65f || speed < 6f) return;

            float now = Time.time, k = speed / Full;
            var foot = Hub + Vector3.down * radius;
            if (WaterSurface.TryGet(foot, out float level, out _) && level > foot.y - 1.2f) foot.y = Mathf.Max(level, foot.y);
            if (now > splashAt)
            {
                splashAt = now + 0.24f / Mathf.Max(k, 0.25f);
                Fx.Play(FxKind.Splash, foot + flow * Random.Range(0.1f, 0.9f) + transform.rotation * axis * Random.Range(-0.4f, 0.4f), Vector3.up + flow * 0.8f, 0.5f + 0.5f * k);
                Fx.Ripple(foot + flow * 0.8f, 0.9f, 0.7f * k);
            }
            if (now > creakAt)
            {
                creakAt = now + Random.Range(2.4f, 4.5f);
                Sfx.Play("wood_creak", Hub, 0.28f, Random.Range(0.68f, 0.82f), 36f);
            }
        }
    }
}
