// For checks only (Probe.Depth): shows what a see-through material reads in the depth picture.
Shader "Hidden/Stillwind/ShowDepth"
{
    Properties { _What ("What", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+500" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 vert(uint id : SV_VertexID) : SV_POSITION { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, UNITY_NEAR_CLIP_VALUE, 1); }
            float _What;
            half4 frag(float4 at : SV_POSITION) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(at);
                float raw = SampleSceneDepth(uv), eye = LinearEyeDepth(raw, _ZBufferParams), plain = LoadSceneDepth(uint2(at.xy));
                if (_What > 2.5) return half4(_RTHandleScale.xy * 0.5, _ScreenParams.x / 4000.0, 1);
                if (_What > 1.5) return half4(_CameraDepthTexture_TexelSize.zw / 2000.0, plain > 0 ? 1 : 0, 1);
                if (_What > 0.5) return half4(_ScreenSize.xy / 2000.0, uv.y, 1);
                return half4(raw > 0 ? 1 : 0, saturate(eye / 60.0), saturate(eye / 600.0), 1);
            }
            ENDHLSL
        }
    }
}
