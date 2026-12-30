// Leaves. Cards turn partly toward the camera so crowns look full from every side,
// are lit like one soft volume, glow when the sun is behind them, and rustle when shaken.
Shader "Stillwind/Foliage"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Leaf cluster", 2D) = "white" {}
        _TintLow ("Shade colour", Color) = (0.10, 0.24, 0.06, 1)
        _TintHigh ("Sun colour", Color) = (0.42, 0.60, 0.13, 1)
        _TintAlt ("Second colour", Color) = (0.55, 0.62, 0.14, 1)
        _AltAmount ("Second colour amount", Range(0, 1)) = 0.35
        _Through ("Light through", Range(0, 2)) = 0.8
        _Cutoff ("Cutoff", Range(0.05, 0.9)) = 0.38
        _Turn ("Turn to camera", Range(0, 1)) = 0.72
        _SwaySize ("Sway in metres", Float) = 0.45
        _Flutter ("Flutter", Float) = 0.07
        _Snowy ("Snow at height", Range(0, 1)) = 0
        [HDR] _Glow ("Glow", Color) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        #include "Assets/Art/Shaders/World/SwFir.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            half4 _TintLow, _TintHigh, _TintAlt, _Glow;
            float _AltAmount, _Through, _Cutoff, _Turn, _SwaySize, _Flutter, _Snowy;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR;
            float2 uv : TEXCOORD0; float2 centreXY : TEXCOORD1; float2 centreZSize : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // While playing, tufts close before the lens and those that hide the explorer draw in their leaves. Whole ones, one after the other:
        // a round hole with a dotted rim, or the dark inside of a crown, is no sight of a forest. Only crowns: a bush would fall apart into blots.
        // up: how high above the ground it grows.
        float SwTuft(float3 centre, float reach, float piece, float up)
        {
            float crown = smoothstep(1.3, 1.9, up);
            if (_SwPlayer.w < 0.5 || crown <= 0.0) return 1.0;
            float3 d = centre - _WorldSpaceCameraPos, way = _SwPlayer.xyz + float3(0, 0.85, 0) - _WorldSpaceCameraPos;
            float len2 = dot(way, way);
            if (len2 > 200.0) return 1.0;
            float len = sqrt(len2), t = dot(d, way) / max(len2, 0.01);
            float clear = min(0.62 * len, 2.9);
            float left = smoothstep(clear - 0.8, clear, length(d) - reach + (piece - 0.5) * 0.6);
            float3 off = d - way * saturate(t);
            off.y *= 0.5;
            float gone = smoothstep(0.0, 0.6, length(off) - reach - (0.40 + 0.75 * saturate(t)) + (piece - 0.5) * 0.3);
            return lerp(1.0, min(left, max(gone, 1.0 - smoothstep(0.2, 0.7, (1.0 - t) * len))), crown);
        }

        // seen: by the lens, not by the sun. The shade of a tuft stays where it was.
        float3 SwLeafPosition(Attributes v, bool seen)
        {
            float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
            float3 root = GetObjectToWorldMatrix()._m03_m13_m23;
            float phase = v.color.g;
            if (v.centreZSize.y > 0.001)
            {
                float3 c = TransformObjectToWorld(float3(v.centreXY, v.centreZSize.x));
                float scale = length(GetObjectToWorldMatrix()._m01_m11_m21);
                float a = phase * 6.2831 + sin(_SwTime.x * 1.7 + phase * 40.0) * 0.10 * _SwWind.z;
                float2 q = (v.uv * 2.0 - 1.0) * (v.centreZSize.y * 0.5 * scale);
                q = float2(q.x * cos(a) - q.y * sin(a), q.x * sin(a) + q.y * cos(a));
                float3 turned = c + UNITY_MATRIX_V[0].xyz * q.x + UNITY_MATRIX_V[1].xyz * q.y;
                posWS = lerp(posWS, turned, _Turn);
                if (seen) posWS = lerp(c, posWS, SwTuft(c, v.centreZSize.y * 0.36 * scale, phase, c.y - root.y));
            }
            float shaken = SwShaken(root), g = SwGust(root.xz);
            posWS += SwSway(root, v.color.a, _SwaySize, SwHash(root.xz), g) + float3(1, 0, 0.6) * (shaken * v.color.a * 0.16);
            float2 out2 = posWS.xz - root.xz;
            UNITY_BRANCH if (dot(out2, out2) > 25.0) g = SwGust(posWS.xz); // a gust needs a moment to cross a giant crown
            float f = sin(_SwTime.x * (4.0 + phase * 3.0) + phase * 50.0 + dot(posWS, float3(1.3, 2.1, 1.7)));
            posWS += (normalize(float3(phase - 0.5, 0.35, frac(phase * 7.0) - 0.5)) * f) * (_Flutter * v.color.b * (g + abs(shaken) * 2.5));
            return posWS;
        }

        void SwLeafClip(float2 uv, inout half alpha)
        {
            alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            AlphaToMask On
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
                float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float4 uv : TEXCOORD2; // z stepped aside, w how much snow the tree carries here
                half4 tint : TEXCOORD3; half4 air : TEXCOORD4; half4 color : COLOR; // tint.a sunlight the clouds let through, air: haze and how much of it
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = SwLeafPosition(v, true);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                float3 root = GetObjectToWorldMatrix()._m03_m13_m23;
                half3 h = SwHash3(root.xz * 1.7);
                o.uv = float4(v.uv, _Snowy > 0.5 ? SwAside(root) : 0.0, _Snowy * 0.80 * smoothstep(74.0, 104.0, o.posWS.y + (h.z - 0.5) * 22.0));
                half drift = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, root.xz * 0.011, 0).b;
                half3 sunny = lerp(_TintHigh.rgb, _TintAlt.rgb, saturate((h.x * 0.6 + drift * 0.7 - 0.35) * 2.0) * _AltAmount);
                half life = SwLife(root.xz);
                half3 grey = dot(sunny, half3(0.35, 0.5, 0.15)) * half3(1.06, 1.03, 0.88);
                o.tint.rgb = lerp(lerp(grey, sunny, 0.68), sunny, life) * (0.86 + 0.28 * h.y);
                o.tint.a = SwCloudShadow(o.posWS);
                o.air.a = SwFogAmount(o.posWS, _WorldSpaceCameraPos);
                if (o.air.a > 0.002) o.air.rgb = SwFogColor(normalize(o.posWS - _WorldSpaceCameraPos));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                SwDissolve(i.uv.z, i.positionCS.xy);
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy);
                half cover = saturate((a.a - _Cutoff) / max(fwidth(a.a), 0.0001) + 0.5);
                clip(cover - 0.02);
                SwUnveil(i.posWS, i.positionCS, 0.8);
                half3 N = normalize(i.normalWS);
                half lum = dot(a.rgb, half3(0.33, 0.45, 0.22));
                bool core = _Snowy > 0.5 && i.color.r < 0.3; // the dense middle of a fir: seen only by whoever stands inside, and then it must not be a black hole
                if (core) { i.color.r = 0.80; lum = max(lum, 0.42); }
                half high = saturate(i.color.r * 0.75 + N.y * 0.30 + (i.color.g - 0.5) * 0.35);
                half3 col = lerp(_TintLow.rgb, i.tint.rgb, high) * (0.42 + 1.16 * lum);
                col = lerp(col, col * a.rgb / max(lum, 0.05), 0.35);
                half3 V = GetWorldSpaceNormalizeViewDir(i.posWS);
                float3 face = cross(ddy(i.posWS), ddx(i.posWS)); // tiny numbers, half would lose them
                // the skirts of a fir are dark below, and no snow lies there
                half under = _Snowy * smoothstep(0.0, 0.35, (dot(face, V) > 0.0 ? -face.y : face.y) * rsqrt(max(dot(face, face), 1e-12)));
                half snow = 0.0;
                UNITY_BRANCH if (i.uv.w > 0.0) // some trees and some branches first
                {
                    half lies = 0.5 + (lum - 0.45) * 0.9 + (i.color.g - 0.5) * 0.7 + (i.color.b - 0.4) * 0.35;
                    snow = smoothstep(0.86 - i.uv.w, 1.14 - i.uv.w, lies) * (1.0 - under) * SwGrounded(i.posWS);
                }
                col = lerp(col * (1.0 - 0.42 * under), SW_SNOW * (0.78 + 0.40 * lum), snow);

                SwSurface s = SwNewSurface(col, N);
                s.wrap = 0.42;
                s.smoothness = 0.18;
                s.occlusion = (0.25 + 0.75 * i.color.r) * (1.0 - 0.35 * under);
                s.through = col * half3(1.25, 1.35, 0.55) * (_Through * (0.35 + 0.65 * i.color.r) * (1.0 - snow));
                if (_Snowy > 0.5) SwWeathered(s, i.posWS, i.color.r * (1.0 - under), 0.0);
                else SwWeathered(s, i.posWS, i.color.r);
                s.emission = _Glow.rgb * _Glow.a * lum * (0.4 + 0.6 * i.color.r);
                half3 c = SwShadeLit(s, i.posWS, V, GetNormalizedScreenSpaceUV(i.positionCS), SwSunShadow(i.posWS) * i.tint.a);
                return half4(lerp(c, i.air.rgb, i.air.a), cover);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionCS = SwShadowClip(SwLeafPosition(v, false), TransformObjectToWorldNormal(v.normalOS) * 0.2);
                o.uv = v.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float3 posWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = SwLeafPosition(v, true);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = float3(v.uv, _Snowy > 0.5 ? SwAside(GetObjectToWorldMatrix()._m03_m13_m23) : 0.0);
                return o;
            }
            half frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                SwDissolve(i.uv.z, i.positionCS.xy);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy).a - _Cutoff);
                SwUnveil(i.posWS, i.positionCS, 0.8);
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }
}
