// The spirit vein's circle on the floor. Two arcs outside it fill up with the time each side has held it.
Shader "MindSea/Vein Floor"
{
    Properties
    {
        _Color ("Color", Color) = (0.55, 0.95, 0.75, 1)
        _Radius ("Radius", Float) = 3
        _ColorA ("Side A", Color) = (0.15, 0.8, 1, 1)
        _ColorB ("Side B", Color) = (1, 0.38, 0.1, 1)
        _Held ("Held by A and B, 0 to 1", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _ColorA, _ColorB;
                float4 _Held;
                float _Radius;
            CBUFFER_END

            struct Varyings { float4 clip : SV_POSITION; float2 at : TEXCOORD0; };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(position.xyz);
                o.clip = TransformWorldToHClip(world);
                o.at = world.xz - TransformObjectToWorld(float3(0, 0, 0)).xz;
                return o;
            }

            float Ring(float r, float radius, float halfWidth)
            {
                float soft = max(fwidth(r), 0.01);
                return 1 - smoothstep(halfWidth, halfWidth + soft, abs(r - radius));
            }

            half4 Over(half4 low, half4 high)
            {
                half a = high.a + low.a * (1 - high.a);
                return half4((high.rgb * high.a + low.rgb * low.a * (1 - high.a)) / max(a, 0.001), a);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float r = length(i.at);
                float turn = frac(atan2(i.at.x, i.at.y) / TWO_PI + 1);
                half4 c = half4(_Color.rgb, r < _Radius ? 0.03 + 0.20 * pow(r / _Radius, 7) : 0);
                c = Over(c, half4(_Color.rgb * 1.4, Ring(r, _Radius, 0.045)));
                for (int side = 0; side < 2; side++)
                {
                    float track = Ring(r, _Radius + 0.24 + 0.22 * side, 0.08);
                    float held = side == 0 ? _Held.x : _Held.y;
                    half4 color = side == 0 ? _ColorA : _ColorB;
                    c = Over(c, turn < held ? half4(color.rgb * 1.5, track) : half4(0.05, 0.07, 0.09, track * 0.35));
                }
                return c;
            }
            ENDHLSL
        }
    }
}
