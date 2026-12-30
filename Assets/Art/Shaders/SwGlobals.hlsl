#ifndef SW_GLOBALS_INCLUDED
#define SW_GLOBALS_INCLUDED
// Values every Stillwind shader shares. No pipeline includes here, so compute shaders can use it too.
// Set each frame by WorldGlobals.cs (time, wind, landmarks) and SkySystem.cs (sun, sky, fog, weather).

float4 _SwTime;     // x seconds, y seconds stretched by wind strength, z frame time, w daylight 0..1
float4 _SwWind;     // xy direction on the ground plane, z strength (0.2 asleep, 1 awake), w how many plants are being shaken right now
float4 _SwScroll;   // x metres the gusts have travelled, zw cloud drift in metres
float4 _SwIsland;   // xy lowest corner of the island square, z 1/size, w lake level
float4 _SwWeather;  // x wetness, y rain, z fresh snow, w cloud cover
float4 _SwWake[6];  // awake zones: xy centre, z radius, w amount
float4 _SwBloom;    // wave of opening flowers: xy centre, z radius, w strength
float4 _SwPlayer;   // xyz feet of the player, w 1 while somebody plays
float4 _SwShake[8]; // shaken plants: xz where, y how far around, w seconds since the shake (below 0 = unused)
float4 _SwTrampleArea; // xy centre, z size in metres, w 1/size
float4 _SwDetail;   // x picture quality the player picked: 0 light, 1 balanced, 2 beautiful

float4 _SwSkyTop, _SwSkyMid, _SwSkyLow; // rgb
float4 _SwGlow;     // rgb halo around the sun, a strength
float4 _SwSunDir;   // direction to the sun or moon that lights the scene, w 1 day / 0 night
float4 _SwAmbTop, _SwAmbMid, _SwAmbLow; // light from the sky, the horizon and the ground
float4 _SwFog;      // x density, y falloff with height, z start distance, w most it can hide

TEXTURE2D(_SwHeightTex);    // 1025 x 1025, 0..1 -> _SwHeightRange
TEXTURE2D(_SwNormalTex);    // world normal, xz in rg
TEXTURE2D(_SwGroundA);      // dirt, cobble, forest floor, dryness
TEXTURE2D(_SwGroundB);      // sand, pebble, snow, moss
TEXTURE2D(_SwGrassMap);     // density, height, kind / 8, flowers
TEXTURE2D(_SwExtra);        // coast distance, walkable, lake distance, path nearness
TEXTURE2D(_SwNoise);        // four soft noises, tiling
TEXTURE2D(_SwGustTex);      // long soft bands, tiling
TEXTURE2D(_SwCausticsTex);
TEXTURE2D(_SwTrampleTex);   // rg push direction, b flattened, a footprint depth
float4 _SwHeightRange;      // x lowest y, y range

#define SW_PI 3.14159265

float SwHash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
float2 SwHash2(float2 p) { float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
float3 SwHash3(float2 p) { float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yxz + 33.33); return frac((q.xxy + q.yzz) * q.zyx); }
float SwRemap(float x, float a, float b) { return saturate((x - a) / (b - a)); }

float2 SwUv(float2 xz) { return (xz - _SwIsland.xy) * _SwIsland.z; }

float SwHeight(float2 xz)
{
    float2 uv = (SwUv(xz) * 1024.0 + 0.5) / 1025.0;
    return SAMPLE_TEXTURE2D_LOD(_SwHeightTex, sampler_LinearClamp, uv, 0).r * _SwHeightRange.y + _SwHeightRange.x;
}

float3 SwGroundNormal(float2 xz)
{
    float2 n = SAMPLE_TEXTURE2D_LOD(_SwNormalTex, sampler_LinearClamp, SwUv(xz), 0).rg * 2.0 - 1.0;
    return float3(n.x, sqrt(saturate(1.0 - dot(n, n))), n.y);
}

// How hard the wind blows here and now: 0.05 (asleep, still) .. about 1.5 (gust front passing).
float SwGust(float2 xz)
{
    float2 d = _SwWind.xy;
    float2 q = float2(dot(xz, float2(-d.y, d.x)), dot(xz, d) - _SwScroll.x);
    float a = SAMPLE_TEXTURE2D_LOD(_SwGustTex, sampler_LinearRepeat, q * float2(0.0048, 0.0105), 0).r;
    float b = SAMPLE_TEXTURE2D_LOD(_SwGustTex, sampler_LinearRepeat, q * float2(0.0164, 0.0323) + 0.37, 0).r;
    return _SwWind.z * (0.30 + 1.15 * (a * 0.72 + b * 0.28));
}

