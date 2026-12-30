#ifndef SW_SKY_COMMON_INCLUDED
#define SW_SKY_COMMON_INCLUDED
// What the sky, the cloud painter and anything that mirrors the sky agree on.
// Include Common.hlsl, GlobalSamplers.hlsl and SwGlobals.hlsl first. Values are set by SkySystem.cs and CloudPanorama.cs.

// The cloud layer, in metres. The cloud shadows in SwLighting.hlsl use the same base height and the same noise.
#define SW_CLOUD_BASE 260.0
#define SW_CLOUD_TOP 620.0
#define SW_CLOUD_BEND 14000.0   // radius of the dome the layer bends over, so clouds sink behind the horizon
#define SW_CLOUD_SLIDE 300.0    // height at which the finished picture slides along with the wind

TEXTURE2D(_SwCloudA);     // the last finished picture of the clouds, see SwClouds.compute
TEXTURE2D(_SwCloudB);     // the newest one
float4 _SwCloudEyeA;      // where A was painted from: x z in the drifting layer, y height; w how much B already shows
float4 _SwCloudEyeB;      // the same for B; w 1 painted clouds, 0 no compute shaders: flat noise clouds
float4 _SwCloudGrainA;    // the same for the fine roughness on the edges, which changes much slower
float4 _SwCloudGrainB;
float4 _SwCloudSun;       // rgb light that reaches the bright sides, a strength of the silver lining
float4 _SwCloudSoft;      // rgb light that wandered through the cloud, a how fast far clouds fade into the haze
float4 _SwCloudSky;       // rgb light from the sky on the shaded sides, a amount of high thin cloud

// The sky folded flat (stereographic): straight up is the centre, the horizon a circle just inside the border.
// Angles stay true everywhere, there is no seam, and the horizon gets twice the detail of the zenith.
#define SW_DOME_RIM 1.06
float2 SwDomeUv(float3 dir) { return dir.xz / max(1.0 + dir.y, 0.2) * (0.5 / SW_DOME_RIM) + 0.5; }
float3 SwDomeDir(float2 uv)
{
    float2 q = (uv * 2.0 - 1.0) * SW_DOME_RIM;
    float r2 = dot(q, q);
    return float3(2.0 * q.x, 1.0 - r2, 2.0 * q.y) / (1.0 + r2);
}

// Distance along a view ray to the bent shell that lies `rise` metres above the eye.
float SwShell(float3 dir, float rise)
{
    float flat2 = dot(dir.xz, dir.xz);
    return 2.0 * rise / max(dir.y + sqrt(max(dir.y * dir.y + 2.0 * rise * flat2 / SW_CLOUD_BEND, 0.0)), 1e-3);
}

#ifndef SW_SKY_PAINTER // the rest is for shaders that look at the finished sky, and needs the pipeline's Core.hlsl
// Clouds for machines without compute shaders: the shadow noise itself, seen from below.
float4 SwFlatClouds(float3 dir, float2 eye, float rise)
{
    float2 q = eye + dir.xz * SwShell(dir, rise);
    float2 step2 = _SwSunDir.xz * 45.0;
    float n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * 0.0016, 0).r * 0.72 + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * 0.0061, 0).g * 0.28;
    float s = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, (q + step2) * 0.0016, 0).r * 0.72 + SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, (q + step2) * 0.0061, 0).g * 0.28;
    float cover = _SwWeather.w;
    float a = smoothstep(0.74 - cover * 0.55, 0.88 - cover * 0.50, n);
    float lit = saturate(0.55 + (n - s) * 3.2) * (1.0 - 0.55 * a);
    return float4(lit * 0.9, 0.35 + 0.4 * lit, 0.55 + 0.45 * lit, 1.0) * a;
}

// The clouds in a view direction, premultiplied: rgb light, a cover. Water may use it for its mirror image too:
//   float3 sky = SwSkyColor(r); float4 c = SwSkyClouds(r, sky); sky = sky * (1 - c.a) + c.rgb;
float4 SwSkyClouds(float3 dir, float3 behind)
{
    float2 eye = _WorldSpaceCameraPos.xz - _SwScroll.zw;
    float height = clamp(_WorldSpaceCameraPos.y, 0.0, 190.0);
    float up = saturate(dir.y + 0.035);
    float4 c;
    UNITY_BRANCH if (_SwCloudEyeB.w < 0.5)
        c = SwFlatClouds(dir, eye, SW_CLOUD_BASE - height);
    else
    {
        // where this ray meets the cloud layer, seen from the spots the pictures were painted from
        float3 hit = dir * SwShell(dir, SW_CLOUD_SLIDE - height) + float3(eye.x, height, eye.y);
        float3 a = normalize(hit - _SwCloudEyeA.xyz), b = normalize(hit - _SwCloudEyeB.xyz);
        float2 ga = SwDomeUv(normalize(hit - _SwCloudGrainA.xyz)), gb = SwDomeUv(normalize(hit - _SwCloudGrainB.xyz));
        float4 grain = (SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, ga * 17.0, 1) - 0.5) * _SwCloudGrainA.w
                     + (SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, gb * 17.0 + 0.41, 1) - 0.5) * _SwCloudGrainB.w;
        float high = saturate(dir.y * 1.5);
        float2 warp = (grain.rg * 0.0030 + grain.ba * 0.0016) * (0.85 + 0.9 * high);
        c = lerp(SAMPLE_TEXTURE2D_LOD(_SwCloudA, sampler_LinearClamp, SwDomeUv(a) + warp, 0), SAMPLE_TEXTURE2D_LOD(_SwCloudB, sampler_LinearClamp, SwDomeUv(b) + warp, 0), _SwCloudEyeA.w);
        // crisp up the soft borders of the picture, rougher overhead where one pixel of it covers more sky
        float cut = 0.07 + 0.20 * saturate(grain.r + 0.5) * (0.25 + 0.75 * high);
        float s = saturate((c.a - cut) / (0.84 - 1.4 * cut));
        c.rgb *= c.rgb;
        c *= s * s * (3.0 - 2.0 * s) / max(c.a, 1e-3);
    }
    float lining = pow(saturate(dot(dir, _SwSunDir.xyz)), 7.0) * _SwCloudSun.a;
    float3 light = _SwCloudSun.rgb * (c.r * (1.0 + lining)) + _SwCloudSoft.rgb * c.g + _SwCloudSky.rgb * c.b;
    float far = SwShell(dir, SW_CLOUD_BASE - height);
    light = lerp(light, behind * c.a, 1.0 - exp(-far * _SwCloudSoft.a));
    return float4(light, c.a) * smoothstep(0.0, 0.05, up);
}
#endif
#endif
