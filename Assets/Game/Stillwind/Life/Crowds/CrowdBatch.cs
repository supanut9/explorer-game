using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using static Unity.Mathematics.math;

namespace Stillwind
{
    /// <summary>One animal of a crowd as the shader reads it. Keep in step with SwCritter.shader.</summary>
    public struct Critter
    {
        public float3 At;
        public float Scale;
        public quaternion Turn;
        /// <summary>x phase 0..1, y strength, z own number 0..1, w wing angle or bend of the body.</summary>
        public float4 Anim;
        public const int Bytes = 48;
    }

    /// <summary>What the camera can see, small enough to hand to a job.</summary>
    public struct Sight
    {
        public float3 Eye, Forward;
        public float Cos;

        public static Sight Now()
        {
            var s = new Sight { Eye = Senses.Eye, Forward = Senses.EyeForward, Cos = 0.35f };
            var cam = Cam.Rig != null && Cam.Rig.Camera != null ? Cam.Rig.Camera : Camera.main;
            if (cam != null && !cam.orthographic)
            {
                float t = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                s.Cos = 1f / Mathf.Sqrt(1f + t * t * (1f + cam.aspect * cam.aspect));
            }
            return s;
        }

        public bool Sees(float3 at, float size, float range, out float distance)
        {
            float3 to = at - Eye;
            distance = length(to);
            return distance < range && (distance < size * 3f || dot(to, Forward) > Cos * distance - size * 1.5f);
        }
    }

    /// <summary>The list of visible animals a job writes: near ones from the front, far ones from the back.</summary>
    public struct Shown
    {
        [NativeDisableParallelForRestriction] public NativeArray<Critter> List;
        [NativeDisableParallelForRestriction] public NativeArray<int> Count;    // near, far

        public void Clear() { Count[0] = 0; Count[1] = 0; }

        public void Add(in Critter c, bool far)
        {
            if (Count[0] + Count[1] >= List.Length) return;
            if (far) { int n = Count[1] + 1; Count[1] = n; List[List.Length - n] = c; }
            else { int n = Count[0]; Count[0] = n + 1; List[n] = c; }
        }
    }

    public enum CritterKind { Fish, Butterfly, Bird, Manta }

    /// <summary>Draws all animals of one kind in one call, or two when there is a simple mesh for the distance.</summary>
    public sealed class CrowdBatch : IDisposable
    {
        static readonly int s_Critters = Shader.PropertyToID("_Critters"), s_First = Shader.PropertyToID("_First"), s_Size = Shader.PropertyToID("_Size"),
            s_Kind = Shader.PropertyToID("_Kind"), s_Cull = Shader.PropertyToID("_Cull"), s_Through = Shader.PropertyToID("_Through"), s_Wet = Shader.PropertyToID("_Wet");
        static readonly int[] s_Palette = { Shader.PropertyToID("_PaletteA"), Shader.PropertyToID("_PaletteB"), Shader.PropertyToID("_PaletteC"), Shader.PropertyToID("_PaletteD") };

        readonly Mesh _near, _far;
        readonly Material _material;
        readonly GraphicsBuffer _buffer;
        readonly MaterialPropertyBlock _nearProps = new MaterialPropertyBlock(), _farProps = new MaterialPropertyBlock();
        NativeArray<Critter> _list;
        NativeArray<int> _count;

        public bool Ready { get; }
        public Shown Shown => new Shown { List = _list, Count = _count };
        /// <summary>Half the size of the model in metres.</summary>
        public Vector3 Half { get; }
        /// <summary>How many were drawn last, and how many of them were near.</summary>
        public int Drawn { get; private set; }
        public int Near { get; private set; }

