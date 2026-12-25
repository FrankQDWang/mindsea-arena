// The sea of clouds below the mountain tops, lit from the side by the low sun. It thins out where it meets rock.
Shader "MindSea/Cloud Sea"
{
    Properties { [NoScaleOffset] _Sky ("Sky photograph", 2D) = "grey" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-190" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Air.hlsl"

            struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position.xyz);
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x * 7.13); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            float Billow(float2 p)
            {
                float2 drift = _Time.y * float2(0.010, 0.004);
                float sum = 0, size = 0.5;
                p += 1.4 * float2(Noise(p * 0.7 + drift), Noise(p * 0.7 + 19 - drift));
                for (int k = 0; k < 5; k++)
                {
                    sum += size * Noise(p + drift * (k + 1));
                    p = mul(float2x2(1.6, 1.2, -1.2, 1.6), p) + 4.7;
                    size *= 0.5;
                }
                return sum;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float3 way = i.world - GetCameraPositionWS();
                float far = length(way);
                float3 dir = way / far, sun = normalize(_MainLightPosition.xyz);
                float2 p = i.world.xz / 26;
                float high = Billow(p), step = 0.16;
                float lit = (high - Billow(p + normalize(sun.xz) * step)) / step;       // brighter on the side that faces the sun
                half3 shade = HazeColor(float3(dir.x, 0.08, dir.z), sun);
                half3 color = shade * (0.55 + 1.05 * smoothstep(0.25, 0.75, high)) + _MainLightColor.rgb * saturate(lit * 0.9 + 0.10) * (0.10 + 0.14 * pow(saturate(dot(dir, sun)), 3));
                color = lerp(color, shade, 1 - exp(-far * 0.0045));

                float2 uv = i.clip.xy / _ScaledScreenParams.xy;
                float behind = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams) - i.clip.w;
                float edge = saturate(behind / 9);
                half alpha = smoothstep(0.10, 0.42, high + edge * 0.30) * edge;
                return half4(color, alpha * saturate(1.15 - far / 900));
            }
            ENDHLSL
        }
    }
}
