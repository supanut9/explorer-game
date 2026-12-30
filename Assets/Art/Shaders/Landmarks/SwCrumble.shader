// Rock that comes apart. It shades exactly like Stillwind/Prop and shares its properties, so a rock can change over unnoticed:
// first its stones drift apart (_Crack), then light shows in a net of cracks and one chip after the other shrinks away between them (_Dissolve).
Shader "Stillwind/Landmarks/Crumble"
{
    Properties
    {
        _Tint ("Colour", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _BaseMap ("Texture (rgb) height (a)", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Normal (rg) smooth (b) shade (a)", 2D) = "grey" {}
        _Tiling ("Repeats per metre", Float) = 1
        _TexGain ("Texture brightness fix", Float) = 1
        _TexStrength ("Texture strength", Range(0, 1)) = 0.8
        _NormalStrength ("Bump strength", Range(0, 2)) = 1
        _Smooth ("Smoothness", Range(0, 1)) = 0.3
        _Metal ("Metal", Range(0, 1)) = 0
        _Vary ("Piece variation", Range(0, 1)) = 0.5
        _Edge ("Worn edges", Range(0, 1)) = 0.4
        _Moss ("Moss on top", Range(0, 1)) = 0
        [HDR] _Glow ("Glow", Color) = (0, 0, 0, 0)
        _Through ("Light through", Range(0, 1)) = 0
        _Wrap ("Softness", Range(0, 1)) = 0.12
        [Toggle] _SwapUV ("Turn grain", Float) = 0
        _Outdoors ("Weather", Range(0, 1)) = 1
        _Crack ("Stones apart, metres", Float) = 0
        _Dissolve ("Eaten away", Range(0, 1)) = 0
        [HDR] _Rim ("Glowing edge", Color) = (1.1, 1.9, 1.75, 1)
        _Away ("Centre they leave (xyz), chips in one metre of the model (w)", Vector) = (0, 0, 0, 0.5)
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"
        TEXTURE2D(_BaseMap); TEXTURE2D(_NormalMap);
        SAMPLER(sampler_TrilinearRepeat_Aniso4);
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint, _Glow, _Rim;
            float4 _Away;
            float _Tiling, _TexGain, _TexStrength, _NormalStrength, _Smooth, _Metal, _Vary, _Edge, _Moss, _Through, _Wrap, _SwapUV, _Outdoors, _Crack, _Dissolve;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Crumble"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3; float3 rest : TEXCOORD4; float3 chip : TEXCOORD5; half4 color : COLOR;
            };

            // Broken stone: how far it is from here to the next crack (0 on it, about 0.8 inside a chip), and three random numbers for the chip.
            float Chip(float3 p, out float3 own)
            {
                float3 c = floor(p), f = p - c;
                float near = 9, next = 9;
                own = 0;
                UNITY_UNROLL for (int i = 0; i < 27; i++)
                {
                    float3 g = float3(i % 3, (i / 3) % 3, i / 9) - 1.0;
                    float3 q = frac((c + g) * float3(0.1031, 0.1030, 0.0973));
                    q += dot(q, q.yxz + 33.33);
                    float3 h = frac((q.xxy + q.yxx) * q.zyx), d = g + 0.1 + 0.8 * h - f;
                    float s = dot(d, d);
                    if (s < near) { next = near; near = s; own = h; }
                    else next = min(next, s);
                }
                return sqrt(next) - sqrt(near);
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.rest = TransformObjectToWorld(v.positionOS.xyz);
                // every stone of the model was baked with its own tint, so the tint tells the stones apart
                float3 r = SwHash3(floor(v.color.g * 255.0 + 0.5).xx * float2(1.7, 3.1) + 5.0);
                float3 out_ = normalize(o.rest - _Away.xyz + 0.01);
                float3 go = (out_ * (0.4 + r.x) + float3(r.y - 0.5, 0.35 + r.z, r.z - 0.5) * 0.8) * _Crack;
                go.y += 0.03 * _Crack * _Crack * (0.5 + r.y);
                o.posWS = o.rest + go;
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
                o.uv = (_SwapUV > 0.5 ? v.uv.yx : v.uv) * _Tiling;
                o.color = v.color;
                o.chip = v.positionOS.xyz * max(_Away.w, 0.05);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 bent = i.chip + 0.55 * (SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, i.chip.xy * 0.21 + i.chip.z * 0.13, 0).rgb - 0.5), own;
                float inside = Chip(bent, own), go = saturate(_Dissolve * 1.9 - 0.9 * (0.6 * own.x + 0.4 * i.color.g));
                half near = saturate(1.35 - length(fwidth(i.chip)) * 14.0);                                          // from far away a crack is thinner than a pixel
                float gone = 0.045 * near * smoothstep(0.0, 0.12, _Dissolve) + go * go * 1.05;
                clip(inside - gone + 1e-4);
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_TrilinearRepeat_Aniso4, i.uv);
                half4 n = SAMPLE_TEXTURE2D(_NormalMap, sampler_TrilinearRepeat_Aniso4, i.uv);
                half3 N = normalize(i.normalWS) * (IS_FRONT_VFACE(face, 1.0, -1.0));
                half3 T = normalize(i.tangentWS.xyz + half3(1e-4, 0, 0));
                half3 B = cross(N, T) * i.tangentWS.w;
                half3 t = SwUnpack(n, _NormalStrength);
                half3 nrm = normalize(T * t.x + B * t.y + N * t.z + (own - 0.5) * (1.3 * go));                       // loose chips tip over

                half shade = i.color.r, piece = i.color.g, worn = i.color.b;
                half3 col = _Tint.rgb * lerp(half3(1, 1, 1), a.rgb * _TexGain, _TexStrength);
                half v = piece - 0.5;
                col *= 1.0 + v * 0.42 * _Vary;
                col = lerp(col, col * half3(1.10, 1.0, 0.86), saturate(v * 2.0) * _Vary);
                col = lerp(col, col * half3(0.92, 1.0, 1.10), saturate(-v * 2.0) * _Vary);
                col = lerp(col, col * 1.32 + 0.035, worn * _Edge * (0.55 + 0.45 * a.a));
                col *= lerp(half3(0.62, 0.64, 0.74), half3(1, 1, 1), shade);

                half hidden = IS_FRONT_VFACE(face, 0.0, 1.0);                                                      // the inside of the shell is dark and quiet
                col *= 1.0 - 0.62 * hidden;
                SwSurface s = SwNewSurface(col, nrm);
                s.smoothness = saturate(_Smooth * (0.55 + 0.9 * n.b));
                s.metallic = _Metal;
                s.occlusion = shade * lerp(1.0, n.a, 0.7 * _TexStrength);
                s.wrap = _Wrap;
                s.through = col * _Through;
                if (_Moss > 0.01)
                {
                    half m = SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, i.rest.xz * 0.11 + i.rest.y * 0.05, 0).b;
                    half up = smoothstep(0.45, 0.85, nrm.y + (m - 0.5) * 0.7 + (a.a - 0.5) * 0.3) * _Moss;
                    s.albedo = lerp(s.albedo, lerp(half3(0.13, 0.21, 0.045), half3(0.30, 0.36, 0.09), m) * (0.7 + 0.6 * a.a), up);
                    s.smoothness *= 1.0 - up * 0.8;
                }
                SwWeathered(s, i.posWS, _Outdoors * saturate(shade * 1.6 - 0.4));
                half edge = smoothstep(0.075, 0.0, inside - gone) * saturate(_Dissolve * 10.0) * (0.15 + 0.85 * near) * (1.0 - 0.9 * hidden);
                s.emission = _Glow.rgb * _Glow.a + _Rim.rgb * edge;
                half3 c = SwShade(s, i.posWS, GetWorldSpaceNormalizeViewDir(i.posWS), GetNormalizedScreenSpaceUV(i.positionCS));
                return half4(SwFogged(c, i.posWS), 1);
            }
            ENDHLSL
        }
    }
}
