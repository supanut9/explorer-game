// The warm air around each paper lantern: one soft card for each, pure light.
Shader "Stillwind/Play/LanternGlow"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            float4 _Lanterns[48];
            float4 _Flames[48];
            struct Attributes { float2 uv : TEXCOORD0; float2 card : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half power : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                uint k = (uint)(v.card.x + 0.5);
                float4 l = _Lanterns[k], f = _Flames[k];
                float3 middle = l.xyz + float3(0, 0.25, 0), to = _WorldSpaceCameraPos - middle;
                float far = length(to), size = max(2.0, far * 0.022) * step(0.001, l.w) * saturate(f.y * 3.0);
                float3 V = to / max(far, 0.01), right = normalize(cross(float3(0, 1, 0), V) + float3(1e-5, 0, 0)), up = cross(V, right);
                float3 p = middle + (right * v.uv.x + up * v.uv.y) * size + V * min(0.55, far * 0.3);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv;
                o.power = f.y * (1.0 - 0.86 * _SwTime.w) * (1.0 - SwFogAmount(p, _WorldSpaceCameraPos)) * saturate(far * 0.4 - 0.3);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half r = saturate(1.0 - length(i.uv)), soft = r * r * r;
                return half4(half3(1.0, 0.42, 0.11) * (soft * 0.42 + soft * soft * 0.6) * i.power, 0);
            }
            ENDHLSL
        }
    }
}
