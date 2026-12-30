using UnityEngine;

namespace Stillwind
{
    /// <summary>The little lamp that hangs on the backpack. It lights itself when the day ends, so nobody loses sight of the explorer in a dark forest.</summary>
    sealed class PackLamp
    {
        static readonly Vector3 s_Hook = new Vector3(0.152f, 0.92f, -0.175f); // beside the pack, in the pose the explorer was built in
        readonly Transform lamp, body;
        readonly Fire fire;
        readonly GlowSwitch glow;
        readonly Vector3 full;
        Vector3 was, speed, lean, leanSpeed;
        float level, wet, away;

        public PackLamp(Transform model, HumanRig rig)
        {
            body = model;
            lamp = new GameObject("Pack lamp").transform;
            lamp.SetParent(model, false);
            lamp.localPosition = s_Hook;
            Transform chest = rig.Bone("chest");
            if (chest != null) lamp.SetParent(chest, true);
            full = lamp.localScale;
            Shape("frame", "metal_brass", m =>
            {
                m.Lathe(12, new Vector2(0f, -0.104f), new Vector2(0.032f, -0.104f), new Vector2(0.034f, -0.094f), new Vector2(0.026f, -0.086f), new Vector2(0f, -0.086f));
                m.Lathe(12, new Vector2(0f, -0.036f), new Vector2(0.034f, -0.036f), new Vector2(0.032f, -0.030f), new Vector2(0.012f, -0.014f), new Vector2(0.006f, 0f), new Vector2(0f, 0.002f));
            });
            Shape("glass", "lamp_glow", m => m.Lathe(12, new Vector2(0.022f, -0.087f), new Vector2(0.029f, -0.072f), new Vector2(0.029f, -0.050f), new Vector2(0.022f, -0.035f)));
            glow = new GlowSwitch(lamp);
            fire = new Fire(lamp, new Vector3(0f, -0.078f, 0f), 0.05f, 1, 1.6f, 8.5f, 0.45f);
            Show(0f);
            was = lamp.position;
        }

        void Shape(string name, string slot, System.Action<PlayMesh> build)
        {
            var g = ThingShapes.Draw(name, PlayMesh.Get("Pack lamp " + name, build), ThingShapes.Paint(slot), lamp, true);
            g.transform.localPosition = Vector3.zero;
        }

        void Show(float to)
        {
            glow.Level = to;
            fire.Level = to;
        }

        /// <summary>hidden 0..1: put away with the backpack.</summary>
        public void Tick(float dt, bool swims, float hidden)
        {
            if (lamp == null) return;
            if (away != hidden) lamp.localScale = full * Mathf.Max(1f - (away = hidden), 0.001f);
            wet = swims ? 1.5f : wet - dt; // it needs a moment to burn again
            float dark = Mathf.Clamp01(1.15f - 1.7f * Clock.Daylight), goal = wet > 0f || hidden > 0.5f ? 0f : dark;
            if (level != goal)
            {
                if (level < 0.02f && goal > 0.5f && wet > -1f) Fx.Play(FxKind.Sparkle, fire.Where, Vector3.up, 0.25f);
                level = Mathf.MoveTowards(level, goal, dt * (goal < level && (swims || hidden > 0f) ? 6f : 0.8f));
                Show(level);
            }
            // it hangs: always upright, and it swings against every start and stop
            Vector3 now = lamp.position, v = dt > 0f ? (now - was) / dt : Vector3.zero, push = Vector3.ClampMagnitude(v - speed, 6f);
            was = now;
            speed = Vector3.Lerp(speed, v, 1f - Mathf.Exp(-9f * dt));
            leanSpeed += (-push * 5f - lean * 95f - leanSpeed * 6f) * Mathf.Min(dt, 0.033f);
            lean = Vector3.ClampMagnitude(lean + leanSpeed * Mathf.Min(dt, 0.033f), 0.6f);
            lamp.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.up - new Vector3(lean.x, 0f, lean.z)) * Quaternion.Euler(0f, body.eulerAngles.y, 0f);
            if (level <= 0f) return;
            fire.Away = body.right * 0.34f - body.forward * 0.30f + Vector3.up * 0.12f; // a hand's width from the pack it would burn it white
            fire.Follow();
        }

        public void Forget()
        {
            fire.Forget();
            if (lamp != null) Object.Destroy(lamp.gameObject);
        }
    }
}
