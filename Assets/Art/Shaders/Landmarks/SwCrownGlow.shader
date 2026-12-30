// The forest answers: every crown lights up from inside when the wave has reached it, and dims slowly. One soft card for each tree.
Shader "Stillwind/Landmarks/CrownGlow"
{
    Properties
    {
        [HDR] _Color ("Light", Color) = (0.86, 1, 0.34, 1)
        _Front ("How far the wave has come, metres", Float) = 0
        _Soft ("Metres in which a crown lights up", Float) = 5
        _Trail ("Metres in which it dims again", Float) = 26
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-30" "IgnoreProjector" = "True" }
        Pass
        {
            Name "CrownGlow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Front, _Soft, _Trail;
            CBUFFER_END
            struct Attributes { float4 middle : POSITION; float4 card : TEXCOORD0; }; // card: corner -1..1, radius, metres from where the wave starts
            struct Varyings { float4 positionCS : SV_POSITION; float2 at : TEXCOORD0; float2 seed : TEXCOORD1; half light : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float x = _Front - v.card.w, near = x / max(_Soft, 0.01);
                float3 c = TransformObjectToWorld(v.middle.xyz), to = _WorldSpaceCameraPos - c;
                float dist = max(length(to), 0.01);
                o.light = (x < 0.0 ? exp(-near * near) : exp(-x / max(_Trail, 0.01))) * _Color.a * (1.0 - SwFogAmount(c, _WorldSpaceCameraPos)) * saturate(dist * 0.1 - 0.6);
                o.at = v.card.xy;
                o.seed = c.xz * 0.137;
                float r = v.card.z * (1.05 + 0.15 * o.light);
                float3 p = c + (UNITY_MATRIX_V[0].xyz * v.card.x + UNITY_MATRIX_V[1].xyz * v.card.y) * r + to / dist * min(v.card.z * 0.95, dist * 0.5); // in front of its leaves
                o.positionCS = o.light < 0.004 ? float4(2, 2, 2, 1) : TransformWorldToHClip(p);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half fall = saturate(1.0 - dot(i.at, i.at));
                half leaves = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, i.at * 0.21 + i.seed, 1).g;
                return half4(_Color.rgb * (i.light * fall * fall * (0.45 + 1.1 * leaves)), 0);
            }
            ENDHLSL
        }
    }
}
