using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Cloth does not float over a hollow and does not sink into a bump. Every point of a picnic blanket or a tent goes up or down by as much as the land does there.
    /// The thing itself stands upright, at the height of the land under its middle (tools/world/dress_island.py, DRAPED).</summary>
    [DefaultExecutionOrder(-200)] // before anybody looks where one can sit on it
    [DisallowMultipleComponent]
    public sealed class Draped : MonoBehaviour
    {
        readonly List<Mesh> made = new List<Mesh>();

        void Start()
        {
            if (!Island.Ready) return;
            foreach (var f in GetComponentsInChildren<MeshFilter>())
            {
                Mesh flat = f.sharedMesh;
                if (flat == null || f.name.StartsWith("col_")) continue;
                Mesh laid = Instantiate(flat); // with everything it has, its simpler shapes for the distance too
                laid.name = flat.name + ", laid out";
                Matrix4x4 to = f.transform.localToWorldMatrix, back = f.transform.worldToLocalMatrix;
                Vector3[] at = laid.vertices;
                for (int i = 0; i < at.Length; i++)
                {
                    Vector3 p = to.MultiplyPoint3x4(at[i]);
                    p.y += Rise(transform, p);
                    at[i] = back.MultiplyPoint3x4(p);
                }
                laid.vertices = at;
                laid.RecalculateBounds();
                f.sharedMesh = laid;
                if (f.TryGetComponent<MeshCollider>(out var solid) && solid.sharedMesh == flat) solid.sharedMesh = laid;
                made.Add(laid);
            }
        }

        /// <summary>How much higher than under the middle of a thing the land is at a place.</summary>
        public static float Rise(Transform thing, Vector3 at) => Island.Ready ? Island.Height(at.x, at.z) - thing.position.y : 0f;

        void OnDestroy()
        {
            foreach (var m in made) if (m != null) Destroy(m);
        }
    }
}
