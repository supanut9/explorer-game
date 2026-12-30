using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;
using quat = Unity.Mathematics.quaternion;

namespace Stillwind
{
    /// <summary>One animated bone in native memory. A solver writes Turn and Shift in the model's own axes,
    /// Finish turns them into the local pose the engine wants. How the model file oriented its bones does not matter.</summary>
    public struct Bone
    {
        public float3 Rest;             // position at rest, relative to the model root
        public int Above;               // nearest animated bone further up, -1 for none
        public quat Pre, Post;    // constants that turn a model-space turn into a local rotation
        public float3 RestLocal;
        public float ParentScale;
        public quat Turn;         // rotation away from the rest pose, model axes
        public float3 Shift;            // extra displacement, model axes
        public float3 At;               // resulting position, relative to the model root
        public quat LocalRotation;
        public float3 LocalPosition;
    }

    /// <summary>Finds the bones of a spawned model by name, remembers the rest pose and writes solved poses back.</summary>
    public sealed unsafe class Skeleton : IDisposable
    {
        public readonly Transform Root;
        public readonly int Count;
        public Bone* Bones { get; private set; }
        /// <summary>Box around the resting model, relative to its root.</summary>
        public readonly Bounds Box;
        public readonly SkinnedMeshRenderer Skin;
        readonly Transform[] _bones;
        readonly bool[] _moves;

        /// <param name="names">Bone names in solver order. Bones the model does not have are left out quietly.</param>
        /// <param name="moves">Tells which bones may also change position. The rest only turn.</param>
        public Skeleton(Transform root, string[] names, Func<int, bool> moves)
        {
            Root = root;
            Count = names.Length;
            _bones = new Transform[Count];
            _moves = new bool[Count];
            Bones = (Bone*)Fenced.New(sizeof(Bone) * Count, "the bones of " + root.name);
            Skin = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Box = Measure();

            for (int i = 0; i < Count; i++) _bones[i] = Find(root, names[i]);
            Quaternion toModel = Quaternion.Inverse(root.rotation);
            for (int i = 0; i < Count; i++)
            {
                var t = _bones[i];
                _moves[i] = moves(i);
                var b = new Bone { Above = -1, Pre = quat.identity, Post = quat.identity, Turn = quat.identity, LocalRotation = quat.identity, ParentScale = 1f };
                if (t != null)
                {
                    var parent = t.parent;
                    b.Rest = root.InverseTransformPoint(t.position);
                    b.Pre = Quaternion.Inverse(toModel * parent.rotation);
                    b.Post = toModel * t.rotation;
                    b.RestLocal = t.localPosition;
                    b.ParentScale = Mathf.Max(parent.lossyScale.x / root.lossyScale.x, 1e-4f);
                    b.Above = IndexAbove(t);
                }
                b.At = b.Rest;
                Bones[i] = b;
            }
        }

        public bool Has(int i) => _bones[i] != null;
        public Transform this[int i] => _bones[i];
        public float3 Rest(int i) => Bones[i].Rest;

        int IndexAbove(Transform t)
        {
            for (t = t.parent; t != null && t != Root; t = t.parent)
            {
                int i = Array.IndexOf(_bones, t);
                if (i >= 0) return i;
            }
            return -1;
        }

        // The mesh object may carry the same name as a bone, so anything that draws is skipped.
        static Transform Find(Transform t, string name)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (c.name == name && c.GetComponent<Renderer>() == null) return c;
                var deeper = Find(c, name);
                if (deeper != null) return deeper;
            }
            return null;
        }

        Bounds Measure()
        {
            var box = new Bounds(new Vector3(0f, 0.5f, 0f), Vector3.one);
            if (Skin == null || Skin.sharedMesh == null) return box;
            Bounds m = Skin.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1));
                Vector3 p = Root.InverseTransformPoint(Skin.transform.TransformPoint(corner));
                if (i == 0) box = new Bounds(p, Vector3.zero); else box.Encapsulate(p);
            }
            return box;
        }

        /// <summary>Works out positions from the bones above. Call in order from the hips outward.</summary>
        public static void Place(Bone* b, int i)
        {
            int up = b[i].Above;
            b[i].At = (up < 0 ? b[i].Rest : b[up].At + rotate(b[up].Turn, b[i].Rest - b[up].Rest)) + b[i].Shift;
        }

        /// <summary>Last step of every solver: from model space to local poses.</summary>
        public static void Finish(Bone* b, int count)
        {
            for (int i = 0; i < count; i++)
            {
                quat above = b[i].Above < 0 ? quat.identity : b[b[i].Above].Turn;
                quat intoParent = mul(b[i].Pre, conjugate(above));
                b[i].LocalRotation = normalize(mul(mul(intoParent, b[i].Turn), b[i].Post));
                b[i].LocalPosition = b[i].RestLocal + rotate(intoParent, b[i].Shift) / b[i].ParentScale;
            }
        }

        /// <summary>Hands the solved pose to the engine.</summary>
        public void Write()
        {
            for (int i = 0; i < Count; i++)
            {
                var t = _bones[i];
                if (t is null) continue;
                if (_moves[i]) t.SetLocalPositionAndRotation(Bones[i].LocalPosition, Bones[i].LocalRotation);
                else t.localRotation = Bones[i].LocalRotation;
            }
        }

        public void Dispose()
        {
            Fenced.Free(Bones);
            Bones = null;
        }
    }
}
