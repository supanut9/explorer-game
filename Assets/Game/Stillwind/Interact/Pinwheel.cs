using UnityEngine;

namespace Stillwind
{
    /// <summary>A paper windmill on a stick. It turns with the wind and faster with a finger.</summary>
    [DisallowMultipleComponent]
    public sealed class Pinwheel : Thing
    {
        Part rotor;
        Breeze wind;
        float speed, angle, best;
        Vector3 focus;
        System.Action spin;

        public override string Prompt => "Spin it";
        public override float Range => 1.6f;
        public override Vector3 Focus => transform.TransformPoint(focus);
        protected internal override float WakeRadius => 45f;

        void Start()
        {
            rotor = new Part(this, "rotor");
            Airy(rotor.T);
            if (rotor.Exists) focus = transform.InverseTransformPoint(rotor.T.position);
            else if (Measure(transform, transform, out Bounds b)) focus = b.center;
            angle = Mathf.Abs(transform.position.x * 37f) % 360f;
            best = Random.Range(0.8f, 1.2f);
        }

        public override void Interact(IPlayer player) => Touch(player, Focus + Vector3.down * 0.15f, spin ??= Spin); // the lowest sail, higher up no hand gets

        void Spin()
        {
            speed = Mathf.Min(speed + 1500f, 3600f);
            Sfx.Play("page_turn", Focus, 0.5f, 1.35f * Vary(), 16f);
            if (speed > 2800f) Fx.Play(FxKind.Sparkle, Focus, transform.forward, 0.6f);
        }

        protected override void Greet() => speed += 120f;
        public override void Bump(Vector3 point, Vector3 velocity) => Spin();

        protected override void Tick(float dt)
        {
            if (!rotor.Exists) return;
            wind.Step(transform.position, dt);
            // It catches the wind best from the front, but a pinwheel is not picky.
            float face = 0.35f + 0.65f * Mathf.Abs(Vector3.Dot(Wind.Direction, transform.forward));
            float goal = wind.Now * wind.Now * face * 900f * best;
            speed += (goal - speed) * Mathf.Min(1f, dt * (speed > goal ? 0.55f : 1.1f));
            angle = Mathf.Repeat(angle - speed * dt, 360f);
            rotor.Turn(Quaternion.AngleAxis(angle, Vector3.forward));
        }
    }
}
