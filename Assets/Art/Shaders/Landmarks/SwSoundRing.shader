// The note of the summit bell made visible: a low wave of light that runs down the mountain to the shore. Over water there is nothing to carry it.
// Mesh: x is the angle 0..1 around the ring, y the way across the wave 0..1.
Shader "Stillwind/Landmarks/SoundRing"
{
    Properties
    {
        [HDR] _Color ("Light", Color) = (0.62, 1, 0.92, 1)
        _Radius ("Radius in metres", Float) = 10
        _Width ("Width in metres", Float) = 6
        _Height ("Height in metres", Float) = 1.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+24" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Radius, _Width, _Height;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "SoundRing"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 at : TEXCOORD1; float3 up : TEXCOORD2; }; // at.z: 1 on gentle ground, 0 on cliffs

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float4x4 m = GetObjectToWorldMatrix();
                float a = v.positionOS.x * 6.2831853, k = v.positionOS.y, r = max(_Radius + (k - 0.6) * _Width, 0.05);
                float2 dir = float2(sin(a), cos(a)), xz = float2(m._m03, m._m23) + dir * r, side = float2(dir.y, -dir.x) * clamp(r * 0.011, 0.5, 3.0);
                float h = SwHeight(xz);
                float4 near = float4(SwHeight(xz + side), SwHeight(xz - side), SwHeight(xz + dir * 2.0), SwHeight(xz - dir * 2.0));
                float mean = dot(near, 0.25), lift = sin(k * SW_PI);
                float2 slope = (near.xz - near.yw) / float2(2.0 * length(side), 4.0), rise = abs(slope);
                float bulge = SW_PI * sin(2.0 * k * SW_PI) * _Height / max(_Width, 0.1);  // how steeply the wave itself stands here
                o.up = float3(0, 1, 0) - float3(side.x, 0, side.y) / length(side) * slope.x - float3(dir.x, 0, dir.y) * (slope.y + bulge);
                o.posWS = float3(xz.x, max(max(h, mean), 0.0) + 0.2 + lift * lift * _Height, xz.y); // it glides over sharp edges
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.at = float3(v.positionOS.x, k, smoothstep(2.6, 1.1, max(rise.x, rise.y)));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 xz = i.posWS.xz;
                half n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, xz * 0.045 - _SwTime.x * 0.03, 0).g, fine = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, xz * 0.19 + _SwTime.x * 0.05, 0).r;
                half crest = smoothstep(0.0, 0.62, i.at.y) * smoothstep(1.0, 0.60, i.at.y); // soft before and behind
                crest *= crest * (0.30 + 0.75 * n + 0.45 * fine);
                float3 V = _WorldSpaceCameraPos - i.posWS;
                float here = length(V);
                half facing = abs(dot(normalize(i.up), V / max(here, 0.01)));
                half day = saturate(_SwSunDir.w);
                half edge = smoothstep(0.0, lerp(0.75, 0.46, day), facing); // where the wave turns away from the eye it thins out, so its top has no line
                half lake = SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, SwUv(xz), 0).b;
                half land = smoothstep(0.51, 0.60, lake) * smoothstep(0.4, 2.2, SwHeight(xz));
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), depth = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                half a = crest * edge * land * i.at.z * saturate((behind - depth) * 0.6 + 0.15) * smoothstep(3.0, 18.0, depth) * _Color.a; // around the lens it would be a veil over everything
                a *= 1.0 - 0.6 * SwFogAmount(i.posWS, _WorldSpaceCameraPos);
                a *= lerp(0.42, 1.0, day); // in the dark the same light would be a white wall
                return half4(_Color.rgb * a, a * lerp(0.06, 0.22, day));
            }
            ENDHLSL
        }
    }
}
