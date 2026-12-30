// Soap bubbles, up to 96 in one mesh of cards. Each card shows a wobbling ball: the sky mirrored upright on the near side and
// upside down on the far side, and colours that run down the skin until the top turns clear, just before it pops.
Shader "Stillwind/Play/Bubble"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Bubble"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            float4 _Bubbles[96]; // xyz middle, w radius, 0 for none
            float4 _Moods[96];   // x wobble, y its phase, z age 0..1, w seed, 10 more for one that sits on water
            struct Attributes { float2 uv : TEXCOORD0; float2 card : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float2 uv : TEXCOORD1; nointerpolation uint k : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.k = (uint)(v.card.x + 0.5);
                float4 b = _Bubbles[o.k];
                float3 V = normalize(_WorldSpaceCameraPos - b.xyz), right = normalize(cross(float3(0, 1, 0), V) + float3(1e-5, 0, 0)), up = cross(V, right);
                o.uv = v.uv * 1.3;
                o.posWS = b.xyz + (right * o.uv.x + up * o.uv.y) * b.w;
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float4 b = _Bubbles[i.k], mood = _Moods[i.k];
                float turn = atan2(i.uv.y, i.uv.x), bend = 1.0 + mood.x * (0.62 * cos(2.0 * turn + mood.y) + 0.38 * cos(3.0 * turn - mood.y * 1.7));
                float2 p = i.uv / bend;
                float r2 = dot(p, p), soft = fwidth(i.uv.x) * 1.5;
                clip(1.0 - r2);
                float3 V = normalize(_WorldSpaceCameraPos - b.xyz), right = normalize(cross(float3(0, 1, 0), V) + float3(1e-5, 0, 0)), up = cross(V, right);
                float z = sqrt(1.0 - r2);
                float3 side = right * p.x + up * p.y, N = side + V * z, M = V * z - side;
                bool dome = mood.w > 5.0;
                float seed = frac(mood.w);
                if (dome) clip(dot(N, float3(0, 1, 0)) + 0.02);

                // the skin runs down: thin on top, thicker below, in slow swirls
                float2 swirl = N.xz * 0.16 + float2(seed, seed * 3.1);
                half n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, swirl + _SwTime.x * float2(0.011, 0.017), 0).r
                       + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, swirl.yx * 2.3 + N.y * 0.2 - _SwTime.x * float2(0.023, 0.013), 0).g * 0.5 - 0.75;
                float thick = max((0.62 - 0.42 * N.y + n * 0.55) * (1.05 - 0.85 * mood.z), 0.0);
                float path = thick * 2.3 * sqrt(1.0 - (1.0 - z * z) * 0.56);
                half3 film = 0.5 - 0.5 * cos(SW_PI * 2.0 * path * float3(1.0, 1.22, 1.48));
                film *= saturate(thick * 6.0);

                half fresnel = 0.05 + 0.95 * pow(1.0 - z, 2.6);
                float3 A = reflect(-V, N), B = reflect(-V, M);
                half3 near = A.y > 0 ? SwSkyColor(A) : lerp(SwSkyColor(float3(A.x, 0, A.z)), SwAmbient(A), saturate(-A.y * 4.0));
                half3 back = B.y > 0 ? SwSkyColor(B) : lerp(SwSkyColor(float3(B.x, 0, B.z)), SwAmbient(B), saturate(-B.y * 4.0));
                half3 c = (near * 0.85 + back * 0.4) * fresnel * lerp(half3(1, 1, 1), film * 2.1, 0.8);
                c += film * SwAmbient(N) * (0.10 + 0.55 * (1.0 - z) * (1.0 - z));
                Light sun = GetMainLight();
                half lit = SwSunShadow(b.xyz);
                float3 H = normalize(sun.direction + V);
                c += sun.color * lit * (pow(saturate(dot(N, H)), 500.0) * 7.0 + pow(saturate(dot(M, H)), 160.0) * 1.1 * film);
                half a = saturate(fresnel * 0.42 + 0.03) * smoothstep(1.0, 1.0 - soft * 2.0, r2);
                c *= smoothstep(1.0, 1.0 - soft * 2.0, r2);
                return half4(c * (1.0 - SwFogAmount(i.posWS, _WorldSpaceCameraPos)), a);
            }
            ENDHLSL
        }
    }
}
