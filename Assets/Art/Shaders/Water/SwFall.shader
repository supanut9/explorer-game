// The waterfall: four curved sheets. Water leaves the edge as clear glass, tears into strands and lands as spray.
// The pattern belongs to the moment the water went over the edge, so it speeds up as it falls, like the real thing.
Shader "Stillwind/Waterfall"
{
    Properties
    {
        _Glass ("Clear water", Color) = (0.470, 0.830, 0.800, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Art/Shaders/Water/SwWater.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Glass;
            CBUFFER_END
            float4 _SwRiver;   // w seconds since water went over the edge
            float4 _SwFallLip; // xyz middle of the edge, w half its width
            float4 _SwFallDir; // xy the way it falls, z speed over the edge, w seconds until it lands
            float4 _SwFallPool; // y how strong

            struct Attributes { float4 positionOS : POSITION; }; // x -1 .. 1 across, y 0 edge .. 1 pool, z which sheet
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float4 at : TEXCOORD1;    // metres across, moment it left the edge, 0 edge .. 1 pool, -1 .. 1 across
                float3 normal : TEXCOORD2;
                float sheet : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float x = v.positionOS.x, down = v.positionOS.y * 1.05, sheet = v.positionOS.z; // ends a little below the pool's surface
                float t = down * _SwFallDir.w, born = _SwTime.x - t, power = _SwFallPool.y;
                float2 along = _SwFallDir.xy, side = float2(along.y, -along.x);
                float sway = 0.6 * sin(born * 2.3 + x * 2.6 + sheet * 1.9) + 0.4 * sin(born * 4.1 - x * 5.0 + sheet * 0.8);
                float reach = 0.50 + 0.50 * power, speed = _SwFallDir.z * reach * (1.0 + 0.085 * sheet) * (1.0 - 0.24 * x * x);
                float across = x * _SwFallLip.w * (0.95 + 0.13 * down) + sway * 0.10 * down;
                float outward = speed * t + (sheet * 0.10 + sway * 0.17) * down - 0.30 * (1.0 - saturate(down * 8.0));
                outward += _SwFallDir.z * _SwFallDir.w * (1.0 - reach) * smoothstep(0.68, 1.0, down); // a little water lands on the rocks and runs on into the pool
                float3 p = _SwFallLip.xyz;
                p.xz += side * across + along * outward;
                p.y += -4.905 * t * t - 0.03 - 0.02 * sheet;
                p.y = max(p.y, SwHeight(p.xz) + 0.14 + 0.06 * sheet); // slides over ledges instead of falling through them
                o.posWS = p;
                o.at = float4(across, born, down, x);
                float2 lean = along * (9.81 * t + 0.4) + side * (x * 1.6);
                o.normal = normalize(float3(lean.x, speed, lean.y));
                o.sheet = sheet;
                o.positionCS = TransformWorldToHClip(p);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.posWS;
                float down = i.at.z, shift = i.sheet * 0.37;
                float2 q = i.at.xy;
                // broad masses first, lumps of foam in them, fine streaks last: brush strokes, not hair
                half2 mass = SAMPLE_TEXTURE2D(_SwFbmTex, sampler_TrilinearRepeat, q * float2(0.31, 0.46) + shift).rg;
                half3 a = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, q * float2(0.23, 0.52) + shift * 1.3 + (mass.g - 0.5) * 0.10).rgb;
                half3 b = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, q * float2(0.27, 1.05) + shift * 1.7 + 0.4).rgb;
                float2 bump = SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalA, sampler_TrilinearRepeat, q * float2(0.33, 0.80) + shift).rg);
                half strand = saturate(0.5 + (mass.r - 0.5) * 1.25 + (a.r - 0.40) * 0.55 + (b.b - 0.45) * 0.42);
                half power = saturate(_SwFallPool.y);

                // sheet 0 is the body of the fall, the others are veils that tear open on the way down
                half veil = saturate(i.sheet);
                half foot = smoothstep(0.72, 1.0, down); // it lands as one broad white skirt
                half cut = lerp(0.42, 0.60, down) - 0.34 * foot + 0.040 * i.sheet + (1.0 - power) * 0.35;
                half torn = smoothstep(cut, cut + 0.20, strand) * 0.90;
                half body = saturate(0.98 - smoothstep(0.45, 1.10, down + (0.5 - strand) * 1.1) * 0.55 * (1.0 - foot)) * smoothstep(0.0, 0.35, power + strand - 0.35);
                half cover = lerp(body, torn, veil);
                cover *= 1.0 - smoothstep(0.70, 1.0, abs(i.at.w) + (a.r - 0.45) * 0.40);  // ragged sides
                cover *= 1.0 - smoothstep(1.0, 1.05, down + (b.r - 0.5) * 0.03);         // down into the pool
                cover *= smoothstep(0.0, 0.10, _SwRiver.w - down * _SwFallDir.w - strand * 0.14); // the first water arrives in tongues
                cover *= lerp(1.0, smoothstep(0.0, 0.10, down), veil);
                clip(cover - 0.004);

                float3 toCam = _WorldSpaceCameraPos - p;
                float dist = max(length(toCam), 0.05);
                float3 V = toCam / dist;
                float3 side = float3(_SwFallDir.y, 0.0, -_SwFallDir.x);
                float3 N = normalize(i.normal + side * (bump.x * 0.55) + float3(0.0, bump.y * 0.22, 0.0));
                if (dot(N, V) < 0.0) N = -N;
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float here = max(dot(p - _WorldSpaceCameraPos, GetViewForwardDir()), 0.05);
                cover *= saturate((SwBehind(uv, here) - here) * 6.0 + 0.25);

                SwSunlight light = SwWaterLight(SwWaterShadow(p));
                // clear part: the rock behind, bent and tinted, with the sun glowing through
                float2 off = bump * (0.030 * saturate(3.0 / here));
                half3 glass = SwSceneAt(clamp(uv + off, 0.002, 0.998)) * half3(0.66, 0.90, 0.88);
                glass = lerp(glass, _Glass.rgb * light.inside, lerp(0.85, 0.42, smoothstep(0.0, 0.30, down))); // thick like the river at the edge, then thin
                glass += _Glass.rgb * light.colour * (0.55 * pow(saturate(dot(-V, light.dir)), 3.0));
                half fresnel = 0.03 + 0.80 * pow(1.0 - saturate(dot(N, V)), 4.0);
                glass = lerp(glass, SwSkyColor(reflect(-V, N)), fresnel * 0.7);
                float3 H = SafeNormalize(light.dir + V);
                glass += light.colour * (pow(saturate(dot(N, H)), 90.0) * 1.6);

                // white part: soft blue shade between the strands
                half lit = 0.58 + 0.42 * saturate(dot(N, light.dir) * 0.6 + 0.4);
                half3 white = light.white * lerp(half3(0.24, 0.49, 0.61), half3(0.78, 0.86, 0.88), smoothstep(0.30, 1.00, strand + (b.b - 0.45) * 0.95)) * lit;
                half torn2 = smoothstep(0.14, 0.72, down + (strand - 0.5) * 0.85 + 0.05 * i.sheet);
                half3 c = lerp(glass, white, torn2);
                c = SwFogged(c, p);
                return half4(c * cover, cover);
            }
            ENDHLSL
        }
    }
}