        /// <param name="own">Name of the material slot that takes the colour of the single animal.</param>
        public CrowdBatch(string model, CritterKind kind, int capacity, string own, bool simple)
        {
            var prefab = Bank.Model(model);
            var shader = Bank.Shader("Stillwind/Critter");
            if (prefab == null || shader == null || capacity <= 0) return;
            _near = CrowdMesh.Merge(prefab, own);
            if (_near == null) return;
            if (simple) _far = CrowdMesh.Simplify(_near, 15);
            Half = _near.bounds.extents;
            _material = new Material(shader) { name = "crowd_" + model, hideFlags = HideFlags.HideAndDontSave };
            _material.SetFloat(s_Kind, (float)kind);
            _material.SetVector(s_Size, new Vector4(Mathf.Max(Half.x, 1e-3f), Mathf.Max(Half.y, 1e-3f), Mathf.Max(Half.z, 1e-3f), 0f));
            _material.SetFloat(s_Cull, kind == CritterKind.Fish || kind == CritterKind.Manta ? (float)CullMode.Back : (float)CullMode.Off);
            _material.SetFloat(s_Through, kind == CritterKind.Butterfly ? 0.55f : 0f);
            _material.SetFloat(s_Wet, kind == CritterKind.Fish || kind == CritterKind.Manta ? 1f : 0f);
            _list = new NativeArray<Critter>(capacity, Allocator.Persistent);
            _count = new NativeArray<int>(2, Allocator.Persistent);
            _buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, Critter.Bytes);
            _nearProps.SetBuffer(s_Critters, _buffer); _nearProps.SetFloat(s_First, 0f);
            _farProps.SetBuffer(s_Critters, _buffer);
            Ready = true;
        }

        public void Colours(Color a, Color b, Color c, Color d)
        {
            if (!Ready) return;
            _material.SetColor(s_Palette[0], a); _material.SetColor(s_Palette[1], b); _material.SetColor(s_Palette[2], c); _material.SetColor(s_Palette[3], d);
        }

        /// <summary>Call after the job that filled Shown has finished.</summary>
        public void Draw(ShadowCastingMode shadows = ShadowCastingMode.Off)
        {
            Drawn = Near = 0;
            if (!Ready) return;
            int near = _count[0], far = _count[1], first = _list.Length - far;
            Drawn = near + far; Near = near;
            if (Drawn == 0) return;
            if (near > 0) _buffer.SetData(_list, 0, 0, near);
            if (far > 0) _buffer.SetData(_list, first, first, far);
            var p = new RenderParams(_material)
            {
                worldBounds = new Bounds(Senses.Eye, Vector3.one * 900f), shadowCastingMode = shadows, receiveShadows = true,
                lightProbeUsage = LightProbeUsage.Off, motionVectorMode = MotionVectorGenerationMode.Camera, matProps = _nearProps
            };
            if (near > 0) Graphics.RenderMeshPrimitives(p, _near, 0, near);
            if (far == 0) return;
            _farProps.SetFloat(s_First, first);
            p.matProps = _farProps;
            Graphics.RenderMeshPrimitives(p, _far != null ? _far : _near, 0, far);
        }

