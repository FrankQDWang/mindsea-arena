// Fire without a picture. Every particle is a ball of burning gas: it boils upwards, tears at its edges and burns out,
// first hot, then deep in the colour of its side, then thin smoke.
// The particle system passes the age (0 to 1) and a random number after the texture coordinates.
Shader "MindSea/Fire"
{
    Properties
    {
        _Bright ("Brightness", Float) = 1
        _Smoke ("Smoke left at the end", Range(0, 1)) = 0.5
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
            CBUFFER_START(UnityPerMaterial)
                half _Bright, _Smoke;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 clip : SV_POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; };

            Varyings Vertex(Attributes i)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(i.position.xyz);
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
                float age = i.uv.z, own = i.uv.w * 37;
                float2 p = i.uv.xy * 2 - 1;
                float2 q = p * float2(1 + 0.45 * saturate(p.y), 0.92);       // narrower at the top
                float ball = 1 - length(q);
                clip(ball);
                // The gas is pulled upwards, more in the middle than at the sides, and folds over itself.
                float3 flow = float3(p.x * 1.7, p.y * 1.05 - age * 1.5, own + age * 0.9);
                float fold = Noise(flow * 1.3 + 9);
                flow.xy += (fold - 0.5) * float2(1.5, 0.9);
                float n = Noise(flow * 1.9) * 0.60 + Noise(flow * 4.3 + 3) * 0.28 + Noise(flow * 9.5 + 7) * 0.12;
                float left = ball * 1.35 + (n - 0.5) * 1.7 - 0.12 - age * age * 0.75;
                half cover = smoothstep(0, 0.16, left);
                clip(cover - 0.004);
                half heat = saturate(left * 1.25) * saturate(1.15 - age * 1.25);
                half3 tint = max(i.color.rgb, 0.001);
                half3 soot = half3(0.030, 0.027, 0.026) + tint * tint * 0.05;
                half3 deep = pow(tint, 1.7) * 1.1, bright = pow(tint, 0.85) * 1.9, hot = lerp(pow(tint, 0.42), 1, 0.18) * 3.2;
                half3 color = lerp(soot, deep, smoothstep(0.02, 0.20, heat));
                color = lerp(color, bright, smoothstep(0.16, 0.50, heat));
                color = lerp(color, hot, smoothstep(0.50, 0.95, heat));
                half burning = smoothstep(0.02, 0.25, heat);
                float2 screen = GetNormalizedScreenSpaceUV(i.clip);
                float behind = LinearEyeDepth(SampleSceneDepth(screen), _ZBufferParams);
                half a = cover * i.color.a * saturate((behind - i.clip.w) / 0.35) * lerp(_Smoke, 1, burning);
                return half4(color * _Bright * a, a * lerp(0.80, 0.35, burning));
            }
            ENDHLSL
        }
    }
}
