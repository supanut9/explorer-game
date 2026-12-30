using Unity.Mathematics;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;

namespace Stillwind
{
    /// <summary>What a frog, crab or turtle wants its body to do right now.</summary>
    public struct SmallPose
    {
        public float3 Position, Velocity, Look;
        public float Yaw, Scale, Dt, TurnRate, Flat, LookWeight;
        /// <summary>Progress of a jump, below 0 on the ground, and the vertical speed in it.</summary>
        public float Leap, Rise;
        /// <summary>The frog croaks, the crab raises its claws, the turtle strokes hard.</summary>
        public float Act;
        /// <summary>The crab picks at food with its claws.</summary>
        public float Busy;
        /// <summary>0 out in the open, 1 dug in with only the eyes above the sand, 1.6 gone.</summary>
        public float Hide;
        public float Swim, Pitch, Bank;
    }

    public struct SmallState
    {
        public Spring Act, Busy, Hide, Swim, Air, Pitch, Bank, LookYaw, LookPitch, Front, Side, Squash, Moving;
        public float Clock, Phase, Stroke;
        public byte Awake;
    }

    public unsafe struct SmallData
    {
        public SmallPose Pose;
        public SmallState State;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableUnsafePtrRestriction] public Bone* Bones;
        public int BoneCount;
        public float Height;                // of the body bone at rest
        public float3 HeadAt, ChestAt;
    }

    /// <summary>Poses the small animals. Each has only a handful of bones, so each gets a short solver of its own.</summary>
    public static unsafe class SmallSolver
    {
        const float Tau = 6.2831853f;

        static void Common(SmallData* d, in GroundMap ground, float reach)
        {
            ref SmallPose p = ref d->Pose;
            ref SmallState s = ref d->State;
            float dt = p.Dt;
            if (s.Awake == 0) { s.Swim.Value = p.Swim; s.Hide.Value = p.Hide; s.Awake = 1; }
            s.Clock += dt;
            s.Act.Follow(p.Act, 2.2f, 0.8f, dt);
            s.Busy.Follow(p.Busy, 2f, 1f, dt);
            s.Hide.Follow(p.Hide, 0.9f, 1f, dt);
            s.Swim.Follow(p.Swim, 3f, 1f, dt);
            s.Air.Follow(p.Leap >= 0f ? 1f : 0f, 9f, 1f, dt);
            s.Pitch.Follow(p.Pitch, 0.8f, 1f, dt);
            s.Bank.Follow(p.Bank, 0.8f, 1f, dt);
            s.Squash.Follow(0f, 4f, 0.5f, dt);
            float3 flat = float3(p.Velocity.x, 0f, p.Velocity.z);
            s.Moving.Follow(length(flat) > 0.02f ? 1f : 0f, 3f, 1f, dt);

            float front = 0f, side = 0f;
            if (p.Flat < 0.5f && p.Leap < 0f && p.Swim < 0.5f)
            {
                reach *= p.Scale;
                float3 f = rotate(quat.RotateY(p.Yaw), forward()) * reach, r = rotate(quat.RotateY(p.Yaw), right()) * reach;
                front = (ground.Height(p.Position.x + f.x, p.Position.z + f.z) - ground.Height(p.Position.x - f.x, p.Position.z - f.z)) / (2f * reach);
                side = (ground.Height(p.Position.x + r.x, p.Position.z + r.z) - ground.Height(p.Position.x - r.x, p.Position.z - r.z)) / (2f * reach);
            }
            s.Front.Follow(atan(clamp(front, -1f, 1f)), 4f, 1f, dt);
            s.Side.Follow(atan(clamp(side, -1f, 1f)), 4f, 1f, dt);
        }

        static void LookAround(SmallData* d, int head, float widest, float quick)
        {
            ref SmallPose p = ref d->Pose;
            ref SmallState s = ref d->State;
            float3 there = rotate(quat.RotateY(-p.Yaw), p.Look - p.Position) / p.Scale - d->Bones[head].At;
            float weight = saturate(p.LookWeight);
            s.LookYaw.Follow(clamp(atan2(there.x, there.z), -widest, widest) * weight, quick, 1f, p.Dt);
            s.LookPitch.Follow(clamp(-atan2(there.y, max(length(there.xz), 0.02f)), -0.5f, 0.4f) * weight, quick, 1f, p.Dt);
        }

        static void Done(SmallData* d, int head)
        {
            Skeleton.Finish(d->Bones, d->BoneCount);
            quat toWorld = quat.RotateY(d->Pose.Yaw);
            d->HeadAt = d->Pose.Position + rotate(toWorld, d->Bones[head].At) * d->Pose.Scale;
            d->ChestAt = d->Pose.Position + rotate(toWorld, d->Bones[0].At) * d->Pose.Scale;
        }

        // ---------------------------------------------------------------- frog: body, head, two bones for each leg

        public static void Frog(SmallData* d, in GroundMap ground)
        {
            ref SmallPose p = ref d->Pose;
            ref SmallState s = ref d->State;
            if (p.Dt <= 0f) return;
            Common(d, ground, 0.04f);
            Bone* bones = d->Bones;
            float h = d->Height, air = saturate(s.Air.Value), swim = saturate(s.Swim.Value), act = s.Act.Value;
            float speed = length(p.Velocity);
            s.Phase = frac(s.Phase + p.Dt * (0.5f + min(speed * 1.6f, 1.6f)));

            float climb = clamp(atan2(p.Rise, max(length(p.Velocity.xz), 0.4f)), -0.9f, 0.9f);
            float croak = act * (0.5f + 0.5f * sin(s.Clock * 21f)), breath = sin(s.Clock * 6.5f);
            float pitch = -0.7f * climb * air - s.Front.Value * (1f - air) * (1f - swim) - 0.12f * act + s.Pitch.Value * swim;
            quat body = mul(quat.RotateX(pitch), quat.RotateZ(s.Side.Value * (1f - air) * (1f - swim) + s.Bank.Value * swim));
            bones[0].Turn = body;
            bones[0].Shift = float3(0f, h * (0.02f * breath + 0.1f * croak - s.Squash.Value), 0f);
            Skeleton.Place(bones, 0);
            Skeleton.Place(bones, 1);
            LookAround(d, 1, 0.5f, 3f);
            bones[1].Turn = mul(quat.RotateY(s.LookYaw.Value), mul(quat.RotateX(pitch * 0.4f + s.LookPitch.Value - 0.16f * act - 0.1f * croak), quat.RotateZ(0f)));
            bones[1].Shift = float3(0f, h * 0.05f * croak, 0f);
            Skeleton.Place(bones, 1);

            float a = saturate(p.Leap);
            for (int i = 0; i < 4; i++)
            {
                bool hind = i > 1;
                float side = (i & 1) == 0 ? -1f : 1f;
                int n = 2 + i * 2;
                float3 knee = bones[n + 1].Rest, hip = bones[n].Rest;
                float3 tip = knee + (hind ? float3(side * 0.53f, -0.33f, 1.4f) : float3(side * 0.03f, -0.53f, 0.74f)) * h;
                float3 upper = knee - hip, lower = tip - knee, top = bones[0].At + rotate(body, hip - bones[0].Rest);
                float3 toe = tip;
                if (hind)
                {
                    // Push off and trail behind, then fold in for the landing.
                    float back = smoothstep(1f, 0.55f, a);
                    toe = lerp(toe, top + rotate(body, float3(side * 0.55f, -0.15f, lerp(0.6f, -2f, back)) * h), air);
                    float kick = s.Phase < 0.35f ? smoothstep(0f, 0.35f, s.Phase) : 1f - smoothstep(0.35f, 1f, s.Phase);
                    toe = lerp(toe, top + rotate(body, float3(side * lerp(1.1f, 0.35f, kick), -0.1f, lerp(-0.1f, -2f, kick)) * h), swim);
                }
                else
                {
                    float forth = smoothstep(0.35f, 0.95f, a);
                    toe = lerp(toe, top + rotate(body, float3(side * 0.35f, -lerp(0.35f, 0.8f, forth), lerp(-0.7f, 0.9f, forth)) * h), air);
                    toe = lerp(toe, top + rotate(body, float3(side * 0.5f, -0.35f, -0.5f) * h), swim);
                }
                float3 pole = rotate(body, hind ? float3(side * 0.9f, 0.55f, -0.35f + 0.6f * swim) : float3(side, 0.2f, -0.5f));
                float3 mid = LifeMath.Bend(top, ref toe, length(upper), length(lower), pole);
                float3 across = rotate(body, up());
                bones[n].Turn = LifeMath.Carry(normalize(upper), up(), normalize(mid - top), across);
                bones[n + 1].Turn = LifeMath.Carry(normalize(lower), up(), normalize(toe - mid), across);
            }
            Done(d, 1);
        }

        // ---------------------------------------------------------------- crab: body, claws, three stiff legs a side

        public static void Crab(SmallData* d, in GroundMap ground)
        {
            ref SmallPose p = ref d->Pose;
            ref SmallState s = ref d->State;
            if (p.Dt <= 0f) return;
            Common(d, ground, 0.09f);
            Bone* bones = d->Bones;
            float h = d->Height, act = saturate(s.Act.Value), hide = max(s.Hide.Value, 0f), move = saturate(s.Moving.Value) * (1f - saturate(hide));
            float speed = length(p.Velocity.xz) / p.Scale, digging = saturate(abs(s.Hide.Speed) * 0.9f);
            s.Phase = frac(s.Phase + p.Dt * (speed / 0.075f + digging * 5f));
            float phase = s.Phase * Tau;
            float3 local = rotate(quat.RotateY(-p.Yaw), p.Velocity);
            float going = clamp(local.x * 6f, -1f, 1f);

            // Digging in: wriggle backwards into the sand until only the eyes look out.
            float wriggle = digging * sin(s.Clock * 38f);
            quat body = mul(quat.RotateY(0.12f * wriggle), mul(quat.RotateX(-s.Front.Value - 0.16f * act - 0.25f * saturate(hide)), quat.RotateZ(s.Side.Value + 0.07f * wriggle + 0.05f * going * move)));
            bones[0].Turn = body;
            bones[0].Shift = float3(0f, h * (0.05f * move * sin(2f * phase) + 0.2f * act - 1.15f * hide - s.Squash.Value), -0.2f * h * saturate(hide));
            Skeleton.Place(bones, 0);

            float busy = saturate(s.Busy.Value) * (1f - act), wave = sin(s.Clock * 5.2f);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f, turnBy = sin(s.Clock * 7f + i * PI);
                float lift = act * (0.95f + 0.3f * wave * side) + busy * (0.15f + 0.3f * max(turnBy, 0f)) + 0.05f * sin(s.Clock * 1.3f + i);
                float open = act * 0.5f - busy * 0.5f * max(turnBy, 0f) - 0.35f * saturate(hide);
                bones[1 + i].Turn = mul(body, mul(quat.RotateY(side * open), quat.RotateX(-lift)));
                Skeleton.Place(bones, 1 + i);
            }
            for (int i = 0; i < 6; i++)
            {
                float side = i < 3 ? -1f : 1f, step = phase + (i % 3) * Tau / 3f + (i < 3 ? 0f : PI);
                float raise = max(sin(step), 0f) * 0.5f * move, reach = cos(step) * 0.3f * move * going * side;
                float swing = cos(step) * 0.35f * move * clamp(local.z * 6f + p.TurnRate * -side * 0.4f, -1f, 1f);
                float brace = 0.22f * act - 0.75f * saturate(hide);
                bones[3 + i].Turn = mul(mul(quat.RotateY(-side * swing), quat.RotateZ(side * (raise + reach - brace))), slerp(quat.identity, body, 0.5f));
                Skeleton.Place(bones, 3 + i);
            }
            Done(d, 0);
        }

        // ---------------------------------------------------------------- turtle: body, head, four flippers

        public static void Turtle(SmallData* d, in GroundMap ground)
        {
            ref SmallPose p = ref d->Pose;
            ref SmallState s = ref d->State;
            if (p.Dt <= 0f) return;
            Common(d, ground, 0.3f);
            Bone* bones = d->Bones;
            float h = d->Height, act = saturate(s.Act.Value);
            // One long beat, then a pause to glide.
            float rate = lerp(0.24f, 0.55f, act);
            s.Phase = frac(s.Phase + p.Dt * rate);
            float t = s.Phase, beat = t < 0.62f ? t / 0.62f * Tau : 0f, power = lerp(0.65f, 1f, act);
            float stroke = sin(beat) * power, feather = cos(beat) * (t < 0.62f ? 1f : 0f) * power;

            quat body = mul(quat.RotateX(s.Pitch.Value + 0.05f * stroke), quat.RotateZ(s.Bank.Value + 0.03f * sin(s.Clock * 0.7f)));
            bones[0].Turn = body;
            bones[0].Shift = float3(0f, h * (-0.25f * stroke + 0.12f * sin(s.Clock * 0.9f)), 0f);
            Skeleton.Place(bones, 0);
            Skeleton.Place(bones, 1);
            LookAround(d, 1, 0.8f, 0.8f);
            bones[1].Turn = mul(quat.RotateY(s.LookYaw.Value - p.TurnRate * 0.35f), quat.RotateX(s.Pitch.Value * 0.45f + s.LookPitch.Value + 0.05f * sin(s.Clock * 0.6f)));
            Skeleton.Place(bones, 1);
            for (int i = 0; i < 4; i++)
            {
                bool hind = i > 1;
                float side = (i & 1) == 0 ? -1f : 1f, turning = clamp(p.TurnRate, -1f, 1f) * side;
                float swing = hind ? 0.16f * sin(s.Clock * 1.1f + i * 1.9f) + 0.25f * turning : 0.12f + 0.8f * stroke * (1f - 0.3f * turning);
                float sweep = hind ? -0.2f * feather : 0.42f * feather + 0.1f, twist = hind ? 0f : -0.5f * feather;
                bones[2 + i].Turn = mul(body, mul(quat.RotateZ(side * swing), mul(quat.RotateY(-side * sweep), quat.RotateX(twist))));
                Skeleton.Place(bones, 2 + i);
            }
            Done(d, 1);
        }
    }
}
