// The photographed sky, graded, fading into haze at the horizon.
Shader "MindSea/Sky"
{
    Properties { [NoScaleOffset] _Sky ("Sky photograph", 2D) = "grey" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Pass
        {
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Air.hlsl"

            struct Varyings { float4 clip : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(position.xyz);
                o.dir = position.xyz;
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir), sun = normalize(_MainLightPosition.xyz);
                half3 c = SkyColor(dir, sun, 0);
                half low = exp(-max(dir.y, 0) * 9) * 0.85;
                if (dir.y < 0) low = 0.85;
                c = lerp(c, HazeColor(dir, sun), low);
                float disc = saturate(dot(dir, sun));
                c += half3(1.0, 0.72, 0.42) * (0.30 * pow(disc, 90) + 1.6 * smoothstep(0.99955, 0.99985, disc));
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
