using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;

namespace Stillwind
{
    public struct Fish { public float3 At, Speed; public quat Turn; public float Phase, Own, Panic, Bend; }

    public struct School
    {
        public float3 Home, Goal, Food;
        public float Reach, Level, Room, Pace, Size, Hungry, Turn;
        public int First, Count;
        public byte Awake;
        /// <summary>How fast the water moves and where to, zero in still water.</summary>
        public float3 Stream;
        // A fish on its way through the air: which one, from where to where, how high, how far through.
        public int Jumper;
        public float3 From, To;
        public float High, Leap;
    }

    /// <summary>Something that scares fish: a splash, a swimmer, a thrown stone.</summary>
    public struct Scare { public float3 At; public float Radius, Power; }

    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct SwimJob : IJob
    {
        public NativeArray<Fish> Fish;
        [ReadOnly] public NativeArray<School> Schools;
        [ReadOnly] public NativeArray<Scare> Scares;
        public int SchoolCount, ScareCount;
        public GroundMap Ground;
        public Sight Sight;
        public Shown Shown;
        public float Dt, Range, FarFrom;

        public void Execute()
        {
            Shown.Clear();
            for (int s = 0; s < SchoolCount; s++) if (Schools[s].Awake != 0) Swim(Schools[s]);
        }

        void Swim(in School k)
        {
            float3 middle = 0f;
            for (int i = 0; i < k.Count; i++) middle += Fish[k.First + i].At;
            middle /= max(k.Count, 1);
            bool hungry = k.Hungry > 0f;
            float body = k.Size;
            for (int i = 0; i < k.Count; i++)
            {
                Fish f = Fish[k.First + i];
                if (k.Jumper == i) { Leap(ref f, k); Fish[k.First + i] = f; Show(f, k); continue; }

                // Look at the neighbours: keep off, turn the same way, stay together. The nearest ones count.
                float3 apart = 0f, same = 0f;
                float weight = 0f;
                for (int j = 0; j < k.Count; j++)
                {
                    if (j == i) continue;
                    Fish o = Fish[k.First + j];
                    float3 d = f.At - o.At;
                    float r2 = lengthsq(d), near = body * 1.15f;
                    if (r2 < near * near) apart += d * (near / max(sqrt(r2), 0.02f) - 1f) / near;
                    float w = 1f / (1f + r2 / (body * body * 4f));
                    same += o.Speed * w; weight += w;
                }
                same = weight > 0f ? same / weight : f.Speed;

                float3 push = apart * 3.2f + (same - f.Speed) * 1.5f + (middle - f.At) * 0.22f;
                float3 goal = (hungry ? k.Food : k.Goal) - f.At;
                float far = length(goal);
                push += goal / max(far, 0.4f) * (hungry ? 3f : 0.75f) * saturate(far / (hungry ? 0.6f : 1.4f));
                // A mind of its own, a little.
                push += float3(sin(f.Own * 61f + f.Phase * 1.7f), 0.35f * sin(f.Own * 37f + f.Phase * 1.1f), cos(f.Own * 83f + f.Phase * 1.3f)) * 0.22f;
                // In a river they face the current and swim just hard enough to stay.
                push -= (k.Stream + f.Speed) * (lengthsq(k.Stream) > 0f ? 0.9f : 0f);

                for (int j = 0; j < ScareCount; j++)
                {
                    float3 d = f.At - Scares[j].At;
                    d.y *= 0.5f;
                    float r = length(d), close = 1f - r / Scares[j].Radius;
                    if (close <= 0f) continue;
                    push += d / max(r, 0.05f) * close * 26f * Scares[j].Power;
                    f.Panic = max(f.Panic, saturate(close * 1.6f) * Scares[j].Power);
                }
                f.Panic = max(0f, f.Panic - Dt * 0.55f);

                // Between the bottom and the surface, and back before it gets shallow.
                float bottom = Ground.Height(f.At.x, f.At.z) + body * 0.55f, top = k.Level - body * (hungry ? 0.2f : 0.5f);
                push.y += 7f * saturate((bottom + 0.25f - f.At.y) * 3f) - 7f * saturate((f.At.y - top + 0.12f) * 4f);
                float3 ahead = f.At + f.Speed * 0.7f;
                if (Ground.Height(ahead.x, ahead.z) > k.Level - k.Room) push += normalizesafe(float3(k.Home.x - f.At.x, 0f, k.Home.z - f.At.z)) * 7f;

                float most = k.Pace * (1f + 3.6f * f.Panic + (hungry ? 1.3f : 0f)), least = k.Pace * 0.35f;
                float3 v = f.Speed + push * Dt * (1f + 2.5f * f.Panic);
                v.y *= 1f - saturate(Dt * 1.2f);
                float speed = length(v);
                v = v / max(speed, 1e-4f) * lerp(clamp(speed, least, most), k.Pace * 0.85f, saturate(Dt * (f.Panic > 0f ? 0.2f : 1.1f)));
                f.Speed = v;
                f.At += (v + k.Stream) * Dt;
                if (f.At.y > top) f.At.y = lerp(f.At.y, top, saturate(Dt * 6f));
                if (f.At.y < bottom && bottom < top) f.At.y = lerp(f.At.y, bottom, saturate(Dt * 6f));

                float3 look = float3(v.x, clamp(v.y, -0.55f * length(v.xz), 0.55f * length(v.xz)), v.z);
                quat to = quat.LookRotationSafe(look, up());
                float3 was = rotate(f.Turn, forward());
                f.Turn = slerp(f.Turn, to, saturate(Dt * (6f + 8f * f.Panic)));
                float bend = clamp(cross(was, rotate(f.Turn, forward())).y / max(Dt, 1e-3f) * 0.14f, -0.5f, 0.5f);
                f.Bend = lerp(f.Bend, -bend, saturate(Dt * 7f));
                f.Phase += Dt * (0.7f + 1.9f * length(v) / max(body * 3f, 0.3f));
                f.Phase -= floor(f.Phase / 64f) * 64f;
                Fish[k.First + i] = f;
                Show(f, k);
            }
        }

        // Up through the surface, a glittering bow, and back in, nose first.
        void Leap(ref Fish f, in School k)
        {
            float t = k.Leap;
            float3 at = lerp(k.From, k.To, t), along = k.To - k.From;
            at.y += k.High * 4f * t * (1f - t);
            f.At = at;
            f.Speed = along * 0.8f;
            float3 way = float3(along.x, k.High * 4f * (1f - 2f * t) + along.y, along.z);
            f.Turn = mul(quat.LookRotationSafe(way, up()), quat.RotateZ(sin(f.Own * 40f) * 1.1f * t));
            f.Phase += Dt * 5f;
            f.Bend = 0f; f.Panic = 0f;
        }

        void Show(in Fish f, in School k)
        {
            if (!Sight.Sees(f.At, k.Size, Range, out float d)) return;
            float fast = saturate(length(f.Speed) / (k.Pace * 2.5f));
            // They come out of the blue instead of popping up.
            float scale = (0.84f + 0.32f * frac(f.Own * 13.7f)) * smoothstep(Range, Range * 0.82f, d);
            Shown.Add(new Critter { At = f.At, Scale = scale, Turn = f.Turn, Anim = float4(frac(f.Phase), 0.38f + 0.62f * fast + 0.4f * abs(f.Bend), f.Own, f.Bend) }, d > FarFrom);
        }
    }

