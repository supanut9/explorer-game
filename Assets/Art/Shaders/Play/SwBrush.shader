// Lays brush strokes onto a canvas texture. Each card is one stroke: it takes its colour from the picture under it and follows the edges there.
// Alpha collects the thickness of the paint. Drawn by PaintingEasel straight into a render texture, without a camera.
Shader "Stillwind/Play/Brush"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Strokes"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Art/Shaders/SwLighting.hlsl"
            TEXTURE2D(_Picture);
            float4 _Strokes; // x number of the first, y how many now, z how many in this layer, w rows of the way the hand takes
            float4 _Brush;   // x half length and y half width in canvas heights, z scatter, w 1: only where something is to be seen
            struct Attributes { float2 uv : TEXCOORD0; float2 card : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation half4 paint : TEXCOORD1; };

            half3 Seen(float2 uv, half open)
            {
                half3 c = min(SAMPLE_TEXTURE2D_LOD(_Picture, sampler_LinearClamp, uv, 0).rgb, 12.0) * open;
                return c * 1.25 / (1.0 + c * 0.55); // the sky has to fit into a tube of paint
            }

            // How far the painter opens the eyes: a night is painted lighter than it is, or nobody would see the picture.
            half Open()
            {
                half sum = 0.0;
                for (uint i = 0u; i < 12u; i++) sum += dot(min(SAMPLE_TEXTURE2D_LOD(_Picture, sampler_LinearClamp, float2((i % 4u) + 0.5, (i / 4u) + 0.5) * float2(0.25, 0.3333), 0).rgb, 2.0), half3(0.3, 0.58, 0.12));
                return clamp(0.34 / (sum / 12.0 + 0.004), 0.85, 7.0);
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float id = _Strokes.x + v.card.x, on = step(v.card.x, _Strokes.y - 0.5);
                float2 h = SwHash2(float2(id, _Strokes.w * 17.0)), g = SwHash2(float2(id * 1.7 + 3.1, 9.2 + _Strokes.w));
                // the hand goes to and fro and slowly down, the same as in PaintingEasel.Way
                float f = (id + 0.5) / _Strokes.z * _Strokes.w, row = floor(f), x = f - row;
                float2 c = float2(fmod(row, 2.0) > 0.5 ? 1.0 - x : x, 1.0 - f / _Strokes.w) + (h - 0.5) * 2.0 * _Brush.z;
                c = clamp(c, 0.004, 0.996);
                const float wide = 0.75; // canvas height over its width
                float2 e = float2(wide, 1.0) * max(_Brush.y * 1.3, 0.004);
                half open = Open();
                half3 m = Seen(c, open), l = Seen(c - float2(e.x, 0), open), r = Seen(c + float2(e.x, 0), open), d = Seen(c - float2(0, e.y), open), u = Seen(c + float2(0, e.y), open);
                float2 slope = float2(dot(r - l, half3(0.35, 0.5, 0.15)), dot(u - d, half3(0.35, 0.5, 0.15)));
                float edge = length(slope), drift = (SAMPLE_TEXTURE2D_LOD(_SwNoise, sampler_LinearRepeat, c * 0.45, 0).r - 0.5) * 3.0;
                float turn = lerp(drift, atan2(slope.y, slope.x) + 1.5708, saturate(edge * 14.0)) + (g.x - 0.5) * 0.55;
                float seen = lerp(1.0, saturate(edge * 9.0 - 0.18), _Brush.w);
                float2 size = _Brush.xy * (0.7 + 0.6 * h.yx) * on * seen, q = v.uv * size, s;
                sincos(turn, s.x, s.y);
                float2 at = c + float2(q.x * s.y - q.y * s.x, q.x * s.x + q.y * s.y) * float2(wide, 1.0);
                o.positionCS = float4(at * 2.0 - 1.0, 0.5, 1.0);
                #if UNITY_UV_STARTS_AT_TOP
                o.positionCS.y = -o.positionCS.y;
                #endif
                half3 col = (m * 2.0 + l + r + d + u) / 6.0;
                half grey = dot(col, half3(0.3, 0.58, 0.12));
                col = lerp(grey.xxx, col, 1.22) * (1.0 + (g.y - 0.5) * 0.20);
                col = lerp(col, col * half3(1.10, 1.0, 0.86), (h.x - 0.4) * 0.6); // no two loads of the brush are the same
                o.paint = half4(saturate(col), g.x);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                half hair = SAMPLE_TEXTURE2D(_SwNoise, sampler_LinearRepeat, float2(p.x * 0.05 + i.paint.a * 7.0, p.y * 0.55 + i.paint.a * 3.0)).r;
                half ends = 1.0 - smoothstep(0.62 + 0.3 * hair, 1.0, abs(p.x)), side = 1.0 - smoothstep(0.62, 0.98, abs(p.y) + (hair - 0.5) * 0.4);
                half cover = ends * side * lerp(0.62, 1.0, saturate(hair * 1.6 - 0.2));
                return half4(i.paint.rgb * (0.86 + 0.28 * hair), cover);
            }
            ENDHLSL
        }
    }
}
