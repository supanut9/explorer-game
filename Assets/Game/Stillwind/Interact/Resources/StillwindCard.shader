// Cards that turn to the camera: the soft glow of a lamp (0), layered flames (1), moths around a light (2),
// and the dark ring you see when you look through the telescope (3). Meshes come from ThingShapes.Cards.
Shader "Stillwind/Card"
{
    Properties
    {
        _Kind ("Kind: 0 glow, 1 flame, 2 moths, 3 eyepiece", Float) = 0
        [NoScaleOffset] _MainTex ("Flame flipbook, 4 x 4, first picture top left", 2D) = "black" {}
        _HasAtlas ("Use the flipbook", Float) = 0
        [HDR] _Colour ("Light", Color) = (1, 0.8, 0.5, 1)
        _Cover ("How much it hides what is behind", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
            half4 _Colour;
            float _Kind, _HasAtlas, _Cover;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Card"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 card : TEXCOORD1; }; // card: phase, size, sideways, rise
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; float3 card : TEXCOORD2; }; // card: phase, softness, beat

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.uv = v.uv;
                if (_Kind > 2.5) // the eyepiece covers the whole screen, wherever it is
                {
                    o.positionCS = float4(v.uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                    o.posWS = _WorldSpaceCameraPos;
                    return o;
                }
                float4x4 m = GetObjectToWorldMatrix();
                float3 c = float3(m._m03, m._m13, m._m23);
                float size = length(float3(m._m01, m._m11, m._m21)), t = _SwTime.x, phase = v.card.x;
                float seed = frac(dot(c.xz, float2(0.137, 0.271)));
                float3 toCam = normalize(_WorldSpaceCameraPos - c + 1e-5);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float x = v.positionOS.x, y = v.positionOS.y, beat = 1.0;
                if (_Kind < 0.5)
                {
                    beat = 0.90 + 0.07 * sin(t * 7.3 + seed * 40.0) + 0.05 * sin(t * 17.9 + seed * 90.0);
                    o.posWS = c + (right * x + up * (y - 0.5)) * size + toCam * (size * 0.16);
                }
                else if (_Kind < 1.5)
                {
                    // Upright flames. The top leans with the wind and licks from side to side.
                    float3 across = normalize(cross(float3(0, 1, 0), toCam) + 1e-5);
                    float own = size * v.card.y * (0.93 + 0.10 * sin(t * (6.1 + phase * 3.0) + phase * 30.0));
                    float gust = _SwWind.z, y2 = y * y;
                    float lick = sin(t * 8.7 + phase * 25.0 + y * 3.0 + seed * 20.0) * 0.07 * y2;
                    o.posWS = c + across * ((x * 0.92 + v.card.z + lick) * own) + float3(0, y * own, 0);
                    o.posWS += float3(_SwWind.x, 0, _SwWind.y) * (gust * y2 * own * 0.34) + toCam * ((phase - 0.5) * own * 0.12);
                }
                else
                {
                    // Each moth has a wobbly orbit of its own and forgets about it now and then.
                    float w = t * (1.7 + phase * 1.9) + phase * 50.0 + seed * 11.0;
                    float r = 0.55 + 0.35 * sin(w * 0.61 + phase * 9.0);
                    float3 at = float3(cos(w), 0.55 * sin(w * 1.37 + phase * 4.0) + 0.18 * sin(w * 3.1), sin(w * 0.93)) * r;
                    float flap = 0.22 + 0.78 * abs(sin(t * 31.0 + phase * 60.0));
                    float roll = sin(w * 2.3) * 0.7, cs = cos(roll), sn = sin(roll), px = x * flap, py = y - 0.5;
                    o.posWS = c + at * size + (right * (px * cs - py * sn) + up * (px * sn + py * cs)) * (0.050 + 0.02 * phase);
                }
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.card = float3(phase + seed, _Kind < 1.5 ? max(size * 0.22, 0.04) : 0.02, beat);
                return o;
            }

            half Lum(half3 c) { return max(c.r, max(c.g, c.b)); }

            half4 Picture(float2 uv, float frame)
            {
                float f = floor(fmod(frame, 16.0));
                float2 cell = float2(fmod(f, 4.0), 3.0 - floor(f / 4.0));
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (cell + clamp(uv, 0.01, 0.99)) * 0.25);
            }

            // A flame without a texture: a drop of fire eaten away by rising noise.
            half4 Drawn(float2 uv, float phase, float t)
            {
                float2 q = float2(uv.x * 2.0 - 1.0, uv.y);
                float n = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, float2(q.x * 0.17 + phase, q.y * 0.21 - t * 0.55)).r;
                float n2 = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, float2(q.x * 0.41 - phase, q.y * 0.38 - t * 0.95)).g;
                float wide = 0.62 * sqrt(saturate(q.y * 5.0)) * pow(saturate(1.0 - q.y), 0.62);
                float d = 1.0 - abs(q.x + (n - 0.5) * 0.55 * q.y) / max(wide, 0.02);
                float body = saturate(d * 1.6 + (n + n2 - 1.05) * (0.5 + 1.3 * q.y));
                float heat = saturate(body * (1.45 - q.y * 0.9));
                half3 c = lerp(half3(0.85, 0.16, 0.03), half3(1.0, 0.50, 0.10), smoothstep(0.05, 0.45, heat));
                c = lerp(c, half3(1.0, 0.86, 0.48), smoothstep(0.45, 0.95, heat));
                half a = smoothstep(0.04, 0.42, body);
                return half4(c * a, a);
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Kind > 2.5)
                {
                    float2 q = (i.uv * 2.0 - 1.0) * float2(_ScreenParams.x / _ScreenParams.y, 1.0);
                    float d = length(q);
                    half dark = smoothstep(0.80, 0.905, d);
                    half rim = exp(-abs(d - 0.865) * 60.0) * 0.10 * saturate(0.6 + q.y * 0.5); // light on the edge of the glass
                    half haze = smoothstep(0.35, 0.86, d) * 0.28;
                    return half4(half3(0.75, 0.62, 0.42) * rim * (0.2 + 0.8 * _SwTime.w), saturate(max(dark, haze)));
                }
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), here = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                half see = saturate((behind - here) / i.card.y + 0.2) * saturate((here - 0.12) * 4.0);
                see *= 1.0 - SwFogAmount(i.posWS, _WorldSpaceCameraPos);
                float t = _SwTime.x;
                if (_Kind < 0.5)
                {
                    half d = saturate(1.0 - length(i.uv * 2.0 - 1.0));
                    half g = d * d * (0.35 + 0.65 * d) * lerp(1.0, 0.35, _SwTime.w) * i.card.z;
                    return half4(_Colour.rgb * (g * see), 0);
                }
                if (_Kind < 1.5)
                {
                    half4 c;
                    if (_HasAtlas > 0.5)
                    {
                        float f = t * 13.0 + i.card.x * 16.0;
                        c = lerp(Picture(i.uv, f), Picture(i.uv, f + 1.0), frac(f));
                        c.a = min(c.a, saturate(Lum(c.rgb) * 1.6)); // works for pictures on black as well as on clear
                        c.rgb *= c.a;
                    }
                    else c = Drawn(i.uv, i.card.x, t);
                    // Beside the sun a flame is a shape, not a light: by day it hides what is behind it and its colour is deeper.
                    half day = _SwTime.w;
                    return half4(c.rgb * _Colour.rgb * lerp(half3(1.0, 1.0, 1.0), half3(1.0, 0.66, 0.36), day) * see, c.a * lerp(_Cover, 0.92, day) * see);
                }
                // Moth: two pairs of rounded wings and a small body.
                float2 q = float2(abs(i.uv.x * 2.0 - 1.0), i.uv.y * 2.0 - 1.0);
                float wing = min(length((q - float2(0.46, 0.24)) / float2(0.50, 0.44)), length((q - float2(0.32, -0.34)) / float2(0.34, 0.36)));
                half a = max(smoothstep(1.0, 0.86, wing), smoothstep(1.0, 0.7, length(q / float2(0.12, 0.62)))) * see;
                clip(a - 0.01);
                return half4(_Colour.rgb * (0.72 + 0.28 * smoothstep(0.2, 0.9, wing)) * a, a * _Cover);
            }
            ENDHLSL
        }
    }
}