    /// <summary>Schools of fish in the bay, the lake and the river. They turn as one, scatter from whatever falls into the water,
    /// come for bread, and now and then one jumps.</summary>
    public sealed class FishSchools : IDisposable
    {
        const int Kinds = 3, MostScares = 8;
        static readonly string[] s_Models = { "fish_a", "fish_b", "fish_c" }, s_Own = { "fish_orange", "fish_teal", "cloth_coral" };

        sealed class Kind { public CrowdBatch Batch; public NativeArray<Fish> Fish; public NativeArray<School> Schools; public int Count, SchoolCount; public JobHandle Job; }

        readonly Kind[] _kinds = new Kind[Kinds];
        // Loud things and food are noted here and handed over when no job is running.
        readonly Scare[] _heard = new Scare[MostScares];
        readonly float[] _heardFor = new float[MostScares];
        NativeArray<Scare> _scares;
        Vector3 _bread;
        bool _fed;
        Unity.Mathematics.Random _rng;
        int _heardCount, _jumpKind = -1, _jumpSchool;
        float _nextJump = 6f, _look, _under;

        public FishSchools(uint seed, int most)
        {
            _rng = Unity.Mathematics.Random.CreateFromIndex(seed);
            _scares = new NativeArray<Scare>(MostScares, Allocator.Persistent);
            for (int k = 0; k < Kinds; k++)
                _kinds[k] = new Kind { Batch = new CrowdBatch(s_Models[k], CritterKind.Fish, most, s_Own[k], true), Fish = new NativeArray<Fish>(most, Allocator.Persistent), Schools = new NativeArray<School>(6, Allocator.Persistent) };
            _kinds[0].Batch.Colours(Color.white, new Color(1f, 0.82f, 0.7f), new Color(1.05f, 0.95f, 0.75f), new Color(0.95f, 0.75f, 0.72f));
            _kinds[1].Batch.Colours(Color.white, new Color(0.85f, 0.95f, 1.1f), new Color(0.9f, 1.08f, 0.95f), new Color(1f, 0.95f, 0.85f));
            _kinds[2].Batch.Colours(Color.white, new Color(1.1f, 0.85f, 0.7f), new Color(0.8f, 0.72f, 0.75f), new Color(1.1f, 1.02f, 0.8f));
        }

