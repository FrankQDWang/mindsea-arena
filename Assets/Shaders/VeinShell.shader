// The edge of the spirit vein: a thin dome, brightest where it is seen at a slant and where it meets the floor.
// Only the foot takes the holder's colour. A coloured dome would hide a blade of the same colour behind it.
Shader "MindSea/Vein Shell"
{
    Properties
    {
        _Color ("Color", Color) = (0.55, 0.95, 0.75, 1)
        _Strength ("Strength", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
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
                float _Strength;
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
                float slant = 1 - abs(dot(normalize(i.normal), normalize(GetWorldSpaceViewDir(i.world))));
                float edge = pow(slant, 5);
                float flow = 0.75 + 0.25 * sin(i.world.y * 4 - _Time.y * 2 + sin(atan2(i.world.z, i.world.x) * 3 + _Time.y));
                float foot = exp(-max(i.world.y, 0) * 2.2);
                half3 color = lerp(half3(0.88, 0.95, 0.97), _Color.rgb * 1.3, saturate(foot * 1.6));
                return half4(color, saturate((edge * 0.13 + foot * 0.30) * flow * _Strength));
            }
            ENDHLSL
        }
    }
}
