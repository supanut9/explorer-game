// The lake: dark, clear and still, a mirror for the mountain, with cat's paws where a gust touches it.
Shader "Stillwind/Lake"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.545, 0.760, 0.610, 1)
        _Mid ("Middle", Color) = (0.170, 0.440, 0.420, 1)
        _Deep ("Deep", Color) = (0.065, 0.215, 0.255, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-19" "IgnoreProjector" = "True" }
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
                half4 _Shallow, _Mid, _Deep;
            CBUFFER_END
            float4 _SwLakeBob; // xy phases, z height, w how hard the open gate draws

            struct Attributes { float4 positionOS : POSITION; float4 uv0 : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float pull : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                // the same two slow waves as SeaWaves.LakeHeight
                o.posWS.y += _SwLakeBob.z * (sin(dot(o.posWS.xz, float2(0.55, 0.31)) - _SwLakeBob.x) + 0.7 * sin(dot(o.posWS.xz, float2(-0.38, 0.62)) - _SwLakeBob.y));
                o.pull = v.uv0.x * _SwLakeBob.w;
                o.posWS.y -= o.pull * o.pull * 0.10;
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 p = i.posWS;
                float dist = distance(p, _WorldSpaceCameraPos);
                float gust = SwGust(p.xz);
                // cat's paws: only the strongest breath of a gust ruffles the mirror, in small ragged patches
                float ragged = SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, (p.xz - _SwWind.xy * _SwScroll.x) * 0.031, 0).r - 0.5;
                float paw = smoothstep(0.62, 1.18, gust + ragged * 0.75);
                float2 wind = _SwWind.xy * _SwTime.x;
                float2 fine = SwChop(p.xz, 1.25, wind * 0.32) * (0.010 + 0.125 * paw);
                float2 wide = SwChop(p.xz, 7.1, wind * 0.42) * (0.013 + 0.052 * paw);
                float2 bob = _SwLakeBob.z * (float2(0.55, 0.31) * cos(dot(p.xz, float2(0.55, 0.31)) - _SwLakeBob.x)
                                             + float2(-0.38, 0.62) * (0.7 * cos(dot(p.xz, float2(-0.38, 0.62)) - _SwLakeBob.y)));
                float4 rings = SwRipples(p.xz);
                float3 far = SwFarRings(p.xz), rain = SwRainRings(p.xz, _SwWeather.y, dist);
                float2 broad = wide + bob + rings.xy * 0.6 + far.xy;

                // Where the open gate drinks: strands of foam drawn toward it. The two pictures are mixed, not their places: those drift apart as time
                // goes by, and in between the strands would wind up finer and finer.
                half lace = lerp(SwLace(p.xz * 0.46, dist), SwLace(float2(p.x * 0.42, p.z * 0.16 + _SwTime.x * 0.38)), saturate(i.pull * 5.0));
                half foam = saturate((i.pull - 0.34) * 1.05) + rings.w * 0.55 + far.z + rain.z;

                SwWaterSpot w;
                w.posWS = p; w.positionCS = i.positionCS;
                w.slope = broad + fine + rain.xy + rings.xy * 0.35;
                w.broad = broad * 0.62 + fine * 0.20 + rain.xy * 0.25;
                w.bed = p.y - SwHeight(p.xz);
                w.lace = lace; w.foam = saturate(foam); w.edge = 0.045; w.froth = 0.42 + 0.40 * paw;
                w.rough = saturate(0.02 + 0.34 * paw + 0.25 * _SwWeather.y);
                w.thin = 0; w.lens = rings.z;
                w.shadow = SwWaterShadow(p, w.cast);

                SwWaterLook k;
                k.shallow = _Shallow.rgb; k.mid = _Mid.rgb; k.deep = _Deep.rgb;
                k.soak = float3(0.50, 0.20, 0.27); k.murk = 0.42; k.bend = 0.13; k.mirror = 0.075; k.march = 1; k.island = 1; k.dapple = 0;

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
