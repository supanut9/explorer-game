using Unity.Mathematics;

namespace Stillwind
{
    /// <summary>What an animal wants its four-legged body to do right now. Every value is a wish: the solver eases into it.</summary>
    public struct QuadPose
    {
        // Where the body is. The root only ever turns around the vertical axis.
        public float3 Position;
        public float Yaw, Scale, Dt;
        /// <summary>World metres per second, and radians per second around the vertical axis.</summary>
        public float3 Velocity;
        public float TurnRate;
        /// <summary>Progress of a jump from 0 to 1, below 0 while on the ground, and the vertical speed in it.</summary>
        public float Leap, Rise;
        /// <summary>1 when standing on something that is not the island's own ground.</summary>
        public float Flat;

        // Postures, 0..1.
        public float Sit, Lie, Curl, Bow, Rear, Crouch, Graze, Paw, Scratch, Swim;

        // Attention.
        public float3 Look;
        public float LookWeight;
        /// <summary>-1 carries the head low, 1 stretches it up high.</summary>
        public float HeadLift;
        /// <summary>Tips the head sideways, radians.</summary>
        public float HeadTilt;

        // Feelings.
        /// <summary>1 pricked toward what it looks at, 0 relaxed, -1 laid back.</summary>
        public float Ears;
        /// <summary>-1 tucked under, 0 as the species carries it, 1 raised.</summary>
        public float Tail;
        /// <summary>Strength 0..1 and speed in hertz of a wagging tail.</summary>
        public float Wag, WagRate;
        /// <summary>0 calm, 1 out of breath.</summary>
        public float Panting;
        /// <summary>Leans the whole body sideways, radians, positive to its left.</summary>
        public float Lean;
    }

    /// <summary>One foot. Planted feet stay where they are in the world, the others are on their way to the next step.</summary>
    public struct QuadFoot
    {
        public float3 At, From;
        public float Yaw, Phase, Step, StepTime;
        public byte Lifted, Timed;
        public float Pitch, Hang;
    }

    /// <summary>Everything the solver remembers between two steps.</summary>
    public struct QuadState
    {
        public QuadFoot Foot0, Foot1, Foot2, Foot3;
        public float Phase, Clock, BreathClock, SinceStep, Restless;
        public float Trot, Run, Moving;
        public float ShakeLeft, ShakeRate, ShakePower, ScratchClock;
        public Spring Front, Rear, Roll, SagFront, SagRear, Bend, Pitch;
        public Spring Sit, Lie, Curl, Bow, Up, Crouch, Graze, Paw, Scratch, Swim, Air;
        public Spring LookYaw, LookPitch, HeadLift, Tilt, Lean;
        public Spring EarL, EarR, TurnL, TurnR, DropL, DropR;
        public Spring TailUp0, TailUp1, TailUp2, TailUp3, TailSide0, TailSide1, TailSide2, TailSide3;
        public float WagClock, LastYaw, LastLookYaw, LastRise, WasLeap;
        public byte Awake;
    }

    /// <summary>Rest pose measurements, taken once from the bones.</summary>
    public struct QuadBody
    {
        public int Tails;
        public float Size;              // model size relative to the species table
        public float Hip, FrontZ, RearZ, Span, Leg, FrontY, RearY;
        public float3 Back, Waist, Neck;    // hips to spine, spine to chest, neck to head
        public float NeckLength;
        public QuadLeg Leg0, Leg1, Leg2, Leg3;
    }

    public struct QuadLeg
    {
        public float3 Top, Mid, End, Toe;   // joints and ground contact at rest
        public float Upper, Lower;
        public float3 UpperDir, LowerDir;
        public float Lift;                  // moment in the stride when this foot leaves the ground
    }
}
