#ifndef SW_ROOM_INCLUDED
#define SW_ROOM_INCLUDED
// The light between the walls of the one room that is open: what falls in at its windows, the patches of sun that wander over the floor,
// the glow the lamps leave on the ceiling, darker corners, and the spots of coloured glass. Everything is worked out from the size of the room and
// its windows, there is nothing to bake. Set by RoomLight.cs. While all doors are shut it costs one comparison.

float4 _SwRoom;        // x 1 while a room is open, y 1 while the player is inside, z 1 for a round room, w number of openings
float4x4 _SwRoomTo;    // from the world into the room. Its origin lies in the middle of the floor
float4 _SwRoomHalf;    // half width, half height, half depth, w how far into the walls the room still reaches
float4 _SwRoomWinA[6]; // xyz middle of an opening, w half its width, below 0 for a door: no bars
float4 _SwRoomWinB[6]; // xy the way it faces (x and z), z half its height, w how bright
float4 _SwRoomSky;     // x daylight through the openings, y sunlight thrown back by floor and walls, z what is left of the light outside, w strength of the sun's patches
float4 _SwRoomLamp;    // rgb what the lamps leave on walls and ceiling, w how soon their light is held back
float4 _SwRoomDropAt[5];   // xyz a drop of coloured glass, w its radius
float4 _SwRoomDropTint[5]; // rgb
float4 _SwRoomDropWay;     // xyz toward the light that shines through them, w how many there are

float3 SwRoomPoint(float3 posWS) { return mul(_SwRoomTo, float4(posWS, 1.0)).xyz; }

// Metres to the wall, below 0 beyond it.
float SwRoomGap(float3 p) { return _SwRoom.z > 0.5 ? _SwRoomHalf.x - length(p.xz) : min(_SwRoomHalf.x - abs(p.x), _SwRoomHalf.z - abs(p.z)); }

bool SwInRoom(float3 p) { return p.y > -0.10 && p.y < _SwRoomHalf.y * 2.0 + 0.12 && SwRoomGap(p) > -_SwRoomHalf.w; }

// 1 outside, 0 where walls keep wind and rain away.
float SwOpenAir(float3 posWS)
{
    UNITY_BRANCH if (_SwRoom.x < 0.5) return 1.0;
    return SwInRoom(SwRoomPoint(posWS)) ? 0.0 : 1.0;
}

// The walls and the ceiling would keep all the sun out. While somebody is inside they are left out of the shadow map; the windows are cut out of the light below.
void SwRoomLeaveOutWalls(float3 posWS)
{
    UNITY_BRANCH if (_SwRoom.x * _SwRoom.y > 0.5)
    {
        float3 p = SwRoomPoint(posWS);
        float gap = SwRoomGap(p);
        if (gap > -0.6 && p.y > 0.03 && p.y < _SwRoomHalf.y * 2.0 + 1.2 && (gap < 0.11 || p.y > _SwRoomHalf.y * 2.0 - 0.42)) discard;
    }
}

// A window with a cross of bars, seen through a blur. at: from its middle, in metres.
float SwPane(float2 at, float2 size, float blur, float bars)
{
    float2 q = abs(at), e = saturate((size + blur - q) / (2.0 * blur));
    e *= e * (3.0 - 2.0 * e);
    float2 b = (1.0 - saturate((q - 0.020 + blur) / (2.0 * blur))) * min(1.0, 0.020 / blur) * bars;
    return e.x * e.y * (1.0 - b.x) * (1.0 - b.y);
}

// How much of the sun that stands at l falls through one opening to a point. a and b describe the opening, to is the way from the point to its middle.
float SwRoomPatch(float4 a, float4 b, float3 to, float3 l)
{
    float3 face = float3(b.x, 0.0, b.y), side = float3(b.y, 0.0, -b.x);
    float steep = dot(l, face), away = dot(to, face); // away < 0: this side of the glass
    if (steep > -0.04 || away > 0.02) return 0.0;
    float t = away / steep;
    float3 q = l * t - to;
    return b.w * SwPane(float2(dot(q, side), q.y), float2(abs(a.w), b.z), 0.010 + 0.011 * t, a.w > 0.0 ? 1.0 : 0.0);
}

