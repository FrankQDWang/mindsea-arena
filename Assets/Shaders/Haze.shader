// Haze over the finished solid picture: thick below, thin above, with shafts of sun where nothing shades it.
// It is drawn before anything transparent, so blades of light and warning marks stay clear.
Shader "MindSea/Haze"
{
    Properties
    {
        [NoScaleOffset] _Sky ("Sky photograph", 2D) = "grey" {}
        _Density ("Density at the stage", Float) = 0.0055
        _Fall ("Height over which it thins", Float) = 26
        _Shafts ("Strength of the sun shafts", Float) = 0.022
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-200" "RenderType" = "Transparent" }
        Pass
        {
            Blend One SrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Air.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Density, _Fall, _Shafts;
            CBUFFER_END

            struct Varyings { float4 clip : SV_POSITION; };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings o;
                o.clip = float4(position.xy, UNITY_NEAR_CLIP_VALUE, 1);
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float2 uv = i.clip.xy / _ScaledScreenParams.xy;
                float raw = SampleSceneDepth(uv);
                bool open = raw == UNITY_RAW_FAR_CLIP_VALUE;
                float3 at = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP), from = GetCameraPositionWS();
                float3 way = at - from;
                float far = max(length(way), 0.01);
                float3 dir = way / far, sun = normalize(_MainLightPosition.xyz);

                // Density falls off with height, so the sum along the way has a closed form.
                float slope = dir.y / _Fall, along = far * slope;
                float thick = _Density * exp(-from.y / _Fall) * (abs(along) < 1e-3 ? far : (1 - exp(-along)) / slope);
                // Mist rises from the sea of clouds and lies round the feet of the peaks. It ends below the stage.
                float low = dir.y / 5.5, climb = far * low;
                thick += 0.032 * exp(-(from.y + 12) / 5.5) * (abs(climb) < 1e-3 ? far : (1 - exp(-max(climb, -40))) / low);
                float through = open ? 1 : exp(-thick);
                half3 color = HazeColor(dir, sun) * (1 - through);

                // Sun shafts, only as far as the shadows reach.
                const int Steps = 6;
                float reach = min(far, 48), stride = reach / Steps;
                float start = InterleavedGradientNoise(i.clip.xy, 0);
                float lit = 0;
                for (int k = 0; k < Steps; k++)
                {
                    float3 p = from + dir * (k + start) * stride;
                    lit += MainLightRealtimeShadow(TransformWorldToShadowCoord(p)) * exp(-max(p.y, 0) / 9);
                }
                float toward = dot(dir, sun);
                float phase = 0.20 + 0.5 * pow(saturate(toward), 4);
                color += _MainLightColor.rgb * (lit * stride * _Shafts * phase * 0.2);
                return half4(color, through);
            }
            ENDHLSL
        }
    }
}
