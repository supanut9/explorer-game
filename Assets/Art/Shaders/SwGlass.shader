// Old window glass and still water in a bucket: clear in the middle, the sky on it toward the edges, and slightly uneven.
Shader "Stillwind/Glass"
{
    Properties
    {
        _Tint ("Colour", Color) = (0.80, 0.92, 0.92, 1)
        _Body ("Cloudiness", Range(0, 1)) = 0.07
        _Uneven ("Unevenness", Range(0, 0.2)) = 0.035
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Body, _Uneven;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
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
                N = dot(N, V) < 0 ? -N : N;
                half2 n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, (i.posWS.xz + i.posWS.y * 0.7) * 0.31, 0).rg - 0.5;
                N = normalize(N + float3(n.x, n.y, -n.x) * _Uneven * 2.0);
                half ndv = saturate(dot(N, V)), fresnel = 0.05 + 0.50 * pow(1.0 - ndv, 4.0) * smoothstep(0.0, 0.22, ndv); // a pane seen from its edge must not turn into a white wall
                float3 R = reflect(-V, N);
                half3 mirror = R.y > 0 ? SwSkyColor(R) : lerp(SwSkyColor(float3(R.x, 0, R.z)), SwAmbient(R), saturate(-R.y * 5.0));
                Light sun = GetMainLight();
                float ndh = saturate(dot(N, normalize(sun.direction + V)));
                half glint = pow(ndh, 700.0) * 14.0 * SwSunShadow(i.posWS);
                half a = saturate(fresnel + _Body);
                half3 c = mirror * fresnel + _Tint.rgb * SwAmbient(N) * _Body + sun.color * glint;
                return half4(SwFogged(c / max(a, 0.02), i.posWS) * a, a);
            }
            ENDHLSL
        }
    }
}