        /// <summary>Adds a school. The centre is any point in the water, depth is found there.</summary>
        public void Add(int kind, Vector3 centre, float reach, int count, float size, float pace, Vector3 stream = default)
        {
            var k = _kinds[kind];
            if (!k.Batch.Ready || k.SchoolCount >= k.Schools.Length) return;
            count = Mathf.Min(count, k.Fish.Length - k.Count);
            if (count <= 0) return;
            float level = Island.WaterLevel(centre.x, centre.z, out _);
            if (level < -900f) level = centre.y;
            var s = new School { Home = float3(centre.x, level - 0.8f, centre.z), Reach = reach, Level = level, Size = size, Pace = pace, First = k.Count, Count = count, Jumper = -1, Room = size * 1.4f, Stream = stream };
            s.Goal = s.Home;
            for (int i = 0; i < count; i++)
            {
                float2 d = _rng.NextFloat2Direction() * sqrt(_rng.NextFloat()) * min(reach, 2.5f);
                float3 way = float3(_rng.NextFloat2Direction() * pace, 0f).xzy;
                k.Fish[s.First + i] = new Fish { At = s.Home + float3(d.x, _rng.NextFloat(-0.4f, 0.4f), d.y), Speed = way, Turn = quat.LookRotationSafe(way, up()), Phase = _rng.NextFloat(64f), Own = _rng.NextFloat() };
            }
            k.Schools[k.SchoolCount++] = s;
            k.Count += count;
        }

        /// <summary>A stone, a jump, a swimmer: fish within the radius shoot away.</summary>
        public void Startle(Vector3 at, float radius)
        {
            int i = _heardCount < MostScares - 1 ? _heardCount++ : 0;
            _heard[i] = new Scare { At = at, Radius = max(radius, 1f), Power = 1f };
            _heardFor[i] = 0.35f;
        }

        public void Feed(Vector3 at) { _bread = at; _fed = true; }

        void Call(Vector3 at)
        {
            for (int k = 0; k < Kinds; k++)
                for (int i = 0; i < _kinds[k].SchoolCount; i++)
                {
                    var s = _kinds[k].Schools[i];
                    if (distance(s.Home.xz, float2(at.x, at.z)) > s.Reach + 14f || abs(s.Level - at.y) > 3f) continue;
                    s.Food = float3(at.x, s.Level - s.Size * 0.5f, at.z); s.Hungry = _rng.NextFloat(7f, 10f);
                    _kinds[k].Schools[i] = s;
                }
        }

        public JobHandle Schedule(float dt, in Sight sight)
        {
            if (_fed) { _fed = false; Call(_bread); }
            for (int i = 0; i < _heardCount; i++)
            {
                if ((_heardFor[i] -= dt) > 0f) continue;
                _heardCount--;
                _heard[i] = _heard[_heardCount]; _heardFor[i] = _heardFor[_heardCount]; i--;
            }
            int scares = _heardCount;
            for (int i = 0; i < scares; i++) _scares[i] = _heard[i];
            // A swimmer is a constant, gentle scare. Someone who floats quietly gets company.
            if (Senses.Swimming && scares < MostScares) _scares[scares++] = new Scare { At = Senses.At + Vector3.up * 0.3f, Radius = 1.1f + Mathf.Min(Senses.Speed, 3f) * 0.9f, Power = 0.35f + 0.25f * Mathf.Min(Senses.Speed, 2.6f) };

            bool look = (_look -= dt) <= 0f;
            if (look) _look = 0.5f;
            Jump(dt);
            JobHandle all = default;
            for (int k = 0; k < Kinds; k++)
            {
                var kind = _kinds[k];
                if (!kind.Batch.Ready) continue;
                for (int i = 0; i < kind.SchoolCount; i++)
                {
                    var s = kind.Schools[i];
                    if (look) Rethink(ref s, 0.5f);
                    s.Hungry -= dt;
                    kind.Schools[i] = s;
                }
                kind.Job = new SwimJob { Fish = kind.Fish, Schools = kind.Schools, Scares = _scares, SchoolCount = kind.SchoolCount, ScareCount = scares, Ground = Habitat.Map, Sight = sight, Shown = kind.Batch.Shown, Dt = Mathf.Min(dt, 0.05f), Range = 52f, FarFrom = 10f }.Schedule();
                all = JobHandle.CombineDependencies(all, kind.Job);
            }
            return all;
        }

