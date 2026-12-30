using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Where every tree, bush, fern and rock of the island stands, as baked by tools/world/build_island.py.</summary>
    public sealed class ScatterData : ScriptableObject
    {
        [Serializable] public struct Item { public short model; public Vector3 position; public float yaw, scale, tilt; }
        public GameObject[] models;
        public Item[] items;
    }
}
