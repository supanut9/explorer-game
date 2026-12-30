Shader "Stillwind/Sky"
{
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            Name "Sky"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Art/Shaders/SwGlobals.hlsl"
            #include "Assets/Art/Shaders/Sky/SwSkyCommon.hlsl"

            TEXTURE2D(_SwNightTex);   // milky way and aurora, painted by SwClouds.compute
            TEXTURE2D(_SwStarTex);    // 128 x 128 random numbers
            float4 _SwSunDisc;    // xyz true direction to the sun, w brightness of the disc
            float4 _SwSunTint;    // rgb colour of the disc
            float4 _SwMoonDisc;   // xyz true direction to the moon, w brightness of the disc
            float4 _SwMoonPhase;  // xyz direction the moon is lit from, w brightness of its dark side
            float4 _SwNight;      // x how much of the night sky shows, w rainbow
            float4 _SwDusk;       // rgb glow that stays where the sun went down, a its height
            float4 _SwBelt;       // rgb pink band opposite a low sun
            float4x4 _SwStarTurn; // world direction -> star map, whose y axis is the pole of the milky way
            float4 _SwMeteorHead, _SwMeteorTail; // directions, head w brightness

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = mul((float3x3)UNITY_MATRIX_M, v.positionOS.xyz);
                return o;
            }

            // One star at most per square of a grid laid over the six faces of a cube. The star texture holds random numbers.
            float3 StarLayer(float2 uv, int2 face, float count, float share, float px)
            {
                float2 g = (uv * 0.5 + 0.5) * count, cell = floor(g);
                float4 r = LOAD_TEXTURE2D(_SwStarTex, (int2(cell) + face) & 127); // xy place, z brightness, w colour and rhythm
                float2 o = (g - cell - 0.2 - 0.6 * r.xy) * (1.5708 / count);
                float d = dot(o, o) / (px * px * (0.60 + 0.80 * r.z * r.z * r.z));
                float3 star = float3(0.0, 0.0, 0.0);
                UNITY_BRANCH if (d < 60.0 && frac(r.w * 7.0 + r.x) < share)
                {
                    float mag = r.z * r.z; mag *= mag;
                    float glint = 0.76 + 0.24 * sin(_SwTime.x * (1.2 + 3.1 * r.y) + r.w * 40.0);
                    star = lerp(float3(1.0, 0.78, 0.60), float3(0.66, 0.80, 1.0), r.w) * ((exp(-d) + 0.030 / (1.0 + d * 0.35)) * (0.13 + 2.1 * mag * mag) * glint);
                }
                return star;
            }

            float3 Stars(float3 dir, float px, float crowd)
            {
                float3 d = mul((float3x3)_SwStarTurn, dir), a = abs(d);
                float3 q = a.x >= a.y && a.x >= a.z ? float3(d.yz, d.x) : a.y >= a.z ? float3(d.xz, d.y) : float3(d.xy, d.z);
                float2 uv = q.xy / abs(q.z);
                uv *= 1.2733 - 0.2733 * abs(uv); // spread the squares evenly over the sphere
                int2 face = int2(a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 43 : 87, q.z > 0.0 ? 0 : 61);
                float3 c = StarLayer(uv, face, 30.0, 0.55, px) * 1.5 + StarLayer(uv, face + 17, 98.0, 0.22 + 0.7 * crowd, px) * 0.42;
                return c * saturate(dir.y * 5.0 + 0.06); // the air near the horizon swallows them
            }

            // Colour of the full moon's face at a point of the unit disc.
            float3 MoonFace(float2 p, float3 n)
            {
                float2 q = p / (0.62 + 0.38 * n.z); // the face is a ball, so its marks crowd together near the rim
                float sea = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * 0.085 + 0.23, 0).r * 0.72 + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * 0.26 + 0.6, 0).g * 0.28;
                float3 c = lerp(float3(1.0, 0.985, 0.94), float3(0.52, 0.58, 0.70), smoothstep(0.47, 0.62, sea) * 0.80);
                float2 g = q * 2.3 + 11.0, cell = floor(g);
                for (uint i = 0u; i < 9u; i++)
                {
                    float2 o = cell + float2(float(i % 3u), float(i / 3u)) - 1.0;
                    float3 r = SwHash3(o);
                    float d = length(g - o - 0.15 - 0.7 * r.xy) / (0.10 + 0.26 * r.z * r.z);
                    c *= 1.0 - (0.16 * smoothstep(1.0, 0.60, d) - 0.13 * smoothstep(0.34, 0.0, abs(d - 1.08))) * step(0.40, r.z);
                }
                return c;
            }

            void Moon(inout float3 col, float3 dir, float px)
            {
                const float radius = 0.040;
                float3 m = _SwMoonDisc.xyz;
                if (dot(dir, m) < 0.9985) return;
                float3 r = normalize(cross(float3(0.0, 1.0, 0.0), m)), u = cross(m, r);
                float2 p = float2(dot(dir, r), dot(dir, u)) / radius;
                float d2 = dot(p, p);
                float edge = saturate((1.0 - sqrt(d2)) * radius / px + 0.5);
                if (edge <= 0.0) return;
                float3 n = float3(p, sqrt(saturate(1.0 - d2)));
                float3 l = float3(dot(_SwMoonPhase.xyz, r), dot(_SwMoonPhase.xyz, u), -dot(_SwMoonPhase.xyz, m));
                float lit = smoothstep(-0.06, 0.34, dot(n, l));
                float3 face = MoonFace(p, n) * (lit * (0.72 + 0.28 * n.z) + _SwMoonPhase.w);
                // by day only the lit part shows, pale through the blue
                float solid = lerp(lit, 1.0, saturate(_SwNight.x * 2.0));
                col = lerp(col, face * _SwMoonDisc.w + col * 0.12, edge * saturate(_SwMoonDisc.w * 4.0) * solid);
            }

            float3 Rainbow(float3 dir)
            {
                float deg = acos(clamp(-dot(dir, _SwSunDisc.xyz), -1.0, 1.0)) * 57.29578;
                float a = saturate((deg - 39.6) / 3.2), b = saturate((54.0 - deg) / 3.8); // 0 violet .. 1 red, the outer bow is mirrored
                float3 k = float3(0.86, 0.52, 0.20);
                float3 inner = saturate(1.0 - pow(abs(a - k) * float3(2.7, 2.9, 3.0), 2.0)) * (smoothstep(0.0, 0.16, a) * smoothstep(1.0, 0.90, a));
                inner.r += 0.24 * saturate(1.0 - abs(a - 0.11) * 7.0); // violet is blue with a little red
                float3 outer = saturate(1.0 - pow(abs(b - k) * float3(2.7, 2.9, 3.0), 2.0)) * (smoothstep(0.0, 0.16, b) * smoothstep(1.0, 0.90, b));
                float glow = smoothstep(43.0, 36.0, deg) * smoothstep(0.0, 40.0, deg) * 0.10 - 0.05 * smoothstep(42.6, 44.0, deg) * smoothstep(50.5, 49.0, deg);
                return inner + outer * 0.26 + glow;
            }

            float3 Sky(float3 dir, float px)
            {
                float h = max(dir.y, 0.0);
                float3 plain = SwSkyColor(dir);
                float4 cloud = SwSkyClouds(dir, plain);
                float3 col = plain;
                float brush = 0.5;
                UNITY_BRANCH if (cloud.a < 0.996)
                {
                    float sun = dot(dir, _SwSunDisc.xyz);
                    UNITY_BRANCH if (_SwBelt.a > 0.0)
                    {   // light that lingers over the place where the sun went, and the pink band on the other side
                        float2 side = dir.xz / max(length(dir.xz), 1e-3), west = _SwSunDisc.xz / max(length(_SwSunDisc.xz), 1e-3);
                        float toward = dot(side, west), k = saturate(toward * 0.5 + 0.5), k2 = k * k;
                        col += _SwDusk.rgb * (k2 * k2 * k * exp(-h * _SwDusk.a));
                        float band = (h - 0.17) * 8.0;
                        col += _SwBelt.rgb * (saturate(0.55 - toward * 0.6) * exp(-band * band));
                    }
                    UNITY_BRANCH if (_SwNight.x > 0.004)
                    {
                        float3 glow = SAMPLE_TEXTURE2D_LOD(_SwNightTex, sampler_LinearClamp, SwDomeUv(dir), 0).rgb;
                        float3 c = glow + Stars(dir, px, saturate(glow.b * 3.0));
                        float3 seg = _SwMeteorHead.xyz - _SwMeteorTail.xyz;
                        float t = saturate(dot(dir - _SwMeteorTail.xyz, seg) / max(dot(seg, seg), 1e-6));
                        float3 off = dir - _SwMeteorTail.xyz - seg * t;
                        c += float3(0.85, 0.95, 1.0) * (_SwMeteorHead.w * t * t * exp(-dot(off, off) / (px * px * (0.4 + 1.8 * t))));
                        col += c * _SwNight.x;
                    }
                    UNITY_BRANCH if (_SwMoonDisc.w > 0.004) Moon(col, dir, px);
                    float away = max(1.0 - sun, 0.0);
                    UNITY_BRANCH if (away * _SwSunDisc.w < 0.08 * _SwSunDisc.w) // the sun: a soft disc in a tight bright halo
                        col += _SwSunTint.rgb * _SwSunDisc.w * (smoothstep(0.00046, 0.00030, away) + 0.34 * exp(-away * 2400.0) + 0.075 * exp(-away * 420.0) + 0.018 * exp(-away * 80.0));

                    // high thin cloud, combed by a wind of its own; it catches the evening light first
                    float2 q = dir.xz / (h + 0.20);
                    q = float2(q.x * 0.86 + q.y * 0.51, q.y * 0.86 - q.x * 0.51);
                    float4 v = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * float2(0.045, 0.11) - _SwScroll.zw * 0.000013, 0);
                    float4 w = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * float2(0.11, 0.47) + float2(v.g * 0.22, v.r * 0.30) - _SwScroll.zw * 0.000021, 0);
                    float veil = smoothstep(0.36, 0.95, v.r * 0.55 + w.g * 0.60) * smoothstep(0.02, 0.22, h) * _SwCloudSky.a;
                    float shine = saturate(sun); shine *= shine;
                    col = lerp(col, col * 0.55 + _SwCloudSun.rgb * (0.26 + 0.56 * shine * shine) + _SwCloudSoft.rgb * 0.30, veil);
                    col *= 1.0 + (v.b - 0.5) * 0.045; // the sky itself was painted with a broad brush
                    brush = v.a;
                }
                col = col * (1.0 - cloud.a) + cloud.rgb;
                UNITY_BRANCH if (_SwNight.w > 0.004)
                    col += Rainbow(dir) * (_SwNight.w * (0.42 + 0.40 * brush) * smoothstep(-0.02, 0.05, dir.y)) * (0.25 + 0.75 * _SwCloudSun.rgb);

                // a thin layer of haze on the horizon, in the colour far hills fade to
                UNITY_BRANCH if (dir.y < 0.2) col = lerp(col, SwFogColor(dir), exp(-h * 26.0) * (dir.y > 0.0 ? 0.85 : 1.0));
                // Rain and mist hide the clouds as they hide the mountain in front of them. Without this it stands there pale, like cut out of paper.
                float murk = saturate(_SwFog.x * 416.0 - 1.0) * (1.0 - smoothstep(0.22, 0.75, h)); // nothing in clear air
                UNITY_BRANCH if (murk > 0.0)
                    col = lerp(col, SwFogColor(dir), murk * min(1.0 - exp(-_SwFog.x * exp(-max(_WorldSpaceCameraPos.y, 0.0) * _SwFog.y) / (_SwFog.y * max(h, 0.02))), _SwFog.w));
                return col;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float px = max(length(ddx(dir)), length(ddy(dir))) + 1e-5;
                float3 col = Sky(dir, px);
                col += (SwHash(i.positionCS.xy + frac(_SwTime.x) * 61.0) - 0.5) * (0.004 + 0.012 * col); // no steps in the soft gradients
                return float4(max(col, 0.0), 1.0);
            }
            ENDHLSL
        }
    }
}
