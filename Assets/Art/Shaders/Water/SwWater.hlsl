#ifndef SW_WATER_INCLUDED
#define SW_WATER_INCLUDED
// Shared by sea, lake, river, pool and spring: colour by depth, refraction, reflection, sun glitter, foam,
// ripples from the simulation and the view from below. Passes need the pragmas listed in SwLighting.hlsl.
#include "Assets/Art/Shaders/SwLighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

TEXTURE2D(_SwWaterNormalA); // rg normal, b height
TEXTURE2D(_SwWaterNormalB);
TEXTURE2D(_SwFoamTex);      // r lace, g bubbles, b streaks along v
TEXTURE2D(_SwFbmTex);       // four soft cloudy noises
TEXTURE2D(_SwRippleTex);    // rg slope, b height, a foam: the simulation around the player
float4 _SwRippleArea;       // xy centre, z size in metres, w 1 when it runs
float4 _SwRings[8];         // splashes far from the player: xy centre, z age in seconds, w strength
float4 _SwWaterQ;           // x reflect what is on screen (0 or 1), y waves in use, z rings in use, w lamps on water (0 or 1)

struct SwWaterLook
{
    half3 shallow, mid, deep; // colour of the water as it gets deeper
    float3 soak;              // light lost per metre, red first
    float murk;               // how fast the bottom disappears
    float bend;               // refraction
    half mirror;              // reflection when looking straight down, 0.02 is real water
    half march;               // 1 mirrors the screen, 0 only the sky
    half island;              // 1 mirrors the island's height map where the screen has no answer
    half dapple;              // moving light on the bed. The ground shader draws it for sea and lake, so only river and spring ask for it
};

struct SwWaterSpot
{
    float3 posWS;
    float4 positionCS;        // as the fragment shader receives it
    float2 slope;             // rise per metre of every wave and ripple together
    float2 broad;             // the same without fine ripples: reflections follow this one
    float bed;                // metres of water down to the ground right here
    half lace;                // SwLace() for this spot
    half foam;                // 0 none .. 1 white
    half edge;                // metres of depth in which water foams against things that stand in it
    half froth;               // how white that foam gets: 1 in surf and current, still water has only a few specks
    half rough;               // 0 mirror .. 1 whipped by the wind
    half thin;                // sunlight shining through a crest
    half lens;                // metres a small ring stands up here: its crest gathers light below it, its trough spreads it
    half shadow;              // sun and cloud shadow
    half cast;                // sun shadow alone, what boats and trees throw onto the surface
};

// ------------------------------------------------------------------ ripples
float2 SwSlopeOf(float2 rg) { return 1.0 - rg * 2.0; }

// Two layers of small waves that slide over each other. size = metres per repeat.
float2 SwChop(float2 xz, float size, float2 drift)
{
    float2 a = SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalA, sampler_TrilinearRepeat, (xz + drift) / size).rg);
    float2 b = SwSlopeOf(SAMPLE_TEXTURE2D(_SwWaterNormalB, sampler_TrilinearRepeat, (xz.yx - drift.yx * 0.77) / (size * 1.38) + 0.37).rg);
    return (a + b.yx) * 0.5;
}

// Rings of the simulation around the player: slope xy, height, foam.
float4 SwRipples(float2 xz)
{
    float2 q = (xz - _SwRippleArea.xy) / max(_SwRippleArea.z, 1.0);
    float2 e = abs(q) * 2.0;
    float inside = saturate((0.98 - max(e.x, e.y)) * 9.0) * _SwRippleArea.w;
    return SAMPLE_TEXTURE2D_LOD(_SwRippleTex, sampler_LinearClamp, q + 0.5, 0) * inside;
}

// Splashes outside the simulation, such as a stone skipping far across the lake.
float3 SwFarRings(float2 xz)
{
    float3 o = 0;
    int n = (int)_SwWaterQ.z;
    UNITY_LOOP for (int i = 0; i < n; i++)
    {
        float2 d = xz - _SwRings[i].xy;
        float r = length(d), age = _SwRings[i].z;
        float x = r - age * 1.35;
        float env = exp(-x * x * 2.6) * exp(-age * 0.85) * _SwRings[i].w * saturate(r * 6.0);
        o.xy += d / max(r, 0.01) * (cos(x * 8.0) * env * 0.42);
        o.z += env * saturate(1.0 - age * 0.9) * exp(-r * 1.4);
    }
    return o;
}

