// A window seen from the street. There is no room behind it, only this shader: it works out where the line of sight would meet the walls, the curtains
// and whatever stands on the sill of a small room, so everything in there shifts against everything else as one walks past.
// uv: whole part = size of the window in steps of 2.5 cm, the rest = where on the window (see glass() in arch_parts.py).
Shader "Stillwind/Window"
{
    Properties
    {
        [HDR] _Glow ("Lamp in the room, a = how strong", Color) = (1, 0.62, 0.25, 0.9)
        _Uneven ("Unevenness", Range(0, 0.2)) = 0.03
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Glow;
            float _Uneven;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL
        Pass
        {
            Name "Window"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; nointerpolation float2 dice : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 _SwCurtains[6]; // the houses with real rooms: xy where, z which cloth hangs at their windows, w 1. See Home.Hang

            float Hash(float n) { return frac(sin(n * 91.345 + 4.7) * 43758.5453); }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                float3 root = GetObjectToWorldMatrix()._m03_m13_m23; // the same house stands here more than once
                o.dice.x = Hash(v.color.g * 3.0 + dot(round(root * 2.0), float3(0.137, 0.311, 0.073)));
                o.dice.y = -1.0;
                UNITY_UNROLL for (int i = 0; i < 6; i++) if (_SwCurtains[i].w > 0.5 && distance(root.xz, _SwCurtains[i].xy) < 1.5) o.dice.y = _SwCurtains[i].z;
                return o;
            }

            static const float3 s_Cloth[6] = { float3(0.62, 0.13, 0.08), float3(0.04, 0.23, 0.22), float3(0.66, 0.36, 0.05), float3(0.60, 0.52, 0.38), float3(0.23, 0.08, 0.20), float3(0.05, 0.36, 0.33) };
            static const float3 s_Wall[4] = { float3(0.62, 0.50, 0.33), float3(0.36, 0.44, 0.34), float3(0.56, 0.36, 0.24), float3(0.34, 0.40, 0.46) };

            float Box(float2 p, float2 middle, float2 half_, float soft) { float2 d = abs(p - middle) - half_; return 1.0 - smoothstep(-soft, soft, max(d.x, d.y)); }
            float Disc(float2 p, float2 middle, float2 radius, float soft) { return 1.0 - smoothstep(1.0 - soft, 1.0 + soft, length((p - middle) / radius)); }

            // What stands on the sill, seen at p (metres, 0 = middle of the window, y from the sill). rgb = colour, a = there.
            float4 Sill(float2 p, float kind, float dice)
            {
                float4 c = 0;
                if (kind < 0.30) // a plant in a pot
                {
                    float pot = Box(p, float2(0, 0.055), float2(0.055 + 0.16 * (p.y - 0.055), 0.055), 0.006);
                    float leaves = 0;
                    [unroll] for (int i = 0; i < 5; i++)
                    {
                        float t = i * 0.5 - 1.0, s = sin(t), k = cos(t);
                        float2 q = p - float2(0, 0.10);
                        q = float2(q.x * k - q.y * s, q.x * s + q.y * k);
                        leaves = max(leaves, Disc(q, float2(0, 0.10 + 0.02 * Hash(dice + i)), float2(0.026, 0.095), 0.16));
                    }
                    c = float4(0.10, 0.26, 0.05, leaves);
                    c = lerp(c, float4(0.52, 0.19, 0.09, 1), pot);
                }
                else if (kind < 0.55) // some books, and one that leans
                {
                    float x = p.x / 0.034, n = floor(x), h = 0.15 + 0.06 * Hash(n + dice * 17.0);
                    float in_ = step(abs(n + 0.5), 3.0) * step(p.y, h) * step(0.0, p.y);
                    c = float4(s_Cloth[(uint)(abs(n) * 2.0 + dice * 5.0) % 5] * (0.7 + 0.6 * Hash(n)) * smoothstep(0.0, 0.16, min(frac(x), 1.0 - frac(x)) + 0.05), in_);
                }
                else if (kind < 0.72) // a cat that watches the street
                {
                    float body = Disc(p, float2(0, 0.075), float2(0.085, 0.095), 0.06), head = Disc(p, float2(0.015, 0.195), float2(0.056, 0.050), 0.08);
                    float2 e = float2(abs(p.x - 0.015) - 0.034, p.y - 0.232);
                    float ears = step(abs(e.x) * 1.7 + e.y, 0.030) * step(-0.02, e.y);
                    float tail = Disc(p, float2(0.12, 0.03), float2(0.06, 0.020), 0.1);
                    c = float4(lerp(float3(0.09, 0.07, 0.06), float3(0.50, 0.24, 0.07), step(0.5, dice)), max(max(body, head), max(ears, tail)));
                }
                else if (kind < 0.86) // a jug with two twigs
                {
                    float jug = max(Disc(p, float2(0, 0.06), float2(0.055, 0.065), 0.08), Box(p, float2(0, 0.13), float2(0.026, 0.03), 0.005));
                    float twig = max(1.0 - smoothstep(0.003, 0.008, abs(p.x - (p.y - 0.12) * 0.32)), 1.0 - smoothstep(0.003, 0.008, abs(p.x + (p.y - 0.12) * 0.20))) * step(0.12, p.y) * step(p.y, 0.33);
                    float buds = max(Disc(p, float2(0.055, 0.29), 0.020, 0.2), max(Disc(p, float2(-0.036, 0.30), 0.022, 0.2), Disc(p, float2(0.035, 0.23), 0.015, 0.2)));
                    c = float4(0.10, 0.07, 0.04, twig);
                    c = lerp(c, float4(0.75, 0.28, 0.24, 1), buds);
                    c = lerp(c, float4(0.10, 0.32, 0.33, 1), jug);
                }
                return c;
            }

            // What the look along d meets behind the glass. p = where it enters, in metres: 0 = middle of the window, y from the sill.
            float3 Room(float2 p, float2 size, float3 d, float dist, float dice, float hung, float3 wall, float3 day)
            {
                float soft = clamp(dist * 0.0012, 0.004, 0.05); // edges as wide as a pixel

                // every window has its own room, the same one every evening
                float lamp = _Glow.a, other = Hash(dice * 31.0 + 0.7), third = Hash(dice * 57.0 + 1.9);

                // the room itself: 0.55 m wider than the window on both sides, its floor 0.95 m under the sill
                float3 low = float3(-0.5 * size.x - 0.55, -0.95, 0.0), high = float3(0.5 * size.x + 0.55, size.y + 0.42, 2.3);
                float3 inv = 1.0 / (d > 0.0 ? max(d, 1e-4) : min(d, -1e-4)); // with its sign, or a level look meets the wall behind the eye
                float tx = (d.x > 0.0 ? high.x - p.x : low.x - p.x) * inv.x, ty = (d.y > 0.0 ? high.y - p.y : low.y - p.y) * inv.y, tz = high.z * inv.z;
                float t = min(tx, min(ty, tz));
                float3 hit = float3(p, 0) + d * t;

                float3 base, lampAt = float3((third - 0.5) * 0.5 * size.x, high.y - 0.48, 1.25);
                float3 face; // which way the thing that was hit looks
                if (t == tz)
                {
                    face = float3(0, 0, -1);
                    base = wall * lerp(0.55, 1.0, smoothstep(-soft, soft, hit.y + 0.05)); // panels up to the sill
                    base *= 1.0 - 0.30 * (1.0 - smoothstep(0.0, 0.02, abs(hit.y + 0.05)));
                    // a shelf with books and jars, and a picture beside it
                    float side = dice > 0.5 ? 1.0 : -1.0;
                    float2 q = float2(hit.x * side - 0.30, hit.y - 0.42);
                    float board = Box(q, float2(0, -0.015), float2(0.44, 0.016), soft), n = floor(q.x / 0.05), h = 0.13 + 0.09 * Hash(n + dice * 40.0);
                    float row = step(abs(q.x), 0.40) * step(0.0, q.y) * smoothstep(soft, -soft, q.y - h) * step(0.22, Hash(n * 3.1 + dice)) * smoothstep(0.0, soft, min(frac(q.x / 0.05), 1.0 - frac(q.x / 0.05)) * 0.05 + soft * 0.4);
                    base = lerp(base, s_Cloth[(uint)(Hash(n + 5.0) * 4.99)] * 0.8, row);
                    base = lerp(base, float3(0.16, 0.08, 0.035), board);
                    float2 r = float2(hit.x * side + 0.42, hit.y - 0.52), frame = float2(0.17, 0.13);
                    base = lerp(base, float3(0.20, 0.10, 0.04), Box(r, 0, frame, soft));
                    base = lerp(base, lerp(float3(0.70, 0.62, 0.46), s_Cloth[(uint)(third * 4.99)], step(r.y, 0.03 * sin(r.x * 17.0 + dice * 9.0))), Box(r, 0, frame - 0.03, soft));
                }
                else if (t == ty)
                {
                    face = float3(0, d.y > 0.0 ? -1 : 1, 0);
                    float beam = smoothstep(0.26, 0.30, abs(frac(hit.z * 1.1 + 0.2) - 0.5));
                    base = d.y > 0.0 ? lerp(float3(0.52, 0.42, 0.28), float3(0.17, 0.09, 0.04), beam) : float3(0.30, 0.16, 0.07) * (0.8 + 0.4 * Hash(floor(hit.x * 7.0)));
                }
                else
                {
                    face = float3(d.x > 0.0 ? -1 : 1, 0, 0);
                    base = wall * lerp(0.55, 1.0, smoothstep(-soft, soft, hit.y + 0.05));
                }

                // a lamp hangs in the middle of the room, and by day some light comes in through the window
                float3 toLamp = lampAt - hit;
                float near = dot(toLamp, toLamp);
                float3 light = _Glow.rgb * lamp * (0.35 + 1.5 * (0.35 + 0.65 * saturate(dot(normalize(toLamp), face))) / (0.35 + near));
                float3 c = base * (light * 1.35 + day * 0.40 / (1.0 + hit.z * 0.9));
                // It has a shade of cloth, a cord up to the ceiling, and below it one sees a little of the bulb.
                if (lampAt.z * inv.z < t + 0.3)
                {
                    float2 m = (float3(p, 0) + d * (lampAt.z * inv.z) - lampAt).xy;
                    float down = saturate((0.075 - m.y) / 0.155), edge = lerp(0.05, 0.16, down * (0.55 + 0.45 * down));
                    float shade = smoothstep(soft, -soft, abs(m.x) - edge) * smoothstep(-soft, soft, 0.075 - m.y) * smoothstep(-soft, soft, m.y + 0.08);
                    float2 b = m - float2(0, -0.088);
                    c = lerp(c, 0.03 * (day + _Glow.rgb * lamp), smoothstep(soft, -soft, abs(m.x) - 0.007) * step(0.0, m.y));
                    c = lerp(c, float3(0.42, 0.36, 0.26) * day * 0.4 + _Glow.rgb * lamp * 4.2, Disc(b, 0, float2(0.046, 0.036), 0.2));
                    float3 cloth = lerp(float3(0.78, 0.62, 0.40), s_Cloth[(uint)(dice * 4.99)] * 1.5, step(0.45, other));
                    c = lerp(c, cloth * (day * 0.30 + _Glow.rgb * lamp * lerp(0.8, 2.3, down * down)) * (0.93 + 0.07 * sin(m.x / edge * 11.0)), shade);
                    c += _Glow.rgb * lamp * 0.20 / (1.0 + 45.0 * dot(b, b));
                }

                // whatever stands on the sill, a hand's width behind the glass
                float3 lit = _Glow.rgb * lamp, sky = day * 0.62;
                float2 s = p + d.xy * (0.13 * inv.z);
                float4 thing = size.x > 0.5 ? Sill(s - float2((third - 0.5) * (size.x - 0.42), 0), other < 0.5 ? dice : dice * 0.86, third) : 0;
                c = lerp(c, thing.rgb * (sky + lit * 0.45), thing.a);

                // the curtains, close behind the glass and drawn aside
                float2 k = p + d.xy * (0.06 * inv.z);
                float rest = size.x * 0.5 - abs(k.x), y01 = saturate(k.y / size.y);
                float wide = size.x * lerp(0.17, 0.27, other) * lerp(1.0, 0.62, smoothstep(0.75, 0.30, y01)) * lerp(1.0, 1.28, smoothstep(0.30, 0.0, y01)); // gathered in the lower third
                float fold = sin(rest * 95.0 / (0.5 + y01) + dice * 6.0 + sin(k.y * 7.0) * 0.5);
                float cloth = 1.0 - smoothstep(-soft, soft, rest - wide - 0.006 * fold);
                float head = smoothstep(-soft, soft, k.y - (size.y - 0.10 - 0.012 * sin(k.x * 38.0 + dice * 9.0))); // a frill along the top
                float3 dye = s_Cloth[hung < 0.0 ? (uint)(third * 4.99) : (uint)(hung + 0.5)];
                float3 drape = dye * (0.62 + 0.38 * fold) * (sky + lit * 0.50) + dye * lit * 0.55; // the lamp shines through the cloth
                c = lerp(c, drape, max(cloth, head));

                return c;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                LODFadeCrossFade(i.positionCS);
                float3 toEye = _WorldSpaceCameraPos - i.posWS;
                float dist = length(toEye);
                float3 V = toEye / dist, N = normalize(i.normalWS);

                // The axes of the window. Which way uv.x runs is told by how place and uv change on the screen: no mirrored house can get it wrong.
                float2 size = floor(i.uv) / 40.0, at = saturate((frac(i.uv) - 0.02) / 0.96);
                float3 px = ddx(i.posWS), py = ddy(i.posWS);
                float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float det = ux.x * uy.y - uy.x * ux.y;
                float3 T = normalize(float3(N.z, 0, -N.x)), up = normalize(float3(0, 1, 0) - N * N.y);
                if (dot(px * uy.y - py * ux.y, T) * det < 0.0) T = -T;

                // far away only the light is left, as it was before anything could be made out
                float lamp = _Glow.a, other = Hash(i.dice.x * 31.0 + 0.7);
                float3 wall = s_Wall[(uint)(other * 3.99)], day = (SwAmbient(N) + GetMainLight().color * 0.22 * _SwSunDir.w) * SwCloudShadow(i.posWS);
                float3 c = _Glow.rgb * lamp * 0.92 + wall * day * 0.22;

                // old glass: every look through it bends a little
                float2 wave = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(dot(i.posWS, T), i.posWS.y) * 0.24, 3).rg - 0.5;
                float3 way = -V + (T * wave.x + up * wave.y) * _Uneven * 2.0;
                float3 d = float3(dot(way, T), dot(way, up), max(-dot(way, N), 0.03));
                [branch] if (dist < 70.0) c = lerp(Room(float2((at.x - 0.5) * size.x, at.y * size.y), size, d, dist, i.dice.x, i.dice.y, wall, day), c, smoothstep(38.0, 70.0, dist));

                // the evening on the glass
                float3 M = normalize(N + (T * wave.x + up * wave.y) * _Uneven);
                half ndv = saturate(dot(M, V)), fresnel = 0.055 + 0.60 * pow(1.0 - ndv, 4.0) * smoothstep(0.0, 0.2, ndv);
                float3 R = reflect(-V, M);
                float3 mirror = R.y > 0.0 ? SwSkyColor(R) : lerp(SwSkyColor(float3(R.x, 0, R.z)), SwAmbient(R), saturate(-R.y * 5.0));
                Light sun = GetMainLight();
                float glint = pow(saturate(dot(M, normalize(sun.direction + V))), 700.0) * 12.0 * SwSunShadow(i.posWS);
                c = c * (1.0 - fresnel) + mirror * fresnel + sun.color * glint;
                return half4(SwFogged(c, i.posWS), 1.0);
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
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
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
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            half frag(Varyings i) : SV_Target { UNITY_SETUP_INSTANCE_ID(i); LODFadeCrossFade(i.positionCS); return i.positionCS.z; }
            ENDHLSL
        }
    }
}
