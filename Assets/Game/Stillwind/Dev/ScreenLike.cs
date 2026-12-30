using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind
{
    /// <summary>What a camera has to draw into so that the picture is the one a player sees. The pipeline does all its work in the kind of the texture it is given:
    /// into an ordinary picture it draws without the values above white, of which the glow of the lamps is made, and with jagged edges. So the camera
    /// gets a bright picture with as many samples as the screen has, and what comes out is copied into an ordinary one.</summary>
    public static class ScreenLike
    {
        public static RenderTexture Make(int width, int height)
        {
            var pipe = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var kind = new RenderTextureDescriptor(width, height, GraphicsFormat.B10G11R11_UFloatPack32, SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil));
            kind.msaaSamples = pipe != null ? Mathf.Max(1, pipe.msaaSampleCount) : 1;
            return new RenderTexture(kind) { name = "Like the screen" };
        }

        /// <summary>The finished picture as a screen would show it.</summary>
        public static void Read(RenderTexture bright, Texture2D to, int x = 0, int y = 0)
        {
            RenderTexture before = RenderTexture.active, plain = RenderTexture.GetTemporary(bright.width, bright.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(bright, plain);
            RenderTexture.active = plain;
            to.ReadPixels(new Rect(x, y, to.width, to.height), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(plain);
        }
    }
}
