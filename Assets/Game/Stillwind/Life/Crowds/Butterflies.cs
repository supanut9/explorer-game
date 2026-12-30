using System;
using System.Collections.Generic;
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
    /// <summary>One butterfly or dragonfly.</summary>
    public struct Flier
    {
        public float3 At, Speed, Goal;
        public quat Turn;
        public float Phase, Own, Beat, Fold, Wait, Grown;
        /// <summary>0 on the way, 1 resting, 2 sitting on the player, 3 wants a new place.</summary>
        public byte Mood;
        public Random Rng;
    }

    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct FlutterJob : IJob
    {
        public NativeArray<Flier> Fliers;
        public GroundMap Ground;
        public Sight Sight;
        public Shown Shown;
        public float Dt, Time, Range, Active, Gust;
        public float3 Player, PlayerSpeed, Hand, Wind;
        public quat HandTurn;
        /// <summary>The one that has been chosen to land on the player, or -1.</summary>
        public int Guest;
        public bool Dragonfly;
        public float Scare;

        public void Execute()
        {
            Shown.Clear();
            for (int i = 0; i < Fliers.Length; i++)
            {
                Flier f = Fliers[i];
                bool wanted = i < Active * Fliers.Length && f.Mood != 3;
                f.Grown = saturate(f.Grown + Dt * (wanted ? 0.9f : -0.7f));
                if (Dragonfly) Dart(ref f); else Flit(ref f, i == Guest);
                Fliers[i] = f;
                if (f.Grown <= 0f || !Sight.Sees(f.At, 0.1f, Range, out float d)) continue;
                float scale = (0.85f + 0.4f * frac(f.Own * 9.1f)) * smoothstep(0f, 1f, f.Grown) * smoothstep(Range, Range * 0.75f, d) * (Dragonfly ? 1.15f : 1.25f);
                Shown.Add(new Critter { At = f.At, Scale = scale, Turn = f.Turn, Anim = float4(frac(f.Phase), f.Beat, f.Own, f.Fold) }, d > 11f);
            }
        }

        void Flit(ref Flier f, bool guest)
        {
            float3 off = f.At - Player;
            off.y -= 0.8f;
            float near = length(off), rush = length(PlayerSpeed);
            bool disturbed = (near < 1.5f && rush > 0.6f) || Scare > near;
            if (f.Mood == 2)
            {
                if (!guest) { f.Mood = 0; Next(ref f, 2.4f); f.Speed = float3(0f, 1.4f, 0f); return; } // off it goes, from where it sat
                // On the hand or in the hair. The wings open and close as slowly as breathing.
                f.At = Hand;
                f.Turn = slerp(f.Turn, HandTurn, saturate(Dt * 4f));
                f.Speed = 0f; f.Beat = lerp(f.Beat, 0f, saturate(Dt * 6f));
                f.Fold = lerp(f.Fold, 0.75f + 0.62f * sin(Time * 1.5f + f.Own * 6f), saturate(Dt * 4f));
                return;
            }
            if (f.Mood == 1)
            {
                f.Wait -= Dt;
                f.Beat = lerp(f.Beat, 0f, saturate(Dt * 7f));
                float sway = 0.09f * Gust * sin(Time * 2.3f + f.Own * 20f);
                f.Fold = lerp(f.Fold, 0.85f + 0.55f * sin(Time * (0.9f + f.Own) + f.Own * 9f) + sway, saturate(Dt * 3f));
                f.At = f.Goal + Wind * (sway * 0.3f);
                if (!disturbed && !guest && f.Wait > 0f) return;
                f.Mood = 0;
                Next(ref f, disturbed ? 5f : 2.6f);
                if (disturbed) { f.Speed = normalizesafe(float3(off.x, 0f, off.z)) * 1.2f + float3(0f, 2.1f, 0f); f.Goal.y += 0.9f; }
                return;
            }
            if (guest) f.Goal = Hand;
            else if (disturbed && f.Wait <= 0f) { f.Wait = 1f; Next(ref f, 5f); f.Goal += normalizesafe(float3(off.x, 0f, off.z)) * 2f + float3(0f, 0.8f, 0f); f.Speed.y += 1.2f; }
            f.Wait -= Dt;

            float3 to = f.Goal - f.At;
            float left = length(to);
            // Butterflies never fly straight. Every beat throws them up and a little aside.
            f.Phase += Dt * lerp(8.5f, 11f, f.Own);
            float kick = sin(f.Phase * 6.2831853f);
            float t = Time * 1.9f + f.Own * 50f;
            float3 stray = float3(sin(t) + sin(t * 2.3f + 1f), 0.7f * sin(t * 1.7f + 2f), cos(t * 1.3f) + cos(t * 2.9f + 4f)) * saturate(left * 0.9f - 0.15f);
            float3 want = to / max(left, 0.01f) * (guest ? 1.1f + 0.12f * min(left, 14f) : 1.35f) * saturate(left * 1.6f + 0.15f) + stray * 0.85f + Wind * (Gust * 0.35f * saturate(left));
            f.Speed += (want - f.Speed) * saturate(Dt * 3.2f);
            f.At += (f.Speed + float3(0f, kick * 0.42f * saturate(left * 2f), 0f)) * Dt;
            float floor = Ground.Height(f.At.x, f.At.z) + 0.16f;
            if (f.At.y < floor) { f.At.y = floor; f.Speed.y = max(f.Speed.y, 0.2f); }
            float pause = saturate(sin(Time * 1.1f + f.Own * 31f) * 4f - 2.6f) * saturate(-to.y + 0.6f);      // short glides
            f.Beat = lerp(f.Beat, 1.05f * (1f - 0.8f * pause), saturate(Dt * 9f));
            f.Fold = lerp(f.Fold, 0.22f + 0.25f * pause, saturate(Dt * 8f));
            Aim(ref f, 5f, 0.35f);
            if (left > (guest ? 0.05f : 0.09f)) return;
            if (!guest && f.At.y - Ground.Height(f.At.x, f.At.z) > 0.6f) { Next(ref f, 2.6f); return; }     // up in the air there is nothing to sit on
            f.Mood = (byte)(guest ? 2 : 1);
            f.Wait = f.Rng.NextFloat(2.5f, 9f);
        }

        // Hangs in the air as if nailed there, then is somewhere else.
        void Dart(ref Flier f)
        {
            f.Phase += Dt * 23f;
            f.Beat = 0.5f; f.Fold = 0.06f;
            f.Wait -= Dt;
            float3 off = f.At - Player;
            if (length(off - float3(0f, 0.9f, 0f)) < 1.3f && f.Wait > 0.05f || Scare > length(off)) f.Wait = 0f;
            if (f.Wait <= 0f)
            {
                f.Wait = f.Rng.NextFloat(0.5f, 3.4f);
                float2 d = f.Rng.NextFloat2Direction() * f.Rng.NextFloat(0.6f, 3.6f);
                float3 g = f.At + float3(d.x, 0f, d.y);
                // Not too far from the reeds where it lives.
                float3 home = float3(f.Goal.x, 0f, f.Goal.z);
                if (distance(g.xz, home.xz) > 7f) g = lerp(g, home, 0.6f);
                g.y = max(Ground.Height(g.x, g.z), Ground.LakeLevel) + f.Rng.NextFloat(0.25f, 1.3f);
                f.Speed = g;        // while darting, Speed remembers where it goes
            }
            float3 to = f.Speed - f.At;
            float left = length(to), pace = min(left * 7f, 6.5f);
            f.At += to / max(left, 1e-3f) * min(pace * Dt, left) + float3(sin(Time * 7f + f.Own * 9f), cos(Time * 6.1f + f.Own * 17f), sin(Time * 5.3f)) * (0.03f * Dt);
            if (left > 0.12f)
            {
                quat look = quat.LookRotationSafe(float3(to.x, to.y * 0.3f, to.z), up());
                f.Turn = slerp(f.Turn, mul(look, quat.RotateX(0.3f * saturate(left))), saturate(Dt * 14f));
            }
        }

        void Aim(ref Flier f, float rate, float nose)
        {
            float3 flat = float3(f.Speed.x, 0f, f.Speed.z);
            if (lengthsq(flat) < 0.01f) return;
            quat look = mul(quat.LookRotationSafe(flat, up()), quat.RotateX(-nose));
            f.Turn = slerp(f.Turn, look, saturate(Dt * rate));
        }

        // The next flower: a spot close by, at the height of the blossoms.
        void Next(ref Flier f, float reach)
        {
            float2 d = f.Rng.NextFloat2Direction() * reach * (0.35f + 0.65f * f.Rng.NextFloat());
            float3 g = float3(f.At.x + d.x, 0f, f.At.z + d.y);
            g.y = Ground.Height(g.x, g.z) + f.Rng.NextFloat(0.22f, 0.46f);
            f.Goal = g;
            f.Wait = 0.6f;
        }
    }

    /// <summary>Butterflies over the flower meadows and dragonflies at the lake. There are only as many as fit around the
    /// player, and they move house when nobody looks.</summary>
    public sealed class Butterflies : IDisposable
    {
        struct Patch { public Vector3 At; public float Radius; }

        readonly CrowdBatch _batch;
        NativeArray<Flier> _fliers;
        readonly List<Patch> _patches = new List<Patch>();
        readonly bool _dragonfly;
        Random _rng;
        int _guest = -1, _next;
        float _sat, _coming, _scare, _active, _shy, _lift, _calm;
        Vector3 _ahead, _perch;
        /// <summary>How many of them prefer the hair to the hand.</summary>
        public static float InTheHair = 0.4f;
        static Mesh s_Sheet;
        static readonly List<Vector3> s_Points = new List<Vector3>();
        Transform _hand;
        bool _head;

        public Butterflies(bool dragonfly, int count, uint seed)
        {
            _dragonfly = dragonfly;
            _rng = Random.CreateFromIndex(seed);
            _batch = new CrowdBatch(dragonfly ? "dragonfly" : "butterfly", CritterKind.Butterfly, count, dragonfly ? "fish_teal" : "feather_main", true);
            _fliers = new NativeArray<Flier>(count, Allocator.Persistent);
            for (int i = 0; i < count; i++) _fliers[i] = new Flier { Mood = 3, Own = _rng.NextFloat(), Phase = _rng.NextFloat(), Turn = quat.identity, Rng = Random.CreateFromIndex(seed + 100u + (uint)i) };
            if (dragonfly) _batch.Colours(Color.white, new Color(0.6f, 0.85f, 1.4f), new Color(1.6f, 0.65f, 0.5f), new Color(0.9f, 1.25f, 0.6f));
            else _batch.Colours(new Color(1f, 0.97f, 0.86f), new Color(1f, 0.72f, 0.28f), new Color(0.5f, 0.72f, 1f), new Color(1f, 0.55f, 0.5f));
        }

        public void AddPatch(Vector3 centre, float radius) => _patches.Add(new Patch { At = centre, Radius = radius });
        public void Startle(Vector3 at, float radius) { if (Senses.Distance(at) < radius + 4f) _scare = Mathf.Max(_scare, radius); }
        public CrowdBatch Batch => _batch;

        // For the dog. Only while no job is at work, which is so whenever an animal thinks or acts.

        /// <summary>The nearest one low enough to jump at, or -1.</summary>
        public int Nearest(Vector3 at, float reach)
        {
            int best = -1;
            reach *= reach;
            for (int i = 0; i < _fliers.Length; i++)
            {
                var f = _fliers[i];
                if (f.Mood > 1 || f.Grown < 0.9f || i == _guest || f.At.y - at.y > 1.5f) continue;
                float d = distancesq(f.At, at);
                if (d < reach) { reach = d; best = i; }
            }
            return best;
        }

        public bool Where(int i, out Vector3 at)
        {
            at = default;
            if (i < 0 || i >= _fliers.Length) return false;
            var f = _fliers[i];
            at = f.At;
            return f.Mood <= 1 && f.Grown > 0.5f && i != _guest;
        }

        /// <summary>Teeth snap shut. It is already somewhere else.</summary>
        public void Shoo(int i, Vector3 from)
        {
            if (i < 0 || i >= _fliers.Length) return;
            var f = _fliers[i];
            float3 off = f.At - (float3)from; off.y = 0f;
            float3 away = normalizesafe(off, float3(0f, 0f, 1f));
            f.Mood = 0; f.Wait = 1.2f;
            f.Goal = f.At + away * 2.6f + float3(0f, 1.1f, 0f);
            f.Speed = away * 1.3f + float3(0f, 2.4f, 0f);
            _fliers[i] = f;
        }

        public JobHandle Schedule(float dt, in Sight sight)
        {
            if (!_batch.Ready) return default;
            float mood = Mathf.Clamp01(1f - Senses.Night * 1.6f) * Mathf.Clamp01(1f - Senses.Rain * 2.5f);
            _active = Mathf.MoveTowards(_active, mood * Mathf.Lerp(0.35f, 1f, (Senses.Lively - 0.35f) / 0.65f), dt * 0.2f);
            for (int i = 0; i < 3; i++) Rehome(_next++ % _fliers.Length);
            Vector3 seat = Seat(dt, out Quaternion turn);
            float scare = _scare;
            _scare = Mathf.Max(0f, _scare - dt * 20f);
            return new FlutterJob
            {
                Fliers = _fliers, Ground = Habitat.Map, Sight = sight, Shown = _batch.Shown, Dt = Mathf.Min(dt, 0.05f), Time = Senses.Now, Range = _dragonfly ? 34f : 42f, Active = _active, Gust = Wind.Strength,
                Player = Senses.At, PlayerSpeed = Senses.Velocity, Hand = seat, HandTurn = turn, Wind = new float3(Wind.Direction.x, 0f, Wind.Direction.z), Guest = _guest, Dragonfly = _dragonfly, Scare = scare
            }.Schedule();
        }

        // Those far behind the player get a new home further on, out of sight.
        void Rehome(int i)
        {
            var f = _fliers[i];
            if (i == _guest) return;
            float away = Vector3.Distance(f.At, Senses.Eye);
            if (f.Mood != 3)
            {
                if (away < 48f) return;
                f.Mood = 3;
            }
            if (f.Grown > 0f && away < 44f) { _fliers[i] = f; return; }
            f.Grown = 0f;
            for (int t = 0; t < 5; t++)
            {
                float2 d = _rng.NextFloat2Direction() * _rng.NextFloat(4f, 34f);
                Vector3 at = Senses.Eye + new Vector3(d.x, 0f, d.y);
                if (!Inside(at)) continue;
                at.y = Island.Height(at.x, at.z);
                if (_dragonfly)
                {
                    float deep = Habitat.Depth(at.x, at.z, out float level);
                    if (deep > 1.6f || (deep <= 0f && at.y > Island.Data.lakeLevel + 1.2f)) continue;
                    at.y = Mathf.Max(at.y, level) + _rng.NextFloat(0.3f, 1.2f);
                }
                else
                {
                    if (Island.Surface(at.x, at.z) != GroundKind.Grass || !Island.Walkable(at.x, at.z)) continue;
                    at.y += _rng.NextFloat(0.25f, 0.45f);
                }
                f.At = f.Goal = at;
                f.Speed = _dragonfly ? (float3)at : new float3(0f);
                f.Mood = (byte)(_dragonfly ? 0 : 1); f.Wait = _rng.NextFloat(0.5f, 6f); f.Fold = 0.9f; f.Beat = 0f;
                f.Turn = quat.RotateY(_rng.NextFloat(6.28f));
                break;
            }
            _fliers[i] = f;
        }

        bool Inside(Vector3 at)
        {
            foreach (var p in _patches) { float dx = at.x - p.At.x, dz = at.z - p.At.z; if (dx * dx + dz * dz < p.Radius * p.Radius) return true; }
            return false;
        }

        // Whoever has a guest on the hand lifts it very slowly and looks. With one in the hair there is nothing to see but the sky.
        void Regard(IPlayer player, Vector3 at)
        {
            if (player.State != MoveState.Ground || Game.Mode != GameMode.Play && Game.Mode != GameMode.Photo) return;
            if (_head) { player.LookAt(player.Head.position + _ahead * 0.5f + Vector3.up * 0.7f, 0.5f); return; }
            player.LookAt(at, 0.5f);
            if (player.Held != null || Senses.Low || Time.time < _lift) return; // to lift the hand they would get up from the grass
            _lift = Time.time + 0.05f;
            // Straight ahead, where a hand gets without turning or a step: either would chase it away.
            player.Reach(player.Position + Vector3.up * Mathf.Lerp(0.66f, 1.0f, Mathf.SmoothStep(0f, 1f, (_sat - 0.3f) / 1.8f)) + _ahead * 0.45f);
        }

        // Five seconds without a movement, and somebody is curious about you.
        Vector3 Seat(float dt, out Quaternion turn)
        {
            turn = Quaternion.identity;
            if (_dragonfly || !Senses.There) { _guest = -1; return default; }
            var player = Player.Current;
            _shy -= dt;
            // A film, the wide letters after it, or somebody who speaks: nobody would see it then, only a hand held out for nothing.
            // One that sits already stays for a photograph, and while somebody reads its page in the journal.
            bool about = Game.Playing || _guest >= 0 && (Game.Mode == GameMode.Photo || Game.Mode == GameMode.Journal || Game.Mode == GameMode.Paused);
            bool busy = player.HandBusy && !(_guest >= 0 && _head && Game.Mode == GameMode.Photo); // who has one in the hair may wave for the picture
            bool works = Senses.Held && !Senses.Low; // at a kite, a telescope or a wheel: one looks elsewhere, often through another lens
            bool calm = Senses.StillFor > 0f && !busy && !works && !player.InteractHeld && about && !(Cam.Rig != null && Cam.Rig.InFilm) && !VillagerSystem.Loud && !VillagerSystem.Talking && !VillagerSystem.Waiting(player.Position);
            _calm = calm ? _calm + dt : 0f;
            if (_guest >= 0)
            {
                bool gone = _hand == null || !calm || _active < 0.05f || Home.Now != null;
                var g = _fliers[_guest];
                if (!gone && g.Mood == 2)
                {
                    // The first time the view comes round: it is small, and the explorer's back is in front of it.
                    if (_sat < 0.5f && _sat + dt >= 0.5f && Game.Playing && !Progress.Found("butterfly")) Cam.Rig?.Closer(g.At, 7f, 125f);
                    _sat += dt;
                    Regard(player, g.At);
                    if (_sat > 1.8f && Game.Playing && Senses.InView(g.At, 14f)) Progress.Discover("butterfly");
                    if (_sat > 22f) gone = true;
                }
                else if (!gone && (_coming += dt) > 20f) gone = true;
                if (gone) { _guest = -1; _shy = 7f; return default; }
            }
            else if (_calm > 5f && _shy <= 0f && _active > 0.1f && Home.Now == null) // none comes through a wall
            {
                float best = 18f; // at the beginning few are about
                for (int i = 0; i < _fliers.Length; i++)
                {
                    var f = _fliers[i];
                    if (f.Mood == 3 || f.Grown < 0.9f || i >= _active * _fliers.Length) continue;
                    float d = Vector3.Distance(f.At, Senses.At);
                    if (d < best) { best = d; _guest = i; }
                }
                _shy = 1f;
                if (_guest < 0) return default;
                _sat = _coming = 0f;
                _head = player.HandR == null || _rng.NextFloat() < InTheHair;
                _hand = _head ? player.Head : player.HandR;
                _ahead = Flat(player.Forward);
                if (_head) _perch = _hand.InverseTransformPoint(Crown(player));
            }
            if (_guest < 0 || _hand == null) return default;
            Vector3 look = Senses.Forward; look.y = 0f;
            turn = Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look : Vector3.forward) * Quaternion.Euler(_head ? -15f : -30f, _head ? 160f : 35f, 0f);
            return _head ? _hand.TransformPoint(_perch) : _hand.position + Vector3.up * 0.035f;
        }

        // Where the hair ends, a little in front of the middle. Everybody has a different head of it, so it is measured.
        static Vector3 Crown(IPlayer player)
        {
            Vector3 head = player.Head.position + Flat(player.Forward) * 0.05f, top = head + Vector3.up * 0.1f;
            if (s_Sheet == null) s_Sheet = new Mesh { name = "Hair, measured", hideFlags = HideFlags.DontSave };
            foreach (var skin in player.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (skin.sharedMesh == null || !skin.enabled) continue;
                skin.BakeMesh(s_Sheet, true);
                s_Sheet.GetVertices(s_Points);
                Matrix4x4 to = skin.transform.localToWorldMatrix;
                foreach (var v in s_Points)
                {
                    Vector3 p = to.MultiplyPoint3x4(v), off = p - head;
                    if (p.y > top.y && p.y < head.y + 0.6f && off.x * off.x + off.z * off.z < 0.0016f) top.y = p.y;
                }
            }
            return top + Vector3.up * 0.012f;
        }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

        public void Draw()
        {
            if (Home.Now != null && (Home.Now.Door == null || Home.Now.Door.Ajar < 0.02f)) return; // they know nothing of walls, and one would see them fly through a closed room
            _batch.Draw();
        }
        public void Dispose() { _batch.Dispose(); _fliers.Dispose(); }
    }
}
