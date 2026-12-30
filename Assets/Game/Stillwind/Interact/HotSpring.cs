using UnityEngine;

namespace Stillwind
{
    /// <summary>The warm pool on the mountain. Sit on the rim with both feet in the water, or in the water where there is no
    /// rim to sit on. Put it on the pool or on an empty marker in its middle.</summary>
    public sealed class HotSpring : Seat
    {
        [Tooltip("From the middle of the pool to its edge, in metres.")] public float radius = 3.6f;

        ISoundLoop warm;
        float steam, toes, water, sigh;
        bool pool;
        string sound;
        static readonly int s_Fall = Shader.PropertyToID("_Fall");
        LineRenderer stream;
        float drops;

        public override string Prompt => "Warm your feet";
        public override float Range => 1.7f;
        protected internal override float WakeRadius => 60f;
        protected override string SitSound => "splash_small";
        public override Vector3 Focus
        {
            get
            {
                if (!pool) return base.Focus;
                Vector3 to = Flat(Player.Exists ? Player.Current.Position - transform.position : transform.forward);
                return new Vector3(transform.position.x, water, transform.position.z) + to.normalized * (radius * 0.9f) + Vector3.up * 0.4f;
            }
        }

        protected override void Start()
        {
            Solid(transform);
            pool = places == null || places.Length == 0;
            if (!pool) { base.Start(); water = transform.position.y; }
            else if (Island.Ready && WaterSurface.TryGet(transform.position + Vector3.up * 0.3f, out float h, out _)) water = h;
            else water = transform.position.y + 0.55f;
            sound = ThingShapes.Sound("hot_spring", "lake_lap");
        }

