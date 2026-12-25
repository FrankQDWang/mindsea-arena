// Wind as bands of torn air that wind round an axis. The first texture coordinate runs along the band, the second across it.
// Mostly pale dust, with the colour of the side in the dense streaks.
Shader "MindSea/Gale"
{
    Properties
    {
        _Bright ("Brightness", Float) = 1
        _Flow ("Lengths per second", Float) = 2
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
                half _Bright, _Flow;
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

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float along = frac(i.uv.x), band = floor(i.uv.x), across = i.uv.y;
                float run = along * 5 - _Flow * _Time.y;
                float streaks = Noise(float2(run * 0.8, across * 6 + band * 13)) * 0.42 + Noise(float2(run * 1.3 + 4, across * 17 + band * 7)) * 0.33 + Noise(float2(run * 2.2, across * 41 + band * 3)) * 0.25;
                half shape = smoothstep(0, 0.28, along) * smoothstep(1, 0.55, along) * smoothstep(0, 0.35, across) * smoothstep(1, 0.65, across);
                half a = smoothstep(0.60 - 0.22 * shape * i.color.a, 0.98 - 0.22 * shape, streaks + 0.10) * shape * i.color.a;
                half facing = abs(dot(normalize(i.normal), GetWorldSpaceNormalizeViewDir(i.world)));
                a *= smoothstep(0.02, 0.45, facing);
                clip(a - 0.003);
                half3 tint = max(i.color.rgb, 0.001);
                half sun = 0.55 + 0.45 * saturate(dot(normalize(i.normal), _MainLightPosition.xyz) * sign(dot(i.normal, GetWorldSpaceNormalizeViewDir(i.world))) * 0.5 + 0.5);
                half3 dust = lerp(half3(0.46, 0.42, 0.37), pow(tint, 0.8), 0.45) * sun;
                half3 color = lerp(dust, lerp(pow(tint, 0.6), 1, 0.10) * 1.7, smoothstep(0.30, 0.80, a));
                float2 screen = GetNormalizedScreenSpaceUV(i.clip);
                float behind = LinearEyeDepth(SampleSceneDepth(screen), _ZBufferParams);
                a *= saturate((behind - i.clip.w) / 0.4);
                return half4(color * _Bright * a, a * 0.62) * 0.85;
            }
            ENDHLSL
        }
    }
}
