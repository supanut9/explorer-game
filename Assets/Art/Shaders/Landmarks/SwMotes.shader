// Clouds of small things that move by themselves on the graphics card: fireflies, chaff, petals, pebbles, spray, dust.
// One mesh of small squares (LandmarkFx.Quads). Every square knows only its random numbers; everything else is worked out here.
Shader "Stillwind/Landmarks/Motes"
{
    Properties
    {
        [HDR] _ColorA ("Colour", Color) = (1, 1, 1, 1)
        [HDR] _ColorB ("Other colour", Color) = (1, 1, 1, 1)
        _Box ("Half size of the place they start in", Vector) = (1, 1, 1, 0)
        _Round ("Round place", Float) = 0
        _Velocity ("Speed (xyz), random speed (w)", Vector) = (0, 0, 0, 0)
        _Gravity ("Pull, metres per second squared", Float) = 0
        _Drag ("Drag", Float) = 0
        _Carried ("Carried by the wind", Float) = 0
        _Swirl ("Wander in metres, how fast", Vector) = (0, 1, 0, 0)
        _Life ("Seconds", Float) = 4
        _Size ("Smallest, largest, growth, stretch", Vector) = (0.05, 0.1, 1, 1)
        [Enum(Dot, 0, Petal, 1, Pebble, 2, Drop, 3, Puff, 4)] _Shape ("Shape", Float) = 0
        _Light ("Light instead of paint", Range(0, 1)) = 0
        _Blink ("Blink", Range(0, 1)) = 0
        _Spin ("Turning", Float) = 1
        _Land ("Come to rest on the ground", Float) = 0
        _Amount ("How many", Range(0, 1)) = 1
        _Born ("Start of a single burst, below 0 to keep going", Float) = -1
        _Stagger ("Seconds until the last one of a burst leaves", Float) = 0
        _Reach ("Visible until, metres", Float) = 90
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+22" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _ColorA, _ColorB;
            float4 _Box, _Velocity, _Swirl, _Size;
            float _Round, _Gravity, _Drag, _Carried, _Life, _Shape, _Light, _Blink, _Spin, _Land, _Amount, _Born, _Stagger, _Reach;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Motes"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float4 seed : TEXCOORD0; float4 more : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 q : TEXCOORD0; half4 color : TEXCOORD1; float3 posWS : TEXCOORD2; half3 extra : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionCS = float4(0, 0, -10, 1); // out of sight unless the square turns out to be alive
                float4 r = v.seed, m = v.more;
                float life = max(_Life, 0.05) * lerp(0.7, 1.3, m.y);
                float t;
                if (_Born >= 0.0) t = (_SwTime.x - _Born - m.x * _Stagger) / life;
                else
                {
                    float run = _SwTime.x / life + m.x;
                    float lap = floor(run);
                    t = run - lap;
                    r = frac(r + frac(lap * float4(0.6180, 0.7549, 0.5698, 0.4386)));
                }
                if (t < 0.0 || t > 1.0 || m.w > _Amount) return o;

                float3 at = r.xyz * 2.0 - 1.0;
                if (_Round > 0.5) { float a = r.x * 6.2832, k = sqrt(r.z); at.xz = float2(cos(a), sin(a)) * k; }
                float3 p = TransformObjectToWorld(at * _Box.xyz);
                float age = t * life;
                float3 vel = mul((float3x3)GetObjectToWorldMatrix(), _Velocity.xyz) + (SwHash3(r.xy * 91.7 + r.zw * 37.1) * 2.0 - 1.0) * _Velocity.w;
                float slow = exp(-_Drag * age);
                float way = _Drag > 0.001 ? (1.0 - slow) / _Drag : age;
                float3 wind = float3(_SwWind.x, 0, _SwWind.y) * (SwGust(p.xz) * _Carried);
                p += vel * way + wind * age;
                p.y += 0.5 * _Gravity * age * age;
                float3 now = vel * slow + wind + float3(0, _Gravity * age, 0);
                float w = _Swirl.y;
                p += _Swirl.x * float3(sin(age * w + r.x * 6.28) + 0.5 * sin(age * w * 2.3 + r.z * 9.0), 0.7 * sin(age * w * 1.3 + r.y * 6.28), cos(age * w * 0.9 + r.w * 6.28));
                float rest = 0.0;
                if (_Land > 0.5) { float g = SwHeight(p.xz) + 0.05; rest = saturate((g + 0.12 - p.y) * 8.0); p.y = max(p.y, g); }

                float dist = distance(p, _WorldSpaceCameraPos);
                float fade = smoothstep(0.0, 0.10, t) * smoothstep(1.0, 0.68, t) * saturate((_Reach - dist) / (_Reach * 0.25)) * saturate((dist - 0.3) * 2.0);
                float blink = lerp(1.0, smoothstep(0.30, 0.85, sin(_SwTime.x * (1.1 + r.w * 1.3) + r.y * 40.0) * 0.5 + 0.5), _Blink);
                if (fade * blink < 0.004) return o;

                float size = lerp(_Size.x, _Size.y, m.z) * lerp(1.0, _Size.z, t);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float2 c = v.positionOS.xy * 2.0;
                o.q = c;
                if (_Shape > 2.5 && _Shape < 3.5)
                {
                    float2 along = float2(dot(now, right), dot(now, up));
                    along = normalize(along + float2(1e-4, 1e-3));
                    c.y *= _Size.w;
                    c = float2(c.x * along.y + c.y * along.x, -c.x * along.x + c.y * along.y);
                }
                else
                {
                    float turn = r.y * 6.2832 + (1.0 - rest) * age * _Spin * (r.w * 2.0 - 1.0);
                    if (_Shape > 0.5 && _Shape < 1.5) c.y *= lerp(0.25 + 0.75 * abs(cos(age * (2.0 + r.z * 2.0) + r.x * 6.0)), 0.45, rest);
                    float2 k = float2(sin(turn), cos(turn));
                    c = float2(c.x * k.y - c.y * k.x, c.x * k.x + c.y * k.y);
                }
                p += (right * c.x + up * c.y) * size * 0.5;
                o.posWS = p;
                o.positionCS = TransformWorldToHClip(p);
                half4 paint = lerp(_ColorA, _ColorB, r.w);
                half3 lit = _MainLightColor.rgb * (0.62 * SwCloudShadow(p)) + SwAmbient(float3(0, 0.6, 0));
                o.color = half4(paint.rgb * lerp(lit, half3(1, 1, 1), _Light), paint.a * fade * blink);
                o.extra = half3(r.x, r.z, max(size * 0.6, 0.02));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 q = i.q;
                float d = length(q);
                half a, shade = 1.0;
                if (_Shape < 0.5) { a = saturate(1.0 - d); a = a * a * 0.7 + smoothstep(0.38, 0.12, d); }
                else if (_Shape < 1.5)
                {
                    float w = 0.62 * (1.0 - q.y * q.y) * (1.0 + 0.35 * q.y); // a petal: narrow at the stalk, notched at the top
                    a = smoothstep(0.0, 0.10, w - abs(q.x)) * smoothstep(0.98, 0.86, q.y + 0.16 * saturate(1.0 - abs(q.x) * 5.0));
                    shade = 0.82 + 0.18 * q.y + 0.10 * q.x;
                }
                else if (_Shape < 2.5)
                {
                    float2 k = abs(float2(q.x * 0.92 + q.y * 0.39, q.y * 0.92 - q.x * 0.39));
                    float e = max(max(k.x, k.y), (k.x + k.y) * (0.68 + 0.12 * i.extra.x));
                    a = smoothstep(0.84, 0.76, e);
                    shade = 0.72 + 0.30 * saturate(q.y * 0.8 + 0.4) + 0.12 * step(0.0, q.x + q.y * (i.extra.y - 0.5));
                }
                else if (_Shape < 3.5) { a = saturate(1.0 - abs(q.x)) * saturate(1.0 - abs(q.y)); a = saturate(a * 1.8); }
                else
                {
                    half n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, q * 0.16 + i.extra.xy, 0).g;
                    a = saturate(1.0 - d); a = smoothstep(0.12, 0.85, a + (n - 0.5) * 0.7) * smoothstep(1.0, 0.7, d);
                    shade = 0.86 + 0.14 * q.y;
                }
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), here = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                a *= i.color.a * saturate((behind - here) / i.extra.z + (_Shape > 3.5 ? 0.0 : 0.6));
                float fog = SwFogAmount(i.posWS, _WorldSpaceCameraPos);
                half3 c = lerp(i.color.rgb * shade, SwFogColor(normalize(i.posWS - _WorldSpaceCameraPos)) * (1.0 - _Light), fog);
                return half4(c * a, a * (1.0 - _Light));
            }
            ENDHLSL
        }
    }
}
