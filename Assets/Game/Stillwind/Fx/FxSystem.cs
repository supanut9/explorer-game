using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Every one-shot effect: puffs of dust, falling leaves, splashes, sparkles. Built from code, one particle system per kind.</summary>
    [DefaultExecutionOrder(-90)]
    public sealed class FxSystem : MonoBehaviour, IFx
    {
        sealed class Kind { public ParticleSystem ps; public float size, speed; public int count; public Color color; public Kind also; public float lift; }

        readonly Kind[] m_Kinds = new Kind[System.Enum.GetValues(typeof(FxKind)).Length];
        readonly List<Material> m_Paints = new List<Material>();
        WindZone m_Wind;
        Texture2D m_Heart, m_Note;

        void OnEnable()
        {
            Fx.Backend = this;
            var w = new GameObject("Wind for particles") { hideFlags = HideFlags.DontSave };
            w.transform.SetParent(transform, false);
            m_Wind = w.AddComponent<WindZone>();
            m_Wind.mode = WindZoneMode.Directional;
            m_Wind.windPulseFrequency = 0.12f;
            Build();
        }

        void OnDisable()
        {
            if (ReferenceEquals(Fx.Backend, this)) Fx.Backend = null;
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            foreach (var m in m_Paints) Destroy(m);
            m_Paints.Clear();
            if (m_Heart != null) Destroy(m_Heart);
            if (m_Note != null) Destroy(m_Note);
        }

        void Update()
        {
            m_Wind.transform.rotation = Quaternion.LookRotation(Wind.Direction);
            m_Wind.windMain = Wind.Strength * 1.7f;
            m_Wind.windTurbulence = Wind.Strength * 0.9f;
        }

        void Build()
        {
            // Dust, sand and snow: a few thin puffs that open while they are left behind, and some grains that fall back at once.
            Set(FxKind.Dust, New("dust_atlas", 2, 0f, 8, 0.38f, 1.15f, 1.25f, new Color(0.90f, 0.79f, 0.64f, 0.86f), grow: 2.6f, gravity: -0.02f, cone: 72f, radius: 0.12f, drag: 2.8f, wind: 0.5f, spin: 32f, wisp: 1f));
            Add(FxKind.Dust, New("soft_dot", 1, 0f, 5, 0.030f, 1.9f, 0.5f, new Color(0.56f, 0.46f, 0.35f, 0.8f), grow: 0.8f, gravity: 0.9f, cone: 58f, radius: 0.08f, drag: 0.5f, wind: 0.1f));
            Set(FxKind.Sand, New("dust_atlas", 2, 0f, 9, 0.35f, 1.15f, 1.0f, new Color(0.88f, 0.74f, 0.53f, 0.90f), grow: 2.4f, gravity: 0.03f, cone: 66f, radius: 0.10f, drag: 2.8f, wind: 0.45f, spin: 30f, wisp: 1f));
            Add(FxKind.Sand, New("soft_dot", 1, 0f, 9, 0.026f, 2.1f, 0.55f, new Color(0.74f, 0.60f, 0.41f, 0.95f), grow: 0.8f, gravity: 0.95f, cone: 52f, radius: 0.07f, drag: 0.4f, wind: 0.1f));
            Set(FxKind.Leaves, New("leaf_fall_atlas", 2, 0f, 16, 0.13f, 1.1f, 4.5f, Color.white, grow: 1f, gravity: 0.085f, cone: 80f, radius: 1.1f, drag: 1.1f, wind: 1f, spin: 150f, noise: 0.55f));
            Set(FxKind.Petals, New("petal_atlas", 2, 0f, 22, 0.075f, 0.9f, 5.5f, Color.white, grow: 1f, gravity: 0.05f, cone: 80f, radius: 1.2f, drag: 1.3f, wind: 1.1f, spin: 170f, noise: 0.6f));
            Set(FxKind.Grass, New("leaf_fall_atlas", 2, 0f, 9, 0.055f, 1.7f, 1.3f, new Color(0.62f, 0.86f, 0.36f, 1f), grow: 1f, gravity: 0.55f, cone: 50f, drag: 0.8f, wind: 0.7f, spin: 300f, cells: 1));
            Set(FxKind.Feathers, New("feather", 1, 0f, 6, 0.12f, 0.9f, 3.6f, Color.white, grow: 1f, gravity: 0.06f, cone: 70f, drag: 1.6f, wind: 0.8f, spin: 110f, noise: 0.5f));
            Set(FxKind.Snow, New("dust_atlas", 2, 0f, 7, 0.31f, 1.3f, 1.1f, new Color(0.95f, 0.98f, 1f, 0.86f), grow: 2.3f, gravity: 0.06f, cone: 66f, radius: 0.10f, drag: 2.2f, wind: 0.5f, spin: 30f, wisp: 1f));
            Add(FxKind.Snow, New("snowflake_atlas", 2, 0f, 10, 0.05f, 1.8f, 1.6f, Color.white, grow: 1f, gravity: 0.3f, cone: 60f, drag: 1f, wind: 0.6f, spin: 90f));
            Set(FxKind.Splash, New("splash_atlas", 2, 0f, 5, 0.34f, 1.1f, 0.45f, new Color(0.92f, 0.98f, 1f, 0.8f), grow: 1.7f, gravity: 0.5f, cone: 35f, drag: 0.6f, wind: 0f, upright: true));
            Add(FxKind.Splash, New("droplet", 1, 0f, 14, 0.045f, 2.5f, 0.7f, new Color(0.88f, 0.97f, 1f, 0.95f), grow: 0.8f, gravity: 1f, cone: 32f, drag: 0.1f, wind: 0.1f, stretch: true));
            Set(FxKind.SplashBig, New("splash_atlas", 2, 0f, 10, 0.95f, 2.4f, 0.7f, new Color(0.92f, 0.98f, 1f, 0.85f), grow: 1.9f, gravity: 0.7f, cone: 28f, radius: 0.35f, drag: 0.5f, wind: 0f, upright: true));
            Add(FxKind.SplashBig, New("droplet", 1, 0f, 40, 0.07f, 5.2f, 1.1f, new Color(0.88f, 0.97f, 1f, 0.95f), grow: 0.8f, gravity: 1f, cone: 30f, radius: 0.3f, drag: 0.1f, wind: 0.1f, stretch: true));
            Set(FxKind.Ripple, New("ring_soft", 1, 0f, 1, 0.5f, 0f, 1.3f, new Color(0.95f, 1f, 1f, 0.45f), grow: 4.5f, gravity: 0f, cone: 0f, drag: 0f, wind: 0f, flat: true));
            Set(FxKind.WindRing, New("ring_soft", 1, 0.6f, 1, 1.2f, 0f, 1.6f, new Color(0.88f, 1f, 0.97f, 0.62f), grow: 9f, gravity: 0f, cone: 0f, drag: 0f, wind: 0f, flat: true));
            m_Paints[m_Paints.Count - 1].SetFloat("_Air", 1f); // streaks of air, and the large rings at the cliffs open up before one stands in them
            m_Paints[m_Paints.Count - 1].SetFloat("_Near", 13f);
            Set(FxKind.Sparkle, New("star4", 1, 1f, 14, 0.12f, 1.0f, 1.1f, new Color(1.0f, 0.94f, 0.72f, 1f), grow: 0.2f, gravity: -0.05f, cone: 85f, radius: 0.35f, drag: 1.4f, wind: 0.1f, spin: 60f, boost: 2.2f, noise: 0.25f));
            Set(FxKind.GlowBurst, New("soft_dot", 1, 1f, 3, 1.6f, 0.05f, 0.9f, new Color(0.56f, 0.94f, 0.88f, 0.55f), grow: 2.4f, gravity: 0f, cone: 10f, drag: 0f, wind: 0f, boost: 1.4f));
            Add(FxKind.GlowBurst, New("star4", 1, 1f, 26, 0.13f, 2.6f, 1.5f, new Color(0.72f, 1f, 0.94f, 1f), grow: 0.15f, gravity: -0.06f, cone: 88f, radius: 0.3f, drag: 1.8f, wind: 0.1f, spin: 80f, boost: 2.4f, noise: 0.4f));
            Set(FxKind.Hearts, New(m_Heart = Draw(HeartShape, "heart"), 1, 0.25f, 4, 0.17f, 0.55f, 1.6f, new Color(0.96f, 0.42f, 0.40f, 0.95f), grow: 1.15f, gravity: -0.05f, cone: 24f, radius: 0.18f, drag: 1.1f, wind: 0.05f, noise: 0.2f, upright: true));
            Set(FxKind.Notes, New(m_Note = Draw(NoteShape, "note"), 1, 0.35f, 1, 0.22f, 0.75f, 1.9f, new Color(1f, 0.90f, 0.62f, 0.95f), grow: 1.1f, gravity: -0.06f, cone: 22f, radius: 0.12f, drag: 0.8f, wind: 0.25f, noise: 0.3f, upright: true));
            Set(FxKind.Smoke, New("smoke_atlas", 4, 0f, 2, 0.34f, 0.55f, 3.2f, new Color(0.86f, 0.84f, 0.84f, 0.30f), grow: 3.4f, gravity: -0.09f, cone: 14f, radius: 0.12f, drag: 0.5f, wind: 0.6f, spin: 18f, flipbook: true, wisp: 0.35f));
            Set(FxKind.Embers, New("spark", 1, 1f, 3, 0.05f, 0.9f, 1.8f, new Color(1f, 0.58f, 0.20f, 1f), grow: 0.3f, gravity: -0.12f, cone: 20f, radius: 0.16f, drag: 0.5f, wind: 0.8f, boost: 3f, noise: 0.55f));
        }

        void Set(FxKind k, Kind v) => m_Kinds[(int)k] = v;
        void Add(FxKind k, Kind v) => m_Kinds[(int)k].also = v;

        Kind New(object picture, int tiles, float glow, int count, float size, float speed, float life, Color color, float grow, float gravity, float cone, float drag, float wind,
            float radius = 0.08f, float spin = 0f, float noise = 0f, float boost = 1f, bool flat = false, bool stretch = false, bool flipbook = false, bool upright = false, int cells = 0, float wisp = 0f)
        {
            var ps = Make(transform, picture, tiles, glow, size, speed, life, color, grow, gravity, cone, drag, wind, out Material look, radius, spin, noise, boost, flat, stretch, flipbook, upright, cells, wisp);
            m_Paints.Add(look);
            return new Kind { ps = ps, size = size, speed = speed, count = count, color = color, lift = flat ? 0.04f : wisp > 0.5f ? 0.11f : 0f };
        }

        // What the shader reads besides position and picture: how old a puff is, how large, and where its middle is.
        static readonly List<ParticleSystemVertexStream> s_Streams = new List<ParticleSystemVertexStream> { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV, ParticleSystemVertexStream.AgePercent, ParticleSystemVertexStream.SizeX, ParticleSystemVertexStream.Center };

        /// <summary>A particle system that plays nothing by itself: call Emit. wisp 1: soft dust that thins out from the rim while it ages. Whoever asks for one destroys the material.</summary>
        internal static ParticleSystem Make(Transform parent, object picture, int tiles, float glow, float size, float speed, float life, Color color, float grow, float gravity, float cone, float drag, float wind,
            out Material mat, float radius = 0.08f, float spin = 0f, float noise = 0f, float boost = 1f, bool flat = false, bool stretch = false, bool flipbook = false, bool upright = false, int cells = 0, float wisp = 0f, float through = 0.55f)
        {
            var tex = picture as Texture ?? Bank.Texture((string)picture);
            var go = new GameObject("Fx " + (picture is string s ? s : tex.name)) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false; main.loop = false; main.duration = 1f; main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.65f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.65f, size);
            main.startRotation = upright ? new ParticleSystem.MinMaxCurve(-0.25f, 0.25f) : new ParticleSystem.MinMaxCurve(0f, flat ? 0f : 6.28f);
            main.gravityModifier = gravity;
            main.startColor = color;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = !flat; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = Mathf.Min(cone, 89f); shape.radius = radius;
            var sizes = ps.sizeOverLifetime; sizes.enabled = true;
            sizes.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, grow > 1.5f ? 0.45f : 0.75f, 0f, 3f), new Keyframe(0.35f, Mathf.Lerp(1f, grow, 0.6f)), new Keyframe(1f, grow)));
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, wisp > 0.5f
                ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.07f), new GradientAlphaKey(0.70f, 0.34f), new GradientAlphaKey(0.24f, 0.70f), new GradientAlphaKey(0f, 1f) }
                : new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.85f, 0.55f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            if (drag > 0f) { var l = ps.limitVelocityOverLifetime; l.enabled = true; l.limit = 100f; l.dampen = 0f; l.drag = drag; l.multiplyDragByParticleSize = false; l.multiplyDragByParticleVelocity = false; }
            if (spin > 0f) { var r = ps.rotationOverLifetime; r.enabled = true; r.z = new ParticleSystem.MinMaxCurve(-spin * Mathf.Deg2Rad, spin * Mathf.Deg2Rad); }
            if (noise > 0f) { var n = ps.noise; n.enabled = true; n.strength = noise; n.frequency = 0.45f; n.scrollSpeed = 0.3f; n.quality = ParticleSystemNoiseQuality.Medium; }
            if (wind > 0f) { var e = ps.externalForces; e.enabled = true; e.multiplier = wind; }
            if (tiles > 1)
            {
                var sheet = ps.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = tiles; sheet.numTilesY = tiles;
                if (flipbook) sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
                else { sheet.frameOverTime = 0f; sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, (cells > 0 ? cells : tiles * tiles) / (float)(tiles * tiles) * 0.999f); }
            }
            var ren = go.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = flat ? ParticleSystemRenderMode.HorizontalBillboard : stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch) { ren.lengthScale = 1.4f; ren.velocityScale = 0.045f; }
            ren.maxParticleSize = 2f;
            ren.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ren.receiveShadows = false;
            ren.SetActiveVertexStreams(s_Streams);
            mat = new Material(Bank.Shader("Stillwind/Fx")) { hideFlags = HideFlags.HideAndDontSave, name = go.name };
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetFloat("_Glow", glow); mat.SetFloat("_Boost", boost); mat.SetFloat("_Soft", flat ? 0.02f : Mathf.Min(size, glow > 0.5f ? 1.3f : 0.5f));
            mat.SetFloat("_Stands", picture == "splash_atlas" ? 1f : 0f);
            mat.SetFloat("_Wisp", wisp); mat.SetFloat("_Through", wisp > 0f ? through : 0.12f);
            ren.sharedMaterial = mat;
            go.SetActive(true);
            return ps;
        }

        public void Play(FxKind kind, Vector3 position, Vector3 direction, float scale, Color tint)
        {
            for (var k = m_Kinds[(int)kind]; k != null; k = k.also)
            {
                if ((position - (Camera.main != null ? Camera.main.transform.position : position)).sqrMagnitude > 160f * 160f && scale < (kind == FxKind.WindRing ? 1.6f : 4f)) return; // rings show from afar where the air rises
                k.ps.transform.SetPositionAndRotation(position + Vector3.up * k.lift, Quaternion.LookRotation(direction.sqrMagnitude > 1e-4f ? direction : Vector3.up));
                var main = k.ps.main;
                main.startSize = new ParticleSystem.MinMaxCurve(k.size * 0.65f * scale, k.size * scale);
                float s = Mathf.Sqrt(scale);
                main.startSpeed = new ParticleSystem.MinMaxCurve(k.speed * 0.45f * s, k.speed * s);
                main.startColor = k.color * tint;
                k.ps.Emit(Mathf.Clamp(Mathf.RoundToInt(k.count * Mathf.Clamp(s, 0.5f, 2.5f)), 1, 90));
            }
        }

        public void Ripple(Vector3 position, float radius, float strength) => RippleField.Add(position, radius, strength);
        public void Trample(Vector3 position, float radius, float strength, float imprint) => TrampleMap.Stamp(position, radius, strength, imprint);
        public void Shake(Vector3 position, float radius) => WorldGlobals.Shake(position, radius);

        // Two little pictures nobody else draws: a heart and a music note.
        static Texture2D Draw(System.Func<Vector2, float> shape, string name)
        {
            const int n = 96;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f);
                float d = shape(p);
                float a = Mathf.Clamp01(0.5f - d * n * 0.25f);
                float light = Mathf.Clamp01(0.80f + p.y * 0.18f + Mathf.Clamp01(-d * 5f) * 0.16f);
                px[y * n + x] = new Color(light, light, light, a);
            }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        static float HeartShape(Vector2 p)
        {
            p = new Vector2(Mathf.Abs(p.x), p.y + 0.55f) / 1.25f;
            if (p.y + p.x > 1f) return ((p - new Vector2(0.25f, 0.75f)).magnitude - 0.3535f) * 1.25f;
            float m = 0.5f * Mathf.Max(p.x + p.y, 0f);
            float a = (p - new Vector2(0f, 1f)).sqrMagnitude, b = (p - new Vector2(m, m)).sqrMagnitude;
            return Mathf.Sqrt(Mathf.Min(a, b)) * Mathf.Sign(p.x - p.y) * 1.25f;
        }

        static float NoteShape(Vector2 p)
        {
            var q = p - new Vector2(-0.22f, -0.52f);
            q = new Vector2(q.x * 0.94f + q.y * 0.34f, (q.y * 0.94f - q.x * 0.34f) * 1.45f);
            float head = q.magnitude - 0.30f;
            float stem = Mathf.Max(Mathf.Abs(p.x - 0.03f) - 0.05f, Mathf.Abs(p.y - 0.13f) - 0.62f);
            float t = Mathf.Clamp01((p.x - 0.03f) / 0.45f);
            float flag = Mathf.Max(Mathf.Abs(p.y - (0.68f - t * 0.42f - t * t * 0.12f)) - 0.11f * (1.1f - t), Mathf.Abs(p.x - 0.25f) - 0.24f);
            return Mathf.Min(head, Mathf.Min(stem, flag));
        }
    }
}
