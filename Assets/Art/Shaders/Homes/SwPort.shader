// The small round window in a front door, seen from inside: glass so thick that only the colours of sky, trees and meadow come through.
Shader "Stillwind/Port"
{
    Properties
    {
        _Tint ("Glass", Color) = (0.93, 0.98, 0.95, 1)
        _Uneven ("Unevenness", Range(0, 0.2)) = 0.060
        _Bright ("Brightness", Range(0, 3)) = 1.35
        _Horizon ("How high the country reaches", Range(-0.4, 0.2)) = -0.13
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Assets/Art/Shaders/Sky/SwSkyCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Uneven, _Bright, _Horizon;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL
        Pass
        {
            Name "Port"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS), N = normalize(i.normalWS);
                N = dot(N, V) < 0.0 ? -N : N;
                // blown by hand: long soft waves, and a small one here and there
                float2 at = float2(i.posWS.x + i.posWS.z, i.posWS.y);
                float2 wave = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, at * float2(0.42, 0.23), 0).rg - 0.5;
                wave += (SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, at * 1.7 + 0.3, 0).ba - 0.5) * 0.35;
                float3 dir = normalize(-V + (float3(wave.x, wave.y, -wave.x) - N * dot(float3(wave.x, wave.y, -wave.x), N)) * _Uneven * 2.0);
                float3 up = normalize(float3(dir.x, max(dir.y - _Horizon * 1.6, 0.012), dir.z)); // the houses stand above the shore: more sky than from the floor of a valley
                float3 sky = SwSkyColor(up);
                float4 cloud = SwSkyClouds(up, sky);
                sky = sky * (1.0 - cloud.a) + cloud.rgb;
                // Three soft layers: hills in the haze, the tops of the trees before them, and the meadow below the window.
                float2 way = dir.xz / max(length(dir.xz), 1e-3);
                float3 big = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, way * 0.21 + 0.4, 0).rgb, fine = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, way * 1.1, 0).rgb;
                float leaves = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(dot(way, float2(1.9, 1.3)), dir.y * 2.6), 0).b;
                float hills = _Horizon + 0.13 * big.r + 0.05 * fine.g, crowns = _Horizon - 0.12 + 0.17 * fine.r + 0.05 * leaves, meadow = _Horizon - 0.27 + 0.05 * big.g;
                Light sun = GetMainLight();
                float3 light = SwAmbient(float3(0, 1, 0)) + sun.color * 0.55 * _SwSunDir.w, haze = SwFogColor(dir);
                float3 far = lerp(float3(0.13, 0.22, 0.075) * light, haze, 0.62);
                float3 trees = lerp(lerp(float3(0.045, 0.105, 0.030), float3(0.105, 0.190, 0.045), saturate(leaves * 1.7 - 0.25 + (dir.y - crowns) * 2.0)) * light, haze, 0.16);
                float3 grass = lerp(float3(0.150, 0.235, 0.050), float3(0.235, 0.300, 0.075), saturate((meadow - dir.y) * 2.2 + wave.x)) * light;
                float3 c = lerp(far, sky, smoothstep(hills - 0.018, hills + 0.018, dir.y));
                c = lerp(trees, c, smoothstep(crowns - 0.014, crowns + 0.014, dir.y));
                c = lerp(grass, c, smoothstep(meadow - 0.05, meadow + 0.03, dir.y));
                // at night the lamp looks back from the glass
                float edge = pow(1.0 - saturate(dot(N, V)), 3.0);
                c = c * _Tint.rgb * _Bright * (1.0 - 0.5 * edge) + _SwRoomLamp.rgb * (0.05 + 0.35 * edge);
                return half4(c, 1.0);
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
            #pragma multi_compile_instancing
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
