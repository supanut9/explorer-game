using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Takes pictures of a finished game that runs without a window ("-batchmode"): the world and the interface are each drawn into a picture and laid on
    /// each other. So the real program can be looked at while somebody else uses the screen.
    /// The world goes the same way as on a fine screen: drawn with half of its width and height, and enlarged. When it was drawn in full, nobody saw that the
    /// enlarged picture was broken.</summary>
    sealed class HiddenCamera
    {
        const float Share = 0.5f;
        readonly RenderTexture words;
        RenderTexture world, small;
        readonly int width, height;
        readonly Texture2D paper, over;

        public HiddenCamera(int width = 1280, int height = 800)
        {
            this.width = width;
            this.height = height;
            var kind = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 32) { sRGB = true };
            Levels.Single = true;
            words = new RenderTexture(kind);
            paper = new Texture2D(width, height, TextureFormat.RGBA32, false);
            over = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var panel = Resources.Load<PanelSettings>("Stillwind/Panel");
            panel.clearColor = true;
            panel.colorClearValue = Color.clear;
            panel.targetTexture = words;
            panel.SetScreenToPanelSpaceFunction(p => p); // for a guest who clicks: they count in the pixels of this picture
        }

        public byte[] Shoot()
        {
            Camera c = Camera.main;
            if (c == null) return null;
            // nothing is drawn without a window, so nobody has bent the skins to their bones yet
            foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>()) skin.forceMatrixRecalculationPerRender = true;
            Draw(c, ref world, 2f, 3); // some effects build on the frame before
            RenderTexture before = RenderTexture.active, half = RenderTexture.GetTemporary(width, height, 0, world.graphicsFormat);
            Graphics.Blit(world, half);
            ScreenLike.Read(half, paper);
            RenderTexture.ReleaseTemporary(half);
            Read(words, over);
            RenderTexture.active = before;
            Color32[] a = paper.GetPixels32(), b = over.GetPixels32();
            for (int i = 0; i < a.Length; i++)
            {
                int k = 255 - b[i].a; // the interface has multiplied its colours by their cover already
                a[i] = new Color32((byte)Mathf.Min(255, b[i].r + a[i].r * k / 255), (byte)Mathf.Min(255, b[i].g + a[i].g * k / 255), (byte)Mathf.Min(255, b[i].b + a[i].b * k / 255), 255);
            }
            paper.SetPixels32(a);
            paper.Apply();
            return paper.EncodeToJPG(88);
        }

        /// <summary>Draws the world once, for nobody.</summary>
        public void Glance()
        {
            Camera c = Camera.main;
            if (c != null) Draw(c, ref small, 0.5f, 1);
        }

        void Draw(Camera c, ref RenderTexture into, float size, int times)
        {
            var pipe = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            if (into == null || into.antiAliasing != Mathf.Max(1, pipe.msaaSampleCount)) // the picture quality has been changed
            {
                if (into != null) Object.Destroy(into);
                into = ScreenLike.Make((int)(width * size), (int)(height * size));
            }
            float before = pipe.renderScale;
            pipe.renderScale = Share;
            c.targetTexture = into;
            Transform t = c.transform;
            t.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            float lens = c.fieldOfView;
            c.Render();
            // A telescope lends its view for one picture only, so that the camera is back in its place by now. The others want the same view.
            t.GetPositionAndRotation(out Vector3 home, out Quaternion ahead);
            float usual = c.fieldOfView;
            for (int i = 1; i < times; i++)
            {
                t.SetPositionAndRotation(at, turn);
                c.fieldOfView = lens;
                c.Render();
            }
            t.SetPositionAndRotation(home, ahead);
            c.fieldOfView = usual;
            c.targetTexture = null;
            pipe.renderScale = before;
        }

        static void Read(RenderTexture from, Texture2D to)
        {
            RenderTexture.active = from;
            to.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
        }
    }
}
