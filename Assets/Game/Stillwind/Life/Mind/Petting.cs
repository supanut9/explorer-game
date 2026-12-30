using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>An animal that lets itself be touched or fed.</summary>
    public interface IFriendly
    {
        string FriendlyPrompt { get; }
        bool Welcomes { get; }
        /// <summary>Where the hand goes.</summary>
        Vector3 Cheek { get; }
        float ArmReach { get; }
        /// <summary>Where the hand strokes, and for how long. 0 for animals that only take food.</summary>
        Vector3 Fur => Cheek;
        float StrokeSeconds => 0f;
        /// <summary>The player reaches out: hold still.</summary>
        void HandComes(IPlayer player);
        /// <summary>The hand has arrived.</summary>
        void Touched(IPlayer player);
    }

    /// <summary>The spot on an animal the player can interact with. Sits on the animal's root object.</summary>
    [DisallowMultipleComponent]
    public sealed class PetSpot : Interactable
    {
        IFriendly _owner;
        IPlayer _player;
        Action _touch;
        Func<Vector3> _fur;
        float _late;
        bool _waiting;
        float _framed;
        Vector3 _from;

        public static void Attach(GameObject on, IFriendly owner) => on.AddComponent<PetSpot>()._owner = owner;

        public override string Prompt => _owner != null ? _owner.FriendlyPrompt : "";
        public override float Range => _owner != null ? _owner.ArmReach : 2f;
        public override Vector3 Focus => _owner != null ? _owner.Cheek : transform.position;
        public override bool Available => base.Available && !_waiting && _owner != null && _owner.Welcomes;

        public override void Interact(IPlayer player)
        {
            _player = player;
            _waiting = true;
            _late = 1.2f;
            _owner.HandComes(player);
            player.Reach(_owner.StrokeSeconds > 0f ? _owner.Fur : _owner.Cheek, _touch ??= Touch);
        }

        // Should the hand never report back, the animal is patient but not for ever.
        void Update()
        {
            if (_waiting && (_late -= Time.deltaTime) <= 0f) Touch();
            if (_framed <= 0f) return;
            _framed -= Time.deltaTime;
            bool on = _framed > 0f && _player != null && _player.Root != null && _player.State == MoveState.Ground && (_player.Position - _from).sqrMagnitude < 0.5f;
            if (on) Cam.Rig?.Regard(Focus, 0.4f, 90f); // both from the side, or the explorer hides the animal
            else { _framed = 0f; if (_player == null || _player.State != MoveState.Attached) Cam.Rig?.Relax(); } // a seat has its own view, and has just asked for it
        }

        void Touch()
        {
            if (!_waiting) return;
            _waiting = false;
            if (_player == null || _player.Root == null) return;
            _owner.Touched(_player);
            if (_owner.StrokeSeconds <= 0f) return;
            _player.Stroke(_fur ??= () => _owner.Fur, _owner.StrokeSeconds);
            _framed = _owner.StrokeSeconds;
            _from = _player.Position;
            Cam.Rig?.Frame(3.1f, 1.0f, 46f);
        }

        protected override void OnDisable()
        {
            if (_framed > 0f) Cam.Rig?.Relax();
            _framed = 0f;
            _waiting = false;
            base.OnDisable();
        }
    }

    /// <summary>A four-legged animal that enjoys company. Knows how to be petted.</summary>
    public abstract class Companionable : Quadruped, IFriendly
    {
        float _petted = -1f, _side = 1f;
        bool _felt;
        int _hearts;

        protected Companionable(string kind, string model, uint seed, float scale) : base(kind, model, seed, scale) { if (Exists) PetSpot.Attach(Object, this); }

        public abstract string FriendlyPrompt { get; }
        public virtual bool Welcomes => Present && Feet.Leap < 0f && Fear < 0.7f && _petted < 0f;
        public virtual Vector3 Cheek => Vector3.Lerp(Rig.HeadAt, Rig.ChestAt, 0.18f) + Vector3.up * (0.09f * Scale);
        public virtual float ArmReach => 1.9f;
        public float StrokeSeconds => Bliss - 0.5f;
        /// <summary>From the head down the neck to the back, as far as the arm reaches, and again, with the palm on the coat.</summary>
        public Vector3 Fur
        {
            get
            {
                if (Time.time > _combed) Comb();
                float ease = 1f - Mathf.Exp(-Time.deltaTime * 14f), s = 0.5f - 0.5f * Mathf.Cos(Mathf.Max(_petted, 0f) * 3.4f);
                _from = Mathf.Lerp(_from, _first, ease);
                _to = Mathf.Lerp(_to, _last, ease);
                _high = Mathf.Lerp(_high, _coat, ease);
                Vector3 at = Along(Mathf.Lerp(_from, _to, s));
                at.y += _high;
                return at;
            }
        }

        static Mesh s_Body;
        static readonly List<Vector3> s_Skin = new List<Vector3>();
        SkinnedMeshRenderer _skin;
        float _coat, _high, _combed, _first, _last, _from, _to;

        /// <summary>A line inside the body: 0 the head, 1 the chest, 2 the back before the tail.</summary>
        Vector3 Along(float k)
        {
            Vector3 head = Rig.HeadAt, chest = Rig.ChestAt;
            if (k <= 1f) return Vector3.Lerp(head, chest, k);
            Vector3 back = 2f * Position - chest;
            back.y = chest.y;
            return Vector3.Lerp(chest, back, k - 1f);
        }

        /// <summary>Which stretch of the body the arm reaches from here, and how high the coat lies there. Measured on the body as it stands
        /// right now: each kind is built differently, the head comes up into the hand, and some stand with the tail to their friend.</summary>
        void Comb()
        {
            bool start = Time.time > _combed + 0.5f;
            _combed = Time.time + 0.07f;
            float near = float.MaxValue, best = 0.1f;
            _first = -1f;
            for (float k = 0.05f; k < 1.8f; k += 0.07f)
            {
                Vector3 d = Along(k) - Senses.At; d.y = 0f;
                float far = d.magnitude;
                if (far < near) { near = far; best = k; }
                if (far > 0.6f) { if (_first >= 0f) break; continue; }
                if (_first < 0f) _first = k;
                _last = k;
            }
            if (_first < 0f) _first = _last = best;
            if (_last - _first < 0.2f) { _first = Mathf.Max(0.05f, _first - 0.1f); _last = _first + 0.2f; }
            _last = Mathf.Min(_last, _first + 0.95f);
            if (start) { _from = _first; _to = _last; }
            Vector3 at = Along(Mathf.Lerp(_from, _to, 0.5f - 0.5f * Mathf.Cos((Mathf.Max(_petted, 0f) + 0.13f) * 3.4f))); // where the hand is about to be
            _coat = Coat(at) - at.y;
            if (start) _high = _coat;
        }

        float Coat(Vector3 at)
        {
            float top = float.MinValue;
            if (_skin == null) _skin = Object.GetComponentInChildren<SkinnedMeshRenderer>();
            if (_skin != null)
            {
                if (s_Body == null) s_Body = new Mesh { name = "Coat", hideFlags = HideFlags.DontSave };
                _skin.BakeMesh(s_Body, true);
                s_Body.GetVertices(s_Skin);
                Matrix4x4 m = _skin.transform.localToWorldMatrix;
                for (int i = 0; i < s_Skin.Count; i++)
                {
                    Vector3 p = m.MultiplyPoint3x4(s_Skin[i]);
                    float x = p.x - at.x, z = p.z - at.z;
                    if (p.y > top && x * x + z * z < 0.05f * 0.05f) top = p.y;
                }
            }
            return Mathf.Abs(top - at.y) < 0.45f ? top : at.y + 0.15f * Scale;
        }

        protected bool Petting => _petted >= 0f;
        /// <summary>Seconds one round of petting lasts.</summary>
        protected virtual float Bliss => 4.2f;

        public void HandComes(IPlayer player)
        {
            _petted = 0f; _felt = false; _hearts = 0;
            Fear = 0f;
            _side = Vector3.Dot(Senses.At - Position, Root.right) > 0f ? 1f : -1f;
            Feet.Halt();
        }

        public void Touched(IPlayer player)
        {
            if (_petted < 0f) return;
            _felt = true;
            _petted = 0f;
            Fx.Play(FxKind.Hearts, Rig.HeadAt + Vector3.up * 0.25f * Scale);
            OnPetted();
        }

        /// <summary>Sound, journal and memories of the species.</summary>
        protected abstract void OnPetted();
        /// <summary>What the tail and voice do meanwhile.</summary>
        protected virtual void Delight(ref QuadPose p) { }

        /// <summary>Leans into the hand with closed eyes. Returns false when it is over.</summary>
        protected bool EnjoyPetting(float dt)
        {
            _petted += dt;
            if (_felt && Senses.Distance(Position) > 2.5f) _petted = Mathf.Max(_petted, Bliss - 0.6f); // nobody goes on enjoying a hand that has left
            Feet.Halt();
            if (!_felt && Mathf.Abs(Feet.AngleTo(Senses.At)) > 1.1f) Feet.Face(Senses.At);
            ref QuadPose p = ref Neutral();
            float melt = _felt ? Mathf.Clamp01(_petted * 1.6f) * Mathf.Clamp01((Bliss - _petted) * 1.5f) : 0f;
            // The head comes up into the hand, tips over and rubs slowly to and fro.
            p.HeadLift = 0.25f + 0.35f * melt + 0.2f * melt * Mathf.Sin(_petted * 3.1f);
            p.HeadTilt = -_side * melt * (0.3f + 0.14f * Mathf.Sin(_petted * 2.3f));
            p.Lean = -_side * melt * 0.17f;
            p.Ears = 0.4f - 0.95f * melt;
            LookAt(Senses.At + Vector3.up * 1f, _felt ? 1f - 0.65f * melt : 1f);
            Rig.Eyes.Shut = melt > 0.35f;
            Delight(ref p);
            if (_felt && _hearts == 0 && _petted > 1.7f) { _hearts = 1; Fx.Play(FxKind.Hearts, Rig.HeadAt + Vector3.up * 0.22f * Scale, default, 0.7f); }
            if (_petted < (_felt ? Bliss : 2f)) return true;
            _petted = -1f;
            Rig.Eyes.Shut = false;
            return false;
        }

        /// <summary>Keeps somebody company: a little to the side, at their pace, a step ahead when lead is positive.</summary>
        /// <returns>Metres to the place it wants to be.</returns>
        protected float Accompany(float side, float lead, float top)
        {
            Vector3 way = new Vector3(Senses.Velocity.x, 0f, Senses.Velocity.z);
            float v = way.magnitude;
            bool walking = v > 0.6f;
            way = walking ? way / v : new Vector3(Senses.Forward.x, 0f, Senses.Forward.z).normalized;
            Vector3 right = new Vector3(way.z, 0f, -way.x), spot = Senses.At + right * side + way * lead;
            if (!Habitat.Free(spot.x, spot.z, Feet.Radius, Feet.Domain)) spot = Senses.At - right * side * 0.8f - way * 0.5f;
            if (!Habitat.Free(spot.x, spot.z, Feet.Radius, Feet.Domain)) spot = Senses.At - way * 1.2f;
            Vector3 gap = spot - Position; gap.y = 0f;
            float d = gap.magnitude;
            if (walking) Feet.GoTo(spot + way * (v * 0.5f), Mathf.Clamp(v + (d - 0.6f) * 0.9f, 0.6f, top), 0.3f);
            else if (d > 1.1f || (d > 0.5f && Feet.Going)) Feet.GoTo(spot, Mathf.Clamp(d * 0.8f, 0.7f, top), 0.35f);
            return d;
        }

        protected void StopPetting() { if (_petted < 0f) return; _petted = -1f; Rig.Eyes.Shut = false; }
    }
}
