using Unity.Mathematics;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;

namespace Stillwind
{
    /// <summary>What sets one bird apart. Lengths are metres on the model as it was made.</summary>
    public struct BirdShape
    {
        /// <summary>Height of the hip joints on the model these numbers were taken from.</summary>
        public float HipHeight;
        /// <summary>Ground contact ahead of the lower leg bone, lowest point of the belly, depth in water.</summary>
        public float Toe, Belly, Draft;
        public float3 Beak, WingTip;    // from the head bone, from the outer wing bone (left side)
        /// <summary>Wing beats per second and their reach in radians.</summary>
        public float FlapRate, FlapReach;
        /// <summary>How the wings are held in a glide, radians above level.</summary>
        public float Dihedral;
        public float Stride, Waddle, HeadBob;
        /// <summary>How far the body tips forward to peck and to fly, radians.</summary>
        public float PeckDip, FlightDip;
        /// <summary>0 folds the wings back along a level body, 1 lets them hang down an upright one.</summary>
        public float Hang;
        /// <summary>1 sleeps with the beak in the feathers of the back, 0 just nods off.</summary>
        public float TuckHead;
        /// <summary>Speed of head turns in hertz and how far round the head goes, radians.</summary>
        public float Quick, NeckTurn;

        public static BirdShape Of(string species)
        {
            switch (species)
            {
                case "duck":
                    return new BirdShape { HipHeight = 0.105f, Toe = 0.037f, Belly = 0.072f, Draft = 0.102f, Beak = float3(0f, 0.0115f, 0.1265f), WingTip = float3(-0.091f, 0.017f, -0.091f),
                        FlapRate = 6.5f, FlapReach = 0.8f, Dihedral = 0.1f, Stride = 0.17f, Waddle = 1f, HeadBob = 0.5f, PeckDip = 0.42f, FlightDip = 0.05f, Hang = 0.05f, TuckHead = 1f, Quick = 3f, NeckTurn = 2.7f };
                case "gull":
                    return new BirdShape { HipHeight = 0.165f, Toe = 0.04f, Belly = 0.134f, Draft = 0.165f, Beak = float3(0f, 0.008f, 0.104f), WingTip = float3(-0.256f, 0.057f, -0.18f),
                        FlapRate = 2.9f, FlapReach = 0.68f, Dihedral = 0.13f, Stride = 0.24f, Waddle = 0.4f, HeadBob = 0.6f, PeckDip = 0.75f, FlightDip = 0f, Hang = 0f, TuckHead = 1f, Quick = 3.6f, NeckTurn = 2.6f };
                case "owl":
                    return new BirdShape { HipHeight = 0.08f, Toe = 0.018f, Belly = 0.031f, Draft = 0.1f, Beak = float3(0f, 0.005f, 0.102f), WingTip = float3(-0.084f, 0.0084f, -0.106f),
                        FlapRate = 3.6f, FlapReach = 0.85f, Dihedral = 0.12f, Stride = 0.1f, Waddle = 0.7f, HeadBob = 0f, PeckDip = 0.5f, FlightDip = 1.1f, Hang = 0.92f, TuckHead = 0f, Quick = 2.4f, NeckTurn = 3.05f };
                default: // songbird
                    return new BirdShape { HipHeight = 0.034f, Toe = 0.011f, Belly = 0.026f, Draft = 0.03f, Beak = float3(0f, 0f, 0.0405f), WingTip = float3(-0.029f, 0.0055f, -0.0316f),
                        FlapRate = 13f, FlapReach = 0.95f, Dihedral = 0.1f, Stride = 0.05f, Waddle = 0.2f, HeadBob = 0.2f, PeckDip = 0.95f, FlightDip = 0.35f, Hang = 0.3f, TuckHead = 1f, Quick = 6.5f, NeckTurn = 2.4f };
            }
        }
    }

    /// <summary>What a bird wants its body to do right now.</summary>
    public struct BirdPose
    {
        public float3 Position, Velocity;
        public float Yaw, Scale, Dt, TurnRate, Flat;
        /// <summary>Progress of a hop, below 0 while standing, and the vertical speed in it.</summary>
        public float Leap, Rise;

