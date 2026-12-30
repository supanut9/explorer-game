using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Butterflies that live in the meadow on the whale's back. They sit on the flowers, fly from one to the next and make room for whoever comes too close.
    /// Everything is counted in the axes of the back, so they travel along.</summary>
    internal sealed class SkyWhaleButterflies
    {
        struct One
        {
            public Vector3 At, Goal;
            public Quaternion Turn;
            public float Phase, Own, Rest, Fold;
            public bool Sits;
        }

        readonly One[] all = new One[16];
        readonly CrowdBatch batch;
        readonly List<Vector3> flowers;
        Unity.Mathematics.Random dice = new Unity.Mathematics.Random(0x5EEDu);
        float time;

        public SkyWhaleButterflies(List<Vector3> flowers)
        {
            this.flowers = flowers;
            batch = new CrowdBatch("butterfly", CritterKind.Butterfly, all.Length, "feather_main", true);
            batch.Colours(new Color(1f, 0.97f, 0.86f), new Color(1f, 0.72f, 0.28f), new Color(0.5f, 0.72f, 1f), new Color(1f, 0.55f, 0.5f));
            for (int i = 0; i < all.Length; i++)
                all[i] = new One { At = Pick(Vector3.zero, 100f), Sits = true, Rest = dice.NextFloat(0.5f, 7f), Own = dice.NextFloat(), Phase = dice.NextFloat(), Turn = Quaternion.Euler(0f, dice.NextFloat(360f), 0f) };
        }

        /// <summary>A flower not too far away.</summary>
        Vector3 Pick(Vector3 from, float reach)
        {
            if (flowers.Count == 0) return from;
            Vector3 p = from;
            for (int i = 0; i < 14; i++)
            {
                p = flowers[dice.NextInt(flowers.Count)];
                float d = (p - from).sqrMagnitude;
                if (d > 1.2f && d < reach * reach) break;
            }
            return p;
        }

        /// <summary>player: where somebody walks, in the axes of the back.</summary>
        public void Tick(Transform back, bool awake, bool any, Vector3 player, float dt)
        {
            if (!batch.Ready || flowers.Count == 0 || back == null) return;
            var sight = Sight.Now();
            batch.Shown.Clear();
            if (!awake || (SkySystem.View() - back.position).sqrMagnitude > 80f * 80f) return;
            time += dt;
            for (int i = 0; i < all.Length; i++)
            {
                ref var b = ref all[i];
                bool near = any && (player - b.At).sqrMagnitude < 2.1f;
                if (b.Sits)
                {
                    b.Rest -= dt;
                    b.Phase = 0f;
                    b.Fold = Mathf.Lerp(b.Fold, 0.85f + 0.45f * Mathf.Sin(time * 1.3f + b.Own * 30f), 1f - Mathf.Exp(-6f * dt)); // slowly opens and closes its wings
                    if (b.Rest < 0f || near) { b.Sits = false; b.Goal = Pick(b.At, 9f); }
                }
                else
                {
                    Vector3 to = b.Goal - b.At;
                    float far = to.magnitude, loose = Mathf.Clamp01(far - 0.25f), s = time + b.Own * 50f;
                    Vector3 way = to / Mathf.Max(far, 0.01f);
                    Vector3 step = way * Mathf.Min(1.7f, far * 2.5f + 0.15f) + loose * new Vector3(Mathf.Sin(s * 2.7f) * 0.9f, Mathf.Sin(s * 6.1f) * 0.9f + (far > 1.5f ? 0.25f : 0f), Mathf.Cos(s * 2.1f) * 0.9f);
                    if (near) step += (b.At - player).normalized * 1.6f + Vector3.up * 1.2f;
                    b.At += step * dt;
                    b.At.y = Mathf.Max(b.At.y, b.Goal.y - 0.6f);
                    step.y *= 0.2f;
                    if (step.sqrMagnitude > 0.01f) b.Turn = Quaternion.Slerp(b.Turn, Quaternion.LookRotation(step), 1f - Mathf.Exp(-7f * dt));
                    b.Phase = Mathf.Repeat(b.Phase + dt * 7.5f, 1f);
                    b.Fold = Mathf.Lerp(b.Fold, 0.25f, 1f - Mathf.Exp(-8f * dt));
                    if (far < 0.05f) { b.At = b.Goal; b.Sits = true; b.Rest = dice.NextFloat(2f, 9f); }
                }
                Vector3 at = back.TransformPoint(b.At);
                if (sight.Sees(at, 0.2f, 60f, out float d))
                    batch.Shown.Add(new Critter { At = at, Scale = 1.35f, Turn = back.rotation * b.Turn, Anim = new Unity.Mathematics.float4(b.Phase, b.Sits ? 0f : 0.95f, b.Own, b.Fold) }, d > 11f);
            }
            batch.Draw();
        }

        public void Dispose() => batch.Dispose();
    }
}
