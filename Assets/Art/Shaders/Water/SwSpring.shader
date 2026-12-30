// The hot spring: milky aqua water, pale at the rim, with small bubbles rising in the middle.
Shader "Stillwind/Spring"
{
    Properties
    {
        _Rim ("At the rim", Color) = (0.800, 0.950, 0.900, 1)
        _Middle ("In the middle", Color) = (0.360, 0.790, 0.800, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-17" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Art/Shaders/Water/SwWater.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Rim, _Middle;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 uv0 : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 at : TEXCOORD1; // metres from the middle, and where in the pool: the deck begins at z = 3.09
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.at = float3(v.uv0.x, v.positionOS.xz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                clip(max(abs(i.at.y) - 1.75, 3.088 - i.at.z)); // no water on the planks
                float3 p = i.posWS;
                float dist = distance(p, _WorldSpaceCameraPos), r = i.at.x, t = _SwTime.x;
                float2 lazy = float2(sin(t * 0.21), cos(t * 0.17)) * 0.35;
                float2 small = SwChop(p.xz, 1.05, lazy * 1.8 + float2(t * 0.050, t * -0.034));
                float2 slow = SwChop(p.xz, 3.4, lazy * 2.4 + float2(t * -0.040, t * 0.062));
                half2 milk = SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, p.xz * 0.075 + lazy * 0.06 + slow * 0.05, 0).rg;

                // bubbles come up in the middle and leave small rings
                float busy = smoothstep(2.6, 0.4, r + (milk.x - 0.5) * 1.6);
                float3 pops = SwRainRings(p.xz * 1.25 + 5.0, 0.42 * busy, dist), rain = SwRainRings(p.xz, _SwWeather.y, dist);
                float4 rings = SwRipples(p.xz);
                float2 broad = slow * 0.030 + rings.xy * 0.7;

                half lace = SwLace(p.xz * 0.36 + lazy * 0.25, dist);
                SwWaterSpot w;
                w.posWS = p; w.positionCS = i.positionCS;
                w.slope = broad + small * 0.042 + rings.xy * 0.3 + pops.xy * 0.45 + rain.xy;
                w.broad = broad;
                w.bed = 0.55;
                w.lace = lace;
                w.foam = saturate(0.30 * smoothstep(2.9, 3.55, r) + 0.24 * busy + rings.w * 0.6 + rain.z + pops.z * 0.7);
                w.edge = 0.05; w.froth = 0.6;
                w.rough = 0.10;
                w.thin = 0; w.lens = rings.z;
                w.shadow = SwWaterShadow(p); w.cast = 1; // shallow: the shadow lies on the bed

                // minerals: the water glows from inside and hides the bottom after a hand's breadth
                half rim = smoothstep(1.0, 3.5, r + (milk.x - 0.5) * 1.7);
                half3 tint = lerp(_Middle.rgb, _Rim.rgb, rim);
                tint = lerp(tint, half3(0.90, 0.95, 0.90), saturate(milk.y - 0.48) * 0.8);
                SwWaterLook k;
                k.shallow = tint; k.mid = tint; k.deep = tint * 0.86;
                k.soak = float3(0.5, 0.12, 0.12); k.murk = 4.2; k.bend = 0.10; k.mirror = 0.03; k.march = 0.7; k.island = 0; k.dapple = 0.8;

                half4 c = 1;
                bool above = IS_FRONT_VFACE(face, true, false);
                UNITY_BRANCH if (above)
                {
                    float drop;
                    c = SwWaterFromAbove(w, k, drop);
                    c.rgb = SwFogged(c.rgb, p);
                }
                else c.rgb = SwWaterFromBelow(w, k);
                return half4(c.rgb * c.a, c.a);
            }
            ENDHLSL
        }
    }
}
