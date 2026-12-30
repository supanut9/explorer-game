using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Lists that become one mesh.</summary>
    public sealed class MeshParts
    {
        public readonly List<Vector3> Vertices = new List<Vector3>(), Normals = new List<Vector3>();
        public readonly List<Vector4> Uv0 = new List<Vector4>(), Uv1 = new List<Vector4>();
        public readonly List<int> Indices = new List<int>();

        public int Add(Vector3 position, Vector3 normal, Vector4 uv0, Vector4 uv1)
        {
            Vertices.Add(position);
            Normals.Add(normal);
            Uv0.Add(uv0);
            Uv1.Add(uv1);
            return Vertices.Count - 1;
        }

        public void Triangle(int a, int b, int c) { Indices.Add(a); Indices.Add(b); Indices.Add(c); }
        /// <summary>a, b along one edge, c, d along the other: a-b-d-c clockwise as seen from outside.</summary>
        public void Quad(int a, int b, int c, int d) { Triangle(a, b, c); Triangle(c, b, d); }

        /// <summary>For meshes that stay where they are built. grow: how far waves may leave the resting shape.</summary>
        public Mesh ToMesh(string name, float grow)
        {
            var bounds = new Bounds(Vertices[0], Vector3.zero);
            foreach (Vector3 v in Vertices) bounds.Encapsulate(v);
            bounds.Expand(grow * 2f);
            return ToMesh(name, bounds);
        }

        /// <summary>For meshes that a shader moves around: the caller knows how far they get.</summary>
        public Mesh ToMesh(string name, Bounds bounds)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave, indexFormat = Vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uv0);
            mesh.SetUVs(1, Uv1);
            mesh.SetIndices(Indices, MeshTopology.Triangles, 0, false);
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }
    }

    /// <summary>Builds the meshes of all water. Everything that moves is done in the shaders.</summary>
    public static class WaterMeshes
    {
        /// <summary>A round net around the camera: hand-sized near you, past the horizon at the rim. uv0.x = metres between its vertices.</summary>
        public static MeshParts Sea()
        {
            var m = new MeshParts();
            int centre = m.Add(Vector3.zero, Vector3.up, new Vector4(0.4f, 0f, 0f, 0f), Vector4.zero);
            int before = -1, beforeCount = 0;
            float r = 0.8f;
            while (true)
            {
                int count = r < 3.2f ? 42 : r < 12f ? 84 : 168;
                float step = r < 70f ? Mathf.Max(0.36f, r * 0.034f) : r * Mathf.Min(0.034f + (r - 70f) * 0.00035f, 0.34f);
                float cell = Mathf.Max(step, 2f * Mathf.PI * r / count);
                int first = m.Vertices.Count;
                for (int i = 0; i < count; i++)
                {
                    float a = 2f * Mathf.PI * i / count;
                    m.Add(new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r), Vector3.up, new Vector4(cell, 0f, 0f, 0f), Vector4.zero);
                }
                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    if (before < 0) m.Triangle(centre, first + i, first + next);
                    else if (beforeCount == count) m.Quad(before + i, first + i, before + next, first + next);
                    else if ((i & 1) == 0)
                    {
                        int inner = before + i / 2, innerNext = before + (i / 2 + 1) % beforeCount;
                        m.Triangle(inner, first + i, first + i + 1);
                        m.Triangle(inner, first + i + 1, innerNext);
                        m.Triangle(innerNext, first + i + 1, first + (i + 2) % count);
                    }
                }
                before = first;
                beforeCount = count;
                if (r > 16000f) return m;
                r += step;
            }
        }

        /// <summary>Everything the lake covers, found by letting water spread from its middle. edge = the z where the dam holds it back.
        /// uv0.x = how strongly the open gate draws the water there.</summary>
        public static MeshParts Lake(IslandData data, Vector3 middle, Vector3 dam, float edge)
        {
            const float cell = 1.5f;
            const int nx = 106, nz = 92;
            float x0 = middle.x - nx * cell * 0.5f, z0 = middle.z - nz * cell * 0.5f;
            var wet = new bool[nx * nz];
            var open = new Stack<int>();
            int start = nz / 2 * nx + nx / 2;
            wet[start] = true;
            open.Push(start);
            while (open.Count > 0)
            {
                int k = open.Pop(), ix = k % nx, iz = k / nx;
                for (int d = 0; d < 4; d++)
                {
                    int jx = ix + (d == 0 ? 1 : d == 1 ? -1 : 0), jz = iz + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (jx < 1 || jz < 1 || jx >= nx - 1 || jz >= nz - 1 || wet[jz * nx + jx]) continue;
                    float x = x0 + (jx + 0.5f) * cell, z = z0 + (jz + 0.5f) * cell;
                    if (z + cell * 0.5f < edge || Island.Height(x, z) > data.lakeLevel) continue;
                    wet[jz * nx + jx] = true;
                    open.Push(jz * nx + jx);
                }
            }
            var m = new MeshParts();
            var index = new int[(nx + 1) * (nz + 1)];
            for (int iz = 0; iz < nz; iz++)
            {
                if (z0 + (iz + 1) * cell <= edge) continue; // past the dam
                for (int ix = 0; ix < nx; ix++)
                {
                    bool near = false; // one more ring of cells, hidden under the banks
                    for (int dz = -1; dz <= 1 && !near; dz++)
                        for (int dx = -1; dx <= 1 && !near; dx++)
                            if (ix + dx >= 0 && iz + dz >= 0 && ix + dx < nx && iz + dz < nz) near = wet[(iz + dz) * nx + ix + dx];
                    if (near) m.Quad(Corner(ix, iz), Corner(ix, iz + 1), Corner(ix + 1, iz), Corner(ix + 1, iz + 1));
                }
            }
            return m;

            int Corner(int ix, int iz)
            {
                int k = iz * (nx + 1) + ix;
                if (index[k] > 0) return index[k] - 1;
                var p = new Vector3(x0 + ix * cell, data.lakeLevel, Mathf.Max(z0 + iz * cell, edge));
                float pull = Mathf.Exp(-new Vector2(p.x - dam.x, p.z - dam.z).magnitude / 6f);
                int v = m.Add(p, Vector3.up, new Vector4(pull, 0f, 0f, 0f), Vector4.zero);
                index[k] = v + 1;
                return v;
            }
        }

        static readonly float[] s_Across = { -1f, -0.90f, -0.74f, -0.52f, -0.26f, 0f, 0.26f, 0.52f, 0.74f, 0.90f, 1f };

        /// <summary>The river from the dam to the sea, open where it falls.
        /// normal = direction of the current (y: metres down to the bed), uv0 = metres along, metres across, 0 middle .. 1 bank, lift; uv1 = speed, white water, drain, half width.</summary>
        public static MeshParts River(RiverCourse river)
        {
            var m = new MeshParts();
            int before = -1;
            for (int i = 0; i < river.Rows.Length; i++)
            {
                var row = river.Rows[i];
                if (i > river.Lip && i < river.Foot)
                {
                    var foot = river.Rows[river.Foot];
                    if (row.S < foot.S - 4.5f) { before = -1; continue; }
                    // the pool reaches back under the falling water, up to the rock
                    row.Centre.y = foot.Centre.y;
                    row.Left = foot.Left; row.Right = foot.Right; row.Drain = foot.Drain; row.Floor = foot.Floor; row.Speed = 0.6f; row.White = 1f;
                }
                Vector3 side = RiverCourse.Side(row.Along);
                int first = m.Vertices.Count;
                foreach (float a in s_Across)
                {
                    float d = a < 0f ? a * row.Left : a * row.Right;
                    m.Add(row.Centre + side * d, new Vector3(row.Along.x, row.Floor, row.Along.z), new Vector4(row.S, d, Mathf.Abs(a), row.Lift), new Vector4(row.Speed, row.White, row.Drain, (row.Left + row.Right) * 0.5f));
                }
                if (before >= 0)
                    for (int k = 0; k < s_Across.Length - 1; k++) m.Quad(before + k, first + k, before + k + 1, first + k + 1);
                before = first;
            }
            return m;
        }

        /// <summary>Sheets of falling water. x = -1..1 across, y = 0 edge .. 1 pool, z = which sheet. SwFall.shader bends them.</summary>
        public static MeshParts Fall(int sheets)
        {
            const int across = 22, down = 30;
            var m = new MeshParts();
            for (int l = 0; l < sheets; l++)
                for (int j = 0; j <= down; j++)
                    for (int i = 0; i <= across; i++)
                    {
                        int v = m.Add(new Vector3(i * 2f / across - 1f, j / (float)down, l), Vector3.up, Vector4.zero, Vector4.zero);
                        if (i < across && j < down) m.Quad(v, v + 1, v + across + 1, v + across + 2);
                    }
            return m;
        }

        /// <summary>Loose cards for mist, steam and spray. x, y = corner, z = 0..1 order; uv0 = four random numbers. SwMist.shader moves them.</summary>
        public static MeshParts Cards(int count, uint seed)
        {
            var m = new MeshParts();
            var rng = new Unity.Mathematics.Random(seed);
            for (int i = 0; i < count; i++)
            {
                Vector4 r = rng.NextFloat4();
                float order = (i + 0.5f) / count;
                int a = m.Add(new Vector3(-1f, -1f, order), Vector3.up, r, Vector4.zero), b = m.Add(new Vector3(-1f, 1f, order), Vector3.up, r, Vector4.zero);
                int c = m.Add(new Vector3(1f, -1f, order), Vector3.up, r, Vector4.zero), d = m.Add(new Vector3(1f, 1f, order), Vector3.up, r, Vector4.zero);
                m.Quad(a, b, c, d);
            }
            return m;
        }

        /// <summary>A round pool. Its edge turns down into the stones around it. uv0.x = metres from the middle.</summary>
        public static MeshParts Pool(float radius)
        {
            const int around = 56;
            float[] rings = { 0.25f, 0.45f, 0.62f, 0.78f, 0.90f, 1f, 1.025f };
            var m = new MeshParts();
            int centre = m.Add(Vector3.zero, Vector3.up, Vector4.zero, Vector4.zero), before = -1;
            for (int k = 0; k < rings.Length; k++)
            {
                float r = rings[k] * radius, y = k == 6 ? -0.05f : 0f;
                int first = m.Vertices.Count;
                for (int i = 0; i < around; i++)
                {
                    float a = 2f * Mathf.PI * i / around;
                    m.Add(new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r), Vector3.up, new Vector4(r, 0f, 0f, 0f), Vector4.zero);
                }
                for (int i = 0; i < around; i++)
                {
                    int next = (i + 1) % around;
                    if (before < 0) m.Triangle(centre, first + i, first + next);
                    else m.Quad(before + i, first + i, before + next, first + next);
                }
                before = first;
            }
            return m;
        }
    }
}
