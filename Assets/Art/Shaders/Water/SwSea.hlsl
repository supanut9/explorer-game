#ifndef SW_SEA_INCLUDED
#define SW_SEA_INCLUDED
// The shape of the sea. SeaWaves.cs holds every number and does the same sums for boats, buoys and swimmers:
// change both together. Needs SwGlobals.hlsl.

#define SW_WAVES 5
float4 _SwWaveA[SW_WAVES]; // xy direction * wave number, z phase, w height
float4 _SwWaveB[SW_WAVES]; // xy direction * sideways push, z wave number, w length
float4 _SwShore;           // x breakers that have started so far, y how they crowd near land, z their height, w how high they run up the sand
float4 _SwShoreTime;       // x seconds between breakers, y liveliness 0..1, z whitecaps 0..1, w unused
float4 _SwBay;             // sheltered harbour: xy centre, zw 1 / radius

float SwOpenSea(float2 xz) { float2 q = (xz - _SwBay.xy) * _SwBay.zw; return lerp(0.20, 1.0, smoothstep(0.70, 1.30, length(q))); }

// Metres from the coast, positive out at sea. Baked, it ends at 48.
float SwOffshore(float2 xz) { return 48.0 - SAMPLE_TEXTURE2D_LOD(_SwExtra, sampler_LinearClamp, SwUv(xz), 0).r * 96.0; }

// Direction in which the coast distance grows, times its steepness. The map has steps of 0.4 m: only a wide look gives a steady direction.
float2 SwOffshoreSlope(float2 xz)
{
    const float2 e = float2(9.0, 0.0);
    return float2(SwOffshore(xz + e.xy) - SwOffshore(xz - e.xy), SwOffshore(xz + e.yx) - SwOffshore(xz - e.yx)) / 18.0;
}

// Breakers do not arrive in one straight line. Plain sines, so C# gets the same answer.
float SwShoreShift(float2 xz) { return 0.34 * sin(xz.x * 0.043 + xz.y * 0.031) + 0.21 * sin(xz.x * -0.029 + xz.y * 0.071 + 1.7) + 0.10 * sin(xz.x * 0.151 + xz.y * 0.117 + 4.1); }

// One breaker: a steep face toward the land, a long back. f is 0 at the crest and grows behind it.
float SwBreaker(float f)
{
    float back = saturate(1.0 - f * 1.55), face = saturate((f - 0.80) * 5.0);
    return max(back * back, face * face * (3.0 - 2.0 * face));
}

float SwShoreSize(float n) { return 0.66 + 0.34 * frac(n * 0.6180340); } // every wave is a little different

// How high the water has run up the sand, 0..1 of its reach. f as above, measured at the waterline.
float SwRunUp(float f)
{
    float up = 1.0 - saturate(f / 0.34), down = saturate((f - 0.34) / 0.66);
    return f < 0.34 ? 1.0 - up * up : 1.0 - down * down;
}

struct SwShoreState
{
    float height;   // metres the breakers and the swash lift the water here
    float high;     // crest height of the breaker alone
    float f;        // where in its life the wave at this spot is, 0 crest .. 1 next crest
    float n;        // which wave
    float s;        // metres offshore
    float strong;   // height of this breaker 0..1
    float f0, n0;   // the same as f and n, at the waterline
    float open;     // 0.2 in the harbour, 1 outside
};

SwShoreState SwShoreAt(float2 xz, float ground)
{
    SwShoreState o;
    o.s = SwOffshore(xz);
    o.open = SwOpenSea(xz);
    float shift = SwShoreShift(xz) + _SwShore.x;
    float u = shift + _SwShore.y * sqrt(max(o.s, 0.0) + 4.0);
    o.n = floor(u); o.f = u - o.n;
    float u0 = shift + _SwShore.y * 2.0;
    o.n0 = floor(u0); o.f0 = u0 - o.n0;
    float grow = smoothstep(44.0, 9.0, o.s), tired = lerp(0.40, 1.0, smoothstep(0.0, 8.0, o.s)) * smoothstep(-4.0, 0.0, o.s);
    o.strong = grow * SwShoreSize(o.n) * o.open;
    float high = _SwShore.z * grow * tired * SwShoreSize(o.n) * o.open;
    high = min(high, max(-ground, 0.0) * 0.5 + 0.05);
    float wash = _SwShore.w * SwShoreSize(o.n0) * o.open * SwRunUp(o.f0) * (1.0 - smoothstep(0.0, 9.0, o.s));
    o.high = high;
    o.height = high * SwBreaker(o.f) + wash;
    return o;
}

// How wet the sand still is, 1 just uncovered .. 0 dry, from the last two waves that reached this height.
float SwWetSand(SwShoreState o, float ground)
{
    float reach = _SwShore.w * o.open, wet = 0.0;
    UNITY_UNROLL for (int i = 0; i < 2; i++)
    {
        float r = ground / max(reach * SwShoreSize(o.n0 - i), 0.001);
        float dry = 0.34 + 0.66 * sqrt(saturate(1.0 - r));       // moment the water slid off this spot
        float age = (o.f0 + i - dry) * _SwShoreTime.x;
        if (r < 1.0 && age > 0.0) wet = max(wet, exp(-age * 0.36));
    }
    return wet;
}

// Long waves that roll everywhere. at = resting position, cell = metres between the vertices there:
// a wave the mesh is too coarse for stays flat and only shows in the light.
float3 SwSwell(float2 at, float size, float cell)
{
    float3 o = 0;
    UNITY_UNROLL for (int i = 0; i < SW_WAVES; i++)
    {
        float s, c;
        sincos(dot(_SwWaveA[i].xy, at) - _SwWaveA[i].z, s, c);
        o += float3(_SwWaveB[i].x * c, _SwWaveA[i].w * s, _SwWaveB[i].y * c) * (size * saturate(_SwWaveB[i].w / max(cell, 0.01) * 0.25 - 0.75));
    }
    return o;
}

// Slope of those waves, leaving out the ones thinner than a few pixels. lost returns how much was left out.
float2 SwSwellSlope(float2 at, float size, float pixel, out float lost)
{
    float2 g = 0;
    float pinch = 0.0;
    lost = 0.0;
    UNITY_UNROLL for (int i = 0; i < SW_WAVES; i++)
    {
        float s, c;
        sincos(dot(_SwWaveA[i].xy, at) - _SwWaveA[i].z, s, c);
        float keep = saturate(1.6 - pixel * _SwWaveB[i].z * 0.55);
        g += _SwWaveA[i].xy * (_SwWaveA[i].w * c * keep);
        pinch += dot(_SwWaveB[i].xy, _SwWaveA[i].xy) * s * keep;
        lost += (1.0 - keep) * _SwWaveB[i].z * _SwWaveA[i].w;
    }
    return g * size / max(1.0 - pinch * size, 0.35);
}

// Waves lie down in shallow water and in the harbour.
float SwSwellSize(float2 xz, float ground) { return smoothstep(0.3, 7.5, -ground) * SwOpenSea(xz); }
#endif
