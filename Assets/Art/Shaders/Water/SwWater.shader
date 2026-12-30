// The sea: long swell, breakers that roll in, foam, slide up the sand and leave it wet.
Shader "Stillwind/Water"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.435, 0.847, 0.796, 1)
        _Mid ("Middle", Color) = (0.165, 0.561, 0.659, 1)
        _Deep ("Deep", Color) = (0.078, 0.314, 0.435, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }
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
            #include "Assets/Art/Shaders/Water/SwSea.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Shallow, _Mid, _Deep;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 uv0 : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float4 at : TEXCOORD1;   // xy where this water rests, z lift of the swell, w size of the swell
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float2 at = v.positionOS.xz + _WorldSpaceCameraPos.xz; // the net follows whoever looks
                float ground = SwHeight(at);
                float size = SwSwellSize(at, ground);
                float3 swell = SwSwell(at, size, v.uv0.x);
                SwShoreState sh = SwShoreAt(at, ground);
                float y = swell.y + sh.height;
                // on the beach a skin lies on the sand, so the pixel shader can paint swash and wet sand there
                float reach = _SwShore.w * sh.open;
                float skin = 1.0 - smoothstep(reach + 0.05, reach + 0.25, ground);
                y = lerp(min(y, 0.0), max(y, ground + 0.03), skin);
                o.posWS = float3(at.x + swell.x, y, at.y + swell.z);
                o.at = float4(at, swell.y, size);
                o.positionCS = TransformWorldToHClip(o.posWS);
                // never cut by the far plane: the sea ends at the horizon
            #if UNITY_REVERSED_Z
                o.positionCS.z = max(o.positionCS.z, 1e-6 * o.positionCS.w);
            #else
                o.positionCS.z = min(o.positionCS.z, 0.999999 * o.positionCS.w);
            #endif
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 p = i.posWS;
                float2 at = i.at.xy;
                float dist = distance(p, _WorldSpaceCameraPos);
                float pixel = min(max(length(ddx(at)), length(ddy(at))), 200.0);
                float ground = SwHeight(at);
                SwShoreState sh = SwShoreAt(at, ground);
                float level = i.at.z + sh.height;
                // the sand has small bumps the height map does not know: they give the water a ragged edge
                half2 sandy = SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, p.xz * 0.071, 0).rg - 0.5;
                ground += (sandy.r * 0.085 + sandy.g * 0.030) * smoothstep(-0.7, 0.0, ground);

                // long waves
                float lost;
                float2 broad = SwSwellSlope(at, i.at.w, pixel, lost);

                // breakers: slope, and the direction toward land
                float2 toLand = 0;
                float lively = _SwShoreTime.y;
                UNITY_BRANCH if (sh.s < 46.0 && sh.s > -12.0)
                {
                    float2 g = SwOffshoreSlope(at);
                    toLand = -g / max(length(g), 0.3);
                    float steep = (SwBreaker(frac(sh.f + 0.035)) - SwBreaker(frac(sh.f + 0.965))) / 0.07;
                    float2 rise = g * (sh.high * steep * _SwShore.y * 0.5 / sqrt(max(sh.s, 0.0) + 4.0));
                    broad += rise * saturate(1.4 - pixel * 0.35);
                }

                // wind on the water
                float gust = SwGust(p.xz) * lerp(0.45, 1.0, sh.open);
                float2 wind = _SwWind.xy * _SwTime.x;
                float2 fine = SwChop(p.xz, 2.3, wind * 0.55) * (0.045 + 0.17 * gust);
                float2 middle = SwChop(p.xz, 8.7, wind * 1.15) * (0.035 + 0.15 * gust);
                float2 wide = SwChop(p.xz, 47.0, wind * 2.4) * (0.020 + 0.085 * gust);
                float quiet = lerp(0.35, 1.0, smoothstep(0.0, 1.2, level - ground)); // thin water is smooth
                broad += wide + middle * 0.55 * quiet;

                // rings from the player, stones and rain
                float4 rings = SwRipples(p.xz);
                float3 far = SwFarRings(p.xz), rain = SwRainRings(p.xz, _SwWeather.y, dist);
                float2 slope = broad + (fine + middle * 0.45) * quiet + rings.xy + far.xy + rain.xy;
                broad += rings.xy * 0.8 + far.xy + rain.xy * 0.4;

                // foam. The pattern belongs to one breaker and is carried in with it.
                float ff = frac(sh.f + 0.15), fn = sh.n + (sh.f > 0.85 ? 1.0 : 0.0);
                float run = _SwShore.w * sh.open * SwRunUp(sh.f0) * (1.0 - smoothstep(0.0, 6.0, sh.s));
                float2 carried = (p.xz - toLand * (ff * 2.6 + run * 9.0)) * 0.150 + fn * 0.371;
                half lace = SwLace(carried, dist);
                half breaking = smoothstep(15.0, 6.5, sh.s) * sh.strong * lerp(0.55, 1.0, lively);
                half white = breaking * smoothstep(0.02, 0.13, ff) * pow(saturate(1.0 - (ff - 0.13) * 1.18), 1.35);
                float over = level - ground;                                // depth of the moving water over the sand
                half beach = 1.0 - smoothstep(0.0, 5.0, sh.s);
                half rim = beach * exp(-max(over, 0.0) / 0.035) * (0.45 + 0.55 * SwRunUp(sh.f0)) * lerp(0.7, 1.0, sh.open);
                half caps = _SwShoreTime.z * smoothstep(0.28, 0.80, i.at.z + (SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, p.xz * 0.013 - wind * 0.004, 0).r - 0.5) * 1.1) * i.at.w;
                half foam = saturate(max(max(white, rim), caps * 0.8) + rings.w * 0.75 + far.z + rain.z);

                // on the sand: water, then a wet shine that dries
                half cover = sh.s < 6.0 ? smoothstep(-0.004, 0.022, over) : 1.0;
                half wet = 0;
                if (cover < 1.0 && ground > -0.05) wet = SwWetSand(sh, max(ground, 0.0)) * saturate(1.5 - dist / 60.0);
                clip(cover + wet - 0.02);

                SwWaterSpot w;
                w.posWS = p; w.positionCS = i.positionCS;
                w.slope = slope; w.broad = broad * 0.55;
                // paler and darker fields drift through the blue
                w.bed = over * lerp(1.0, 0.62 + 0.86 * SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, at * 0.0085, 0).b, smoothstep(0.8, 3.5, over));
                w.lace = lace; w.foam = foam; w.edge = 0.10 + 0.10 * gust; w.froth = 1;
                w.rough = saturate(0.10 + 0.42 * gust + lost * 1.8);
                w.thin = saturate((i.at.z + sh.height * 1.4) * 1.3 - 0.10) * saturate(over * 0.6) * lerp(0.35, 1.0, lively);
                w.lens = rings.z;
                w.shadow = SwWaterShadow(p, w.cast);

                SwWaterLook k;
                k.shallow = _Shallow.rgb; k.mid = _Mid.rgb; k.deep = _Deep.rgb;
                k.soak = float3(0.46, 0.075, 0.060); k.murk = 0.30; k.bend = 0.11; k.mirror = 0.02; k.march = 0.85; k.island = 0; k.dapple = 0;

                half4 c = 1;
                bool above = IS_FRONT_VFACE(face, true, false);
                UNITY_BRANCH if (above)
                {
                    float drop;
                    c = SwWaterFromAbove(w, k, drop);
                    c.rgb = SwFogged(c.rgb, p);
                }
                else c.rgb = SwWaterFromBelow(w, k);

                // wet sand keeps the picture underneath, a little darker, and catches the sky
                float3 V = normalize(_WorldSpaceCameraPos - p);
                half shine = (0.03 + 0.55 * pow(1.0 - saturate(V.y), 4.0)) * wet;
                half3 sand = SwSkyColor(normalize(float3(-V.x, V.y + 0.02, -V.z))) * shine;
                half dark = saturate(0.30 * wet + shine * 0.6);
                return half4(lerp(sand, c.rgb * c.a, cover), lerp(dark, c.a, cover));
            }
            ENDHLSL
        }
    }
}
