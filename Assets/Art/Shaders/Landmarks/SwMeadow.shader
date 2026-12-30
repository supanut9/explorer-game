// The meadow on the whale's back. Same light as the island's grass (SwGrass), but on a plain mesh that rides along with the body.
// Colour comes from the points: rgb, a = how far up the blade. The wind of the flight presses it down.
Shader "Stillwind/Landmarks/Meadow"
{
    Properties
    {
        _Flow ("Wind of the flight (xyz, metres a second), w how far its gusts have run (0 to 1)", Vector) = (0, 0, 0, 0)
        _Grow ("Height", Range(0, 1)) = 1
        _Shine ("Light of the whale in the grass at night", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-20" }
        Pass
        {
            Name "Meadow"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Flow;
                float _Grow, _Shine;
            CBUFFER_END
            // root: where the blade stands. bend: x height of this point above the root in metres, y a number of its own 0..1, 2 more for petals
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float3 root : TEXCOORD0; float2 bend : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 root = TransformObjectToWorld(v.root), up = TransformObjectToWorldNormal(v.normalOS);
                float3 posWS = lerp(root, TransformObjectToWorld(v.positionOS.xyz), _Grow);
                float petal = step(1.5, v.bend.y), t = v.color.a, tall = v.bend.x * _Grow, phase = v.bend.y - 2.0 * petal;
                float3 lean = SwSway(root, t * t, tall * 0.9, phase);
                float speed = length(_Flow.xyz);
                float flutter = 0.75 + 0.25 * sin(_SwTime.x * (5.0 + 3.0 * phase) + phase * 40.0 + dot(root.xz, float2(0.9, 0.7)));
                // gusts run over it from the head to the tail
                float gust = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, v.root.xz * float2(0.030, 0.019) + float2(0, _Flow.w), 0).g;
                gust = saturate(gust * 2.2 - 0.6);
                lean += _Flow.xyz * ((0.030 + 0.055 * gust) * flutter * t * t * tall);
                // it makes way for the feet that walk through it
                float3 off = root - _SwPlayer.xyz;
                float near = length(off), press = saturate(1.0 - near / 0.8) * _SwPlayer.w;
                lean += (off - up * dot(off, up)) * (press * t * tall * 1.5 / max(near, 0.15));
                lean -= up * (dot(lean, lean) / max(tall, 0.05) * 0.45); // a blade that leans is lower
                posWS += lean;

                float3 V = normalize(_WorldSpaceCameraPos - posWS), N = normalize(up + lean * 0.8);
                half3 albedo = v.color.rgb;
                Light m = GetMainLight(TransformWorldToShadowCoord(posWS, false), posWS, half4(1, 1, 1, 1), true, false);
                float3 sun = m.color * (m.shadowAttenuation * SwCloudShadow(posWS));
                float ndl = dot(N, m.direction), lit = saturate((ndl + 0.45) / 1.45), deep = lerp(0.60, 1.0, smoothstep(0.0, 0.70, t));
                float3 c = albedo * (sun * lit * deep + SwAmbient(N) * lerp(0.56, 1.0, t));
                float back = saturate(dot(V, -normalize(m.direction + N * 0.25)));
                c += albedo * float3(1.25, 1.20, 0.50) * sun * ((back * back * back * 1.15 + saturate(-ndl) * 0.35) * t * deep);
                c *= (1.0 - 0.18 * _SwWeather.x) * lerp(1.0, 0.86 + 0.42 * gust, t * saturate(speed / 5.0));
                // at night the flowers keep some of the day, and it wanders along the back
                float beat = 0.5 + 0.5 * sin(v.root.z * 0.24 + _SwTime.x * 0.75 + phase * 0.9);
                c += albedo * float3(0.55, 1.0, 1.05) * (petal * (1.0 - _SwTime.w) * (0.22 + 0.95 * beat * beat * beat));
                // the wave of light in its marks runs through the grass as well, and around somebody who walks here the meadow wakes up
                float wave = 0.5 + 0.5 * sin(v.root.z * 0.105 + _SwTime.x * 0.85), walk = exp(-near * near * 0.055) * _SwPlayer.w;
                wave *= wave;
                float dark = 1.0 - _SwTime.w;                                                                         // most of it at dusk; in the dark a little is plenty
                c += lerp(albedo, dot(albedo, 0.333), 0.4) * float3(0.40, 1.20, 1.15) * (_Shine * dark * (1.1 - 0.55 * dark) * t * ((1.0 - petal) * (0.08 + 0.42 * wave * wave) + walk * (0.55 + 1.3 * petal)));
                o.positionCS = TransformWorldToHClip(posWS);
                o.color = SwFogged(c, posWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return half4(i.color, 1); }
            ENDHLSL
        }
    }
}
