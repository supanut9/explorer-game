// Soft cards that need no particle system: mist and flying drops at the waterfall, steam over the hot spring.
// Every card lives its life from the clock and four random numbers.
Shader "Stillwind/Mist"
{
    Properties
    {
        [Enum(Mist, 0, Drops, 1, Steam, 2)] _Kind ("Kind", Float) = 0
        _Strength ("Strength", Range(0, 1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Assets/Art/Shaders/Water/SwWater.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Kind, _Strength;
            CBUFFER_END
            float4 _SwRiver, _SwFallLip, _SwFallDir, _SwFallPool; // see SwFall.shader and SwRiver.shader

            struct Attributes { float4 positionOS : POSITION; float4 uv0 : TEXCOORD0; }; // xy corner, z order; four random numbers
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float4 at : TEXCOORD1;                    // xy corner, z how visible, w height above the water
                nointerpolation float4 seed : TEXCOORD2;
                nointerpolation half3 sun : TEXCOORD3;
                nointerpolation half3 sky : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float4 r = v.uv0;
                float2 corner = v.positionOS.xy;
                float order = v.positionOS.z, t = _SwTime.x;
                float3 home = TransformObjectToWorld(float3(0.0, 0.0, 0.0)), p = home;
                float2 along = _SwFallDir.xy, side = float2(along.y, -along.x), wind = _SwWind.xy * _SwWind.z;
                float size = 1.0, seen = 1.0, spin = r.w * 6.283;
                float3 right = UNITY_MATRIX_V._m00_m01_m02, up = UNITY_MATRIX_V._m10_m11_m12;

                if (_Kind < 0.5)
                {
                    float seconds = 3.0 + 2.8 * r.w, life = frac(t / seconds + order * 7.0 + r.x);
                    if (r.z < 0.32)
                    {
                        // the white boil right where it lands
                        p.xz += side * ((r.y * 2.0 - 1.0) * _SwFallLip.w * 1.05) + along * (r.z * 4.0 - 0.5 + life * 0.9);
                        p.y += 0.20 + life * (0.5 + 0.7 * r.w);
                    }
                    else if (r.z < 0.78)
                    {
                        // thrown up where the water lands
                        p.xz += side * ((r.y * 2.0 - 1.0) * _SwFallLip.w * (1.0 + 0.5 * life)) + along * ((r.z - 0.50) * 2.6 + life * seconds * 0.50);
                        p.y += 0.25 + (1.0 - exp(-life * 2.6)) * (1.0 + 2.2 * r.w);
                    }
                    else
                    {
                        // torn from the curtain on its way down
                        float down = 0.40 + 0.50 * r.y, fall = down * _SwFallDir.w;
                        p = _SwFallLip.xyz;
                        p.xz += side * ((frac(r.x * 7.0) * 2.0 - 1.0) * _SwFallLip.w) + along * (_SwFallDir.z * fall + 0.5 + life * 0.9);
                        p.y -= 4.905 * fall * fall + life * 1.5;
                    }
                    p.xz += wind * (life * seconds * 0.55);
                    size = lerp(0.9, 3.1, sqrt(life)) * (0.75 + 0.5 * r.w);
                    seen = smoothstep(0.0, 0.20, life) * pow(max(1.0 - life, 0.0), 1.3) * _SwFallPool.y * saturate(_SwRiver.w - _SwFallDir.w);
                    spin += life * (r.x - 0.5) * 1.6;
                }
                else if (_Kind < 1.5)
                {
                    float seconds = 0.70 + 0.55 * r.w, clock = t / seconds + r.x * 5.0 + order * 3.0, age = frac(clock) * seconds;
                    float2 h = SwHash2(float2(order * 97.0, floor(clock)));
                    float3 speed = float3(0.0, 1.4 + 3.2 * r.w, 0.0);
                    speed.xz = along * (0.2 + 2.6 * h.x) + side * ((h.y * 2.0 - 1.0) * 2.4);
                    p.xz += side * ((r.y * 2.0 - 1.0) * _SwFallLip.w * 0.9) + along * (h.y * 0.6 - 0.3);
                    p += speed * age;
                    p.y -= 4.905 * age * age;
                    speed.y -= 9.81 * age;
                    float3 look = normalize(p - _WorldSpaceCameraPos);
                    float eye = distance(p, _WorldSpaceCameraPos);
                    size = 0.008 + 0.016 * r.z;
                    float least = SwPixelSize(eye) * 0.8;
                    seen = saturate(size / max(least, 1e-4)) * _SwFallPool.y * saturate(_SwRiver.w - _SwFallDir.w) * smoothstep(0.0, 0.08, age);
                    size = max(size, least);
                    up = normalize(speed);
                    right = cross(look, up);
                    right /= max(length(right), 0.05);
                    up *= 1.0 + length(speed) * 0.28;
                    spin = 0.0;
                }
                else
                {
                    float seconds = 5.0 + 4.0 * r.w, life = frac(t / seconds + order * 5.0 + r.x);
                    float a = r.y * 6.283 + life * 0.8, far = sqrt(r.z) * 3.2 * (1.0 - 0.40 * life);
                    p.xz += float2(cos(a), sin(a)) * far + wind * (life * life * seconds * 0.55);
                    p.xz += float2(sin(t * 0.6 + r.w * 20.0 + life * 5.0), cos(t * 0.5 + r.x * 20.0 + life * 4.0)) * (0.28 * life);
                    p.y += 0.10 + life * seconds * (0.26 + 0.16 * r.z);
                    size = lerp(0.55, 1.75, life) * (0.7 + 0.6 * r.w);
                    seen = smoothstep(0.0, 0.25, life) * (1.0 - life) * 1.4;
                    spin += life * (r.x - 0.5) * 2.2;
                }

                if (_Kind < 0.5 || _Kind > 1.5) seen *= saturate(distance(p, _WorldSpaceCameraPos) / max(size * 1.4, 0.1) - 0.55); // never a flat card in your face
                float s, c;
                sincos(spin, s, c);
                float2 turned = float2(corner.x * c - corner.y * s, corner.x * s + corner.y * c) * size;
                o.posWS = p + right * turned.x + up * turned.y;
                if (seen <= 0.001) o.posWS = p;                        // nothing to draw
                o.at = float4(corner, seen * _Strength, o.posWS.y - home.y);
                o.seed = r;
                SwSunlight light = SwWaterLight(SwWaterShadow(p));
                o.sun = light.colour;
                o.sky = light.white;
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            // Every colour of the bow stands at its own angle from the point opposite the sun.
            half3 Bow(float3 dir, float3 sun)
            {
                float t = (acos(clamp(dot(dir, -sun), -1.0, 1.0)) * 57.2958 - 39.2) / 3.8; // 0 violet .. 1 red
                half3 x = (t - half3(0.92, 0.55, 0.18)) / half3(0.30, 0.30, 0.28);
                return saturate(1.0 - x * x);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half ball = saturate(1.0 - dot(i.at.xy, i.at.xy));
                half3 light = i.sky;
                half cover;
                if (_Kind > 0.5 && _Kind < 1.5) cover = smoothstep(0.0, 0.5, ball) * i.at.z;
                else
                {
                    float2 q = i.at.xy * 0.17 + i.seed.xy * 3.0;
                    half n = SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, q + float2(0.0, -_SwTime.x * 0.018), 0).r * 0.62
                           + SAMPLE_TEXTURE2D_LOD(_SwFbmTex, sampler_LinearRepeat, q * 2.3 + float2(_SwTime.x * 0.021, 0.0), 0).g * 0.38;
                    cover = ball * smoothstep(0.22, 0.86, n * 0.85 + ball * 0.42) * i.at.z;
                    // soft where it touches the ground or the water
                    float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                    float here = dot(i.posWS - _WorldSpaceCameraPos, GetViewForwardDir());
                    cover *= saturate((SwEyeAt(uv) - here) * 0.9) * saturate(i.at.w * 3.2 + 0.15);
                    float3 dir = normalize(i.posWS - _WorldSpaceCameraPos), sun = GetMainLight().direction;
                    light += i.sun * (0.9 * pow(saturate(dot(dir, sun)), 5.0)); // glows when the sun stands behind it
                    if (_Kind < 0.5) light += Bow(dir, sun) * i.sun * (0.75 * _SwSunDir.w);
                }
                clip(cover - 0.002);
                return half4(SwFogged(light, i.posWS) * cover, cover);
            }
            ENDHLSL
        }
    }
}
