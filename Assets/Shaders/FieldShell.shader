// The edge of a field: a thin ball in the colour of whoever raised it, bright where it is seen at a slant and where it
// meets the floor. The middle stays clear, so that blades inside can be seen. It wears through as the field runs out.
Shader "MindSea/Field Shell"
{
    Properties
    {
        _Color ("Color", Color) = (0.3, 0.8, 1, 1)
        _Strength ("Strength", Float) = 1
        _Left ("What is left", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-9" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Strength, _Left;
            CBUFFER_END

            struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };

            Varyings Vertex(float4 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position.xyz);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float slant = 1 - abs(dot(n, normalize(GetWorldSpaceViewDir(i.world))));
                float t = _Time.y;
                float weave = 0.5 + 0.17 * (sin(n.x * 9 + t * 1.3 + 2 * sin(n.y * 5 - t)) + sin(n.y * 11 - t * 1.1 + 2 * sin(n.z * 6)) + sin(n.z * 10 + t * 0.9));
                float whole = smoothstep(weave - 0.12, weave + 0.04, _Left * 1.15);
                float edge = pow(slant, 5), foot = exp(-max(i.world.y, 0) * 7);
                float alpha = (edge * (0.45 + 0.35 * weave) + foot * 0.55 + 0.012) * whole * _Strength;
                return half4(lerp(_Color.rgb, 1, edge * 0.35) * 1.4, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
