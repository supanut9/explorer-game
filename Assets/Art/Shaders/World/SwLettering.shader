// Letters brushed onto a board: a thin coat of paint in the light of the place. Seen from far away they are gone.
Shader "Stillwind/Lettering"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Letters in alpha", 2D) = "black" {}
        _Ink ("Paint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest+49" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Ink;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 uv : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = float3(v.uv, saturate((34.0 - distance(o.posWS, _WorldSpaceCameraPos)) / 8.0));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv.xy, -0.6).a * i.uv.z; // letters are read from as far away as possible
                clip(alpha - 0.01);
                SwSurface s = SwNewSurface(_Ink.rgb, normalize(i.normalWS));
                s.smoothness = 0.22;
                SwWeathered(s, i.posWS, 0.6);
                half3 c = SwShade(s, i.posWS, GetWorldSpaceNormalizeViewDir(i.posWS), GetNormalizedScreenSpaceUV(i.positionCS));
                return half4(SwFogged(c, i.posWS), alpha);
            }
            ENDHLSL
        }
    }
}