// ------------------------------------------------------------------ foam
// The pattern foam is cut from, 0..1. Call it outside any branch.
half SwLace(float2 uv)
{
    half3 f = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, uv).rgb;
    half2 g = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, uv.yx * 0.43 + 0.29).rg;
    return f.r * 0.62 + g.r * 0.38 + (f.g - 0.35) * 0.22;
}

// The same with small bubbles in it where the eye comes close. Without them it looks cut out of paper there.
half SwLace(float2 uv, float dist)
{
    half2 fine = SAMPLE_TEXTURE2D(_SwFoamTex, sampler_TrilinearRepeat, uv * 5.7 + 0.13).rg;
    return SwLace(uv) + (fine.r * 0.55 + fine.g * 0.45 - 0.46) * 0.75 * saturate(1.5 - dist / 7.0);
}

// Foam that fills up from thin lace to solid white as the amount grows.
half SwFoam(half lace, half amount)
{
    half cut = 1.02 - amount * 1.05;
    return smoothstep(cut, cut + 0.30, lace) * saturate(amount * 6.0);
}

// ------------------------------------------------------------------ light
struct SwSunlight { half3 dir; half3 colour; half3 inside; half3 white; };

SwSunlight SwWaterLight(half shadow)
{
    SwSunlight s;
    Light m = GetMainLight();
    s.dir = m.direction;
    s.colour = m.color * shadow;
    half up = saturate(m.direction.y * 1.5 + 0.12);
    half3 sky = SwAmbient(float3(0, 1, 0));
    s.inside = s.colour * (0.62 * up) + sky * 0.80;    // what the water's own colour glows with
    s.white = s.colour * (0.70 * up + 0.10) + sky;     // foam and spray
    return s;
}

half SwWaterShadow(float3 posWS) { return SwSunShadow(posWS) * SwCloudShadow(posWS); }
half SwWaterShadow(float3 posWS, out half cast) { cast = SwSunShadow(posWS); return cast * SwCloudShadow(posWS); }

// Shadows lie on the bed where water is shallow and on its surface where it is deep. SwTerrain.shader has the same line.
half SwShadowDepth(float depth) { return saturate(depth * 1.1 - 0.10); }

// How wide one pixel is on something this far away.
float SwPixelSize(float dist) { return dist * 2.0 / max(abs(UNITY_MATRIX_P._m11) * _ScaledScreenParams.y, 1.0); }

// Lines of light that waves draw on the bed.
half SwDapple(float3 bed, float level, float dist)
{
    float depth = max(level - bed.y, 0.0), lod = log2(max(SwPixelSize(dist) * 120.0, 1.0));
    float2 uv = bed.xz * 0.23;
    half a = SAMPLE_TEXTURE2D_LOD(_SwCausticsTex, sampler_TrilinearRepeat, uv + _SwTime.x * float2(0.034, 0.026), lod).r;
    half b = SAMPLE_TEXTURE2D_LOD(_SwCausticsTex, sampler_TrilinearRepeat, uv * 0.81 - _SwTime.x * float2(0.029, 0.037), lod).g;
    return min(a, b) * 3.0 * saturate(depth * 3.0) * exp(-depth * 0.35) * _SwSunDir.w * (1.0 - 0.75 * _SwWeather.y); // rain breaks the lenses up
}

// Little flashes where a facet happens to face the sun. Cells keep a steady size on screen, so far water sparkles too.
half SwSparks(float2 xz, float dist, float graze, float aligned)
{
    float lod = log2(max(SwPixelSize(dist) * max(13.0, 4.6 / max(graze, 0.03)), 0.03));
    float base = floor(lod), blend = lod - base;
    half s = 0;
    UNITY_UNROLL for (int i = 0; i < 2; i++)
    {
        float2 q = xz / exp2(base + i) + _SwTime.x * float2(0.13, 0.08);
        float3 h = SwHash3(floor(q) + i * 19.0);
        float2 d = sqrt(abs(frac(q) - (0.30 + 0.4 * h.xy)));       // roots turn a dot into a star with four points
        float blink = saturate(sin(_SwTime.x * (1.8 + 3.2 * h.z) + h.x * 43.0)), star = saturate(1.0 - (d.x + d.y) * lerp(1.75, 1.25, h.z));
        s += (i == 0 ? 1.0 - blend : blend) * star * star * 3.2 * step(h.y * 0.97 + 0.03, aligned) * blink * blink * blink;
    }
    return s;
}

