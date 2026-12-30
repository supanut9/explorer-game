#ifndef SW_BLADE_INCLUDED
#define SW_BLADE_INCLUDED
// One blade of grass, ear of wheat, reed or flower, written by SwGrass.compute and drawn by SwGrass / SwFlower.
struct SwBlade
{
    float3 pos;     // where it stands
    float height;
    float2 lean;    // how far the tip is pushed sideways, as a part of the height
    float facing;   // angle of its flat side
    float width;    // metres at the widest point (flowers: size of the head)
    uint root;      // colours, packed R11G11B10
    uint tip;
    uint info;      // bits 0-3 kind or atlas cell, 4-11 random, 12-19 gust / 2, 20-27 flowers: how open, grass: sunlight the clouds let through
    uint up;        // ground normal xz, two 16 bit numbers
};
uint SwPackUp(float3 n) { uint2 q = (uint2)round(saturate(n.xz * 0.5 + 0.5) * 65535.0); return q.x | (q.y << 16); }
float3 SwUnpackUp(uint p)
{
    float2 n = float2(p & 0xffff, p >> 16) / 65535.0 * 2.0 - 1.0;
    return float3(n.x, sqrt(saturate(1.0 - dot(n, n))), n.y);
}
#endif