// Offset for something that sways: weight 0 at the root, 1 at the free end, size in metres.
// g: the gust at that spot, for shaders that need it anyway.
float3 SwSway(float3 posWS, float weight, float size, float phase, float g)
{
    float t = _SwTime.x;
    float slow = sin(t * 1.3 + phase * 6.28 + dot(posWS.xz, float2(0.13, 0.17)));
    float quick = sin(t * 3.7 + phase * 17.0 + dot(posWS.xz, float2(0.71, 0.53)));
    float push = g * (0.62 + 0.28 * slow) + g * 0.10 * quick;
    float3 o = float3(_SwWind.x, 0, _SwWind.y) * push + float3(-_SwWind.y, 0, _SwWind.x) * g * 0.16 * quick;
    o.y = -0.35 * push * push * weight;
    return o * weight * size;
}
float3 SwSway(float3 posWS, float weight, float size, float phase) { return SwSway(posWS, weight, size, phase, SwGust(posWS.xz)); }

// 0 where the island still sleeps, 1 where a landmark has woken it.
float SwLife(float2 xz)
{
    float a = 0;
    UNITY_UNROLL for (int i = 0; i < 6; i++)
        a = max(a, _SwWake[i].w * (1.0 - smoothstep(_SwWake[i].z * 0.72, _SwWake[i].z + 0.01, distance(xz, _SwWake[i].xy))));
    return a;
}

// Rustle from a shaken tree or bush, 0..1.
float SwShaken(float3 posWS)
{
    float s = 0;
    UNITY_BRANCH if (_SwWind.w < 0.5) return s; // most of the time nothing is
    UNITY_UNROLL for (int i = 0; i < 8; i++)
    {
        float age = _SwShake[i].w;
        float near = saturate(1.0 - distance(posWS.xz, _SwShake[i].xz) / max(_SwShake[i].y, 0.5));
        s += step(0, age) * near * exp(-max(age, 0) * 2.2) * sin(max(age, 0) * 26.0);
    }
    return s;
}

// Grass near the player remembers who walked through it.
float4 SwTrample(float2 xz)
{
    float2 q = abs(xz - _SwTrampleArea.xy) * _SwTrampleArea.w * 2.0;
    float inside = saturate((0.96 - max(q.x, q.y)) * 12.0);
    float4 t = SAMPLE_TEXTURE2D_LOD(_SwTrampleTex, sampler_LinearRepeat, xz * _SwTrampleArea.w, 0);
    return t * inside;
}

// Shadows of the clouds on the ground: the same noise the clouds over the island grow from. 1 in the sun.
half SwCloudShadow(float3 posWS)
{
    float2 q = posWS.xz + _SwSunDir.xz / max(_SwSunDir.y, 0.25) * (260.0 - posWS.y) - _SwScroll.zw;
    float n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * 0.0016, 0).r * 0.72
            + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * 0.0061, 0).g * 0.28;
    float cover = _SwWeather.w;
    float shade = max(smoothstep(0.78 - cover * 0.55, 0.98 - cover * 0.48, n), 0.62 * smoothstep(0.74, 0.92, cover)); // a rain sky has no gaps for the sun
    return 1.0 - shade * 0.72 * saturate(_SwSunDir.w + 0.3);
}

float3 SwSkyColor(float3 dir)
{
    float h = dir.y;
    float3 c = lerp(_SwSkyLow.rgb, _SwSkyMid.rgb, smoothstep(-0.02, 0.24, h));
    c = lerp(c, _SwSkyTop.rgb, smoothstep(0.10, 0.85, h));
    float s = saturate(dot(dir, _SwSunDir.xyz));
    float s2 = s * s, s8 = s2 * s2; s8 *= s8;
    return c + _SwGlow.rgb * _SwGlow.a * (s8 * 0.32 + pow(s, 60.0) * 0.45) * (1.0 - 0.55 * saturate(h));
}

