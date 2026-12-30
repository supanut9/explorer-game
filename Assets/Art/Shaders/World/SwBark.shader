// The trunk of a fir: bark like on Stillwind/Prop, but it steps aside together with its crown.
// Vertex colour: R shade, G tint per piece, B worn edge, A sway.
Shader "Stillwind/Bark"
{
    Properties
    {
        _Tint ("Colour", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _BaseMap ("Texture (rgb) height (a)", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Normal (rg) smooth (b) shade (a)", 2D) = "grey" {}
        _Tiling ("Repeats per metre", Float) = 1
        _TexStrength ("Texture strength", Range(0, 1)) = 0.8
        _NormalStrength ("Bump strength", Range(0, 2)) = 1
        _Smooth ("Smoothness", Range(0, 1)) = 0.1
        _Vary ("Piece variation", Range(0, 1)) = 0.2
        _SwaySize ("Sway in metres", Float) = 0.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        #include "Assets/Art/Shaders/World/SwFir.hlsl"
        TEXTURE2D(_BaseMap); TEXTURE2D(_NormalMap);
        SAMPLER(sampler_TrilinearRepeat_Aniso4);
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Tiling, _TexStrength, _NormalStrength, _Smooth, _Vary, _SwaySize;
        CBUFFER_END
        struct Attributes
        {
            float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        // the same bend as the needles, see SwLeafPosition
        float3 SwBarkPosition(Attributes v)
        {
            float3 root = GetObjectToWorldMatrix()._m03_m13_m23;
            return TransformObjectToWorld(v.positionOS.xyz) + SwSway(root, v.color.a, _SwaySize, SwHash(root.xz)) + float3(1, 0, 0.6) * (SwShaken(root) * v.color.a * 0.16);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 tangentWS : TEXCOORD2; float3 uv : TEXCOORD3; half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = SwBarkPosition(v);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
                o.uv = float3(v.uv * _Tiling, SwAside(GetObjectToWorldMatrix()._m03_m13_m23));
                o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                SwDissolve(i.uv.z, i.positionCS.xy);
                SwUnveil(i.posWS, i.positionCS, 0.8);
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, i.uv.xy), n = SAMPLE_TEXTURE2D(_NormalMap, sampler_TrilinearRepeat_Aniso4, i.uv.xy);
                half3 N = normalize(i.normalWS), T = normalize(i.tangentWS.xyz + half3(1e-4, 0, 0)), B = cross(N, T) * i.tangentWS.w, t = SwUnpack(n, _NormalStrength);
                half3 nrm = normalize(T * t.x + B * t.y + N * t.z);
                half shade = i.color.r;
                half3 col = _Tint.rgb * lerp(half3(1, 1, 1), a.rgb, _TexStrength) * (1.0 + (i.color.g - 0.5) * 0.42 * _Vary) * lerp(half3(0.62, 0.64, 0.74), half3(1, 1, 1), shade);
                SwSurface s = SwNewSurface(col, nrm);
                s.smoothness = saturate(_Smooth * (0.55 + 0.9 * n.b));
                s.occlusion = shade * lerp(1.0, n.a, 0.7 * _TexStrength);
                SwWeathered(s, i.posWS, saturate(shade * 1.6 - 0.4));
                return half4(SwFogged(SwShade(s, i.posWS, GetWorldSpaceNormalizeViewDir(i.posWS), GetNormalizedScreenSpaceUV(i.positionCS)), i.posWS), 1);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionCS = SwShadowClip(SwBarkPosition(v), TransformObjectToWorldNormal(v.normalOS));
                return o;
            }
            half4 frag(Varyings i) : SV_Target { UNITY_SETUP_INSTANCE_ID(i); LODFadeCrossFade(i.positionCS); return 0; }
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; float4 posWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = float4(SwBarkPosition(v), SwAside(GetObjectToWorldMatrix()._m03_m13_m23));
                o.positionCS = TransformWorldToHClip(o.posWS.xyz);
                return o;
            }
            half frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                SwDissolve(i.posWS.w, i.positionCS.xy);
                SwUnveil(i.posWS.xyz, i.positionCS, 0.8);
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }
}
