using Unity.Mathematics;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;

namespace Stillwind
{
    /// <summary>A number that follows a target like a weight on a spring. Stable at any frame rate, so far animals may use long steps.</summary>
    public struct Spring
    {
        public float Value, Speed;

        /// <param name="hertz">How quickly it answers.</param>
        /// <param name="damping">1 settles without overshoot, less than 1 bounces.</param>
        public void Follow(float target, float hertz, float damping, float dt)
        {
            float w = 2f * PI * hertz, pull = dt * w * w, f = 1f + 2f * dt * damping * w, inv = 1f / (f + dt * pull);
            float value = (f * Value + dt * Speed + dt * pull * target) * inv;
            Speed = (Speed + pull * (target - Value)) * inv;
            Value = value;
        }
    }

    /// <summary>Small helpers shared by every rig. Plain maths, safe inside Burst jobs.</summary>
    public static class LifeMath
    {
        /// <summary>Share of the way to a target covered in this step when closing in at a steady rate per second. RigMath.Ease does the same from the seconds that half of the way takes.</summary>
        public static float Share(float rate, float dt) => 1f - exp(-rate * dt);

        public static float Wrap(float radians) => radians - 2f * PI * round(radians / (2f * PI));

        /// <summary>0 at a, 1 at b, soft at both ends.</summary>
        public static float Soft(float a, float b, float x) => smoothstep(a, b, x);

        /// <summary>A curve through three values at 0, 0.5 and 1.</summary>
        public static float Three(float a, float b, float c, float t)
        {
            float u = 1f - t;
            return a * u * (1f - 2f * t) + b * 4f * u * t + c * t * (2f * t - 1f);
        }

        /// <summary>Shortest turn from one unit direction to another.</summary>
        public static quat Between(float3 from, float3 to)
        {
            float d = dot(from, to);
            if (d < -0.9999f)
            {
                float3 side = normalizesafe(cross(abs(from.y) < 0.9f ? up() : right(), from), right());
                return quat.AxisAngle(side, PI);
            }
            return normalize(quaternion(float4(cross(from, to), 1f + d)));
        }

        /// <summary>Turn that carries the frame (along, side) onto the frame (newAlong, newSide).</summary>
        public static quat Carry(float3 along, float3 side, float3 newAlong, float3 newSide)
            => mul(quat.LookRotationSafe(newAlong, newSide), conjugate(quat.LookRotationSafe(along, side)));

        /// <summary>Where the middle joint of a two-part limb goes when its ends are at a and c. The limb bends toward pole.</summary>
        public static float3 Bend(float3 a, ref float3 c, float upper, float lower, float3 pole)
        {
            float3 line = c - a;
            float reach = length(line), longest = (upper + lower) * 0.9995f, shortest = abs(upper - lower) + 0.02f * (upper + lower);
            float3 dir = reach > 1e-5f ? line / reach : float3(0f, -1f, 0f);
            float len = clamp(reach, shortest, longest);
            c = a + dir * len;
            float along = (upper * upper - lower * lower + len * len) / (2f * len);
            float off = sqrt(max(upper * upper - along * along, 0f));
            float3 n = pole - dir * dot(pole, dir);
            n = normalizesafe(n, normalizesafe(cross(dir, right()), forward()));
            return a + dir * along + n * off;
        }
    }

    /// <summary>The island's ground for use inside jobs: same numbers as Island.Height, without managed memory.</summary>
    public unsafe struct GroundMap
    {
        [Unity.Collections.LowLevel.Unsafe.NativeDisableUnsafePtrRestriction] public ushort* Heights;
        public float Half, ToTexel, Range, Base, LakeLevel;

        public float Height(float x, float z)
        {
            if (Heights == null) return 0f;
            const int res = IslandData.Res;
            float gx = clamp((x + Half) * ToTexel, 0f, res - 1.001f), gz = clamp((z + Half) * ToTexel, 0f, res - 1.001f);
            int ix = (int)gx, iz = (int)gz;
            float u = gx - ix, v = gz - iz;
            ushort* h = Heights + iz * res + ix;
            return lerp(lerp(h[0], h[1], u), lerp(h[res], h[res + 1], u), v) * Range + Base;
        }
    }
}