// For what floats in the air: 1 outside, in a room only the share of the sun that comes in at the windows.
float SwRoomSun(float3 posWS, float3 sunWay)
{
    UNITY_BRANCH if (_SwRoom.x < 0.5) return 1.0;
    float3 p = SwRoomPoint(posWS), l = mul((float3x3)_SwRoomTo, sunWay);
    if (!SwInRoom(p)) return 1.0;
    float sum = 0.0;
    for (int i = 0; i < (int)_SwRoom.w; i++) sum += SwRoomPatch(_SwRoomWinA[i], _SwRoomWinB[i], _SwRoomWinA[i].xyz - p, l);
    return saturate(sum);
}

// sun: comes in as what the shadow map lets through, goes out as what really falls through a window. mirror: what a polished surface reflects here.
void SwRoomLight(float3 posWS, half3 N, half3 R, half rough, half shade, half3 sunColor, half3 sunWay, inout half3 sun, inout half3 ambient, inout half3 mirror)
{
    float3 p = SwRoomPoint(posWS);
    if (!SwInRoom(p)) return;
    float3x3 turn = (float3x3)_SwRoomTo;
    float3 n = mul(turn, N), r = mul(turn, R), l = mul(turn, sunWay), h = _SwRoomHalf.xyz;

    // Corners are darker, but no wall darkens itself.
    float3 gap = float3(h.x - abs(p.x), min(p.y, h.y * 2.0 - p.y), h.z - abs(p.z)), own = abs(n);
    if (_SwRoom.z > 0.5) { float far = max(length(p.xz), 0.01); gap.x = h.x - far; gap.z = 9.0; own.x = abs(dot(n.xz, p.xz / far)); }
    float3 dim = lerp(lerp(0.66, 1.0, smoothstep(0.0, 0.75, max(gap, 0.0))), 1.0, own);
    float corner = dim.x * dim.y * dim.z;

    half3 day = (_SwAmbTop.rgb * 0.55 + _SwAmbMid.rgb * 0.45) * half3(1.10, 1.0, 0.86); // wood gives some of its warmth back
    float falls = 0.0, patches = 0.0, shine = 0.0;
    int openings = (int)_SwRoom.w;
    for (int i = 0; i < openings; i++)
    {
        float4 a = _SwRoomWinA[i], b = _SwRoomWinB[i];
        float3 face = float3(b.x, 0.0, b.y), side = float3(b.y, 0.0, -b.x), to = a.xyz - p;
        float2 size = float2(abs(a.w), b.z);
        float bars = a.w > 0.0 ? 1.0 : 0.0, far2 = dot(to, to), area = size.x * size.y * 4.0, away = dot(to, face); // away < 0: this side of the glass
        float3 dir = to * rsqrt(far2 + 1e-4);
        falls += b.w * area * saturate(-dot(dir, face)) * saturate(dot(n, dir) * 0.72 + 0.28) / (far2 + area * 0.45 + 0.12);
        patches += SwRoomPatch(a, b, to, l);
        float level = dot(r, face);
        if (level < -0.02 && away < -0.02)
        {
            float t = away / level;
            float3 q = r * t - to;
            shine += b.w * SwPane(float2(dot(q, side), q.y), size, 0.02 + rough * 0.75 * t, bars);
        }
    }

    half3 rest = ambient * _SwRoomSky.z * half3(1.08, 1.0, 0.88) + (_SwRoomLamp.rgb + sunColor * half3(1.05, 0.95, 0.76) * _SwRoomSky.y) * shade;
    ambient = rest * corner + day * (falls * _SwRoomSky.x * shade * (0.45 + 0.55 * corner));
    sun *= saturate(patches) * _SwRoomSky.w;
    mirror = rest * 0.8 + day * (2.4 * shine * _SwRoomSky.x);

    // Coloured glass throws a disc with a bright rim, softer the farther it flies.
    int drops = (int)_SwRoomDropWay.w;
    for (int k = 0; k < drops; k++)
    {
        float3 off = p - _SwRoomDropAt[k].xyz;
        float t = -dot(off, _SwRoomDropWay.xyz);
        if (t < 0.06) continue;
        float size = _SwRoomDropAt[k].w * (1.0 + 0.22 * t), far = length(off + _SwRoomDropWay.xyz * t) / size, rim = (far - 0.74) * 6.5;
        ambient += _SwRoomDropTint[k].rgb * ((smoothstep(1.06, 0.80, far) * 0.55 + exp(-rim * rim) * 0.75 + exp(-far * far * 9.0) * 0.35) * saturate(dot(n, _SwRoomDropWay.xyz) * 0.8 + 0.25));
    }
}
#endif
