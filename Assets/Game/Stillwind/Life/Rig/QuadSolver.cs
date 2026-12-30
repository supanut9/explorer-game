using Unity.Mathematics;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;

namespace Stillwind
{
    /// <summary>All memory of one four-legged body, laid out for a Burst job.</summary>
    public unsafe struct QuadData
    {
        public QuadPose Pose;
        public QuadState State;
        public QuadShape Shape;
        public QuadBody Body;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableUnsafePtrRestriction] public Bone* Bones;
        public int BoneCount;
        public float3 HeadAt, ChestAt;      // results in world space
    }

    /// <summary>Works out the pose of a four-legged animal: where each foot stands, how the trunk rides on the legs,
    /// and what head, ears and tail make of it. Runs in a job, touches no engine objects.</summary>
    public static unsafe class QuadSolver
    {
        public const int Hips = 0, Spine = 1, Chest = 2, Neck = 3, Head = 4, EarL = 5, EarR = 6, Legs = 7, Tail = 19, MostTails = 4;
        const float Tau = 6.2831853f, Gravity = 9.81f;

        // Moments of the stride when a foot leaves the ground: front left, front right, back left, back right.
        static readonly float4 s_Walk = float4(0.25f, 0.75f, 0f, 0.5f), s_Trot = float4(0.5f, 0f, 0f, 0.5f),
            s_Gallop = float4(0.6f, 0.48f, 0f, 0.12f), s_Bound = float4(0.47f, 0.51f, 0f, 0.03f);

        public static void Solve(QuadData* d, in GroundMap ground)
        {
            float dt = d->Pose.Dt;
            if (dt <= 0f) return;
            ref QuadPose p = ref d->Pose;
            ref QuadState s = ref d->State;
            ref QuadShape k = ref d->Shape;
            ref QuadBody b = ref d->Body;
            QuadFoot* feet = &d->State.Foot0;
            QuadLeg* legs = &d->Body.Leg0;
            Bone* bones = d->Bones;

            if (s.Awake == 0) WakeUp(d, ground);
            s.Clock += dt;
            float size = b.Size, legLength = b.Leg, inv = 1f / p.Scale;
            quat toWorld = quat.RotateY(p.Yaw), toModel = quat.RotateY(-p.Yaw);
            float3 velocity = rotate(toModel, float3(p.Velocity.x, 0f, p.Velocity.z)) * inv;
            float speed = length(velocity) / size;

            Moods(ref s, p, dt);
            float sit = saturate(s.Sit.Value), lie = saturate(s.Lie.Value), curl = saturate(s.Curl.Value) * lie, bow = saturate(s.Bow.Value);
            float up = saturate(s.Up.Value), swim = saturate(s.Swim.Value), air = saturate(s.Air.Value), graze = saturate(s.Graze.Value) * (1f - lie) * (1f - sit);
            float resting = max(sit, lie);

            // ---- the ground under the four feet, relative to the root
            float4 floor = 0f;
            if (p.Flat < 0.5f)
                for (int i = 0; i < 4; i++)
                {
                    float3 at = p.Position + rotate(toWorld, legs[i].Toe) * p.Scale;
                    floor[i] = (ground.Height(at.x, at.z) - p.Position.y) * inv;
                }
            float4 under = clamp(floor, -0.8f * legLength, 0.8f * legLength);
            float grounded = (1f - air) * (1f - swim);
            float quick = 3f + 2f * min(speed, 4f);
            s.Front.Follow((under.x + under.y) * 0.5f * grounded, quick, 1f, dt);
            s.Rear.Follow((under.z + under.w) * 0.5f * grounded, quick, 1f, dt);
            float wide = max(abs(legs[1].Toe.x - legs[0].Toe.x), 0.02f);
            s.Roll.Follow(clamp((under.y + under.w - under.x - under.z) * 0.5f / wide, -0.6f, 0.6f) * grounded, quick, 1f, dt);

            // ---- which gait, and how far through the stride
            float run = s.Run, trot = s.Trot * (1f - run);
            float walkTop = k.WalkTop, trotTop = k.TrotTop;
            s.Trot = lerp(s.Trot, smoothstep(walkTop * 0.95f, walkTop * 1.35f, speed), LifeMath.Share(7f, dt));
            s.Run = lerp(s.Run, smoothstep(trotTop * 0.92f, trotTop * 1.2f, speed), LifeMath.Share(8f, dt));
            float stride = k.WalkStride * sqrt(clamp(speed / walkTop, 0.1f, 1.4f));
            stride = lerp(stride, k.TrotStride * lerp(0.72f, 1f, saturate((speed - walkTop) / (trotTop - walkTop))), s.Trot);
            stride = lerp(stride, k.RunStride * lerp(0.62f, 1f, saturate((speed - trotTop) / (k.RunTop - trotTop))), s.Run) * legLength / size;
            float swing = lerp(lerp(0.36f, 0.54f, s.Trot), 0.75f, s.Run);
            float cadence = speed / max(stride, 0.01f);
            bool moving = speed > 0.06f && air < 0.5f && swim < 0.5f;
            s.Moving = lerp(s.Moving, moving ? 1f : 0f, LifeMath.Share(6f, dt));
            if (moving) s.Phase = frac(s.Phase + cadence * dt);

            Step(d, ground, moving, cadence, swing, resting, air, swim, velocity, dt);

            // ---- the trunk: two ends that ride up and down, a slope between them
            float phase = s.Phase * Tau, lope = s.Run * s.Moving;
            float airborne = cos(phase - 0.16f * Tau), twice = cos(2f * (phase - 0.14f * Tau));
            float bounce = k.Bounce * legLength * lope * (lerp(0.45f * airborne + 0.35f * twice, 0.9f * airborne, k.Bound) + 0.12f);
            float rock = k.Bounce * legLength * lope * lerp(0.4f, 0.62f, k.Bound) * cos(phase - 0.42f * Tau);
            bounce += legLength * s.Moving * (0.045f * trot * cos(2f * (phase - 0.3f * Tau)) + 0.014f * (1f - s.Trot) * cos(2f * (phase - 0.1f * Tau)));
            float flex = k.Flex * (lope * cos(phase - 0.66f * Tau) - 0.1f * s.Crouch.Value + 0.75f * sit * k.Paws + 0.8f * curl);

            float front = s.Front.Value - s.SagFront.Value + bounce - rock, rear = s.Rear.Value - s.SagRear.Value + bounce + rock;
            float crouch = s.Crouch.Value * (1f - resting);
            front -= crouch * 0.3f * b.FrontY; rear -= crouch * 0.22f * b.RearY;
            front -= graze * k.GrazeDip * b.FrontY;

            float breathing = Breathe(ref s, p, k, dt);
            float span = b.Span, belly = k.Belly * size;
            // Sitting: the back slopes, the rump comes down to the ground and the forelegs stay where they are.
            float sitDrop = min(span * sin(k.SitAngle), b.Hip - belly * 0.72f);
            rear = lerp(rear, s.Rear.Value - sitDrop, sit);
            front = lerp(front, s.Front.Value + 0.02f * b.FrontY * k.Paws, sit);
            // Lying: the belly rests on the ground.
            float down = b.Hip - belly * 0.97f;
            rear = lerp(rear, s.Rear.Value - down, lie);
            front = lerp(front, s.Front.Value - down, lie);
            // A bow lowers the chest and leaves the rump up, sitting up tall does the opposite.
            front -= bow * 0.52f * b.FrontY;
            rear -= up * 0.12f * b.RearY; front += up * (span * 0.93f - 0.12f * b.RearY);
            // In the air the body follows its own path.
            float climb = p.Leap >= 0f ? atan2(p.Rise * inv, max(speed * size, 0.6f)) : 0f;
            s.Pitch.Follow(clamp(-climb * 0.62f, -0.75f, 0.75f) * air, 6f, 0.8f, dt);

            float slope = asin(clamp((rear - front) / span, -0.94f, 0.94f)) + s.Pitch.Value;
            float hold = saturate(0.5f + 0.5f * sit - 0.5f * bow - 0.5f * up);
            float sway = k.Sway * s.Moving * (1f - s.Run) * sin(phase + 0.2f), idle = (1f - s.Moving) * (1f - lie);
            float shift = idle * 0.012f * legLength * (sin(s.Clock * 0.53f) + 0.6f * sin(s.Clock * 0.31f + 2f));

            // Turning bends the body into the curve and leans it inward.
            float bendWish = clamp(p.TurnRate * 0.16f, -0.38f, 0.38f) * (1f - resting) + curl * 0.95f + 0.16f * clamp(s.LookYaw.Value, -1.2f, 1.2f) * (1f - lope);
            s.Bend.Follow(bendWish, 2.4f, 0.9f, dt);
            float lean = clamp(atan(length(velocity) * p.TurnRate * p.Scale / Gravity) * 0.7f, -0.42f, 0.42f);
            s.Lean.Follow(-lean + p.Lean + lie * (1f - curl) * 0.13f, 2.2f, 0.9f, dt);
            float roll = s.Lean.Value + atan(s.Roll.Value) * 0.55f * (1f - lie * 0.3f);
            float shake = Shake(ref s, dt);
            float bend = s.Bend.Value;

            quat hipsTurn = mul(quat.RotateY(-bend + 0.05f * sway), mul(quat.RotateX(slope - flex), quat.RotateZ(roll + 0.055f * sway + shake * 0.75f)));
            quat waistTurn = mul(quat.RotateX(slope), quat.RotateZ(roll + shake * 0.95f));
            quat chestTurn = mul(quat.RotateY(bend - 0.04f * sway), mul(quat.RotateX(slope + flex), quat.RotateZ(roll - 0.04f * sway + shake)));

            float raise = length(b.Back) * sin(flex) * 0.5f;
            float3 forelegs = float3(0f, b.FrontY - b.Hip, b.FrontZ - bones[Hips].Rest.z);
            float slide = hold * (forelegs.z - rotate(quat.RotateX(slope), forelegs).z);   // hold = 1 keeps the shoulders where they were
            bones[Hips].Turn = hipsTurn;
            bones[Hips].Shift = float3(shift + curl * 0.35f * span, rear - raise, slide + 0.012f * legLength * sway);
            bones[Spine].Turn = waistTurn;
            bones[Spine].Shift = float3(0f, breathing * 0.013f * b.Hip, 0f);
            bones[Chest].Turn = chestTurn;
            bones[Chest].Shift = float3(0f, breathing * 0.004f * b.Hip, 0f);
            Skeleton.Place(bones, Hips); Skeleton.Place(bones, Spine); Skeleton.Place(bones, Chest); Skeleton.Place(bones, Neck);

            HeadAndNeck(d, slope, lope, graze, breathing, shake, dt);
            Limbs(d, feet, legs, hipsTurn, chestTurn, sit, lie, bow, up, swim, air, floor, dt);
            Ears(d, shake, dt);
            Tails(d, hipsTurn, sit, lie, curl, sway, shake, dt);
            Skeleton.Finish(bones, d->BoneCount);

            d->HeadAt = p.Position + rotate(toWorld, bones[Head].At) * p.Scale;
            d->ChestAt = p.Position + rotate(toWorld, bones[Chest].At) * p.Scale;
            s.LastYaw = p.Yaw;
            s.WasLeap = p.Leap;
        }

        static void WakeUp(QuadData* d, in GroundMap ground)
        {
            ref QuadPose p = ref d->Pose;
            QuadFoot* feet = &d->State.Foot0;
            QuadLeg* legs = &d->Body.Leg0;
            for (int i = 0; i < 4; i++)
            {
                feet[i] = default;
                feet[i].At = feet[i].From = Stand(p, legs[i].Toe, p.Yaw, p.Position, ground);
                feet[i].Yaw = p.Yaw;
                feet[i].Phase = frac(1f - s_Walk[i] + 0.96f);
            }
            d->State.Phase = 0.96f;
            d->State.Awake = 1;
            d->State.LastYaw = p.Yaw;
            d->State.Front.Value = d->State.Rear.Value = d->State.Roll.Value = 0f;
        }

        static float3 Stand(in QuadPose p, float3 toe, float yaw, float3 root, in GroundMap ground)
        {
            float3 at = root + rotate(quat.RotateY(yaw), toe) * p.Scale;
            at.y = p.Flat > 0.5f ? p.Position.y : ground.Height(at.x, at.z);
            return at;
        }

        static void Moods(ref QuadState s, in QuadPose p, float dt)
        {
            s.Sit.Follow(p.Sit, 0.75f, 1f, dt);
            s.Lie.Follow(p.Lie, 0.55f, 1f, dt);
            s.Curl.Follow(p.Curl, 0.45f, 1f, dt);
            s.Bow.Follow(p.Bow, 1.5f, 0.75f, dt);
            s.Up.Follow(p.Rear, 1.3f, 0.8f, dt);
            s.Crouch.Follow(p.Crouch, 1.2f, 1f, dt);
            s.Graze.Follow(p.Graze, 0.75f, 1f, dt);
            s.Paw.Follow(p.Paw, 1.4f, 0.9f, dt);
            s.Scratch.Follow(p.Scratch, 1.2f, 1f, dt);
            s.Swim.Follow(p.Swim, 1.4f, 1f, dt);
            s.Air.Follow(p.Leap >= 0f ? 1f : 0f, p.Leap >= 0f ? 7f : 5f, 1f, dt);
            s.HeadLift.Follow(p.HeadLift, 1.5f, 0.85f, dt);
            s.Tilt.Follow(p.HeadTilt, 1.6f, 0.75f, dt);
        }

        static float Breathe(ref QuadState s, in QuadPose p, in QuadShape k, float dt)
        {
            float rate = lerp(k.Breath, 2.6f, saturate(p.Panting));
            s.BreathClock = frac(s.BreathClock + rate * dt);
            float t = s.BreathClock;
            // In quicker than out, with a little rest in between.
            float full = t < 0.4f ? smoothstep(0f, 0.4f, t) : 1f - smoothstep(0.4f, 0.92f, t);
            return full * lerp(1f, 1.5f, saturate(p.Panting));
        }

        static float Shake(ref QuadState s, float dt)
        {
            if (s.ShakeLeft <= 0f) return 0f;
            s.ShakeLeft -= dt;
            float envelope = smoothstep(0f, 0.25f, s.ShakeLeft) * smoothstep(0f, 0.2f, 1.25f - s.ShakeLeft);
            return sin(s.ShakeLeft * s.ShakeRate * Tau) * envelope * s.ShakePower;
        }

        // ---------------------------------------------------------------- feet on the ground

        static void Step(QuadData* d, in GroundMap ground, bool moving, float cadence, float swing, float resting, float air, float swim, float3 velocity, float dt)
        {
            ref QuadPose p = ref d->Pose;
            ref QuadState s = ref d->State;
            ref QuadShape k = ref d->Shape;
            ref QuadBody b = ref d->Body;
            QuadFoot* feet = &d->State.Foot0;
            QuadLeg* legs = &d->Body.Leg0;
            float leg = b.Leg;

            float4 lifts = Pattern(s.Trot, s.Run, k.Bound);
            float narrow = lerp(1f, 0.55f, max(s.Trot, s.Run) * s.Moving);
            float3 flat = float3(p.Velocity.x, 0f, p.Velocity.z);
            float stance = cadence > 1e-3f ? (1f - swing) / cadence : 0f;
            float pace = length(flat);
            float3 lead = flat * min(stance * 0.5f, 0.62f * leg * p.Scale / max(pace, 0.01f));
            int lifted = 0;
            for (int i = 0; i < 4; i++) lifted += feet[i].Lifted;
            s.SinceStep += dt;

            for (int i = 0; i < 4; i++)
            {
                QuadFoot* f = feet + i;
                float3 toe = legs[i].Toe;
                toe.x *= narrow;

                if (p.Leap >= 0f || swim > 0.5f)
                {
                    // Off the ground: Limbs decides where the foot hangs. Remember it as the start of the next step.
                    f->Lifted = 1; f->Timed = 1; f->Step = 0f; f->StepTime = 0.1f;
                    continue;
                }

                bool start = false;
                if (moving)
                {
                    float target = frac(s.Phase - lifts[i]), off = target - f->Phase;
                    off -= round(off);
                    f->Phase += cadence * dt * (1f + clamp(off * 3f, -0.6f, 1f));
                    if (f->Phase >= 1f) { f->Phase = frac(f->Phase); start = true; f->Timed = 0; f->StepTime = swing / max(cadence, 0.2f); }
                }
                else if (f->Lifted == 0 && resting < 0.5f)
                {
                    // Standing: shuffle a foot that has ended up in an awkward place, one at a time.
                    float3 want = Stand(p, legs[i].Toe, p.Yaw + p.TurnRate * 0.25f, p.Position, ground);
                    float off = distance(want.xz, f->At.xz), turn = abs(LifeMath.Wrap(p.Yaw - f->Yaw));
                    bool far = off > 0.24f * leg * p.Scale || turn > 0.5f || (off > 0.07f * leg * p.Scale && s.SinceStep > 0.7f);
                    if (far && (lifted == 0 || (lifted == 1 && off > 0.5f * leg * p.Scale))) { start = true; f->Timed = 1; f->StepTime = 0.24f + 0.16f * sqrt(leg); }
                }

                if (start && f->Lifted == 0)
                {
                    f->Lifted = 1; f->Step = 0f; f->From = f->At;
                    s.SinceStep = 0f; lifted++;
                }

                if (f->Lifted == 1)
                {
                    f->Step += dt / max(f->StepTime, 0.04f);
                    float t = saturate(f->Step), left = (1f - t) * f->StepTime;
                    float3 root = p.Position + flat * left;
                    float3 land = Stand(p, toe, p.Yaw + p.TurnRate * left, root, ground);
                    if (moving) { land += lead; land.y = p.Flat > 0.5f ? p.Position.y : ground.Height(land.x, land.z); }
                    float go = t * t * (3f - 2f * t);
                    float3 at = lerp(f->From, land, go);
                    float high = k.Lift * leg * p.Scale * (f->Timed == 1 ? 0.45f : lerp(0.6f, 1.15f, max(s.Trot * 0.7f, s.Run)));
                    float peak = pow(t, i < 2 ? 0.75f : 0.9f);
                    at.y = max(lerp(f->From.y, land.y, go), lerp(f->From.y, land.y, t)) + high * 4f * peak * (1f - peak);
                    f->At = at;
                    f->Yaw += LifeMath.Wrap(p.Yaw - f->Yaw) * go;
                    if (t >= 1f) { f->Lifted = 0; f->At = land; f->Yaw = p.Yaw; }
                }
                else if (distance(f->At, p.Position) > 3.2f * leg * p.Scale + b.Span * p.Scale) f->At = Stand(p, legs[i].Toe, p.Yaw, p.Position, ground);
            }
        }

        static float4 Pattern(float trot, float run, float bound)
        {
            float4 slow = s_Walk + Shortest(s_Trot - s_Walk) * trot, fast = lerp(s_Gallop, s_Bound, bound);
            return slow + Shortest(fast - slow) * run;
        }

        static float4 Shortest(float4 turn) => turn - round(turn);

        // ---------------------------------------------------------------- head

        static void HeadAndNeck(QuadData* d, float slope, float lope, float graze, float breathing, float shake, float dt)
        {
            ref QuadPose p = ref d->Pose;
            ref QuadState s = ref d->State;
            ref QuadShape k = ref d->Shape;
            ref QuadBody b = ref d->Body;
            Bone* bones = d->Bones;
            float size = b.Size, lie = saturate(s.Lie.Value), curl = saturate(s.Curl.Value) * lie, sit = saturate(s.Sit.Value);

            float3 there = rotate(quat.RotateY(-p.Yaw), p.Look - p.Position) / p.Scale - bones[Head].At;
            float far = length(there.xz), yaw = atan2(there.x, there.z), pitch = -atan2(there.y, max(far, 0.05f));
            // Nobody can look straight behind. Past the shoulder the wish fades and the head turns back to the front.
            float weight = saturate(p.LookWeight) * (1f - smoothstep(2.35f, 2.9f, abs(yaw)));
            yaw = clamp(yaw, -1.75f, 1.75f) * weight;
            pitch = clamp(pitch, -0.7f, 0.85f) * weight;
            float wander = (1f - weight) * (1f - lie * 0.7f);
            yaw += wander * 0.16f * (sin(s.Clock * 0.41f + 1f) + 0.7f * sin(s.Clock * 0.173f)) + curl * 2.2f;
            pitch += wander * 0.05f * sin(s.Clock * 0.33f + 4f);
            s.LookYaw.Follow(yaw, k.Quick * lerp(1f, 0.45f, lie), 0.92f, dt);
            s.LookPitch.Follow(pitch, k.Quick * lerp(1f, 0.6f, lie), 0.95f, dt);
            yaw = s.LookYaw.Value; pitch = s.LookPitch.Value;

            // The neck carries the head: low and forward at speed, tall when alert. It takes up what the back does.
            float carried = 0.18f * slope + 0.42f * lope - 0.34f * s.HeadLift.Value + 0.4f * s.Crouch.Value * k.Paws - 0.2f * sit * k.Paws;
            carried += 0.05f * s.Moving * (1f - s.Run) * sin(2f * s.Phase * Tau + 0.6f) + 0.05f * lope * sin(s.Phase * Tau);
            carried += pitch * 0.35f - 0.18f * s.Bow.Value + 0.3f * s.Up.Value - 0.012f * breathing;
            float nod = pitch + 0.1f * lope - 0.03f * s.HeadLift.Value + 0.1f * s.Pitch.Value;

            // Eating or resting the chin: find the neck slope that brings the head down to the ground.
            float chin = saturate(lie * (0.25f + 0.75f * saturate(-s.HeadLift.Value)) * saturate(-s.HeadLift.Value * 1.5f) + curl);
            float reach = max(graze, chin), stretch = 1f;
            if (reach > 0.001f)
            {
                float eatPitch = lerp(0.06f, k.GrazePitch, saturate(graze - chin));
                float tug = graze * (1f - s.Moving) * 0.05f * max(0f, sin(s.Clock * 4.6f)) * step(0.1f, sin(s.Clock * 0.7f));
                float3 neckAt = bones[Neck].At, tip = rotate(quat.RotateX(eatPitch), k.Muzzle * size);
                float floor = s.Front.Value + (graze > chin ? 0.055f * b.Leg - tip.y + tug * b.Leg : k.Chin * size);
                float angle = atan2(b.Neck.y, b.Neck.z), rise = floor - neckAt.y, steepest = k.Paws > 0.5f ? 0.8f : 0.97f;
                stretch = clamp(abs(rise) / (steepest * b.NeckLength), 1f, k.NeckReach);
                float wanted = angle - asin(clamp(rise / (b.NeckLength * stretch), -steepest, steepest));
                carried = lerp(carried, wanted, reach);
                nod = lerp(nod, eatPitch + tug * 2f, reach);
                stretch = lerp(1f, stretch, reach);
                yaw *= lerp(1f, 0.6f, graze);
            }

            float tilt = s.Tilt.Value;
            bones[Neck].Turn = mul(quat.RotateY(yaw * 0.52f + s.Bend.Value * 0.35f), mul(quat.RotateX(carried), quat.RotateZ(tilt * 0.35f + shake * 1.15f + s.Lean.Value * 0.3f)));
            bones[Neck].Shift = float3(0f);
            Skeleton.Place(bones, Neck);
            bones[Head].Turn = mul(quat.RotateY(yaw), mul(quat.RotateX(nod), quat.RotateZ(tilt + shake * 1.35f)));
            bones[Head].Shift = rotate(bones[Neck].Turn, b.Neck) * (stretch - 1f);
            Skeleton.Place(bones, Head);
        }

        // ---------------------------------------------------------------- legs

        static void Limbs(QuadData* d, QuadFoot* feet, QuadLeg* legs, quat hipsTurn, quat chestTurn, float sit, float lie, float bow, float up, float swim, float air, float4 floor, float dt)
        {
            ref QuadPose p = ref d->Pose;
            ref QuadState s = ref d->State;
            ref QuadShape k = ref d->Shape;
            ref QuadBody b = ref d->Body;
            Bone* bones = d->Bones;
            quat toModel = quat.RotateY(-p.Yaw), toWorld = quat.RotateY(p.Yaw);
            quat groundTurn = mul(quat.RotateX(atan((s.Rear.Value - s.Front.Value) / b.Span)), quat.RotateZ(atan(s.Roll.Value)));
            float paws = k.Paws, leg = b.Leg;
            float missFront = 0f, missRear = 0f;
            s.ScratchClock += dt * 6.5f;

            for (int i = 0; i < 4; i++)
            {
                QuadFoot* f = feet + i;
                QuadLeg* l = legs + i;
                bool hind = i > 1;
                float side = (i & 1) == 0 ? -1f : 1f;
                quat trunk = hind ? hipsTurn : chestTurn;
                Bone* above = bones + (hind ? Hips : Chest);
                float3 top = above->At + rotate(trunk, l->Top - above->Rest);
                float length = l->Upper + l->Lower;
                float3 toeFromEnd = l->Toe - l->End;
                float footSlope = atan2(-toeFromEnd.y, max(toeFromEnd.z, 0.001f));

                // Where the step planner has the foot.
                float3 toe = rotate(toModel, f->At - p.Position) / p.Scale;
                float t = saturate(f->Step), lean = clamp(atan2(top.z - toe.z, max(top.y - toe.y, 0.1f * leg)), -0.8f, 0.8f);
                float curlUp = f->Lifted == 1 && f->Timed == 0 ? sin(PI * saturate(t * 1.15f)) : 0f;
                float pitch = lean * (hind ? 0.55f : 0.3f) + curlUp * (hind ? 0.55f : 1.05f) * lerp(0.6f, 1f, s.Trot);
                float3 pole = rotate(slerp(quat.identity, trunk, 0.5f), forward());

                // Postures move the foot to its own place. Each leg goes a little later than the one before.
                float order = hind ? 0.18f * (i - 2) : 0.36f + 0.18f * i;
                float late = saturate(lie * 1.55f - order), sitting = saturate(sit * 1.4f - (hind ? 0.2f * (i - 2) : 1f));
                float hump = 0f;
                if (hind && max(sitting, late) > 0.001f)
                {
                    // Hock and paw flat on the ground, knee up beside the belly.
                    float w = max(sitting, late), flatPitch = -(footSlope - 0.1f), foot = math.length(toeFromEnd);
                    float3 there = float3(l->Toe.x * lerp(1.25f, 1.5f, late), s.Rear.Value, top.z + foot * lerp(1.05f, 1.5f, late));
                    toe = lerp(toe, there, w); pitch = lerp(pitch, flatPitch, w);
                    pole = normalize(lerp(pole, float3(side * 0.55f, 0.55f, 1f), w));
                    hump = w * (1f - w);
                }
                if (!hind && late > 0.001f)
                {
                    float3 there, bendTo; float footPitch;
                    if (paws > 0.5f) { there = float3(l->Toe.x * 1.05f, s.Front.Value, top.z + lerp(0.86f, 0.5f, saturate(s.Curl.Value)) * length + toeFromEnd.z); bendTo = float3(side * 0.7f, -0.5f, -0.2f); footPitch = -0.15f; }
                    else { there = float3(l->Toe.x * 1.05f, s.Front.Value + 0.035f * leg, top.z - 0.2f * leg); bendTo = float3(side * 0.12f, 0.15f, 1f); footPitch = 1.45f; }
                    toe = lerp(toe, there, late); pitch = lerp(pitch, footPitch, late); pole = normalizesafe(lerp(pole, bendTo, late), pole);
                    hump = late * (1f - late);
                }
                toe.y += hump * 0.35f * leg;
                if (!hind && bow > 0.001f)
                {
                    toe = lerp(toe, float3(l->Toe.x * 1.15f, s.Front.Value, l->Toe.z + 0.62f * leg), bow);
                    pole = normalizesafe(lerp(pole, float3(side * 0.6f, -0.6f * paws, 0.1f), bow), pole);
                    pitch *= 1f - bow;
                }
                if (!hind && up > 0.001f)
                {
                    toe = lerp(toe, top + float3(-side * 0.012f, -0.55f * leg, 0.34f * leg), up);
                    pitch = lerp(pitch, 1.1f, up);
                }
                if (i == 0 && s.Paw.Value > 0.001f)
                {
                    float w = saturate(s.Paw.Value);
                    toe = lerp(toe, top + float3(0f, -0.56f * leg, 0.02f * leg), w);
                    pitch = lerp(pitch, 1.35f, w);
                }
                if (i == 3 && s.Scratch.Value > 0.001f)
                {
                    float w = saturate(s.Scratch.Value), beat = sin(s.ScratchClock * Tau);
                    float3 neckAt = bones[Neck].At;
                    toe = lerp(toe, neckAt + float3(0.55f * l->Toe.x + 0.03f * leg, (0.12f + 0.09f * beat) * leg, (-0.02f + 0.07f * beat) * leg), w);
                    pitch = lerp(pitch, -0.7f, w); pole = normalize(lerp(pole, float3(0.9f, 0.5f, 0.6f), w));
                }

                float hang = 0f;
                if (swim > 0.001f)
                {
                    float beat = s.Clock * Tau * 1.35f + (i == 0 || i == 3 ? 0f : PI);
                    toe = lerp(toe, top + float3(0f, -0.66f * leg + 0.13f * leg * sin(beat), 0.08f * leg + 0.36f * leg * cos(beat)), swim);
                    pitch = lerp(pitch, 0.5f + 0.5f * sin(beat), swim); hang = swim;
                }
                if (air > 0.001f)
                {
                    // A jump: hind legs push and trail, fold, then swing forward. Forelegs fold first and reach for the landing.
                    float a = saturate(p.Leap >= 0f ? p.Leap : 1f);
                    float angle = hind ? (a < 0.5f ? LifeMath.Three(-0.6f, -1.15f, -0.5f, a * 2f) : lerp(-0.5f, 0.75f, smoothstep(0.5f, 1f, a)))
                                       : LifeMath.Three(0.15f, -0.15f, 0.6f, a);
                    float reach = hind ? LifeMath.Three(0.98f, 0.62f, 0.8f, a) : LifeMath.Three(0.62f, 0.5f, 0.95f, a);
                    float3 there = top + rotate(slerp(quat.identity, trunk, 0.8f), float3(0f, -cos(angle), sin(angle)) * (reach * leg));
                    toe = lerp(toe, there, air);
                    pitch = lerp(pitch, hind ? lerp(1f, -0.35f, a) : lerp(1.2f, -0.1f, smoothstep(0.3f, 0.9f, a)), air);
                    hang = max(hang, air);
                }
                if (swim < 0.5f) toe.y = max(toe.y, floor[i] + 0.004f * leg);

                f->Pitch = pitch;
                quat footTurn = mul(quat.RotateY(LifeMath.Wrap(f->Yaw - p.Yaw) * (1f - hang)), mul(slerp(groundTurn, quat.identity, hang), quat.RotateX(pitch)));
                float3 end = toe - rotate(footTurn, toeFromEnd);

                // Too far for this leg: the body comes down a little rather than the foot leaving the ground.
                float longest = length * 0.985f, flatOff = lengthsq(end.xz - top.xz);
                if (hang < 0.5f && f->Lifted == 0)
                {
                    float highest = end.y + sqrt(max(longest * longest - flatOff, 0.04f * longest * longest));
                    float miss = max(top.y - highest, 0f);
                    if (hind) missRear = max(missRear, miss); else missFront = max(missFront, miss);
                }

                float3 mid = LifeMath.Bend(top, ref end, l->Upper, l->Lower, pole);
                float3 across = rotate(trunk, right());
                int n = Legs + i * 3;
                bones[n].Turn = LifeMath.Carry(l->UpperDir, right(), normalize(mid - top), across);
                bones[n + 1].Turn = LifeMath.Carry(l->LowerDir, right(), normalize(end - mid), across);
                bones[n + 2].Turn = footTurn;
                bones[n].At = top; bones[n + 1].At = mid; bones[n + 2].At = end;

                if (p.Leap >= 0f || swim > 0.5f) f->At = f->From = p.Position + rotate(toWorld, toe) * p.Scale;
            }

            s.SagFront.Follow(min(s.SagFront.Value * 0.7f + missFront, 0.4f * leg), 5f, 1f, dt);
            s.SagRear.Follow(min(s.SagRear.Value * 0.7f + missRear, 0.4f * leg), 5f, 1f, dt);
        }

        // ---------------------------------------------------------------- ears and tail

        static void Ears(QuadData* d, float shake, float dt)
        {
            ref QuadPose p = ref d->Pose;
            ref QuadState s = ref d->State;
            ref QuadShape k = ref d->Shape;
            Bone* bones = d->Bones;
            quat head = bones[Head].Turn;
            float spin = clamp((s.LookYaw.Value - s.LastLookYaw) / dt + p.TurnRate, -9f, 9f);
            s.LastLookYaw = s.LookYaw.Value;
            bool floppy = k.EarTip.y < -0.05f * d->Body.Size;
            float back = floppy ? 0f : p.Ears < 0f ? -p.Ears * 1.05f : -p.Ears * 0.14f;
            back += 0.35f * s.Run * s.Moving + 0.25f * saturate(s.Lie.Value) * (1f - saturate(p.Ears));
            float droop = floppy ? -0.35f * p.Ears - 0.5f * s.Run : 0.22f * saturate(-p.Ears) + 0.12f * saturate(s.Lie.Value);
            float hz = k.EarHertz;
            float bob = p.Rise * 0.02f;
            s.EarL.Follow(back + bob, hz, 0.32f, dt); s.EarR.Follow(back + bob, hz * 1.07f, 0.32f, dt);
            s.TurnL.Follow(0.25f * p.Ears - spin * 0.05f, hz, 0.4f, dt); s.TurnR.Follow(-0.25f * p.Ears - spin * 0.05f, hz * 0.95f, 0.4f, dt);
            s.DropL.Follow(droop - shake * 1.4f + spin * 0.04f, hz * 0.9f, 0.3f, dt); s.DropR.Follow(droop + shake * 1.4f - spin * 0.04f, hz, 0.3f, dt);
            Ear(bones, EarL, head, s.EarL.Value, s.TurnL.Value, s.DropL.Value);
            Ear(bones, EarR, head, s.EarR.Value, s.TurnR.Value, -s.DropR.Value);
        }

        static void Ear(Bone* bones, int i, quat head, float back, float swivel, float droop)
        {
            back = clamp(back, -0.5f, 1.4f); swivel = clamp(swivel, -0.9f, 0.9f); droop = clamp(droop, -1.2f, 1.2f);
            bones[i].Turn = mul(head, mul(quat.RotateZ(droop), mul(quat.RotateX(-back), quat.RotateY(swivel))));
            Skeleton.Place(bones, i);
        }

        static void Tails(QuadData* d, quat hipsTurn, float sit, float lie, float curl, float sway, float shake, float dt)
        {
            ref QuadPose p = ref d->Pose;
            ref QuadState s = ref d->State;
            ref QuadShape k = ref d->Shape;
            ref QuadBody b = ref d->Body;
            Bone* bones = d->Bones;
            int count = b.Tails;
            if (count == 0) return;
            Spring* lift = &d->State.TailUp0, turn = &d->State.TailSide0;
            s.WagClock += dt * max(p.WagRate, 0.1f) * Tau;
            bool longTail = count > 2;
            float calm = (1f - s.Moving) * (1f - 0.6f * lie), rest = max(sit, lie);
            float floor = s.Rear.Value + (longTail ? 0.12f : 0.035f) * b.Hip;

            for (int j = 0; j < count; j++)
            {
                float far = (j + 1f) / count, hz = k.TailHertz * lerp(1.15f, 0.75f, far), soft = lerp(0.5f, 0.34f, far);
                float wag = sin(s.WagClock - j * 0.75f) * p.Wag * lerp(0.35f, 0.85f, far);
                float swing = -0.09f * p.TurnRate * (j + 1f) + 0.13f * sway * far + shake * 0.9f * (far - 0.3f);
                float slow = calm * 0.14f * far * (sin(s.Clock * 0.8f - j * 0.9f) + 0.5f * sin(s.Clock * 0.37f + 1.7f));
                float3 along = j + 1 < count ? bones[Tail + j + 1].Rest - bones[Tail + j].Rest : k.TailTip * b.Size;
                // A long tail lies down flat when its owner does, and wraps round to the side the body curls to.
                float around = longTail ? -rest * 0.3f * (j + 1f) - curl * 0.55f * (j + 1f) : 0f;
                float raise = p.Tail * lerp(0.75f, 0.4f, far) + (longTail ? 0.28f * s.Run * s.Moving : 0f);
                if (longTail) raise = lerp(raise, -atan2(along.y, -along.z) + 0.25f * p.Wag, rest);
                float before = j == 0 ? 0f : turn[j - 1].Value;
                lift[j].Follow(raise - clamp(p.Rise * 0.06f, -0.4f, 0.4f), hz, soft + 0.15f, dt);
                turn[j].Follow(wag + swing + slow + around + (before - around) * 0.25f, hz, soft, dt);

                float up = clamp(lift[j].Value, -2.8f, 1.5f), aside = clamp(turn[j].Value, -2.4f, 2.4f);
                quat carried = slerp(quat.identity, hipsTurn, 0.55f * (1f - 0.7f * rest));
                quat q = mul(carried, mul(quat.RotateY(aside), quat.RotateX(up)));
                int n = Tail + j;
                bones[n].Turn = q;
                Skeleton.Place(bones, n);

                // Lay the tail on the ground instead of through it.
                float3 v = rotate(q, along);
                float size = length(v), low = floor - bones[n].At.y;
                if (v.y < low && size > 1e-4f)
                {
                    float y = clamp(low, -0.98f * size, 0.98f * size);
                    float2 h = normalizesafe(v.xz, float2(0f, -1f)) * sqrt(size * size - y * y);
                    bones[n].Turn = mul(LifeMath.Between(v / size, normalize(float3(h.x, y, h.y))), q);
                }
            }
        }
    }
}