float3 SwAmbient(float3 n)
{
    return n.y > 0 ? lerp(_SwAmbMid.rgb, _SwAmbTop.rgb, n.y) : lerp(_SwAmbMid.rgb, _SwAmbLow.rgb, -n.y);
}

// How much air lies between the camera and a point, 0..1.
float SwFogAmount(float3 posWS, float3 camWS)
{
    float3 v = posWS - camWS;
    float dist = length(v);
    float dy = v.y * _SwFog.y;
    float column = abs(dy) > 1e-3 ? (1.0 - exp(-dy)) / dy : 1.0;
    float od = _SwFog.x * max(dist - _SwFog.z, 0.0) * exp(-max(camWS.y, 0.0) * _SwFog.y) * column;
    return min(1.0 - exp(-od), _SwFog.w);
}

float3 SwFogColor(float3 dir) { return SwSkyColor(normalize(float3(dir.x, 0.03 + max(dir.y, 0.0) * 0.5, dir.z))); }

// Colours of living and sleeping grass, shared by the ground and the blades so they melt together.
void SwGrassTint(float2 xz, float height, float dry, float forest, float life, out float3 root, out float3 tip)
{
    float n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, xz * 0.0085, 0).r;
    float m = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, xz * 0.043, 0).g;
    float3 cool = float3(0.105, 0.245, 0.055), warm = float3(0.235, 0.330, 0.050);
    float3 green = lerp(cool, warm, saturate(n * 1.25 - 0.10 + (m - 0.5) * 0.45));
    float3 gold = lerp(float3(0.43, 0.33, 0.085), float3(0.56, 0.40, 0.11), m);
    gold = lerp(gold, float3(0.300, 0.300, 0.105), 0.8 * smoothstep(44.0, 66.0, height)); // up on the mountain it is thin and pale
    float3 wood = float3(0.085, 0.175, 0.042);
    green = lerp(green, wood, forest * 0.65);
    float3 c = lerp(green, gold, saturate(dry * 0.85));
    float3 asleep = lerp(dot(c, float3(0.35, 0.5, 0.15)).xxx * float3(1.10, 1.06, 0.80), c, 0.55);
    c = lerp(asleep, c * float3(1.04, 1.08, 1.0), life);
    root = c * 0.62;
    tip = c * lerp(1.45, 1.75, m) + float3(0.02, 0.025, 0.0);
}
void SwGrassTint(float2 xz, float dry, float forest, float life, out float3 root, out float3 tip) { SwGrassTint(xz, SwHeight(xz), dry, forest, life, root, tip); }

// Rings of rain: every square holds one drop with its own clock. xy slope, z the little white crown when it lands.
float3 SwRainRings(float2 xz, float rain, float dist)
{
    float3 s = 0;
    float near = saturate(1.6 - dist / 22.0);
    UNITY_BRANCH if (rain * near > 0.01)
    {
        UNITY_UNROLL for (int l = 0; l < 2; l++)
        {
            float2 q = xz * (1.45 + 0.9 * l) + 7.3 * l;
            float2 cell = floor(q);
            float3 h = SwHash3(cell + 41.0 * l);
            float clock = _SwTime.x * (0.8 + 0.5 * h.z) + h.x * 9.0;
            float age = frac(clock);
            float3 r = SwHash3(cell + floor(clock) * 1.7 + 11.0);
            float2 d = frac(q) - (0.32 + 0.36 * r.xy);
            float len = length(d), x = (len - age * 0.30) * 26.0, falls = step(r.z, rain * 1.1);
            s.xy += d / max(len, 0.001) * (sin(x) * exp(-x * x * 0.14) * (1.0 - age) * (1.0 - age) * falls);
            s.z += saturate(1.0 - len / 0.055) * saturate(1.0 - age * 7.0) * falls;
        }
        s *= float3(0.95, 0.95, 0.9) * near;
    }
    return s;
}

// Fresh snow. Darker than one would think: the sun does the rest, and drifts and prints stay visible.
// The eye narrows in front of a snow field under a high sun; without this it would be a white hole at noon.
half SwSnowShade() { return lerp(1.0, 0.66, saturate(_SwSunDir.w) * smoothstep(0.30, 0.80, _SwSunDir.y)); }
#define SW_SNOW (half3(0.64, 0.71, 0.83) * SwSnowShade())

#endif
