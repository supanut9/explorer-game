using UnityEngine;

namespace Stillwind
{
    /// <summary>One moving piece of a model. Remembers how it rested relative to the model, so it can be turned about the model's
    /// own axes whatever way the file format twisted the child. A missing piece warns once and then simply does nothing.</summary>
    internal sealed class LandmarkPart
    {
        public readonly Transform Root, Self;
        /// <summary>Everything drawn below the pivot, in metres along the model's axes, measured from the pivot.</summary>
        public readonly Bounds Box;
        readonly Quaternion rest = Quaternion.identity;
        readonly Vector3 restAt;

        public bool Exists => Self != null;
        public Vector3 Pivot => Self != null ? Self.position : Root.position;
        /// <summary>The piece's own forward at rest, in the model's axes.</summary>
        public Vector3 RestForward => rest * Vector3.forward;

        public LandmarkPart(Transform root, string child, Object owner = null)
        {
            Root = root;
            Self = Bank.Child(root, child);
            if (Self == null) { Debug.LogWarning($"{root.name} has no part called '{child}', it will stay still.", owner != null ? owner : root); return; }
            var back = Quaternion.Inverse(root.rotation);
            rest = back * Self.rotation;
            restAt = root.InverseTransformPoint(Self.position);
            Box = Measure(Self, root.rotation, Self.position);
        }

        /// <summary>Turns the piece from its resting pose by a rotation given in the model's axes.</summary>
        public void Turn(Quaternion inModel) { if (Self != null) Self.rotation = Root.rotation * inModel * rest; }

        /// <summary>Moves the piece from its resting place, in metres along the model's axes.</summary>
        public void Slide(Vector3 inModel) { if (Self != null) Self.position = Root.TransformPoint(restAt) + Root.rotation * inModel; }

        /// <summary>Its colliders are going to move. Without a body the physics engine would sort the whole resting world again each time.
        /// solid false: nobody needs to bump into it.</summary>
        public LandmarkPart Moves(bool solid = true)
        {
            if (Self == null) return this;
            var shapes = Self.GetComponentsInChildren<Collider>(true);
            if (!solid) foreach (var c in shapes) c.enabled = false;
            else if (shapes.Length > 0 && Self.GetComponentInParent<Rigidbody>() == null)
            {
                var body = Self.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
            }
            return this;
        }

        /// <summary>World position of a point given in metres from the pivot along the model's axes, after a turn.</summary>
        public Vector3 Point(Vector3 fromPivot, Quaternion turn) => Pivot + Root.rotation * (turn * fromPivot);

        /// <summary>The point of the piece that lies furthest along a direction, in metres from the pivot along the model's axes. Only what
        /// is between two heights counts. False when the meshes cannot be read.</summary>
        public bool Furthest(Vector3 way, float low, float high, out Vector3 point)
        {
            point = Vector3.zero;
            float best = float.MinValue;
            if (Self == null) return false;
            var back = Quaternion.Inverse(Root.rotation);
            foreach (var f in Self.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.name.StartsWith("col_") || f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
                foreach (var v in f.sharedMesh.vertices)
                {
                    var p = back * (f.transform.TransformPoint(v) - Pivot);
                    float far = Vector3.Dot(p, way);
                    if (far <= best || p.y < low || p.y > high) continue;
                    best = far;
                    point = p;
                }
            }
            return best > float.MinValue;
        }

        /// <summary>Size of everything drawn below a transform, along the axes of a rotation, measured from a point.</summary>
        public static Bounds Measure(Transform t, Quaternion axes, Vector3 from)
        {
            var back = Quaternion.Inverse(axes);
            bool any = false;
            var box = new Bounds();
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("col_")) continue;
                Bounds b;
                if (r is SkinnedMeshRenderer skin) b = skin.localBounds;
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null) b = f.sharedMesh.bounds;
                else continue;
                var space = r is SkinnedMeshRenderer s && s.rootBone != null ? s.rootBone : r.transform;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, ((i & 4) >> 1) - 1));
                    var p = back * (space.TransformPoint(corner) - from);
                    if (any) box.Encapsulate(p); else { box = new Bounds(p, Vector3.zero); any = true; }
                }
            }
            return box;
        }

        /// <summary>The axis a round, flat thing turns about: the thinnest side of its box.</summary>
        public static Vector3 ThinAxis(Bounds b)
        {
            var s = b.size;
            return s.x <= s.y && s.x <= s.z ? Vector3.right : s.z <= s.y ? Vector3.forward : Vector3.up;
        }

        /// <summary>Models spawned by code arrive without colliders. Uses the invisible col_* shapes when the model has them, the visible mesh otherwise.</summary>
        public static void MakeSolid(GameObject model)
        {
            if (model == null || model.GetComponentInChildren<Collider>() != null) return;
            var filters = model.GetComponentsInChildren<MeshFilter>(true);
            bool shapes = false;
            foreach (var f in filters) shapes |= f.name.StartsWith("col_");
            foreach (var f in filters)
            {
                bool shape = f.name.StartsWith("col_");
                if (shape && f.TryGetComponent<MeshRenderer>(out var hidden)) hidden.enabled = false;
                if (shape != shapes || f.sharedMesh == null) continue;
                if (f.sharedMesh.isReadable) f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
                else
                {
                    var box = f.gameObject.AddComponent<BoxCollider>();
                    box.center = f.sharedMesh.bounds.center;
                    box.size = Vector3.Scale(f.sharedMesh.bounds.size, new Vector3(0.86f, 0.98f, 0.86f));
                }
            }
        }
    }
}
