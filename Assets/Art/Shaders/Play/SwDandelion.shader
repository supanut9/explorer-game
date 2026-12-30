// A whole field of dandelions in one mesh. Each has a stem and a head that always faces the eye: a yellow flower that closes
// and opens again as a ball of seeds, or a ball that loses them one by one.
Shader "Stillwind/Play/Dandelion"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-30" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Dandelion"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            float4 _Heads[64]; // four heads each: 0..1 how many seeds are left, 1..2 growing again
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 head : TEXCOORD1; }; // head: number, 0 stem 1 head, height, seed
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float2 uv : TEXCOORD1; nointerpolation float4 info : TEXCOORD2; }; // state, part, seed, cover

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                uint k = (uint)(v.head.x + 0.5);
                float state = _Heads[k >> 2][k & 3], seed = v.head.w;
                float3 root = TransformObjectToWorld(v.positionOS.xyz);
                float4 trod = SwTrample(root.xz);
                float grass = lerp(0.15, 0.66, SAMPLE_TEXTURE2D_LOD(_SwGrassMap, sampler_LinearClamp, SwUv(root.xz), 0).g); // always a little taller than that
                float tall = max(v.head.z, grass * 0.95 + 0.08 + 0.12 * seed) * (1.0 - 0.35 * trod.b), part = v.head.y, up01 = part > 0.5 ? 1.0 : v.uv.y;
                float3 lean = SwSway(root, 1.0, 0.17, seed) + float3(trod.r, 0, trod.g) * 0.22;
                lean.y -= dot(lean.xz, lean.xz) * 0.8;
                float3 p = root + float3(0, tall * up01, 0) + lean * up01 * up01;
                float3 V = normalize(_WorldSpaceCameraPos - p), right = normalize(cross(float3(0, 1, 0), V)), up = cross(V, right);
                float far = distance(_WorldSpaceCameraPos, p), cover = 1.0;
                if (part > 0.5)
                {
                    float grow = saturate(state - 1.0), flower = smoothstep(0.0, 0.30, grow) * (1.0 - 0.55 * smoothstep(0.55, 0.70, grow) * (1.0 - smoothstep(0.72, 0.95, grow)));
                    float size = (state > 1.0 ? flower : 1.0) * lerp(0.050, 0.068, frac(seed * 7.3));
                    size *= 1.0 + 0.25 * saturate(far * 0.03 - 0.3); // a little larger far away, or they sparkle
                    p += (right * v.uv.x + up * v.uv.y) * size;
                }
                else
                {
                    float wide = max(0.0042, far * 0.0011);
                    cover = saturate(0.0042 / wide * 1.6);
                    p += right * v.uv.x * wide;
                }
                o.posWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv;
                o.info = float4(state, part, seed, cover);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float state = i.info.x, seed = i.info.z;
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS), right = normalize(cross(float3(0, 1, 0), V)), up = cross(V, right);
                float2 p = i.uv;
                half a = i.info.w;
                SwSurface s;
                if (i.info.y < 0.5)
                {
                    s = SwNewSurface(lerp(half3(0.13, 0.20, 0.045), half3(0.34, 0.24, 0.12), p.y * 0.7), normalize(right * p.x + V * 0.6));
                    s.through = s.albedo * 0.6;
                }
                else
                {
                    float r = length(p), turn = atan2(p.y, p.x), thin = fwidth(p.x);
                    clip(1.02 - r);
                    float3 N = right * p.x + up * p.y + V * sqrt(saturate(1.0 - r * r));
                    half soft = smoothstep(1.0, 1.0 - max(thin * 1.5, 0.05), r), fine = saturate(1.5 - thin * 8.0);
                    half grow = saturate(state - 1.0), ball = state > 1.0 ? smoothstep(0.70, 0.95, grow) : saturate(state);
                    if (state > 1.0 && grow < 0.72)
                    {
                        half petals = 0.5 + 0.5 * cos(turn * 23.0 + floor(r * 4.5) * 1.9);
                        s = SwNewSurface(lerp(half3(0.86, 0.50, 0.02), half3(0.95, 0.74, 0.06), saturate(r * 1.2 - petals * 0.35 * fine)), normalize(N + float3(0, 0.8, 0)));
                        s.through = s.albedo * 0.5;
                        a = soft * saturate((1.02 - r - 0.13 * petals * fine) * 14.0);
                    }
                    else
                    {
                        // tufts sit on the ball in jittered cells; each has a number and leaves when there is less left than that
                        float c0 = cos(seed * 40.0), s0 = sin(seed * 40.0);
                        float3 q = float3(p.x * c0 - p.y * s0, p.x * s0 + p.y * c0, sqrt(saturate(1.0 - r * r)));
                        q /= abs(q.x) + abs(q.y) + q.z;
                        float2 g = q.xy * 4.3 + seed * 13.0, cell = floor(g), f = frac(g) - 0.5 - (SwHash2(cell) - 0.5) * 0.3;
                        half here = step(SwHash(cell + 7.7), ball * 1.001);
                        half tuft = saturate(1.05 - length(f) * 1.9) * (0.62 + 0.38 * cos(atan2(f.y, f.x) * 7.0 + cell.x));
                        half spokes = pow(abs(cos(turn * 13.0 + seed * 30.0)), 14.0) * (1.0 - r) * ball;
                        half rim = smoothstep(0.55, 0.97, r);
                        half puff = lerp(0.60 * ball, here * saturate(tuft * 0.95 + rim * 0.42 + 0.10) + spokes * 0.5, fine);
                        half core = smoothstep(0.20, 0.13, r);
                        s = SwNewSurface(lerp(half3(0.88, 0.88, 0.84), half3(0.27, 0.21, 0.10), core), normalize(N + float3(0, 0.25, 0)));
                        s.through = s.albedo * (1.0 - core) * 0.95;
                        a = saturate(max(puff * soft, core));
                    }
                }
                s.wrap = 0.55;
                s.smoothness = 0.05;
                SwWeathered(s, i.posWS, 0.5);
                half3 c = SwFogged(SwShade(s, i.posWS, V, GetNormalizedScreenSpaceUV(i.positionCS)), i.posWS);
                return half4(c * a, a);
            }
            ENDHLSL
        }
    }
}
