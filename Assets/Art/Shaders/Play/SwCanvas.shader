// A painted canvas in the light of the day: the thickness of the paint (alpha) catches the sun along every stroke.
Shader "Stillwind/Play/Canvas"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Canvas"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            TEXTURE2D(_Painting);
            float4 _Painting_TexelSize;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 tangentWS : TEXCOORD2; float2 uv : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = TransformObjectToWorldDir(v.tangentOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 p = SAMPLE_TEXTURE2D(_Painting, sampler_LinearClamp, i.uv);
                float2 e = _Painting_TexelSize.xy * 1.2;
                half weave = sin(i.uv.x * 900.0) * sin(i.uv.y * 680.0) * 0.05 * saturate(1.3 - fwidth(i.uv.x) * 500.0);
                half x = SAMPLE_TEXTURE2D(_Painting, sampler_LinearClamp, i.uv + float2(e.x, 0)).a - p.a, y = SAMPLE_TEXTURE2D(_Painting, sampler_LinearClamp, i.uv + float2(0, e.y)).a - p.a;
                float3 N = normalize(i.normalWS), T = normalize(i.tangentWS), B = normalize(cross(T, N));
                B = dot(B, float3(0, 1, 0)) < 0 ? -B : B;
                SwSurface s = SwNewSurface(p.rgb * (1.0 + weave), normalize(N - T * (x * 1.3) - B * (y * 1.3)));
                s.smoothness = 0.42;
                s.wrap = 0.3;
                s.emission = p.rgb * (SwAmbient(N) * 0.55 + 0.02); // readable in the shade and by night
                half3 V = GetWorldSpaceNormalizeViewDir(i.posWS);
                return half4(SwFogged(SwShade(s, i.posWS, V, GetNormalizedScreenSpaceUV(i.positionCS)), i.posWS), 1);
            }
            ENDHLSL
        }
    }
}
