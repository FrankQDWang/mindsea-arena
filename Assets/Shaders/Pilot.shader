// Cloth, leather, metal, skin and hair of the pilots. The models carry a UV in metres.
// Vertex colour: r = open to the light, g = distance from a worn edge (0 at the edge, 1 far from it).
// _Rim is a light from behind in the colour of the pilot's side. It is what makes a pilot stand out from dark hills.
Shader "MindSea/Pilot"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        [HDR] _Rim ("Rim light", Color) = (0, 0, 0, 0)
        [NoScaleOffset] _Mask2D ("Thread, roughness, hollows", 2D) = "grey" {}
        [NoScaleOffset] [Normal] _Normal2D ("Normal", 2D) = "bump" {}
        [NoScaleOffset] _Strand2D ("Strands of hair", 2D) = "white" {}
        [NoScaleOffset] _Fret2D ("Woven pattern", 2D) = "black" {}
        [NoScaleOffset] _Face2D ("Painted face", 2D) = "white" {}
        [NoScaleOffset] _FaceHeight2D ("Height of the painted face", 2D) = "grey" {}
        [NoScaleOffset] [Normal] _FaceNormal2D ("Pores and wrinkles", 2D) = "bump" {}
        _Painted ("1: painted face, 2: picture with all colours in it", Float) = 0
        _FretColor ("Pattern colour", Color) = (0, 0, 0, 0)
        _Size ("Metres per tile", Float) = 0.4
        _Relief ("Relief", Float) = 1
        _Thread ("Strength of the thread's shade", Range(0, 2)) = 1
        _Smooth ("Smoothness", Range(0, 1)) = 0.3
        _Metal ("Metal", Range(0, 1)) = 0
        _Fuzz ("Fuzz", Range(0, 2)) = 0
        _Through ("Light through it", Range(0, 2)) = 0
        _Torn ("Torn edges, metres", Range(0, 0.2)) = 0
        _Dust ("Dust and fading", Range(0, 1)) = 0
        _Hair ("Is hair", Range(0, 1)) = 0
        _Locks ("Red is how light a lock is", Range(0, 1)) = 0
        _Holes ("The picture has holes in it", Range(0, 1)) = 0
        _Flesh ("Is skin", Range(0, 1)) = 0
        _Flutter ("How far loose cloth waves, metres", Range(0, 0.1)) = 0
        _Right ("The body's right", Vector) = (1, 0, 0, 0)
        _Ahead ("Where the body faces", Vector) = (0, 0, 1, 0)
        _Wave ("x: how far the waves have run, y: how hard the air pulls", Vector) = (0, 0, 0, 0)
        [Toggle(_CUT)] _Cut ("Has holes or ragged edges", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_Mask2D); TEXTURE2D(_Normal2D); TEXTURE2D(_Strand2D); TEXTURE2D(_Fret2D); TEXTURE2D(_Face2D); TEXTURE2D(_FaceHeight2D); TEXTURE2D(_FaceNormal2D);
        SAMPLER(sampler_Mask2D); SAMPLER(sampler_Strand2D);
        // Shared by the woven pattern and the pictures of faces. It belongs to no picture, because some passes read only one of them.
        SAMPLER(sampler_trilinear_repeat_aniso8);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _Rim, _FretColor;
            float4 _Wave, _Right, _Ahead;
            float _Size, _Flutter;
            half _Relief, _Thread, _Smooth, _Metal, _Fuzz, _Through, _Torn, _Dust, _Hair, _Locks, _Holes, _Flesh, _Cut, _Painted;
        CBUFFER_END
        half4 _Lamp;            // for people who are being shown and not fighting: a lamp from in front that only they feel
        float4 _LampWay;

        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 cloth : TEXCOORD1; half4 color : COLOR; };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; half2 worn : TEXCOORD3; };

        Varyings Vertex(Attributes i)
        {
            Varyings o;
            o.world = TransformObjectToWorld(i.position.xyz);
            o.normal = TransformObjectToWorldNormal(i.normal);
            // Loose cloth: waves run from where it is held down to the free edge. cloth.x is the way round the body, 0 to 1,
            // cloth.y how loose it hangs. Below zero it lies on something and only lifts off it.
            float down = abs(i.cloth.y), loose = down * _Flutter;
            if (loose > 0)
            {
                float round = i.cloth.x * 6.2832;
                float3 out_ = -(_Right.xyz * sin(round - 3.1416) + _Ahead.xyz * cos(round - 3.1416));
                float3 along = -(_Right.xyz * cos(round - 3.1416) - _Ahead.xyz * sin(round - 3.1416));
                float2 at = float2(round * 3 - down * 4.5 + _Wave.x, round * 5 + down * 6.5 - _Wave.x * 1.37 + 1);
                float far = loose * down * (0.25 + _Wave.y);
                // It swells outwards more than it sinks in, or the legs would show through it.
                float w = dot(sin(at), float2(0.6, 0.4));
                o.world += out_ * (far * (i.cloth.y < 0 ? w + 1 : w * (0.7 + 0.3 * w) + 0.3));
                float slope = dot(cos(at), float2(3 * 0.6, 5 * 0.4)) * (i.cloth.y < 0 ? 1 : 0.7 + 0.6 * w) * far * 3;      // about a third of a metre from the middle of the body
                o.normal = normalize(normalize(o.normal) - along * slope);
            }
            o.clip = TransformWorldToHClip(o.world);
            o.uv = i.uv;
            o.worn = i.color.rg;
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

        // What is left of the material here: strands of hair, or cloth with a ragged hem.
        half Kept(float2 uv, half edge)
        {
        #if defined(_CUT)
            if (_Hair > 0.5) return SAMPLE_TEXTURE2D_GRAD(_Strand2D, sampler_Strand2D, uv, ddx(uv), ddy(uv)).a;
            if (_Holes > 0.5) return SAMPLE_TEXTURE2D_GRAD(_Face2D, sampler_trilinear_repeat_aniso8, uv, ddx(uv), ddy(uv)).a;
            if (edge * 0.3 > _Torn * 1.25 + 0.01) return 1;     // too far from the hem to be torn
            float rag = edge * 0.3 - _Torn * smoothstep(0.35, 0.80, Clouds(uv * 11)) - 0.25 * _Torn * Noise(uv * float2(160, 20));
            return saturate(rag * 180 + 0.5);
        #else
            return 1;
        #endif
        }

        // Only what has holes may throw pixels away: solid things then hide what is behind them before it is drawn.
        void Hole(half kept, half least)
        {
        #if defined(_CUT)
            clip(kept - least);
        #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask [_Cut]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma shader_feature_local _CUT
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 Fragment(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                half kept = Kept(i.uv, i.worn.g);
                Hole(kept, 0.3);
                float3 flat = normalize(i.normal) * (front ? 1 : -1), view = GetWorldSpaceNormalizeViewDir(i.world);
                half open = lerp(i.worn.r, 1, _Locks) * (front ? 1 : lerp(0.6, 0.85, _Locks));

                // The directions of the pattern on the surface, from how it changes across the screen.
                float3 dpx = ddx(i.world), dpy = ddy(i.world);
                float2 dux = ddx(i.uv), duy = ddy(i.uv);
                float3 px = cross(dpy, flat), py = cross(flat, dpx);
                float3 along = px * dux.x + py * duy.x, up = px * dux.y + py * duy.y;
                float scale = rsqrt(max(max(dot(along, along), dot(up, up)), 1e-20));
                along *= scale; up *= scale;

                half3 mask = SAMPLE_TEXTURE2D(_Mask2D, sampler_Mask2D, i.uv / _Size).rgb;
                half3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2D, sampler_Mask2D, i.uv / _Size), _Relief);
                float3 normal = normalize(flat * bump.z + (along * bump.x + up * bump.y) * (1 - _Hair));

                half3 albedo = _BaseColor.rgb * lerp(1, mask.r * 2, _Thread);
                half sheen = -1;
                if (_Painted > 1.5)
                {
                    albedo = _BaseColor.rgb * SAMPLE_TEXTURE2D(_Face2D, sampler_trilinear_repeat_aniso8, i.uv).rgb;
                    half3 pores = UnpackNormalScale(SAMPLE_TEXTURE2D(_FaceNormal2D, sampler_trilinear_repeat_aniso8, i.uv), _Relief);
                    normal = normalize(flat * pores.z + along * pores.x + up * pores.y);
                    sheen = _Smooth * saturate(dot(albedo, half3(0.30, 0.59, 0.11)) * 8);     // dark hair in the picture does not shine like skin
                    mask.b = 1;
                }
                else if (_Painted > 0.5)
                {
                    albedo *= SAMPLE_TEXTURE2D(_Face2D, sampler_trilinear_repeat_aniso8, i.uv).rgb;
                    // Wrinkles, lips and brows stand out by the height painted for them.
                    const float2 near = float2(1.2 / 2048, 1.2 / 1024);
                    half here = SAMPLE_TEXTURE2D(_FaceHeight2D, sampler_trilinear_repeat_aniso8, i.uv).r;
                    half2 rise = half2(SAMPLE_TEXTURE2D(_FaceHeight2D, sampler_trilinear_repeat_aniso8, i.uv + float2(near.x, 0)).r, SAMPLE_TEXTURE2D(_FaceHeight2D, sampler_trilinear_repeat_aniso8, i.uv + float2(0, near.y)).r) - here;
                    normal = normalize(normal - (normalize(along + 1e-6) * rise.x + normalize(up + 1e-6) * rise.y) * 4.5);
                }
                half smooth = _Smooth * lerp(1, 1.5 * (1 - mask.g) + 0.35, saturate(_Thread));
                if (sheen >= 0) smooth = sheen;
                half metal = _Metal;

                if (_FretColor.a > 0)
                {
                    half fret = SAMPLE_TEXTURE2D(_Fret2D, sampler_trilinear_repeat_aniso8, float2(i.uv.x / 0.055, i.uv.y)).r * _FretColor.a;
                    fret *= 0.55 + 0.45 * Noise(i.uv * float2(60, 3));             // threads have come out here and there
                    albedo = lerp(albedo, _FretColor.rgb * (0.6 + 0.8 * mask.r), fret);
                    smooth = lerp(smooth, 0.55, fret);
                    metal = lerp(metal, 0.5, fret);
                }

                // Sun-bleached and dusty, most of all towards the hem.
                half patches = Clouds(i.uv * 4.5);
                half hem = saturate(1 - i.worn.g) * step(0.001, _Torn);
                half3 dust = half3(0.115, 0.098, 0.078);
                albedo *= 1 + _Dust * (patches - 0.5) * 0.9;
                // Years of weather: the colour has run out in patches, stains have dried in with a dark edge, the raised folds are rubbed pale.
                // Turned off the axes of the noise, or its squares would show as a tartan.
                float2 slant = float2(i.uv.x * 0.8 - i.uv.y * 0.6, i.uv.x * 0.6 + i.uv.y * 0.8);
                half streaks = Clouds(slant * 5.5 + 2 * Noise(slant * 4) + 11), stain = Clouds(slant * 2.6 + 1.5 * Noise(slant * 3.1 + 5) + 23);
                half grey = dot(albedo, half3(0.30, 0.59, 0.11));
                albedo = lerp(albedo, grey * half3(1.35, 1.22, 1.05), _Dust * 0.60 * smoothstep(0.42, 0.85, streaks));
                albedo *= 1 - _Dust * 0.35 * smoothstep(0.10, 0, abs(stain - 0.56)) - _Dust * 0.35 * smoothstep(0.56, 0.60, stain);
                albedo = lerp(albedo, albedo * 1.5 + 0.012, _Dust * 0.6 * smoothstep(0.80, 1, i.worn.r) * patches);
                albedo = lerp(albedo, dust, _Dust * saturate(hem * hem * (0.55 + 1.3 * patches) + 0.25 * (patches - 0.55)));

                if (_Hair > 0.5)
                {
                    half strand = SAMPLE_TEXTURE2D(_Strand2D, sampler_Strand2D, i.uv).r;
                    albedo = _BaseColor.rgb * (0.35 + 1.1 * strand) * lerp(1, i.worn.r, _Locks);
                    float side = (strand - 0.5) * 0.9;
                    normal = normalize(normal + normalize(along + 1e-6) * side);
                    smooth = _Smooth * (0.5 + 0.7 * strand);
                }

                InputData input = (InputData)0;
                input.positionWS = i.world;
                input.positionCS = i.clip;
                input.normalWS = normal;
                input.viewDirectionWS = view;
                // Skin and loose cloth take their shadow from a little outside themselves, or the corners of the model would show where the light ends,
                // and shallow folds would throw black spots on themselves.
                input.shadowCoord = TransformWorldToShadowCoord(i.world + flat * max(0.022 * _Flesh, 0.03 * step(0.001, _Flutter)));
                input.bakedGI = SampleSH(normal);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                input.shadowMask = 1;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo * lerp(0.55, 1, open);
                surface.smoothness = smooth * lerp(0.4, 1, open);
                surface.metallic = metal;
                surface.occlusion = open * open * lerp(1, mask.b, 0.7);
                surface.alpha = 1;
                half3 color = UniversalFragmentPBR(input, surface).rgb;

                Light sun = GetMainLight(input.shadowCoord);
                half lit = sun.shadowAttenuation, facing = dot(flat, sun.direction), across = 1 - saturate(dot(normal, view));
                // Cloth and hair glow where the sun stands behind them, skin turns red where its shadow begins.
                half behind = saturate(dot(-view, sun.direction));
                color += albedo * sun.color * lit * _Through * (saturate(-facing) * 0.35 + behind * behind * behind * 0.5) * open;
                color += half3(0.12, 0.030, 0.016) * albedo * sun.color * lit * _Flesh * pow(saturate(1 - abs(facing - 0.04) * 2.6), 2) * open;
                // The fuzz of worn cloth catches light at a flat angle.
                color += (albedo * 0.7 + 0.03) * _Fuzz * pow(across, 3) * (input.bakedGI * 1.6 + sun.color * lit * 0.22 * saturate(facing + 0.4)) * open;
                color += albedo * _Lamp.rgb * pow(saturate(dot(normal, _LampWay.xyz) * 0.75 + 0.25), 1.5) * lerp(0.3, 1, open);
                // The side's light comes from behind and above, and holds its strength where the fight is far away.
                half far = saturate((distance(i.world, _WorldSpaceCameraPos) - 5) / 12);
                half edge = pow(across, lerp(5.0, 2.2, far)) * (0.55 + 0.45 * normal.y);
                color += _Rim.rgb * edge * lerp(0.22, 1.25, far) * lerp(0.35, 1, open) * (1 - 0.6 * _Hair);
                return half4(color, kept);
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
            #pragma shader_feature_local _CUT
            #pragma fragment Shade
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;

            Varyings Cast(Attributes i)
            {
                Varyings o = Vertex(i);
                o.clip = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.world, o.normal, _LightDirection)));
                return o;
            }

            half4 Shade(Varyings i) : SV_Target { Hole(Kept(i.uv, i.worn.g), 0.4); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma shader_feature_local _CUT
            #pragma fragment Depth
            half Depth(Varyings i) : SV_Target { Hole(Kept(i.uv, i.worn.g), 0.3); return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma shader_feature_local _CUT
            #pragma fragment Normals
            half4 Normals(Varyings i, bool front : SV_IsFrontFace) : SV_Target { Hole(Kept(i.uv, i.worn.g), 0.3); return half4(normalize(i.normal) * (front ? 1 : -1), 0); }
            ENDHLSL
        }
    }
}
