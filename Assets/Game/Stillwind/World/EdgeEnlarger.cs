#if STILLWIND_METALFX && UNITY_STANDALONE_OSX
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.MetalFX;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;

namespace Stillwind
{
    /// <summary>Enlarges the picture of the world with Apple's own method, which follows edges instead of smearing them. It stops at two thirds of the screen and
    /// leaves the last step to the ordinary enlarging: edges are as clean, fine grass stays calmer, and it takes less than half of the time. Macs only; elsewhere
    /// the pipeline takes the next method in its list. See Sharpness.</summary>
#if UNITY_EDITOR
    [UpscalerSupportedBuildTarget(UnityEditor.BuildTarget.StandaloneOSX, graphicsDeviceTypes = new[] { GraphicsDeviceType.Metal })]
#endif
    public sealed class EdgeEnlarger : MetalFXSpatialUpscaler
    {
        public const string Id = "stillwind.metalfx", Name = "MetalFX, two thirds of the way";
        const float Way = 2f / 3f;

        public override string upscalerId => Id;
        public override string name => Name;

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => UpscalerRegistry.Register<EdgeEnlarger, MetalFXSpatialOptions>(Id, Name);

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var io = frame.Get<UpscalingIO>();
            // Apple's method cannot read a picture with several samples for every pixel, and Unity 6000.7 hands it one as soon as edges are smoothed: black tiles
            // came out. So it gets a copy with one.
            TextureDesc kind = io.cameraColor.GetDescriptor(graph);
            if (kind.msaaSamples != MSAASamples.None)
            {
                kind.msaaSamples = MSAASamples.None;
                kind.bindTextureMS = false;
                kind.clearBuffer = false;
                kind.name = "One sample";
                TextureHandle one = graph.CreateTexture(kind);
                graph.AddBlitPass(io.cameraColor, one, Vector2.one, Vector2.zero, filterMode: RenderGraphUtils.BlitFilterMode.ClampNearest, passName: "One sample");
                io.cameraColor = one;
            }
            Vector2Int screen = io.postUpscaleResolution, drawn = io.preUpscaleResolution, most = io.maxPreUpscaleResolution;
            var stop = new Vector2Int(Mathf.RoundToInt(screen.x * Way), Mathf.RoundToInt(screen.y * Way));
            // it can only enlarge: with nearly every pixel drawn it has to go the whole way
            if (drawn.x < stop.x * 0.96f && drawn.y < stop.y * 0.96f) io.postUpscaleResolution = stop;
            io.maxPreUpscaleResolution = io.postUpscaleResolution; // the same whatever Sharpness decides: otherwise the engine would build a new scaler at every step
            base.RecordRenderGraph(graph, frame);
            io.maxPreUpscaleResolution = most;
            io.postUpscaleResolution = screen;
        }
    }
}
#endif