half3 SwSunOnWater(float3 posWS, float3 V, float3 N, half rough, SwSunlight light, float dist)
{
    float3 H = SafeNormalize(light.dir + V);
    UNITY_BRANCH if (dot(N, H) < 0.80) return 0; // facets lean ten degrees at most: nothing here can mirror the sun
    // close by every facet shows its own small sun, far away they melt into one road of light
    float pixel = SwPixelSize(dist) / max(abs(V.y), 0.04), melt = saturate(pixel * 6.0 - 0.02);
    half2 facet = SwSlopeOf(SAMPLE_TEXTURE2D_LOD(_SwWaterNormalA, sampler_TrilinearRepeat, posWS.xz * 1.35 + _SwTime.x * float2(0.13, 0.09), log2(max(pixel * 700.0, 1.0))).rg);
    N = normalize(N - float3(facet.x, 0.0, facet.y) * (0.05 + 0.13 * rough));
    float miss = 1.0 - saturate(dot(N, H));
    float wide = lerp(0.00045 + 0.0030 * rough, 0.0008 + 0.0120 * rough, melt);
    half road = exp(-miss / wide) * lerp(lerp(5.0, 4.2, rough), lerp(4.6, 0.75, saturate(rough * 1.6)), melt);
    half sparks = SwSparks(posWS.xz, dist, abs(V.y), exp(-miss / (0.012 * rough + 0.0030)) * 0.62) * lerp(5.0, 9.0, rough);
    half seen = 0.10 + 0.90 * pow(1.0 - saturate(dot(H, V)), 4.0);
    return light.colour * ((road + sparks) * seen * saturate(light.dir.y * 8.0));
}

#if defined(_ADDITIONAL_LIGHTS)
// Lanterns and the lighthouse beam on the water.
half3 SwLampsOnWater(float3 posWS, float3 V, float3 N, half3 body, half rough, float2 screenUV)
{
    half3 c = 0;
    float tight = 1.0 / lerp(0.0011, 0.0080, saturate(rough * 2.0));
    InputData inputData = (InputData)0;
    inputData.positionWS = posWS;
    inputData.normalizedScreenSpaceUV = screenUV;
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light l = GetAdditionalLight(lightIndex, posWS, half4(1, 1, 1, 1), false);
        float3 H = SafeNormalize(l.direction + V);
        half glint = exp(-(1.0 - saturate(dot(N, H))) * tight) * 2.0;
        c += l.color * (SwSoft(l.distanceAttenuation) * l.shadowAttenuation) * (body * (0.35 * saturate(l.direction.y + 0.25)) + glint);
    LIGHT_LOOP_END
    return c;
}
#endif

// ------------------------------------------------------------------ reflection
float2 SwScreenUV(float4 cs) { return float2(cs.x, cs.y * _ProjectionParams.x) / cs.w * 0.5 + 0.5; }
float SwEyeAt(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }
half3 SwSceneAt(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_LinearClamp, UnityStereoTransformScreenSpaceTex(uv), 0).rgb; }
half3 SwMirrored(float2 uv) { return min(SwSceneAt(uv), 5.0); } // the sun and lamps have their own glitter
half SwScreenEdge(float2 uv) { float2 e = min(uv, 1.0 - uv); return saturate(e.x * 14.0) * saturate(e.y * 9.0); }

// Where between t0 and t1 the ray meets what the picture shows (x), and how far behind it the ray is there (y): about 0 on a surface, metres when it only
// slips past behind an edge.
float2 SwTouch(float2 from, float2 way, float ia, float ib, float t0, float t1)
{
    UNITY_LOOP for (int k = 0; k < 5; k++)
    {
        float m = (t0 + t1) * 0.5;
        if (1.0 / lerp(ia, ib, m) > SwEyeAt(from + way * m)) t1 = m; else t0 = m;
    }
    return float2(t1, 1.0 / lerp(ia, ib, t1) - SwEyeAt(from + way * t1));
}
// It went past behind something that hangs in the air: a dolphin, a boom, a rope. Taking that for a hit tears the mirror image to shreds. What is far away and
// still seen is thick: a house, a wood, the mountain.
bool SwPast(float gap, float s, float stride) { return gap > 0.3 + s * (0.03 + s * 0.0008) + stride * 0.06; }

