// The struck bell. Drawn over the bronze a second time: a ring of light starts at the rim, where the log hits, and climbs to the crown. It lights
// the metal the way a ring of lamps close to it would, so the relief stays visible all the time.
Shader "Stillwind/Landmarks/Ringing"
{
    Properties
    {
        [HDR] _Color ("Light on bronze", Color) = (1, 0.72, 0.34, 1)
        _Blow ("Place of the blow (world), w seconds since", Vector) = (0, 0, 0, 9)
        _Bell ("Middle x, z (world), height of the rim, metres up to the crown", Vector) = (0, 0, 0, 1.75)
        _Power ("How hard the blow was", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Ringing"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _Blow, _Bell;
                float _Power;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            // Light of a lamp at l on a surface at p: soft light and a highlight.
            float2 Lamp(float3 l, float near, float3 N, float3 V)
            {
                float far = dot(l, l);
                float3 L = l / sqrt(max(far, 1e-4));
                float e = near * near / (far + near * near * 0.35), hit = saturate(dot(N, L));
                return float2(e * hit, e * pow(saturate(dot(N, normalize(L + V))), 48.0));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.positionWS, N = normalize(i.normalWS), V = normalize(_WorldSpaceCameraPos - p);
                float2 way = p.xz - _Bell.xy, from = _Blow.xz - _Bell.xy;
                float3 out_ = float3(way.x, 0, way.y) / max(length(way), 0.05);
                float toward = 0.5 + 0.5 * dot(out_.xz, normalize(from + 1e-4)), age = _Blow.w;
                float2 light = 0;
                // three rings, each one softer: a bell does not sound once
                for (int k = 0; k < 3; k++)
                {
                    float t = age - k * 0.62;
                    if (t < 0.0) continue;
                    float up = 1.0 - exp(-t * 1.5), high = _Bell.z + _Bell.w * 1.12 * up;
                    float even = lerp(toward * toward, 1.0, saturate(t * 1.9)); // it runs around the rim first
                    float power = even * saturate(t * 12.0) * (1.0 - smoothstep(0.55, 1.0, up)) * (k == 0 ? 1.0 : k == 1 ? 0.60 : 0.34);
                    light += power * Lamp(out_ * 0.16 + float3(0, high - p.y, 0), 0.20, N, V);
                }
                // where the log met it
                light += 1.5 * exp(-age * 2.6) * Lamp(_Blow.xyz + normalize(float3(from.x, 0, from.y) + 1e-4) * 0.12 - p, 0.20, N, V);
                // and a breath of warmth on the lip as long as it hums
                float lip = saturate(1.0 - (p.y - _Bell.z) / 0.35);
                light.x += 0.10 * lip * lip * exp(-age * 0.7);
                half3 c = _Color.rgb * (0.80 * light.x) + lerp(_Color.rgb, half3(1, 0.95, 0.80), 0.6) * (1.1 * light.y);
                return half4(c * (_Color.a * _Power * (1.0 - SwFogAmount(p, _WorldSpaceCameraPos))), 0);
            }
            ENDHLSL
        }
    }
}
