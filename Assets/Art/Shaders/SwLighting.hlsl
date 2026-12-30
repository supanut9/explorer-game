#ifndef SW_LIGHTING_INCLUDED
#define SW_LIGHTING_INCLUDED
// Painterly light for everything on the island. Needs these pragmas in the forward pass:
//   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
//   #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
//   #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
//   #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/Art/Shaders/SwGlobals.hlsl"
#include "Assets/Art/Shaders/SwRoom.hlsl"

struct SwSurface
{
    half3 albedo;
    half3 normal;
    half smoothness;
    half metallic;
    half occlusion;
    half3 emission;
    half3 through;   // colour of light shining through (leaves, cloth), 0 for solid things
    half wrap;       // 0 hard, 0.5 soft like fur or foliage
};

SwSurface SwNewSurface(half3 albedo, half3 normal)
{
    SwSurface s;
    s.albedo = albedo; s.normal = normal; s.smoothness = 0.1; s.metallic = 0; s.occlusion = 1;
    s.emission = 0; s.through = 0; s.wrap = 0.12;
    return s;
}

// 1 in the sun, 0 in the shadow of something. Past the last shadow map the pipeline would still filter one and then throw the result away.
half SwSunShadow(float3 posWS)
{
    float3 v = posWS - _WorldSpaceCameraPos;
    UNITY_BRANCH if (dot(v, v) * float(_MainLightShadowParams.z) + float(_MainLightShadowParams.w) >= 1.0) return 1.0;
    return GetMainLight(TransformWorldToShadowCoord(posWS, false), posWS, half4(1, 1, 1, 1), true, false).shadowAttenuation;
}

half3 SwFogged(half3 c, float3 posWS)
{
    float f = SwFogAmount(posWS, _WorldSpaceCameraPos);
    return lerp(c, SwFogColor(normalize(posWS - _WorldSpaceCameraPos)), f);
}

// Rain darkens and glosses, snow settles on whatever faces up.
// always: snow that never melts, 0..1.
void SwWeathered(inout SwSurface s, float3 posWS, half exposure, half always)
{
    exposure *= (half)SwOpenAir(posWS);
    half wet = _SwWeather.x * exposure;
    s.albedo *= 1.0 - 0.32 * wet;
    s.smoothness = lerp(s.smoothness, max(s.smoothness, 0.62), wet * 0.8);
    half snow = max(_SwWeather.z * exposure, always * saturate(exposure * 6.0));
    UNITY_BRANCH if (snow > 0.002)
    {
        half n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, posWS.xz * 0.21, 0).g;
        s.albedo = lerp(s.albedo, SW_SNOW, snow * smoothstep(0.35, 0.75, s.normal.y + (n - 0.5) * 0.5));
    }
}

// 1 for things that stand on the ground, 0 for what floats or flies high above it.
half SwGrounded(float3 posWS) { return (half)smoothstep(30.0, 20.0, posWS.y - SwHeight(posWS.xz)); }

// Things that stand high on the mountain wear a cap of snow. The ground paints its own.
void SwWeathered(inout SwSurface s, float3 posWS, half exposure)
{
    half always = (half)smoothstep(84.0, 99.0, posWS.y);
    if (always > 0.0) always *= SwGrounded(posWS);
    SwWeathered(s, posWS, exposure, always);
}

half3 SwCaustics(float3 posWS, float level)
{
    float depth = level - posWS.y;
    if (depth <= 0.0 || depth > 9.0) return 0;
    float2 uv = posWS.xz * 0.16;
    float a = SAMPLE_TEXTURE2D(_SwCausticsTex, sampler_LinearRepeat, uv + _SwTime.x * float2(0.031, 0.022)).r;
    float b = SAMPLE_TEXTURE2D(_SwCausticsTex, sampler_LinearRepeat, uv * 0.83 - _SwTime.x * float2(0.027, 0.034)).g;
    return min(a, b) * 3.0 * saturate(depth * 2.5) * exp(-depth * 0.30) * _SwSunDir.w * (1.0 - 0.75 * _SwWeather.y);
}

// shadow: what is left of the sunlight here, see SwSunShadow and SwCloudShadow.
// A flame has a size. Without it whatever stands a hand's width away is burnt white.
half SwSoft(float at) { return at / (1.0 + 0.14 * at); }
half SwSoftIn(float at) { return at / (1.0 + 0.80 * at); } // between walls everything is near a lamp, and nothing may be burnt white by it

#if defined(_ADDITIONAL_LIGHTS)
// The lantern beside the front door does not shine through the wall.
half SwRoomKeeps(uint index)
{
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float3 at = _AdditionalLightsBuffer[index].position.xyz;
#else
    float3 at = _AdditionalLightsPosition[index].xyz;
#endif
    return SwInRoom(SwRoomPoint(at)) ? 1.0 : 0.0;
}
#endif

