using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;
using Random = Unity.Mathematics.Random;

namespace Stillwind
{
    public struct Wingbeat { public float3 At, Speed; public quat Turn; public float Phase, Own, Work, Out; }

    public struct Swarm
    {
        /// <summary>Where the flock is drawn to right now, and the way that point itself moves.</summary>
        public float3 Lead, Drift;
        public float Pace, Floor;
        public int First, Count;
        public byte Roosting;
    }

    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct FlockJob : IJob
    {
        public NativeArray<Wingbeat> Birds;
        [ReadOnly] public NativeArray<Swarm> Swarms;
        [ReadOnly] public NativeArray<float3> Roosts;
        public GroundMap Ground;
        public Sight Sight;
        public Shown Shown;
        public float Dt, Time;

        public void Execute()
        {
            Shown.Clear();
            for (int s = 0; s < Swarms.Length; s++) if (Swarms[s].Count > 0) Fly(Swarms[s]);
        }

        void Fly(in Swarm k)
        {
            for (int i = 0; i < k.Count; i++)
            {
                Wingbeat b = Birds[k.First + i];
                float3 apart = 0f, same = 0f, middle = 0f;
                float weight = 0f;
                for (int j = 0; j < k.Count; j++)
                {
                    if (j == i) continue;
                    Wingbeat o = Birds[k.First + j];
                    if (o.Out <= 0f) continue;
                    float3 d = b.At - o.At;
                    float r2 = lengthsq(d);
                    if (r2 < 9f) apart += d / max(r2, 0.2f);
                    // Birds follow their nearest neighbours, not the whole flock. That is where the waves come from.
                    float w = 1f / (2f + r2 * r2 * 0.004f);
                    same += o.Speed * w; middle += o.At * w; weight += w;
                }
                if (weight > 0f) { same /= weight; middle /= weight; } else { same = b.Speed; middle = b.At; }

                bool home = k.Roosting != 0;
                float3 goal = home && Roosts.Length > 0 ? Roosts[(k.First + i) % Roosts.Length] : k.Lead;
                float3 to = goal - b.At;
                float far = length(to), near = home ? saturate(1.4f - far / 40f) : 0f;
                if (home && (far < 2.5f || b.Out <= 0f))
                {
                    // Into the crown of its tree and gone for the night.
                    b.Out = max(0f, b.Out - Dt * 1.5f);
                    b.At += clamp(to, -4f, 4f) * Dt;
                    if (b.Out <= 0f) { b.At = goal; b.Speed = float3(sin(b.Own * 9f), 2.5f, cos(b.Own * 9f)) * 2f; }
                }
                else
                {
                    b.Out = min(1f, b.Out + Dt * 0.8f);
                    float3 push = apart * 5.5f + (same - b.Speed) * 1.35f * (1f - near) + (middle - b.At) * 0.16f * (1f - near);
                    push += to / max(far, 1f) * (home ? 9f : 4.6f) * saturate(far / 9f) + k.Drift * 0.35f;
                    push += float3(sin(Time * 0.7f + b.Own * 40f), 0.5f * sin(Time * 0.9f + b.Own * 70f), cos(Time * 0.6f + b.Own * 55f)) * 0.8f;
                    float floor = max(Ground.Height(b.At.x, b.At.z), 0f) + (home ? 4f : k.Floor);
                    push.y += 5f * saturate((floor - b.At.y) * 0.2f);
                    float limit = 15f;
                    float force = length(push);
                    if (force > limit) push *= limit / force;
                    float3 v = b.Speed + push * Dt;
                    float speed = length(v), pace = k.Pace * (0.92f + 0.16f * b.Own) * (1f - 0.45f * near) - v.y * 0.25f;
                    v = v / max(speed, 1e-3f) * lerp(speed, clamp(pace, 4f, 17f), saturate(Dt * 1.6f));
                    b.At += v * Dt;
                    b.Speed = v;

                    // Lean into the curve.
                    float3 way = v / max(length(v), 1e-3f), right = normalizesafe(cross(up(), way), float3(1f, 0f, 0f));
                    float side = clamp(dot(push, right) * 0.09f, -0.95f, 0.95f);
                    quat look = quat.LookRotationSafe(way, normalizesafe(up() + right * side * 1.3f, up()));
                    b.Turn = slerp(b.Turn, look, saturate(Dt * 4.5f));
                    float work = saturate(0.45f + v.y * 0.13f + 0.55f * sin(Time * 0.8f + b.Own * 30f) + near * 0.5f);
                    b.Work = lerp(b.Work, work, saturate(Dt * 2.5f));
                }
                b.Phase = frac(b.Phase + Dt * lerp(2.1f, 3.7f, b.Work) * (0.9f + 0.2f * b.Own));
                Birds[k.First + i] = b;
                if (b.Out <= 0f || !Sight.Sees(b.At, 1f, 620f, out float d2)) continue;
                Shown.Add(new Critter { At = b.At, Scale = (0.9f + 0.3f * b.Own) * b.Out, Turn = b.Turn, Anim = float4(b.Phase, b.Work * 0.9f, b.Own, 0f) }, d2 > 60f);
            }
        }
    }

