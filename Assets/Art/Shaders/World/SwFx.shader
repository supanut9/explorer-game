// Puffs, petals, sparks and splashes. One shader for all: _Glow 0 is lit paint, 1 is pure light.
// Lit ones take the light of the place where they are: sun and its shadow, clouds, sky, lamps, and the sun shining through them.
// Needs the particle streams position, colour, uv, age, size, centre (FxSystem.Build sets them). Without them it still draws.
Shader "Stillwind/Fx"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Picture", 2D) = "white" {}
        _Glow ("Light instead of paint", Range(0, 1)) = 0
        _Boost ("Brightness", Float) = 1
        _Soft ("Soft edge in metres", Float) = 0.4
        _Wisp ("Thins out from the rim while it ages", Range(0, 1)) = 0
        _Through ("Sunlight that shines through", Float) = 0
        _Tear ("Foam: the picture says how long each spot lasts, and it tears into lace with age", Range(0, 1)) = 0
        _Air ("A ring of moving air instead of the picture", Range(0, 1)) = 0
        _Near ("Fades out closer to the lens than this, metres (of the rings of air only large ones)", Float) = 0
        _Stands ("Splashes: it stands in water, which must not cut it off along a line", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_vertex _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_vertex _ _CLUSTER_LIGHT_LOOP
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float _Glow, _Boost, _Soft, _Wisp, _Through, _Air, _Near, _ZTest, _Tear, _Stands;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; float4 centre : TEXCOORD1; }; // uv.z age 0..1, uv.w size in metres
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; float3 posWS : TEXCOORD1; half3 light : TEXCOORD2; float2 over : TEXCOORD3; half low : TEXCOORD4; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.color = v.color;
                o.uv = float4(v.uv.xyz, max(_Soft, v.uv.w * _Wisp * 0.45));
                o.over = float2(o.posWS.y - SwHeight(o.posWS.xz), v.uv.w);                       // how far above the island's ground, and its size
                UNITY_BRANCH if (_Stands > 0.0)
                {   // the water in front of its foot does not hide it, and the foot itself is thin
                    float3 to = _WorldSpaceCameraPos - o.posWS;
                    float4 near = TransformWorldToHClip(o.posWS + to * min(0.9 * _Stands * v.uv.w / max(length(to), 0.01), 0.4));
                    o.positionCS.z = near.z / near.w * o.positionCS.w;
                    o.low = _Stands * (v.centre.y - o.posWS.y) / max(v.uv.w, 0.01);
                }
                // every puff has one light, a little brighter toward its upper side
                float3 at = dot(v.centre.xyz, v.centre.xyz) > 0.0 ? lerp(o.posWS, v.centre.xyz, 0.7) : o.posWS; // not everything sends its middle along
                half sun = SwSunShadow(at + float3(0, 0.15, 0)) * SwCloudShadow(at);
                half through = pow(saturate(dot(normalize(at - _WorldSpaceCameraPos), _MainLightPosition.xyz)), 6.0) * _Through;
                half3 lit = _MainLightColor.rgb * (sun * (lerp(0.62, 0.66, _Wisp) + through)) + SwAmbient(float3(0, 0.6, 0)) * lerp(1.0, 0.92, _Wisp);
            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = at;
                float4 sp = ComputeScreenPos(o.positionCS);
                inputData.normalizedScreenSpaceUV = saturate(sp.xy / max(sp.w, 1e-4));
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light a = GetAdditionalLight(lightIndex, at, half4(1, 1, 1, 1), false);
                    half3 shine = a.color * (SwSoft(a.distanceAttenuation) * a.shadowAttenuation * 0.45);
                    // smoke and dust scatter the light of a fire: less of it comes to the eye, and most of its colour is lost
                    lit += lerp(shine, lerp(dot(shine, half3(0.30, 0.59, 0.11)).xxx, shine, 0.45) * 0.45, saturate(_Wisp * 3.0));
                LIGHT_LOOP_END
            #endif
                o.light = lerp(lit, half3(1, 1, 1), _Glow) * _Boost * lerp(1.0, 0.30 + 0.70 * _SwTime.w, _Air); // air is not brighter than the evening around it
                return o;
            }

            // Wind that runs in a circle: two thin lines of streaks, never thicker than a metre or two however large the ring is. From far away they melt into a soft ring.
            half Breath(float2 q, float age, float size, float dist)
            {
                float r = length(q), turn = atan2(q.y, q.x) * 0.15915494;                        // whole repeats of the noise, so it has no seam
                half slow = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(turn * 2.0 + age * 0.12, size * 0.013 + 0.2), 1).g;
                half quick = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(turn * 3.0 - _SwTime.x * 0.09, r * 2.4 + slow * 0.10), 1).b;
                float wide = min(lerp(0.30, 1.50, smoothstep(14.0, 130.0, dist)) / max(size * 0.5, 0.05), 0.11), bend = slow - 0.5;
                float a = (r - 0.82 - bend * 0.16) / wide, b = (r - 0.67 - bend * 0.30) / (wide * 1.7);
                half even = smoothstep(20.0, 110.0, dist) * 0.55;
                return lerp(0.55, 1.0, smoothstep(4.0, 16.0, max(size, dist * 0.4))) * saturate(exp(-a * a) * lerp(smoothstep(0.30, 0.74, quick), 1.0, even) + 0.5 * exp(-b * b) * lerp(smoothstep(0.66, 0.26, quick), 1.0, even));
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy);
                half close = 1;
                UNITY_BRANCH if (_Air > 0.0)
                {
                    float dist = distance(i.posWS, _WorldSpaceCameraPos), near = min(_Near, i.over.y * 0.6);
                    a = lerp(a, half4(1, 1, 1, Breath(i.uv.xy * 2.0 - 1.0, i.uv.z, i.over.y, dist)), _Air);
                    close = smoothstep(near * 0.4, near + 0.01, dist);
                }
                half gone = i.uv.z * i.uv.z * _Wisp * 0.62;
                half cover = saturate((a.a - gone) / (1.0 - gone)) * i.color.a, torn = 0.30 + 0.52 * i.uv.z;
                cover = lerp(cover, smoothstep(torn, torn + 0.24, a.a) * i.color.a, _Tear);
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), here = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                if (_Near > 0.0 && _Air == 0.0) close = smoothstep(_Near * 0.25, _Near, here);
                half room = saturate((behind - here) / max(i.uv.w, 0.001));
                room = min(room, lerp(1.0, saturate(i.over.x / (0.06 + 0.35 * i.uv.w)), _Wisp));
                half alpha = cover * lerp(room, room * room * (3.0 - 2.0 * room), _Wisp) * saturate((here - 0.25) * lerp(2.5, 0.9, _Wisp)) * close;
                alpha *= 1.0 - smoothstep(0.08, 0.40, i.low);
                half3 c = a.rgb * i.color.rgb * i.light;
                float fog = SwFogAmount(i.posWS, _WorldSpaceCameraPos);
                c = lerp(c, SwFogColor(normalize(i.posWS - _WorldSpaceCameraPos)) * (1.0 - _Glow), fog);
                return half4(c * alpha, alpha * (1.0 - _Glow));
            }
            ENDHLSL
        }
    }
}
