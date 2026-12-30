using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Fast questions about the island, answered from baked data. No physics, safe to call hundreds of times a frame.</summary>
    public static class Island
    {
        public static IslandData Data { get; private set; }
        /// <summary>0 = river bed dry, 1 = river full. Driven by the sluice landmark.</summary>
        public static float RiverFill;
        /// <summary>Set by the water system: the river surface one sees at (x, z), with the running front, the puddles and the sea in its mouth.</summary>
        public static System.Func<float, float, float> RiverSurface;
        static readonly Dictionary<string, Vector3> s_Places = new Dictionary<string, Vector3>();
        static float s_Half, s_ToTexel;

        public static bool Ready => Data != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { RiverFill = 0f; RiverSurface = null; }

        public static void Bind(IslandData data)
        {
            Data = data;
            s_Places.Clear();
            if (data == null) return;
            Wind.Bind(data.gustBytes);
            s_Half = data.size * 0.5f;
            s_ToTexel = (IslandData.Res - 1) / data.size;
            foreach (var p in data.places) s_Places[p.name] = new Vector3(p.x, p.y, p.z);
        }

        public static float Height(float x, float z)
        {
            if (Data == null) return 0f;
            float gx = Mathf.Clamp((x + s_Half) * s_ToTexel, 0f, IslandData.Res - 1.001f);
            float gz = Mathf.Clamp((z + s_Half) * s_ToTexel, 0f, IslandData.Res - 1.001f);
            int ix = (int)gx, iz = (int)gz;
            float u = gx - ix, v = gz - iz;
            var h = Data.heights;
            int k = iz * IslandData.Res + ix;
            float a = h[k] + (h[k + 1] - h[k]) * u;
            float b = h[k + IslandData.Res] + (h[k + IslandData.Res + 1] - h[k + IslandData.Res]) * u;
            return (a + (b - a) * v) / 65535f * Data.heightRange + Data.baseY;
        }

        public static float Height(Vector3 p) => Height(p.x, p.z);

        public static Vector3 Ground(Vector3 p) => new Vector3(p.x, Height(p.x, p.z), p.z);

        public static Vector3 Normal(float x, float z, float e = 0.75f)
        {
            float dx = Height(x + e, z) - Height(x - e, z), dz = Height(x, z + e) - Height(x, z - e);
            return new Vector3(-dx, 2f * e, -dz).normalized;
        }

        static byte Lookup(byte[] map, float x, float z)
        {
            int ix = Mathf.Clamp((int)((x + s_Half) / Data.size * 512f), 0, 511);
            int iz = Mathf.Clamp((int)((z + s_Half) / Data.size * 512f), 0, 511);
            return map[iz * 512 + ix];
        }

        public static GroundKind Surface(float x, float z) => Data == null ? GroundKind.Grass : (GroundKind)Lookup(Data.surface, x, z);

        /// <summary>True where the ground allows standing: not water, not steep, not right beside a lake or river. Knows nothing of trees and houses.</summary>
        public static bool Walkable(float x, float z) => Data != null && Mathf.Abs(x) < s_Half && Mathf.Abs(z) < s_Half && Lookup(Data.walk, x, z) > 127;

        /// <summary>Water surface height above this spot, or a very low number when there is none.</summary>
        public static float WaterLevel(float x, float z, out WaterKind kind)
        {
            kind = WaterKind.None;
            if (Data == null) return -1000f;
            Vector3 lake = Place("lake_centre");
            float lx = (x - lake.x) / 72f, lz = (z - lake.z) / 58f;
            Vector3 dam = Place("sluice"); // a narrow arm of the lake reaches down to the dam
            float dx = x - dam.x, dz = z - dam.z;
            bool arm = dz > 0.4f && dz < 24f && Mathf.Abs(dx - 2f) < 7f;
            if (!arm && RiverFill < 0.5f && Mathf.Abs(dx) < 3f && Mathf.Abs(dz) < 3f)
            {
                // and between the posts as far as the boards of the closed gate, which stands a little across
                float below = -0.242f * dx - 0.970f * dz, aside = 0.970f * dx - 0.242f * dz;
                arm = below > -2f && below < 0.5f && Mathf.Abs(aside) < 1.9f;
            }
            if ((arm || z > dam.z && lx * lx + lz * lz < 1f) && Height(x, z) < Data.lakeLevel) { kind = WaterKind.Lake; return Data.lakeLevel; }
            if (RiverAt(x, z, out float level, out _, out _)) { kind = WaterKind.River; return level; }
            Vector3 spring = Place("hot_spring");
            float sx = x - spring.x, sz = z - spring.z;
            if (sx * sx + sz * sz < 3.6f * 3.6f) { kind = WaterKind.Spring; return spring.y + 0.55f; }
            if (Height(x, z) < 0f || Mathf.Abs(x) > s_Half || Mathf.Abs(z) > s_Half) { kind = WaterKind.Sea; return 0f; }
            return -1000f;
        }

        /// <summary>River surface, flow direction and width at a spot. False when the spot is not on the river.</summary>
        public static bool RiverAt(float x, float z, out float level, out Vector3 flow, out float width)
        {
            level = 0f; flow = Vector3.zero; width = 0f;
            var r = Data.river;
            if (r == null || r.Length < 2 || x < 50f || x > 175f || z > 5f) return false;
            float best = float.MaxValue; int bi = 0; float bt = 0f;
            for (int i = 0; i < r.Length - 1; i++)
            {
                float ax = r[i].x, az = r[i].z, dx = r[i + 1].x - ax, dz = r[i + 1].z - az;
                float t = Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / Mathf.Max(dx * dx + dz * dz, 1e-5f));
                float ex = x - ax - dx * t, ez = z - az - dz * t, d = ex * ex + ez * ez;
                if (d < best) { best = d; bi = i; bt = t; }
            }
            width = Mathf.Lerp(r[bi].w, r[bi + 1].w, bt);
            if (best > width * width * 0.36f) return false;
            level = RiverSurface != null ? RiverSurface(x, z) : Mathf.Lerp(r[bi].y, r[bi + 1].y, bt) - (1f - RiverFill) * 1.15f;
            flow = new Vector3(r[bi + 1].x - r[bi].x, 0f, r[bi + 1].z - r[bi].z).normalized;
            return level > Height(x, z);
        }

        public static bool HasPlace(string name) => s_Places.ContainsKey(name);

        public static Vector3 Place(string name)
        {
            if (s_Places.TryGetValue(name, out var p)) return p;
            Debug.LogWarning($"Island has no place called '{name}'.");
            return Vector3.zero;
        }

        /// <summary>Distance from a point to the named place, ignoring height.</summary>
        public static float FlatDistance(string place, Vector3 p)
        {
            Vector3 c = Place(place);
            return Mathf.Sqrt((p.x - c.x) * (p.x - c.x) + (p.z - c.z) * (p.z - c.z));
        }

        public static Biome BiomeAt(Vector3 p)
        {
            float h = Height(p.x, p.z);
            if (h < -0.2f) return Biome.Sea;
            if (FlatDistance("plaza", p) < 52f) return Biome.Village;
            if (FlatDistance("cherry", p) < 62f) return Biome.Cherry;
            if (FlatDistance("lake_centre", p) < 74f) return Biome.Lake;
            if (FlatDistance("windmill", p) < 60f) return Biome.Windmill;
            if (p.z > 96f && p.x > -110f && p.x < 150f && h > 88f) return Biome.Snow;
            if (p.z > 96f && p.x > -110f && p.x < 150f && h > 30f) return Biome.Pines;
            if (FlatDistance("giant_tree", p) < 112f) return Biome.Forest;
            if (h < 3.2f) return Biome.Beach;
            if (FlatDistance("viewpoint", p) < 80f || FlatDistance("lighthouse", p) < 48f) return Biome.Cliffs;
            return Biome.Meadow;
        }

        /// <summary>A random walkable spot around a centre, or the centre itself when none is found.</summary>
        public static Vector3 RandomSpot(Vector3 centre, float radius, ref Unity.Mathematics.Random rng)
        {
            for (int i = 0; i < 24; i++)
            {
                var d = rng.NextFloat2Direction() * (Mathf.Sqrt(rng.NextFloat()) * radius);
                if (Walkable(centre.x + d.x, centre.z + d.y)) return Ground(new Vector3(centre.x + d.x, 0f, centre.z + d.y));
            }
            return Ground(centre);
        }
    }
}
