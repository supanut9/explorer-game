// Everything solid: houses, props, rocks, bark, people, animals, cloth.
// Vertex colour from the model toolkit: R shade, G tint per piece, B worn edge, A sway.
Shader "Stillwind/Prop"
{
    Properties
    {
        _Tint ("Colour", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _BaseMap ("Texture (rgb) height (a)", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Normal (rg) smooth (b) shade (a)", 2D) = "grey" {}
        _Tiling ("Repeats per metre", Float) = 1
        _TexGain ("Texture brightness fix", Float) = 1
        _TexStrength ("Texture strength", Range(0, 1)) = 0.8
        _NormalStrength ("Bump strength", Range(0, 2)) = 1
        _Smooth ("Smoothness", Range(0, 1)) = 0.3
        _Metal ("Metal", Range(0, 1)) = 0
        _Vary ("Piece variation", Range(0, 1)) = 0.5
        _Edge ("Worn edges", Range(0, 1)) = 0.4
        _Moss ("Moss on top", Range(0, 1)) = 0
        [HDR] _Glow ("Glow", Color) = (0, 0, 0, 0)
        _Through ("Light through", Range(0, 1)) = 0
        _Wrap ("Softness", Range(0, 1)) = 0.12
        _SwaySize ("Sway in metres", Float) = 0
        [Enum(Whole plant, 0, Cloth, 1, Worn cloth, 2)] _SwayMode ("Sway kind", Float) = 0
        [Toggle] _SwapUV ("Turn grain", Float) = 0
        _Outdoors ("Weather", Range(0, 1)) = 1
        _Frost ("Turns to snow high up", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _UnveilFrom ("Thins out above this height", Float) = -1000
        _UnveilNear ("Not drawn this close to the lens", Float) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        TEXTURE2D(_BaseMap); TEXTURE2D(_NormalMap);
        SAMPLER(sampler_TrilinearRepeat_Aniso4);
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint; half4 _Glow;
            float _Tiling, _TexGain, _TexStrength, _NormalStrength, _Smooth, _Metal, _Vary, _Edge, _Moss, _Through, _Wrap, _SwaySize, _SwayMode, _SwapUV, _Outdoors, _Frost, _Cull, _UnveilFrom, _UnveilNear;
        CBUFFER_END

        void SwPropUnveil(float3 posWS, float4 positionCS)
        {
            if (_UnveilFrom > 5000.0) SwThin(positionCS, _UnveilNear); // the explorer, who dissolves when the lens comes too close (BodyFade)
            else if (posWS.y > _UnveilFrom) SwUnveil(posWS, positionCS, _UnveilNear, 0.25, _UnveilNear < 1.2 ? 0.75 : 1.0); // with the hat of a snowman and the lantern on its post
        }

        // The outer window frames of the house one stands in. From behind they are only loose slats before the view, so whoever is inside doesn't see them.
        // Their pieces wear alpha 1, which on wood means nothing else (arch_parts.py, window). Every corner decides for itself, so the limits must take all
        // corners of a face or none: one that is taken alone pulls its face across the picture, as the windows upstairs once did (HomeTests).
        bool SwPropGone(float3 posWS, half4 color)
        {
            if (_SwRoom.x < 0.5 || color.a < 0.9 || _SwaySize > 0.0001) return false;
            float3 p = SwRoomPoint(posWS);
            float gap = SwRoomGap(p);
            return gap < -0.10 && gap > -0.70 && p.y < _SwRoomHalf.y * 2.0 + 0.3 && SwInRoom(SwRoomPoint(_WorldSpaceCameraPos));
        }

        struct Attributes
        {
            float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0; half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float3 SwPropMove(float3 posWS, half4 color)
        {
            if (_SwaySize > 0.0001 && color.a > 0.002)
            {
                float3 root = GetObjectToWorldMatrix()._m03_m13_m23;
                if (_SwayMode < 0.5)
                    posWS += SwSway(root, color.a, _SwaySize, SwHash(root.xz)) + float3(1, 0, 0.6) * (SwShaken(root) * color.a * 0.16);
                else
                {
                    float air = 0.12 + 0.88 * SwOpenAir(posWS), g = SwGust(posWS.xz) * air; // a curtain in a room only feels the draught
                    float wave = sin(_SwTime.x * 1.6 + _SwTime.y * 3.8 - dot(posWS, float3(2.6, 1.7, 2.1)) + SwHash(root.xz) * 6.28);
                    float wave2 = sin(_SwTime.x * 5.3 + dot(posWS, float3(-3.7, 2.9, 4.3)));
                    float3 w = float3(_SwWind.x, 0, _SwWind.y);
                    float3 o = (w * (g * 0.75 + wave * (0.10 * air + g * 0.28)) + float3(0, wave2 * 0.12 * g + wave * 0.05 * air, 0) + float3(-w.z, 0, w.x) * wave2 * 0.10 * g) * color.a * _SwaySize;
                    if (_SwayMode > 1.5) // somebody wears it: the wind lifts it off the body and never presses it through the legs
                    {
                        float2 away = posWS.xz - root.xz;
                        away /= max(length(away), 0.02);
                        o.xz -= away * min(dot(o.xz, away), 0);
                    }
                    posWS += o;
                }
            }
            return posWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local _ _UNVEIL
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3; half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = SwPropMove(TransformObjectToWorld(v.positionOS.xyz), v.color);
                o.positionCS = SwPropGone(o.posWS, v.color) ? float4(2, 2, 2, 1) : TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
                o.uv = (_SwapUV > 0.5 ? v.uv.yx : v.uv) * _Tiling;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                #ifdef _UNVEIL
                SwPropUnveil(i.posWS, i.positionCS);
                #endif
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, i.uv);
                half4 n = SAMPLE_TEXTURE2D(_NormalMap, sampler_TrilinearRepeat_Aniso4, i.uv);
                half3 N = normalize(i.normalWS) * (IS_FRONT_VFACE(face, 1.0, -1.0));
                half3 T = normalize(i.tangentWS.xyz + half3(1e-4, 0, 0));
                half3 B = cross(N, T) * i.tangentWS.w;
                half3 t = SwUnpack(n, _NormalStrength);
                if (_SwapUV > 0.5) t.xy = t.yx; // the picture lies on its side, so its bumps do as well
                half3 nrm = normalize(T * t.x + B * t.y + N * t.z);

                half shade = i.color.r, piece = i.color.g, worn = i.color.b;
                half3 paint = lerp(half3(1, 1, 1), a.rgb * _TexGain, _TexStrength);
                half3 col = _Tint.rgb * paint;
                half v = piece - 0.5;
                col *= 1.0 + v * 0.42 * _Vary;
                col = lerp(col, col * half3(1.10, 1.0, 0.86), saturate(v * 2.0) * _Vary);
                col = lerp(col, col * half3(0.92, 1.0, 1.10), saturate(-v * 2.0) * _Vary);
                col = lerp(col, col * 1.32 + 0.035, worn * _Edge * (0.55 + 0.45 * a.a));
                col *= lerp(half3(0.62, 0.64, 0.74), half3(1, 1, 1), shade);

                SwSurface s = SwNewSurface(col, nrm);
                s.smoothness = saturate(_Smooth * (0.55 + 0.9 * n.b));
                s.metallic = _Metal;
                s.occlusion = max(shade, 0.34 + 0.32 * shade) * lerp(1.0, n.a, 0.7 * _TexStrength); // even under a roof some light arrives from the ground
                s.wrap = _Wrap;
                s.through = col * _Through;
                if (_Moss > 0.01)
                {
                    half m = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, i.posWS.xz * 0.11 + i.posWS.y * 0.05, 0).b;
                    half up = smoothstep(0.45, 0.85, nrm.y + (m - 0.5) * 0.7 + (a.a - 0.5) * 0.3) * _Moss;
                    s.albedo = lerp(s.albedo, lerp(half3(0.13, 0.21, 0.045), half3(0.30, 0.36, 0.09), m) * (0.7 + 0.6 * a.a), up);
                    s.smoothness *= 1.0 - up * 0.8;
                }
                if (_Frost > 0.5) s.albedo = lerp(s.albedo, SW_SNOW, smoothstep(78.0, 92.0, i.posWS.y + (piece - 0.5) * 6.0) * SwGrounded(i.posWS));
                SwWeathered(s, i.posWS, _Outdoors * saturate(shade * 1.6 - 0.4));
                s.emission = _Glow.rgb * _Glow.a;
                half3 V = GetWorldSpaceNormalizeViewDir(i.posWS);
                half3 c = SwShade(s, i.posWS, V, GetNormalizedScreenSpaceUV(i.positionCS));
                if (i.posWS.y < 0.0) c += s.albedo * SwCaustics(i.posWS, 0.0);
                return half4(SwFogged(c, i.posWS), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = SwPropMove(TransformObjectToWorld(v.positionOS.xyz), v.color);
                o.positionCS = SwShadowClip(o.posWS, TransformObjectToWorldNormal(v.normalOS));
                return o;
            }
            half4 frag(Varyings i) : SV_Target { UNITY_SETUP_INSTANCE_ID(i); LODFadeCrossFade(i.positionCS); SwRoomLeaveOutWalls(i.posWS); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local _ _UNVEIL
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                #ifdef _UNVEIL
                float3 posWS : TEXCOORD0;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 p = SwPropMove(TransformObjectToWorld(v.positionOS.xyz), v.color);
                #ifdef _UNVEIL
                o.posWS = p;
                #endif
                o.positionCS = SwPropGone(p, v.color) ? float4(2, 2, 2, 1) : TransformWorldToHClip(p);
                return o;
            }
            half frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                #ifdef _UNVEIL
                SwPropUnveil(i.posWS, i.positionCS);
                #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }
}
