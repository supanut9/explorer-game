using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>A tiny cube of sky colours, so the few shiny things that use Unity's own shaders mirror the right sky. One face every few frames.</summary>
    sealed class SkyReflection
    {
        const int Size = 8, Pause = 6;
        Cubemap m_Cube;
        readonly Color[][] m_Pixels = { new Color[64], new Color[16], new Color[4], new Color[1] };
        int m_Frame;

        public void Update(SkyPalette p, Vector3 lamp)
        {
            bool fresh = m_Cube == null;
            if (fresh) m_Cube = new Cubemap(Size, TextureFormat.RGBAHalf, true) { name = "Sky reflection", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear };
            if (fresh) for (int f = 0; f < 6; f++) Face(f, p, lamp);
            else if (++m_Frame % Pause != 0) return;
            else Face(m_Frame / Pause % 6, p, lamp);
            m_Cube.Apply(false, false);
            if (RenderSettings.customReflectionTexture != m_Cube) RenderSettings.customReflectionTexture = m_Cube;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 1f;
        }

        void Face(int face, SkyPalette p, Vector3 lamp)
        {
            for (int mip = 0, n = Size; mip < m_Pixels.Length; mip++, n >>= 1)
            {
                Color[] c = m_Pixels[mip];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = 1f - (y + 0.5f) / n * 2f;
                    Vector3 d = face switch
                    {
                        0 => new Vector3(1f, v, -u), 1 => new Vector3(-1f, v, u), 2 => new Vector3(u, 1f, -v),
                        3 => new Vector3(u, -1f, v), 4 => new Vector3(u, v, 1f), _ => new Vector3(-u, v, -1f),
                    };
                    Vector3 s = p.Sky(d.normalized, lamp);
                    c[y * n + x] = new Color(s.x, s.y, s.z, 1f);
                }
                m_Cube.SetPixels(c, (CubemapFace)face, mip);
            }
        }

        public void Dispose()
        {
            if (m_Cube == null) return;
            if (RenderSettings.customReflectionTexture == m_Cube) RenderSettings.customReflectionTexture = null;
            SkySystem.Kill(m_Cube);
            m_Cube = null;
        }
    }
}