    /// <summary>Flocks far above the island. They sweep over the places that are awake, swirl around the whale rock and settle
    /// in the forest at dusk.</summary>
    public sealed class FarBirds : IDisposable
    {
        sealed class Leader { public Vector3 At, Around; public float Radius, High, Angle, Spin = 1f, For, Wave; public bool Circles; }

        readonly CrowdBatch _batch;
        readonly Leader[] _leaders;
        NativeArray<Wingbeat> _birds;
        NativeArray<Swarm> _swarms;
        NativeArray<float3> _roosts;
        readonly System.Collections.Generic.List<Vector3> _sights = new System.Collections.Generic.List<Vector3>();
        Random _rng;
        public Transform WhaleRock;
        Vector3 _rock;
        public CrowdBatch Batch => _batch;

        public FarBirds(int flocks, int each, Vector3 rock, uint seed)
        {
            _rng = Random.CreateFromIndex(seed);
            _rock = rock;
            _batch = new CrowdBatch("bird_far", CritterKind.Bird, flocks * each, "feather_main", false);
            _birds = new NativeArray<Wingbeat>(flocks * each, Allocator.Persistent);
            _swarms = new NativeArray<Swarm>(flocks, Allocator.Persistent);
            _leaders = new Leader[flocks];
            // They sleep in the tops of the forest.
            int n = 0;
            var roosts = new float3[64];
            var trees = Scatter.Trees;
            Vector3 wood = Island.HasPlace("giant_tree") ? Island.Place("giant_tree") : Vector3.zero;
            for (int i = 0; i < trees.Count && n < roosts.Length; i += 3)
                if (trees[i].w > 6f && new Vector2(trees[i].x - wood.x, trees[i].z - wood.z).sqrMagnitude < 90f * 90f) roosts[n++] = new float3(trees[i].x, trees[i].y + trees[i].w * 0.85f, trees[i].z);
            _roosts = new NativeArray<float3>(n, Allocator.Persistent);
            for (int i = 0; i < n; i++) _roosts[i] = roosts[i];
            for (int f = 0; f < flocks; f++)
            {
                float a = f * 2.4f + 1f;
                var l = _leaders[f] = new Leader { At = rock + new Vector3(Mathf.Cos(a) * 150f, 20f, Mathf.Sin(a) * 150f), Spin = (f & 1) == 0 ? 1f : -1f, Wave = f * 11f };
                for (int i = 0; i < each; i++)
                    _birds[f * each + i] = new Wingbeat { At = (float3)l.At + _rng.NextFloat3Direction() * _rng.NextFloat(2f, 12f), Speed = _rng.NextFloat3Direction() * 6f, Turn = quat.identity, Own = _rng.NextFloat(), Phase = _rng.NextFloat(), Out = 1f };
                _swarms[f] = new Swarm { First = f * each, Count = each, Pace = 11f, Floor = 26f };
            }
        }

        /// <summary>A place worth flying over.</summary>
        public void AddSight(Vector3 at) => _sights.Add(at);

