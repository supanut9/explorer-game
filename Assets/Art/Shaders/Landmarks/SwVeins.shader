// Light that rises in the bark of the heart tree like sap. Drawn over the trunk with the trunk's own mesh, whose texture coordinates
// are metres: x along the wood, y around it. So the veins follow every root and limb, and they well up out of the cracks of the bark.
Shader "Stillwind/Landmarks/Veins"
{
    Properties
    {
        [HDR] _Color ("Light", Color) = (0.56, 0.94, 0.88, 1)
        _Root ("Foot of the tree", Vector) = (0, 0, 0, 0)
        _Front ("How high the light has climbed", Float) = 0
        _Power ("Strength", Float) = 0
        _Room ("Inside the hollow: middle (xz), way to the back wall (zw)", Vector) = (0, 0, 0, 0)
        _Bark ("Bark, height in alpha", 2D) = "grey" {}
        _Grain ("Bark repeats per metre, 1 turned", Vector) = (0.7, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-50" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        TEXTURE2D(_Bark);
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _Root, _Room, _Grain, _Bark_ST;
            float _Front, _Power;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Veins"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz) + o.normalWS * 0.012;
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = v.uv;
                if (_Color.a <= 0.0) o.positionCS = float4(2, 2, 2, 1); // parts that carry no light are thrown away here
                return o;
            }

            // One family of veins this many metres apart: x how far away the nearest is, y a number of its own.
            float2 Vein(float across, float apart)
            {
                float k = across / apart, id = floor(k);
                return float2(abs(k - id - 0.5) * apart, SwHash(float2(id + 17.0, apart * 7.1)));
            }

            // A thread of light. Far away it is never thinner than a dot of the screen, but then it is dimmer.
            half Thread(float d, float wide, float dot_)
            {
                float w = max(wide, dot_ * 0.75);
                return exp(-d * d / (w * w)) * lerp(1.0, wide / w, 0.5);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.posWS - _Root.xyz;
                float r = length(p.xz), h = p.y + r * 0.16; // roots light up from their tips inward
                float dist = distance(_WorldSpaceCameraPos, i.posWS), dot_ = dist / max(abs(UNITY_MATRIX_P._m11) * 0.5 * _ScreenParams.y, 1.0);
                half3 N = normalize(i.normalWS);
                bool room = dot(_Room.zw, _Room.zw) > 0.5;

                // They wander with the place and not with the texture coordinates, so nothing breaks where one limb grows out of another.
                // Slow waves instead of noise: sap bends softly, only lightning is jagged.
                float2 bend = float2(sin(p.y * 0.52 + p.x * 0.90 + 1.3), sin(p.y * 0.43 - p.z * 0.80 + 4.1)) * 0.62
                            + float2(sin(p.y * 1.27 - p.z * 0.70), sin(p.y * 1.09 + p.x * 0.60 + 2.2)) * 0.27 + float2(sin(p.y * 2.63 + p.x * 1.7 + 0.6), sin(p.y * 2.31 - p.z * 1.9)) * 0.085;
                half4 n = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(p.x + p.z * 0.71, p.y * 0.42 - p.z * 0.29) * 0.050, 5);
                half4 m = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, float2(p.z - p.x * 0.63, p.y * 0.60 + p.x * 0.31) * 0.11, 4);
                float around = i.uv.y;
                half keep = 1.0;
                if (room)
                {
                    // The walls of the hollow: around its own middle, with the seam in the open door. Nothing on floor and ceiling.
                    float2 q = i.posWS.xz - _Room.xy;
                    around = atan2(dot(q, float2(_Room.w, -_Room.z)), dot(q, _Room.zw)) * 1.5;
                    keep = smoothstep(0.90, 0.45, abs(N.y));
                }
                float2 a = Vein(around + bend.x, 0.84);
                float2 b = Vein(around + bend.y * 1.35 + 0.31, 1.45); // these cross the others, and it looks like forks

                half2 cracks = SAMPLE_TEXTURE2D(_Bark, sampler_LinearRepeat, (_Grain.y > 0.5 ? i.uv.yx : i.uv) * _Grain.x).aa;
                half crack = room ? 1.0 : lerp(1.0, saturate(1.75 - 1.7 * cracks.x), saturate(1.6 - dist * 0.05));
                half2 alive = smoothstep(0.30, 0.62, half2(m.b, n.b) + (half2(a.y, b.y) - 0.5) * 0.5);

                float beat = _SwTime.x * 2.3; // drops of light that travel up
                half2 drop_ = 0.5 + 0.5 * sin(h * 1.05 - beat + half2(a.y, b.y) * 37.0);
                drop_ *= drop_; drop_ *= drop_; drop_ *= drop_;
                half lit = smoothstep(_Front + 0.4, _Front - 2.2, h), head = exp(-abs(h - _Front) * 0.55);

                half2 thin = half2(Thread(a.x, 0.030, dot_), 0.7 * Thread(b.x, 0.022, dot_));
                half2 wide = half2(exp(-a.x * a.x * 42.0), 0.65 * exp(-b.x * b.x * 60.0));
                half2 power = alive * (lit * (0.14 + 0.95 * drop_) + head * 1.7);
                half core = dot(thin, power) * crack, halo = dot(wide, power) * (0.16 + 0.14 * crack);

                float above = i.posWS.y - SwHeight(i.posWS.xz);
                half fade = keep * smoothstep(27.0, 19.0, h) * smoothstep(15.0, 8.5, r) * smoothstep(0.10, 1.0, above); // it sinks away before it reaches the earth
                half rim = 1.0 - saturate(dot(N, GetWorldSpaceNormalizeViewDir(i.posWS)));
                half3 sap = lerp(_Color.rgb, half3(1.0, 0.70, 0.16), saturate(0.30 + 0.50 * drop_.x + 0.40 * head)); // golden where it is thick and new
                half3 c = sap * (core * 1.05 + halo * (0.8 + 0.5 * rim)) + sap * (head * lit * 0.10);
                return half4(c * (_Color.a * _Power * fade * (1.0 - SwFogAmount(i.posWS, _WorldSpaceCameraPos))), 0);
            }
            ENDHLSL
        }
    }
}
