using UnityEngine;

namespace Stillwind
{
    /// <summary>Five tubes that touch when the wind moves them, each with its own note. A hand brushed along them plays a run.</summary>
    [DisallowMultipleComponent]
    public sealed class WindChime : Thing
    {
        const int Tubes = 5;
        const float Beat = 0.11f; // from one tube to the next
        static readonly string[] s_Notes = { "chime_1", "chime_2", "chime_3", "chime_4", "chime_5", "chime_6" };

        readonly Part[] tube = new Part[Tubes];
        readonly Vector2[] x = new Vector2[Tubes], v = new Vector2[Tubes];
        readonly float[] quiet = new float[Tubes];
        Vector3 focus, first, last; // where the hand meets the outer tubes
        Breeze wind;
        float brush = -1f;
        bool back;
        Vector2 stroke;
        System.Action touch;
        System.Func<Vector3> along;

        public override string Prompt => "Ring the wind chimes";
        public override float Range => 1.8f;
        public override Vector3 Focus => transform.TransformPoint(focus);
        protected internal override float WakeRadius => 34f;

        void Start()
        {
            for (int i = 0; i < Tubes; i++) { tube[i] = new Part(this, "tube_" + (i + 1)); Airy(tube[i].T); }
            if (Measure(transform, transform, out Bounds box)) focus = new Vector3(box.center.x, Mathf.Min(box.center.y, 1.7f), box.center.z);
            first = last = focus;
            if (!tube[0].Exists || !tube[Tubes - 1].Exists || !Measure(tube[0].T, transform, out Bounds a) || !Measure(tube[Tubes - 1].T, transform, out Bounds b)) return;
            // The lower ends are what somebody of a metre and a half gets hold of.
            float low = Mathf.Clamp(Mathf.Max(a.min.y, b.min.y) + 0.05f, 1f, 1.3f);
            first = new Vector3(Mathf.Lerp(a.center.x, b.center.x, 0.18f), low, Mathf.Lerp(a.center.z, b.center.z, 0.18f));
            last = new Vector3(Mathf.Lerp(a.center.x, b.center.x, 0.82f), low, Mathf.Lerp(a.center.z, b.center.z, 0.82f));
            focus = (first + last) * 0.5f;
        }

        Vector3 Hand(float k) => transform.TransformPoint(Vector3.Lerp(back ? last : first, back ? first : last, k));
        Vector3 Along() => Hand(brush < 0f ? 1f : Mathf.Clamp01(brush / (Beat * (Tubes - 1))));

        public override void Interact(IPlayer player)
        {
            // Begins at the near end.
            back = (player.Position - transform.TransformPoint(last)).sqrMagnitude < (player.Position - transform.TransformPoint(first)).sqrMagnitude;
            Vector3 near = Hand(0.1f);
            Touch(player, near + Flat(near - player.Position).normalized * 0.12f, touch ??= Brush); // a little behind the tubes, or the arm is too short for the far ones
        }

        void Brush()
        {
            brush = 0f;
            Vector3 way = Player.Exists ? Flat(Focus - Player.Current.Position).normalized : transform.forward;
            way = transform.InverseTransformDirection(way);
            stroke = new Vector2(way.x, way.z);
            if (Player.Exists) Player.Current.Stroke(along ??= Along, Beat * Tubes + 0.35f);
        }

        protected override void Greet() { v[2] += new Vector2(0.5f, 0.3f); }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            Vector3 l = transform.InverseTransformDirection(velocity);
            stroke = new Vector2(l.x, l.z).normalized;
            brush = 0f;
        }

        void Ring(int i, float loud)
        {
            if (Time.time < quiet[i] || loud < 0.04f) return;
            quiet[i] = Time.time + 0.22f;
            Vector3 at = tube[i].Exists ? tube[i].T.position : Focus;
            Sfx.Play(s_Notes[i], at, Mathf.Clamp01(loud), 1f, 30f);
        }

        protected override void Tick(float dt)
        {
            wind.Step(transform.position, dt);
            if (brush >= 0f)
            {
                int before = (int)(brush / Beat);
                brush += dt;
                int now = Mathf.Min(Tubes, (int)(brush / Beat));
                for (int k = before == 0 && brush - dt <= 0f ? 0 : before + 1; k <= now && k < Tubes; k++)
                {
                    int i = back ? Tubes - 1 - k : k;
                    v[i] += stroke * 3.4f;
                    Ring(i, 0.65f);
                }
                if (now >= Tubes) brush = -1f;
            }
            Vector3 l = transform.InverseTransformDirection(Wind.Direction);
            var way = new Vector2(l.x, l.z);
            float gust = wind.Now * wind.Now * 5.5f, t = Time.time;
            for (int i = 0; i < Tubes; i++)
            {
                // The same gust reaches each tube a moment later, and never quite the same way.
                float own = Mathf.PerlinNoise(t * 1.3f + i * 0.37f, i * 5.1f), side = Mathf.PerlinNoise(i * 3.3f, t * 0.9f) - 0.5f;
                Vector2 blow = way * (gust * own) + new Vector2(-way.y, way.x) * (gust * side);
                v[i] += (blow - x[i] * (26f + i * 3.5f) - v[i] * 0.55f) * dt;
                x[i] += v[i] * dt;
                float far = x[i].magnitude;
                if (far > 0.13f && Vector2.Dot(x[i], v[i]) > 0f)
                {
                    // It meets its neighbour, both sound, and it swings back.
                    float hit = v[i].magnitude;
                    int j = (i + 1) % Tubes;
                    Ring(i, hit * 0.42f - 0.05f);
                    v[j] += v[i] * 0.5f;
                    v[i] *= -0.45f;
                    x[i] *= 0.13f / far;
                }
                tube[i].Turn(Quaternion.Euler(-x[i].y * Mathf.Rad2Deg, 0f, x[i].x * Mathf.Rad2Deg));
            }
        }
    }
}
