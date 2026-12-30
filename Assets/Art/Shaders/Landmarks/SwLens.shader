// The great lens of the lighthouse: rings of old glass round a flame. Drawn over the glass of the lamp model. It is brightest where one looks
// straight at the flame and goes down to deep amber at the rim. Dark, it is only glass with the sky on it.
Shader "Stillwind/Landmarks/Lens"
{
    Properties
    {
        [HDR] _Color ("Flame, strength in a", Color) = (1, 0.80, 0.46, 0)
        _Lamp ("Middle of the lamp", Vector) = (0, 0, 0, 0)
        _Face ("Where the bull's-eyes look", Vector) = (0, 0, 1, 0)
        _Cover ("0 throws the part away", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+40" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _Lamp, _Face;
            float _Cover;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Lens"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = _Cover > 0.5 ? TransformWorldToHClip(o.posWS) : float4(2, 2, 2, 1);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.posWS - _Lamp.xyz, V = normalize(_WorldSpaceCameraPos - i.posWS);
                half3 N = normalize(i.normalWS);
                float3 past = p - V * dot(p, V); // how far beside the flame does this line of sight go?
                float rim = saturate(length(float3(past.x, past.y * 0.72, past.z)) / 0.64);

                float2 across = float2(_Face.z, -_Face.x);
                bool eye = abs(dot(p.xz, _Face.xz)) > 0.64; // the two bull's-eyes stand out of the drum
                float u = eye ? length(float2(dot(p.xz, across), p.y)) / 0.066 : abs(p.y) / 0.092;
                float k = frac(u), wide = fwidth(u);
                half ring = lerp(0.70, 1.12, k) * lerp(0.55, 1.0, smoothstep(0.0, 0.14 + wide, k) * smoothstep(1.0, 0.90 - wide, k));
                ring = lerp(ring, 0.86, saturate(wide * 1.8 - 0.35));

                half open = 1.0 - rim, heart = exp(-rim * rim * 11.0);
                half3 fire = _Color.rgb * half3(0.95, 0.46, 0.17) * (0.34 + 0.50 * open) + _Color.rgb * (0.85 * open * open);
                fire = fire * ring + half3(1.0, 0.93, 0.78) * (2.1 * heart * lerp(ring, 1.0, 0.5));

                half ndv = saturate(dot(N, V)), fresnel = 0.05 + 0.60 * pow(1.0 - ndv, 4.0);
                Light sun = GetMainLight();
                half shadow = SwSunShadow(i.posWS), glint = pow(saturate(dot(N, normalize(sun.direction + V))), 260.0) * 3.0;
                half3 glass = half3(0.30, 0.27, 0.17) * ring * (SwAmbient(N) + sun.color * shadow * (0.35 * saturate(dot(N, sun.direction)) + 0.05));
                half3 c = glass * (1.0 - fresnel) + SwSkyColor(reflect(-V, N)) * (fresnel * 0.7) + sun.color * (glint * shadow) + fire * _Color.a;
                return half4(SwFogged(c, i.posWS), 1);
            }
            ENDHLSL
        }
    }
}
