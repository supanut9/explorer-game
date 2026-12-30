// Butterflies, dragonflies, fish, far birds and mantas. One draw call per kind: the instances come from a buffer that
// the crowd jobs fill, and the bodies are moved here in the vertex shader. Vertex colour: r baked shade, g random tint
// per piece, a how much this part moves. TEXCOORD0 holds the colour of the material slot, CrowdMesh.cs bakes it in.
Shader "Stillwind/Critter"
{
    Properties
    {
        [Enum(Fish,0,Butterfly,1,Bird,2,Manta,3)] _Kind ("Moves like a", Float) = 0
        _Size ("Half size of the model (set by code)", Vector) = (0.1, 0.1, 0.2, 0)
        _Vary ("Difference between pieces", Range(0, 1)) = 0.6
        _Through ("Light shining through the wings", Range(0, 1)) = 0
        _Wet ("Shine under water", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _PaletteA ("Colour A", Color) = (1, 1, 1, 1)
        _PaletteB ("Colour B", Color) = (1, 1, 1, 1)
        _PaletteC ("Colour C", Color) = (1, 1, 1, 1)
        _PaletteD ("Colour D", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #pragma target 4.5
        #include "Assets/Art/Shaders/SwLighting.hlsl"

        struct Critter
        {
            float3 at;
            float scale;
            float4 turn;    // quaternion
            float4 anim;    // x phase 0..1, y strength, z this one's own number 0..1, w wing angle or bend of the body
        };
        StructuredBuffer<Critter> _Critters;
        float _First;       // where this draw begins in the buffer

        CBUFFER_START(UnityPerMaterial)
            float4 _Size;
            half4 _PaletteA, _PaletteB, _PaletteC, _PaletteD;
            float _Kind;
            half _Vary, _Through, _Wet;
        CBUFFER_END

        struct Attributes
        {
            float3 position : POSITION;
            float3 normal : NORMAL;
            half4 color : COLOR;
            float4 slot : TEXCOORD0;    // rgb colour of the slot, a 1 where the animal's own colour goes
        };

        float3 Turned(float4 q, float3 v)
        {
            float3 t = 2.0 * cross(q.xyz, v);
            return v + q.w * t + cross(q.xyz, t);
        }

        void Swim(inout float3 p, inout float3 n, float mask, float4 anim)
        {
            // A wave that runs from the head to the tail and grows on the way.
            float k = 2.5 / _Size.z, wave = anim.x * 2.0 * SW_PI + p.z * k, reach = anim.y * _Size.z * 0.42;
            float slope = reach * (cos(wave) * k * mask - sin(wave) * mask / _Size.z) - anim.w * mask;
            p.x += sin(wave) * mask * reach + anim.w * mask * _Size.z * 0.8;
            n = normalize(float3(n.x - n.z * slope, n.y, n.z + n.x * slope));
        }

        void Flutter(inout float3 p, inout float3 n, float mask, float4 anim)
        {
            // Stiff wings that turn around the back. The hind pair follows a little later.
            float wing = smoothstep(0.075, 0.13, mask), side = p.x < 0.0 ? -1.0 : 1.0;
            float beat = sin(anim.x * 2.0 * SW_PI - (p.z < 0.0 ? 0.55 : 0.0)) * anim.y;
            float a = side * (anim.w + beat) * wing, s = sin(a), c = cos(a), hinge = _Size.y * 0.35;
            p = float3(p.x * c - (p.y - hinge) * s * wing, lerp(p.y, p.x * s + (p.y - hinge) * c + hinge, wing), p.z);
            n = float3(n.x * c - n.y * s, n.x * s + n.y * c, n.z);
            p.y -= beat * _Size.x * 0.1;        // the body rides against the beat
        }

        void Soar(inout float3 p, inout float3 n, float mask, float4 anim)
        {
            // Down with open wings, up with bent ones. The hand comes after the arm.
            float t = anim.x * 2.0 * SW_PI, side = p.x < 0.0 ? -1.0 : 1.0;
            float lift = sin(t - mask * 1.15) * anim.y, fold = saturate(cos(t - 0.4)) * anim.y * mask;
            float rise = (lift * 0.62 + 0.10 - 0.16 * mask) * mask;
            p.y += rise * _Size.x - lift * 0.05 * _Size.x;
            p.x *= 1.0 - 0.24 * fold - 0.12 * abs(lift) * mask;
            p.z -= 0.16 * fold * _Size.x;
            n = normalize(float3(n.x - side * n.y * (lift * 0.8 + 0.1), n.y, n.z));
        }

        void Glide(inout float3 p, inout float3 n, float mask, float4 anim)
        {
            // Long slow waves from the shoulders to the tips, and a tail that trails behind.
            float t = anim.x * 2.0 * SW_PI, side = p.x < 0.0 ? -1.0 : 1.0, out_ = abs(p.x) / _Size.x;
            float lift = sin(t - out_ * 1.7) * anim.y;
            p.y += (lift * 0.42 + 0.06) * mask * _Size.x;
            p.x *= 1.0 - 0.14 * abs(lift) * mask;
            float tail = saturate((-p.z / _Size.z - 0.45) * 2.0) * (1.0 - saturate(abs(p.x) / (_Size.x * 0.2)));
            p.x += (sin(t * 0.6 + p.z * 2.2) * 0.05 + anim.w * 0.5) * tail * tail * _Size.z;
            n = normalize(float3(n.x - side * n.y * lift * saturate(mask * 2.0) * 0.7, n.y, n.z));
        }

        Critter Place(uint id, inout float3 p, inout float3 n, float mask)
        {
            Critter a = _Critters[id + (uint)(_First + 0.5)];
            if (_Kind < 0.5) Swim(p, n, mask, a.anim);
            else if (_Kind < 1.5) Flutter(p, n, mask, a.anim);
            else if (_Kind < 2.5) Soar(p, n, mask, a.anim);
            else Glide(p, n, mask, a.anim);
            p = a.at + Turned(a.turn, p * a.scale);
            n = Turned(a.turn, n);
            return a;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                nointerpolation half4 slot : TEXCOORD2;
                half4 shade : TEXCOORD3;    // r baked shade, g piece, b wing, a own number
            };

            Varyings Vert(Attributes v, uint id : SV_InstanceID)
            {
                Varyings o;
                float3 p = v.position, n = v.normal;
                Critter a = Place(id, p, n, v.color.a);
                o.positionWS = p;
                o.normalWS = (half3)n;
                o.positionCS = TransformWorldToHClip(p);
                o.slot = (half4)v.slot;
                o.shade = half4(v.color.r, v.color.g, smoothstep(0.08, 0.2, v.color.a), a.anim.z);
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                half3 own = i.shade.a < 0.25 ? _PaletteA.rgb : i.shade.a < 0.5 ? _PaletteB.rgb : i.shade.a < 0.75 ? _PaletteC.rgb : _PaletteD.rgb;
                half3 col = i.slot.rgb * lerp(half3(1, 1, 1), own, i.slot.a);
                half v = i.shade.g - 0.5 + (frac(i.shade.a * 7.3) - 0.5) * 0.35;
                col *= 1.0 + v * 0.42 * _Vary;
                col *= lerp(half3(0.62, 0.64, 0.74), half3(1, 1, 1), i.shade.r);

                half3 n = normalize(i.normalWS);
                SwSurface s = SwNewSurface(col, front ? n : -n);
                s.occlusion = i.shade.r;
                s.wrap = 0.35;
                s.smoothness = lerp(0.15, 0.55, _Wet);
                s.through = col * (_Through * i.shade.b);
                if (_Wet > 0.0)
                {
                    float level = i.positionWS.y > 16.0 ? _SwIsland.w : 0.0;
                    s.emission = col * SwCaustics(i.positionWS, level) * _Wet * saturate(s.normal.y * 0.7 + 0.45);
                }
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 c = SwShade(s, i.positionWS, V, GetNormalizedScreenSpaceUV(i.positionCS));
                return half4(SwFogged(c, i.positionWS), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Vert(Attributes v, uint id : SV_InstanceID) : SV_POSITION
            {
                float3 p = v.position, n = v.normal;
                Place(id, p, n, v.color.a);
                return SwShadowClip(p, n);
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Vert(Attributes v, uint id : SV_InstanceID) : SV_POSITION
            {
                float3 p = v.position, n = v.normal;
                Place(id, p, n, v.color.a);
                return TransformWorldToHClip(p);
            }

            half4 Frag(float4 at : SV_POSITION) : SV_Target { return at.z; }
            ENDHLSL
        }
    }
}
