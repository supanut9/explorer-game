using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Stillwind
{
    /// <summary>The body of a four-legged animal. Brains write wishes into Pose, everything else follows from them.</summary>
    public sealed unsafe class QuadrupedRig : Rig
    {
        static readonly string[] s_Names =
        {
            "hips", "spine", "chest", "neck", "head", "ear_l", "ear_r",
            "leg_fl_1", "leg_fl_2", "leg_fl_3", "leg_fr_1", "leg_fr_2", "leg_fr_3",
            "leg_bl_1", "leg_bl_2", "leg_bl_3", "leg_br_1", "leg_br_2", "leg_br_3",
            "tail_1", "tail_2", "tail_3", "tail_4"
        };

        readonly QuadData* _d;

        public ref QuadPose Pose => ref _d->Pose;
        public ref QuadShape Shape => ref _d->Shape;
        public override Vector3 HeadAt => _d->HeadAt;
        public override Vector3 ChestAt => _d->ChestAt;
        public float Leg => _d->Body.Leg * _d->Pose.Scale;
        /// <summary>Between the teeth, in the world, as long as nothing has been posed yet.</summary>
        public Vector3 MuzzleAtRest => Bones.Root.TransformPoint(Bones.Rest(QuadSolver.Head) + (_d->Shape.Muzzle * 0.9f - float3(0f, _d->Shape.Chin * 0.6f, 0f)) * _d->Body.Size);
        /// <summary>1 fully seated or lying, for things that should wait until the body has arrived.</summary>
        public float Seated => max(_d->State.Sit.Value, _d->State.Lie.Value);

        public QuadrupedRig(Transform root, string species, float seed)
        {
            Kind = RigKind.Quadruped;
            _d = Allocate<QuadData>();
            Bones = new Skeleton(root, s_Names, i => i < QuadSolver.Legs && i != QuadSolver.EarL && i != QuadSolver.EarR);
            Eyes = new Eyes(Bones.Skin, Bones.Root, seed);
            _d->Bones = Bones.Bones;
            _d->BoneCount = Bones.Count;
            _d->Shape = QuadShape.Of(species);
            _d->State.Clock = seed * 97f;
            _d->State.BreathClock = seed;
            _d->Pose.Leap = -1f;
            _d->Pose.Scale = 1f;
            Measure(ref _d->Body, _d->Shape);
        }

        void Measure(ref QuadBody b, in QuadShape k)
        {
            float3 At(int i) => Bones.Rest(i);
            b.Hip = max(At(QuadSolver.Hips).y, 0.02f);
            b.Size = b.Hip / k.HipHeight;
            b.Back = At(QuadSolver.Spine) - At(QuadSolver.Hips);
            b.Waist = At(QuadSolver.Chest) - At(QuadSolver.Spine);
            b.Neck = At(QuadSolver.Head) - At(QuadSolver.Neck);
            b.NeckLength = max(length(b.Neck), 0.01f);
            while (b.Tails < QuadSolver.MostTails && Bones.Has(QuadSolver.Tail + b.Tails)) b.Tails++;

            fixed (QuadLeg* legs = &b.Leg0)
                for (int i = 0; i < 4; i++)
                {
                    int n = QuadSolver.Legs + i * 3;
                    var l = new QuadLeg { Top = At(n), Mid = At(n + 1), End = At(n + 2) };
                    l.Toe = float3(l.End.x, 0f, l.End.z + (i < 2 ? k.ToeFront : k.ToeBack) * b.Size);
                    l.Upper = max(distance(l.Top, l.Mid), 0.005f);
                    l.Lower = max(distance(l.Mid, l.End), 0.005f);
                    l.UpperDir = normalizesafe(l.Mid - l.Top, float3(0f, -1f, 0f));
                    l.LowerDir = normalizesafe(l.End - l.Mid, float3(0f, -1f, 0f));
                    legs[i] = l;
                }
            b.FrontZ = (b.Leg0.Top.z + b.Leg1.Top.z) * 0.5f;
            b.RearZ = (b.Leg2.Top.z + b.Leg3.Top.z) * 0.5f;
            b.FrontY = (b.Leg0.Top.y + b.Leg1.Top.y) * 0.5f;
            b.RearY = (b.Leg2.Top.y + b.Leg3.Top.y) * 0.5f;
            b.Span = max(b.FrontZ - b.RearZ, 0.02f);
            b.Leg = max((b.FrontY + b.RearY) * 0.5f, 0.02f);
        }

        public override void Place(Vector3 position, float yaw, float scale, Vector3 velocity, float turnRate, float dt)
        {
            ref QuadPose p = ref _d->Pose;
            p.Position = position; p.Yaw = yaw; p.Scale = scale; p.Velocity = velocity; p.TurnRate = turnRate; p.Dt = dt;
        }

        public override void Settle()
        {
            float clock = _d->State.Clock;
            _d->State = default;
            _d->State.Clock = clock;
        }

        /// <summary>Shake the fur out, after rain, a swim or a good petting.</summary>
        public void Shake(float power = 1f)
        {
            if (_d->State.ShakeLeft > 0f) return;
            _d->State.ShakeLeft = 1.25f;
            _d->State.ShakeRate = clamp(2.6f / sqrt(max(_d->Body.Hip * _d->Pose.Scale, 0.05f)), 3.4f, 7f);
            _d->State.ShakePower = 0.34f * power;
        }

        public bool Shaking => _d->State.ShakeLeft > 0f;

        /// <summary>Flick one ear, as animals do for no reason at all.</summary>
        public void FlickEar(bool left, float strength = 1f)
        {
            if (left) { _d->State.EarL.Speed += 9f * strength; _d->State.TurnL.Speed -= 7f * strength; }
            else { _d->State.EarR.Speed += 9f * strength; _d->State.TurnR.Speed += 7f * strength; }
        }

        /// <summary>A quick start of the whole body, before the animal has decided what to do.</summary>
        public void Flinch(float strength = 1f)
        {
            _d->State.Front.Speed -= 0.9f * strength * _d->Body.Leg;
            _d->State.Rear.Speed -= 1.3f * strength * _d->Body.Leg;
            _d->State.HeadLift.Speed += 5f * strength;
            FlickEar(true, 0.6f); FlickEar(false, 0.6f);
        }

        /// <summary>The knees give when landing from a jump.</summary>
        public void Land(float speed)
        {
            float push = min(speed * 0.35f, 1.6f) * _d->Body.Leg / _d->Pose.Scale;
            _d->State.SagFront.Speed += push * 1.6f;
            _d->State.SagRear.Speed += push;
        }
    }
}