// Follows the reflected ray across the picture until it passes behind something. rgb colour, a how sure we are.
half4 SwMirrorScreen(float3 posWS, float3 R)
{
    half4 found = 0;
    float4 a = TransformWorldToHClip(posWS);
    float4 b = TransformWorldToHClip(posWS + R * 1000.0);        // from one end of the island to the other: the mountain, too
    float w = b.w;
    if (w < 0.5) { b = lerp(a, b, saturate((a.w - 0.5) / max(a.w - w, 0.001))); }
    float2 from = SwScreenUV(a), step2 = SwScreenUV(b) - from;
    float2 safe = float2(abs(step2.x) < 1e-5 ? 1e-5 : step2.x, abs(step2.y) < 1e-5 ? 1e-5 : step2.y);
    float2 leave = (step(0.0, safe) - from) / safe;       // where the ray leaves the picture
    float end = saturate(min(leave.x, leave.y));
    float ia = 1.0 / a.w, ib = 1.0 / max(b.w, 0.01);
    float t0 = 0.0, z0 = a.w, t1 = 0.0, s0 = a.w;
    float2 ridge = float2(0.0, -1.0);                     // the last place where the picture jumps from near to far
    float near = a.w * 0.97 - 0.1;
    bool hit = false;
    UNITY_LOOP for (int i = 1; i <= 12; i++)
    {
        float f = i / 12.0;
        t1 = end * f * (0.30 + 0.70 * f);                 // short steps first, so posts in the water count
        float z1 = 1.0 / lerp(ia, ib, t1);
        float s = SwEyeAt(from + step2 * t1);
        // what stands nearer to the eye than this bit of water is in front of it and cannot be mirrored in it
        if (z1 > s && s > near && z0 < s + 0.12 + s * 0.02)                        // was still in front a step ago
        {
            float2 k = SwTouch(from, step2, ia, ib, t0, t1);
            if (!SwPast(k.y, s, z1 - z0)) { hit = true; t1 = k.x; break; }
        }
        if (s > s0 * 1.25 + 2.0 && s0 > near) ridge = float2(t0, t1);
        t0 = t1; z0 = z1; s0 = s;
    }
    if (!hit && ridge.y > 0.0)
    {
        // a step may have jumped over the top of a hill: look for it, or mirrored outlines turn into stairs
        float z = 1.0 / lerp(ia, ib, ridge.x), start = z, last = SwEyeAt(from + step2 * ridge.x);
        UNITY_LOOP for (int j = 0; j < 6; j++)
        {
            float m = (ridge.x + ridge.y) * 0.5, s = SwEyeAt(from + step2 * m);
            z = 1.0 / lerp(ia, ib, m);
            if (z > s && s > near)
            {
                float2 k = SwTouch(from, step2, ia, ib, ridge.x, m);
                hit = !SwPast(k.y, s, z - start); t1 = k.x;
                break;
            }
            if (s > last * 1.25 + 2.0) ridge.y = m; else { ridge.x = m; last = s; }
        }
    }
    if (hit)
    {
        float2 uv = from + step2 * t1;
        found = half4(SwMirrored(uv), SwScreenEdge(uv) * step(near, SwEyeAt(uv)));
    }
    else if (b.w > 0.5)
    {
        // nothing in the way: the sky itself, clouds included, when that part of it is in view
        float4 far = mul(UNITY_MATRIX_VP, float4(R, 0.0));
        if (far.w > 0.01)
        {
            float2 uv = SwScreenUV(far);
            if (all(uv > 0.0) && all(uv < 1.0) && SwEyeAt(uv) > _ProjectionParams.z * 0.98) found = half4(SwMirrored(uv), SwScreenEdge(uv));
        }
    }
    return found;
}

