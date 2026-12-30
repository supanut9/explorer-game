// Wild stone: rocks, boulders, cliffs. Cracks and layers come from the ground's own cliff picture and run on from stone to stone.
// Moss and snow lie where the stone faces up, with a broken edge; at the foot it takes the colour of the ground, so it looks sunk in.
// Vertex colour: R shade, G tint per piece, B worn edge.
// _Carried 1: the stone moves, on the back of the whale or in a hand. Then it is painted in its own axes and knows nothing of the place it is at.
Shader "Stillwind/Rock"
{
    Properties
    {
        _Tint ("Colour", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _LayerA ("Ground colours", 2DArray) = "" {}
        [NoScaleOffset] _LayerN ("Ground normals", 2DArray) = "" {}
        _Tiling ("Repeats per metre", Float) = 0.14
        _Vary ("Piece variation", Range(0, 1)) = 0.4
        _Edge ("Worn edges", Range(0, 1)) = 0.35
        [Toggle] _Carried ("Moves about", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        #include "Assets/Art/Shaders/World/SwStone.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Tiling, _Vary, _Edge, _Carried;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 color : COLOR;
                half4 soil : TEXCOORD2; // colour of the ground around it, a how damp the place is
                half2 drift : TEXCOORD3; // x the same soft change of brightness as on the ground, y snow around it
                float3 own : TEXCOORD4; // where the picture is painted: the place in the world, or on the stone itself
                half3 bed : TEXCOORD5;  // which way the ground under it faces
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.own = o.posWS;
                o.bed = half3(0, 1, 0);
                if (_Carried > 0.5)
                {
                    float3x3 m = (float3x3)GetObjectToWorldMatrix();
                    o.own = v.positionOS.xyz * float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22)) + 7.3;
                    o.soil = half4(0.21, 0.27, 0.09, 0.62); o.drift = half2(1.0, 0.0);
                    return o;
                }
                float2 xz = o.posWS.xz, uv = SwUv(xz);
                o.bed = SwGroundNormal(xz);
                half4 A = SAMPLE_TEXTURE2D_LOD(_SwGroundA, sampler_LinearClamp, uv, 1), G = SAMPLE_TEXTURE2D_LOD(_SwGroundB, sampler_LinearClamp, uv, 1);
                float3 root, tip;
                SwGrassTint(xz, o.posWS.y, A.a, A.b, SwLife(xz), root, tip);
                half3 soil = lerp(root, tip, 0.45) * 0.80;
                soil = lerp(soil, half3(0.26, 0.17, 0.09), A.r);
                soil = lerp(soil, half3(0.62, 0.49, 0.29), G.r);
                soil = lerp(soil, half3(0.27, 0.25, 0.22), G.g);
                o.drift.y = smoothstep(0.35, 0.65, G.b);
                o.soil.rgb = lerp(soil, SW_SNOW, o.drift.y);
                o.soil.a = saturate(0.30 + 0.45 * G.a + 0.35 * A.b - 0.35 * A.a) * (1.0 - G.r);
                o.drift.x = 0.80 + 0.216 * (SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, xz * 0.019, 0).g + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, xz * 0.0043, 0).b);
                return o;
            }

            half4 Pick(TEXTURE2D_ARRAY(t), float2 uv, float2 gx, float2 gy, int l) { return SAMPLE_TEXTURE2D_ARRAY_GRAD(t, sampler_TrilinearRepeat_Aniso4, uv, l, gx, gy); }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                bool carried = _Carried > 0.5;
                float3 at = i.posWS, p = i.own, dx = ddx(p), dy = ddy(p); // at: in the world, p: in the picture
                float dist = distance(at, _WorldSpaceCameraPos);
                half3 N = normalize(i.normalWS), T = half3(1, 0, 0), B = half3(0, 1, 0);
                // The flat face chooses the side the picture comes from, so it turns at an edge. Splinters of the mesh, a pixel wide, look anywhere: there the round normal knows better
                half3 side = normalize(cross(dy, dx)), round = carried ? TransformWorldToObjectDir(N) : N;
                side = abs(lerp(round, side * sign(dot(side, round)), smoothstep(0.80, 0.92, abs(dot(side, round)))));
                float2 uv = p.xy, gx = dx.xy, gy = dy.xy;
                if (side.y > 0.80) { uv = p.xz; gx = dx.xz; gy = dy.xz; B = half3(0, 0, 1); }
                else if (side.x > side.z) { uv = p.zy; gx = dx.zy; gy = dy.zy; T = half3(0, 0, 1); }

                half rise = N.y;
                if (carried) { T = TransformObjectToWorldDir(T); B = TransformObjectToWorldDir(B); rise = TransformWorldToObjectDir(N).y; }

                // near and far size of the picture, as on the ground
                float far = smoothstep(16.0, 70.0, dist), k = _Tiling * lerp(1.0, 0.29, step(0.5, far));
                half4 a = Pick(_LayerA, uv * k, gx * k, gy * k, 5), n = Pick(_LayerN, uv * k, gx * k, gy * k, 5);
                half mixing = 1.0 - abs(far * 2.0 - 1.0);
                UNITY_BRANCH if (mixing > 0.01)
                {
                    k = _Tiling * lerp(0.29, 1.0, step(0.5, far));
                    a = lerp(a, Pick(_LayerA, uv * k, gx * k, gy * k, 5), mixing * 0.5);
                    n = lerp(n, Pick(_LayerN, uv * k, gx * k, gy * k, 5), mixing * 0.5);
                }
                // A face that looks between two sides shows both pictures, raised stone first. With a hard choice the narrow faces at a corner became strips that fit nowhere
                half3 bump = T * (n.r * 2.0 - 1.0) + B * (n.g * 2.0 - 1.0);
                half other = side.y > 0.80 ? 0.0 : saturate(0.5 - abs(side.x - side.z) * 2.5) * saturate((45.0 - dist) * 0.1);
                UNITY_BRANCH if (other > 0.01)
                {
                    bool turned = side.x > side.z;
                    float2 uv2 = turned ? p.xy : p.zy, gx2 = turned ? dx.xy : dx.zy, gy2 = turned ? dy.xy : dy.zy;
                    half3 T2 = turned ? half3(1, 0, 0) : half3(0, 0, 1);
                    if (carried) T2 = TransformObjectToWorldDir(T2);
                    k = _Tiling * lerp(1.0, 0.29, step(0.5, far));
                    half4 a2 = Pick(_LayerA, uv2 * k, gx2 * k, gy2 * k, 5), n2 = Pick(_LayerN, uv2 * k, gx2 * k, gy2 * k, 5);
                    half share = smoothstep(0.20, 0.80, other + (a2.a - a.a) * other * 1.6);
                    a = lerp(a, a2, share);
                    bump = lerp(bump, T2 * (n2.r * 2.0 - 1.0) + B * (n2.g * 2.0 - 1.0), share);
                    n = lerp(n, n2, share);
                }
                half2 plain = n.rg;
                SwStoneGrain(uv, gx, gy, dist, a, n);
                bump += T * (n.r - plain.r) * 2.0 + B * (n.g - plain.g) * 2.0; // what the fine grain has added
                half4 w1 = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, p.xz * 0.11 + p.y * 0.05, 0);
                half4 w2 = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, p.xz * 0.53 + p.y * 0.19);

                half shade = 0.25 + 0.75 * i.color.r, piece = i.color.g - 0.5;
                half3 col = a.rgb * _Tint.rgb * SwStrata(p, dist) * i.drift.x;
                col *= (1.0 + piece * 0.45 * _Vary) * lerp(half3(1, 1, 1), piece > 0.0 ? half3(1.08, 1.0, 0.90) : half3(0.93, 1.0, 1.08), abs(piece) * 2.0 * _Vary);
                col = lerp(col, col * 1.28 + 0.02, i.color.b * _Edge * (0.4 + 0.6 * a.a));
                col *= lerp(half3(0.66, 0.68, 0.76), half3(1, 1, 1), shade);
                half3 nrm = normalize(N + bump);
                half smooth = n.b * 0.75, open = shade * lerp(1.0, n.a, 0.85), wrap = 0.14;

                // moss: flat places first, hollows before bumps, more of it where it is damp
                half up = rise * 0.65 + (carried ? rise : nrm.y) * 0.35 + (w1.b - 0.5) * 0.75 + (w2.g - 0.5) * 0.60 + (0.5 - a.a) * 0.18;
                half moss = smoothstep(0.70, 0.84, up + i.soil.a * 0.34);
                UNITY_BRANCH if (moss > 0.01)
                {
                    float2 q = p.xz * 0.40;
                    half4 g = Pick(_LayerA, q, dx.xz * 0.40, dy.xz * 0.40, 9), gn = Pick(_LayerN, q, dx.xz * 0.40, dy.xz * 0.40, 9);
                    moss *= smoothstep(0.03, 0.10, g.g - g.b); // the picture brings its own bare spots
                    half lum = dot(g.rgb, half3(0.33, 0.45, 0.22));
                    col = lerp(col, lerp(g.rgb, i.soil.rgb * (0.25 + 3.4 * lum), 0.62) * (0.75 + 0.25 * shade), moss);
                    nrm = normalize(lerp(nrm, N + half3(gn.r * 2.0 - 1.0, 0.25, gn.g * 2.0 - 1.0), moss));
                    smooth = lerp(smooth, 0.08, moss); open = lerp(open, shade * gn.a, moss); wrap += 0.22 * moss;
                }

                // the foot stands in the ground, and the ground climbs up a little: snow piles up, on a bare wall one stone grows out of the other
                half3 bed = normalize(i.bed);
                half snowy = i.drift.y, wall = smoothstep(0.22, 0.38, 1.0 - bed.y);
                float above = carried ? 100.0 : (p.y - SwHeight(p.xz)) * bed.y; // straight out of the ground
                float climb = 0.056 / _Tiling * (1.0 + 0.6 * snowy + 0.8 * wall); // higher on a cliff than on a small rock
                half foot = 1.0 - smoothstep(0.0, climb, above + (w2.r - 0.5) * 2.0 * climb);
                col = lerp(col, i.soil.rgb * lerp(0.45 + 0.70 * a.a, 0.92, snowy), foot * lerp(0.75, 0.92, snowy) * (1.0 - wall * lerp(1.0, 0.8, snowy)));
                nrm = normalize(lerp(nrm, bed, foot * lerp(0.45, 0.85, max(snowy, wall))));
                open *= lerp(lerp(0.55, 0.94, max(snowy, wall)), 1.0, smoothstep(0.0, climb * 1.4, above));

                // snow: a few patches first, higher up a cover, never on walls
                half high = carried ? 0.0 : smoothstep(72.0, 96.0, p.y + (w1.r - 0.5) * 34.0);
                half snow = high > 0.0 ? smoothstep(0.0, 0.10, up - lerp(1.05, 0.40, high)) : 0.0;
                col = lerp(col, SW_SNOW * (0.88 + 0.24 * w2.r), snow);
                nrm = normalize(lerp(nrm, N + half3(0, 0.35, 0), snow * 0.8));
                smooth = lerp(smooth, 0.24, snow); wrap += 0.18 * snow;

                // dark and wet where the sea reaches
                half tide = carried ? 0.0 : 1.0 - smoothstep(0.25, 1.25, p.y + (w1.g - 0.5) * 1.6);
                col *= lerp(half3(1, 1, 1), half3(0.48, 0.54, 0.50), tide);
                smooth = lerp(smooth, 0.62, tide);

                SwSurface s = SwNewSurface(col, nrm);
                s.smoothness = smooth; s.occlusion = open; s.wrap = wrap;
                SwWeathered(s, at, saturate(shade * 1.6 - 0.4), 0.0);
                half3 c = SwShade(s, at, GetWorldSpaceNormalizeViewDir(at), GetNormalizedScreenSpaceUV(i.positionCS));
                if (at.y < 0.0) c += s.albedo * SwCaustics(at, 0.0);
                return half4(SwFogged(c, at), 1);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionCS = SwShadowClip(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS));
                return o;
            }
            half4 frag(Varyings i) : SV_Target { UNITY_SETUP_INSTANCE_ID(i); LODFadeCrossFade(i.positionCS); return 0; }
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            half frag(Varyings i) : SV_Target { UNITY_SETUP_INSTANCE_ID(i); LODFadeCrossFade(i.positionCS); return i.positionCS.z; }
            ENDHLSL
        }
    }
}
