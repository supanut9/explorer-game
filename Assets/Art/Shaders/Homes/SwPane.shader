// A window seen from inside the room: old, uneven glass, and behind it the real village. The outer walls show nobody their back, so nothing is in the way.
Shader "Stillwind/Pane"
{
    Properties
    {
        _Tint ("Glass", Color) = (0.93, 0.98, 0.95, 1)
        _Body ("Cloudiness", Range(0, 0.3)) = 0.035
        _Uneven ("Unevenness", Range(0, 0.2)) = 0.030
    }
    SubShader
    {
        // after the sea, the mist and the rain, or they would be drawn over the glass
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+55" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Body, _Uneven;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Pane"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            // Drops that sit on the outside. x, y how the drop leans here (-1..1), z how much of it covers this point.
            float3 Beads(float2 at, float size, float many, float seed)
            {
                float2 q = at / size, cell = floor(q);
                float3 h = SwHash3(cell + seed);
                float age = frac(_SwTime.x * (0.05 + 0.06 * h.x) + h.y); // it lands, sits there and dries
                if (h.z > many) return 0.0;
                float2 d = (q - cell - 0.5 - (h.xy - 0.5) * 0.5) / ((0.13 + 0.15 * h.y) * (1.0 - age * age * 0.7));
                d.y *= 0.86;
                float cover = smoothstep(1.0, 0.62, length(d)) * smoothstep(0.0, 0.03, age);
                return float3(d * cover, cover);
            }

            // Drops that run down in fits and starts and leave a trail of small ones behind.
            float3 Runs(float2 at, float many)
            {
                float2 grid = float2(0.052, 0.74);
                float lane = floor(at.x / grid.x), h = SwHash(float2(lane, 7.3)), t = _SwTime.x * (0.16 + 0.10 * h) + h * 13.0;
                float y = at.y + (t + 0.42 * sin(t * 2.6 + h * 6.0)) * 0.74; // the sine makes them stop and slip
                float row = floor(y / grid.y);
                float3 n = SwHash3(float2(lane, row) + 3.7);
                if (n.x > many) return 0.0;
                float x = at.x - (lane + 0.5 + (n.y - 0.5) * 0.45) * grid.x - 0.0045 * sin(at.y * 21.0 + n.z * 40.0), up = y - (row + 0.12) * grid.y;
                float2 d = float2(x, up * (up > 0.0 ? 0.62 : 0.9)) / 0.0085;
                float head = smoothstep(1.0, 0.55, length(d)), trail = saturate(up / 0.02) * saturate(1.0 - up / (0.20 + 0.3 * n.z));
                float bead = smoothstep(1.0, 0.3, length(float2(x / 0.0045, (frac(at.y * 44.0) - 0.5) * 2.0))) * trail;
                return head > bead ? float3(d * head, head) : float3(x / 0.0045 * bead, (frac(at.y * 44.0) - 0.5) * 1.6 * bead, bead * 0.8);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS), N = normalize(i.normalWS);
                N = dot(N, V) < 0.0 ? -N : N;
                // blown by hand: long soft waves that bend what the glass throws back
                float2 at = float2(dot(i.posWS.xz, float2(N.z, -N.x)), i.posWS.y);
                float2 wave = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, at * float2(0.21, 0.12), 2).rg - 0.5;
                float3 M = normalize(N + float3(N.z * wave.x, wave.y, -N.x * wave.x) * _Uneven * 2.0);
                half ndv = saturate(dot(M, V)), fresnel = 0.045 + 0.45 * pow(1.0 - ndv, 4.0) * smoothstep(0.0, 0.22, ndv);
                // the room in the glass: its walls, bright by lamplight, and the sky in the windows across
                Light sun = GetMainLight();
                half3 none = 0.0, ambient = SwAmbient(N), walls = 0.0;
                SwRoomLight(i.posWS + N * 0.2, N, half3(0, 1, 0), 0.5, 1.0, sun.color, sun.direction, none, ambient, walls);
                float3 p = SwRoomPoint(i.posWS), back = mul((float3x3)_SwRoomTo, reflect(-V, M));
                float across = 0.0;
                for (int k = 0; k < (int)_SwRoom.w; k++) across += SwRoomPatch(_SwRoomWinA[k], _SwRoomWinB[k], _SwRoomWinA[k].xyz - p, back);
                half a = saturate(fresnel + _Body);
                half3 c = lerp(walls, SwSkyColor(normalize(float3(N.x, 0.22, N.z))) * 1.2, saturate(across)) * fresnel * 1.4 + _Tint.rgb * SwAmbient(-N) * _Body;
                UNITY_BRANCH if (_SwWeather.x > 0.02)
                {
                    // Seen from inside: a drop is a small lens, it shows the sky at its foot and the ground at its top.
                    float rain = saturate(_SwWeather.y * 1.3), wet = _SwWeather.x, step1 = length(fwidth(at));
                    float3 d = Beads(at, 0.030, 0.62 * wet, 0.0), e = Beads(at + 0.37, 0.017, 0.5 * wet, 5.0), r = Runs(at, 0.75 * rain);
                    d = d.z > e.z ? d : e;
                    d = r.z > d.z ? r : d;
                    half3 ground = SwAmbient(float3(0, -1, 0)) * 0.45, sky = SwSkyColor(normalize(float3(-N.x, 0.5, -N.z)));
                    half cover = d.z * 0.85 * saturate(1.2 - step1 / 0.012); // far away they are too small to be drawn without a flicker
                    half3 lens = lerp(ground, sky * 1.15, smoothstep(-0.55, 0.65, -d.y)) + sky * 0.5 * pow(saturate(-d.y), 6.0);
                    c = lerp(c, lens, cover); a = lerp(a, 1.0, cover);
                }
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
