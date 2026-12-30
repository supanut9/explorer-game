// What a camera sees below the surface: colours fade with distance, light falls in moving shafts, and the
// waterline wobbles across the picture. Drawn twice over the finished frame: once to take light away, once to add it.
Shader "Stillwind/Underwater"
{
    Properties
    {
        [HideInInspector] _Src ("Source", Float) = 1
        [HideInInspector] _Dst ("Target", Float) = 1
        [HideInInspector] _Adds ("Adds light", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+30" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst], Zero One
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/Water/SwWater.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Src, _Dst, _Adds;
            CBUFFER_END
            SAMPLER(sampler_TrilinearRepeat_Aniso4);
            float4 _SwUnder;      // x height of the surface at the camera, y 1 when it matters, zw its slope
            float4 _SwUnderTint;  // rgb colour of this water, w how thick it is

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionCS = _SwUnder.y > 0.5 ? float4(v.positionOS.xy, UNITY_NEAR_CLIP_VALUE, 1.0) : float4(0.0, 0.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 cam = _WorldSpaceCameraPos;
                float3 ray = ComputeWorldSpacePosition(uv, SampleSceneDepth(uv), UNITY_MATRIX_I_VP) - cam;
                float dist = max(length(ray), 0.01), t = _SwTime.x;
                float3 dir = ray / dist;

                // where the water stands on the lens: right where the near plane cuts through the surface, so both lines meet
                float lens = max(_ProjectionParams.y, 0.02);
                float3 pane = dir * (lens / max(dot(dir, GetViewForwardDir()), 0.2));
                float wave = 0.0110 * sin(uv.x * 19.0 + t * 2.9) + 0.0070 * sin(uv.x * 37.0 - t * 4.3) + 0.0035 * sin(uv.x * 71.0 + t * 6.1);
                float below = (_SwUnder.x - cam.y + dot(_SwUnder.zw, pane.xz) - pane.y) / lens + wave + 0.018;
                half under = smoothstep(-0.006, 0.014, below);
                half brim = exp(-below * below / 0.00055);

                float depth = max(_SwUnder.x - cam.y, 0.0);
                float path = dir.y > 0.0 ? min(dist, depth / max(dir.y, 1e-3)) : dist;
                half3 left = exp(-half3(0.300, 0.072, 0.058) * (min(path, 80.0) * _SwUnderTint.w));
                half haze = 1.0 - exp(-path * 0.085 * _SwUnderTint.w);

                if (_Adds < 0.5) return half4(lerp(half3(1, 1, 1), left * (1.0 - haze * 0.9), under) * (1.0 - 0.34 * brim), 1);

                SwSunlight light = SwWaterLight(SwCloudShadow(cam));
                half3 water = _SwUnderTint.rgb * light.inside * lerp(0.42, 1.25, smoothstep(-0.9, 0.95, dir.y)) * exp(-depth * 0.055);

                // shafts of light: each step looks up along the sun to the moving surface. The stretch of surface one step
                // covers is a line, and the sampler blurs along it, so five steps are smooth without any noise
                float2 slant = light.dir.xz / max(light.dir.y, 0.35);
                float far = min(path, 13.0);
                float2 entry = cam.xz + slant * (_SwUnder.x - cam.y), run = dir.xz - slant * dir.y;
                float2 stretch = run * (far / 5.0), width = float2(-stretch.y, stretch.x) * 0.1 + 0.02;
                half shafts = 0;
                UNITY_UNROLL for (int k = 0; k < 5; k++)
                {
                    float d = far * (k + 0.5) / 5.0;
                    float2 top = entry + run * d;
                    half2 x = half2(SAMPLE_TEXTURE2D_GRAD(_SwFbmTex, sampler_TrilinearRepeat_Aniso4, top * 0.110 + t * float2(0.012, 0.009), stretch * 0.110, width * 0.110).g,
                                    SAMPLE_TEXTURE2D_GRAD(_SwFbmTex, sampler_TrilinearRepeat_Aniso4, top * 0.047 - t * float2(0.010, 0.013), stretch * 0.047, width * 0.047).r);
                    half beam = smoothstep(0.46, 0.74, x.x * 0.5 + x.y * 0.5);
                    shafts += beam * exp(-d * 0.16);
                }
                half toward = 0.35 + 0.65 * pow(saturate(dot(dir, light.dir) * 0.5 + 0.5), 3.0);
                half3 c = water * haze + light.colour * _SwUnderTint.rgb * (shafts * toward * saturate(far * 0.25) * 0.55 * exp(-depth * 0.06));
                return half4(c * under + light.white * half3(0.62, 0.95, 1.0) * (brim * 0.14), 1);
            }
            ENDHLSL
        }
    }
}
