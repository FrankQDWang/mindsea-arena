// A thing made of qi that has a real body, such as the great palm: clear in the middle, bright where the surface turns away,
// with qi flowing through it. As it fades it is torn to wisps. The second texture coordinate is the height, the wrist dissolves by it.
Shader "MindSea/Spirit"
{
    Properties
    {
        _Bright ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half _Bright;
        CBUFFER_END

        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
        struct Varyings { float4 clip : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; float3 normal : TEXCOORD2; };

        Varyings Vertex(Attributes i)
        {
            Varyings o;
            o.world = TransformObjectToWorld(i.position.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(i.normal);
            o.color = i.color;
            o.uv = i.uv;
            return o;
        }

        float Hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float Noise(float3 p)
        {
            float3 i = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
        }

        // What is left of the surface here: below 0 it is torn away.
        float Left(Varyings i)
        {
            float3 p = i.world * 2.6 + float3(0.4, -1.6, 0.6) * _Time.y;
            float n = Noise(p * float3(1, 0.55, 1)) * 0.55 + Noise(p * 2.9 + 5) * 0.45;
            float whole = min(i.color.a, smoothstep(0.02, 0.42, i.uv.y));
            return whole * 1.15 - n;
        }
        ENDHLSL

        // First the nearest surface alone, or the far side of the hand would show through it and flatten it.
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half4 Fragment(Varyings i) : SV_Target { clip(Left(i)); return 0; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half4 Fragment(Varyings i) : SV_Target
            {
                float left = Left(i);
                clip(left);
                float3 n = normalize(i.normal), view = GetWorldSpaceNormalizeViewDir(i.world);
                half facing = saturate(dot(n, view)), edge = pow(1 - facing, 2.2);
                half lit = saturate(dot(n, normalize(_MainLightPosition.xyz + float3(0, 0.6, 0))) * 0.5 + 0.5);
                half vein = smoothstep(0.52, 0.72, Noise(i.world * float3(3.2, 1.1, 3.2) + float3(0, -2.2, 0) * _Time.y));
                half burning = 1 - smoothstep(0, 0.10, left);           // the torn edge glows
                half3 tint = i.color.rgb;
                half3 deep = pow(max(tint, 0.001), 1.7) * lerp(0.06, 1.0, lit * lit), hot = lerp(pow(max(tint, 0.001), 0.62), 1, 0.12) * 1.9;
                half heat = saturate(edge * 0.95 + vein * 0.22 + burning * 0.8);
                half cover = saturate(0.66 + edge * 0.30);
                return half4(lerp(deep, hot, heat) * _Bright, 1) * cover;
            }
            ENDHLSL
        }
    }
}