// The island from its own height map, for rays that leave the picture: a few long steps, rough colours.
half4 SwMirrorIsland(float3 posWS, float3 R)
{
    float t = 5.0, before = 0.0, over = 1.0, under = 0.0, low = 1e6, at = 0.0; // over and under: how far the ray runs above and below the ground at both ends
    bool hit = false;
    UNITY_LOOP for (int i = 0; i < 10; i++)
    {
        float3 q = posWS + R * t;
        under = q.y - SwHeight(q.xz);
        if (under < 0.0) { hit = true; break; }
        if (under < low) { low = under; at = t; }
        before = t; over = under;
        t *= 1.58;
    }
    if (!hit)
    {
        // a step may have jumped over the top of a hill: feel around the place where the ground came closest
        UNITY_BRANCH if (low > at * 0.14) return 0;
        float reach = at * 0.29;
        over = low; before = at;
        UNITY_LOOP for (int j = 0; j < 6; j++)
        {
            float m = at + ((j & 1) ? reach : -reach * 0.63);
            float3 q = posWS + R * m;
            under = q.y - SwHeight(q.xz);
            if (under < 0.0) { hit = true; t = m; break; }
            if (under < low) { low = under; at = m; over = under; before = m; }
            if (j & 1) reach *= 0.5;
        }
        if (!hit) return 0;
    }
    UNITY_LOOP for (int k = 0; k < 4; k++)
    {
        float m = lerp(before, t, clamp(over / max(over - under, 1e-4), 0.08, 0.92)); // where a straight slope would cross the ray
        float3 q = posWS + R * m;
        float gap = q.y - SwHeight(q.xz);
        if (gap < 0.0) { t = m; under = gap; } else { before = m; over = gap; }
    }
    float3 p = posWS + R * t;
    float2 uv = SwUv(p.xz);
    if (any(abs(uv - 0.5) > 0.5)) return 0;
    half4 a = SAMPLE_TEXTURE2D_LOD(_SwGroundA, sampler_LinearClamp, uv, 0), b = SAMPLE_TEXTURE2D_LOD(_SwGroundB, sampler_LinearClamp, uv, 0);
    float3 n = SwGroundNormal(p.xz);
    half3 c = lerp(half3(0.15, 0.27, 0.055), half3(0.44, 0.34, 0.10), a.a);
    c = lerp(c, half3(0.055, 0.12, 0.035), a.b * 0.85);
    c = lerp(c, half3(0.25, 0.24, 0.24), smoothstep(0.22, 0.38, 1.0 - n.y));
    c = lerp(c, half3(0.84, 0.90, 0.97), smoothstep(0.34, 0.62, b.b));
    Light m = GetMainLight();
    c *= m.color * saturate(dot(n, m.direction) * 0.85 + 0.12) + SwAmbient(n);
    float3 cam = _WorldSpaceCameraPos;
    return half4(lerp(c, SwFogColor(R), SwFogAmount(p, cam)), 1);
}

half3 SwReflected(float3 posWS, float3 R, SwWaterLook k, half worth)
{
    half3 c = SwSkyColor(R);
    UNITY_BRANCH if (k.march * worth * _SwWaterQ.x > 0.03)
    {
        half4 s = SwMirrorScreen(posWS, R);
        if (k.island > 0.5 && s.a < 0.98)
        {
            half4 m = SwMirrorIsland(posWS, R);
            c = lerp(c, m.rgb, m.a);
        }
        c = lerp(c, s.rgb, s.a * k.march);
    }
    return c;
}

// ------------------------------------------------------------------ all of it
half3 SwWaterBody(SwWaterLook k, float depth)
{
    half3 c = lerp(k.shallow, k.mid, smoothstep(0.7, 4.8, depth));
    return lerp(c, k.deep, smoothstep(3.6, 13.0, depth));
}

// Edges are smoothed but depth is not: beside something that stands in front of the water a pixel may hold that thing's depth.
// Then the neighbours know what lies behind.
float SwBehind(float2 uv, float here)
{
    float d = SwEyeAt(uv);
    UNITY_BRANCH if (d < here - 0.04)
    {
        float2 px = _ScaledScreenParams.zw - 1.0;
        d = max(max(SwEyeAt(uv + float2(px.x, 0.0)), SwEyeAt(uv - float2(px.x, 0.0))), max(SwEyeAt(uv + float2(0.0, px.y)), SwEyeAt(uv - float2(0.0, px.y))));
        if (d < here - 0.04) d = here + 1.5;
    }
    return max(d, here);
}

