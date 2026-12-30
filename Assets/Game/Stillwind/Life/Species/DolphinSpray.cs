using UnityEngine;

namespace Stillwind
{
    /// <summary>All the water that dolphins throw about: the breath with its mist, drops that run off, spray at the fin, the white line behind
    /// and the bubbles under it. One set of particles for the whole pod; without dolphins nothing of it is alive.</summary>
    internal sealed class DolphinSpray
    {
        readonly ParticleSystem _mist, _drops, _sheets, _foam, _glow, _bubbles, _crown;
        readonly Material[] _looks = new Material[7];

        public DolphinSpray(Transform parent)
        {
            _mist = FxSystem.Make(parent, "dust_atlas", 2, 0f, 0.5f, 0f, 1.6f, new Color(0.96f, 0.98f, 1f, 0.55f), grow: 3.2f, gravity: 0.02f, cone: 0f, drag: 2.6f, wind: 0.7f, out _looks[0], radius: 0.05f, spin: 30f, noise: 0.25f, wisp: 0.55f, through: 1f);
            _drops = FxSystem.Make(parent, "soft_dot", 1, 0f, 0.06f, 0f, 1.2f, new Color(0.94f, 0.99f, 1f, 0.85f), grow: 0.8f, gravity: 1f, cone: 0f, drag: 0.15f, wind: 0.1f, out _looks[1], radius: 0.05f, stretch: true);
            _sheets = FxSystem.Make(parent, "spray_atlas", 2, 0f, 0.5f, 0f, 0.6f, new Color(0.96f, 1f, 1f, 0.58f), grow: 1.8f, gravity: 0.55f, cone: 0f, drag: 1.1f, wind: 0f, out _looks[2], radius: 0.05f, through: 0.6f);
            _foam = FxSystem.Make(parent, "foam_patch", 2, 0f, 0.6f, 0f, 2.6f, new Color(0.95f, 1f, 1f, 0.6f), grow: 2.1f, gravity: 0f, cone: 0f, drag: 0.8f, wind: 0f, out _looks[3], radius: 0.05f, flat: true);
            _looks[3].SetFloat("_Tear", 1f);
            _glow = FxSystem.Make(parent, "soft_dot", 1, 1f, 0.07f, 0f, 1.5f, new Color(0.35f, 0.95f, 0.90f, 0.85f), grow: 0.6f, gravity: 0f, cone: 0f, drag: 1.4f, wind: 0f, out _looks[4], radius: 0.05f, noise: 0.2f, boost: 1.6f);
            _bubbles = FxSystem.Make(parent, "soft_dot", 1, 0f, 0.06f, 0f, 1.1f, new Color(0.80f, 0.96f, 1f, 0.30f), grow: 1.4f, gravity: -0.05f, cone: 0f, drag: 2.2f, wind: 0f, out _looks[5], radius: 0.05f, noise: 0.35f);
            _crown = FxSystem.Make(parent, "splash_atlas", 2, 0f, 0.6f, 0f, 0.5f, new Color(0.95f, 1f, 1f, 0.55f), grow: 1.7f, gravity: 0.7f, cone: 0f, drag: 0.7f, wind: 0f, out _looks[6], radius: 0.05f);
            // The sea is painted before all this, and its waves would cut pieces out of what lies flat on it or rises below it. What is solid still covers both.
            foreach (int i in new[] { 2, 3, 4, 5, 6 }) _looks[i].SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            // The view flies through what is left behind, so it thins out in front of the lens.
            foreach (var m in _looks) m.SetFloat("_Near", 2.2f);
            _looks[3].SetFloat("_Near", 1.2f);
            _looks[6].SetFloat("_Near", 4.5f);
            var thin = _drops.GetComponent<ParticleSystemRenderer>();
            thin.lengthScale = 1.1f;
            thin.velocityScale = 0.012f;
            var many = _glow.main;
            many.maxParticles = 1200;
            Most(_drops, 0.03f);
            Most(_sheets, 0.45f);
            Most(_crown, 0.40f);
            Most(_mist, 0.40f);
            Most(_bubbles, 0.014f);
        }

