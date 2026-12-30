using System;
using Unity.Mathematics;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A pair of manta rays that glide through the bay on long quiet curves, one behind the other. Now and then
    /// they come up under the pier, or pass below somebody who swims.</summary>
    public sealed class Mantas : IDisposable
    {
        sealed class Ray { public Vector3 At; public float Yaw, Turn, Phase, Work, Depth = 2f, Bank, Climb, Offset, Loop = -1f; }

        readonly CrowdBatch _batch;
        readonly Ray[] _rays;
        readonly Vector3 _bay;
        readonly float _reach;
        Unity.Mathematics.Random _rng;
        Vector3 _goal;
        float _next, _wish = 2.4f, _loop = 40f;

        public CrowdBatch Batch => _batch;

        public Mantas(Vector3 bay, float reach, int count, uint seed)
        {
            _bay = bay; _reach = reach;
            _rng = Unity.Mathematics.Random.CreateFromIndex(seed);
            _batch = new CrowdBatch("manta", CritterKind.Manta, Mathf.Max(count, 1), "manta_back", false);
            _rays = new Ray[count];
            _goal = bay;
            for (int i = 0; i < count; i++) _rays[i] = new Ray { At = bay + new Vector3(i * 4f - 3f, 0f, i * -3f), Yaw = i * 0.4f, Phase = i * 0.37f, Offset = i };
        }

        public void Step(float dt, in Sight sight)
        {
            if (!_batch.Ready) return;
            var shown = _batch.Shown;
            shown.Clear();
            if ((_bay - Senses.Eye).sqrMagnitude > 170f * 170f) return;
            dt = Mathf.Min(dt, 0.05f);
            if ((_next -= dt) <= 0f)
            {
                _next = _rng.NextFloat(9f, 17f);
                bool visit = Senses.Swimming && (Senses.At - _bay).sqrMagnitude < (_reach + 15f) * (_reach + 15f) && _rng.NextFloat() < 0.6f;
                for (int i = 0; i < 8; i++)
                {
                    float2 d = _rng.NextFloat2Direction() * _reach * Mathf.Sqrt(_rng.NextFloat());
                    Vector3 to = visit && i < 2 ? Senses.At + new Vector3(d.x, 0f, d.y).normalized * 3f : _bay + new Vector3(d.x, 0f, d.y);
                    if (Habitat.Depth(to.x, to.z, out _) < 2.6f) continue;
                    _goal = to;
                    break;
                }
                _wish = _rng.NextFloat(1.1f, 3.6f);
            }
            _loop -= dt;
            for (int i = 0; i < _rays.Length; i++)
            {
                var r = _rays[i];
                // The second one follows the first with a wingspan to spare.
                Vector3 goal = i == 0 ? _goal : _rays[i - 1].At - Quaternion.Euler(0f, _rays[i - 1].Yaw * Mathf.Rad2Deg, 0f) * new Vector3(-1.9f, 0f, 3.2f);
                Vector3 to = goal - r.At; to.y = 0f;
                float far = to.magnitude, off = LifeMath.Wrap(Mathf.Atan2(to.x, to.z) - r.Yaw);
                // Never quite straight, never in a hurry.
                float want = Mathf.Clamp(off * 0.8f, -0.42f, 0.42f) + 0.06f * Mathf.Sin(Senses.Now * 0.23f + i * 2f);
                Vector3 ahead = r.At + new Vector3(Mathf.Sin(r.Yaw), 0f, Mathf.Cos(r.Yaw)) * 6f;
                if (Habitat.Depth(ahead.x, ahead.z, out _) < 2.2f) want = 0.6f * Mathf.Sign(LifeMath.Wrap(Mathf.Atan2(_bay.x - r.At.x, _bay.z - r.At.z) - r.Yaw));
                r.Turn = Mathf.Lerp(r.Turn, want, LifeMath.Share(0.9f, dt));
                r.Yaw = LifeMath.Wrap(r.Yaw + r.Turn * dt);
                float pace = i == 0 ? 1.25f : Mathf.Clamp(0.9f + (far - 1f) * 0.22f, 0.7f, 2.1f);

                float room = Habitat.Depth(r.At.x, r.At.z, out float level) - 0.7f, wish = Mathf.Min(_wish + 0.3f * r.Offset, room);
                r.Climb = Mathf.Lerp(r.Climb, Mathf.Clamp((wish - r.Depth) * 0.35f, -0.45f, 0.45f), LifeMath.Share(0.8f, dt));
                r.Depth = Mathf.Max(r.Depth + r.Climb * dt, 0.45f);

                // Once in a while a slow somersault, just because.
                if (r.Loop < 0f && _loop <= 0f && r.Depth > 1.6f && room > 3.4f) { r.Loop = 0f; _loop = _rng.NextFloat(45f, 100f); }
                float pitch = Mathf.Atan2(r.Climb, pace), lift = 0f;
                if (r.Loop >= 0f)
                {
                    r.Loop += dt / 5.5f;
                    float t = Mathf.SmoothStep(0f, 1f, r.Loop);
                    pitch -= t * Mathf.PI * 2f;
                    lift = 0.65f * Mathf.Sin(t * Mathf.PI);
                    pace *= 0.45f;
                    if (r.Loop >= 1f) r.Loop = -1f;
                }
                r.At += new Vector3(Mathf.Sin(r.Yaw), 0f, Mathf.Cos(r.Yaw)) * (pace * dt);
                r.Bank = Mathf.Lerp(r.Bank, -r.Turn * 1.15f, LifeMath.Share(1.6f, dt));
                // A few strokes, then a glide.
                float work = Mathf.Clamp01(0.45f + 0.5f * Mathf.Sin(Senses.Now * 0.31f + i * 1.3f) - r.Climb * 0.8f + (r.Loop >= 0f ? 0.4f : 0f));
                r.Work = Mathf.Lerp(r.Work, work, LifeMath.Share(1.2f, dt));
                r.Phase = Mathf.Repeat(r.Phase + dt * Mathf.Lerp(0.2f, 0.36f, r.Work), 1f);

                Vector3 at = new Vector3(r.At.x, (level < -900f ? 0f : level) - Mathf.Min(r.Depth, Mathf.Max(room, 0.4f)) + lift, r.At.z);
                if (!sight.Sees(at, 1.6f, 75f, out float d2)) continue;
                shown.Add(new Critter
                {
                    At = at, Scale = (1f - 0.12f * i) * Mathf.SmoothStep(0f, 1f, (75f - d2) / 10f),
                    Turn = quaternion.EulerYXZ(pitch, r.Yaw, r.Bank), Anim = new float4(r.Phase, 0.35f + 0.65f * r.Work, 0.3f + 0.4f * i, -r.Turn * 0.6f)
                }, false);
            }
        }

        public void Draw() => _batch.Draw();
        public void Dispose() => _batch.Dispose();
    }
}