// Foam gathers around whatever stands in the water. Feels a hand's breadth around for something solid at the surface.
half SwAround(float3 posWS, float reach, float turn)
{
    float s, c;
    sincos(turn, s, c);
    float4 at = mul(UNITY_MATRIX_VP, float4(posWS, 1.0));
    float4 dx = mul(UNITY_MATRIX_VP, float4(reach * c, 0.0, reach * s, 0.0)), dz = mul(UNITY_MATRIX_VP, float4(-reach * s, 0.0, reach * c, 0.0));
    const float2 ways[6] = { float2(1.0, 0.0), float2(0.5, 0.866), float2(-0.5, 0.866), float2(-1.0, 0.0), float2(-0.5, -0.866), float2(0.5, -0.866) };
    half near = 0;
    UNITY_UNROLL for (int i = 0; i < 6; i++)
    {
        float4 q = at + dx * ways[i].x + dz * ways[i].y;
        q.w = max(q.w, 0.05);
        float gap = q.w - SwEyeAt(saturate(SwScreenUV(q)));  // how far something solid stands in front of that spot of water
        near += step(0.0, gap) * saturate(2.2 - gap * 2.6);
    }
    return saturate(near * 0.42);
}

// Water seen from above. a = how much of the picture it covers: a thin film lets the ground through untouched.
// drop returns how deep the water is under this pixel.
half4 SwWaterFromAbove(SwWaterSpot w, SwWaterLook k, out float drop)
{
    float3 toCam = _WorldSpaceCameraPos - w.posWS;
    float dist = max(length(toCam), 0.05);
    float3 V = toCam / dist;
    float2 uv = GetNormalizedScreenSpaceUV(w.positionCS);
    float here = max(dot(w.posWS - _WorldSpaceCameraPos, GetViewForwardDir()), 0.05);
    float3 N = normalize(float3(-w.slope.x, 1.0, -w.slope.y));
    SwSunlight light = SwWaterLight(w.shadow);

    // what stands right behind this pixel
    float stretch = dist / here;
    float path = (SwBehind(uv, here) - here) * stretch;
    drop = path * abs(V.y);

    // bend the view, but never pick up something that stands in front of the water
    float room = saturate(drop * 0.9);                    // a tilted surface shifts the bed by a share of the depth, so in the shallows by little
    float2 off = w.slope * (k.bend * room * saturate(2.5 / here + 0.05));
    off = float2(dot(off, UNITY_MATRIX_V._m00_m02), dot(off, UNITY_MATRIX_V._m20_m22) * -0.6);
    float2 bent = clamp(uv + off, 0.002, 0.998);
    float eye = SwEyeAt(bent);
    if (eye < here + 0.02) { bent = uv; eye = here + path / stretch; }
    // The outline of a leg or a fish is smoothed: a little of the leg, a little of the bright bed far behind it. With the depth of
    // the leg it would shine, so there the bed counts.
    UNITY_BRANCH if ((eye - here) * stretch * abs(V.y) < w.bed - 0.12)
    {
        float2 px = _ScaledScreenParams.zw - 1.0;
        float far = max(max(SwEyeAt(bent + float2(px.x, 0.0)), SwEyeAt(bent - float2(px.x, 0.0))), max(SwEyeAt(bent + float2(0.0, px.y)), SwEyeAt(bent - float2(0.0, px.y))));
        if (far > eye * 1.02 + 0.1) eye = far;
    }
    float path2 = (eye - here) * stretch, drop2 = path2 * abs(V.y);

    // light lost on the way down and back, then the water's own colour. Water bends the view steeply down, so what counts is
    // how deep it is right here, not how far the straight line runs, unless something stands in the way
    float steep = sqrt(1.0 - (1.0 - V.y * V.y) * 0.565);
    float way = min(path2, max(w.bed, 0.0) / steep);
    float depth = min(drop2, max(w.bed, 0.0)) + min(way, 7.0) * 0.16;
    // The colour comes from all the water below, also below a fish or a leg. By the depth of the fish it would be a turquoise patch in the deep blue sea.
    float bed = max(w.bed, 0.0);
    float column = lerp(depth, bed + min(way, 7.0) * 0.16, smoothstep(0.25, 0.70, 1.0 - drop2 / max(bed, 0.05)));
    half3 body = SwWaterBody(k, column) * light.inside;
    half3 c = SwSceneAt(bent);
    UNITY_BRANCH if (k.dapple > 0.0) c *= 1.0 + SwDapple(w.posWS - V * path2, w.posWS.y, dist) * k.dapple * w.shadow;
    c *= exp(-k.soak * way);
    c = lerp(body, c, exp(-k.murk * depth));
    half lens = w.lens * 80.0;
    c *= 1.0 + lens / (1.0 + abs(lens)) * lerp(0.16, 0.38, _SwSunDir.w * w.shadow) * saturate(drop * 9.0);
    c *= 1.0 - 0.46 * (1.0 - w.cast) * SwShadowDepth(drop) * _SwSunDir.w; // the ground shader leaves out by the same measure what it would draw down there
    c += k.shallow * light.colour * (w.thin * (0.30 + 1.1 * pow(saturate(dot(-V, light.dir)), 3.0)));

    // reflection
    float3 Nr = normalize(float3(-w.broad.x, 1.0, -w.broad.y));
    float3 R = reflect(-V, Nr);
    R.y = abs(R.y) + 0.015 + w.rough * 0.10 * (1.0 - saturate(R.y));
    R = normalize(R);
    half ndv = saturate(dot(N, V));
    half facing = max(ndv, w.rough * 0.16);               // rough water turns its faces toward you
    half fresnel = k.mirror + (1.0 - k.mirror) * pow(1.0 - facing, 5.0);
    half solid = saturate(drop * 14.0);                   // nothing mirrors in a film thinner than a few millimetres
    c = lerp(c, SwReflected(w.posWS, R, k, fresnel * solid), fresnel * solid);
    c += SwSunOnWater(w.posWS, V, N, w.rough, light, dist) * solid;
#if defined(_ADDITIONAL_LIGHTS)
    if (_SwWaterQ.w > 0.01) c += SwLampsOnWater(w.posWS, V, N, body, w.rough, uv) * _SwWaterQ.w;
#endif

    // foam: what the caller asks for, plus a soft line where water touches land, posts and bodies
    half touch = saturate(1.0 - drop / max(w.edge, 0.001)) * step(0.001, w.edge);
    UNITY_BRANCH if (dist < 42.0) touch = max(touch, SwAround(w.posWS, w.edge * (1.1 + 2.6 * w.lace), w.lace * 2.0 + _SwTime.x * 0.4) * saturate(3.0 - dist / 14.0));
    half amount = saturate(max(w.foam, touch * w.froth * (0.70 + 0.18 * sin(_SwTime.x * 1.1 + dot(w.posWS.xz, float2(0.7, 0.9))))));
    half lace = SwFoam(w.lace, amount);
    half3 white = half3(0.90, 0.96, 0.96) * light.white * (0.80 + 0.26 * saturate(w.lace * 1.3)); // not one flat white
    c = lerp(c, white, lace * 0.92);
    c += white * (amount * 0.10 * (1.0 - lace));          // milky water between the strands
    return half4(c, max(saturate(drop * 12.0), lace * 0.92));
}

