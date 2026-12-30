// The river: clear over the pebbles at its banks, deep green in its pools, quick and bright between them. The current carries lines
// of foam, parts around rocks, breaks white over rapids and boils under the waterfall. When the sluice opens a little stream
// trickles down the bed first, then the river arrives as a rolling front. When it is dry only puddles are left.
Shader "Stillwind/River"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.260, 0.600, 0.570, 1)
        _Mid ("Middle", Color) = (0.110, 0.430, 0.470, 1)
        _Deep ("Deep", Color) = (0.060, 0.290, 0.360, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-18" "IgnoreProjector" = "True" }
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
            TEXTURE2D(_SwRiverMap); SAMPLER(sampler_SwRiverMap); // see RiverBed.Paint
            float4 _SwRiverSeep; // the little stream: x how strong, y metres it has come, z how high it squeezes out under the gate; w 1 / length of the river
            float4 _SwRiver;    // x how full, y metres the water front has come, z clock of the current, w seconds since water went over the edge
            float4 _SwFallPool; // xz where the fall lands, y how strong, w metres along the river where it starts to fall
            float4 _SwFallDir;  // w seconds the water needs to fall
            float _SwFallFoot;  // metres along the river where it has landed

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 along : NORMAL;       // xz the way the water runs, y metres down to the bed
                float4 uv0 : TEXCOORD0;      // metres along, metres across, 0 middle .. 1 bank, extra height behind the gate
                float4 uv1 : TEXCOORD1;      // speed, white water, how far puddles sink, half width
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float4 at : TEXCOORD1;       // metres along, metres across, 0 middle .. 1 bank, how much of the water here is the little stream
                float3 flow : TEXCOORD2;     // speed, white water, how full right here
                float2 along : TEXCOORD3;
            };

            // Height of standing waves over rapids. They stay in place while the water runs through them.
            float Standing(float2 q) { return 0.055 * sin(q.y * 2.3 + sin(q.x * 1.1) * 0.9) + 0.040 * sin(q.y * 3.9 - q.x * 1.7 + 1.3) + 0.030 * sin(q.y * 1.1 + q.x * 2.3); }
            // Where the front is, seen from s metres down the river: above the fall it runs on while the first water is still in the air.
            float FrontFrom(float s) { return _SwRiver.y + (s < _SwFallPool.w + 1.2 ? min(_SwRiver.w * 36.0, 12.0) : 0.0); }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float s = v.uv0.x, bank = v.uv0.z;
                // the same sums as RiverCourse.LevelAt
                float reach = FrontFrom(s), b = s - reach + 1.5;
                float basin = s < _SwFallPool.w + 1.2 ? 0.0 : smoothstep(1.3, 2.6, _SwRiver.w) * (1.0 - smoothstep(6.0, 13.0, s - _SwFallFoot)); // the pool under the fall is full first
                float f = max(_SwRiver.x * (1.0 - smoothstep(reach - 9.0, reach + 1.0, s)), basin);
                float y = v.positionOS.y + v.uv0.w * f - (1.0 - f) * 1.15 - v.uv1.z * (1.0 - smoothstep(0.0, 0.3, f));
                y += exp(-b * b * 0.30) * 0.26 * (1.0 - bank * bank * 0.6) * _SwRiver.x;
                y += v.uv1.y * f * Standing(float2(v.uv0.y, s)) * (1.0 - bank * bank);
                // and as RiverCourse.SeepOver
                float gush = _SwRiverSeep.z * exp(-max(s - 1.2, 0.0) / 2.3);
                float over = _SwRiverSeep.x < 0.004 ? -1.0 : 0.34 * _SwRiverSeep.x * (1.0 - smoothstep(_SwRiverSeep.y - 5.0, _SwRiverSeep.y, s)) - 0.05 + 0.92 * gush;
                float stream = v.positionOS.y - v.along.y + over * (1.0 - min(0.35 * gush, 0.08) * v.uv0.y * v.uv0.y); // it bulges in the middle, and still fills the whole gate
                o.at.w = smoothstep(-0.02, 0.10, over) * saturate((stream - y) * 12.0 + 0.6);
                y = max(y, stream);
                o.posWS = TransformObjectToWorld(float3(v.positionOS.x, y, v.positionOS.z));
                o.at.xyz = v.uv0.xyz;
                o.flow = float3(v.uv1.xy, f);
                o.along = v.along.xz;
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 p = i.posWS;
                float dist = distance(p, _WorldSpaceCameraPos);
                float bank = i.at.z, full = i.flow.z, behind = i.at.x - FrontFrom(i.at.x) + 1.5, front = exp(-behind * behind * 0.30) * _SwRiver.x;
                float2 along = i.along / max(length(i.along), 0.01), side = float2(along.y, -along.x);
                float4 map = SAMPLE_TEXTURE2D(_SwRiverMap, sampler_SwRiverMap, float2(i.at.x * _SwRiverSeep.w, bank * (i.at.y < 0.0 ? -0.5 : 0.5) + 0.5));
                float little = i.at.w, gush = _SwRiverSeep.z * exp(-max(i.at.x - 0.6, 0.0) * 0.26) * little; // the stream that runs before the river does
                float speed = max(i.flow.x * full * lerp(1.0, 0.35, bank * bank) * (0.25 + 1.5 * map.b), little * (1.5 + 2.6 * gush));
                float wild = saturate(full * 1.3 - 0.3);
                float white = saturate(max(i.flow.y * full * lerp(1.0, 0.75, bank), gush * 1.25));

                // two copies of every pattern ride with the current and take turns, so nothing ever stretches out. Mixed half and half
                // they would turn into mush: the difference to their average is made as strong again as in one of them
                float2 q = i.at.yx;                                      // across, along
                float beat = _SwRiver.z * 0.52, pa = frac(beat), pb = frac(beat + 0.5), wa = 1.0 - abs(pa * 2.0 - 1.0), firm = 1.0 / sqrt(wa * wa + (1.0 - wa) * (1.0 - wa));
                float reach = speed / 0.52;
                float2 qa = q - float2(0.0, (pa - 0.5) * reach), qb = q - float2(0.0, (pb - 0.5) * reach);
                float2 ja = frac(floor(beat) * float2(0.37, 0.21)), jb = frac(floor(beat + 0.5) * float2(0.23, 0.41) + 0.5);
                const float2 big = float2(0.40, 0.19), small = float2(1.15, 0.55), silk = float2(0.340, 0.105);
                // the lines wander from side to side, and the water that carries them follows
                float2 roam = SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, q * float2(0.050, 0.034), 0).rg - 0.5;
                float2 sway = float2(roam.x * 2.6 + 0.16 * sin(q.y * 0.8 + roam.y * 6.0), 0.0);
                float2 n = lerp(SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalA, sampler_TrilinearRepeat, qb * big + jb).rg),
                                SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalA, sampler_TrilinearRepeat, qa * big + ja).rg), wa);
                float2 m = lerp(SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalB, sampler_TrilinearRepeat, qb * small + ja.yx).rg),
                                SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalB, sampler_TrilinearRepeat, qa * small + jb.yx).rg), wa);
                half3 fa = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, qa * float2(0.31, 0.125) + ja).rgb;
                half3 fb = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, qb * float2(0.31, 0.125) + jb).rgb;
                half2 sa = half2(SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, (qa + sway) * silk + jb).b, SAMPLE_TEXTURE2D(_SwFbmTex, sampler_TrilinearRepeat, qa * float2(0.10, 0.034) + ja).r);
                half2 sb = half2(SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, (qb + sway) * silk + ja).b, SAMPLE_TEXTURE2D(_SwFbmTex, sampler_TrilinearRepeat, qb * float2(0.10, 0.034) + jb).r);
                half3 strands = saturate(0.42 + (lerp(fb, fa, wa) - 0.42) * firm);
                half2 thread = saturate(0.42 + (lerp(sb, sa, wa) - 0.42) * firm); // x long silky lines, y slow patches that drift along

                float2 local = n * (0.030 + 0.110 * saturate(speed * 0.4) + 0.20 * white) + m * (0.020 + 0.070 * saturate(speed * 0.5) + 0.10 * white);
                local.x += (thread.x - 0.42) * 0.17 * saturate(speed * 0.55);
                local.y += white * full * (Standing(q + float2(0.0, 0.12)) - Standing(q - float2(0.0, 0.12))) / 0.24 * (1.0 - bank * bank);
                local.y -= front * 0.36 * behind;
                float2 broad = side * local.x + along * local.y;

                // the pool under the waterfall: rings roll away from where the water lands
                float2 away = p.xz - _SwFallPool.xz;
                float r = length(away), boil = _SwFallPool.y * step(_SwFallPool.w + 1.0, i.at.x) * saturate((_SwRiver.w - _SwFallDir.w) * 1.5);
                float turn = r * 2.5 - _SwTime.x * 5.4 + (strands.r - 0.5) * 1.4, fade = boil * exp(-r * 0.20) * saturate(r * 0.5);
                broad += away / max(r, 0.1) * (cos(turn) * fade * 0.24);
                half ring = pow(saturate(sin(turn) * 0.5 + 0.5), 5.0) * fade;
                half churn = boil * smoothstep(5.2, 1.2, r + (strands.g - 0.4) * 2.2);

                float4 rings = SwRipples(p.xz);
                float3 far = SwFarRings(p.xz), rain = SwRainRings(p.xz, _SwWeather.y, dist);

                // foam: long lines the current draws, two arms behind every rock, solid over rapids, in the front and under the fall
                float brisk = smoothstep(0.35, 1.9, speed), wash = saturate(exp(min(behind, 0.0) * 0.17)) * step(behind, 1.5) * _SwRiver.x * (1.0 - full * 0.4);
                half lines = brisk * map.a * smoothstep(0.32, 0.62, thread.y) * saturate(full * 2.0);
                half ridge = smoothstep(0.50, 0.86, thread.x) * smoothstep(0.24, 0.62, strands.r + strands.g * 0.4); // soft threads that break off and begin again
                half wake = map.r * saturate(speed * 1.1) * lerp(0.78, 1.10, strands.g);
                half lace = strands.r * 0.55 + strands.b * 0.45;
                lace = lerp(lace, strands.r * 0.75 + strands.g * 0.35, saturate(churn + front + gush));
                half foam = white * 0.80 + 0.26 * smoothstep(0.70, 0.96, bank) * saturate(speed) * wild;
                foam = max(max(foam, wake), max(front * 0.96, wash * 0.62));
                foam = max(foam, max(churn * 1.08, ring * 0.72));
                foam = max(foam, 0.52 * boil * exp(-r * 0.10));

                SwWaterSpot w;
                w.posWS = p; w.positionCS = i.positionCS;
                w.slope = broad + rings.xy + far.xy + rain.xy;
                w.broad = broad * 0.60 + rings.xy * 0.5;
                float deep = p.y - SwHeight(p.xz);
                half salt = smoothstep(1.60, 0.30, p.y); // near its mouth it takes the colours of the sea
                w.bed = deep * lerp(lerp(0.42, 1.12, map.g), 1.0, salt); // the bed lies evenly deep, its pools and bars are painted
                w.lace = lace; w.foam = saturate(foam + rings.w * 0.75 + far.z + rain.z);
                w.edge = 0.06 + 0.12 * saturate(speed); w.froth = lerp(0.35, 1.0, saturate(speed * 2.0));
                w.rough = saturate(0.05 + 0.14 * saturate(speed * 0.5) + 0.40 * white + 0.40 * churn);
                w.thin = saturate(white * 0.35 + front * 0.6); w.lens = rings.z;
                w.shadow = SwWaterShadow(p); w.cast = 1; // shallow: the shadow lies on the bed

                SwWaterLook k;
                k.shallow = lerp(_Shallow.rgb, half3(0.435, 0.847, 0.796), salt); k.mid = lerp(_Mid.rgb, half3(0.165, 0.561, 0.659), salt); k.deep = lerp(_Deep.rgb, half3(0.078, 0.314, 0.435), salt);
                k.soak = float3(0.46, 0.085, lerp(0.105, 0.060, salt)); k.murk = lerp(0.58, 0.30, salt); k.bend = 0.10; k.mirror = lerp(0.24, 0.02, saturate(max(full, little) * 3.0)); k.march = 0.7; k.island = 0; // puddles are little mirrors
                k.dapple = 0.42 * smoothstep(-0.1, 0.5, p.y) * (1.0 - 0.6 * saturate(speed * 0.4)); // the sea's own light takes over at the mouth

                half4 c = 1;
                bool above = IS_FRONT_VFACE(face, true, false);
                UNITY_BRANCH if (above)
                {
                    float drop;
                    c = SwWaterFromAbove(w, k, drop);
                    // long soft lines the current draws on its way
                    half drawn = ridge * lines * lerp(0.34, 0.56, saturate(dist * 0.03)) * saturate(drop * 4.0);
                    c.rgb = lerp(c.rgb, half3(0.90, 0.96, 0.96) * SwWaterLight(w.shadow).white, drawn);
                    half rim = saturate(1.0 - abs(drop - 0.035) / 0.035) * 0.72; // the edge of the water draws a fine broken line
                    half thin = lerp(saturate(drop * 30.0), saturate(0.12 + drop * 3.2), saturate(full * 3.3)); // a hand's breadth of clear water hides no pebble, but a puddle mirrors up to its rim
                    c.a *= max(thin, SwFoam(w.lace, max(w.foam, rim * w.froth)));
                    c.rgb = SwFogged(c.rgb, p);
                }
                else c.rgb = SwWaterFromBelow(w, k);
                // in the dry bed puddles fill the hollows between low bars of pebbles, with a damp rim around them. The first little stream finds its way there too
                half damp = 0;
                UNITY_BRANCH if (full < 0.3)
                {
                    half bars = SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, p.xz * 0.10, 4).r, lumps = SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, p.xz * 0.31, 2).g;
                    float hollow = deep - (0.19 * smoothstep(0.36, 0.66, bars) + 0.06 * lumps) * (1.0 - 0.65 * little);
                    half dry = 1.0 - full / 0.3;
                    c.a *= lerp(1.0, smoothstep(0.0, 0.03, hollow), dry);
                    damp = 0.34 * dry * smoothstep(-0.09, 0.0, hollow) * saturate(deep * 20.0) * (1.0 - c.a);
                }
                half melt = smoothstep(0.05, 0.75, p.y + (strands.r - 0.42) * 0.30); // melts into the sea in long tongues, before the two surfaces meet
                c.a *= melt; damp *= melt;
                clip(c.a + damp - 0.004);
                return half4(c.rgb * c.a, c.a + damp);
            }
            ENDHLSL
        }
    }
}
