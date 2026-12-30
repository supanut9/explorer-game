// The whale's eye and its two lids (SkyWhaleEye.cs builds the mesh). Everything lies on a ball around _Centre and is described by two angles:
// a runs from corner to corner, e from the lower lid to the upper one. The lids meet in the corners, so they close like real ones.
Shader "Stillwind/Landmarks/WhaleEye"
{
    Properties
    {
        _Tint ("Skin", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _BaseMap ("Skin (rgb) height (a)", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Normal (rg) smooth (b) shade (a)", 2D) = "grey" {}
        _Tiling ("Repeats per metre", Float) = 0.1
        _TexGain ("Texture brightness fix", Float) = 1
        _TexStrength ("Texture strength", Range(0, 1)) = 0.8
        _NormalStrength ("Bump strength", Range(0, 2)) = 1
        _Smooth ("Smoothness", Range(0, 1)) = 0.5
        _Shut ("Closed", Range(0, 1)) = 1
        _Look ("Where it looks (angles)", Vector) = (0, 0, 0, 0)
        _Pupil ("Size of the pupil", Range(0, 1)) = 0.5
        _Centre ("Middle and radius", Vector) = (0, 0, 0, 1)
        _Gaze ("Forward", Vector) = (0, 0, 1, 0)
        _Rise ("Up", Vector) = (0, 1, 0, 0)
        _Across ("Toward the nose", Vector) = (1, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        TEXTURE2D(_BaseMap); TEXTURE2D(_NormalMap);
        SAMPLER(sampler_TrilinearRepeat_Aniso4);
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float4 _Look, _Centre, _Gaze, _Rise, _Across;
            float _Tiling, _TexGain, _TexStrength, _NormalStrength, _Smooth, _Shut, _Pupil;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 spot : TEXCOORD0; }; // spot: a, v along the lid (1 is its edge, more is its inside), kind 0 ball 1 upper lid 2 lower lid

        float3 On(float a, float e) { return _Across.xyz * sin(a) + (_Gaze.xyz * cos(e) + _Rise.xyz * sin(e)) * cos(a); }

        // Edges of the upper (x) and the lower (y) lid
        float2 Edges(float a)
        {
            float s = saturate(1.0 - a * a / 0.86), t = saturate(1.0 - (a - 0.10) * (a - 0.10) / 1.02);
            float together = -0.27 * s;
            return float2(lerp(0.50 * pow(t, 0.72) * smoothstep(0.0, 0.25, s), together - 0.014, _Shut), lerp(-0.43 * pow(s, 0.85), together, _Shut));
        }

        // Height of the skin over the ball, by the way d from the edge of the lid. An open lid bunches up, a closed one is stretched.
        float Skin(float d, float a, float upper)
        {
            float mid = saturate(1.0 - a * a / 1.1), open = 1.0 - _Shut, w = 0.016 * sin(a * 5.0 + 1.0);
            float h = 0.020 * exp(-d * d / 0.0030);
            float4 at = upper > 0.5 ? lerp(float4(0.115, 0.215, 0.33, 0.47), float4(0.20, 0.38, 0.58, 0.80), _Shut) : float4(0.10, 0.20, 0.33, 0.9);
            float4 deep = upper > 0.5 ? float4(0.030, 0.026, 0.018, 0.012) * (0.45 + 0.55 * open) : float4(0.018, 0.022, 0.012, 0.0) * (0.6 + 0.4 * _Shut);
            float4 x = (d - at - w * float4(0.5, 1.0, 1.4, 1.8)) / float4(0.022, 0.027, 0.032, 0.040);
            return h - dot(deep, exp(-x * x)) * (0.35 + 0.65 * mid) + 0.018 * sin(3.14159 * saturate(d / 0.6));
        }

        float3 Shape(float3 spot, out float3 dir, out float2 way)
        {
            float a = spot.x, r = _Centre.w;
            way = 0;
            if (spot.z < 0.5) { dir = On(a, spot.y); return _Centre.xyz + dir * r; }
            float upper = spot.z < 1.5 ? 1.0 : 0.0, edge = upper > 0.5 ? Edges(a).x : Edges(a).y, side = upper * 2.0 - 1.0;
            float inside = saturate((spot.y - 1.0) / 0.3), e = lerp(side * 1.16, edge, min(spot.y, 1.0)), d = abs(e - edge);
            e -= side * 0.020 * sin(inside * 3.14159);
            dir = On(a, e);
            way = float2(d, edge);
            return _Centre.xyz + dir * (r * lerp(1.036 + Skin(d, a, upper), 0.985, inside * inside));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 dir : TEXCOORD1; float4 spot : TEXCOORD2; float edge : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float2 way;
                float3 p = Shape(v.spot, o.dir, way);
                o.posWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.spot = float4(v.spot, way.x);
                o.edge = way.y;
                return o;
            }

            half3 Lid(Varyings i, float3 dir, half3 V)
            {
                float upper = i.spot.z < 1.5 ? 1.0 : 0.0, a = i.spot.x, d = i.spot.w, side = upper * 2.0 - 1.0;
                float inside = saturate((i.spot.y - 1.0) / 0.3);
                // the folds again for every pixel, so they stay crisp in the close-up
                float h = Skin(d, a, upper), slope = (Skin(d + 0.006, a, upper) - Skin(d - 0.006, a, upper)) / 0.012, turn = (Skin(d, a + 0.01, upper) - Skin(d, a - 0.01, upper)) / 0.02;
                float e = i.edge + side * d;
                float3 te = _Rise.xyz * cos(e) - _Gaze.xyz * sin(e), ta = normalize(_Across.xyz - dir * dot(_Across.xyz, dir) + 1e-4);
                float3 n = normalize(dir - te * (slope * side) - ta * turn);
                n = normalize(lerp(n, -te * side + dir * 0.25, smoothstep(0.0, 0.8, inside)));                     // the edge is as thick as a finger
                float2 uv = float2(a, e) * _Centre.w * _Tiling;
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, uv), m = SAMPLE_TEXTURE2D(_NormalMap, sampler_TrilinearRepeat_Aniso4, uv);
                half4 fine = SAMPLE_TEXTURE2D(_NormalMap, sampler_TrilinearRepeat_Aniso4, uv * 3.7 + 0.31);
                half3 t = SwUnpack(m, _NormalStrength), t2 = SwUnpack(fine, _NormalStrength * 0.7);
                n = normalize(n + ta * (t.x + t2.x) + te * (t.y + t2.y));
                half rim = exp(-d * d / 0.0016) * (1.0 - inside);
                half deep = saturate(-h * 26.0);                                                                     // dark in the folds
                // where the lid slips under the skin around it (rim_at in whale.py) it gets dark, not cut off
                float away = acos(clamp(dot(dir, _Gaze.xyz), -1.0, 1.0)), out_ = saturate(abs(dot(dir, _Across.xyz)) / max(sin(away), 0.05));
                half tucked = smoothstep(0.0, 0.13, 0.698 + 0.262 * pow(out_, 2.4) + (dot(dir, _Rise.xyz) < 0.0 ? 0.035 : 0.0) - away);
                half3 col = _Tint.rgb * lerp(half3(1, 1, 1), c.rgb * _TexGain, _TexStrength) * lerp(0.80, 1.0, tucked);
                col *= lerp(1.0, 0.50, deep) * lerp(1.0, 0.72, saturate(d * 1.1 - 0.35));
                col = lerp(col, col * half3(0.62, 0.52, 0.55), max(rim * 0.75, inside));                             // the bare wet edge
                SwSurface s = SwNewSurface(col, TransformObjectToWorldNormal(n));
                s.smoothness = saturate(lerp(_Smooth * (0.55 + 0.9 * m.b), 0.86, max(rim * 0.8, inside))) * lerp(0.4, 1.0, tucked);
                s.occlusion = (1.0 - 0.55 * deep) * (1.0 - 0.5 * inside) * lerp(0.72, 1.0, tucked);
                s.wrap = 0.22;
                SwWeathered(s, i.posWS, 0.3);
                return SwShade(s, i.posWS, V, GetNormalizedScreenSpaceUV(i.positionCS));
            }

            half3 Ball(Varyings i, float3 dir, half3 V)
            {
                float3 v = normalize(TransformWorldToObjectDir(V));
                float a = asin(clamp(dot(dir, _Across.xyz), -1.0, 1.0)), e = atan2(dot(dir, _Rise.xyz), dot(dir, _Gaze.xyz));
                float2 lids = Edges(a);
                float3 g = On(_Look.x, _Look.y), side = normalize(_Across.xyz - g * dot(_Across.xyz, g)), up = cross(g, side);
                up *= dot(up, _Rise.xyz) < 0.0 ? -1.0 : 1.0;
                // the iris lies deeper than the wet skin over it: follow the look inward
                float3 in_ = dir - v * (0.17 / max(dot(dir, v), 0.35)) * smoothstep(0.35, 0.8, dot(dir, g));
                float2 q = float2(dot(in_, side), dot(in_, up));
                float r = length(q), turn = atan2(q.y, q.x);
                half4 thin = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(turn * 2.546, r * 0.35), 0), wide = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(turn * 0.477, r * 0.8 + 0.3), 0);
                half streak = saturate((thin.b - 0.5) * 1.5 + (wide.g - 0.5) * 1.2 + 0.5);
                half open = lerp(0.150, 0.255, _Pupil);
                half pupil = 1.0 - smoothstep(open - 0.012, open + 0.030 + streak * 0.02, length(q * float2(0.74, 1.12)));
                half ring = saturate((r - open) / (0.50 - open));
                half3 iris = lerp(half3(0.95, 0.54, 0.15), half3(0.34, 0.135, 0.040), smoothstep(0.0, 0.75, ring)) * (0.55 + 0.75 * streak);
                iris = lerp(iris, half3(0.030, 0.022, 0.030), smoothstep(0.62, 1.0, ring));
                float3 sun = TransformWorldToObjectDir(_MainLightPosition.xyz);
                half2 from = half2(dot(sun, side), dot(sun, up));
                iris *= 0.75 + 0.9 * saturate(dot(q / max(r, 1e-3), -from)) * saturate(ring * 1.6);                   // the light gathers on the far side
                half vein = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(a * 0.9, e * 0.35), 0).b;
                half3 white = lerp(half3(0.20, 0.155, 0.15), half3(0.47, 0.41, 0.39), saturate(r * 1.5 - 0.72)) * (0.82 + 0.36 * vein);
                half3 col = lerp(iris, white, smoothstep(0.485, 0.545, r + (wide.r - 0.5) * 0.02));
                col = lerp(col, half3(0.006, 0.007, 0.011), pupil);

                half3 N = TransformObjectToWorldNormal(dir);
                half under = smoothstep(0.0, 0.26, lids.x - e) * smoothstep(-0.02, 0.10, e - lids.y);                // the lids shade it
                Light l = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                half shadow = SwSunShadow(i.posWS) * SwCloudShadow(i.posWS);
                half3 lit = l.color * shadow * saturate(dot(N, l.direction) * 0.8 + 0.2) + SwAmbient(N) * 1.25;
                half3 c = col * lit * lerp(0.22, 1.0, under);

                // wet: the sky stands in it, the ground below it, the sun as a small star, and one soft window that always finds the one who looks
                half3 R = reflect(-V, N);
                half ndv = saturate(dot(N, V)), wet = 0.035 + 0.55 * pow(1.0 - ndv, 4.0);
                half3 sky = lerp(SwAmbient(half3(0, -1, 0)) * 0.5, SwAmbient(half3(R.x * 0.3, 1, R.z * 0.3)) * 2.1, smoothstep(-0.12, 0.30, R.y + (vein - 0.5) * 0.12));
                c += sky * wet * lerp(0.25, 1.0, under);
                half3 H = normalize(l.direction + V);
                half nh = saturate(dot(N, H));
                c += l.color * shadow * (pow(nh, 1400.0) * 9.0 + pow(nh, 90.0) * 0.28) * under;
                half3 lampA = TransformObjectToWorldDir(_Gaze.xyz * 0.55 + _Rise.xyz * 0.95 + _Across.xyz * 0.62), lampB = TransformObjectToWorldDir(_Gaze.xyz * 0.6 - _Rise.xyz * 0.55 - _Across.xyz * 0.75);
                half window = smoothstep(0.9880, 0.9945, dot(N, normalize(V + lampA))), small = smoothstep(0.9950, 0.9990, dot(N, normalize(V + lampB)));
                c += (SwAmbient(half3(0, 1, 0)) * 2.4 + l.color * 0.22) * (window * 0.95 + small * 0.20) * smoothstep(0.02, 0.09, lids.x - e);
                half tear = exp(-pow(max(e - lids.y, 0.0) / 0.020, 2.0));                                             // and a line of water on the lower lid
                c += (SwAmbient(half3(0, 1, 0)) * 0.7 + l.color * shadow * 0.25) * tear * 0.55;
                return c;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                half3 V = GetWorldSpaceNormalizeViewDir(i.posWS);
                half3 c = i.spot.z < 0.5 ? Ball(i, dir, V) : Lid(i, dir, V);
                return half4(SwFogged(c, i.posWS), 1);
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
            float4 vert(Attributes v) : SV_POSITION { float3 d; float2 w; return TransformWorldToHClip(TransformObjectToWorld(Shape(v.spot, d, w))); }
            half4 frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
