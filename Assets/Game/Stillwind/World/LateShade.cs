using System;
using System.Reflection;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stillwind
{
    /// <summary>Saves work around the smooth edges, for which the world is drawn with four samples for every pixel.
    /// Two things that Unity does before the sky is drawn happen after it here: the copy of the depth picture, which water and mist read, and the soft shade in corners.
    /// Both interrupt the drawing. A chip that draws in small tiles, like that of a Mac, has to put the whole picture away for that and fetch it again, with
    /// all samples. After the sky there is such a break anyway.
    /// And the picture with the effects (glow, colours) gets one sample: Unity would give it as many as the world, although there are no edges any more.</summary>
    public sealed class LateShade : ScriptableRendererFeature
    {
        /// <summary>For Worth: everything as Unity has it.</summary>
        internal static bool Off, Thick;
        // Unity keeps this one to itself. If a later version calls it something else, the shade is simply drawn before the sky again.
        static readonly FieldInfo s_Shade = typeof(ScreenSpaceAmbientOcclusion).GetField("m_AAOPass", BindingFlags.Instance | BindingFlags.NonPublic);

        // the picture into which the effects are drawn; also Unity's own. Without it EdgeEnlarger makes a copy with one sample
        static readonly Action<UniversalResourceData, TextureHandle> s_Into = (Action<UniversalResourceData, TextureHandle>)typeof(UniversalResourceData)
            .GetProperty("destinationCameraColor", BindingFlags.Instance | BindingFlags.NonPublic)?.GetSetMethod(true)?.CreateDelegate(typeof(Action<UniversalResourceData, TextureHandle>));

        public ScreenSpaceAmbientOcclusion shade;
        Wish m_Wish;
        OneSample m_One;

        // Draws nothing. It only tells the pipeline from when on the depth picture is needed.
        sealed class Wish : ScriptableRenderPass
        {
            public Wish() { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents; ConfigureInput(ScriptableRenderPassInput.Depth); }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame) { }
        }

        sealed class OneSample : ScriptableRenderPass
        {
            public OneSample() { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing; }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var all = frame.Get<UniversalResourceData>();
                if (s_Into == null || all.isActiveTargetBackBuffer) return;
                TextureDesc kind = all.cameraColor.GetDescriptor(graph);
                if (kind.msaaSamples == MSAASamples.None) return;
                kind.msaaSamples = MSAASamples.None;
                kind.bindTextureMS = false;
                kind.clearBuffer = false;
                kind.name = "The picture with its effects";
                s_Into(all, graph.CreateTexture(kind));
            }
        }

        public override void Create()
        {
            m_Wish = new Wish();
            m_One = new OneSample();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (!Thick) renderer.EnqueuePass(m_One);
            if (Off) return;
            if (shade != null && s_Shade?.GetValue(shade) is ScriptableRenderPass pass) pass.renderPassEvent = RenderPassEvent.BeforeRenderingTransparents; // Unity sets it anew for every picture
            renderer.EnqueuePass(m_Wish);
        }
    }
}