        // Nothing right in front of the lens fills the picture.
        static void Most(ParticleSystem ps, float part) => ps.GetComponent<ParticleSystemRenderer>().maxParticleSize = part;

        /// <summary>Pfff.</summary>
        public void Blow(Vector3 hole, Vector3 up, Vector3 flow, float power)
        {
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < 16; i++)
            {
                float k = (i + 1) / 16f;
                Vector3 wide = Random.insideUnitSphere;
                p.position = hole + up * (0.05f + 0.25f * k) + wide * 0.03f;
                p.velocity = flow * 0.45f + (up * (4.6f * k) + wide * (0.35f + 0.5f * k)) * power;
                p.startSize = Random.Range(0.22f, 0.42f) * (0.6f + 0.6f * k) * power;
                p.startLifetime = Random.Range(0.9f, 1.7f);
                _mist.Emit(p, 1);
            }
            for (int i = 0; i < 12; i++)
            {
                p.position = hole + up * 0.05f;
                p.velocity = flow * 0.6f + (up * Random.Range(1.5f, 3.6f) + Random.insideUnitSphere * 1.1f) * power;
                p.startSize = Random.Range(0.015f, 0.035f);
                p.startLifetime = Random.Range(0.5f, 0.9f);
                _drops.Emit(p, 1);
            }
        }

