// One arm of the lighthouse beam: a soft cone of lit haze. The mesh is a tube along +Z, x and y are directions, z runs 0..1.
Shader "Stillwind/Landmarks/Beam"
{
    Properties
    {
        [HDR] _Color ("Light", Color) = (1, 0.91, 0.66, 1)
        _Length ("Length in metres", Float) = 300
        _Near ("Radius at the lamp", Float) = 0.7
        _Wide ("Radius at the end", Float) = 26
        _Haze ("Unevenness", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+40" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Length, _Near, _Wide, _Haze;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Beam"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 side : TEXCOORD1; float3 axis : TEXCOORD2; float along : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float z = v.positionOS.z;
                float r = lerp(_Near, _Wide, z);
                o.posWS = TransformObjectToWorld(float3(v.positionOS.xy * r, z * _Length));
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.side = TransformObjectToWorldDir(float3(v.positionOS.xy, 0));
                o.axis = TransformObjectToWorldDir(float3(0, 0, 1));
                o.along = z;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 V = _WorldSpaceCameraPos - i.posWS;
                float dist = length(V);
                V /= max(dist, 1e-3);
                float3 A = normalize(i.axis), N = normalize(i.side);
                float3 across = V - A * dot(V, A);
                float slant = max(length(across), 0.05);
                half body = pow(saturate(abs(dot(N, V)) / slant), 3.4);              // how much lit haze this ray crosses: nothing at the rim, all of it through the middle
                body *= min(1.0 / slant, 1.9);                                       // looking along the beam one sees through more of it
                body *= smoothstep(0.02, dot(V, A) < 0.0 ? 0.36 : 0.12, slant);      // seen from the lamp it dwindles into the distance and has no open mouth at its end
                float r = lerp(_Near, _Wide, i.along);
                half fall = 3.4 / (r + 2.7) * smoothstep(1.0, 0.35, i.along) * smoothstep(0.0, 1.0, i.along * _Length / 7.0); // the same light spread over an ever wider ring
                half n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, (i.posWS.xz - _SwScroll.zw * 0.35) * 0.009 + i.posWS.y * 0.006, 0).r;
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), here = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                half soft = saturate((behind - here) * 0.2) * saturate((dist - 0.5) * 0.25);
                soft *= lerp(1.0, 0.10 + 0.90 * smoothstep(14.0, 120.0, dist), saturate(i.along * 3.0)); // from below a sweeping beam is only a breath of light
                half c = body * fall * soft * lerp(1.0, saturate(n * 1.6), _Haze * 0.45) * _Color.a;
                half lit = 1.0 - exp(-0.95 * c); // haze, not paper: the night still shows through it
                return half4(_Color.rgb * lit, 0);
            }
            ENDHLSL
        }
    }
}
