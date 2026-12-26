// The wall of a field: a thin ball in the colour of whoever raised it, bright where it is seen at a slant and where it meets the
// floor. What the field does is drawn on it: ice flowers for one that slows, falling rings for weight, streaks for wind and whirl,
// rings that close in or spread for pull and push, tortoise shell for a guard. Every drawing moves the way things are pushed, and
// thins out toward the middle, so that blades inside can be seen. Where the field has hold of a blade the drawing lights up.
// It wears through as the field runs out.
Shader "MindSea/Field Shell"
{
    Properties
    {
        _Color ("Color", Color) = (0.3, 0.8, 1, 1)
        _Strength ("Strength", Float) = 1
        _Left ("What is left", Range(0, 1)) = 1
        _Frost ("Ice flowers", 2D) = "black" {}
        _Plates ("Tortoise shell, unrolled", 2D) = "black" {}
        [HideInInspector] _Other ("Middle and radius of the other field", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Split ("Plane between the two, toward this one", Vector) = (0, 1, 0, 0)
        [HideInInspector] _Way ("Way it pushes, and how much of it to show", Vector) = (0, -1, 0, 0)
        [HideInInspector] _Does ("Cold, whirl, outward, guard", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-9" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Frost); SAMPLER(sampler_Frost);
            TEXTURE2D(_Plates); SAMPLER(sampler_Plates);
            CBUFFER_START(UnityPerMaterial)
                float4 _Frost_ST, _Plates_ST;
                half4 _Color;
                float4 _Way, _Does, _Other, _Split;
                float4 _Held[4];        // where the field has hold of a blade, and how hard
                float _Strength, _Left;
            CBUFFER_END

            struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };

            Varyings Vertex(float4 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position.xyz);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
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

            // Where two fields lie over each other each keeps its drawing on its own side of the line between them.
            float Mine(float3 p)
            {
                if (_Other.w <= 0) return 1;
                float inside = smoothstep(0.05, -0.15, length(p - _Other.xyz) - _Other.w);
                return lerp(1, smoothstep(-0.12, 0.12, dot(p, _Split.xyz) - _Split.w) * 0.94 + 0.06, inside);
            }

            // A front that moves toward higher x: sharp ahead, fading behind.
            float Front(float x, float sharp)
            {
                float f = frac(x);
                return pow(f, sharp) * smoothstep(1, 0.97, f);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal), view = normalize(GetWorldSpaceViewDir(i.world));
                float facing = abs(dot(n, view)), slant = 1 - facing, off = sqrt(saturate(1 - facing * facing)), t = _Time.y;
                float weave = 0.5 + 0.17 * (sin(n.x * 9 + t * 1.3 + 2 * sin(n.y * 5 - t)) + sin(n.y * 11 - t * 1.1 + 2 * sin(n.z * 6)) + sin(n.z * 10 + t * 0.9));
                float whole = smoothstep(weave - 0.12, weave + 0.04, _Left * 1.15);
                float still = 0.45 * saturate(_Left * 8);       // a worn field pushes as hard as a fresh one, so its edge can be seen to the end
                float held = 0;
                for (int k = 0; k < 4; k++) { float3 d = i.world - _Held[k].xyz; held += exp(-dot(d, d) * 1.1) * _Held[k].w; }
                held = saturate(held);
                float window = max(lerp(0.10, 1, smoothstep(0.45, 0.98, off)), held);
                float edge = pow(slant, 5), foot = exp(-max(i.world.y, 0) * 7);
                float rim = edge * (0.42 + 0.30 * weave) + foot * 0.45, alpha = 0.010 + held * 0.10, pale = edge * 0.35;

                if (_Does.x > 0.01)     // cold: ice grows in from the rim, thicker below
                {
                    float3 across = pow(abs(n), 4);
                    across /= across.x + across.y + across.z;
                    float3 p = n * 0.62;
                    float ice = SAMPLE_TEXTURE2D(_Frost, sampler_Frost, p.zy).a * across.x + SAMPLE_TEXTURE2D(_Frost, sampler_Frost, p.xz + 0.37).a * across.y + SAMPLE_TEXTURE2D(_Frost, sampler_Frost, p.xy + 0.71).a * across.z;
                    float grown = smoothstep(0.72, 1.02, off + 0.42 * (Noise(n * 4.3) - 0.5) - 0.14 * n.y + 0.4 * held);
                    float glint = 0.75 + 0.5 * Noise(n * 23 + view * 9);
                    alpha += _Does.x * grown * (ice * 0.62 * glint + 0.05 * window);
                    pale = max(pale, _Does.x * grown * (0.30 + 0.60 * ice));
                }
                if (_Way.w > 0.01)
                {
                    float along = dot(n, _Way.xyz), upright = smoothstep(0.45, 0.85, abs(_Way.y));
                    // Weight: rings that sink, or rise, one after the other. Wind: torn streaks that run from one end to the other.
                    float ring = Front(along * 2.1 - t * 1.5, 9) * smoothstep(1, 0.8, abs(along)) * (0.55 + 0.45 * Noise(float3(n.xz * 5, floor(along * 2.1 - t * 1.5))));
                    float3 torn = (n - along * _Way.xyz) * 11 + _Way.xyz * (along * 1.5 - t * 3.6);
                    float streak = smoothstep(0.58, 0.88, Noise(torn) * 0.7 + Noise(torn * 1.9 + 3) * 0.3);
                    alpha += _Way.w * lerp(streak * 0.62 * window, ring * 0.55 * max(window, 0.24), upright);
                    pale = max(pale, _Way.w * 0.25 * streak * (1 - upright));
                }
                if (abs(_Does.y) > 0.01)
                {
                    float c, s;
                    sincos(-t * 2.6 * sign(_Does.y), s, c);
                    float3 p = float3(n.x * c - n.z * s, n.y * 9 + 0.8 * sin(atan2(n.z, n.x) + n.y * 3), n.x * s + n.z * c) * float3(1.7, 1, 1.7);
                    float streak = smoothstep(0.56, 0.86, Noise(p) * 0.7 + Noise(p * 1.9 + 3) * 0.3);
                    alpha += abs(_Does.y) * streak * 0.62 * window;
                    pale = max(pale, 0.25 * streak * abs(_Does.y));
                }
                if (abs(_Does.z) > 0.01)        // pull: arms that wind inward. Push: rings that spread. Both round the middle as it is seen
                {
                    float3 flat = mul((float3x3)UNITY_MATRIX_V, n * sign(dot(n, view)));
                    float turn = atan2(flat.y, flat.x) / TWO_PI;
                    float push = Front(off * 2.4 - t * 1.5, 10) * (0.6 + 0.4 * Noise(float3(flat.xy / max(off, 0.05) * 6, 1)));
                    float pull = Front(-off * 2.0 - t * 1.1 + turn * 3, 6);
                    alpha += abs(_Does.z) * (_Does.z > 0 ? push : pull) * 0.50 * max(smoothstep(0.1, 0.9, off), 0.10);
                }
                if (_Does.w > 0.01)     // guard: plates of tortoise shell, some of which shimmer
                {
                    float2 uv = float2(atan2(n.z, n.x) / TWO_PI, 1 - acos(clamp(n.y, -1, 1)) / PI);
                    float2 dx = ddx(uv), dy = ddy(uv);
                    dx.x -= round(dx.x);        // the unrolled picture is joined here
                    dy.x -= round(dy.x);
                    half4 plate = SAMPLE_TEXTURE2D_GRAD(_Plates, sampler_Plates, uv, dx, dy);
                    float shimmer = pow(0.5 + 0.5 * sin(t * 1.7 + plate.r * 40), 6);
                    alpha += _Does.w * (plate.a * 0.50 * max(window, 0.16) + (0.03 + 0.12 * shimmer) * (1 - plate.g) * window + held * 0.30 * (1 - 0.6 * plate.g));
                    pale = max(pale, _Does.w * plate.a * 0.35);
                }
                // Paler within its own colour, blue by way of ice and orange by way of amber, never pink.
                half3 hot = lerp(pow(max(_Color.rgb, 0.001), 0.40), half3(1, 0.97, 0.92), 0.12 + 0.50 * _Does.x * saturate(0.3 + _Color.b - _Color.r));
                return half4(lerp(_Color.rgb, hot, saturate(pale)) * 1.4, saturate((alpha * whole * Mine(i.world) + rim * max(whole, still)) * _Strength));
            }
            ENDHLSL
        }
    }
}
