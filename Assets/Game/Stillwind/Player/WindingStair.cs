using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A stair or a gallery that winds around a tower. Whoever owns the tower says where it is; while somebody climbs it the camera turns
    /// along with them, so the tower never comes between the eye and the climber.</summary>
    public sealed class WindingStair
    {
        static readonly List<WindingStair> s_All = new List<WindingStair>();

        /// <summary>The middle of the tower, at the foot of the stair.</summary>
        public Vector3 Foot;
        /// <summary>The ring in which one climbs, from the wall to the rail, and how high it goes.</summary>
        public float Inner, Outer, Height;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_All.Clear();

        public static WindingStair Add(Vector3 foot, float inner, float outer, float height)
        {
            var s = new WindingStair { Foot = foot, Inner = inner, Outer = outer, Height = height };
            s_All.Add(s);
            return s;
        }

        public static void Remove(WindingStair s) => s_All.Remove(s);

        /// <summary>The stair these feet are on, or null.</summary>
        public static WindingStair At(Vector3 feet)
        {
            foreach (var s in s_All)
            {
                float up = feet.y - s.Foot.y, x = feet.x - s.Foot.x, z = feet.z - s.Foot.z, far = x * x + z * z;
                if (up > 0.7f && up < s.Height && far > s.Inner * s.Inner && far < s.Outer * s.Outer) return s;
            }
            return null;
        }

        /// <summary>Whoever pushes straight against the tower wants to climb it, so they go round it instead, uphill. Any other way stays as it is.</summary>
        public Vector3 Round(Vector3 feet, Vector3 way)
        {
            Vector3 out_ = RigMath.Flat(feet - Foot).normalized, side = Vector3.Cross(Vector3.up, out_);
            float push = way.magnitude, along = Vector3.Dot(way, side);
            if (-Vector3.Dot(way, out_) < 0.7f * push) return way;
            float rise = Step(feet + side * 0.7f) - Step(feet - side * 0.7f);
            if (Mathf.Abs(rise) < 0.12f) return way; // the gallery is level: up there one may well want to get to the wall
            return side * (push * Mathf.Sign(Mathf.Abs(along) > 0.5f * push ? along : rise));
        }

        static float Step(Vector3 p) => Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 2.4f, 1, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y;
    }
}
