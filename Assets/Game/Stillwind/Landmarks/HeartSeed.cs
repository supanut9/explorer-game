using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The seed that floats in the hollow of the old tree. A hand on it, and the whole tree answers.</summary>
    public sealed class HeartSeed : Interactable
    {
        GiantTree tree;
        LandmarkTouch touch;
        Action arrived, beat;
        float again;

        public override string Prompt => tree != null && tree.IsAwake ? "Feel the heart beat" : "Touch the seed";
        public override float Range => 2.9f;
        public override Vector3 Focus => tree != null ? tree.Heart : transform.position;
        public override bool Available => base.Available && tree != null && !touch.Waiting && Time.time > again;

        internal void Bind(GiantTree owner) => tree = owner;

        public override void Interact(IPlayer player) => touch.Begin(player, Focus, arrived ??= () => touch.Arrive(), beat ??= Beat);

        void Beat()
        {
            again = Time.time + (tree.IsAwake ? 1.2f : 4.5f); // first the lights answer
            tree.Beat();
        }

        void Update() => touch.Tick();
    }

    /// <summary>The seed hangs at the height of a face. When the view turns round inside the hollow and it comes between the lens and the explorer,
    /// it goes as a whole, not with a hole in it. As long as somebody looks at it, it stays.</summary>
    [DefaultExecutionOrder(45), DisallowMultipleComponent, AddComponentMenu("")] // after the camera has moved
    sealed class SeedFade : MonoBehaviour
    {
        const float Wide = 0.62f, Low = 0.66f, Tall = 1.2f;
        BodyFade fade;
        float left = 1f;
        Vector3 last;

        /// <summary>How much of it is drawn, for tests.</summary>
        internal float Left => left;

        void LateUpdate()
        {
            Camera lens = Cam.Rig?.Camera;
            if (lens == null) return;
            Vector3 seed = transform.position, eye = lens.transform.position;
            float to = 1f, far = (eye - seed).magnitude;
            bool cut = (eye - last).sqrMagnitude > 4f;
            last = eye;
            if (far < 7f && (Veil.Shown || Game.Mode == GameMode.Film && left < 1f) && Player.Exists) // as in PersonFade
            {
                to = RigMath.Smooth(0.75f, 1.15f, far);
                bool shown = Cam.Rig is CameraRig { Shows: true } rig && (rig.Shown - seed).sqrMagnitude < 1f;
                if (!shown && (Hides(eye, 1.32f) || Hides(eye, 0.95f))) to = 0f;
            }
            if (to >= 1f && left >= 1f) return;
            float dt = cut ? 1f : Mathf.Min(Time.timeScale < 0.9f ? Time.unscaledDeltaTime : Time.deltaTime, 0.1f); // in a photograph time stands almost still
            left = Mathf.MoveTowards(left, to, dt / (to < left ? 0.22f : 0.4f));
            fade ??= new BodyFade(GetComponentsInChildren<Renderer>(true));
            fade.Show(left);
        }

        bool Hides(Vector3 eye, float high) => RigMath.Beside(eye, Player.Current.Position + new Vector3(0f, high, 0f), transform.position + new Vector3(0f, -Low, 0f), Tall) < Wide;

        void OnDisable()
        {
            left = 1f;
            fade?.Show(1f);
        }

        void OnDestroy() => fade?.Forget();
    }
}
