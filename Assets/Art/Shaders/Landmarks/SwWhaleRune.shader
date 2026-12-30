// The whale's marks: light under its skin that comes up when the day goes. whale.py lays a strip close on the skin that is wider than the light:
// uv.x runs across a line (0.5 in the middle, 0 and 1 at the rim), uv.y along it (0..1). Drops of light have a round map around (0.5, 2.5).
// SkyWhaleBody adds where every point lies on the resting whale (TEXCOORD1) and which way it faces there (TEXCOORD2).
Shader "Stillwind/Landmarks/WhaleRune"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Skin (rgb) height (a)", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Skin normal (rg)", 2D) = "grey" {}
        _Tiling ("Skin repeats per metre", Float) = 0.1
        [HDR] _Core ("Middle of the light", Color) = (0.30, 1.12, 1.00, 1)
        [HDR] _Halo ("Light that seeps into the skin", Color) = (0.035, 0.42, 0.52, 1)
        _Day ("What is left to see in the sun", Range(0, 1)) = 0.20
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-70" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Light"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            TEXTURE2D(_BaseMap); TEXTURE2D(_NormalMap);
            SAMPLER(sampler_TrilinearRepeat_Aniso4);
            CBUFFER_START(UnityPerMaterial)
                half4 _Core, _Halo;
                float _Tiling, _Day;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 rest : TEXCOORD1; float3 up : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float3 rest : TEXCOORD3; half3 up : TEXCOORD4; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                // the bending skin must not swallow it: it is drawn where it is, but its depth is a hand nearer to the eye
                float3 eye = _WorldSpaceCameraPos - o.posWS;
                float far = max(length(eye), 0.01);
                float4 nearer = TransformWorldToHClip(o.posWS + eye * (min(0.16 + 0.004 * far, 0.4 * far) / far));
                o.positionCS.z = nearer.z / nearer.w * o.positionCS.w;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.rest = v.rest.xyz;
                o.up = v.up;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 way = _WorldSpaceCameraPos - i.posWS;
                float dist = length(way), t = _SwTime.x;
                half3 N = normalize(i.normalWS), V = way / max(dist, 1e-3), lies = abs(i.up);
                // the same map as the skin around it (whale.py lays it along the body)
                float2 at = lies.x > lies.y * 1.15 ? float2(-i.rest.z, i.rest.y) : float2(-i.rest.z, -i.rest.x);
                half4 skin = SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, at * _Tiling);
                half2 bump = SAMPLE_TEXTURE2D(_NormalMap, sampler_TrilinearRepeat_Aniso4, at * _Tiling).rg * 2.0 - 1.0;
                half slow = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, at * 0.055 + t * 0.004).g, fine = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, at * float2(0.10, 0.16)).b;

                bool drop = i.uv.y > 1.5;
                float off = drop ? length(i.uv - float2(0.5, 2.5)) * 2.0 : abs(i.uv.x - 0.5) * 2.0;           // 0 in the middle, 1 at the rim
                half rim = saturate((1.0 - off) * 3.0);
                off += (fine - 0.45) * 0.26 * saturate(off * 4.0);                                             // the hide is not equally thick everywhere, so the light frays
                half ends = drop ? 1.0 : smoothstep(0.0, 0.07, i.uv.y) * smoothstep(1.0, 0.82, i.uv.y);
                half seep = exp(-off * off * 4.6) * rim, core = exp(-off * off * 26.0) * rim;

                // folds and scars of the skin lie over the light
                half fold = lerp(0.30, 1.16, smoothstep(0.10, 0.70, skin.a)) * saturate(1.05 + dot(bump, half2(0.45, 0.75))) * (1.0 - 0.74 * smoothstep(0.08, 0.42, length(bump)));
                // a slow wave runs from the head to the tail
                half beat = 0.5 + 0.5 * sin(i.rest.z * 0.105 + t * 0.85 + slow * 2.0);
                beat *= beat;
                half dark = smoothstep(0.02, 0.80, 1.0 - _SwTime.w), show = ends * saturate(dot(N, V) * 3.5);
                half power = dark * lerp(0.36, 1.16, beat) * (0.72 + 0.56 * slow) * (1.0 + 0.8 * smoothstep(40.0, 200.0, dist));
                half freckles = smoothstep(0.80, 0.97, skin.a) * seep * (0.3 + 1.2 * beat);                    // the pale dots in the skin catch it
                half3 glow = (_Halo.rgb * seep + _Core.rgb * (core * (0.62 + 0.38 * beat) + freckles * 0.45)) * (power * fold * show);

                // by day only paler skin
                Light sun = GetMainLight();
                half pale = _Day * (seep * 0.55 + core * 0.60) * fold * show * (1.0 - dark);
                half3 lit = half3(0.46, 0.72, 0.72) * (SwAmbient(N) + sun.color * (saturate(dot(N, sun.direction)) * SwCloudShadow(i.posWS)));

                half cover = saturate(pale + max(glow.g, glow.b) * 0.45);
                half3 c = lit * pale + glow;
                float fog = SwFogAmount(i.posWS, _WorldSpaceCameraPos);
                c = lerp(c, SwFogColor(-V) * cover, fog);
                return half4(c, cover);
            }
            ENDHLSL
        }
    }
}
