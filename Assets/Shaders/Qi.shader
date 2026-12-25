// Qi, sparks, dust: everything that is drawn as particles or trails.
// White textures carry a shape in alpha. The tint gives the side: deep where the shape is thin, almost white where it is dense.
// Torn wisps come from a noise that stands still in the world, so a moving blade sweeps through it.
Shader "MindSea/Qi"
{
    Properties
    {
        _BaseMap ("Shape", 2D) = "white" {}
        _Bright ("Brightness", Float) = 1
        _Add ("Glows instead of covering", Range(0, 1)) = 0.6
        _Core ("Heat of the dense parts", Range(0, 4)) = 1.4
        _Wisp ("Torn", Range(0, 1)) = 0.5
        _WispSize ("Wisps per metre", Float) = 3
        _Soft ("Fades into surfaces over, metres", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half _Bright, _Add, _Core, _Wisp;
                float _WispSize, _Soft;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 clip : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };

            Varyings Vertex(Attributes i)
            {
                Varyings o;
                o.world = TransformObjectToWorld(i.position.xyz);
                o.clip = TransformWorldToHClip(o.world);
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

            half4 Fragment(Varyings i) : SV_Target
            {
                half4 shape = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half a = shape.a * i.color.a;
                clip(a - 0.002);
                if (_Wisp > 0)
                {
                    float3 p = i.world * _WispSize + float3(0.2, -0.9, 0.3) * _Time.y;
                    float n = Noise(p) * 0.6 + Noise(p * 2.7 + 5) * 0.4;
                    // Thin parts tear first.
                    half torn = smoothstep(0.30, 0.62, n + a * 0.45);
                    a *= lerp(1, torn * 1.2, _Wisp);
                }
                half3 tint = i.color.rgb * shape.rgb;
                half heat = saturate(a * a * _Core);
                // Hotter means brighter within its own colour, orange by way of yellow and blue by way of ice, never pink or plain white.
                half3 hot = lerp(pow(max(tint, 0.001), 0.42), 1, 0.22) * 1.5;
                half3 color = lerp(pow(max(tint, 0.001), 0.80) * 1.05, hot, heat);
                if (_Core <= 0) color = tint;
                float2 screen = GetNormalizedScreenSpaceUV(i.clip);
                float behind = LinearEyeDepth(SampleSceneDepth(screen), _ZBufferParams);
                a *= saturate((behind - i.clip.w) / max(_Soft, 1e-3));
                return half4(color * _Bright * a, saturate(a) * (1 - _Add));
            }
            ENDHLSL
        }
    }
}
