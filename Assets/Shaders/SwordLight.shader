// The light a flying sword stands in, so that it can be found and its heading read from any distance.
// One quad turned to the camera, laid from the hilt (_Hilt) to the tip (_Tip). It draws the outline of a sword: a bright edge in the
// colour of its owner, a white-hot body once it is far away, and a thin dark rim outside, which keeps it readable against a bright sky.
// What is hidden behind something shows through faintly, without the hot body.
Shader "MindSea/Sword Light"
{
    Properties
    {
        [HideInInspector] _Hilt ("Hilt", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Tip ("Tip", Vector) = (0, 0, 1, 0)
        [HideInInspector] _Half ("Half width, metres", Float) = 0.05
        [HideInInspector] _Far ("Seen from far away", Range(0, 1)) = 0
        [HideInInspector] _Power ("Power", Range(0, 2)) = 1
        [HideInInspector] _Thread ("Only a thread", Range(0, 1)) = 0
        _Qi ("Qi", Color) = (0.6, 0.7, 0.75, 1)
        _Hidden ("Strength when hidden", Range(0, 1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+20" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Hilt, _Tip;
                half4 _Qi;
                float _Half;
                half _Far, _Power, _Thread, _Hidden;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; };
            struct Varyings { float4 clip : SV_POSITION; float3 at : TEXCOORD0; float depth : TEXCOORD1; };

            Varyings Vertex(Attributes i)
            {
                float2 corner = i.position.xy * 2;      // the quad of Unity runs from -0.5 to 0.5
                float3 middle = (_Hilt.xyz + _Tip.xyz) / 2, along = _Tip.xyz - _Hilt.xyz, view = normalize(_WorldSpaceCameraPos - middle);
                float3 side = cross(along, view);
                side = dot(side, side) > 1e-5 ? normalize(side) : UNITY_MATRIX_V[0].xyz;
                float3 up = cross(view, side);
                float reach = dot(along, up) / 2, room = _Half * 5;
                Varyings o;
                o.at = float3(corner.x * room, corner.y * (reach + room), reach);
                float3 world = middle + side * o.at.x + up * o.at.y;
                o.clip = TransformWorldToHClip(world);
                o.depth = -TransformWorldToView(world).z;
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float reach = max(i.at.z, 1e-4), t = saturate(i.at.y / (2 * reach) + 0.5);
                // Hilt, guard and a blade that runs out to a point. Seen end on, or for a thread, all of it is one even stroke.
                float form = t < 0.20 ? 0.45 : lerp(1, 0.12, smoothstep(0.35, 1, t));
                form += 0.9 * exp(-pow((t - 0.22) / 0.022, 2));
                form = lerp(form, 1, max(_Thread, saturate(1 - reach / (3 * _Half))));
                float beyond = max(abs(i.at.y) - reach, 0);
                float d = length(float2(i.at.x, beyond)) - _Half * form, fine = max(fwidth(i.at.x), 1e-5);
                half body = smoothstep(fine, -fine, d);
                half edge = exp(-pow(max(d, 0) / (_Half * 0.75 + fine), 2)) * (1 - 0.35 * body);
                half rim = smoothstep(_Half * 3.6, _Half * 1.2, d) * (1 - edge);

                half3 qi = pow(max(_Qi.rgb, 0.001), 0.85), hot = pow(max(_Qi.rgb, 0.001), 0.22);
                half inside = body * lerp(0.0, 0.95, _Far) * saturate(_Power);
                half3 color = qi * edge * 1.5 * _Power + (hot * 1.7 - qi * edge * 1.5 * _Power) * inside;
                half cover = saturate(max(edge * 0.75 * saturate(_Power), inside) + rim * 0.34 * _Far * saturate(_Power));

                float scene = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)), _ZBufferParams);
                float own = lerp(0.3 + 0.6 * length(_Tip.xyz - _Hilt.xyz), 0.1, _Thread);
                half open = saturate((scene - i.depth + own) / 0.3);       // the sword itself, and what it touches, does not hide it
                half3 ghost = qi * (edge * 0.6 + body * 0.5) * _Hidden;
                color = lerp(ghost, color, open);
                cover = lerp((edge * 0.5 + body * 0.4) * _Hidden, cover, open);
                half near = smoothstep(0.7, 2.2, i.depth) * lerp(1, 0.22 * open * (1 - smoothstep(0.1, 0.85, t)), _Thread);
                return half4(color, cover) * near;
            }
            ENDHLSL
        }
    }
}
