using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Stillwind
{
    /// <summary>The body of a bird. Brains write wishes into Pose, everything else follows from them.</summary>
    public sealed unsafe class BirdRig : Rig
    {
        static readonly string[] s_Names = { "body", "neck", "head", "beak", "wing_l_1", "wing_l_2", "wing_r_1", "wing_r_2", "tail", "leg_l_1", "leg_l_2", "leg_r_1", "leg_r_2" };

        readonly BirdData* _d;

        public ref BirdPose Pose => ref _d->Pose;
        public ref BirdShape Shape => ref _d->Shape;
        public override Vector3 HeadAt => _d->HeadAt;
        public override Vector3 ChestAt => _d->ChestAt;

        public BirdRig(Transform root, string species, float seed)
        {
            Kind = RigKind.Bird;
            _d = Allocate<BirdData>();
            Bones = new Skeleton(root, s_Names, i => i == BirdSolver.Body || i == BirdSolver.Head || i == BirdSolver.WingL1 || i == BirdSolver.WingR1);
            Eyes = new Eyes(Bones.Skin, Bones.Root, seed);
            _d->Bones = Bones.Bones;
            _d->BoneCount = Bones.Count;
            _d->Shape = BirdShape.Of(species);
            _d->State.Clock = seed * 97f;
            _d->State.FlapClock = seed;
            _d->Pose.Leap = -1f;
            _d->Pose.Scale = 1f;
            Measure(ref _d->Body, _d->Shape);
        }

        void Measure(ref BirdBody b, in BirdShape k)
        {
            float3 At(int i) => Bones.Rest(i);
            b.Hip = (At(BirdSolver.LegL1) + At(BirdSolver.LegR1)) * 0.5f;
            b.Hip.y = max(b.Hip.y, 0.01f);
            b.Size = b.Hip.y / k.HipHeight;
            b.Neck = At(BirdSolver.Head) - At(BirdSolver.Neck);
            b.NeckLength = max(length(b.Neck), 0.004f);
            b.InnerDir = normalizesafe(At(BirdSolver.WingL2) - At(BirdSolver.WingL1), float3(-1f, 0f, 0f));
            b.OuterDir = normalize(k.WingTip);
            fixed (BirdLeg* legs = &b.Leg0)
                for (int i = 0; i < 2; i++)
                {
                    var l = new BirdLeg { Top = At(BirdSolver.LegL1 + i * 2), Mid = At(BirdSolver.LegL2 + i * 2) };
                    l.Toe = float3(l.Mid.x, 0f, l.Mid.z + k.Toe * b.Size);
                    l.Upper = max(distance(l.Top, l.Mid), 0.002f);
                    l.Lower = max(distance(l.Mid, l.Toe), 0.002f);
                    l.UpperDir = normalizesafe(l.Mid - l.Top, float3(0f, -1f, 0f));
                    l.LowerDir = normalizesafe(l.Toe - l.Mid, float3(0f, -1f, 0f));
                    legs[i] = l;
                }
        }

        public override void Place(Vector3 position, float yaw, float scale, Vector3 velocity, float turnRate, float dt)
        {
            ref BirdPose p = ref _d->Pose;
            p.Position = position; p.Yaw = yaw; p.Scale = scale; p.Velocity = velocity; p.TurnRate = turnRate; p.Dt = dt;
        }

        public override void Settle()
        {
            float clock = _d->State.Clock;
            _d->State = default;
            _d->State.Clock = clock;
        }

        /// <summary>Shake the feathers into place.</summary>
        public void Shake() { if (_d->State.ShakeLeft <= 0f) _d->State.ShakeLeft = 0.9f; }
        public void FlickTail(float strength = 1f) => _d->State.TailUp.Speed += 9f * strength;
        /// <summary>A quick curtsy, as birds make when something bothers them.</summary>
        public void Bob(float strength = 1f) => _d->State.Bob.Speed += 6f * strength * _d->Body.Hip.y;
        /// <summary>True at the moment of the down stroke, for wing sounds.</summary>
        public float Beat => _d->State.FlapClock;
    }
}
