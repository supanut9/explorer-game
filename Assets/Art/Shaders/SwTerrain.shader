// The ground: ten painted layers chosen from baked masks, slope and height, blended by their own relief
// so grass creeps between cobbles and sand fills cracks. Cliffs are projected from the side.
Shader "Stillwind/Terrain"
{
    Properties
    {
        [NoScaleOffset] _LayerA ("Layer colours", 2DArray) = "" {}
        [NoScaleOffset] _LayerN ("Layer normals", 2DArray) = "" {}
        _Bump ("Bump strength", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-50" "TerrainCompatible" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Assets/Art/Shaders/World/SwStone.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Bump;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            // meadow, dry grass, forest floor, dirt, sand, cliff, snow, pebbles, cobbles, moss
            static const float kTile[10] = { 0.36, 0.40, 0.27, 0.30, 0.22, 0.14, 0.20, 0.33, 0.30, 0.20 };

            void Layer(int l, float3 p, float3 dx, float3 dy, float3 N, float far, float dist, out half4 a, out half4 n, out half3 T, out half3 B)
            {
                float k = kTile[l];
                bool side = (l == 5 || l == 9) && N.y < 0.80;
                float2 uv = p.xz, gx = dx.xz, gy = dy.xz;
                T = half3(1, 0, 0); B = half3(0, 0, 1);
                if (side)
                {
                    if (abs(N.x) > abs(N.z)) { uv = p.zy; gx = dx.zy; gy = dy.zy; T = half3(0, 0, 1); }
                    else { uv = p.xy; gx = dx.xy; gy = dy.xy; }
                    B = half3(0, 1, 0);
                }
                float k2 = lerp(k, k * 0.29, step(0.5, far));
                a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerA, sampler_TrilinearRepeat_Aniso4, uv * k2, l, gx * k2, gy * k2);
                n = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerN, sampler_TrilinearRepeat_Aniso4, uv * k2, l, gx * k2, gy * k2);
                float mixing = 1.0 - abs(far * 2.0 - 1.0); // cross over between near and far tiling
                UNITY_BRANCH if (mixing > 0.01)
                {
                    float k3 = lerp(k * 0.29, k, step(0.5, far));
                    a = lerp(a, SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerA, sampler_TrilinearRepeat_Aniso4, uv * k3, l, gx * k3, gy * k3), mixing * 0.5);
                    n = lerp(n, SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerN, sampler_TrilinearRepeat_Aniso4, uv * k3, l, gx * k3, gy * k3), mixing * 0.5);
                }
                UNITY_BRANCH if (l == 5)
                {
                    SwStoneGrain(uv, gx, gy, dist, a, n);
                    a.rgb *= SwStrata(p, dist);
                }
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.posWS;
                float2 uv = SwUv(p.xz);
                float3 dx = ddx(p), dy = ddy(p);
                float dist = distance(p, _WorldSpaceCameraPos);
                half4 A = SAMPLE_TEXTURE2D(_SwGroundA, sampler_LinearClamp, uv);
                half4 G = SAMPLE_TEXTURE2D(_SwGroundB, sampler_LinearClamp, uv);
                half4 E = SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, uv, 0);   // b distance to the lake, a nearness of a way
                float3 N = SwGroundNormal(p.xz);
                half4 n1 = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, p.xz * 0.019, 0);
                half4 n2 = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, p.xz * 0.135);
                half edge = (n1.r - 0.5) * 0.9 + (n2.g - 0.5) * 0.7;
                half slope = 1.0 - N.y;

                // paint layers over each other
                half w[10];
                w[0] = 1; w[1] = 0; w[2] = 0; w[3] = 0; w[4] = 0; w[5] = 0; w[6] = 0; w[7] = 0; w[8] = 0; w[9] = 0;
                half dry = smoothstep(0.32, 0.68, A.a + edge * 0.35);
                w[1] = dry; w[0] = 1.0 - dry;
                half k = smoothstep(0.30, 0.62, A.b + edge * 0.40);           w[0] *= 1 - k; w[1] *= 1 - k; w[2] = k;
                k = smoothstep(0.62, 0.92, G.a + edge * 0.45) * 0.85;          w[0] *= 1 - k; w[1] *= 1 - k; w[2] *= 1 - k; w[9] = k;
                k = smoothstep(0.30, 0.64, G.r + edge * 0.30);                 w[0] *= 1 - k; w[1] *= 1 - k; w[2] *= 1 - k; w[9] *= 1 - k; w[4] = k;
                k = smoothstep(0.28, 0.60, G.g + edge * 0.35);                 w[0] *= 1 - k; w[1] *= 1 - k; w[2] *= 1 - k; w[9] *= 1 - k; w[4] *= 1 - k; w[7] = k;
                half beach = smoothstep(0.30, 0.75, G.r + edge * 0.20), tread = smoothstep(0.15, 0.95, A.r + edge * 0.30) * beach; // on a beach a way is trodden sand, earth only begins behind it
                k = smoothstep(0.26, 0.66, A.r + edge * 0.38) * (1.0 - beach); w[0] *= 1 - k; w[1] *= 1 - k; w[2] *= 1 - k; w[9] *= 1 - k; w[4] *= 1 - k; w[7] *= 1 - k; w[3] = k;
                k = smoothstep(0.30, 0.62, A.g + edge * 0.30);                 w[0] *= 1 - k; w[1] *= 1 - k; w[2] *= 1 - k; w[9] *= 1 - k; w[4] *= 1 - k; w[7] *= 1 - k; w[3] *= 1 - k; w[8] = k;
                half low = 0.12 * smoothstep(16.0, 6.0, p.y); // down in the valley and by the sea earth and grass cover steeper banks
                k = smoothstep(0.235 + low, 0.345 + low, slope + edge * 0.10);             w[0] *= 1 - k; w[1] *= 1 - k; w[2] *= 1 - k; w[9] *= 1 - k; w[4] *= 1 - k; w[7] *= 1 - k; w[3] *= 1 - k; w[8] *= 1 - k; w[5] = k;
                half snow = max(G.b, _SwWeather.z * 0.9);
                UNITY_BRANCH if (snow > 0.01) // it slides off walls, only some beds of the rock are ledges that hold it. The cap of the peak is painted in G.b
                {
                    half bed = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(p.y * 0.13 + n1.b * 0.6, 0.37), log2(1.0 + dist * 0.06)).r;
                    half wall = slope + edge * 0.10 - (bed - 0.5) * 0.35;
                    snow = max(G.b - smoothstep(0.56, 0.74, wall - 0.55 * smoothstep(88.0, 130.0, p.y)), _SwWeather.z * 0.9 - smoothstep(0.30, 0.50, wall));
                }
                k = smoothstep(0.34, 0.60, snow + edge * 0.35 - slope * 0.05); w[0] *= 1 - k; w[1] *= 1 - k; w[2] *= 1 - k; w[9] *= 1 - k; w[4] *= 1 - k; w[7] *= 1 - k; w[3] *= 1 - k; w[8] *= 1 - k; w[5] *= 1 - k; w[6] = k;

                // keep the strongest three
                int3 id = int3(0, 0, 0);
                half3 best = half3(-1, -1, -1);
                UNITY_LOOP for (int l = 0; l < 10; l++)
                {
                    if (w[l] > best.x) { best = half3(w[l], best.xy); id = int3(l, id.xy); }
                    else if (w[l] > best.y) { best = half3(best.x, w[l], best.y); id = int3(id.x, l, id.y); }
                    else if (w[l] > best.z) { best.z = w[l]; id.z = l; }
                }

                float3 rootTint, tipTint;
                SwGrassTint(p.xz, p.y, A.a, A.b, SwLife(p.xz), rootTint, tipTint);
                half3 lawn = lerp(rootTint, tipTint, 0.52);
                float far = smoothstep(16.0, 70.0, dist);

                half4 a0, m0, a1 = 0, m1 = half4(0.5, 0.5, 0.2, 1), a2 = 0, m2 = half4(0.5, 0.5, 0.2, 1);
                half3 T0, B0, T1 = half3(1, 0, 0), B1 = half3(0, 0, 1), T2 = half3(1, 0, 0), B2 = half3(0, 0, 1);
                Layer(id.x, p, dx, dy, N, far, dist, a0, m0, T0, B0);
                UNITY_BRANCH if (best.y > 0.03) Layer(id.y, p, dx, dy, N, far, dist, a1, m1, T1, B1);
                UNITY_BRANCH if (best.z > 0.05) Layer(id.z, p, dx, dy, N, far, dist, a2, m2, T2, B2);
                // both kinds of grass take the colour of the blades that grow on them, the picture only brings light and dark
                if (id.x < 2) a0.rgb = lawn * (0.45 + (id.x == 0 ? 1.10 : 0.85) * dot(a0.rgb, half3(0.33, 0.45, 0.22)));
                if (id.y < 2) a1.rgb = lawn * (0.45 + (id.y == 0 ? 1.10 : 0.85) * dot(a1.rgb, half3(0.33, 0.45, 0.22)));
                if (id.z < 2) a2.rgb = lawn * (0.45 + (id.z == 0 ? 1.10 : 0.85) * dot(a2.rgb, half3(0.33, 0.45, 0.22)));

                // moss grows over whatever lies there: on flat ground leaves and soil fill the gaps, only on slopes its own grey stones show
                half3 gap = lerp(half3(1, 1, 1), smoothstep(0.06, 0.13, half3(a0.g - a0.b, a1.g - a1.b, a2.g - a2.b)), half3(id.x == 9, id.y == 9, id.z == 9) * smoothstep(0.80, 0.90, N.y));
                best *= lerp(half3(0.04, 0.04, 0.04), half3(1, 1, 1), gap);
                half3 h = half3(best.x + a0.a * 0.55 * saturate(best.x * 6), best.y > 0.03 ? best.y + a1.a * 0.55 * saturate(best.y * 6) : 0, best.z > 0.05 ? best.z + a2.a * 0.55 * saturate(best.z * 6) : 0);
                half top = max(h.x, max(h.y, h.z)) - 0.22;
                half3 b = max(h - top, 0);
                b /= b.x + b.y + b.z;

                half3 col = a0.rgb * b.x + a1.rgb * b.y + a2.rgb * b.z;
                half4 m = m0 * b.x + m1 * b.y + m2 * b.z;
                half2 t0 = (m0.rg * 2 - 1) * b.x, t1 = (m1.rg * 2 - 1) * b.y, t2 = (m2.rg * 2 - 1) * b.z;
                half bump = _Bump * lerp(1.0, 0.55, far);
                half3 nrm = normalize(N + (T0 * t0.x + B0 * t0.y + T1 * t1.x + B1 * t1.y + T2 * t2.x + B2 * t2.y) * bump);

                // big soft colour drift so no two hills match
                half drift = n1.g * 0.6 + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, p.xz * 0.0043, 0).b * 0.6;
                col *= 0.80 + 0.36 * drift;
                UNITY_BRANCH if (tread > 0.01) // many feet have pressed it: a little darker, lumpy instead of rippled
                {
                    half4 lump = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, p.xz * 0.71);
                    col *= 1.0 - tread * (0.16 + 0.12 * smoothstep(0.45, 0.62, lump.r));
                    nrm = normalize(lerp(nrm, N, tread * 0.65) + half3(lump.g - 0.5, 0, lump.b - 0.5) * (0.55 * tread * saturate(1.0 - dist / 60.0)));
                }
                col *= lerp(half3(1, 1, 1), half3(0.74, 0.80, 0.90) * SwSnowShade(), saturate(w[6] * 1.5));   // snow, see SW_SNOW

                // many feet have pressed the snow of a way into a lower, greyer track with lumpy steps
                UNITY_BRANCH if (w[6] > 0.02 && E.a > 0.88)
                {
                    const float2 e = float2(0.9 / 768.0, 0.0);
                    half2 lean = half2(SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, uv + e.xy, 0).a - SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, uv - e.xy, 0).a,
                                       SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, uv + e.yx, 0).a - SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, uv - e.yx, 0).a);
                    half track = smoothstep(0.905, 0.985, E.a + (n2.b - 0.5) * 0.06) * w[6];
                    half4 lump = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, p.xz * 0.83);
                    half steps = smoothstep(0.42, 0.60, lump.r) * track;
                    nrm = normalize(nrm + half3(lean.x, 0, lean.y) * (2.8 * (1.0 - track) * smoothstep(0.0, 0.25, track) + 0.6) + half3(lump.g - 0.5, 0, lump.b - 0.5) * (0.75 * track * saturate(1.0 - dist / 90.0)));
                    col *= lerp(half3(1, 1, 1), half3(0.50, 0.55, 0.64), track * 0.72 + steps * 0.28); // darker than any shadow on fresh snow, so that one sees where the way ends
                }

                // footprints and trodden paths near the player
                half soft = w[4] + w[6] + w[3] * 0.4, print = 0;
                half wetness = 0;
                UNITY_BRANCH if (dist < 24.0)
                {
                    half4 tr = SwTrample(p.xz);
                    half px = SwTrample(p.xz + float2(0.05, 0)).a - SwTrample(p.xz - float2(0.05, 0)).a, pz = SwTrample(p.xz + float2(0, 0.05)).a - SwTrample(p.xz - float2(0, 0.05)).a;
                    nrm = normalize(nrm + half3(px, 0, pz) * 1.5 * saturate(soft));
                    print = tr.a * saturate(soft + 0.15);
                    col *= lerp(half3(1, 1, 1), lerp(half3(0.58, 0.56, 0.54), half3(0.42, 0.55, 0.80), saturate(w[6])), print); // blue at the bottom of a hole in the snow
                }

                SwSurface s = SwNewSurface(col, nrm);
                s.occlusion = lerp(1.0, m.a, 0.85);
                s.smoothness = m.b * 0.75;
                s.wrap = 0.16 + 0.2 * w[6];
                SwWeathered(s, p, 1.0, 0.0);
                // wet sand and stones by the water
                float waterY = 0.0;
                half lakeside = smoothstep(0.0, 0.1, 0.62 - E.b);
                if (lakeside > 0.01 && p.y > 12.0) waterY = _SwIsland.w;
                wetness = (1.0 - smoothstep(0.05, 0.75, p.y - waterY + edge * 0.35)) * (p.y > waterY - 3.0 ? 1.0 : 0.6);
                if (p.y > 12.0 && waterY < 1.0) wetness = 0;
                s.albedo *= 1.0 - 0.42 * wetness;
                s.smoothness = lerp(s.smoothness, 0.72, wetness * 0.8);
                half seep = print * saturate(wetness * 1.6);                 // water seeps into prints beside the sea
                s.albedo *= 1.0 - 0.22 * seep;
                s.smoothness = lerp(s.smoothness, 0.90, seep);

                // rain darkens whatever drinks it, then stands in the hollows of flat ground, between the cobbles first
                UNITY_BRANCH if (_SwWeather.x > 0.02) s.albedo *= 1.0 - 0.16 * _SwWeather.x * saturate(w[2] + w[3] + w[4] + w[8] * 0.6);
                UNITY_BRANCH if (_SwDetail.x > 0.5 && _SwWeather.x > 0.30 && N.y > 0.985 && dist < 70.0)
                {
                    half relief = a0.a * b.x + a1.a * b.y + a2.a * b.z;
                    half pool = smoothstep(0.55, 0.66, n1.b * 0.5 + n2.r * 0.5 + (0.5 - relief) * 0.30) * smoothstep(0.30, 0.85, _SwWeather.x) * smoothstep(0.985, 0.996, N.y);
                    pool *= saturate(w[3] + w[8] + w[7] * 0.6 + w[2] * 0.5 + (w[0] + w[1]) * 0.25) * saturate((70.0 - dist) * 0.04);
                    UNITY_BRANCH if (pool > 0.004)
                    {
                        float3 ring = SwRainRings(p.xz, _SwWeather.y, dist);
                        s.normal = normalize(lerp(s.normal, half3(-ring.x * 0.6, 1.0, -ring.y * 0.6), pool));
                        s.albedo = s.albedo * (1.0 - 0.50 * pool) + ring.z * 0.30 * pool;
                        s.smoothness = lerp(s.smoothness, 0.95, pool);
                        s.occlusion = lerp(s.occlusion, 1.0, pool);
                    }
                }

                half sun = SwSunShadow(p);
                bool covered = p.y < waterY && (waterY < 1.0 || E.b < 0.52); // the bed of the river behind the dam lies lower than the lake, but not under it
                if (covered) sun = lerp(sun, 1.0, saturate((waterY - p.y) * 1.1 - 0.10)); // deeper down the shadow of a boat stays on the surface, see SwShadowDepth
                half3 c = SwShadeLit(s, p, GetWorldSpaceNormalizeViewDir(p), GetNormalizedScreenSpaceUV(i.positionCS), sun * SwCloudShadow(p));
                if (covered) c += s.albedo * SwCaustics(p, waterY) * GetMainLight().color;
                // snow glitter
                if (w[6] > 0.4 && dist < 40.0)
                {
                    float2 cell = floor(p.xz * 38.0);
                    half spot = 1.0 - smoothstep(0.10, 0.42, length(p.xz * 38.0 - cell - 0.5));
                    half3 r = SwHash3(cell) * 2.0 - 1.0;
                    half g = saturate(dot(normalize(r + half3(0, 1.4, 0)), normalize(GetMainLight().direction + GetWorldSpaceNormalizeViewDir(p))));
                    half flash = pow(g, 220.0) * 8.0 * spot * w[6] * (1.0 - dist / 40.0);
                    UNITY_BRANCH if (flash > 0.004) c += GetMainLight().color * (flash * SwSunShadow(p) * SwCloudShadow(p)); // few crystals flash at a time
                }
                return half4(SwFogged(c, p), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(Attributes v) : SV_POSITION { return SwShadowClip(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS)); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half frag(float4 cs : SV_POSITION) : SV_Target { return cs.z; }
            ENDHLSL
        }
    }
}