        public void Dispose()
        {
            _buffer?.Dispose();
            if (_list.IsCreated) _list.Dispose();
            if (_count.IsCreated) _count.Dispose();
            if (_material != null) UnityEngine.Object.Destroy(_material);
            if (_near != null) UnityEngine.Object.Destroy(_near);
            if (_far != null) UnityEngine.Object.Destroy(_far);
        }
    }

    /// <summary>Prepares meshes for the crowds: all material slots in one piece with their colours in the vertices, and a
    /// coarse copy for the distance.</summary>
    public static class CrowdMesh
    {
        static readonly int s_Tint = Shader.PropertyToID("_Tint"), s_Base = Shader.PropertyToID("_BaseColor");

        public static Mesh Merge(GameObject prefab, string own)
        {
            var filter = prefab.GetComponentInChildren<MeshFilter>(true);
            var renderer = filter != null ? filter.GetComponent<Renderer>() : null;
            var source = filter != null ? filter.sharedMesh : null;
            if (source == null || !source.isReadable) { Debug.LogWarning($"The mesh of '{prefab.name}' cannot be read, so its crowd stays away."); return null; }
            // The importer may keep a turn or a scale on the object. The vertices should end up in the model's own axes.
            Matrix4x4 to = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var positions = source.vertices;
            var normals = source.normals;
            var colors = source.colors;
            var materials = renderer != null ? renderer.sharedMaterials : Array.Empty<Material>();
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var slot = new List<Vector4>(); var index = new List<int>();
            var map = new Dictionary<int, int>();
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var m = s < materials.Length ? materials[s] : null;
                Color tint = m == null ? Color.white : m.HasProperty(s_Tint) ? m.GetColor(s_Tint) : m.HasProperty(s_Base) ? m.GetColor(s_Base) : Color.white;
                if (linear) tint = tint.linear;
                var look = new Vector4(tint.r, tint.g, tint.b, m != null && m.name.StartsWith(own, StringComparison.Ordinal) ? 1f : 0f);
                map.Clear();
                foreach (int i in source.GetTriangles(s))
                {
                    if (!map.TryGetValue(i, out int k))
                    {
                        k = p.Count;
                        map[i] = k;
                        p.Add(to.MultiplyPoint3x4(positions[i]));
                        n.Add(i < normals.Length ? to.MultiplyVector(normals[i]).normalized : Vector3.up);
                        c.Add(i < colors.Length ? colors[i] : new Color(1f, 0.5f, 0f, 0f));
                        slot.Add(look);
                    }
                    index.Add(k);
                }
            }
            return Build(prefab.name + "_crowd", p, n, c, slot, index);
        }

        /// <summary>Puts neighbouring vertices together on a grid with so many cells along the longest side.</summary>
        public static Mesh Simplify(Mesh source, int cells)
        {
            var b = source.bounds;
            float cell = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) / cells;
            var positions = source.vertices; var normals = source.normals; var colors = source.colors;
            var slots = new List<Vector4>(); source.GetUVs(0, slots);
            var triangles = source.triangles;
            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var slot = new List<Vector4>(); var count = new List<int>(); var index = new List<int>();
            var map = new Dictionary<Vector3Int, int>();
            var to = new int[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 g = (positions[i] - b.min) / cell;
                // The two sides of thin fins and wings must not melt into one.
                var key = new Vector3Int((int)g.x * 2 + (normals[i].x > 0f ? 1 : 0), (int)g.y * 2 + (normals[i].y > 0f ? 1 : 0), (int)g.z);
                if (!map.TryGetValue(key, out int k))
                {
                    k = p.Count; map[key] = k;
                    p.Add(Vector3.zero); n.Add(Vector3.zero); c.Add(Color.clear); slot.Add(Vector4.zero); count.Add(0);
                }
                to[i] = k;
                p[k] += positions[i]; n[k] += normals[i]; c[k] += colors[i]; slot[k] += slots[i]; count[k]++;
            }
            for (int k = 0; k < p.Count; k++) { float f = 1f / count[k]; p[k] *= f; n[k] = n[k].normalized; c[k] *= f; slot[k] *= f; }
            var seen = new HashSet<Vector3Int>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int x = to[triangles[t]], y = to[triangles[t + 1]], z = to[triangles[t + 2]];
                if (x == y || y == z || z == x) continue;
                // The same triangle again, in whatever order: once is enough.
                while (x > y || x > z) { int w = x; x = y; y = z; z = w; }
                if (!seen.Add(new Vector3Int(x, y, z))) continue;
                index.Add(x); index.Add(y); index.Add(z);
            }
            return Build(source.name + "_far", p, n, c, slot, index);
        }

        static Mesh Build(string name, List<Vector3> p, List<Vector3> n, List<Color> c, List<Vector4> slot, List<int> index)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (p.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(p); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetUVs(0, slot); mesh.SetTriangles(index, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
