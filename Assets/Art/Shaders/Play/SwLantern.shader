// Paper lanterns that rise on their own warm air, up to 48 in one mesh. The flame hangs in the open bottom and shines through the paper.
Shader "Stillwind/Play/Lantern"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+20" }
        Pass
        {
            Name "Lantern"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            float4 _Lanterns[48]; // xyz middle of the open bottom, w how full of warm air, 0 for none
            float4 _Flames[48];   // x yaw, y flame, z lean, w seed
            float4 _SwNight;      // x how much of the night sky shows
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 card : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; nointerpolation float2 info : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                uint k = (uint)(v.card.x + 0.5);
                float4 l = _Lanterns[k], f = _Flames[k];
                float full = saturate(l.w), far = distance(_WorldSpaceCameraPos, l.xyz);
                float3 p = v.positionOS.xyz, n = v.normalOS;
                // half empty paper hangs in folds and trembles
                float slack = 1.0 - full, fold = sin(atan2(p.z, p.x) * 5.0 + f.w * 9.0 + p.y * 6.0);
                p.xz *= lerp(0.42, 1.0, full) * (1.0 + slack * fold * 0.24 + 0.012 * sin(_SwTime.x * 5.0 + p.y * 7.0 + f.w * 40.0));
                p.y *= lerp(0.38, 1.0, smoothstep(0.0, 0.75, full));
                float s0, c0, s1, c1;
                sincos(f.z, s1, c1);
                p.xy = float2(p.x * c1 - p.y * s1, p.x * s1 + p.y * c1);
                n.xy = float2(n.x * c1 - n.y * s1, n.x * s1 + n.y * c1);
                sincos(f.x, s0, c0);
                p.xz = float2(p.x * c0 - p.z * s0, p.x * s0 + p.z * c0);
                n.xz = float2(n.x * c0 - n.z * s0, n.x * s0 + n.z * c0);
                p *= max(1.0, far / 130.0) * step(0.001, l.w); // never less than a point of light
                o.posWS = l.xyz + p;
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = n;
                o.uv = v.uv;
                o.info = f.yw;
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half outside = IS_FRONT_VFACE(face, 1.0, 0.0);
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS), N = normalize(i.normalWS) * (outside * 2.0 - 1.0);
                half2 grain = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, i.uv * float2(1.0, 0.35) + i.info.y * 3.0).rg;
                float up = i.uv.y;
                half rim = smoothstep(0.045, 0.02, up);
                half3 paper = lerp(half3(0.66, 0.55, 0.40), half3(0.76, 0.67, 0.52), grain.g) * (1.0 - rim * 0.6);
                SwSurface s = SwNewSurface(paper, N);
                s.wrap = 0.5;
                s.through = paper * 0.3;
                half warm = exp(-up * up * 3.4) * 0.95 + 0.24;
                warm *= lerp(0.62, 1.0, saturate(dot(N, V))) * (0.78 + 0.44 * grain.r) * (1.0 - rim * 0.8) * lerp(1.7, 1.0, outside);
                s.emission = lerp(half3(1.10, 0.27, 0.045), half3(2.7, 1.38, 0.50), saturate(warm)) * warm * i.info.x * lerp(0.22, 1.0, _SwNight.x); // the sun is stronger than a candle
                return half4(SwFogged(SwShade(s, i.posWS, V, GetNormalizedScreenSpaceUV(i.positionCS)), i.posWS), 1);
            }
            ENDHLSL
        }
    }
}
