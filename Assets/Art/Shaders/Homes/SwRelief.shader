// The island on the table: 1 to 480, made from the same height map as the one outside, with the same clouds passing over it.
// Vertex colour of the small things on it: rgb paint, a what it is: 1 painted wood, 0.75 glows by itself, 0.5 a window, lit in the evening, 0.25 the river.
Shader "Stillwind/Relief"
{
    Properties
    {
        _Ground ("1 the land and the sea, 0 things on them", Float) = 0
        _Mark ("Chosen place (xz), radius, strength", Vector) = (0, 0, 20, 0)
        _Lake ("Lake (xz), its northern bank, level", Vector) = (0, 0, 0, 20)
        _Evening ("Windows are lit", Range(0, 1)) = 0
        _River ("The river runs", Range(0, 1)) = 0
        _High ("Heights stretched", Float) = 1.1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #define METRES 480.0
        CBUFFER_START(UnityPerMaterial)
            float4 _Mark, _Lake;
            float _Ground, _Evening, _River, _High;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };

        // 0 land, 1 sea, 2 lake; level: height of the water there
        float SwTinyWater(float2 w, float h, out float level)
        {
            level = 0.0;
            float2 q = (w - _Lake.xy) / float2(72.0, 58.0);
            if (h < _Lake.w && dot(q, q) < 1.0 && w.y > _Lake.z) { level = _Lake.w; return 2.0; }
            return h < 0.0 ? 1.0 : 0.0;
        }

        float3 SwTinyPlace(float3 p)
        {
            if (_Ground < 0.5) return p;
            float2 w = p.xz * METRES;
            float h = SwHeight(w), level;
            float water = SwTinyWater(w, h, level);
            return float3(p.x, p.y + (water > 0.5 ? level : h) * _High / METRES, p.z);
        }
        ENDHLSL
        Pass
        {
            Name "Relief"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 at : TEXCOORD2; float2 uv : TEXCOORD3; half4 color : COLOR; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(SwTinyPlace(v.positionOS.xyz));
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.at = v.positionOS.xz * METRES;
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            float4 Noise(float2 p) { return SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, p, 0); }

            void Water(inout SwSurface s, float2 w, float deep, float flow)
            {
                float t = _SwTime.x;
                float a = Noise(w * 0.011 + t * float2(0.010, 0.006)).r + Noise(w * 0.027 - t * float2(0.013, 0.017)).g;
                float3 c = lerp(float3(0.30, 0.66, 0.60), float3(0.045, 0.32, 0.40), smoothstep(0.5, 7.0, deep));
                c = lerp(c, float3(0.018, 0.13, 0.23), smoothstep(6.0, 28.0, deep));
                s.albedo = c * (0.86 + 0.18 * a);
                // rings of foam wander in to the shore
                float swash = sin(deep * 2.1 + t * 0.9 + a * 3.0), near = 1.0 - smoothstep(0.2, 3.4, deep);
                s.albedo = lerp(s.albedo, float3(0.93, 0.96, 0.94), saturate(near * smoothstep(0.45, 0.95, swash) + (1.0 - smoothstep(0.0, 0.55, deep)) * 0.75) * 0.85 * (1.0 - flow));
                s.smoothness = 0.86;
                float2 e = float2(Noise(w * 0.045 + t * 0.03).b, Noise(w * 0.045 + 0.4 - t * 0.025).a) - 0.5;
                s.normal = normalize(s.normal + TransformObjectToWorldDir(float3(e.x, 0, e.y)) * 0.34);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 w = i.at;
                float life = SwLife(w);
                SwSurface s;
                float3 light = 0;
                if (_Ground > 0.5)
                {
                    float h = SwHeight(w), level, water = SwTinyWater(w, h, level);
                    float3 n = SwGroundNormal(w);
                    float steep = n.y;
                    n = normalize(float3(n.x * 1.25, n.y, n.z * 1.25)); // carved a little deeper than it is
                    float4 a = SAMPLE_TEXTURE2D_LOD(_SwGroundA, sampler_LinearClamp, SwUv(w), 0), b = SAMPLE_TEXTURE2D_LOD(_SwGroundB, sampler_LinearClamp, SwUv(w), 0), k = Noise(w * 0.013), f = Noise(w * 0.09);
                    float3 c = lerp(float3(0.20, 0.33, 0.075), float3(0.41, 0.47, 0.13), k.r * 0.75 + f.g * 0.25);
                    c = lerp(c, float3(0.52, 0.47, 0.17), a.a * 0.5);
                    c = lerp(c, float3(0.13, 0.22, 0.06), a.b * 0.8);
                    c = lerp(c, float3(0.40, 0.34, 0.29) * (0.8 + 0.5 * f.r), smoothstep(0.80, 0.60, steep));
                    c = lerp(c, float3(0.58, 0.42, 0.25), a.r * 0.85);
                    c = lerp(c, float3(0.60, 0.56, 0.51), a.g * 0.9);
                    c = lerp(c, float3(0.86, 0.74, 0.51), b.r);
                    c = lerp(c, float3(0.49, 0.48, 0.46), b.g * 0.7);
                    c = lerp(c, float3(0.90, 0.93, 0.97), max(b.b, saturate(_SwWeather.z)));
                    // where the island still sleeps the paint has lost its colour
                    c = lerp(dot(c, float3(0.34, 0.5, 0.16)) * float3(1.0, 0.985, 0.95), c, 0.42 + 0.58 * life);
                    if (water > 0.5) n = float3(0, 1, 0);
                    s = SwNewSurface(c, normalize(TransformObjectToWorldDir(n)));
                    s.smoothness = 0.24;
                    s.occlusion = 0.75 + 0.25 * steep;
                    if (water > 0.5) Water(s, w, level - h, 0.0);
                    float d = distance(w, _Mark.xy) / _Mark.z;
                    light = float3(1.0, 0.66, 0.24) * (_Mark.w * (smoothstep(0.16, 0.0, abs(d - 1.0 - 0.06 * sin(_SwTime.x * 3.0))) * 0.9 + 0.10 * smoothstep(1.0, 0.0, d)));
                    s.albedo *= 0.55 + 0.45 * SwCloudShadow(float3(w.x, h, w.y)); // the same clouds as outside
                }
                else
                {
                    float3 c = i.color.rgb;
                    int kind = (int)round(i.color.a * 4.0);
                    if (kind == 4) c = lerp(dot(c, float3(0.34, 0.5, 0.16)) * float3(1.0, 0.985, 0.95), c, 0.45 + 0.55 * life);
                    s = SwNewSurface(c, normalize(i.normalWS));
                    s.smoothness = 0.28;
                    if (kind == 1)
                    {
                        s.normal = normalize(TransformObjectToWorldDir(float3(0, 1, 0)));
                        Water(s, w, 2.4, 1.0);
                        float run = Noise(float2(i.uv.x * 0.35, i.uv.y * 0.012 - _SwTime.x * 0.055)).g;
                        s.albedo = lerp(float3(0.40, 0.36, 0.29), lerp(s.albedo, float3(0.88, 0.95, 0.95), smoothstep(0.56, 0.74, run) * 0.7), _River);
                        s.smoothness = lerp(0.1, 0.8, _River);
                    }
                    else if (kind == 2) light = c * (3.2 * _Evening);
                    else if (kind == 3) light = c * 1.6;
                }
                half3 V = GetWorldSpaceNormalizeViewDir(i.posWS);
                s.emission = light;
                return half4(SwShade(s, i.posWS, V, GetNormalizedScreenSpaceUV(i.positionCS)), 1);
            }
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
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(SwTinyPlace(v.positionOS.xyz)); return o; }
            half frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