// The underside: a bright round window to the sky, dark mirror around it.
half3 SwWaterFromBelow(SwWaterSpot w, SwWaterLook k)
{
    float3 V = normalize(_WorldSpaceCameraPos - w.posWS);
    float3 N = -normalize(float3(-w.slope.x, 1.0, -w.slope.y));
    float2 uv = GetNormalizedScreenSpaceUV(w.positionCS);
    SwSunlight light = SwWaterLight(w.shadow);
    float ndv = saturate(dot(N, V));
    float leave = 1.0 - 1.77 * (1.0 - ndv * ndv);         // below zero light cannot get out
    half window = smoothstep(-0.05, 0.42, leave);
    float2 off = float2(dot(w.slope, UNITY_MATRIX_V._m00_m02), dot(w.slope, UNITY_MATRIX_V._m20_m22)) * 0.10;
    half3 above = SwSceneAt(clamp(uv + off, 0.002, 0.998)) * half3(0.78, 0.98, 0.96);
    half3 under = lerp(k.mid, k.shallow, saturate(0.35 + dot(w.slope, float2(2.0, 1.4)))) * light.inside * 0.62;
    half3 c = lerp(under, above, window);
    float3 up = normalize(float3(-V.x * 1.33 - w.slope.x, max(sqrt(max(leave, 0.0)), 0.02), -V.z * 1.33 - w.slope.y));
    c += light.colour * (pow(saturate(dot(up, light.dir)), 180.0) * 7.0 + pow(saturate(dot(up, light.dir)), 14.0) * 0.35) * window;
    half lace = SwFoam(w.lace, w.foam);
    return lerp(c, light.white * half3(0.62, 0.80, 0.80), lace * 0.7);
}
#endif
