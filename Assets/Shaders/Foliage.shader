// Cut-out needles and grass that bend in the wind and let the low sun through. Vertex colour b: how far a point bends.
Shader "MindSea/Foliage"
{
    Properties
    {
        [NoScaleOffset] _Leaf ("Picture", 2D) = "white" {}
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Through ("Light let through", Range(0, 2)) = 0.8
        _Wind ("Bend in the wind, metres", Float) = 0.12
        _Cut ("Cut", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Way.hlsl"
        #pragma multi_compile_fragment _ _NEAR_EDGE
        TEXTURE2D(_Leaf); SAMPLER(sampler_Leaf);
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float4 _Leaf_TexelSize;
            half _Through, _Wind, _Cut;
        CBUFFER_END

        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; };

        float3 Bent(float3 world, float amount)
        {
            float gust = 0.55 + 0.45 * sin(_Time.y * 0.7 - world.x * 0.12 - world.z * 0.07);
            float flutter = sin(_Time.y * 2.6 + world.x * 1.7 + world.z * 2.1) * 0.35 + sin(_Time.y * 5.3 + world.x * 4.1 - world.z * 3.3) * 0.12;
            return world + float3(1, -0.12, 0.45) * (_Wind * amount * (gust + flutter));
        }

        Varyings Vertex(Attributes i)
        {
            Varyings o;
            o.world = Bent(TransformObjectToWorld(i.position.xyz), i.color.b);
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(i.normal);
            o.uv = i.uv;
            return o;
        }

        // Keeps thin needles from fading away with distance.
        half Cover(float2 uv)
        {
            half a = SAMPLE_TEXTURE2D(_Leaf, sampler_Leaf, uv).a;
            float2 texel = uv * 512;
            float level = max(0, 0.5 * log2(max(dot(ddx(texel), ddx(texel)), dot(ddy(texel), ddy(texel)))));
            return a * (1 + level * 0.28);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Fragment(Varyings i) : SV_Target
            {
                MakeWay(i.world, i.clip.xy);
                half a = Cover(i.uv);
                a = saturate((a - _Cut) / max(fwidth(a), 0.001) + 0.5);
                clip(a - 0.01);
                half3 albedo = SAMPLE_TEXTURE2D(_Leaf, sampler_Leaf, i.uv).rgb * _Tint.rgb;
                float3 view = GetWorldSpaceNormalizeViewDir(i.world), n = normalize(i.normal);
                n = normalize(n * (dot(n, view) < 0 ? -1 : 1) + float3(0, 0.8, 0));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 light = sun.color * sun.shadowAttenuation;
                half facing = saturate(dot(n, sun.direction) * 0.6 + 0.4) * 0.5;
                half through = pow(saturate(dot(-view, sun.direction)), 4) * _Through;
                return half4(albedo * (light * (facing + through) + SampleSH(n)), a);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Cast
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings Cast(Attributes i)
            {
                Varyings o = Vertex(i);
                o.clip = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.world, o.normal, _LightDirection)));
                return o;
            }
            half4 Fragment(Varyings i) : SV_Target { clip(Cover(i.uv) - _Cut); return 0; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half Fragment(Varyings i) : SV_Target { MakeWay(i.world, i.clip.xy); clip(Cover(i.uv) - _Cut); return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half4 Fragment(Varyings i) : SV_Target { MakeWay(i.world, i.clip.xy); clip(Cover(i.uv) - _Cut); return half4(normalize(i.normal), 0); }
            ENDHLSL
        }
    }
}
