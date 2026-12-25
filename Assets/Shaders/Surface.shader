// Stone, bark and earth from photographed surfaces, laid on from three sides, so models need no UVs.
// Vertex colour, where a model has it: r = which stone it is (its shade and where the picture is cut from it), g = open to the sky.
Shader "MindSea/Surface"
{
    Properties
    {
        [NoScaleOffset] _Color2D ("Colour", 2D) = "white" {}
        [NoScaleOffset] [Normal] _Normal2D ("Normal", 2D) = "bump" {}
        [NoScaleOffset] _Mask2D ("Hollows, roughness", 2D) = "white" {}
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Grey ("Greyness", Range(0, 1)) = 0
        _Size ("Metres per tile", Float) = 2
        _Relief ("Relief", Float) = 1
        _Shine ("Smoothness", Range(0, 2)) = 1
        _Vary ("Difference between stones", Range(0, 1)) = 0
        _Moss ("Growth on top", Range(0, 1)) = 0
        [NoScaleOffset] _MossColor2D ("Growth colour", 2D) = "white" {}
        _MossTint ("Growth tint", Color) = (1, 1, 1, 1)
        _MossSize ("Metres per tile of growth", Float) = 2
        _Wet ("Damp patches", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Way.hlsl"
        #pragma multi_compile_fragment _ _NEAR_EDGE

        TEXTURE2D(_Color2D); TEXTURE2D(_Normal2D); TEXTURE2D(_Mask2D); TEXTURE2D(_MossColor2D);
        SAMPLER(sampler_Color2D);

        CBUFFER_START(UnityPerMaterial)
            half4 _Tint, _MossTint;
            float _Size, _MossSize;
            half _Grey, _Relief, _Shine, _Vary, _Moss, _Wet;
        CBUFFER_END

        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; half4 color : COLOR; };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; half4 color : TEXCOORD2; };

        Varyings Vertex(Attributes i)
        {
            Varyings o;
            o.world = TransformObjectToWorld(i.position.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(i.normal);
            o.color = i.color;
            return o;
        }

        float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

        float Noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
        }

        float Clouds(float2 p) { return Noise(p) * 0.55 + Noise(p * 2.3 + 7) * 0.30 + Noise(p * 5.1 + 3) * 0.15; }

        struct Skin { half3 color; float3 normal; half hollow, rough; };

        // One look at the pictures per side that faces the pixel enough to count.
        Skin Wrap(float3 world, float3 normal, float id)
        {
            float3 p = world / _Size + id * float3(13.1, 7.7, 19.3);
            float3 w = pow(abs(normal), 6);
            w /= w.x + w.y + w.z;
            Skin s = (Skin)0;
            float3 dx = ddx(p), dy = ddy(p);
            #define SIDE(weight, uv, build) \
                if (weight > 0.02) { \
                    float2 at = p.uv, gx = dx.uv, gy = dy.uv; \
                    s.color += weight * SAMPLE_TEXTURE2D_GRAD(_Color2D, sampler_Color2D, at, gx, gy).rgb; \
                    half3 m = SAMPLE_TEXTURE2D_GRAD(_Mask2D, sampler_Color2D, at, gx, gy).rgb; \
                    s.hollow += weight * m.r; s.rough += weight * m.g; \
                    half3 t = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal2D, sampler_Color2D, at, gx, gy), _Relief); \
                    s.normal += weight * build; \
                }
            SIDE(w.x, zy, float3(0, t.y, t.x))
            SIDE(w.y, xz, float3(t.x, 0, t.y))
            SIDE(w.z, xy, float3(t.x, t.y, 0))
            s.normal = normalize(normal + s.normal);
            return s;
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
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 Fragment(Varyings i) : SV_Target
            {
                MakeWay(i.world, i.clip.xy);
                float3 flat = normalize(i.normal);
                float id = i.color.r;
                Skin s = Wrap(i.world, flat, id);

                half grey = dot(s.color, half3(0.30, 0.59, 0.11));
                half3 albedo = lerp(s.color, grey.xxx, _Grey) * _Tint.rgb;
                albedo *= 1 + (frac(id * 7.31) - 0.5) * _Vary;
                float broad = Clouds(i.world.xz * 0.23 + i.world.y * 0.11);
                albedo *= 0.72 + 0.56 * broad;                                      // no two places are equally dirty
                albedo *= lerp(0.45, 1, s.hollow);

                float top = saturate((s.normal.y - 0.45) * 2.2);
                float grown = _Moss * top * smoothstep(0.42, 0.62, Clouds(i.world.xz * 0.6 + 31) + (_Moss - 0.5) * 0.5 + (1 - s.hollow) * 0.3);
                half3 moss = SAMPLE_TEXTURE2D(_MossColor2D, sampler_Color2D, i.world.xz / _MossSize).rgb * _MossTint.rgb;
                albedo = lerp(albedo, moss, grown);

                float damp = _Wet * smoothstep(0.50, 0.66, Clouds(i.world.xz * 0.31 + 90)) * saturate(flat.y);
                half smooth = saturate((1 - s.rough) * _Shine) * (1 - grown);
                smooth = lerp(smooth, 0.70, damp * (1 - 0.5 * s.hollow * s.hollow));
                albedo *= 1 - 0.45 * damp;
                s.normal = normalize(lerp(s.normal, flat, damp * 0.7));

                InputData input = (InputData)0;
                input.positionWS = i.world;
                input.positionCS = i.clip;
                input.normalWS = s.normal;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.world);
                input.shadowCoord = TransformWorldToShadowCoord(i.world);
                input.bakedGI = SampleSH(s.normal);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                input.shadowMask = 1;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = smooth;
                surface.occlusion = lerp(0.35, 1, s.hollow);
                surface.alpha = 1;
                return half4(UniversalFragmentPBR(input, surface).rgb, 1);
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
                float3 world = TransformObjectToWorld(i.position.xyz), normal = TransformObjectToWorldNormal(i.normal);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world, normal, _LightDirection)));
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
            half Depth(Varyings i) : SV_Target { MakeWay(i.world, i.clip.xy); return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Normals
            half4 Normals(Varyings i) : SV_Target { MakeWay(i.world, i.clip.xy); return half4(normalize(i.normal), 0); }
            ENDHLSL
        }
    }
}
