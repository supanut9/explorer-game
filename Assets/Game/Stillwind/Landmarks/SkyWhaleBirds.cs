using UnityEngine;

namespace Stillwind
{
    /// <summary>A few small birds that treat the whale as their island. Awake, it never travels alone: they weave around its back and
    /// its wings, fall behind in a bend, catch up, and rise all at once when it sings.</summary>
    internal sealed class SkyWhaleBirds
    {
        struct Bird
        {
            public Vector3 At, Speed;
            public Quaternion Turn;
            public float Angle, Spin, Wide, Long, High, Own, Phase, Work;
        }

        readonly Bird[] birds = new Bird[9];
        readonly CrowdBatch batch;
        float excited, time;
        bool placed;

        public SkyWhaleBirds()
        {
            batch = new CrowdBatch("bird_far", CritterKind.Bird, birds.Length, "feather_main", false);
            batch.Colours(new Color(0.97f, 0.95f, 0.90f), new Color(0.80f, 0.86f, 0.88f), new Color(0.95f, 0.80f, 0.68f), new Color(0.62f, 0.72f, 0.78f));
            var rng = new Unity.Mathematics.Random(0x3A7Bu);
            for (int i = 0; i < birds.Length; i++)
            {
                // three loose groups, and one of them goes round the other way
                int group = i % 3;
                birds[i] = new Bird
                {
                    Angle = group * 2.1f + rng.NextFloat(-0.35f, 0.35f), Spin = (group == 1 ? -1f : 1f) * rng.NextFloat(0.25f, 0.31f), Wide = rng.NextFloat(17f, 25f), Long = rng.NextFloat(24f, 33f),
                    High = rng.NextFloat(7f, 14f), Own = rng.NextFloat(), Phase = rng.NextFloat(), Turn = Quaternion.identity,
                };
            }
        }

        /// <summary>Something loud and lovely: up they go.</summary>
        public void Rise() => excited = 1f;

        /// <summary>They are somewhere else until the next time they are needed.</summary>
        public void Away() => placed = false;

        /// <summary>Every frame, also while time stands still (dt 0): they are drawn from here.</summary>
        public void Tick(Transform whale, Vector3 velocity, float dt)
        {
            if (!batch.Ready) return;
            time += dt;
            excited = LandmarkMath.Damp(excited, 0f, 0.35f, dt);
            float hurry = Mathf.Lerp(1.5f, 0.6f, Mathf.InverseLerp(2f, 12f, velocity.magnitude)); // no bird can fly slower than it falls
            var shown = batch.Shown;
            shown.Clear();
            var sight = Sight.Now();
            for (int i = 0; i < birds.Length; i++)
            {
                ref var b = ref birds[i];
                b.Angle += b.Spin * hurry * dt;
                float bob = Mathf.Sin(time * 0.5f + b.Own * 40f), out_ = 1f + 0.25f * excited;
                Vector3 goal = whale.position + Quaternion.Euler(0f, whale.eulerAngles.y, 0f) * new Vector3(Mathf.Sin(b.Angle) * b.Wide * out_, b.High + 2f * bob + 9f * excited * (0.6f + 0.4f * b.Own), Mathf.Cos(b.Angle) * b.Long * out_ + 4f);
                if (!placed || (goal - b.At).sqrMagnitude > 320f * 320f)
                {
                    // they come in from the open sky
                    b.At = goal + new Vector3(Mathf.Sin(b.Own * 50f), 0.25f, Mathf.Cos(b.Own * 50f)) * 150f;
                    b.Speed = velocity;
                }
                Vector3 push = Vector3.ClampMagnitude((goal - b.At) * 1.1f + (velocity - b.Speed) * 1.5f, 16f);
                b.Speed = Vector3.ClampMagnitude(b.Speed + push * dt, 27f);
                b.At += b.Speed * dt;

                float speed = b.Speed.magnitude;
                if (speed > 1f)
                {
                    Vector3 way = b.Speed / speed, right = Vector3.Cross(Vector3.up, way).normalized;
                    float lean = Mathf.Clamp(Vector3.Dot(push, right) * 0.08f, -0.9f, 0.9f);
                    b.Turn = Quaternion.Slerp(b.Turn, Quaternion.LookRotation(way, Vector3.up + right * lean), 1f - Mathf.Exp(-4.5f * dt));
                }
                b.Work = LandmarkMath.Damp(b.Work, Mathf.Clamp01(0.4f + b.Speed.y * 0.12f + 0.5f * Mathf.Sin(time * 0.8f + b.Own * 30f) + excited), 2.5f, dt);
                b.Phase = Mathf.Repeat(b.Phase + dt * Mathf.Lerp(2.1f, 3.7f, b.Work), 1f);
                if (sight.Sees(b.At, 1f, 620f, out float far))
                    shown.Add(new Critter { At = b.At, Scale = 1.15f + 0.3f * b.Own, Turn = b.Turn, Anim = new Unity.Mathematics.float4(b.Phase, b.Work * 0.9f, b.Own, 0f) }, far > 60f);
            }
            placed = true;
            batch.Draw();
        }

        public void Dispose() => batch.Dispose();
    }
}