half3 SwShadeLit(SwSurface s, float3 posWS, half3 V, float2 screenUV, half shadow)
{
    half3 N = s.normal;
    Light m = GetMainLight();
    half3 sun = m.color * shadow;
    half ndl = dot(N, m.direction);
    half lit = saturate((ndl + s.wrap) / (1.0 + s.wrap));
    lit = lerp(lit, smoothstep(0.0, 0.72, lit), 0.45);

    half3 diffuse = s.albedo * (1.0 - s.metallic * 0.92);
    half3 f0 = lerp(half3(0.04, 0.04, 0.04), s.albedo, s.metallic);
    half3 ambient = SwAmbient(N) * s.occlusion, R = reflect(-V, N), mirror = SwSkyColor(R);
    UNITY_BRANCH if (_SwRoom.x > 0.5) SwRoomLight(posWS, N, R, 1.0 - s.smoothness, s.occlusion, m.color, m.direction, sun, ambient, mirror);
    half3 c = diffuse * (sun * lit + ambient);

    // sunlight glowing through thin things
    half back = saturate(dot(V, -normalize(m.direction + N * 0.35)));
    c += s.through * sun * (back * back * back * 1.25 + saturate(-ndl) * 0.40 + 0.06);

    half ndv = saturate(dot(N, V));
    half fresnel = pow(1.0 - ndv, 5.0);
    half rough = max((1.0 - s.smoothness) * (1.0 - s.smoothness), 0.012);
    half r2 = rough * rough;
    half3 H = SafeNormalize(m.direction + V);
    float ndh = saturate(dot(N, H));
    half ldh = saturate(dot(m.direction, H));
    float d = ndh * ndh * (r2 - 1.0) + 1.00001;
    half spec = min(r2 / (d * d * max(0.1, ldh * ldh) * (rough * 4.0 + 2.0)), 40.0);
    c += f0 * spec * sun * saturate(ndl);
    half gloss = s.smoothness * s.smoothness;
    c += mirror * (f0 + (max(gloss, f0) - f0) * fresnel) * gloss * s.occlusion;
    c += ambient * fresnel * 0.16 * (1.0 - gloss);

#if defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = posWS;
    inputData.normalizedScreenSpaceUV = screenUV;
    uint count = GetAdditionalLightsCount();
    bool walls = _SwRoom.x > 0.5 && SwInRoom(SwRoomPoint(posWS));
    half3 lamps = 0.0;
    LIGHT_LOOP_BEGIN(count)
        Light l = GetAdditionalLight(lightIndex, posWS, half4(1, 1, 1, 1), false);
        half at = l.shadowAttenuation * (walls ? SwSoftIn(l.distanceAttenuation) * SwRoomKeeps(lightIndex) : SwSoft(l.distanceAttenuation));
        half nl = saturate((dot(N, l.direction) + 0.35) / 1.35);
        lamps += (diffuse * nl * at + s.through * (0.3 * min(at, 0.8))) * l.color; // a light that brushes past a crown would set its leaves ablaze
    LIGHT_LOOP_END
    // A lamp, a fire and candles in one small room are too much together. All three colours are held back alike: one by one, warm light would turn green.
    half top = max(lamps.r, max(lamps.g, lamps.b));
    lamps *= rsqrt(1.0 + top * top * (walls ? _SwRoomLamp.w : 1.0));
    c += lamps;
#endif
    return c + s.emission;
}

half3 SwShade(SwSurface s, float3 posWS, half3 V, float2 screenUV)
{
    return SwShadeLit(s, posWS, V, screenUV, SwSunShadow(posWS) * SwCloudShadow(posWS));
}

// left: how much of the picture remains, from 0 to 1. The holes are finer than a leaf and never form a pattern.
void SwThin(float4 positionCS, float left)
{
    clip(left - 0.01 - 0.98 * frac(52.9829189 * frac(dot(positionCS.xy, float2(0.06711056, 0.00583715)))));
}

// Things between the eye and the player thin out, so that nobody loses sight of them. Only while playing, not in films or photographs.
// near: closer than this to the lens nothing is drawn at all, whoever holds the camera. tall: how much height above the line of sight counts.
// wide: 1 for leaves and trunks, less for things with edges, where only what really hides somebody may go.
void SwUnveil(float3 posWS, float4 positionCS, float near, float tall, float wide)
{
    float3 d = posWS - _WorldSpaceCameraPos;
    float left = smoothstep(near - min(0.16, near * 0.28), near, length(d)); // a narrow edge: on a sail seen from the side a wide one is a sieve
    if (_SwPlayer.w > 0.5)
    {
        float3 way = _SwPlayer.xyz + float3(0, 0.85, 0) - _WorldSpaceCameraPos;
        float far2 = dot(way, way), t = dot(d, way) / max(far2, 0.01), front = (1.0 - t) * sqrt(far2); // metres before the explorer
        if (far2 < 200.0 && front > 0.30)
        {
            float3 off = d - way * max(t, 0.0);
            off.y *= off.y > 0.0 ? tall : 0.5; // a trunk or a sail goes as a whole, it does not get a round hole
            float gone = smoothstep(0.80, 1.0, length(off) / ((0.55 + 0.75 * max(t, 0.0)) * wide));
            left = min(left, max(gone, 1.0 - smoothstep(0.30, 0.55, front)));
        }
    }
    SwThin(positionCS, left);
}
void SwUnveil(float3 posWS, float4 positionCS, float near, float tall) { SwUnveil(posWS, positionCS, near, tall, 1.0); }
void SwUnveil(float3 posWS, float4 positionCS, float near) { SwUnveil(posWS, positionCS, near, 0.5); }

float3 _LightDirection; // set by the pipeline while it draws shadow maps
float4 SwShadowClip(float3 posWS, float3 normalWS)
{
    float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, normalWS, _LightDirection));
    return ApplyShadowClamping(cs);
}

half3 SwUnpack(half4 n, half strength) // our packed normals: xy in rg
{
    half3 t;
    t.xy = (n.rg * 2.0 - 1.0) * strength;
    t.z = sqrt(saturate(1.0 - dot(t.xy, t.xy)));
    return t;
}
#endif
