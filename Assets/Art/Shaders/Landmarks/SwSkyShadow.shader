// The soft shadow of the whale. The pipeline only shadows the first tens of metres, this one reaches the ground from anywhere.
Shader "Stillwind/Landmarks/SkyShadow"
{
    Properties
    {
        _Body ("Where it is (xyz), heading (w)", Vector) = (0, 100, 0, 0)
        _Half ("Half width, half length, fin reach, softness", Vector) = (15, 40, 30, 0.3)
        _Strength ("Strength", Range(0, 1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-16" "IgnoreProjector" = "True" }
        // after the water: sea, lake and river cover what was drawn on their bed
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Body, _Half;
            float _Strength;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "SkyShadow"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            ZTest Always
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            // The shadow fills a leaning box: its lid is as high as the whale, its floor lies under the sea and is pushed aside along the light.
            // Whatever the shadow can fall on is inside, a mountain and the water behind it alike.
            static const float s_Low = -4.0;
            float2 Reach() { return float2(_Half.x * 0.5 + _Half.z * 1.26, _Half.y * 1.33); } // half its width and length, soft edge and fins included

            float3 Place(float3 q)                                                       // from the unit box into the world
            {
                float y = lerp(s_Low, _Body.y, q.y + 0.5), s = sin(_Body.w), k = cos(_Body.w);
                float2 a = q.xz * 2.0 * Reach();
                float2 xz = float2(a.x * k + a.y * s, a.y * k - a.x * s) - _SwSunDir.xz * ((_Body.y - y) / max(_SwSunDir.y, 0.2)) + _Body.xz;
                return float3(xz.x, y, xz.y);
            }

            float2 Under(float3 p)                                                       // metres to the side and toward the head of the whale, seen along the light
            {
                float2 q = p.xz + _SwSunDir.xz * ((_Body.y - p.y) / max(_SwSunDir.y, 0.2)) - _Body.xz;
                float s = sin(_Body.w), k = cos(_Body.w);
                return float2(q.x * k - q.y * s, q.x * s + q.y * k);
            }

            float3 Within(float3 p)                                                      // the way back into the unit box
            {
                float2 q = Under(p) / (2.0 * Reach());
                return float3(q.x, (p.y - s_Low) / max(_Body.y - s_Low, 1.0) - 0.5, q.y);
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionCS = TransformWorldToHClip(Place(v.positionOS.xyz));
                return o;
            }

            float Oval(float2 q, float2 c, float2 r, float turn)
            {
                float s = sin(turn), k = cos(turn);
                q -= c;
                return length(float2(q.x * k - q.y * s, q.x * s + q.y * k) / r);
            }

            // Where the view through this pixel meets the ground inside the box. False when it does not.
            bool Ground(float3 cam, float3 ray, out float3 p)
            {
                float3 o = Within(cam), d = Within(cam + ray) - o;
                float3 a = (-0.5 - o) / d, b = (0.5 - o) / d, lo = min(a, b), hi = max(a, b);
                float from = max(max(lo.x, lo.y), max(lo.z, 0.0)), to = min(hi.x, min(hi.y, hi.z)), t = from;
                p = cam + ray * from;
                float gap = p.y - max(SwHeight(p.xz), 0.0);
                if (ray.y > 0.05 || gap <= 0.0 || to <= from) return false;
                UNITY_LOOP for (int n = 1; n <= 12; n++)
                {
                    float next = lerp(from, to, n * n / 144.0);                          // short steps close by, long ones far away
                    float3 q = cam + ray * next;
                    float over = q.y - max(SwHeight(q.xz), 0.0);
                    if (over <= 0.0) { p = cam + ray * lerp(t, next, gap / (gap - over)); return true; }
                    t = next; gap = over;
                }
                return false;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float raw = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 p = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                #if UNITY_REVERSED_Z
                // A picture that knows no depth here (raw is 0 all over it): the shape of the island tells where the ground is. Two ifs, because a shader
                // works out both sides of an "and": Ground() put its own answer into p everywhere, and a second whale lay in the air as a shadow.
                UNITY_BRANCH if (raw <= 0.0)
                {
                    float3 g;
                    if (!Ground(_WorldSpaceCameraPos, normalize(p - _WorldSpaceCameraPos), g)) return half4(1, 1, 1, 1);
                    p = g;
                }
                #endif
                float3 cam = _WorldSpaceCameraPos;                                       // water carries the shadow on its surface, not on its bed
                float level = p.y < 0.0 ? 0.0 : p.y > 12.0 && p.y < _SwIsland.w && SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, SwUv(p.xz), 0).b < 0.5 ? _SwIsland.w : p.y;
                if (level > p.y && cam.y > level) p = lerp(cam, p, (cam.y - level) / (cam.y - p.y));
                float2 q = Under(p);
                UNITY_BRANCH if (p.y >= _Body.y || any(abs(q) > Reach())) return half4(1, 1, 1, 1);
                float w = _Half.x, l = _Half.y, f = _Half.z;
                float e = Oval(q, float2(0, l * 0.18), float2(w, l * 0.78), 0);
                e = min(e, Oval(q, float2(0, -l * 0.62), float2(w * 0.38, l * 0.42), 0));
                e = min(e, Oval(float2(abs(q.x), q.y), float2(w * 0.42, -l * 1.02), float2(w * 0.55, l * 0.13), 0.5));
                e = min(e, Oval(float2(abs(q.x), q.y), float2(w * 0.5 + f * 0.45, l * 0.16), float2(f * 0.58, l * 0.15), 0.45));
                half shade = smoothstep(1.0 + _Half.w, 1.0 - _Half.w, e) * _Strength * smoothstep(0.10, 0.32, _SwSunDir.y);
                shade *= smoothstep(17.0, 32.0, _Body.y - p.y);                           // a wall beside the whale: no hard line at the height of its belly
                shade *= 1.0 - SwFogAmount(p, _WorldSpaceCameraPos);
                shade *= SwOpenAir(p);                                                       // walls of a room stand in no sun
                return half4(lerp(half3(1, 1, 1), half3(0.44, 0.52, 0.68), shade), 1);
            }
            ENDHLSL
        }
    }
}