        public void Drop(Vector3 at, Vector3 velocity, float size)
        {
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false, position = at, velocity = velocity, startSize = size, startLifetime = Random.Range(0.6f, 1.2f) };
            _drops.Emit(p, 1);
        }

        /// <summary>A body goes through the surface, up or down.</summary>
        public void Burst(Vector3 at, Vector3 flow, float power)
        {
            Vector3 way = new Vector3(flow.x, 0f, flow.z);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            int n = (int)(34 * power);
            for (int i = 0; i < n; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f), r = Random.Range(0.15f, 0.55f);
                Vector3 wide = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                p.position = at + wide * r;
                p.velocity = way * Random.Range(0.1f, 0.45f) + wide * Random.Range(0.8f, 2.4f) * power + Vector3.up * Random.Range(1.8f, 5.2f) * power;
                p.startSize = Random.Range(0.025f, 0.065f);
                p.startLifetime = Random.Range(0.7f, 1.2f);
                _drops.Emit(p, 1);
            }
            // a crown of fine spray around the place, leaning outward and along
            n = (int)(5 * power + 2f);
            float turn = Random.Range(0f, 6.28f);
            for (int i = 0; i < n; i++)
            {
                float a = turn + i * Mathf.PI * 2f / n, r = 0.30f + 0.18f * power;
                Vector3 wide = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Sheet(at + wide * r, way * 0.30f + wide * (1.1f * power) + Vector3.up * Random.Range(1.6f, 3.1f) * (0.5f + 0.5f * power), Random.Range(0.60f, 1.15f) * (0.45f + 0.5f * power), Random.Range(0.40f, 0.75f));
            }
            // tongues of water among it
            n = (int)(2.5f + 3f * power);
            for (int i = 0; i < n; i++)
            {
                float a = turn + 0.5f + i * Mathf.PI * 2f / n;
                Vector3 wide = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                p.position = at + wide * 0.25f + Vector3.up * 0.12f;
                p.velocity = way * 0.32f + wide * (1.3f * power) + Vector3.up * Random.Range(1.4f, 2.8f) * (0.5f + 0.5f * power);
                p.startSize = Random.Range(0.40f, 0.72f) * (0.55f + 0.5f * power);
                p.startLifetime = Random.Range(0.32f, 0.55f);
                p.rotation = Random.Range(0f, 360f);
                _crown.Emit(p, 1);
            }
            // and a pool of foam that tears
            n = (int)(5f + 8f * power);
            for (int i = 0; i < n; i++)
            {
                float a = turn + i * 2.4f, r = Mathf.Sqrt((i + 0.5f) / n) * (0.25f + 0.50f * power);
                Foam(at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), way * 0.2f, 0.7f + 0.8f * power);
            }
        }

        void Sheet(Vector3 at, Vector3 velocity, float size, float life, float thick = 0.58f)
        {
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false, position = at + Vector3.up * (size * 0.36f), velocity = velocity, startSize = size, startLifetime = life, rotation = Random.Range(-28f, 28f) };
            p.startColor = new Color(0.96f, 1f, 1f, thick);
            _sheets.Emit(p, 1);
        }

        /// <summary>Air that was carried down comes up again as a pale trail.</summary>
        public void Bubbles(Vector3 at, Vector3 flow, int count, float wide)
        {
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                p.position = at + Random.insideUnitSphere * wide;
                p.velocity = flow * 0.25f + Random.insideUnitSphere * 0.4f;
                p.startSize = Random.Range(0.02f, 0.07f);
                p.startLifetime = Random.Range(0.5f, 1.2f);
                _bubbles.Emit(p, 1);
                if (Senses.Night > 0.35f) Glimmer(p.position, Random.Range(0.03f, 0.08f), 0.7f);
            }
        }

        /// <summary>Water parted by something that comes up through it at speed: a fan to both sides.</summary>
        public void Cut(Vector3 at, Vector3 way, Vector3 flow, float power)
        {
            Vector3 right = new Vector3(way.z, 0f, -way.x);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                Sheet(at + right * (s * 0.16f), flow * Random.Range(0.55f, 0.78f) + right * (s * (0.6f + 1.7f * power)) + Vector3.up * (0.3f + 1.0f * power), Random.Range(0.30f, 0.58f) * (0.35f + 0.70f * power), Random.Range(0.24f, 0.42f), 0.40f);
                p.position = at + right * (s * 0.14f) + Vector3.up * 0.04f;
                for (int k = 0; k < 2; k++)
                {
                    p.velocity = flow * Random.Range(0.3f, 0.7f) + right * (s * Random.Range(0.5f, 2.2f) * power) + Vector3.up * Random.Range(0.8f, 2.6f) * (0.4f + power);
                    p.startSize = Random.Range(0.015f, 0.04f);
                    p.startLifetime = Random.Range(0.4f, 0.9f);
                    _drops.Emit(p, 1);
                }
            }
        }

        /// <summary>White water that stays behind and closes slowly. At night it glimmers.</summary>
        public void Foam(Vector3 at, Vector3 flow, float power)
        {
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            p.position = at + new Vector3(Random.Range(-0.20f, 0.20f), 0.03f, Random.Range(-0.20f, 0.20f));
            p.velocity = new Vector3(flow.x, 0f, flow.z) * 0.06f;
            p.startSize = Random.Range(0.30f, 0.62f) * (0.55f + 0.55f * power);
            p.startColor = new Color(0.95f, 1f, 1f, Random.Range(0.32f, 0.72f));
            p.startLifetime = Random.Range(1.3f, 2.4f);
            p.rotation = Random.Range(0f, 360f);
            _foam.Emit(p, 1);
            p.ResetStartColor();
            if (Senses.Night < 0.35f) return;
            for (int i = 0; i < 4; i++) Glimmer(at + new Vector3(Random.Range(-0.45f, 0.45f), Random.Range(0.02f, 0.10f), Random.Range(-0.45f, 0.45f)), Random.Range(0.035f, 0.095f), 0.85f);
            if (Random.value < 0.25f) Glimmer(at + Vector3.up * 0.04f, Random.Range(0.7f, 1.2f), 0.07f); // and the water around it shines a little
        }

        void Glimmer(Vector3 at, float size, float strong)
        {
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false, position = at, velocity = Random.insideUnitSphere * 0.25f, startSize = size * Senses.Night, startLifetime = Random.Range(0.8f, 2f) };
            p.startColor = new Color(0.35f, 0.95f, 0.90f, strong * Senses.Night);
            _glow.Emit(p, 1);
        }

        public void Clear()
        {
            _mist.Clear(); _drops.Clear(); _sheets.Clear(); _foam.Clear(); _glow.Clear(); _bubbles.Clear(); _crown.Clear();
        }

        public void Dispose()
        {
            foreach (var m in _looks) if (m != null) Object.Destroy(m);
        }
    }
}