        protected override void Choose(Vector3 from, out Vector3 at, out float yaw)
        {
            if (!pool) { base.Choose(from, out at, out yaw); return; }
            Vector3 c = transform.position, to = Flat(from - c);
            to = to.sqrMagnitude > 0.05f ? to.normalized : transform.forward;
            yaw = Yaw(-to);
            pose = PlayerPose.SitBench;
            // Feel along the edge for a plank or a stone about level with the water, with room for two feet in front of it, and nothing in the way of the rest.
            bool any = false;
            Vector3 spare = default;
            float spareYaw = 0f;
            for (int k = 0; k < 9; k++)
            {
                Vector3 way = Quaternion.Euler(0f, (k + 1) / 2 * (k % 2 == 0 ? 9f : -9f), 0f) * to;
                for (float r = radius - 0.6f; r < radius + 1f; r += 0.12f)
                {
                    Vector3 p = c + way * r;
                    p.y = water + 0.1f;
                    if (!Stand(p, out at, null, 0.7f, 0.25f) || at.y < water - 0.08f) continue;
                    Vector3 toes = c + way * (r - 0.35f);
                    toes.y = water - 0.22f;
                    if (Physics.CheckSphere(toes, 0.11f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) break; // a step or a rock: try a little beside it
                    at = c + way * (r + 0.12f) + Vector3.up * (at.y - c.y);
                    yaw = Yaw(-way);
                    if (Roomy(at, way)) return;
                    if (!any) { any = true; spare = at; spareYaw = yaw; }
                    break;
                }
            }
            if (any) { at = spare; yaw = spareYaw; return; }
            pose = PlayerPose.SitGround;
            at = c + to * (radius - 0.9f);
            at.y = Island.Ready ? Mathf.Max(Island.Height(at.x, at.z), water - 0.6f) : c.y;
        }

        /// <summary>Room for a sitting person and what they have on their back: towels, stools and buckets stay where they are.</summary>
        static bool Roomy(Vector3 seat, Vector3 back)
        {
            Transform self = Player.Exists ? Player.Current.Root : null;
            foreach (var c in Physics.OverlapCapsule(seat + Vector3.up * 0.5f, seat + back * 0.4f + Vector3.up * 0.5f, 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!Mine(c.transform, self)) return false;
            return true;
        }

        protected override void SatDown(IPlayer player)
        {
            Vector3 p = new Vector3(Anchor.position.x, water, Anchor.position.z);
            Fx.Play(FxKind.Splash, p, Vector3.up, 0.5f);
            Fx.Ripple(p, 0.7f, 0.8f);
            Progress.Discover("hot_spring");
            sigh = 2.5f;
        }

        protected override void Sitting(float dt)
        {
            if (sigh > 0f && (sigh -= dt) <= 0f) Hud.Screen?.Caption("Warm. Every toe agrees.", 3.5f);
            if ((toes -= dt) > 0f) return;
            toes = Random.Range(0.7f, 1.9f);
            Vector3 p = Anchor.position + Anchor.forward * (pose == PlayerPose.SitBench ? 0.42f : 0.7f) + Anchor.right * Random.Range(-0.18f, 0.18f);
            p.y = water;
            Fx.Ripple(p, 0.3f, 0.35f);
        }

        protected override void Live(float dt)
        {
            if (warm == null) { warm = Sfx.Loop(sound, transform, 0.55f, 22f); warm.Pitch = 1.2f; }
            if (pool) Run(dt);
            if ((steam -= dt) > 0f) return;
            steam = Random.Range(0.22f, 0.4f);
            Vector2 d = Random.insideUnitCircle * (radius * 0.85f);
            Vector3 p = new Vector3(transform.position.x + d.x, water + 0.05f, transform.position.z + d.y);
            Fx.Play(FxKind.Smoke, p, Vector3.up + Wind.Direction * (Wind.Strength * 0.5f), 1.1f, new Color(1f, 1f, 1f, 0.32f));
        }

        // The wooden spout at the back of the model: warm water runs along it and falls into the pool.
        void Run(float dt)
        {
            const int points = 10;
            if (stream == null)
            {
                stream = ThingShapes.Line("Stream", transform, "paper", 0.19f, points);
                Material water = PlayMesh.Look("Pour");
                if (water != null) stream.sharedMaterial = water;
                stream.textureMode = LineTextureMode.Stretch; // SwPour.shader reads how far down it is
                stream.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.30f, 0.66f), new Keyframe(0.75f, 0.62f), new Keyframe(1f, 0.85f)); // it draws together as it falls, and spreads where it lands
            }
            Vector3 lip = transform.TransformPoint(new Vector3(-0.5f, 1.545f, -(radius - 0.66f))), way = transform.forward * 0.62f;
            float down = Mathf.Max(lip.y - water, 0.1f), falls = (Mathf.Sqrt(0.6f * 0.6f + 2f * 9.8f * down) - 0.6f) / 9.8f, now = Time.time;
            float length = 0f;
            Vector3 last = default;
            for (int i = 0; i < points; i++)
            {
                float t = (i - 1f) / (points - 2f) * falls; // the first one still lies in the spout
                Vector3 p = lip + way * t + Vector3.down * (Mathf.Max(t, 0f) * (0.6f + 4.9f * t));
                float loose = 0.012f * Mathf.Max(t, 0f) / falls;
                p += transform.right * (loose * Mathf.Sin(now * 17f - i * 1.9f)) + transform.forward * (loose * Mathf.Sin(now * 13f - i * 2.7f));
                stream.SetPosition(i, p);
                if (i > 0) length += Vector3.Distance(p, last);
                last = p;
            }
            if (stream.sharedMaterial.HasProperty(s_Fall)) stream.sharedMaterial.SetVector(s_Fall, new Vector4(length, Vector3.Distance(stream.GetPosition(0), stream.GetPosition(1)), 0.85f, 0f));
            if ((drops -= dt) > 0f) return;
            drops = Random.Range(0.16f, 0.30f);
            Vector3 at = lip + way * falls + transform.right * Random.Range(-0.05f, 0.05f);
            at.y = water;
            Fx.Ripple(at, 0.45f, 0.5f);
            Fx.Play(FxKind.Splash, at, Vector3.up, 0.12f);
        }

        protected internal override void FellAsleep() { warm?.Dispose(); warm = null; }
        protected override void OnDisable() { FellAsleep(); base.OnDisable(); }
    }
}
