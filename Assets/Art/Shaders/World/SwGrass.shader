// Draws the blades chosen by SwGrass.compute. All light is worked out per point of the blade, so pixels cost next to nothing.
Shader "Stillwind/Grass"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-20" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_vertex _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_vertex _ _CLUSTER_LIGHT_LOOP
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #include "Assets/Art/Shaders/World/SwBlade.hlsl"
            StructuredBuffer<SwBlade> _Blades;

            struct Attributes { float3 positionOS : POSITION; uint id : SV_InstanceID; }; // x side -1..1, y along 0..1
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : TEXCOORD0; half side : TEXCOORD1; };

            float Profile(uint kind, float t, float r)
            {
                if (kind == 2u) return t < 0.70 ? 0.26 : 0.26 + 1.05 * sin(saturate((t - 0.70) / 0.30) * SW_PI) + (t > 0.99 ? -0.26 : 0.0);
                if (kind == 3u) return t < 0.46 ? 0.24 : 0.24 + 0.95 * sin(pow(saturate((t - 0.46) / 0.54), 0.75) * SW_PI) + (t > 0.99 ? -0.24 : 0.0);
                if (kind == 4u && r > 0.72) return t < 0.70 ? 0.34 : (t < 0.93 ? 1.0 : 0.12);
                return (0.70 + 0.30 * saturate(t * 5.0)) * (1.0 - pow(t, 2.3));
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                SwBlade b = _Blades[v.id];
                uint kind = b.info & 15u;
                float r = ((b.info >> 4) & 255u) / 255.0;
                float gust = ((b.info >> 12) & 255u) / 127.5;
                float t = v.positionOS.y, side = v.positionOS.x;

                float ph = r * 6.2831, T = _SwTime.x;
                float flutter = sin(T * (5.2 + 3.1 * r) + ph) * 0.085 * gust + sin(T * 1.9 + ph * 2.0 + dot(b.pos.xz, float2(0.35, 0.41))) * (0.018 + 0.055 * gust);
                float2 lean = b.lean * (1.0 + flutter) + float2(-_SwWind.y, _SwWind.x) * flutter * 0.55 + _SwWind.xy * flutter * 0.5;
                float l = min(length(lean), 1.15);
                float rise = sqrt(saturate(1.0 - l * l * 0.60));
                float3 tip = float3(lean.x, rise, lean.y) * b.height;
                float3 mid = float3(lean.x * 0.26, rise * 0.60 + 0.06, lean.y * 0.26) * b.height;
                float3 p = mid * (2.0 * t * (1.0 - t)) + tip * (t * t);
                float3 along = normalize(mid * (2.0 - 4.0 * t) + tip * (2.0 * t) + float3(0, 1e-4, 0));

                float3 posWS = b.pos + p;
                float3 V = normalize(_WorldSpaceCameraPos - posWS);
                float3 across = float3(cos(b.facing), 0, sin(b.facing));
                float3 N = normalize(cross(along, across) + float3(0, 1e-4, 0));
                float edge = 1.0 - abs(dot(N, V)); // turn blades that would be seen edge on
                float3 facingCam = normalize(cross(along, V) + float3(1e-4, 0, 0));
                facingCam *= dot(facingCam, across) < 0.0 ? -1.0 : 1.0;
                across = normalize(lerp(across, facingCam, edge * edge * 0.72));
                posWS += across * (side * 0.5 * b.width * Profile(kind, t, r));

                float3 up = SwUnpackUp(b.up);
                N *= dot(N, V) < 0.0 ? -1.0 : 1.0;
                N = normalize(N + across * side * 0.6);
                float distance01 = saturate(distance(_WorldSpaceCameraPos, b.pos) / 60.0);
                N = normalize(lerp(N, up, 0.45 + 0.35 * distance01));

                float3 rootC = UnpackFromR11G11B10f(b.root), tipC = UnpackFromR11G11B10f(b.tip);
                float3 albedo = lerp(rootC, tipC, pow(t, 1.15));
                if (kind == 2u) albedo = lerp(lerp(rootC, tipC * 0.75, t), tipC, smoothstep(0.64, 0.74, t));
                if (kind == 3u) albedo = lerp(lerp(rootC, float3(0.20, 0.30, 0.13), t * 2.0), tipC, smoothstep(0.42, 0.54, t));
                if (kind == 4u && r > 0.72) albedo = lerp(albedo, float3(0.20, 0.11, 0.05), smoothstep(0.66, 0.72, t) * (1.0 - smoothstep(0.92, 0.94, t)));

                Light m = GetMainLight();
                float shadow = SwSunShadow(posWS) * (((b.info >> 20) & 255u) / 255.0);
                float3 sun = m.color * shadow;
                float ndl = dot(N, m.direction);
                float lit = saturate((ndl + 0.45) / 1.45);
                float deep = lerp(0.60, 1.0, smoothstep(0.0, 0.70, t));
                float3 c = albedo * (sun * lit * deep + SwAmbient(N) * lerp(0.56, 1.0, t));
                float back = saturate(dot(V, -normalize(m.direction + N * 0.25)));
                c += albedo * float3(1.25, 1.20, 0.50) * sun * ((back * back * back * 1.15 + saturate(-ndl) * 0.35) * t * deep);
                float3 H = normalize(m.direction + V);
                c += sun * (pow(saturate(dot(N, H)) + 1e-4, 18.0) * 0.13 * t * (0.5 + gust * 0.7));
                float wet = _SwWeather.x;
                c *= 1.0 - 0.18 * wet;
                float snow = _SwWeather.z * smoothstep(0.35, 0.9, t);
                c = lerp(c, SW_SNOW * (sun * 0.8 + SwAmbient(float3(0, 1, 0))), snow * 0.85);

                o.positionCS = TransformWorldToHClip(posWS);
            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = posWS;
                float4 sp = ComputeScreenPos(o.positionCS);
                inputData.normalizedScreenSpaceUV = saturate(sp.xy / max(sp.w, 1e-4));
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light a = GetAdditionalLight(lightIndex, posWS, half4(1, 1, 1, 1), false);
                    c += albedo * a.color * (SwSoft(a.distanceAttenuation) * a.shadowAttenuation * (0.35 + 0.65 * saturate(dot(N, a.direction) * 0.5 + 0.5)) * lerp(0.4, 1.0, t));
                LIGHT_LOOP_END
            #endif
                o.color = SwFogged(c, posWS);
                o.side = side;
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return half4(i.color * (0.90 + 0.13 * abs(i.side)), 1); }
            ENDHLSL
        }
    }
}
