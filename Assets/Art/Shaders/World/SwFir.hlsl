#ifndef SW_FIR_INCLUDED
#define SW_FIR_INCLUDED
// A fir reaches down to the ground. While the camera is inside its crown the whole tree steps aside, needles and trunk together.
// 1 gone, 0 there. Only while playing, never in films or photos.
half SwAside(float3 root)
{
    if (_SwPlayer.w < 0.5) return 0.0;
    float scale = length(GetObjectToWorldMatrix()._m01_m11_m21), up = (_WorldSpaceCameraPos.y - root.y) / scale;
    float reach = 3.1 * scale * saturate(1.0 - (up - 1.5) / 10.0);
    return (half)(smoothstep(reach + 0.65, reach + 0.15, distance(_WorldSpaceCameraPos.xz, root.xz)) * smoothstep(12.0, 10.5, up));
}

void SwDissolve(half gone, float2 pixel)
{
    if (gone > 0.0) clip(1.0 - gone * 1.02 - 0.98 * frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))));
}
#endif
