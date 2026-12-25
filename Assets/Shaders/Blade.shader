// Swords: worn steel, bronze, jade and ice. Metal shows the sky of the arena. Cut lines burn in the colour of the owner's qi (_Qi),
// brighter the harder the blade strives (_Charge). Pictures are laid on from three sides of the model, so it needs no UVs.
Shader "MindSea/Blade"
{
    Properties
    {
        [NoScaleOffset] _Sky ("Sky photograph", 2D) = "grey" {}
        [NoScaleOffset] _Mask2D ("Shade, roughness", 2D) = "grey" {}
        [NoScaleOffset] [Normal] _Normal2D ("Normal", 2D) = "bump" {}
        _Color ("Colour", Color) = (0.4, 0.4, 0.4, 1)
        _Metal ("Metal", Range(0, 1)) = 1
        _Smooth ("Smoothness", Range(0, 1)) = 0.6
        _Worn ("Worn", Range(0, 1)) = 0.5
        _Relief ("Relief", Float) = 0.6
        _Size ("Metres per tile", Float) = 0.35
        _Lit ("Burns with qi", Range(0, 1)) = 0
        _Clear ("Light inside", Range(0, 1)) = 0
        _Qi ("Qi", Color) = (0.6, 0.7, 0.75, 1)
        _Charge ("Charge", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Air.hlsl"

        TEXTURE2D(_Mask2D); TEXTURE2D(_Normal2D); SAMPLER(sampler_Mask2D);
        CBUFFER_START(UnityPerMaterial)
            half4 _Color, _Qi;
            half _Metal, _Smooth, _Worn, _Relief, _Lit, _Clear, _Charge;
            float _Size;
        CBUFFER_END

        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 at : TEXCOORD2; float3 facing : TEXCOORD3; };

        Varyings Vertex(Attributes i)
        {
            Varyings o;
            o.world = TransformObjectToWorld(i.position.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(i.normal);
            o.at = i.position.xyz;
            o.facing = i.normal;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 Fragment(Varyings i) : SV_Target
            {
                float3 p = i.at / _Size, w = pow(abs(normalize(i.facing)), 4);
                w /= w.x + w.y + w.z;
                half3 mask = SAMPLE_TEXTURE2D(_Mask2D, sampler_Mask2D, p.zy).rgb * w.x + SAMPLE_TEXTURE2D(_Mask2D, sampler_Mask2D, p.xz).rgb * w.y + SAMPLE_TEXTURE2D(_Mask2D, sampler_Mask2D, p.xy).rgb * w.z;
                half3 a = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2D, sampler_Mask2D, p.zy), _Relief), b = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2D, sampler_Mask2D, p.xz), _Relief), c = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2D, sampler_Mask2D, p.xy), _Relief);
                float3 bumped = i.facing + float3(0, a.y, a.x) * w.x + float3(b.x, 0, b.y) * w.y + float3(c.x, c.y, 0) * w.z;
                float3 normal = normalize(TransformObjectToWorldNormal(normalize(bumped)));
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);

                half stain = saturate((mask.r - 0.42) * 2.6);                    // where years have left a skin on it
                half worn = _Worn * (1 - stain);
                half3 albedo = _Color.rgb * lerp(1, 0.35 + 1.1 * stain, _Worn);
                half smooth = _Smooth * lerp(1, 0.45, worn), metal = _Metal * lerp(1, 0.55, worn);

                InputData input = (InputData)0;
                input.positionWS = i.world;
                input.positionCS = i.clip;
                input.normalWS = normal;
                input.viewDirectionWS = view;
                input.shadowCoord = TransformWorldToShadowCoord(i.world);
                input.bakedGI = SampleSH(normal);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                input.shadowMask = 1;
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = smooth;
                surface.metallic = metal;
                surface.occlusion = 1;
                surface.alpha = 1;
                half3 color = UniversalFragmentPBR(input, surface).rgb;

                Light sun = GetMainLight();
                half across = 1 - saturate(dot(normal, view)), sheen = pow(across, 5);
                half3 shine = lerp(0.04, albedo, metal);
                shine += (max(smooth, shine) - shine) * sheen;
                float3 back = reflect(-view, normal);
                // Below the horizon there is only dark stone.
                half3 around = SkyColor(float3(back.x, abs(back.y), back.z), sun.direction, lerp(8, 3, smooth)) * lerp(0.35, 1, smoothstep(-0.25, 0.1, back.y));
                color += around * shine * lerp(0.7, 1.7, smooth);

                // Qi: inside clear things, along every edge, and burning in the lines cut into the blade.
                half3 qi = pow(max(_Qi.rgb, 0.001), 0.8);
                color += qi * _Clear * (0.10 + 0.55 * _Charge) * (0.35 + across);
                color += qi * pow(across, 2.5) * (0.06 + 0.5 * _Charge) * (1 - _Lit);
                half beat = 0.85 + 0.15 * sin(_Time.y * 3 + i.at.y * 9);
                color = lerp(color, lerp(qi, pow(max(_Qi.rgb, 0.001), 0.4), 0.35 + 0.5 * _Charge) * (1.1 + 3.2 * _Charge) * beat, _Lit);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Cast
            #pragma fragment Nothing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Cast(Attributes i) : SV_POSITION
            {
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(i.position.xyz), TransformObjectToWorldNormal(i.normal), _LightDirection)));
            }
            half4 Nothing() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Depth
            half Depth(Varyings i) : SV_Target { return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Normals
            half4 Normals(Varyings i) : SV_Target { return half4(normalize(i.normal), 0); }
            ENDHLSL
        }
    }
}