        /// <summary>1 while in the air on open wings.</summary>
        public float Fly;
        /// <summary>How hard the wings beat: 0 glides, 1 climbs.</summary>
        public float Flap;
        /// <summary>1 brakes with the whole body just before landing.</summary>
        public float Flare;
        /// <summary>Nose down is positive, leaning to the left is positive, radians.</summary>
        public float Pitch, Bank;

        public float Sit, Sleep, Peck, Preen, Swim, Dabble;
        /// <summary>Opens the wings without flying: a stretch, a threat, a shake of wet feathers.</summary>
        public float Spread;
        /// <summary>Opens the beak.</summary>
        public float Call;
        public float3 Look;
        public float LookWeight, HeadTilt, HeadLift;
    }

    public struct BirdFoot { public float3 At, From; public float Phase, Step, StepTime; public byte Lifted, Timed; }

    public struct BirdState
    {
        public BirdFoot Foot0, Foot1;
        public Spring Call, Open, Power, Flare, Sit, Sleep, Peck, Preen, Swim, Dabble, Spread, Air, Tuck;
        public Spring Pitch, Bank, LookYaw, LookPitch, Tilt, Lift, TailUp, TailSide, Front, Side, Bob;
        public float FlapClock, Clock, Phase, Moving, ShakeLeft, SinceStep;
        public byte Awake;
    }

    public struct BirdBody
    {
        public float Size;
        public float3 Hip;                          // midpoint of the hip joints
        public float3 Neck, InnerDir, OuterDir;     // neck to head, left wing directions at rest
        public float NeckLength;
        public BirdLeg Leg0, Leg1;
    }

    public struct BirdLeg { public float3 Top, Mid, Toe, UpperDir, LowerDir; public float Upper, Lower; }

