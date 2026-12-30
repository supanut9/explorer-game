using UnityEngine;

namespace Stillwind
{
    /// <summary>The whale breathes out: a tall column of mist that keeps some of its flight, opens, thins out and drifts back over whoever rides along,
    /// with a few drops that glitter in it. The puffs stay in the air where they are while the whale swims on.</summary>
    internal sealed class SkyWhaleBreath
    {
        readonly ParticleSystem mist, drops;
        readonly Material mistLook, dropLook;
        float left, power, owed;

        public SkyWhaleBreath(Transform parent)
        {
            mist = FxSystem.Make(parent, "dust_atlas", 2, 0f, 1.7f, 0f, 3.6f, new Color(0.95f, 0.98f, 1f, 0.52f), grow: 4.0f, gravity: -0.015f, cone: 0f, drag: 1.25f, wind: 0.5f, out mistLook,
                radius: 0.1f, spin: 22f, noise: 0.35f, wisp: 0.55f, through: 1.1f);
            drops = FxSystem.Make(parent, "droplet", 1, 0f, 0.11f, 0f, 2.1f, new Color(0.90f, 0.97f, 1f, 0.75f), grow: 0.7f, gravity: 0.75f, cone: 0f, drag: 0.55f, wind: 0.2f, out dropLook,
                radius: 0.1f, stretch: true);
        }

        /// <summary>power 1 is the first breath in a thousand years, 0.6 an ordinary one.</summary>
        public void Blow(float power, float seconds)
        {
            this.power = power;
            left = seconds;
            owed = 0f;
        }

        public void Tick(Vector3 hole, Vector3 up, Vector3 flight, float dt)
        {
            if (left <= 0f || dt <= 0f) return;
            left -= dt;
            owed += dt * 64f;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector3 wide = Random.insideUnitSphere;
                float fast = Random.Range(0.25f, 1f); // the slow ones keep the column on the whale
                p.position = hole + up * 0.4f + wide * 0.45f;
                p.velocity = flight * 0.9f + (up * (17f * fast) + wide * 2.6f) * Mathf.Sqrt(power);
                p.startSize = Random.Range(1.5f, 3.1f) * power;
                p.startLifetime = Random.Range(2.3f, 3.7f);
                mist.Emit(p, 1);
                p.velocity = flight * 0.9f + (up * Random.Range(9f, 16f) + wide * 3.4f) * Mathf.Sqrt(power);
                p.startSize = Random.Range(0.05f, 0.12f);
                p.startLifetime = Random.Range(1.2f, 2.2f);
                drops.Emit(p, 1);
            }
        }

        public void Dispose()
        {
            Object.Destroy(mistLook);
            Object.Destroy(dropLook);
        }
    }
}
