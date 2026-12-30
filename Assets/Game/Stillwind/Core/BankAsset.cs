using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Every generated asset by file name, so systems can ask for "fox" or "spark" without Inspector wiring.
    /// The world builder fills it from Assets/Art and Assets/Audio.</summary>
    public sealed class BankAsset : ScriptableObject
    {
        public List<GameObject> models = new List<GameObject>();
        public List<Material> materials = new List<Material>();
        public List<Texture> textures = new List<Texture>();
        public List<Shader> shaders = new List<Shader>();
        public List<ComputeShader> computes = new List<ComputeShader>();
        public List<AudioClip> clips = new List<AudioClip>();
        public IslandData island;
    }
}
