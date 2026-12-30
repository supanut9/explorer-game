// A light you can look at: wisps, the lamp, a glint on a rune. It always turns to the camera. With _Billboard 0 it draws their trails.
Shader "Stillwind/Landmarks/Glow"
{
    Properties
    {
        [HDR] _Color ("Light", Color) = (0.56, 0.94, 0.88, 1)
        _Core ("Bright core", Range(0, 1)) = 0.22
        _Rays ("Star rays", Range(0, 1)) = 0
        _Billboard ("Face the camera", Float) = 1
        _Nearer ("Pull toward the camera in metres", Float) = 0
        _Far ("Stay visible through haze", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+30" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Core, _Rays, _Billboard, _Nearer, _Far;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Light"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; float soft : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.color = v.color;
                o.soft = 0.25;
                if (_Billboard > 0.5)
                {
                    float4x4 m = GetObjectToWorldMatrix();
                    float3 c = float3(m._m03, m._m13, m._m23);
                    float size = length(float3(m._m00, m._m10, m._m20));
                    c += normalize(_WorldSpaceCameraPos - c + 1e-5) * _Nearer;
                    o.posWS = c + (UNITY_MATRIX_V[0].xyz * v.positionOS.x + UNITY_MATRIX_V[1].xyz * v.positionOS.y) * size;
                    o.soft = max(size * 0.2, 0.05);
                    o.color = 1;
                }
                else o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 q = i.uv * 2.0 - 1.0;
                float d = _Billboard > 0.5 ? length(q) : abs(q.y);
                half halo = saturate(1.0 - d);
                halo *= halo * halo;
                half core = smoothstep(max(_Core, 0.01), _Core * 0.25, d);
                float2 a = abs(q);
                half rays = (pow(saturate(1.0 - a.x), 5.0) * pow(saturate(1.0 - a.y * 9.0), 2.0) + pow(saturate(1.0 - a.y), 5.0) * pow(saturate(1.0 - a.x * 9.0), 2.0)) * _Rays;
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), here = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                half see = saturate((behind - here) / i.soft + 0.15) * saturate((here - 0.15) * 3.0);
                float fog = SwFogAmount(i.posWS, _WorldSpaceCameraPos) * (1.0 - _Far);
                half3 c = _Color.rgb * (halo * 0.55 + rays) + (_Color.rgb * 0.5 + 0.5 * max(_Color.r, max(_Color.g, _Color.b))) * core;
                return half4(c * (_Color.a * i.color.a * see * (1.0 - fog)) * i.color.rgb, 0);
            }
            ENDHLSL
        }
    }
}
