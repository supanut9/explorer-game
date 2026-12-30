// Everything that drifts through the air: rain, snow, pollen, seeds, petals, leaves, fireflies, powder snow, lines of wind,
// leaves that gusts pick up from the ground, and sunbeams between trees.
// There is no list of particles anywhere. Each thing is worked out from its number alone: a random place in a box that follows
// the camera and wraps around, carried along by the metres its whole layer has travelled (AirParticles.cs adds those up).
Shader "Stillwind/Air"
{
    Properties
    {
        [NoScaleOffset] _AirTex ("Picture", 2D) = "white" {}
        _AirBox ("Box in metres, w 1 if there is a picture", Vector) = (20, 12, 20, 0)
        _AirDrift ("Metres travelled, w seconds", Vector) = (0, 0, 0, 0)
        _AirFlow ("Metres per second, w brightness", Vector) = (0, -1, 0, 1)
        _AirMany ("How many, softness of the last ones, roof above the camera, only indoors", Vector) = (0, 1, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+50" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Name "Air"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local AIR_RAIN AIR_SPLASH AIR_SNOW AIR_MOTE AIR_FLUFF AIR_PETAL AIR_LEAF AIR_FIREFLY AIR_POWDER AIR_BREEZE AIR_STRAY AIR_SHAFT
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_AirTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _AirBox, _AirDrift, _AirFlow, _AirMany;
            CBUFFER_END
            float _AirOrder, _AirNow; // the number of this draw and of the camera's present picture, see AirParticles.cs

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;    // -1..1 across the little square
                float2 tile : TEXCOORD1;  // which picture of an atlas, or random numbers
                float4 color : TEXCOORD2; // light, a how solid
                float4 more : TEXCOORD3;
            };

            // ------------------------------------------------------------------ helpers
            uint3 Mix(uint3 v)
            {
                v = v * 1664525u + 1013904223u;
                v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
                v = v ^ (v >> 16u);
                v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
                return v;
            }

            // Six random numbers that always belong to the same thing.
            void Dice(uint id, uint turn, out float3 a, out float3 b)
            {
                uint3 h = Mix(uint3(id, turn, 77u));
                a = float3(h & 0xffffu) / 65536.0;
                b = float3(h >> 16u) / 65536.0;
            }

            // A place in the box. Things stay where they are in the world, the box only decides which copy of them is near.
            // fade is 0 at the walls, where they jump to the other side. tall 0: they stand on the ground, so floor and lid do not count.
            float3 Place(float3 dice, float3 box, float3 drift, float ahead, float tall, out float fade)
            {
                float3 look = -UNITY_MATRIX_V[2].xyz;
                float3 mid = _WorldSpaceCameraPos + float3(look.x, look.y * 0.5, look.z) * box * (0.5 * ahead);
                float3 p = frac(dice + (drift - mid) / box) - 0.5;
                float3 q = abs(p) * 2.0;
                fade = saturate((1.0 - max(q.x, max(q.y * tall, q.z))) * 6.0);
                return mid + p * box;
            }

            // Metres that one pixel covers at this spot.
            float Pixel(float3 p)
            {
                float depth = max(dot(_WorldSpaceCameraPos - p, UNITY_MATRIX_V[2].xyz), 0.1);
                return depth * 2.0 / (abs(UNITY_MATRIX_P._m11) * _ScaledScreenParams.y);
            }

            // The ground, or the water that covers it.
            float Bottom(float2 xz)
            {
                float lake = SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, SwUv(xz), 0).b;
                return max(SwHeight(xz), lake < 0.5 ? _SwIsland.w : 0.0);
            }

            float SunAt(float3 p) { return SwSunShadow(p) * SwCloudShadow(p); }

            // Light on something small and thin that lets half of it through.
            float3 Glow(float3 p, float3 n, float3 away)
            {
                float3 l = _MainLightPosition.xyz;
                float behind = saturate(dot(away, l));
                float3 sun = _MainLightColor.rgb * SunAt(p);
                return sun * (0.26 + 0.52 * abs(dot(n, l)) + 0.75 * behind * behind * behind) + SwAmbient(dot(n, away) > 0.0 ? -n : n);
            }

            // The line a gust draws in the air: forward in gentle waves, most of them with one loop. w is metres along the line.
            float3 Trail(float3 start, float w, float3 a, float3 b)
            {
                float from = 9.0 + 12.0 * a.y, r = 0.55 + 0.75 * b.y, turn = 0.0, v = w;
                if (b.x < 0.72)
                {
                    float x = saturate((w - from) / (13.0 * r)); // a loop is about twice as long as the ground it covers
                    v = w - x * 7.0 * r;
                    turn = 6.28318 * lerp(x, x * x * (3.0 - 2.0 * x), 0.6);
                }
                float along = v + r * 1.9 * sin(turn), aside = sin(v * 0.21 + b.z * 6.28) * 1.2 + sin(v * 0.62 + a.x * 9.0) * 0.45 + turn * 0.10;
                float2 way = _SwWind.xy, xz = start.xz + way * along + float2(-way.y, way.x) * aside;
                float ground = (SwHeight(start.xz + way * (v - 3.0)) + SwHeight(start.xz + way * v) + SwHeight(start.xz + way * (v + 3.0))) / 3.0;
                return float3(xz.x, max(ground, 0.0) + 1.1 + 4.6 * a.y * a.y + r * (1.0 - cos(turn)) + sin(v * 0.29 + b.y * 6.28) * 0.35
                    + sin(v * 0.71 + a.x * 6.28) * 0.24, xz.y); // one wave fits into the shortest of them: a straight one looks like a scratch on the lens
            }

            // ------------------------------------------------------------------ one corner of one thing
            Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
            {
                Varyings o = (Varyings)0;
                o.positionCS = float4(0.0, 0.0, -10.0, 1.0); // out of sight, unless we get to the end
                float many = saturate((_AirMany.x - float(id)) * _AirMany.y), fade = 1.0, time = _SwTime.x;
                if (many <= 0.0 || abs(_AirOrder - _AirNow) > 0.5) return o;

                uint corner = vid % 6u;
                float2 c = float2(corner == 2u || corner == 3u || corner == 5u ? 1.0 : -1.0, corner == 1u || corner == 4u || corner == 5u ? 1.0 : -1.0);
                float3 a, b;
                Dice(id, 0u, a, b);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz, eye = _WorldSpaceCameraPos;
                float3 p = float3(0.0, 0.0, 0.0);
                o.uv = c;
                o.tile = float2(a.y < 0.5 ? 0.0 : 0.5, b.y < 0.5 ? 0.0 : 0.5);

            #if defined(AIR_RAIN)
                bool veil = id % 72u == 0u; // some are broad curtains of rain further out
                p = Place(a, _AirBox.xyz * (veil ? 2.0 : 1.0), _AirDrift.xyz * (veil ? 1.0 : (7.0 + floor(b.x * 3.0)) * 0.125), 0.6, 1.0, fade);
                float3 away = p - eye;
                float dist = length(away), px = Pixel(p);
                float3 axis = normalize(_AirFlow.xyz), side = normalize(cross(axis, away));
                float wide = veil ? 1.2 : 0.0026 + 0.0016 * b.y, shown = max(wide, px * 0.62);
                fade *= veil ? smoothstep(8.0, 16.0, dist) : smoothstep(0.6, 2.0, dist) * wide / shown;
                fade *= lerp(1.0, smoothstep(3.0, 6.5, length(away.xz)), _AirMany.z) * step(0.0, p.y); // the ground hides the rest
                float behind = saturate(dot(away / dist, _MainLightPosition.xyz));
                o.color = float4(SwAmbient(float3(0.0, 0.7, 0.0)) * 1.15 + _MainLightColor.rgb * (0.10 + 0.5 * behind * behind), veil ? 0.24 : 0.42);
                o.more = float4(veil ? 1.0 : 0.0, b.z, b.y, 0.0);
                p += axis * (c.y * (veil ? 2.3 : 0.17 + 0.17 * b.z)) + side * (c.x * shown);

            #elif defined(AIR_SPLASH)
                float life = 0.24 + 0.18 * b.y;
                float run = _AirDrift.w / life + b.x * 9.0, lap = floor(run), t = run - lap;
                Dice(id, uint(max(lap, 0.0)) + 1u, a, b); // a new place for every drop
                p = Place(a, _AirBox.xyz, float3(0.0, 0.0, 0.0), 0.7, 0.0, fade);
                p.y = SwHeight(p.xz);
                fade *= (1.0 - t) * lerp(1.0, smoothstep(3.0, 6.5, distance(p.xz, eye.xz)), _AirMany.z);
                if (fade <= 0.0 || p.y < 0.05 || Bottom(p.xz) > p.y + 0.01) return o; // open water makes its own rings
                bool ring = (id & 1u) == 0u;
                if (ring) // only what doesn't drink shows them: earth, cobbles and pebbles, no lawn and no dry sand
                {
                    float4 soil = SAMPLE_TEXTURE2D_LOD(_SwGroundA, sampler_LinearClamp, SwUv(p.xz), 0), stones = SAMPLE_TEXTURE2D_LOD(_SwGroundB, sampler_LinearClamp, SwUv(p.xz), 0);
                    if (max(max(soil.r * (1.0 - stones.r), soil.g), stones.g * 0.8) < 0.5) return o;
                }
                float3 n = SwGroundNormal(p.xz), e = normalize(cross(n, float3(0.0, 0.0, 1.0)));
                float size = ring ? lerp(0.012, 0.075, sqrt(t)) * (0.7 + 0.6 * b.z) : 0.050;
                p += ring ? n * 0.014 + (e * c.x + cross(e, n) * c.y) * size : right * (c.x * size) + up * ((c.y + 0.75) * size);
                o.color = float4(SwAmbient(float3(0.0, 0.8, 0.0)) * 1.25 + _MainLightColor.rgb * 0.22, ring ? 0.55 : 0.8);
                o.more = float4(ring ? 1.0 : 0.0, t, b.x, b.y);

            #elif defined(AIR_SNOW)
                p = Place(a, _AirBox.xyz, _AirDrift.xyz * ((6.0 + floor(b.x * 5.0)) * 0.125), 0.6, 1.0, fade);
                float t = time * (0.55 + 0.9 * b.y);
                p.xz += float2(sin(t + b.z * 6.28 + p.y * 1.1), cos(t * 0.83 + b.x * 6.28 + p.y * 0.8)) * 0.20;
                float3 away = p - eye;
                float dist = length(away), size = 0.009 + 0.018 * b.y * b.y, shown = max(size, Pixel(p));
                fade *= smoothstep(0.35, 1.2, dist) * min(size / shown * 1.25, 1.0) * lerp(1.0, smoothstep(3.0, 6.5, length(away.xz)), _AirMany.z) * step(0.0, p.y); // the ground hides the rest
                o.color = float4(SwAmbient(float3(0.0, 0.8, 0.0)) * 1.05 + _MainLightColor.rgb * (0.50 * SunAt(p)), 0.94);
                o.more = float4(saturate(shown / Pixel(p) * 0.16 - 1.0), 0.0, 0.0, 0.0); // close flakes show their crystal
                float turn = t * 0.9 + b.x * 6.28, s = sin(turn), k = cos(turn);
                p += (right * (c.x * k - c.y * s) + up * (c.x * s + c.y * k)) * shown;

            #elif defined(AIR_MOTE)
                p = Place(a, _AirBox.xyz, _AirDrift.xyz * ((6.0 + floor(b.x * 5.0)) * 0.125), 0.62, 1.0, fade);
                p += float3(sin(time * 0.41 + b.z * 6.28 + p.z), sin(time * 0.33 + b.x * 6.28 + p.x * 1.3) * 0.7, cos(time * 0.37 + b.y * 6.28 + p.x)) * 0.28;
                float3 away = p - eye;
                float dist = length(away), size = 0.0040 + 0.0060 * b.y * b.y, shown = max(size, Pixel(p) * 1.0);
                float toward = saturate(dot(away / dist, _MainLightPosition.xyz)), t2 = toward * toward;
                float glint = 0.55 + 0.45 * sin(time * (1.1 + 2.2 * b.z) + b.x * 40.0);
                fade *= smoothstep(0.4, 1.3, dist) * min(size / shown, 1.0) * glint * smoothstep(0.02, 0.25, p.y - SwHeight(p.xz));
                o.color = float4(_MainLightColor.rgb * float3(1.0, 0.84, 0.50) * (SunAt(p) * SwRoomSun(p, _MainLightPosition.xyz) * _AirFlow.w * (0.50 + 3.2 * t2 * t2 * toward)), 0.0);
                p += (right * c.x + up * c.y) * (shown * 1.7);

            #elif defined(AIR_FLUFF)
                p = Place(a, _AirBox.xyz, _AirDrift.xyz * ((6.0 + floor(b.x * 5.0)) * 0.125), 0.6, 1.0, fade);
                float gust = SwGust(p.xz), t = time * (0.7 + 0.5 * b.y) + b.z * 6.28;
                p += float3(_SwWind.x, 0.32, _SwWind.y) * (gust * 0.9) + float3(sin(t * 0.8), sin(t * 1.1 + 1.0) * 0.6, cos(t * 0.7)) * 0.32;
                float3 away = normalize(p - eye);
                float ground = Bottom(p.xz);
                fade *= smoothstep(0.5, 1.6, distance(p, eye)) * smoothstep(0.02, 0.30, p.y - ground);
                float lean = sin(t * 1.3) * 0.35 + dot(float3(_SwWind.x, 0.0, _SwWind.y), right) * gust * 0.8;
                float s = sin(lean), k = cos(lean), size = 0.038 + 0.026 * b.x;
                o.color = float4(Glow(p, float3(0.0, 1.0, 0.0), away) * 1.15, 0.95);
                p += (right * (c.x * k + c.y * s) + up * (c.y * k - c.x * s)) * max(size, Pixel(p) * 1.2);

            #elif defined(AIR_PETAL) || defined(AIR_LEAF)
                #if defined(AIR_LEAF)
                float swing = 0.34, spin = 1.5, size = 0.048 + 0.026 * b.y;
                #else
                float swing = 0.24, spin = 2.3, size = 0.026 + 0.014 * b.y;
                #endif
                p = Place(a, _AirBox.xyz, _AirDrift.xyz * ((6.0 + floor(b.x * 5.0)) * 0.125), 0.6, 1.0, fade);
                float gust = SwGust(p.xz), t = time * (0.7 + 0.6 * b.y) + a.y * 40.0, w = t * 0.37 + b.z * 6.28;
                p += float3(_SwWind.x, 0.22, _SwWind.y) * (gust * 0.8) + float3(sin(t * 0.9), sin(t * 1.8) * 0.35, cos(t * 0.77)) * swing;
                float above = p.y - Bottom(p.xz), rest = saturate(1.0 - above * 6.0);
                p.y -= min(above - 0.018, 0.0); // whatever reaches the ground slides a little and is gone
                float3 away = normalize(p - eye);
                fade *= smoothstep(0.4, 1.2, distance(p, eye)) * saturate(1.0 + above * 1.6);
                // it tumbles about its own length, and the length slowly turns
                float3 axis = normalize(float3(cos(w), 0.45 * sin(w * 0.7 + 1.0) * (1.0 - rest), sin(w)));
                float3 e = normalize(cross(axis, float3(0.0, 1.0, 0.0))), f = cross(e, axis);
                float turn = t * spin + gust * 1.5 + sin(t * 1.4) * 0.9;
                turn = lerp(turn, 0.0, rest);
                float3 across = e * cos(turn) + f * sin(turn), n = cross(across, axis);
                o.color = float4(Glow(p, n, away), 1.0);
                o.more = float4(b.x, b.z, a.x, 0.0);
                p += (across * c.x + axis * c.y) * max(size, Pixel(p) * 1.1);

            #elif defined(AIR_FIREFLY)
                p = Place(a, _AirBox.xyz, float3(0.0, 0.0, 0.0), 0.5, 0.0, fade);
                float t = time * (0.7 + 0.6 * b.x);
                p.xz += float2(sin(t * 0.31 + b.y * 6.28), cos(t * 0.27 + b.z * 6.28)) * 1.5 + float2(sin(t * 1.13 + b.x * 6.28), cos(t * 0.97 + a.y * 6.28)) * 0.32;
                p.y = Bottom(p.xz) + 0.45 + 2.1 * a.y * a.y + 0.28 * sin(t * 0.71 + b.z * 6.28);
                fade *= smoothstep(0.7, 1.8, distance(p, eye)) * saturate((_AirBox.y - abs(p.y - eye.y)) * 0.4);
                // slow waves of light roll through the swarm, and every one of them has its own little delay
                float beat = frac(time * 0.19 + dot(p.xz, float2(0.021, 0.013)) + b.x * 0.45);
                float on = smoothstep(0.0, 0.10, beat) * smoothstep(0.52, 0.18, beat);
                float size = 0.13 + 0.05 * b.y;
                o.color = float4(lerp(float3(0.62, 1.0, 0.16), float3(1.0, 0.80, 0.20), b.z * b.z * 0.8) * (_AirFlow.w * (0.05 + on)), 0.0);
                p += (right * c.x + up * c.y) * max(size, Pixel(p) * 4.0);

            #elif defined(AIR_POWDER)
                bool sheet = id % 5u == 0u; // long soft veils close to the snow, and glittering crystals above them
                p = Place(a, _AirBox.xyz, _AirDrift.xyz * ((6.0 + floor(b.x * 5.0)) * 0.125), 0.6, sheet ? 0.0 : 1.0, fade);
                float ground = Bottom(p.xz);
                if (sheet) p.y = ground + 0.25 + 2.4 * a.y * a.y;
                float3 away = p - eye;
                float dist = length(away), px = Pixel(p);
                float snowy = SAMPLE_TEXTURE2D_LOD(_SwGroundB, sampler_LinearClamp, SwUv(p.xz), 0).b;
                if (sheet)
                {
                    float3 axis = normalize(float3(_SwWind.x, 0.06 * sin(b.y * 6.28 + time), _SwWind.y)), side = normalize(cross(axis, away));
                    fade *= smoothstep(1.0, 4.0, dist) * snowy * saturate(SwGust(p.xz) * 1.3 - 0.35);
                    o.color = float4((SwAmbient(float3(0.0, 0.8, 0.0)) + _MainLightColor.rgb * (0.42 * SunAt(p))) * float3(0.80, 0.90, 1.0), 0.55);
                    p += axis * (c.x * (1.5 + 1.2 * b.z)) + side * (c.y * (0.34 + 0.30 * b.y));
                }
                else
                {
                    float shown = max(0.0045, px), toward = saturate(dot(away / dist, _MainLightPosition.xyz));
                    float flash = pow(saturate(sin(time * (2.0 + 3.0 * b.y) + b.z * 40.0)), 9.0); // crystals flash when they face the light
                    fade *= smoothstep(0.6, 1.8, dist) * step(ground, p.y) * (0.3 + 0.7 * snowy);
                    o.color = float4(_MainLightColor.rgb * (SunAt(p) * flash * (1.6 + 3.0 * toward * toward)), 0.0);
                    p += (right * c.x + up * c.y) * (shown * 1.8);
                }
                o.more = float4(sheet ? 1.0 : 0.0, b.y * 7.0, b.z * 5.0 + time * 0.06, 0.0);

            #elif defined(AIR_BREEZE)
                const float segments = 44.0;
                float life = 4.6 + 2.4 * b.y;
                float run = _AirDrift.w / life + b.x * 9.0, lap = floor(run), t = run - lap;
                Dice(id, uint(max(lap, 0.0)) + 1u, a, b);
                float3 start = Place(a, _AirBox.xyz, float3(0.0, 0.0, 0.0), 0.6, 0.0, fade);
                start.xz -= _SwWind.xy * 12.0;
                float s = (float(vid / 6u) + saturate(c.y)) / segments; // 0 at the tail, 1 at the head
                float len = 8.0 + 7.0 * b.z, u = t * life * _AirFlow.w - len * (1.0 - s);
                float gust = SwGust(start.xz + _SwWind.xy * (t * life * _AirFlow.w));
                p = Trail(start, max(u, 0.0), a, b);
                float3 next = Trail(start, max(u, 0.0) + 0.12, a, b);
                float3 away = p - eye;
                float dist = length(away), px = Pixel(p), taper = smoothstep(0.0, 0.55, s) * smoothstep(1.0, 0.90, s);
                float wide = 0.022 + 0.016 * b.z, shown = max(wide * (0.35 + 0.65 * taper), px * 0.85);
                fade *= taper * smoothstep(0.0, 0.12, t) * smoothstep(1.0, 0.72, t) * smoothstep(0.0, 4.0, u) * smoothstep(2.5, 8.0, dist) * smoothstep(_AirBox.x * 0.62, _AirBox.x * 0.40, dist);
                fade *= min(wide / shown * 1.6, 1.0) * smoothstep(0.28, 0.75, gust);
                o.color = float4((SwAmbient(float3(0.0, 0.8, 0.0)) * 1.1 + _MainLightColor.rgb * 0.60) * float3(0.93, 1.0, 0.98), 0.56);
                p += normalize(cross(next - p, away)) * (c.x * shown);

            #elif defined(AIR_STRAY)
                // It lies on the ground until its moment comes. Was there a gust at that moment, it hops, else it only trembles.
                float life = 5.0 + 3.0 * b.y;
                float run = _AirDrift.w / life + b.x * 9.0, lap = floor(run), t = run - lap;
                Dice(id, uint(max(lap, 0.0)) + 1u, a, b);
                float3 start = Place(a, _AirBox.xyz, float3(0.0, 0.0, 0.0), 0.5, 0.0, fade);
                float u = saturate((t - 0.30) / 0.48), past = (t - 0.30) * life; // where in its flight it is, and how long ago that began
                float blew = SwGust(start.xz + _SwWind.xy * ((2.2 + 7.5 * _SwWind.z) * past)); // gusts travel with the wind: upwind of here lies the past
                // whole turns only, so it comes to rest flat
                float hop = smoothstep(0.55, 1.15, blew) * (0.45 + 0.55 * b.z), arc = sin(u * SW_PI);
                float turns = floor(hop * (3.0 + 2.0 * b.y) + 0.4), aside = sin(u * 6.28318) * (b.x - 0.5) * 1.4;
                p.xz = start.xz + (_SwWind.xy * (u * (2.0 - u) * 4.2) + float2(-_SwWind.y, _SwWind.x) * aside) * hop;
                float ground = Bottom(p.xz);
                p.y = ground + 0.014 + arc * hop * (0.5 + 1.1 * a.y) + abs(sin(time * 3.1 + b.z * 40.0)) * 0.012 * SwGust(p.xz);
                fade *= smoothstep(0.0, 0.10, t) * smoothstep(1.0, 0.88, t) * smoothstep(0.6, 1.4, distance(p, eye)) * smoothstep(0.1, 0.5, ground) * saturate(1.0 - (ground - SwHeight(p.xz)) * 8.0); // not on water
                float loose = saturate(arc * hop * 3.0);
                float3 n0 = SwGroundNormal(p.xz), axis = normalize(float3(cos(b.z * 6.28 + u * 2.0), 0.3 * loose * sin(time * 1.7 + b.x * 9.0), sin(b.z * 6.28 + u * 2.0)));
                float3 e = normalize(cross(axis, n0)), f = cross(e, axis);
                float lift = 6.28318 * turns * smoothstep(0.0, 1.0, u) + 0.10 * sin(time * 5.0 + b.y * 30.0) * SwGust(p.xz) * (1.0 - loose);
                float3 across = e * cos(lift) + f * sin(lift), n = cross(across, axis);
                o.color = float4(Glow(p, n, normalize(p - eye)), 1.0);
                o.more = float4(b.x, b.z, a.x, 0.0);
                p += (across * c.x + axis * c.y) * max((0.040 + 0.022 * b.y) * _AirFlow.w, Pixel(p) * 1.1);

            #elif defined(AIR_SHAFT)
                // A beam stands where the sun finds a gap between crowns: light in the middle, shade around it.
                p = Place(a, _AirBox.xyz, float3(0.0, 0.0, 0.0), 0.7, 0.0, fade);
                float3 ray = _MainLightPosition.xyz, aside = normalize(cross(ray, float3(0.0, 1.0, 0.0)) + float3(1e-4, 0.0, 0.0)), above = cross(aside, ray);
                p.y = Bottom(p.xz);
                float wide = 0.35 + 0.55 * b.y, open = 0.0, bright = 0.0;
                for (int k = 0; k < 6; k++)
                {
                    float2 way = float2(cos(float(k) * 1.0472), sin(float(k) * 1.0472));
                    float3 off = aside * way.x + above * way.y;
                    open += SwSunShadow(p + ray * 0.6 + off * (wide * 0.6));
                    bright += SwSunShadow(p + ray * 0.6 + off * (wide + 2.2));
                }
                float gap = smoothstep(0.35, 0.95, open / 6.0) * smoothstep(0.75, 0.30, bright / 6.0);
                float len = min(9.0 / max(ray.y, 0.30), 26.0), s = saturate(c.y * 0.5 + 0.5);
                float3 middle = p + ray * (len * 0.35), away = middle - eye;
                float dist = length(away), along = dot(away / dist, ray), toward = saturate(along);
                float beside = length(cross(eye - p, ray)); // seen from inside or end on it would be a smear, not a beam
                fade *= gap * smoothstep(2.5, 6.5, beside) * smoothstep(0.12, 0.40, 1.0 - along * along) * SwCloudShadow(p);
                o.color = float4(_MainLightColor.rgb * float3(1.0, 0.88, 0.62) * (_AirFlow.w * (0.35 + 1.6 * toward * toward * toward)), 0.0);
                o.more = float4(s, b.z * 7.0, len, time * 0.035);
                p += ray * (len * s) + normalize(cross(ray, away)) * (c.x * wide * (1.0 + 0.35 * s));
            #endif

                fade *= many;
            #if defined(AIR_MOTE)
                if (_AirMany.w > 0.5) fade *= 1.0 - SwOpenAir(p);
            #else
                fade *= SwOpenAir(p); // four walls keep out wind, rain and petals, but not dust
            #endif
            #if !defined(AIR_BREEZE) // a line keeps all its corners, its ends are see-through anyway
                if (fade <= 0.002) return o;
            #endif
                if (o.color.a > 0.0) o.color.rgb *= o.color.a; // paint covers what is behind it, light (a 0) is added
                o.color *= fade;
                o.positionCS = TransformWorldToHClip(p);
                return o;
            }

            // ------------------------------------------------------------------ what it looks like
            float4 Frag(Varyings i) : SV_Target
            {
                float2 q = i.uv;
                float d2 = dot(q, q), shape = 0.0;
                float3 paint = float3(1.0, 1.0, 1.0);
                float4 pic = SAMPLE_TEXTURE2D(_AirTex, sampler_LinearClamp, q * 0.5 + 0.5);

            #if defined(AIR_RAIN)
                float x = q.x * 14.0 + i.more.y * 91.0, cell = floor(x), edge = max(fwidth(x), 0.04);
                if (i.more.x < 0.5) shape = saturate(1.0 - q.x * q.x) * smoothstep(1.0, 0.1, abs(q.y));
                else
                {   // a curtain: thin threads at uneven distances
                    float2 r = SwHash2(float2(cell, i.more.z * 57.0));
                    float y = frac(q.y * 0.9 + r.x * 5.0);
                    shape = saturate((0.045 + edge * 0.5 - abs(x - cell - 0.2 - 0.6 * r.y)) / edge) * smoothstep(0.0, 0.3, y) * smoothstep(1.0, 0.7, y) * saturate(0.09 / edge + 0.25);
                    shape *= (1.0 - q.x * q.x) * (1.0 - q.y * q.y);
                }
            #elif defined(AIR_SPLASH)
                if (i.more.x > 0.5) { float w = (sqrt(d2) - 0.78) * 7.0; shape = exp(-w * w) * 0.8; }
                else
                    for (int k = 0; k < 4; k++)
                    {   // four drops hop out of the puddle
                        float side = (float(k) - 1.5) * 0.5 + (i.more.z - 0.5) * 0.3, t = i.more.y;
                        float2 at = float2(side * t * 1.4, -0.75 + t * (3.6 + i.more.w - abs(side)) - t * t * 4.0);
                        float2 v = (q - at) / float2(0.085, 0.13);
                        shape += saturate(1.3 - dot(v, v));
                    }
                shape = saturate(shape);
            #elif defined(AIR_SNOW)
                float soft = saturate(1.0 - d2);
                float2 k = abs(q);
                float arms = min(abs(k.y), min(abs(k.x * 0.866 - k.y * 0.5), abs(k.x * 0.866 + k.y * 0.5)));
                float star = saturate((0.10 - arms) * 14.0) * saturate((1.0 - d2) * 4.0) + saturate((0.12 - abs(sqrt(d2) - 0.42)) * 10.0) * 0.6;
                float crystal = _AirBox.w > 0.5 ? SAMPLE_TEXTURE2D(_AirTex, sampler_LinearClamp, (q * 0.96 * 0.25 + 0.25) + i.tile).a : saturate(star);
                shape = lerp(soft * soft * (3.0 - 2.0 * soft), max(crystal, soft * soft * 0.35), i.more.x);
            #elif defined(AIR_MOTE)
                shape = exp(-d2 * 5.0) * saturate((1.0 - d2) * 3.0);
            #elif defined(AIR_FLUFF)
                float r = sqrt(d2), rays = abs(frac(atan2(q.x, q.y) * 1.7507 + 0.5) - 0.5); // eleven fine hairs
                float tuft = saturate(1.0 - rays * r * 9.0) * smoothstep(1.0, 0.75, r) * smoothstep(-0.55, 0.1, q.y) * 0.75 + exp(-d2 * 40.0);
                float stalk = saturate(1.0 - abs(q.x) * 18.0) * step(q.y, 0.0) * step(-0.75, q.y);
                float seed = saturate(1.6 - length((q - float2(0.0, -0.78)) / float2(0.07, 0.16)));
                shape = _AirBox.w > 0.5 ? pic.a : saturate(tuft + stalk * 0.7 + seed);
                paint = _AirBox.w > 0.5 ? pic.rgb : lerp(float3(0.96, 0.95, 0.90), float3(0.30, 0.20, 0.10), saturate(seed));
            #elif defined(AIR_PETAL) || defined(AIR_LEAF)
                float4 t = SAMPLE_TEXTURE2D(_AirTex, sampler_LinearClamp, (q * 0.96 * 0.25 + 0.25) + i.tile);
                float2 k = float2(abs(q.x), q.y);
                #if defined(AIR_LEAF)
                float body = saturate((0.62 * sqrt(saturate(1.0 - k.y * k.y)) * (1.0 - 0.30 * k.y) - k.x) * 12.0), vein = saturate(1.0 - k.x * 16.0) + saturate(1.0 - abs(frac((k.y - k.x * 0.7) * 3.0) - 0.5) * 14.0) * 0.4;
                float3 dye = lerp(lerp(float3(0.62, 0.20, 0.045), float3(0.78, 0.45, 0.07), i.more.x), float3(0.40, 0.42, 0.08), saturate(i.more.y * 2.0 - 1.35));
                float3 plain = dye * (1.0 - 0.28 * saturate(vein)) * (0.86 + 0.28 * i.more.z);
                float3 tint = lerp(float3(0.92, 0.84, 0.80), float3(1.12, 1.08, 1.0), i.more.x);
                #else
                float body = saturate((0.70 * sqrt(saturate(1.0 - k.y * k.y)) * (1.0 + 0.32 * k.y) - k.x) * 10.0) * saturate((k.x * 1.3 + 0.80 - k.y) * 9.0); // notched tip
                float3 plain = lerp(float3(0.72, 0.20, 0.33), float3(0.93, 0.58, 0.64), saturate(k.y * 0.65 + 0.50 + i.more.x * 0.25));
                float3 tint = lerp(float3(1.0, 0.90, 0.92), float3(1.0, 1.0, 1.0), i.more.x);
                #endif
                shape = _AirBox.w > 0.5 ? t.a : body;
                paint = _AirBox.w > 0.5 ? t.rgb * tint : plain;
            #elif defined(AIR_FIREFLY)
                shape = saturate(1.0 - d2);
                shape = shape * shape * (0.10 * exp(-d2 * 3.0) + 0.35 * exp(-d2 * 26.0) + 3.2 * exp(-d2 * 190.0));
                paint = lerp(paint, float3(1.6, 1.5, 1.3), exp(-d2 * 260.0)); // nearly white at the heart
            #elif defined(AIR_POWDER)
                if (i.more.x < 0.5) shape = exp(-d2 * 5.0) * saturate((1.0 - d2) * 3.0);
                else
                {
                    float n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * float2(0.10, 0.05) + i.more.yz, 1).r * 0.6 + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * float2(0.21, 0.13) - i.more.zy, 1).g * 0.4;
                    float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                    float gap = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams) - LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    shape = saturate(1.0 - d2);
                    shape *= shape * smoothstep(0.36, 0.72, n) * saturate(gap * 1.6);
                }
            #elif defined(AIR_BREEZE)
                shape = 1.0 - q.x * q.x;
                shape *= shape; // soft, or it is a wire
            #elif defined(AIR_STRAY)
                float4 t = SAMPLE_TEXTURE2D(_AirTex, sampler_LinearClamp, (q * 0.96 * 0.25 + 0.25) + i.tile);
                shape = t.a;
                paint = t.rgb * lerp(float3(0.90, 0.84, 0.80), float3(1.08, 1.05, 1.0), i.more.x);
            #elif defined(AIR_SHAFT)
                float dust = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(q.x * 0.05 + i.more.y, i.more.x * i.more.z * 0.030 - i.more.w), 1).g;
                float gap = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS)), _ZBufferParams) - LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                shape = 1.0 - q.x * q.x;
                shape *= shape * smoothstep(0.0, 0.10, i.more.x) * smoothstep(1.0, 0.45, i.more.x) * (0.55 + 0.90 * dust) * saturate(gap * 0.9);
            #endif

                return float4(i.color.rgb * paint, i.color.a) * shape;
            }
            ENDHLSL
        }
    }
}
