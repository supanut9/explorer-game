using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A boat on its mooring. It rides the waves, turns a little with the wind, creaks, and drifts back after a push.
    /// Origin at the waterline, bow toward +Z.</summary>
    [DisallowMultipleComponent]
    public sealed class Moored : Thing
    {
        Vector3 home, half = new Vector3(1f, 0.6f, 3f);
        Vector2 slide, slideV;
        Sway rise, pitch, roll, turn;
        Breeze wind;
        float yaw, creak, own;
        const float Rope = 1.5f;
        bool afloat;
        System.Action push;

        public override string Prompt => "Push the boat";
        public override bool Available => base.Available && afloat;
        public override float Range => 2f;
        protected internal override float WakeRadius => 150f;

        /// <summary>The nearest bit of rail.</summary>
        public override Vector3 Focus
        {
            get
            {
                Vector3 p = transform.InverseTransformPoint(Player.Exists ? Player.Current.Position : transform.position);
                return transform.TransformPoint(new Vector3(Mathf.Clamp(p.x, -half.x, half.x), half.y, Mathf.Clamp(p.z, -half.z * 0.75f, half.z * 0.75f)));
            }
        }

        void Start()
        {
            home = transform.position;
            yaw = transform.eulerAngles.y;
            own = Mathf.Repeat(home.x * 0.37f + home.z * 0.21f, 1f) * 20f;
            if (Measure(transform, transform, out Bounds box)) half = new Vector3(Mathf.Clamp(box.extents.x, 0.5f, 1.6f), Mathf.Clamp(box.max.y, 0.3f, 0.75f), Mathf.Clamp(box.extents.z, 1f, 4f));
            afloat = !Island.Ready || WaterSurface.TryGet(home, out _, out _);
            if (afloat) Bodied(transform);
            Thin();
        }

        // Sail and mast thin out where they stand between the eye and the player, like leaves do.
        void Thin()
        {
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                var paint = r.sharedMaterials;
                for (int i = 0; i < paint.Length; i++)
                {
                    if (paint[i] == null || paint[i].shader.name != "Stillwind/Prop") continue;
                    if (!s_Thin.TryGetValue(paint[i], out Material m) || m == null)
                    {
                        s_Thin[paint[i]] = m = new Material(paint[i]) { name = paint[i].name + " thin" };
                        m.EnableKeyword("_UNVEIL");
                        m.SetFloat(s_From, s_Rail = transform.position.y + 0.62f); // the hull stays, or one would see the water through it
                    }
                    paint[i] = m;
                }
                r.sharedMaterials = paint;
            }
        }
        static readonly Dictionary<Material, Material> s_Thin = new Dictionary<Material, Material>();
        static readonly int s_From = Shader.PropertyToID("_UnveilFrom");
        static float s_Rail;
        static bool s_Swum;

        // Whoever swims beside it is seen through the hull as well (Veil.Yields).
        static void Hull()
        {
            bool swum = Player.Exists && Player.Current.State == MoveState.Swim;
            if (swum == s_Swum) return;
            s_Swum = swum;
            foreach (Material m in s_Thin.Values) if (m != null) m.SetFloat(s_From, swum ? -1000f : s_Rail);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Thin.Clear(); s_Swum = false; }

        public override void Interact(IPlayer player) => Touch(player, Focus, push ??= Push);

        void Push()
        {
            if (!Player.Exists) return;
            Vector3 way = Flat(Focus - Player.Current.Position).normalized, wet = Focus + way * (half.x * 2f);
            Shove(way * 1.3f);
            Sfx.Play("wood_creak", Focus, 0.7f, 0.75f * Vary(), 28f);
            Fx.Play(FxKind.Splash, new Vector3(wet.x, home.y, wet.z), way * 0.6f + Vector3.up, 0.8f);
            Fx.Ripple(new Vector3(transform.position.x, home.y, transform.position.z), half.x * 2f, 0.6f);
        }

        void Shove(Vector3 world)
        {
            slideV += new Vector2(world.x, world.z);
            Vector3 l = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * world;
            roll.V -= l.x * 0.5f;
            pitch.V += l.z * 0.2f;
            turn.V += l.x * 0.12f;
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            Shove(Vector3.ClampMagnitude(Flat(velocity) * 0.3f, 1.2f));
            Sfx.Play("foot_wood", point, Mathf.Clamp01(velocity.magnitude * 0.12f), 0.6f, 30f);
        }

        protected override void Greet() => roll.V += 0.05f;

        protected override void Tick(float dt)
        {
            Hull();
            if (!afloat || !WaterSurface.TryGet(home, out float mid, out _)) return;
            wind.Step(home, dt);
            float heading = yaw + turn.X * Mathf.Rad2Deg;
            Vector3 p = home + new Vector3(slide.x, 0f, slide.y);
            Quaternion q = Quaternion.Euler(0f, heading, 0f);
            Vector3 bow = q * Vector3.forward * (half.z * 0.8f), side = q * Vector3.right * half.x;
            float f = Level(p + bow, mid), b = Level(p - bow, mid), r = Level(p + side, mid), l = Level(p - side, mid);
            rise.Step(dt, 16f, 5f, ((f + b + r + l) * 0.25f - home.y) * 16f);
            pitch.Step(dt, 12f, 3f, Mathf.Atan2(f - b, half.z * 1.6f) * 12f);
            roll.Step(dt, 7f, 1.1f, Mathf.Atan2(r - l, half.x * 2f) * 7f + Vector3.Dot(Wind.Direction, side) * wind.Now * 0.06f);
            turn.Step(dt, 0.5f, 0.5f, (Mathf.PerlinNoise(Time.time * 0.07f, own) - 0.5f) * 0.12f * (0.4f + wind.Now));
            slideV += (-slide * 0.7f - slideV * 0.8f + new Vector2(Wind.Direction.x, Wind.Direction.z) * (wind.Now * 0.12f)) * dt;
            slide += slideV * dt;
            if (slide.sqrMagnitude > Rope * Rope) { Vector2 off = slide.normalized; slide = off * Rope; slideV -= off * Mathf.Max(Vector2.Dot(slideV, off), 0f); } // the rope is taut
            float sway = Mathf.Clamp(roll.X, -0.3f, 0.3f), nod = Mathf.Clamp(pitch.X, -0.25f, 0.25f);
            transform.SetPositionAndRotation(new Vector3(p.x, home.y + rise.X, p.z), q * Quaternion.Euler(-nod * Mathf.Rad2Deg, 0f, sway * Mathf.Rad2Deg));

            creak -= dt * (0.4f + Mathf.Abs(roll.V) * 6f);
            if (creak > 0f) return;
            creak = Random.Range(2.5f, 6f);
            Sfx.Play(Random.value < 0.6f ? "rope_creak" : "wood_creak", transform.position + Vector3.up, 0.22f, 0.8f * Vary(0.1f), 24f);
        }

        static float Level(Vector3 p, float other) => WaterSurface.TryGet(p, out float h, out _) ? Mathf.Clamp(h, other - 0.8f, other + 0.8f) : other;
        protected internal override void StartOver() { slide = slideV = Vector2.zero; rise = pitch = roll = turn = default; }
    }
}
