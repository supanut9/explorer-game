// Wild flowers: a bending stem and a head that opens, drawn from a 4 x 4 picture atlas.
Shader "Stillwind/Flower"
{
    Properties { [NoScaleOffset] _BaseMap ("Flower atlas 4 x 4", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #include "Assets/Art/Shaders/World/SwBlade.hlsl"
            StructuredBuffer<SwBlade> _Blades;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Attributes { float3 positionOS : POSITION; uint id : SV_InstanceID; }; // stem: x side, y along, z 0. head: xy corner -1..1, z 1
            struct Varyings { float4 positionCS : SV_POSITION; half3 light : TEXCOORD0; half4 tint : TEXCOORD1; float2 uv : TEXCOORD2; float3 posWS : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                SwBlade b = _Blades[v.id];
                uint cell = b.info & 15u;
                float r = ((b.info >> 4) & 255u) / 255.0, gust = ((b.info >> 12) & 255u) / 127.5, open = ((b.info >> 20) & 255u) / 255.0;
                float head = v.positionOS.z;
                float t = head > 0.5 ? 1.0 : v.positionOS.y;
                float ph = r * 6.2831, T = _SwTime.x;
                float nod = sin(T * (2.6 + 1.7 * r) + ph) * (0.03 + 0.10 * gust);
                float2 lean = b.lean + float2(-_SwWind.y, _SwWind.x) * nod + _SwWind.xy * nod * 0.7;
                float l = min(length(lean), 1.0);
                float rise = sqrt(saturate(1.0 - l * l * 0.6));
                float3 tip = float3(lean.x, rise, lean.y) * b.height, mid = float3(lean.x * 0.22, rise * 0.62, lean.y * 0.22) * b.height;
                float3 p = b.pos + mid * (2.0 * t * (1.0 - t)) + tip * (t * t);
                float3 V = normalize(_WorldSpaceCameraPos - p);
                float3 N = SwUnpackUp(b.up);
                if (head > 0.5)
                {
                    float3 look = normalize(float3(lean.x * 0.5, 0.62, lean.y * 0.5) + V * 0.62 + _SwSunDir.xyz * 0.22 + float3(cos(ph), 0, sin(ph)) * 0.22);
                    float3 right = normalize(cross(float3(0, 1, 0), look) + float3(1e-4, 0, 0));
                    float3 top = cross(look, right);
                    float a = ph + nod;
                    float2 q = v.positionOS.xy * (b.width * 0.5);
                    q = float2(q.x * cos(a) - q.y * sin(a), q.x * sin(a) + q.y * cos(a));
                    float cup = dot(v.positionOS.xy, v.positionOS.xy) * 0.5 * (1.0 - open) * b.width * 0.35;
                    p += right * q.x + top * q.y + look * (0.004 + cup);
                    o.uv = (float2(cell & 3u, 3u - (cell >> 2)) + saturate(v.positionOS.xy * 0.485 + 0.5)) * 0.25;
                    o.tint = half4(UnpackFromR11G11B10f(b.tip), 1);
                    N = normalize(look + N * 0.6);
                }
                else
                {
                    float3 side = normalize(cross(V, float3(0, 1, 0)) + float3(1e-4, 0, 0));
                    p += side * (v.positionOS.x * 0.005 * (1.0 + saturate(distance(_WorldSpaceCameraPos, b.pos) / 20.0)));
                    o.tint = half4(UnpackFromR11G11B10f(b.root) * lerp(0.45, 1.0, t), 0);
                }
                Light m = GetMainLight();
                float3 sun = m.color * (SwSunShadow(p) * SwCloudShadow(p));
                float ndl = dot(N, m.direction);
                float back = saturate(dot(V, -m.direction));
                o.light = sun * (saturate((ndl + 0.5) / 1.5) + back * back * 0.45 * head) + SwAmbient(N);
                o.posWS = p;
                o.positionCS = TransformWorldToHClip(p);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half cover = i.tint.a > 0.5 ? saturate((a.a - 0.42) / max(fwidth(a.a), 0.0001) + 0.5) : 1.0;
                clip(cover - 0.02);
                half3 c = (i.tint.a > 0.5 ? a.rgb * i.tint.rgb : i.tint.rgb) * i.light;
                return half4(SwFogged(c, i.posWS), cover);
            }
            ENDHLSL
        }
    }
}