        /// <summary>Something wonderful has happened there: everybody goes to look.</summary>
        public void Celebrate(Vector3 at)
        {
            foreach (var l in _leaders) { l.Around = at; l.Circles = true; l.Radius = _rng.NextFloat(22f, 40f); l.High = Mathf.Max(at.y, 0f) + _rng.NextFloat(28f, 46f); l.For = _rng.NextFloat(28f, 45f); }
        }

        void Next(Leader l)
        {
            Vector3 rock = WhaleRock != null ? WhaleRock.position : SkyWhale.Current != null && SkyWhale.Current.Body != null ? SkyWhale.Current.Body.position : _rock;
            if (l.Circles || _sights.Count == 0 || _rng.NextFloat() < 0.35f)
            {
                if (_sights.Count > 0 && l.Circles)
                {
                    // A long line across the island.
                    Vector3 to = _sights[_rng.NextInt(_sights.Count)];
                    l.Circles = false; l.Around = to; l.High = Mathf.Max(to.y, 0f) + _rng.NextFloat(30f, 62f); l.For = 45f;
                    return;
                }
                l.Circles = true; l.Around = rock; l.Radius = _rng.NextFloat(46f, 78f); l.High = rock.y + _rng.NextFloat(-14f, 26f); l.For = _rng.NextFloat(35f, 75f);
                return;
            }
            Vector3 over = _sights[_rng.NextInt(_sights.Count)];
            l.Circles = _rng.NextFloat() < 0.3f; l.Around = over; l.Radius = _rng.NextFloat(30f, 55f); l.High = Mathf.Max(over.y, 0f) + _rng.NextFloat(32f, 60f); l.For = l.Circles ? _rng.NextFloat(18f, 35f) : 45f;
        }

        public JobHandle Schedule(float dt, in Sight sight)
        {
            if (!_batch.Ready) return default;
            bool dusk = Senses.Night > 0.45f || Senses.Rain > 0.7f;
            int awake = Mathf.CeilToInt(Mathf.Lerp(1f, _swarms.Length, (Senses.Lively - 0.35f) / 0.65f));
            for (int f = 0; f < _swarms.Length; f++)
            {
                var l = _leaders[f];
                var s = _swarms[f];
                l.For -= dt;
                Vector3 goal;
                if (l.Circles)
                {
                    l.Angle += l.Spin * dt * s.Pace / Mathf.Max(l.Radius, 10f);
                    float r = l.Radius * (1f + 0.25f * Mathf.Sin(l.Angle * 0.7f + l.Wave));
                    goal = new Vector3(l.Around.x + Mathf.Sin(l.Angle) * r, l.High, l.Around.z + Mathf.Cos(l.Angle) * r);
                }
                else goal = new Vector3(l.Around.x, l.High, l.Around.z);
                l.Wave += dt;
                // The point they follow swings from side to side and up and down, so the flock keeps folding over itself.
                Vector3 way = goal - l.At;
                float left = way.magnitude;
                Vector3 step = Vector3.ClampMagnitude(way, s.Pace * dt * 1.05f);
                l.At += step;
                Vector3 across = Vector3.Cross(Vector3.up, left > 0.1f ? way / left : Vector3.forward);
                Vector3 swing = across * (9f * Mathf.Sin(l.Wave * 0.43f)) + Vector3.up * (6f * Mathf.Sin(l.Wave * 0.31f + 1f));
                if (l.For <= 0f || (!l.Circles && left < 12f)) Next(l);
                s.Lead = l.At + swing;
                s.Drift = dt > 1e-4f ? step / dt : Vector3.zero;
                s.Roosting = (byte)(dusk || f >= awake ? 1 : 0);
                _swarms[f] = s;
            }
            return new FlockJob { Birds = _birds, Swarms = _swarms, Roosts = _roosts, Ground = Habitat.Map, Sight = sight, Shown = _batch.Shown, Dt = Mathf.Min(dt, 0.05f), Time = Senses.Now }.Schedule();
        }

        public void Draw() => _batch.Draw();
        public void Dispose() { _batch.Dispose(); _birds.Dispose(); _swarms.Dispose(); _roosts.Dispose(); }
    }
}
