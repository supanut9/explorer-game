#ifndef SW_STONE_INCLUDED
#define SW_STONE_INCLUDED
// The painted stone of the island. The ground and the rocks on it share the same picture, projected from the side in world space,
// so cracks and layers run on from one into the other.
TEXTURE2D_ARRAY(_LayerA); TEXTURE2D_ARRAY(_LayerN);
SAMPLER(sampler_TrilinearRepeat_Aniso4);

// Harder and softer beds that run nearly level through the whole mountain, with a thin dark seam here and there. About 1 on average.
half3 SwStrata(float3 p, float dist)
{
    float y = p.y + 2.1 * sin(p.x * 0.031 + 1.0) + 1.7 * sin(p.z * 0.043), lod = log2(1.0 + dist * 0.10);
    half bed = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(y * 0.037, 0.21), lod).r;
    half seam = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(y * 0.15, 0.63 + (p.x + p.z) * 0.0012), lod).g;
    return lerp(half3(0.83, 0.87, 0.94), half3(1.13, 1.08, 1.00), smoothstep(0.34, 0.66, bed)) * (1.0 - 0.24 * smoothstep(0.62, 0.72, seam));
}

// Close to the eye the picture alone would be soft: the same stone once more, finer.
void SwStoneGrain(float2 uv, float2 gx, float2 gy, float dist, inout half4 a, inout half4 n)
{
    half near = saturate(1.5 - dist / 9.0);
    UNITY_BRANCH if (near > 0.01)
    {
        uv = uv * 0.71 + 0.37; gx *= 0.71; gy *= 0.71;
        half4 d = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerA, sampler_TrilinearRepeat_Aniso4, uv, 5, gx, gy);
        half4 m = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LayerN, sampler_TrilinearRepeat_Aniso4, uv, 5, gx, gy);
        a.rgb *= lerp(1.0, 0.36 + 2.10 * dot(d.rgb, half3(0.33, 0.45, 0.22)), near * 0.8);
        n.rg += (m.rg - 0.5) * (near * 0.9);
        n.a *= lerp(1.0, m.a, near * 0.5);
    }
}
#endif
