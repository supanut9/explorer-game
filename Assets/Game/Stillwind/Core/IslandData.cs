using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Everything the island generator baked: heights, masks, named places, paths and the river.</summary>
    public sealed class IslandData : ScriptableObject
    {
        [Serializable] public struct Place { public string name; public float x, y, z; }
        [Serializable] public struct PathPoint { public float x, y, z; }
        [Serializable] public class PathLine { public string name; public float width; public List<PathPoint> points; }
        [Serializable] public struct RiverPoint { public float x, y, z, w; }

        public const int Res = 1025;
        public float size = 768f, baseY = -32f, heightRange = 208f, lakeLevel = 20f;
        public Place[] places;
        public PathLine[] paths;
        public RiverPoint[] river;
        [HideInInspector] public ushort[] heights;
        [HideInInspector] public byte[] surface; // 512 x 512, GroundKind
        [HideInInspector] public byte[] walk;    // 512 x 512, 0..255
        [HideInInspector] public byte[] tiles;   // 96 x 96 squares of 8 m: bit 0 has grass, bit 1 has flowers
        [HideInInspector] public Vector2[] tileHeights; // lowest and highest ground of each
        [HideInInspector] public byte[] gustBytes; // 256 x 256 copy of the gust texture for Wind.GustAt
        public Texture2D heightTex, normalTex, groundA, groundB, grassMap, extra;
        public Texture2D noise, gust, caustics;
    }

    public enum GroundKind : byte { Grass, Dirt, Sand, Stone, Snow, Wood, Water, Leaves }
    public enum Biome : byte { Meadow, Village, Forest, Pines, Snow, Cherry, Beach, Lake, Cliffs, Sea, Windmill }
    public enum WaterKind : byte { None, Sea, Lake, River, Spring }
}
