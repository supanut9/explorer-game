using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The stones that hang in the sky carry a real meadow, the same that grows on the whale's back. Whoever glides up there has earned one.</summary>
    public sealed class SkyRocks : MonoBehaviour
    {
        struct Rock { public Transform At; public SkyWhaleMeadow Grass; }
        readonly List<Rock> rocks = new List<Rock>();

        void Start()
        {
            foreach (MeshFilter f in GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null || !f.sharedMesh.name.StartsWith("floating_rock") || !f.sharedMesh.isReadable || !f.TryGetComponent(out MeshRenderer skin)) continue;
                Mesh shape = f.sharedMesh;
                Material[] looks = skin.sharedMaterials;
                Transform at = f.transform;
                Vector3[] v = shape.vertices;
                // measured upright and in metres, however the model was turned and scaled on its way here
                Transform axes = new GameObject("Meadow in the sky").transform;
                axes.SetParent(transform, false);
                axes.SetPositionAndRotation(at.position, Quaternion.identity);
                for (int i = 0; i < v.Length; i++) v[i] = at.TransformPoint(v[i]) - at.position;
                float[] inside = SkyWhaleBody.Inside(shape, looks, v);
                var grass = new SkyWhaleMeadow();
                for (int s = 0; s < shape.subMeshCount && s < looks.Length; s++)
                {
                    if (looks[s] == null || !looks[s].name.Contains("moss")) continue;
                    int[] t = shape.GetTriangles(s);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                        if (Vector3.Cross(b - a, c - a).normalized.y < 0.1f) continue;
                        // on so small a stone the grass may reach the very edge and hang over it
                        grass.Sow(axes, a, b, c, new Vector3(inside[t[i]], inside[t[i + 1]], inside[t[i + 2]]) + Vector3.one * 0.9f);
                    }
                }
                grass.Grow(axes);
                rocks.Add(new Rock { At = at, Grass = grass });
            }
        }

        void LateUpdate()
        {
            foreach (Rock r in rocks) r.Grass.Tick(r.At.position, true, Wind.At(r.At.position) * 5f);
        }

        void OnDestroy()
        {
            foreach (Rock r in rocks) r.Grass.Dispose();
            rocks.Clear();
        }
    }
}
