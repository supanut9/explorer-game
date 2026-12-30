// The wave of opening flowers seen from far away. Real flowers are only drawn near the eye, so beyond them this paints their colours on the
// meadow, and a band of warm light runs with the front. A round sheet laid over the ground, like Pulse. Only while the wave runs.
Shader "Stillwind/Landmarks/BloomWave"
{
    Properties
    {
        [HDR] _Color ("Light of the front", Color) = (1, 0.76, 0.40, 0.55)
        _Power ("All of it", Range(0, 1)) = 1
        _Reach ("Real flowers thin out from, to (metres from the eye)", Vector) = (26, 46, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-45" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Assets/Art/Shaders/Landmarks/SwGroundSheet.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _Reach;
            float _Power;
        CBUFFER_END
        // the drifts of SwGrass.compute: daisy, poppy, cornflower, cosmos, buttercup, anemone, violet, rose
        static const half3 kPetal[8] = { half3(0.92, 0.90, 0.80), half3(0.80, 0.07, 0.04), half3(0.13, 0.22, 0.80), half3(0.90, 0.36, 0.58), half3(0.95, 0.62, 0.05), half3(0.56, 0.18, 0.62), half3(0.34, 0.16, 0.72), half3(0.90, 0.30, 0.38) };
        ENDHLSL
        Pass
        {
            Name "BloomWave"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = SwSheet(v.positionOS.x, v.positionOS.y * 158.0, 0.25);
                o.positionCS = SwSheetClip(o.posWS, 0.5);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.posWS;
                float behind = _SwBloom.z - distance(p.xz, _SwBloom.xy); // metres since the front has passed
                half meadow = _Power;
                clip(behind + 14.0);

                float eye = distance(p, _WorldSpaceCameraPos);
                float4 map = SAMPLE_TEXTURE2D_LOD(_SwGrassMap, sampler_LinearClamp, SwUv(p.xz), 0);
                float zone = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, p.xz * 0.0213 + 0.31, 0).r, patches = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, p.xz * 0.061 + 0.77, 0).g;
                half want = map.a * smoothstep(0.34, 0.68, patches);

                // blots of petals, one or none in every square, which run together where a square is smaller than a dot of the screen
                float2 q = p.xz * 1.25, cell = floor(q);
                float3 r = SwHash3(cell + 41.3);
                float size = eye * 2.0 / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y) * 1.25 * 2.2; // the ground lies flat before the eye
                half blot = smoothstep(0.42, 0.16, length(q - cell - 0.5 - (r.xy - 0.5) * 0.4)) * step(r.z, want * 1.9);
                half cover = lerp(blot * 0.85, want * 0.62, saturate(size * 1.6 - 0.4)) * saturate(behind / 7.0 - r.x * 0.5) * smoothstep(_Reach.x, _Reach.y, eye);
                half3 petal = kPetal[(uint)(frac(zone * 3.7) * 7.99)];
                petal = lerp(petal, kPetal[(uint)(r.y * 7.99)], step(0.72, r.x) * saturate(1.4 - size));

                half open = saturate(_SwSunDir.w);
                half3 light = _MainLightColor.rgb * (0.62 * SwSunShadow(p) * SwCloudShadow(p)) + SwAmbient(float3(0, 1, 0));
                float x = behind - 2.5, wide = 1.6 + 0.022 * _SwBloom.z;
                half front = exp(-x * x / (wide * wide) * (x < 0.0 ? 3.0 : 1.0)) * (0.45 + 0.9 * patches) * saturate((149.5 - _SwBloom.z) / 12.0);
                half haze = 1.0 - SwFogAmount(p, _WorldSpaceCameraPos);
                half a = cover * meadow * haze;
                // Near the eye only a breath of light: laid over the blades like a veil it would turn the meadow into straw. From far away it draws the front.
                half near = 0.22 * smoothstep(4.0, 16.0, eye), glow = front * meadow * haze * lerp(near, 0.62, smoothstep(30.0, 75.0, eye));
                return half4(petal * light * a + _Color.rgb * (_Color.a * glow * (0.4 + 0.6 * open)), a);
            }
            ENDHLSL
        }
    }
}