        void Rethink(ref School s, float dt)
        {
            bool near = distance(s.Home.xz, float2(Senses.Eye.x, Senses.Eye.z)) < s.Reach + 58f;
            if (near && !all(s.Stream == 0f))
            {
                // The river may still be asleep.
                float level = Island.WaterLevel(s.Home.x, s.Home.z, out _);
                near = level > Island.Height(s.Home.x, s.Home.z) + 0.45f;
                if (near) s.Level = level;
            }
            s.Awake = (byte)(near ? 1 : 0);
            if (!near || (s.Turn -= dt) > 0f) return;
            // Somewhere else, all at once.
            s.Turn = _rng.NextFloat(2.2f, 7f);
            for (int i = 0; i < 6; i++)
            {
                float2 d = _rng.NextFloat2Direction() * s.Reach * sqrt(_rng.NextFloat());
                float x = s.Home.x + d.x, z = s.Home.z + d.y, ground = Island.Height(x, z), deep = s.Level - ground;
                if (deep < s.Room + s.Size) continue;
                s.Goal = float3(x, s.Level - _rng.NextFloat(min(0.35f, deep * 0.4f), min(deep - s.Size, 2.4f)), z);
                break;
            }
        }

        void Jump(float dt)
        {
            if (_jumpKind >= 0)
            {
                var kind = _kinds[_jumpKind];
                var s = kind.Schools[_jumpSchool];
                float before = s.Leap;
                s.Leap += dt / 0.95f;
                // Rings where it leaves the water and where it comes back.
                float under = -_under / (4f * s.High), root = Mathf.Sqrt(Mathf.Max(0f, 0.25f + under));
                float up = 0.5f - root, down = 0.5f + root;
                if (before < up && s.Leap >= up) Ring(lerp(s.From, s.To, up), s.Level, 0.5f, false);
                if (before < down && s.Leap >= down) Ring(lerp(s.From, s.To, down), s.Level, 0.9f, true);
                if (s.Leap >= 1f) { s.Jumper = -1; _jumpKind = -1; _nextJump = _rng.NextFloat(7f, 24f) / Senses.Lively; }
                kind.Schools[_jumpSchool] = s;
                return;
            }
            if ((_nextJump -= dt) > 0f) return;
            _nextJump = 1.5f;
            int k = _rng.NextInt(Kinds);
            if (_kinds[k].SchoolCount == 0) return;
            int n = _rng.NextInt(_kinds[k].SchoolCount);
            var school = _kinds[k].Schools[n];
            float away = distance(school.Home, (float3)Senses.Eye);
            if (school.Awake == 0 || away > 60f) return;
            int fish = _rng.NextInt(school.Count);
            float3 at = _kinds[k].Fish[school.First + fish].At;
            if (school.Level - at.y > 0.9f) return;
            float3 way = normalizesafe(float3(_kinds[k].Fish[school.First + fish].Speed.xz, 0f).xzy, float3(0f, 0f, 1f));
            float3 to = at + way * _rng.NextFloat(1.1f, 1.9f);
            if (Island.Height(to.x, to.z) > school.Level - 0.35f) return;
            _under = school.Level - at.y;
            to.y = at.y;
            school.Jumper = fish; school.From = at; school.To = to; school.High = _under + _rng.NextFloat(0.45f, 0.8f); school.Leap = 0f;
            _kinds[k].Schools[n] = school;
            _jumpKind = k; _jumpSchool = n;
        }

        void Ring(float3 at, float level, float strength, bool back)
        {
            Vector3 p = float3(at.x, level, at.z);
            Fx.Ripple(p, 0.35f + 0.3f * strength, strength);
            if (back) { Sfx.Play("fish_jump", p, 0.6f, _rng.NextFloat(0.92f, 1.1f), 40f); Fx.Play(FxKind.Splash, p, Vector3.up, 0.3f); }
        }

        /// <summary>How many fish are in the picture and near. For the journal.</summary>
        public int Close { get; private set; }

        public void Draw()
        {
            Close = 0;
            foreach (var k in _kinds) { k.Batch.Draw(); Close += k.Batch.Near; }
        }

        public void Dispose()
        {
            foreach (var k in _kinds) { k.Batch.Dispose(); k.Fish.Dispose(); k.Schools.Dispose(); }
            _scares.Dispose();
        }
    }
}
