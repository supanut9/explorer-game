// A round sheet that lies on the ground, for light and colour that spread from one place. The effect must include SwLighting.hlsl first.
#ifndef SW_GROUND_SHEET
#define SW_GROUND_SHEET

// turn 0..1 around the middle of the object, d metres out, lift metres above the ground
float3 SwSheet(float turn, float d, float lift)
{
    float4x4 m = GetObjectToWorldMatrix();
    float2 xz = float2(m._m03, m._m23) + float2(sin(turn * 6.2831853), cos(turn * 6.2831853)) * d;
    return float3(xz.x, SwHeight(xz) + lift, xz.y);
}

// Same place on the screen, but a little closer to the eye: blades of grass and small bumps between two points of the mesh do not cut into it.
float4 SwSheetClip(float3 posWS, float nearer)
{
    float3 to = _WorldSpaceCameraPos - posWS;
    float dist = max(length(to), 0.01);
    float4 cs = TransformWorldToHClip(posWS), close = TransformWorldToHClip(posWS + to / dist * min(nearer + dist * 0.012, dist * 0.5));
    cs.z = close.z / max(close.w, 1e-4) * cs.w;
    return cs;
}
#endif
