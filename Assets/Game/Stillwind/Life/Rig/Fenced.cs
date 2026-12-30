using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Stillwind
{
    /// <summary>Native memory with a fence behind it. The solvers write through bare pointers, and whoever writes past the end of a piece would
    /// spoil something that belongs to somebody else. The fence makes that visible: a test asks for it after a while of playing.</summary>
    public static unsafe class Fenced
    {
        const int Fence = 64;
        const byte Mark = 0xA5;
        static readonly Dictionary<long, (long size, string name)> s_All = new Dictionary<long, (long, string)>();

        /// <summary>Cleared memory of this size.</summary>
        public static void* New(long size, string name)
        {
            byte* p = (byte*)UnsafeUtility.Malloc(size + 2 * Fence, 64, Allocator.Persistent);
            UnsafeUtility.MemSet(p, Mark, size + 2 * Fence);
            UnsafeUtility.MemClear(p + Fence, size);
            s_All[(long)(p + Fence)] = (size, name);
            return p + Fence;
        }

        public static void Free(void* p)
        {
            if (p == null) return;
            s_All.Remove((long)p);
            UnsafeUtility.Free((byte*)p - Fence, Allocator.Persistent);
        }

        /// <summary>The names of all pieces somebody wrote past the end of (or before the beginning). Empty when all is well.</summary>
        public static string Broken(out int pieces)
        {
            string bad = "";
            pieces = s_All.Count;
            foreach (var kv in s_All)
            {
                byte* p = (byte*)kv.Key;
                for (int i = 0; i < Fence; i++)
                    if (p[-1 - i] != Mark || p[kv.Value.size + i] != Mark) { bad += (bad.Length > 0 ? ", " : "") + kv.Value.name + (p[-1 - i] != Mark ? " before the beginning" : $" {i} bytes past the end"); break; }
            }
            return bad;
        }
    }
}
