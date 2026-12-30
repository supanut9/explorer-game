using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;

namespace Stillwind
{
    /// <summary>What the body of a dolphin is asked to do. The trunk is given as it is, because somebody may be holding the fin on it.</summary>
    public struct DolphinPose
    {
        public float3 Position;
        public float Yaw, Scale, TurnRate, Dt;
        public quat Trunk;              // turn of the trunk, axes of the level model
        public float3 Shift;            // metres the trunk is off its place
        public float Slope, Roll;       // radians: nose down, and right side up
        public float Speed, Phase;      // metres a second through the water or the air, radians of the tail beat
        public float Beat;              // 0 gliding, 1 swimming hard
        public float Tuck;              // 0 flippers out, 1 laid back
        public float LookYaw, LookPitch;// radians away from straight ahead, right and down
        public float Mouth;
    }

    public struct DolphinState
    {
        public float3 Slopes, Turns, Rolls; // the three parts of the tail, each a little later than the one before
        public float Fluke, HeadYaw, HeadPitch, Clock, Sweep;
        public bool Placed;
    }

    public unsafe struct DolphinData
    {
        public DolphinPose Pose;
        public DolphinState State;
        [NativeDisableUnsafePtrRestriction] public Bone* Bones;
        public int BoneCount;
        public float3 HeadAt, ChestAt;
    }

    /// <summary>The body of a dolphin.</summary>
    public sealed unsafe class DolphinRig : Rig
    {
        static readonly string[] s_Bones = { "body", "head", "tail_1", "tail_2", "tail_3", "fluke", "flip_l", "flip_r" };
        readonly DolphinData* _d;

        public ref DolphinPose Pose => ref _d->Pose;
        public override Vector3 HeadAt => _d->HeadAt;
        public override Vector3 ChestAt => _d->ChestAt;
        /// <summary>Where the trunk turns, in the axes of the model.</summary>
        public readonly Vector3 Pivot;

        public DolphinRig(Transform root, float seed)
        {
            Kind = RigKind.Dolphin;
            _d = Allocate<DolphinData>();
            Bones = new Skeleton(root, s_Bones, i => i == 0);
            Eyes = new Eyes(Bones.Skin, Bones.Root, seed);
            _d->Bones = Bones.Bones;
            _d->BoneCount = Bones.Count;
            _d->Pose.Trunk = quat.identity;
            _d->Pose.Scale = 1f;
            _d->State.Clock = seed * 60f;
            Pivot = Bones.Rest(0);
        }

        public override void Place(Vector3 position, float yaw, float scale, Vector3 velocity, float turnRate, float dt)
        {
            ref DolphinPose p = ref _d->Pose;
            p.Position = position; p.Yaw = yaw; p.Scale = scale; p.TurnRate = turnRate; p.Dt = dt;
        }

        /// <summary>A whole turn around the long axis is over: the tail counts from nothing again.</summary>
        public void Unwind(float turn) => _d->State.Rolls -= turn;

        public override void Settle()
        {
            float clock = _d->State.Clock;
            _d->State = default;
            _d->State.Clock = clock;
        }
    }

    /// <summary>Bends a dolphin: the wave runs from head to tail, up and down, and the tail goes where the head has been.</summary>
    public static unsafe class DolphinSolver
    {
        const float Link = 0.25f; // metres between the joints of the tail

        public static void Solve(DolphinData* d)
        {
            ref DolphinPose p = ref d->Pose;
            ref DolphinState s = ref d->State;
            if (p.Dt <= 0f) return;
            s.Clock += p.Dt;
            Bone* b = d->Bones;

            // Every part of the tail takes the slope of the part before it after the time the body needs to get there.
            float rate = max(p.Speed, 1.6f) / (Link * p.Scale), k = LifeMath.Share(rate, p.Dt);
            if (!s.Placed) { s.Placed = true; s.Slopes = p.Slope; s.Rolls = p.Roll; k = 0f; }
            s.Slopes.z += (s.Slopes.y - s.Slopes.z) * k; s.Slopes.y += (s.Slopes.x - s.Slopes.y) * k; s.Slopes.x += (p.Slope - s.Slopes.x) * k;
            s.Rolls.z += (s.Rolls.y - s.Rolls.z) * k; s.Rolls.y += (s.Rolls.x - s.Rolls.y) * k; s.Rolls.x += (p.Roll - s.Rolls.x) * k;
            // Sideways it is stiffer: only a part of the turn shows.
            float bend = clamp(-p.TurnRate * Link * 0.55f / max(p.Speed, 2.2f) * p.Scale, -0.16f, 0.16f);
            s.Turns = lerp(s.Turns, float3(bend, bend * 1.7f, bend * 2.3f), LifeMath.Share(5f, p.Dt));

            float a = p.Phase, power = p.Beat;
            float3 wave = float3(sin(a - 0.55f) * 0.10f, sin(a - 1.15f) * 0.20f, sin(a - 1.75f) * 0.27f) * power;
            b[0].Turn = p.Trunk;
            b[0].Shift = p.Shift;
            Skeleton.Place(b, 0);

            s.HeadYaw = lerp(s.HeadYaw, clamp(p.LookYaw + p.TurnRate * 0.16f, -0.5f, 0.5f), LifeMath.Share(6f, p.Dt));
            s.HeadPitch = lerp(s.HeadPitch, clamp(p.LookPitch, -0.45f, 0.45f), LifeMath.Share(6f, p.Dt));
            // The head stays calm while the body beats.
            b[1].Turn = mul(p.Trunk, mul(quat.RotateY(s.HeadYaw), quat.RotateX(s.HeadPitch + 0.035f * power * sin(a - 0.4f))));
            Skeleton.Place(b, 1);

            for (int i = 0; i < 3; i++)
            {
                b[2 + i].Turn = mul(quat.RotateY(s.Turns[i]), mul(quat.RotateX(s.Slopes[i] + wave[i]), quat.RotateZ(s.Rolls[i])));
                Skeleton.Place(b, 2 + i);
            }
            // The flukes trail behind the beat like a hand in the water.
            float flick = sin(a - 1.75f - 1.45f) * 0.42f * power + wave.z * 0.35f + (s.Slopes.z - s.Slopes.y) * 0.8f;
            s.Fluke = lerp(s.Fluke, flick, LifeMath.Share(26f, p.Dt));
            b[5].Turn = mul(quat.RotateY(s.Turns.z), mul(quat.RotateX(s.Slopes.z + s.Fluke), quat.RotateZ(s.Rolls.z)));
            Skeleton.Place(b, 5);

            s.Sweep = lerp(s.Sweep, p.Tuck, LifeMath.Share(4f, p.Dt));
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f, turning = clamp(p.TurnRate * 0.35f, -0.4f, 0.4f) * side;
                float scull = sin(s.Clock * 1.7f + i * 0.5f) * 0.13f * (1f - s.Sweep) + 0.05f * power * sin(a - 0.9f);
                b[6 + i].Turn = mul(p.Trunk, mul(quat.RotateZ(side * (scull + 0.10f - 0.28f * s.Sweep)), mul(quat.RotateY(side * (0.62f * s.Sweep - 0.08f)), quat.RotateX(turning))));
                Skeleton.Place(b, 6 + i);
            }

            Skeleton.Finish(b, d->BoneCount);
            quat yaw = quat.RotateY(p.Yaw);
            d->HeadAt = p.Position + rotate(yaw, b[1].At + rotate(b[1].Turn, float3(0f, 0.02f, 0.35f))) * p.Scale;
            d->ChestAt = p.Position + rotate(yaw, b[0].At) * p.Scale;
        }
    }
}
