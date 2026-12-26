// The seal a field stands on: a ring of trigrams with a sign for what the field does, drawn on a flat quad inside the ball.
// The sign turns, the trigrams stay. Under a field that weighs down the stone darkens.
Shader "MindSea/Field Seal"
{
    Properties
    {
        _Seals ("Drawings, four across and two down", 2D) = "black" {}
        _Color ("Color", Color) = (0.3, 0.8, 1, 1)
        _Strength ("Strength", Float) = 1
        _Left ("What is left", Range(0, 1)) = 1
        [HideInInspector] _Other ("Middle and radius of the other field", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Split ("Plane between the two, toward this one", Vector) = (0, 1, 0, 0)
        [HideInInspector] _Which ("Which drawing", Float) = 7
        [HideInInspector] _Turn ("Turned by", Float) = 0
        [HideInInspector] _Flip ("Mirrored", Float) = 1
        [HideInInspector] _Dark ("Darkens", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-11" "RenderType" = "Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Seals); SAMPLER(sampler_Seals);
            CBUFFER_START(UnityPerMaterial)
                float4 _Seals_ST;
                half4 _Color;
                float4 _Other, _Split;
                float _Strength, _Left, _Which, _Turn, _Flip, _Dark;
            CBUFFER_END

            struct Varyings { float4 clip : SV_POSITION; float2 at : TEXCOORD0; float3 world : TEXCOORD1; };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(position.xyz);
                o.at = position.xy * 2;
                o.world = TransformObjectToWorld(position.xyz);
                return o;
            }

            // Where two fields lie over each other each keeps its drawing on its own side of the line between them.
            float Mine(float3 p)
            {
                if (_Other.w <= 0) return 1;
                float inside = smoothstep(0.05, -0.15, length(p - _Other.xyz) - _Other.w);
                return lerp(1, smoothstep(-0.12, 0.12, dot(p, _Split.xyz) - _Split.w) * 0.94 + 0.06, inside);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float r = length(i.at), c, s;
                clip(1 - r);
                sincos(_Turn, s, c);
                float2 turned = float2(i.at.x * c - i.at.y * s, i.at.x * s + i.at.y * c) * float2(_Flip, 1), at = r < 0.785 ? turned : i.at;
                float2 cell = float2(fmod(_Which, 4), 1 - floor(_Which / 4)), size = float2(0.25, 0.5);
                half ink = SAMPLE_TEXTURE2D_GRAD(_Seals, sampler_Seals, (at * 0.5 + 0.5 + cell) * size, ddx(i.at) * 0.5 * size, ddy(i.at) * 0.5 * size).a;
                // It burns away round the ring as the field runs out.
                float round = frac(atan2(i.at.x, i.at.y) / TWO_PI + 1);
                ink *= lerp(0.25, 1, smoothstep(0, 0.03, _Left * 1.03 - round));
                ink *= Mine(i.world);
                half dark = _Dark * smoothstep(1, 0.55, r) * 0.45 * saturate(_Left * 3);
                half3 light = lerp(_Color.rgb, pow(max(_Color.rgb, 0.001), 0.4), 0.3 * ink) * ink * _Strength;
                return half4(light, saturate(ink * 0.55 * _Strength + dark));
            }
            ENDHLSL
        }
    }
}
