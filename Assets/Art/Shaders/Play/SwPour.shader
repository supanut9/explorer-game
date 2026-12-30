// A thin stream that falls from a spout, drawn on a LineRenderer (u 0 spout .. 1 pool, v across). It leaves the wood as clear glass and
// tears into white strands. The pattern belongs to the moment the water left the spout, so it speeds up on the way down.
Shader "Stillwind/Play/Pour"
{
    Properties
    {
        _Tint ("Colour of the water", Color) = (0.56, 0.86, 0.86, 1)
        _Fall ("Metres of the line, metres still in the spout, speed at the edge", Vector) = (1.2, 0.1, 0.6, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Pour"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Assets/Art/Shaders/Water/SwWater.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Fall;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.uv = v.uv;
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.posWS;
                float x = i.uv.y * 2.0 - 1.0, down = i.uv.x;
                float fallen = down * _Fall.x - _Fall.y, speed = _Fall.z;
                float t = fallen < 0.0 ? fallen / speed : (sqrt(speed * speed + 19.62 * fallen) - speed) / 9.81;
                float2 q = float2(x * 0.085, _SwTime.x - t);
                half3 a = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, q * float2(1.9, 1.35)).rgb;
                half3 b = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, q * float2(3.1, 2.60) + 0.4).rgb;
                half strand = saturate(0.5 + (a.b - 0.45) * 0.9 + (b.b - 0.45) * 0.7 + (a.r - 0.4) * 0.4);
                float2 bump = SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalA, sampler_TrilinearRepeat, q * float2(2.3, 1.7)).rg);

                float torn = saturate(down * 1.15 - 0.10), wide = abs(x + bump.x * 0.30 * torn) + (0.5 - strand) * 0.75 * torn;
                half cover = 1.0 - smoothstep(0.72, 0.98, wide);
                cover *= smoothstep(0.02, 0.12, down) * (1.0 - smoothstep(0.96, 1.0, down));
                cover *= lerp(1.0, smoothstep(0.18, 0.46, strand), torn * 0.85);
                clip(cover - 0.004);

                float3 toCam = _WorldSpaceCameraPos - p;
                float dist = max(length(toCam), 0.05);
                float3 V = toCam / dist;
                float3 px = ddx(p), py = ddy(p);
                float3 side = SafeNormalize(px * ddx(x) + py * ddy(x)); // the way x grows
                float bow = clamp(x + bump.x * 0.5, -0.98, 0.98);
                float3 N = normalize(side * bow + V * sqrt(1.0 - bow * bow) + float3(0.0, bump.y * 0.25, 0.0));
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float here = max(dot(p - _WorldSpaceCameraPos, GetViewForwardDir()), 0.05);

                SwSunlight light = SwWaterLight(SwWaterShadow(p));
                float3 right = float3(UNITY_MATRIX_V[0].xyz);
                float2 off = float2(dot(N, right), N.y) * (0.020 * saturate(3.0 / here));
                half3 glass = SwSceneAt(clamp(uv - off, 0.002, 0.998)) * half3(0.78, 0.95, 0.94);
                glass = lerp(glass, _Tint.rgb * light.inside, 0.22 + 0.25 * bow * bow);
                half fresnel = 0.03 + 0.72 * pow(1.0 - saturate(dot(N, V)), 4.0);
                glass = lerp(glass, SwSkyColor(reflect(-V, N)), fresnel);
                float3 H = SafeNormalize(light.dir + V);
                glass += light.colour * (pow(saturate(dot(N, H)), 70.0) * 1.4);

                half lit = 0.62 + 0.38 * saturate(dot(N, light.dir) * 0.6 + 0.4);
                half3 white = light.white * lerp(half3(0.42, 0.66, 0.72), half3(0.86, 0.94, 0.95), smoothstep(0.35, 0.90, strand)) * lit;
                half3 c = lerp(glass, white, smoothstep(0.42, 0.95, strand * 0.75 + torn * 0.55) * 0.85);
                c = SwFogged(c, p);
                return half4(c * cover, cover);
            }
            ENDHLSL
        }
    }
}
