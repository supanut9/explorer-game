// The ground of the whale's meadow. It knows how far it is from its own border (TEXCOORD1.w, metres), where every point lies on the resting whale (xyz) and which way it faces there (TEXCOORD2):
// near the border the moss breaks up into patches and the skin shows between them, so no edge of the model is ever seen.
Shader "Stillwind/Landmarks/WhaleMoss"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Moss (rgb) height (a)", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Moss normal (rg)", 2D) = "grey" {}
        _TexGain ("Moss brightness fix", Float) = 1
        [NoScaleOffset] _SkinMap ("Skin (rgb) height (a)", 2D) = "white" {}
        [NoScaleOffset] _SkinNormal ("Skin normal (rg) smooth (b)", 2D) = "grey" {}
        _SkinTint ("Skin", Color) = (1, 1, 1, 1)
        _SkinGain ("Skin brightness fix", Float) = 1
        _SkinStrength ("Skin texture strength", Range(0, 1)) = 0.8
        _SkinTiling ("Skin repeats per metre", Float) = 0.1
        _SkinBump ("Skin bump", Range(0, 2)) = 1
        _SkinSmooth ("Skin smoothness", Range(0, 1)) = 0.5
        _Shine ("Light of the whale in the moss at night", Range(0, 1)) = 0
        _Bare ("Plain turf, before it breaks", Range(0, 1)) = 0
        _BareTint ("Plain turf", Color) = (0, 0, 0, 1)
        _BareTiling ("Plain turf, repeats per metre", Float) = 1
        _BareStrength ("Plain turf, texture strength", Range(0, 1)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        TEXTURE2D(_BaseMap); TEXTURE2D(_NormalMap); TEXTURE2D(_SkinMap); TEXTURE2D(_SkinNormal);
        SAMPLER(sampler_TrilinearRepeat_Aniso4);
        CBUFFER_START(UnityPerMaterial)
            half4 _SkinTint, _BareTint;
            float _Bare, _BareTiling, _BareStrength;
            float _TexGain, _SkinGain, _SkinStrength, _SkinTiling, _SkinBump, _SkinSmooth, _Shine;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float4 rest : TEXCOORD1; float3 up : TEXCOORD2; half4 haze : TEXCOORD3; };

        // Metres to the slits it breathes through (the path in whale.py), and the way there.
        float Slit(float2 p, out float2 way)
        {
            p.x = abs(p.x);
            const float2 k[4] = { float2(0.42, 27.95), float2(0.66, 27.05), float2(1.10, 26.10), float2(1.85, 25.35) };
            float best = 1e4;
            way = 0;
            for (int i = 0; i < 3; i++)
            {
                float2 a = p - k[i], b = k[i + 1] - k[i], q = a - b * saturate(dot(a, b) / dot(b, b));
                float d = dot(q, q);
                if (d < best) { best = d; way = q; }
            }
            best = sqrt(best);
            way /= max(best, 1e-3);
            return best;
        }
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
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float4 rest : TEXCOORD2; half shade : TEXCOORD3; half3 up : TEXCOORD4; half4 haze : TEXCOORD5; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.rest = v.rest;
                o.up = v.up;
                o.haze = v.haze;
                o.shade = v.color.r;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 N = normalize(i.normalWS);
                float3 lies = abs(normalize(i.up));
                float2 at = lies.x > lies.y * 1.15 ? i.rest.zy : i.rest.xz;                                       // on the flanks the map lies on the flank
                half wide = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, at * 0.045 + 0.2).g, mid = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, at * 0.17 + i.rest.y * 0.1).b, fine = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, (at + i.rest.y * 0.6) * 0.9).b;
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, at * 0.62), b = SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, at.yx * 0.19 + 0.37);
                // how far the moss reaches here: a ragged edge with loose patches in front of it
                half in_ = i.rest.w - 0.15 - 1.9 * saturate(mid * 1.7 - 0.45) - 0.55 * fine + (a.a - 0.5) * 0.35;
                float2 off = 0;
                float slit = abs(i.rest.z - 26.6) < 3.5 && abs(i.rest.x) < 4.0 ? Slit(i.rest.xz, off) : 9.0;
                in_ = min(in_, (slit - 0.52) * 1.7 - 0.45 * fine + (a.a - 0.5) * 0.35);                            // nothing grows where it breathes
                in_ += _Bare * 3.0;
                half moss = smoothstep(-0.16, 0.16, in_);

                half3 green = lerp(half3(0.110, 0.190, 0.042), half3(0.215, 0.310, 0.080), saturate(wide * 1.5 - 0.25));
                green = lerp(green, half3(0.36, 0.37, 0.13), saturate(mid * 2.2 - 1.25) * 0.6);
                half3 col = green * lerp(1.0, a.rgb * _TexGain, 0.55) * lerp(1.0, b.a * 1.5, 0.35) * (0.82 + 0.36 * fine);
                // from far away the flowers melt into drifts of colour
                half bloom = (1.0 - _Bare) * i.haze.a * smoothstep(0.38, 0.60, fine * 0.6 + mid * 0.45) * saturate(distance(i.posWS, _WorldSpaceCameraPos) * 0.045 - 0.25);
                col = lerp(col, i.haze.rgb * half3(0.74, 0.70, 0.72), bloom * 0.32);
                if (_Bare > 0.0) col = lerp(col, _BareTint.rgb * lerp(half3(1, 1, 1), SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, i.rest.xz * _BareTiling).rgb * _TexGain, _BareStrength), _Bare);
                half3 bump = half3((SAMPLE_TEXTURE2D(_NormalMap, sampler_TrilinearRepeat_Aniso4, at * 0.62).rg * 2.0 - 1.0) * 0.7, 0);
                half smooth_ = 0.12, hollow = lerp(0.72, 1.0, a.a);

                if (moss < 0.995)
                {
                    // the same skin as beside it, seen from above or from the side
                    half3 w = pow(lies, 4.0);
                    half side = w.x / (w.x + w.y + w.z + 1e-4);
                    float2 uv = i.rest.xz * _SkinTiling, uw = i.rest.zy * _SkinTiling;
                    half4 s1 = lerp(SAMPLE_TEXTURE2D(_SkinMap, sampler_TrilinearRepeat_Aniso4, uv), SAMPLE_TEXTURE2D(_SkinMap, sampler_TrilinearRepeat_Aniso4, uw), side);
                    half4 n1 = lerp(SAMPLE_TEXTURE2D(_SkinNormal, sampler_TrilinearRepeat_Aniso4, uv), SAMPLE_TEXTURE2D(_SkinNormal, sampler_TrilinearRepeat_Aniso4, uw), side);
                    half3 skin = _SkinTint.rgb * lerp(half3(1, 1, 1), s1.rgb * _SkinGain, _SkinStrength);
                    skin = lerp(skin, half3(0.17, 0.23, 0.08), saturate(1.0 - abs(in_ + 0.45) * 1.7) * 0.55 * fine * 1.6);   // a green breath where moss begins to settle
                    skin *= 1.0 - 0.45 * smoothstep(-0.42, -0.02, in_);                                                       // the cushion throws a small shade
                    col = lerp(skin, col * (1.0 + 0.35 * smoothstep(0.5, 0.0, in_)), moss);
                    bump = lerp(half3((n1.rg * 2.0 - 1.0) * _SkinBump, 0), bump, moss);
                    smooth_ = lerp(_SkinSmooth * (0.55 + 0.9 * n1.b), smooth_, moss);
                    hollow = lerp(1.0, hollow, moss);
                }
                if (slit < 1.0)
                {
                    // two swollen lips
                    float q = (slit - 0.40) / 0.17;
                    bump.xy += off * float2(i.rest.x < 0.0 ? -1.0 : 1.0, 1.0) * (q * exp(-q * q) * 1.5);
                    col *= lerp(0.45, 1.0, smoothstep(0.16, 0.40, slit));
                    hollow *= lerp(0.5, 1.0, smoothstep(0.16, 0.42, slit));
                }
                // which way the map runs over the ground, however the body bends
                float3 dx = ddx(i.posWS), dy = ddy(i.posWS), ny = cross(dy, N), nx = cross(N, dx);
                float2 ux = ddx(at), uy = ddy(at);
                float3 X = ny * ux.x + nx * uy.x, Z = ny * ux.y + nx * uy.y;
                float even = rsqrt(max(max(dot(X, X), dot(Z, Z)), 1e-20));
                SwSurface s = SwNewSurface(col, normalize(N + (X * bump.x + Z * bump.y) * even));
                s.smoothness = smooth_;
                s.occlusion = hollow * lerp(0.7, 1.0, i.shade);
                s.wrap = 0.35 * moss;
                s.through = col * 0.25 * moss;
                SwWeathered(s, i.posWS, saturate(i.shade * 1.6 - 0.4));
                // the same light as in the grass above it, see SwMeadow
                float wave = 0.5 + 0.5 * sin(i.rest.z * 0.105 + _SwTime.x * 0.85), feet = distance(i.posWS, _SwPlayer.xyz);
                wave *= wave;
                float dark = 1.0 - _SwTime.w;
                s.emission = lerp(col, dot(col, 0.333), 0.4) * half3(0.40, 1.20, 1.15) * (_Shine * moss * dark * (1.1 - 0.55 * dark) * (0.05 + 0.30 * wave * wave + 0.45 * exp(-feet * feet * 0.055) * _SwPlayer.w));
                half3 c = SwShade(s, i.posWS, GetWorldSpaceNormalizeViewDir(i.posWS), GetNormalizedScreenSpaceUV(i.positionCS));
                return half4(SwFogged(c, i.posWS), 1);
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
            float4 vert(Attributes v) : SV_POSITION { return TransformWorldToHClip(TransformObjectToWorld(v.positionOS.xyz)); }
            half4 frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
