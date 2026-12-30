using UnityEngine;

namespace Stillwind
{
    /// <summary>The body of a frog, crab or turtle. Brains write wishes into Pose.</summary>
    public sealed unsafe class SmallRig : Rig
    {
        static readonly string[] s_Frog = { "body", "head", "leg_fl_1", "leg_fl_2", "leg_fr_1", "leg_fr_2", "leg_bl_1", "leg_bl_2", "leg_br_1", "leg_br_2" };
        static readonly string[] s_Crab = { "body", "claw_l", "claw_r", "leg_l_1", "leg_l_2", "leg_l_3", "leg_r_1", "leg_r_2", "leg_r_3" };
        static readonly string[] s_Turtle = { "body", "head", "flip_fl", "flip_fr", "flip_bl", "flip_br" };

        readonly SmallData* _d;

        public ref SmallPose Pose => ref _d->Pose;
        public override Vector3 HeadAt => _d->HeadAt;
        public override Vector3 ChestAt => _d->ChestAt;

        public SmallRig(Transform root, RigKind kind, float seed)
        {
            Kind = kind;
            _d = Allocate<SmallData>();
            Bones = new Skeleton(root, kind == RigKind.Frog ? s_Frog : kind == RigKind.Crab ? s_Crab : s_Turtle, i => i < 2);
            Eyes = new Eyes(Bones.Skin, Bones.Root, seed);
            _d->Bones = Bones.Bones;
            _d->BoneCount = Bones.Count;
            _d->Height = Mathf.Max(Bones.Rest(0).y, 0.005f);
            _d->State.Clock = seed * 97f;
            _d->State.Phase = seed;
            _d->Pose.Leap = -1f;
            _d->Pose.Scale = 1f;
        }

        public override void Place(Vector3 position, float yaw, float scale, Vector3 velocity, float turnRate, float dt)
        {
            ref SmallPose p = ref _d->Pose;
            p.Position = position; p.Yaw = yaw; p.Scale = scale; p.Velocity = velocity; p.TurnRate = turnRate; p.Dt = dt;
        }

        public override void Settle()
        {
            float clock = _d->State.Clock;
            _d->State = default;
            _d->State.Clock = clock;
        }

        /// <summary>The body sinks for a moment, after a landing or a fright.</summary>
        public void Squash(float strength) => _d->State.Squash.Speed += 7f * strength;
    }
}
