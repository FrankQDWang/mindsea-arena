// The soft shadow and the lashes of the upper lid, lying on the eye. Vertex colour r = how dark.
Shader "MindSea/Lid"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-400" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 clip : SV_POSITION; half dark : TEXCOORD0; };

            Varyings Vertex(float4 position : POSITION, half4 color : COLOR)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(position.xyz);
                o.dark = color.r;
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target { return half4(0.006, 0.004, 0.0035, i.dark); }
            ENDHLSL
        }
    }
}