    public unsafe struct BirdData
    {
        public BirdPose Pose;
        public BirdState State;
        public BirdShape Shape;
        public BirdBody Body;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableUnsafePtrRestriction] public Bone* Bones;
        public int BoneCount;
        public float3 HeadAt, ChestAt;
    }

    /// <summary>Works out the pose of a bird on the ground, on the water and in the air. Runs in a job.</summary>
    public static unsafe class BirdSolver
    {
        public const int Body = 0, Neck = 1, Head = 2, Beak = 3, WingL1 = 4, WingL2 = 5, WingR1 = 6, WingR2 = 7, Tail = 8, LegL1 = 9, LegL2 = 10, LegR1 = 11, LegR2 = 12, Count = 13;
        const float Tau = 6.2831853f;

        public static void Solve(BirdData* d, in GroundMap ground)
        {
            float dt = d->Pose.Dt;
            if (dt <= 0f) return;
            ref BirdPose p = ref d->Pose;
            ref BirdState s = ref d->State;
            ref BirdShape k = ref d->Shape;
            ref BirdBody b = ref d->Body;
            BirdFoot* feet = &d->State.Foot0;
            BirdLeg* legs = &d->Body.Leg0;
            Bone* bones = d->Bones;

            if (s.Awake == 0) WakeUp(d, ground);
            s.Clock += dt;
            Moods(ref s, p, k, dt);
            quat toWorld = quat.RotateY(p.Yaw), toModel = quat.RotateY(-p.Yaw);
            float inv = 1f / p.Scale, size = b.Size, hip = b.Hip.y;
            float fly = saturate(s.Open.Value), flare = saturate(s.Flare.Value) * fly, power = saturate(s.Power.Value), swim = saturate(s.Swim.Value), dabble = saturate(s.Dabble.Value) * swim;
            float sit = saturate(s.Sit.Value) * (1f - fly) * (1f - swim), sleep = saturate(s.Sleep.Value) * (1f - fly), preen = saturate(s.Preen.Value) * (1f - fly), peck = s.Peck.Value * (1f - fly);
            float air = saturate(max(s.Air.Value, fly));

            // ---- slope under the feet
            float front = 0f, side = 0f;
            if (p.Flat < 0.5f && air < 0.5f && swim < 0.5f)
            {
                float reach = 0.7f * hip * p.Scale;
                float3 f = rotate(toWorld, forward()) * reach, r = rotate(toWorld, right()) * reach;
                front = (ground.Height(p.Position.x + f.x, p.Position.z + f.z) - ground.Height(p.Position.x - f.x, p.Position.z - f.z)) / (2f * reach);
                side = (ground.Height(p.Position.x + r.x, p.Position.z + r.z) - ground.Height(p.Position.x - r.x, p.Position.z - r.z)) / (2f * reach);
            }
            s.Front.Follow(clamp(front, -0.7f, 0.7f), 4f, 1f, dt);
            s.Side.Follow(clamp(side, -0.7f, 0.7f), 4f, 1f, dt);

            // ---- steps
            float3 velocity = rotate(toModel, float3(p.Velocity.x, 0f, p.Velocity.z)) * inv;
            float speed = length(velocity), stride = k.Stride * size * lerp(0.65f, 1.5f, saturate(speed / (k.Stride * size * 6f)));
            bool walking = speed > 0.02f && air < 0.4f && swim < 0.5f;
            float cadence = speed / max(stride, 0.001f);
            s.Moving = lerp(s.Moving, walking ? 1f : 0f, LifeMath.Share(8f, dt));
            if (walking) s.Phase = frac(s.Phase + cadence * dt);
            else if (swim > 0.5f) s.Phase = frac(s.Phase + dt * (0.35f + min(speed * 3.2f, 2.6f)));
            Step(d, ground, walking, cadence, air > 0.4f || swim > 0.5f, dt);
            float phase = s.Phase * Tau, waddle = k.Waddle * s.Moving * sin(phase + 0.9f);

            // ---- wing beat
            float beat = (0.75f + 0.45f * power) * k.FlapRate;
            s.FlapClock = frac(s.FlapClock + beat * dt);
            float cycle = s.FlapClock * Tau, warped = cycle + 0.35f * sin(cycle), work = max(power, 0.75f * flare) * fly;
            float stroke = sin(warped), handStroke = sin(warped - 0.95f);

            // ---- body
            float pitch = (s.Pitch.Value + k.FlightDip * (1f - flare)) * fly - 0.95f * flare + peck * k.PeckDip + dabble * 1.42f - atan(s.Front.Value) * (1f - fly) * 0.8f;
            pitch += (1f - fly) * (1f - swim) * 0.03f * s.Moving * sin(2f * phase) - 0.14f * sit * (1f - k.Waddle);
            float sway = swim * (1f - dabble), roll = s.Bank.Value * fly + 0.11f * waddle + atan(s.Side.Value) * 0.6f * (1f - fly) + sway * 0.035f * sin(s.Clock * 1.9f);
            pitch += sway * 0.03f * sin(s.Clock * 1.43f + 1f);
            float shake = 0f;
            if (s.ShakeLeft > 0f)
            {
                s.ShakeLeft -= dt;
                shake = sin(s.ShakeLeft * 9f * Tau) * smoothstep(0f, 0.2f, s.ShakeLeft) * smoothstep(0f, 0.15f, 0.9f - s.ShakeLeft) * 0.3f;
            }
            float breath = 0.006f * hip * sin(s.Clock * 5f);
            quat bodyTurn = mul(quat.RotateY(0.1f * waddle), mul(quat.RotateX(pitch), quat.RotateZ(roll + shake)));
            float3 arm = b.Hip - bones[Body].Rest;
            float3 shift = arm - rotate(bodyTurn, arm);                 // turn about the hips, not about the belly
            shift.y -= sit * max(hip - (hip - k.Belly * size) - 0.12f * hip, 0f) + breath * (1f - fly);
            shift.y += work * -cos(warped) * 0.1f * length(k.WingTip) * size;
            shift.y += (1f - air) * s.Moving * 0.05f * hip * cos(2f * phase + 0.6f) - s.Bob.Value;
            shift.x += 0.12f * hip * waddle;
            shift.y -= dabble * 0.35f * hip;
            bones[Body].Turn = bodyTurn;
            bones[Body].Shift = shift;
            Skeleton.Place(bones, Body);

            HeadAndNeck(d, pitch, peck, preen, sleep, fly, flare, swim, dabble, shake, phase, dt);
            Wings(d, bodyTurn, fly, flare, work, stroke, handStroke, warped, shake);
            Legs(d, feet, legs, bodyTurn, air, flare, swim, sit, phase);

            // ---- tail
            float tailUp = 0.55f * flare * -1f + 0.12f * peck + 0.25f * dabble + 0.06f * (1f - fly) * sin(s.Clock * 0.9f) + work * 0.05f * stroke;
            s.TailUp.Follow(tailUp, 4.5f, 0.4f, dt);
            s.TailSide.Follow(-p.TurnRate * 0.07f + shake, 4f, 0.45f, dt);
            bones[Tail].Turn = mul(bodyTurn, mul(quat.RotateY(clamp(s.TailSide.Value, -0.6f, 0.6f)), quat.RotateX(clamp(s.TailUp.Value, -0.9f, 0.9f))));
            Skeleton.Place(bones, Tail);

            Skeleton.Finish(bones, d->BoneCount);
            d->HeadAt = p.Position + rotate(toWorld, bones[Head].At) * p.Scale;
            d->ChestAt = p.Position + rotate(toWorld, bones[Body].At) * p.Scale;
        }

        static void WakeUp(BirdData* d, in GroundMap ground)
        {
            BirdFoot* feet = &d->State.Foot0;
            BirdLeg* legs = &d->Body.Leg0;
            for (int i = 0; i < 2; i++)
            {
                feet[i] = default;
                feet[i].At = feet[i].From = Stand(d->Pose, legs[i].Toe, d->Pose.Position, ground);
                feet[i].Phase = i == 0 ? 0.95f : 0.45f;
            }
            d->State.Phase = 0.95f;
            d->State.Open.Value = d->Pose.Fly;
            d->State.Swim.Value = d->Pose.Swim;
            d->State.Awake = 1;
        }

        static float3 Stand(in BirdPose p, float3 toe, float3 root, in GroundMap ground)
        {
            float3 at = root + rotate(quat.RotateY(p.Yaw), toe) * p.Scale;
            at.y = p.Flat > 0.5f ? p.Position.y : ground.Height(at.x, at.z);
            return at;
        }

        static void Moods(ref BirdState s, in BirdPose p, in BirdShape k, float dt)
        {
            s.Open.Follow(p.Fly, p.Fly > 0.5f ? 5f : 2.6f, 1f, dt);
            s.Power.Follow(p.Flap, 2.6f, 1f, dt);
            s.Flare.Follow(p.Flare, 2.6f, 0.9f, dt);
            s.Sit.Follow(p.Sit, 1f, 1f, dt);
            s.Sleep.Follow(p.Sleep, 0.7f, 1f, dt);
            s.Peck.Follow(p.Peck, 5f, 0.8f, dt);
            s.Preen.Follow(p.Preen, 1.5f, 0.9f, dt);
            s.Swim.Follow(p.Swim, 2f, 1f, dt);
            s.Dabble.Follow(p.Dabble, 1.1f, 0.8f, dt);
            s.Spread.Follow(p.Spread, 3f, 0.8f, dt);
            s.Air.Follow(p.Leap >= 0f ? 1f : 0f, 9f, 1f, dt);
            s.Tuck.Follow(p.Fly * (1f - p.Flare), 1.6f, 1f, dt);
            s.Pitch.Follow(p.Pitch, 2f, 0.9f, dt);
            s.Bank.Follow(p.Bank, 1.8f, 0.9f, dt);
            s.Tilt.Follow(p.HeadTilt, k.Quick, 0.8f, dt);
            s.Lift.Follow(p.HeadLift, 2.5f, 0.85f, dt);
            s.Bob.Follow(0f, 4f, 0.6f, dt);
        }

        static void Step(BirdData* d, in GroundMap ground, bool walking, float cadence, bool off, float dt)
        {
            ref BirdPose p = ref d->Pose;
            ref BirdState s = ref d->State;
            BirdFoot* feet = &d->State.Foot0;
            BirdLeg* legs = &d->Body.Leg0;
            float hip = d->Body.Hip.y * p.Scale;
            const float swing = 0.4f;
            float3 flat = float3(p.Velocity.x, 0f, p.Velocity.z);
            float stance = cadence > 1e-3f ? (1f - swing) / cadence : 0f;
            float3 lead = flat * min(stance * 0.5f, 0.75f * hip / max(length(flat), 0.01f));
            s.SinceStep += dt;
            for (int i = 0; i < 2; i++)
            {
                BirdFoot* f = feet + i;
                if (off) { f->Lifted = 1; f->Timed = 1; f->Step = 0f; f->StepTime = 0.08f; continue; }
                bool start = false;
                if (walking)
                {
                    float turn = frac(s.Phase + (i == 0 ? 0f : 0.5f)) - f->Phase;
                    turn -= round(turn);
                    f->Phase += cadence * dt * (1f + clamp(turn * 3f, -0.6f, 1f));
                    if (f->Phase >= 1f) { f->Phase = frac(f->Phase); start = true; f->Timed = 0; f->StepTime = swing / max(cadence, 0.3f); }
                }
                else if (f->Lifted == 0 && feet[1 - i].Lifted == 0)
                {
                    float3 want = Stand(p, legs[i].Toe, p.Position, ground);
                    float miss = distance(want.xz, f->At.xz);
                    if (miss > 0.45f * hip || (miss > 0.12f * hip && s.SinceStep > 0.4f)) { start = true; f->Timed = 1; f->StepTime = 0.12f + 0.25f * hip; }
                }
                if (start && f->Lifted == 0) { f->Lifted = 1; f->Step = 0f; f->From = f->At; s.SinceStep = 0f; }
                if (f->Lifted == 1)
                {
                    f->Step += dt / max(f->StepTime, 0.03f);
                    float t = saturate(f->Step), go = t * t * (3f - 2f * t);
                    float3 land = Stand(p, legs[i].Toe, p.Position + flat * ((1f - t) * f->StepTime), ground);
                    if (walking) { land += lead; land.y = p.Flat > 0.5f ? p.Position.y : ground.Height(land.x, land.z); }
                    f->At = lerp(f->From, land, go);
                    f->At.y += 0.34f * hip * 4f * t * (1f - t);
                    if (t >= 1f) { f->Lifted = 0; f->At = land; }
                }
                else if (distance(f->At, p.Position) > 4f * hip) f->At = Stand(p, legs[i].Toe, p.Position, ground);
            }
        }

        static void HeadAndNeck(BirdData* d, float pitch, float peck, float preen, float sleep, float fly, float flare, float swim, float dabble, float shake, float phase, float dt)
        {
            ref BirdPose p = ref d->Pose;
            ref BirdState s = ref d->State;
            ref BirdShape k = ref d->Shape;
            ref BirdBody b = ref d->Body;
            Bone* bones = d->Bones;
            Skeleton.Place(bones, Neck);
            float3 there = rotate(quat.RotateY(-p.Yaw), p.Look - p.Position) / p.Scale - bones[Head].At;
            float weight = saturate(p.LookWeight) * (1f - 0.8f * saturate(peck)) * (1f - preen) * (1f - sleep);
            float yaw = clamp(atan2(there.x, there.z), -k.NeckTurn, k.NeckTurn) * weight, down = clamp(-atan2(there.y, max(length(there.xz), 0.05f)), -0.8f, 0.9f) * weight;
            // Preening and sleeping put the beak into the feathers of the back.
            yaw += preen * (2.45f + 0.12f * sin(s.Clock * 9f)) + sleep * 2.75f * k.TuckHead;
            down += preen * (0.75f + 0.12f * sin(s.Clock * 13f)) + sleep * lerp(0.28f, 0.35f, k.TuckHead);
            // A turn past the shoulder must not flip to the other side: keep going the way the head already turned.
            float now = s.LookYaw.Value;
            if (abs(yaw - now) > PI) yaw = clamp(yaw + (now > 0f ? Tau : -Tau), -k.NeckTurn, k.NeckTurn);
            s.LookYaw.Follow(yaw, k.Quick * lerp(1f, 0.35f, max(preen, sleep)), 1f, dt);
            s.LookPitch.Follow(down, k.Quick * lerp(1f, 0.4f, max(preen, sleep)), 1f, dt);
            yaw = s.LookYaw.Value; down = s.LookPitch.Value;

            // Walking birds hold the head still in the world, then push it forward.
            float t = frac(s.Phase * 2f + 0.1f), thrust = t < 0.35f ? smoothstep(0f, 0.35f, t) : 1f - (t - 0.35f) / 0.65f;
            float bob = k.HeadBob * (s.Moving + 0.5f * swim * saturate(length(p.Velocity) * 2f)) * (thrust - 0.5f);

            float stretch = fly * (1f - flare);         // neck straight out in flight
            float low = 0.9f * stretch * step(0.02f * b.Size, b.NeckLength) - 0.35f * s.Lift.Value + 1.35f * peck + 0.45f * down * (1f - preen) + 0.35f * bob + 1.5f * dabble;
            low -= 0.55f * max(preen, sleep * k.TuckHead);
            quat neckTurn = mul(quat.RotateY(yaw * 0.45f), mul(quat.RotateX(low), quat.RotateZ(shake * 1.2f)));
            bones[Neck].Turn = neckTurn;
            float nod = down + peck * 0.85f + dabble * 1.6f - 0.1f * s.Lift.Value + 0.15f * flare;
            bones[Head].Turn = mul(quat.RotateY(yaw), mul(quat.RotateX(nod), quat.RotateZ(s.Tilt.Value + shake * 1.6f)));
            float3 reach = rotate(neckTurn, b.Neck);
            bones[Head].Shift = reach * (0.35f * peck + 0.25f * stretch + 0.3f * saturate(s.Lift.Value) + 0.7f * dabble) + float3(0f, -0.16f * sleep * b.NeckLength, bob * 0.28f * b.NeckLength);
            Skeleton.Place(bones, Head);
            s.Call.Follow(p.Call, 7f, 0.9f, dt);
            bones[Beak].Turn = mul(bones[Head].Turn, quat.RotateX(0.5f * saturate(s.Call.Value)));
            Skeleton.Place(bones, Beak);
        }

        static void Wings(BirdData* d, quat body, float fly, float flare, float work, float stroke, float handStroke, float cycle, float shake)
        {
            ref BirdShape k = ref d->Shape;
            ref BirdState s = ref d->State;
            ref BirdBody b = ref d->Body;
            Bone* bones = d->Bones;
            float open = saturate(max(fly, s.Spread.Value)), fold = 1f - open, reach = k.FlapReach;
            float upstroke = saturate(cos(cycle));      // the hand folds in on the way up
            float inner = lerp(k.Dihedral + 0.03f * sin(s.Clock * 1.7f), reach * (0.12f + 0.95f * stroke), work) * fly + 0.55f * s.Spread.Value * (1f - fly) + 0.25f * flare;
            float outer = lerp(k.Dihedral * 0.4f + 0.05f * sin(s.Clock * 2.3f + 1f), reach * (0.05f + 1.45f * handStroke), work) * fly + 0.7f * s.Spread.Value * (1f - fly);
            float twist = work * reach * -0.45f * cos(cycle) - 0.75f * flare;
            for (int w = 0; w < 2; w++)
            {
                float side = w == 0 ? -1f : 1f;
                float3 mirror = float3(-side, 1f, 1f);
                float flutter = fold * shake * 2f * side;
                // Open: out to the side. Folded: back along the flank, the upper side of the wing facing out.
                float3 along1 = float3(side * cos(inner), sin(inner), 0.22f - 0.12f * work), along2 = float3(side * cos(outer), sin(outer), -0.16f - 0.75f * upstroke * work + 0.25f * flare);
                float3 rest1 = lerp(float3(side * 0.18f, -0.42f + flutter, -0.9f), float3(side * 0.1f, -1f, -0.12f + flutter), k.Hang);
                float3 rest2 = lerp(float3(-side * 0.13f, 0.2f + flutter * 0.5f, -1f), float3(-side * 0.12f, -1f, -0.3f), k.Hang);
                float3 up1 = rotate(quat.AxisAngle(normalize(along1), -side * twist), up()), up2 = rotate(quat.AxisAngle(normalize(along2), -side * twist * 1.3f), up());
                float3 roof = lerp(float3(side * 0.8f, 0.62f, 0f), float3(side, 0.1f, 0.12f), k.Hang);
                float late = smoothstep(0f, 1f, fold);
                float3 a1 = normalize(lerp(normalize(along1), normalize(rest1), late)), n1 = normalize(lerp(up1, roof, late));
                float3 a2 = normalize(lerp(normalize(along2), normalize(rest2), late) + float3(side, 0f, 0f) * (0.35f * late * (1f - late))), n2 = normalize(lerp(up2, roof, late));
                int i = w == 0 ? WingL1 : WingR1;
                bones[i].Turn = mul(body, LifeMath.Carry(b.InnerDir * mirror, up(), a1, n1));
                bones[i].Shift = rotate(body, float3(-side * 0.012f, -0.1f, 0f) * (late * b.Hip.y));
                Skeleton.Place(bones, i);
                bones[i + 1].Turn = mul(body, LifeMath.Carry(b.OuterDir * mirror, up(), a2, n2));
                Skeleton.Place(bones, i + 1);
            }
        }

        static void Legs(BirdData* d, BirdFoot* feet, BirdLeg* legs, quat body, float air, float flare, float swim, float sit, float phase)
        {
            ref BirdPose p = ref d->Pose;
            ref BirdState s = ref d->State;
            Bone* bones = d->Bones;
            quat toModel = quat.RotateY(-p.Yaw), toWorld = quat.RotateY(p.Yaw);
            float tuck = saturate(s.Tuck.Value) * saturate(s.Open.Value);
            for (int i = 0; i < 2; i++)
            {
                BirdLeg* l = legs + i;
                float side = i == 0 ? -1f : 1f, length = l->Upper + l->Lower;
                float3 top = bones[Body].At + rotate(body, l->Top - bones[Body].Rest);
                float3 toe = rotate(toModel, feet[i].At - p.Position) / p.Scale;
                float3 pole = float3(0f, 0.1f, -1f);
                if (swim > 0.001f)
                {
                    float beat = phase + (i == 0 ? 0f : PI);
                    toe = lerp(toe, top + rotate(body, float3(side * 0.02f, -0.82f + 0.12f * sin(beat), -0.1f + 0.5f * cos(beat)) * length), swim);
                }
                if (air > 0.001f)
                {
                    float a = saturate(p.Leap), hop = 1f - saturate(s.Open.Value);
                    float3 hang = float3(0f, -lerp(0.72f, 0.92f, abs(a * 2f - 1f)), lerp(-0.25f, 0.3f, a)) * hop
                                + lerp(float3(0f, -0.62f, -0.1f), float3(0f, -0.62f, 0.62f), flare) * (1f - hop);
                    toe = lerp(toe, top + rotate(slerp(quat.identity, body, 0.6f), hang * length), air);
                    toe = lerp(toe, top + rotate(body, float3(-side * 0.05f, -0.12f, -0.9f) * length), tuck);
                }
                float3 mid = LifeMath.Bend(top, ref toe, l->Upper, l->Lower, rotate(slerp(quat.identity, body, tuck), pole));
                int n = LegL1 + i * 2;
                float3 across = rotate(body, right());
                bones[n].Turn = LifeMath.Carry(l->UpperDir, right(), normalize(mid - top), across);
                bones[n + 1].Turn = LifeMath.Carry(l->LowerDir, right(), normalize(toe - mid), across);
                bones[n].At = top; bones[n + 1].At = mid;
                if (air > 0.4f || swim > 0.5f) feet[i].At = feet[i].From = p.Position + rotate(toWorld, toe) * p.Scale;
            }
        }
    }
}
