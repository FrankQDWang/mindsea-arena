// Where a flying sword is above the stage: a small light on the stones straight below it, pointing the way the sword points.
Shader "MindSea/Sword Mark"
{
    Properties
    {
        _Qi ("Qi", Color) = (0.6, 0.7, 0.75, 1)
        [HideInInspector] _Power ("Power", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-5" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -2, -2
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Qi;
                half _Power;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; };
            struct Varyings { float4 clip : SV_POSITION; float2 at : TEXCOORD0; };

            Varyings Vertex(Attributes i)
            {
                Varyings o;
                o.at = i.position.xy * 2;
                o.clip = TransformObjectToHClip(i.position.xyz);
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float r = length(i.at), fine = fwidth(r);
                half ring = smoothstep(0.045 + fine, 0, abs(r - 0.62));
                // An arrowhead inside the ring.
                float2 p = float2(abs(i.at.x), i.at.y);
                float d = max(dot(p, normalize(float2(1, 0.42))) - 0.16, -(p.y + 0.30 - 0.55 * p.x));
                half head = smoothstep(fine, -fine, d);
                half pool = exp(-r * r * 5) * 0.35, dark = smoothstep(1, 0.55, r) * 0.30;
                half light = max(max(ring * 0.8, head), pool);
                half3 qi = pow(max(_Qi.rgb, 0.001), 0.85);
                return half4(qi * light * 1.25, saturate(light * 0.7 + dark)) * _Power;
            }
            ENDHLSL
        }
    }
}
