using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Stillwind
{
    /// <summary>What sets one four-legged species apart: proportions the bones do not tell, and its manner of moving.
    /// Lengths are metres on a model whose hips are HipHeight above the ground, other sizes scale along.</summary>
    public struct QuadShape
    {
        public float HipHeight;
        /// <summary>How far ahead of the ankle bone the paw or hoof touches the ground.</summary>
        public float ToeFront, ToeBack;
        /// <summary>From the back bones down to the belly, and from the head bone down to the chin.</summary>
        public float Belly, Chin;
        /// <summary>From the head, ear and last tail bone to their tips.</summary>
        public float3 Muzzle, EarTip, TailTip;

        /// <summary>Top speeds of walk, trot and run in m/s.</summary>
        public float WalkTop, TrotTop, RunTop;
        /// <summary>Length of a full stride at those speeds, in leg lengths.</summary>
        public float WalkStride, TrotStride, RunStride;
        /// <summary>0 gallops foot after foot, 1 bounds with the pairs together.</summary>
        public float Bound;
        /// <summary>How high the feet come up, how much the body goes up and down, how far the back bends, how the hips swing.</summary>
        public float Lift, Bounce, Flex, Sway;

        /// <summary>How fast the head turns, in hertz.</summary>
        public float Quick;
        public float EarHertz, TailHertz;
        /// <summary>While eating off the ground: head pitch in radians, how much the neck may lengthen, how far the shoulders sink.</summary>
        public float GrazePitch, NeckReach, GrazeDip;
        /// <summary>Slope of the back when sitting, radians.</summary>
        public float SitAngle;
        /// <summary>1 lies with the forelegs stretched out like a dog, 0 folds them under like a deer.</summary>
        public float Paws;
        /// <summary>Breaths per second at rest.</summary>
        public float Breath;

        public static QuadShape Of(string species)
        {
            switch (species)
            {
                case "deer":
                case "stag":
                    return new QuadShape
                    {
                        HipHeight = 0.85f, ToeFront = 0.024f, ToeBack = 0.058f, Belly = 0.25f, Chin = 0.045f,
                        Muzzle = float3(0f, 0.02f, 0.31f), EarTip = float3(0.2f, 0.1f, -0.045f), TailTip = float3(0f, -0.085f, -0.035f),
                        WalkTop = 1.5f, TrotTop = 4.2f, RunTop = 9.5f, WalkStride = 1.75f, TrotStride = 3f, RunStride = 6f, Bound = 0.85f,
                        Lift = 0.2f, Bounce = 0.23f, Flex = 0.17f, Sway = 0.5f, Quick = 1.9f, EarHertz = 4f, TailHertz = 4f,
                        GrazePitch = 1.05f, NeckReach = 1.5f, GrazeDip = 0.1f, SitAngle = 0.6f, Paws = 0f, Breath = 0.3f
                    };
                case "fox":
                    return new QuadShape
                    {
                        HipHeight = 0.365f, ToeFront = 0.024f, ToeBack = 0.038f, Belly = 0.145f, Chin = 0.06f,
                        Muzzle = float3(0f, 0.028f, 0.253f), EarTip = float3(0.062f, 0.171f, -0.046f), TailTip = float3(0f, 0.375f, -0.122f),
                        WalkTop = 1.15f, TrotTop = 3.4f, RunTop = 8f, WalkStride = 1.9f, TrotStride = 3.4f, RunStride = 6.6f, Bound = 0.25f,
                        Lift = 0.24f, Bounce = 0.17f, Flex = 0.3f, Sway = 1f, Quick = 2.6f, EarHertz = 5f, TailHertz = 2.1f,
                        GrazePitch = 0.6f, NeckReach = 1.35f, GrazeDip = 0.34f, SitAngle = 0.86f, Paws = 1f, Breath = 0.45f
                    };
                case "dog":
                    return new QuadShape
                    {
                        HipHeight = 0.42f, ToeFront = 0.025f, ToeBack = 0.037f, Belly = 0.185f, Chin = 0.1f,
                        Muzzle = float3(0f, 0.018f, 0.255f), EarTip = float3(0.054f, -0.127f, 0.04f), TailTip = float3(0f, -0.008f, 0.179f),
                        WalkTop = 1.25f, TrotTop = 3.4f, RunTop = 7.5f, WalkStride = 1.85f, TrotStride = 3.1f, RunStride = 6f, Bound = 0.15f,
                        Lift = 0.26f, Bounce = 0.18f, Flex = 0.24f, Sway = 0.9f, Quick = 2.3f, EarHertz = 3f, TailHertz = 3f,
                        GrazePitch = 0.6f, NeckReach = 1.35f, GrazeDip = 0.34f, SitAngle = 0.82f, Paws = 1f, Breath = 0.5f
                    };
                case "cat":
                    return new QuadShape
                    {
                        HipHeight = 0.235f, ToeFront = 0.019f, ToeBack = 0.022f, Belly = 0.115f, Chin = 0.045f,
                        Muzzle = float3(0f, 0.015f, 0.142f), EarTip = float3(0.028f, 0.086f, -0.009f), TailTip = float3(0f, 0.071f, 0.106f),
                        WalkTop = 0.9f, TrotTop = 2.4f, RunTop = 6f, WalkStride = 2f, TrotStride = 3.4f, RunStride = 7f, Bound = 0.4f,
                        Lift = 0.2f, Bounce = 0.15f, Flex = 0.34f, Sway = 1.2f, Quick = 2.8f, EarHertz = 5.5f, TailHertz = 1.8f,
                        GrazePitch = 0.55f, NeckReach = 1.3f, GrazeDip = 0.34f, SitAngle = 0.92f, Paws = 1f, Breath = 0.45f
                    };
                case "rabbit":
                    return new QuadShape
                    {
                        HipHeight = 0.15f, ToeFront = 0.01f, ToeBack = 0.054f, Belly = 0.11f, Chin = 0.042f,
                        Muzzle = float3(0f, 0.013f, 0.099f), EarTip = float3(0.019f, 0.147f, -0.052f), TailTip = float3(0f, 0.034f, -0.056f),
                        WalkTop = 0.5f, TrotTop = 0.6f, RunTop = 6f, WalkStride = 1.6f, TrotStride = 2.6f, RunStride = 8f, Bound = 1f,
                        Lift = 0.3f, Bounce = 0.3f, Flex = 0.34f, Sway = 0.4f, Quick = 3.4f, EarHertz = 4.5f, TailHertz = 5f,
                        GrazePitch = 0.62f, NeckReach = 1.5f, GrazeDip = 0.34f, SitAngle = 0.35f, Paws = 1f, Breath = 1.1f
                    };
                default: // sheep
                    return new QuadShape
                    {
                        HipHeight = 0.5f, ToeFront = 0.008f, ToeBack = 0.024f, Belly = 0.215f, Chin = 0.075f,
                        Muzzle = float3(0f, -0.028f, 0.228f), EarTip = float3(0.132f, -0.039f, -0.012f), TailTip = float3(0f, 0.009f, -0.095f),
                        WalkTop = 1f, TrotTop = 2.9f, RunTop = 5.5f, WalkStride = 1.6f, TrotStride = 2.7f, RunStride = 4.8f, Bound = 0.55f,
                        Lift = 0.22f, Bounce = 0.2f, Flex = 0.1f, Sway = 0.7f, Quick = 1.4f, EarHertz = 3.6f, TailHertz = 4f,
                        GrazePitch = 1f, NeckReach = 2.7f, GrazeDip = 0.2f, SitAngle = 0.5f, Paws = 0f, Breath = 0.35f
                    };
            }
        }
    }
}
