using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A quilt that lies over whoever is under it. Once a frame its own corners are laid over the body, for as long as somebody is there.</summary>
    sealed class Quilt
    {
        // From joint to joint, and how thick the body is there, in metres for somebody of the explorer's size.
        static readonly (string from, string to, float thick)[] s_Body =
        {
            ("chest", "hips", 0.150f), ("hips", "hips", 0.160f), ("thigh_l", "shin_l", 0.080f), ("thigh_r", "shin_r", 0.080f),
            ("shin_l", "foot_l", 0.078f), ("shin_r", "foot_r", 0.078f), ("foot_l", "toe_l", 0.115f), ("foot_r", "toe_r", 0.115f),
        };
        const float Side = 0.40f, Fall = 0.85f; // half the width that lies on top of the mattress, and how steeply it falls away from a body

        readonly Transform part, bed;
        readonly Mesh mesh;
        readonly Vector3[] rest, now;
        readonly Transform[] from = new Transform[s_Body.Length], to = new Transform[s_Body.Length];
        readonly Vector3[] a = new Vector3[s_Body.Length], b = new Vector3[s_Body.Length];
        bool lifted, somebody;

        /// <summary>blanket: the model's own part. bed: where one lies, +Z toward the feet, on top of the mattress.</summary>
        public Quilt(Transform blanket, Transform bed)
        {
            this.bed = bed;
            var filter = blanket != null ? blanket.GetComponentInChildren<MeshFilter>(true) : null;
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return;
            part = filter.transform;
            mesh = Object.Instantiate(filter.sharedMesh);
            mesh.name = "Quilt";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.MarkDynamic();
            rest = mesh.vertices;
            now = new Vector3[rest.Length];
            var room = mesh.bounds;
            room.Expand(0.8f);
            mesh.bounds = room;
            filter.sharedMesh = mesh;
        }

        /// <summary>From now on it lies over them. Null: the bed is empty.</summary>
        public void Cover(IPlayer who)
        {
            somebody = false;
            if (mesh == null || who == null || who.Root == null) return;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in who.Root.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            for (int i = 0; i < s_Body.Length; i++)
                if (!bones.TryGetValue(s_Body[i].from, out from[i]) || !bones.TryGetValue(s_Body[i].to, out to[i])) return;
            somebody = true;
        }

        /// <summary>on: 0 flat on the bed, 1 close over the body. breath: -1..1.</summary>
        public void Lie(float on, float breath)
        {
            if (mesh == null) return;
            if (on <= 0.001f || !somebody)
            {
                if (!lifted) return;
                lifted = false;
                mesh.SetVertices(rest);
                mesh.RecalculateNormals();
                return;
            }
            lifted = true;
            for (int i = 0; i < a.Length; i++)
            {
                if (from[i] == null || to[i] == null) { somebody = false; return; }
                a[i] = bed.InverseTransformPoint(from[i].position);
                b[i] = bed.InverseTransformPoint(to[i].position);
            }
            Matrix4x4 there = bed.worldToLocalMatrix * part.localToWorldMatrix, back = there.inverse;
            for (int i = 0; i < rest.Length; i++)
            {
                Vector3 p = there.MultiplyPoint3x4(rest[i]);
                float top = Mathf.InverseLerp(Side + 0.09f, Side, Mathf.Abs(p.x)) * on; // what hangs down at the sides stays where it is
                if (top > 0f)
                {
                    float body = 0f;
                    for (int k = 0; k < a.Length; k++) body = Over(body, Height(k, p.x, p.z, k < 2 ? breath * 0.007f : 0f));
                    p.y = Mathf.Lerp(p.y, Over(p.y, body + 0.012f + 0.35f * Mathf.Max(p.y, 0f)), top);
                }
                now[i] = back.MultiplyPoint3x4(p);
            }
            mesh.SetVertices(now);
            mesh.RecalculateNormals();
        }

        // Round over the limb itself, then falling away evenly on both sides, as cloth does between a leg and the bed.
        float Height(int k, float x, float z, float more)
        {
            Vector2 p = new Vector2(x - a[k].x, z - a[k].z), way = new Vector2(b[k].x - a[k].x, b[k].z - a[k].z);
            float t = way.sqrMagnitude > 1e-5f ? Mathf.Clamp01(Vector2.Dot(p, way) / way.sqrMagnitude) : 0f, r = s_Body[k].thick + more;
            float far = (p - way * t).magnitude, y = Mathf.Lerp(a[k].y, b[k].y, t) + r, q = far / r;
            return q < 1f ? y - 0.35f * r * q * q : y - 0.35f * r - Fall * (far - r);
        }

        // The higher of two, without an edge where they meet.
        static float Over(float a, float b)
        {
            const float Soft = 0.035f;
            float t = Mathf.Clamp01(0.5f + 0.5f * (a - b) / Soft);
            return Mathf.Lerp(b, a, t) + Soft * t * (1f - t);
        }
    }
}
