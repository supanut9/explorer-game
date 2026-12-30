using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;

namespace Stillwind
{
    public enum RigKind : byte { None, Quadruped, Bird, Frog, Crab, Turtle, Dolphin }

    /// <summary>Where the solver finds one body that wants a new pose.</summary>
    public unsafe struct RigRef { public RigKind Kind; [NativeDisableUnsafePtrRestriction] public void* Data; }

    /// <summary>A body that can be posed. Brains fill in wishes, a job solves all bodies at once, then Write moves the bones.</summary>
    public abstract unsafe class Rig : IDisposable
    {
        public Skeleton Bones { get; protected set; }
        public Eyes Eyes { get; protected set; }
        protected void* Memory;
        protected RigKind Kind;

        public RigRef Ref => new RigRef { Kind = Kind, Data = Memory };
        /// <summary>Head and chest in the world, as solved last.</summary>
        public abstract Vector3 HeadAt { get; }
        public abstract Vector3 ChestAt { get; }

        /// <summary>Sets where the body is and how much time has passed. Call before solving.</summary>
        public abstract void Place(Vector3 position, float yaw, float scale, Vector3 velocity, float turnRate, float dt);
        /// <summary>Forget the old pose, for animals that appear somewhere else.</summary>
        public abstract void Settle();

        public virtual void Write() => Bones.Write();

        protected T* Allocate<T>() where T : unmanaged
        {
            Memory = Fenced.New(sizeof(T), typeof(T).Name);
            return (T*)Memory;
        }

        public virtual void Dispose()
        {
            Fenced.Free(Memory);
            Memory = null;
            Bones?.Dispose();
        }
    }

    /// <summary>Solves every body on the list, spread over the worker threads.</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public unsafe struct SolveRigs : IJobParallelFor
    {
        [NativeDisableUnsafePtrRestriction] public RigRef* Rigs;
        public GroundMap Ground;

        public void Execute(int i)
        {
            switch (Rigs[i].Kind)
            {
                case RigKind.Quadruped: QuadSolver.Solve((QuadData*)Rigs[i].Data, Ground); break;
                case RigKind.Bird: BirdSolver.Solve((BirdData*)Rigs[i].Data, Ground); break;
                case RigKind.Frog: SmallSolver.Frog((SmallData*)Rigs[i].Data, Ground); break;
                case RigKind.Crab: SmallSolver.Crab((SmallData*)Rigs[i].Data, Ground); break;
                case RigKind.Turtle: SmallSolver.Turtle((SmallData*)Rigs[i].Data, Ground); break;
                case RigKind.Dolphin: DolphinSolver.Solve((DolphinData*)Rigs[i].Data); break;
            }
        }
    }

    /// <summary>Blinks. The models have no eyelids: where the eyes have a dark rim, it closes to a line (ShutEyes), otherwise they are painted over with the colour of
    /// the fur around them.</summary>
    public sealed class Eyes
    {
        readonly Renderer _renderer;
        static readonly int s_Tint = Shader.PropertyToID("_Tint");
        readonly Material[] _open, _shut;
        readonly bool[] _isEye;     // asking a material for its name makes a new string each time
        readonly Material _lid;
        readonly SkinnedMeshRenderer _body;
        readonly Mesh _wide, _line;  // the body with open and with shut eyes
        MaterialPropertyBlock _lidPaint;
        float _next = 1f, _closing;
        bool _closed;

        /// <summary>Keeps the eyes closed, for sleeping and for being petted.</summary>
        public bool Shut;

        /// <param name="animal">The whole animal: its up is up for the eyes too, whatever way the mesh itself lies.</param>
        public Eyes(Renderer renderer, Transform animal, float seed)
        {
            _renderer = renderer;
            _next = 1f + seed * 4f;
            if (renderer == null) return;
            _open = renderer.sharedMaterials;
            _body = renderer as SkinnedMeshRenderer;
            _wide = _body != null ? _body.sharedMesh : null;
            if (_body != null) _line = ShutEyes.Of(_wide, _open, _body.transform.InverseTransformDirection(animal.up).normalized);
            foreach (var m in _open) if (m != null && !IsEye(m.name)) { _lid = m; break; }
            bool any = false;
            _shut = (Material[])_open.Clone();
            _isEye = new bool[_open.Length];
            for (int i = 0; i < _shut.Length; i++)
                if (_shut[i] != null && IsEye(_shut[i].name)) { _shut[i] = _lid; any = _isEye[i] = true; }
            if (!any || _lid == null) _shut = null;
        }

        static bool IsEye(string name) => name.StartsWith("eye", StringComparison.Ordinal) || name.StartsWith("iris", StringComparison.Ordinal);

        public void Step(float dt)
        {
            if (_shut == null && _line == null) return;
            _next -= dt;
            _closing -= dt;
            if (_next <= 0f) { _closing = 0.12f; _next = 1.6f + Mathf.Repeat(_next * 977.3f + Time.time * 3.7f, 4.5f); }
            bool closed = Shut || _closing > 0f;
            if (closed == _closed) return;
            _closed = closed;
            if (_line != null) { _body.sharedMesh = closed ? _line : _wide; return; }
            _renderer.sharedMaterials = closed ? _shut : _open;
            if (_lidPaint == null) return;
            for (int i = 0; i < _isEye.Length; i++) if (_isEye[i]) _renderer.SetPropertyBlock(closed ? _lidPaint : null, i);
        }

        /// <summary>Gives this one animal its own shade: every slot whose name starts like this is multiplied by the colour,
        /// or painted over with it.</summary>
        public void Paint(string slot, Color colour, bool over = false)
        {
            if (_renderer == null) return;
            for (int i = 0; i < _open.Length; i++)
            {
                var m = _open[i];
                if (m == null || !m.name.StartsWith(slot, StringComparison.Ordinal)) continue;
                var block = new MaterialPropertyBlock();
                Color c = over || !m.HasProperty(s_Tint) ? colour : m.GetColor(s_Tint) * colour;
                c.a = 1f;
                block.SetColor(s_Tint, c);
                _renderer.SetPropertyBlock(block, i);
                if (m == _lid) _lidPaint = block;
            }
        }
    }
}
