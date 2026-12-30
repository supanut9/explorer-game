// A ring of light that runs out through the grass. The mesh is a round sheet laid over the ground (x: angle 0..1, y: 0 middle .. 1 rim),
// so it needs nothing but the height map.
Shader "Stillwind/Landmarks/Pulse"
{
    Properties
    {
        [HDR] _Color ("Light", Color) = (0.56, 0.94, 0.88, 1)
        _Radius ("Radius in metres", Float) = 1
        _Width ("Width in metres", Float) = 0.6
        _Fill ("Glow left inside", Range(0, 1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-40" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Pulse"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            #include "Assets/Art/Shaders/Landmarks/SwGroundSheet.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Radius, _Width, _Fill;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float d : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.d = v.positionOS.y * (_Radius + _Width * 2.2);
                o.posWS = SwSheet(v.positionOS.x, o.d, 0.22);
                o.positionCS = SwSheetClip(o.posWS, 0.45);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float x = (i.d - _Radius) / max(_Width, 0.01);
                half ring = exp(-x * x * (x > 0.0 ? 5.0 : 1.4)) * smoothstep(2.2, 1.4, x);
                half inside = step(i.d, _Radius) * _Fill * saturate(i.d / max(_Radius, 0.01));
                half grain = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, i.posWS.xz * 0.31, 0).g;
                half c = ring * (0.55 + 0.9 * grain) + inside * grain;
                return half4(_Color.rgb * (_Color.a * c * (1.0 - SwFogAmount(i.posWS, _WorldSpaceCameraPos))), 0);
            }
            ENDHLSL
        }
    }
}
