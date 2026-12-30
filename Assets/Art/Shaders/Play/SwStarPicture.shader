// The pictures somebody has drawn between the stars: small lights and thin lines on the dome of the night, brighter while they are being drawn.
Shader "Stillwind/Play/StarPicture"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Stars"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            float4 _SwNight;      // x how much of the night sky shows
            float4x4 _SwStarTurn; // world direction -> star map
            float4 _Look;         // x extra light while drawing
            // Each corner, in the star map so that it turns with the sky: direction to one end, direction to the other (the same for a star)
            // and half width, then x across, y along, z brightness, w phase
            struct Attributes { float4 positionOS : POSITION; float4 to : TEXCOORD0; float4 uv : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; half power : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 a = mul(v.positionOS.xyz, (float3x3)_SwStarTurn), b = mul(v.to.xyz, (float3x3)_SwStarTurn), d = v.uv.y > 0.5 ? b : a;
                bool star = dot(a - b, a - b) < 1e-8;
                float size = v.to.w;
                float3 side, along;
                if (star)
                {
                    side = normalize(cross(float3(0, 1, 0), d) + float3(1e-4, 0, 0));
                    along = cross(d, side);
                    d += (side * v.uv.x + along * (v.uv.y * 2.0 - 1.0)) * size;
                }
                else
                {
                    along = normalize(b - a);
                    side = normalize(cross(d, along));
                    d += side * (v.uv.x * size) + along * ((v.uv.y > 0.5 ? -1.0 : 1.0) * 0.012);
                }
                d = normalize(d);
                o.positionCS = TransformWorldToHClip(_WorldSpaceCameraPos + d * 100.0);
                #if UNITY_REVERSED_Z
                o.positionCS.z = o.positionCS.w * 1e-6; // behind everything but the sky
                #else
                o.positionCS.z = o.positionCS.w * 0.999999;
                #endif
                o.uv = float3(v.uv.xy, star ? 1.0 : 0.0);
                half twinkle = star ? 0.86 + 0.14 * sin(_SwTime.x * (1.7 + v.uv.w * 2.3) + v.uv.w * 40.0) : 1.0;
                o.power = v.uv.z * _SwNight.x * twinkle * smoothstep(-0.02, 0.14, d.y) * (1.0 + _Look.x);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half r = i.uv.z > 0.5 ? length(float2(i.uv.x, i.uv.y * 2.0 - 1.0)) : abs(i.uv.x), s = saturate(1.0 - r);
                half light = i.uv.z > 0.5 ? s * s * s * 0.55 + smoothstep(0.24, 0.10, r) * 1.8 + saturate(1.0 - abs(i.uv.x) * 9.0) * s * 0.25 + saturate(1.0 - abs(i.uv.y * 2.0 - 1.0) * 9.0) * s * 0.25 : s * s * 0.5;
                return half4(lerp(half3(0.62, 0.76, 1.0), half3(1.0, 0.95, 0.84), s) * light * i.power, 0);
            }
            ENDHLSL
        }
    }
}
