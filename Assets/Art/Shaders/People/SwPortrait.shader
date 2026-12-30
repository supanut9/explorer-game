Shader "Stillwind/People/Portrait"
{
    Properties
    {
        _MainTex ("Painting", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_TexelSize;
        CBUFFER_END

        struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(v.positionOS);
            o.uv = v.uv;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Brushwork"
            Tags { "LightMode"="PortraitBlit" }
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Paint

            float Grain(float2 p)
            {
                float3 n = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                n += dot(n, n.yzx + 33.33);
                return frac((n.x + n.y) * n.z);
            }

            float4 Paint(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0.0) uv.y = 1.0 - uv.y;
                #endif
                float2 pixel = floor(uv * 512.0);
                float fibre = Grain(pixel) - 0.5;
                float2 centre = uv - 0.5;
                float2 source = centre * float2(1.0, 0.762) + 0.5;
                float3 color = 0;
                float best = 1e6;
                // Keep the quietest of four overlapping strokes, preserving strong edges.
                [unroll] for (int q = 0; q < 4; ++q)
                {
                    float2 dir = float2((q & 1) == 0 ? 1 : -1, (q & 2) == 0 ? 1 : -1);
                    float3 sum = 0;
                    float3 squares = 0;
                    [unroll] for (int y = 0; y < 4; ++y)
                    [unroll] for (int x = 0; x < 4; ++x)
                    {
                        float2 stroke = float2(x, y) * dir;
                        stroke.x += stroke.y * 0.34 + fibre;
                        float3 c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex,
                            saturate(source + stroke * float2(0.0024, 0.0019)), 0).rgb;
                        sum += c;
                        squares += c * c;
                    }
                    float3 mean = sum / 16.0;
                    float3 variance = abs(squares / 16.0 - mean * mean);
                    float score = dot(variance, float3(0.3, 0.56, 0.14));
                    if (score < best) { best = score; color = mean; }
                }
                float luma = dot(color, float3(0.3, 0.58, 0.12));
                color = lerp(luma.xxx, color, 1.16) * float3(1.06, 1.0, 0.91) + float3(0.023, 0.013, 0.018);
                color *= 1.0 - 0.42 * dot(centre, centre);
                float2 margins = 0.5 - abs(centre);
                float border = min(margins.x, margins.y) + 0.013 * Grain(floor(pixel / 5.0)) + 0.009 * fibre;
                float weave = sin(pixel.x * 2.2) * sin(pixel.y * 2.6);
                color = lerp(float3(0.83, 0.72, 0.54), color, smoothstep(0.022, 0.035, border));
                return float4(saturate(color * (1.0 + 0.078 * fibre + 0.024 * weave)), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Canvas"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Canvas

            float4 Canvas(Varyings i) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
            }
            ENDHLSL
        }
    }
}
