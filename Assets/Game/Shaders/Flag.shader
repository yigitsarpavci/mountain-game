// Cloth in the wind: flags on a pole, pennants on a cord, banners between two posts.
// uv.x says how free a point is (0 where it is sewn, 1 at the loose end), uv.y where it is across.
// The tangent points from the sewn edge to it and uv2.x is how far that is, so the sewn edge can be found
// again and the cloth hung from it anew: limp and folded in a calm, streaming downwind when it blows.
// uv2.y: 0 a flag, 1 a pennant (swings about its cord), 2 a banner (held all round, only bellies).
Shader "Mountain/Flag"
{
    Properties { _BaseColor ("Colour", Color) = (0.8, 0.1, 0.1, 1) }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
        CBUFFER_END
        float4 _FlagWind;       // xz the wind, m/s; w how far below level a free flag hangs in it, radians (FlagFlutter)

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float2 sewn : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

        void Wave_(Attributes v, out float3 positionWS, out float3 normalWS)
        {
            positionWS = TransformObjectToWorld(v.positionOS.xyz);
            float3 n = normalize(TransformObjectToWorldNormal(v.normalOS));
            float3 arm = mul((float3x3)UNITY_MATRIX_M, v.tangentOS.xyz) * v.sewn.x;
            float far = length(arm);
            float3 hoist = positionWS - arm;
            float free = v.uv.x, across = v.uv.y;
            // Each flag has its own moment in the gusts.
            float own = dot(hoist.xz, float2(1.83, 2.61));
            float wind = length(_FlagWind.xz);
            float gust = sin(_Time.y * 0.53 + own) * 0.3 + sin(_Time.y * 1.37 + own * 2.1) * 0.18;
            float blow = wind * (1.0 + gust);
            float strong = saturate(blow / 9.0);

            if (v.sewn.y > 1.5)
            {
                // Held at both ends and laced above and below: it bellies and shivers.
                float held = sin(3.14159 * saturate(v.uv.x)) * sin(3.14159 * saturate(across));
                float a = _Time.y * (2.0 + 0.5 * wind) + positionWS.x * 1.7 + positionWS.z * 1.7 + across * 2.0;
                float push = clamp(dot(_FlagWind.xyz * float3(1, 0, 1), n) * 0.006, -0.035, 0.035);
                float ripple = (sin(a) + 0.5 * sin(a * 1.9 + 1.0)) * (0.006 + 0.012 * strong);
                positionWS += n * (held * push + held * ripple);
                float3 side = normalize(cross(float3(0, 1, 0), n) + float3(1e-4, 0, 0));
                normalWS = normalize(n - side * (cos(a) * (0.05 + 0.16 * strong) * held) + float3(0, 1, 0) * (cos(3.14159 * across) * push * 2.0));
                return;
            }

            float3 down = float3(0, -1, 0);
            float3 level, cord;
            float hang;
            if (v.sewn.y > 0.5)
            {
                // From a cord: straight down, lifted to whichever side the wind goes, and never quite still.
                float lift = dot(_FlagWind.xz, n.xz);
                level = n * (lift < 0.0 ? -1.0 : 1.0);
                hang = 1.5708 - 1.05 * smoothstep(0.5, 11.0, abs(lift) * (1.0 + gust)) - 0.10 * (1.0 + strong) * sin(_Time.y * (2.1 + 0.3 * wind) + own * 3.0);
                cord = normalize(cross(float3(0, 1, 0), n));
            }
            else
            {
                // From a pole: round to leeward, and wandering a little there.
                float3 set = normalize(float3(arm.x, 0, arm.z) + float3(1e-4, 0, 0));
                float3 lee = wind > 0.05 ? float3(_FlagWind.x, 0, _FlagWind.z) / wind : set;
                level = normalize(lerp(set, lee, saturate(wind * 0.7)) + float3(0.013, 0, 0.007));
                float sway = (sin(_Time.y * (0.9 + 0.22 * wind) + own) + 0.5 * sin(_Time.y * 2.3 + own * 1.7)) * 0.13;
                level = normalize(level + cross(level, float3(0, 1, 0)) * sway);
                hang = _FlagWind.w * (1.0 - 0.45 * gust) * lerp(0.62, 1.12, free);      // the weight tells more towards the loose end
                cord = float3(0, 1, 0);
            }
            float3 along = level * cos(hang) + down * sin(hang);
            float3 out_ = normalize(cross(level, float3(0, 1, 0)));
            if (v.sewn.y > 0.5) out_ = normalize(cross(cord, along));

            // Waves run out from the sewn edge and grow; in a calm they slow and deepen to standing folds.
            float limp = 1.0 - smoothstep(1.0, 6.0, blow);
            float rate = 1.1 + 1.05 * wind;
            float a = _Time.y * rate - free * lerp(8.5, 6.0, limp) + own + across * lerp(0.9, 2.2, limp);
            float b = _Time.y * rate * 1.71 - free * 13.5 + own * 2.3 - across * 2.6;
            float tall = far * (v.sewn.y > 0.5 ? 0.05 + 0.05 * strong : lerp(0.05 + 0.05 * strong, 0.10, limp)) * saturate(free * 3.0);
            positionWS = hoist + along * far + out_ * ((sin(a) + 0.4 * sin(b)) * tall);
            float slope = (-lerp(8.5, 6.0, limp) * cos(a) - 5.4 * cos(b)) * tall / max(far, 0.02) * free;
            float3 face = v.sewn.y > 0.5 ? out_ : normalize(cross(along, cross(out_, along)));
            face *= dot(face, n) < 0.0 && v.sewn.y > 0.5 ? -1.0 : 1.0;
            normalWS = normalize(face - along * clamp(slope, -1.3, 1.3));
        }

        void Wave(Attributes v, out float3 positionWS, out float3 normalWS)
        {
            // The cloth has two faces: what is left over from the whole number is how far this one stands off the middle, in metres.
            float off = v.sewn.y - round(v.sewn.y);
            v.sewn.y = round(v.sewn.y);
            Wave_(v, positionWS, normalWS);
            positionWS += normalWS * off;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 cloth : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                Wave(v, o.positionWS, o.normalWS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.cloth = float4(v.uv, v.sewn.y, ComputeFogFactor(o.positionCS.z));
                return o;
            }
            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half facing = dot(n, sun.direction);
                // Thin cloth: some of the sun behind it comes through.
                half lit = saturate(facing) + saturate(-facing) * 0.45;
                half3 base = _BaseColor.rgb;
                float2 uv = i.cloth.xy;
                float near = saturate(1.0 - distance(_WorldSpaceCameraPos, i.positionWS) / 35.0);
                // A doubled hem with its row of stitches, the stronger band it is sewn on by, and the weave itself.
                float2 edge = min(uv, 1.0 - uv);
                float rim = i.cloth.z > 0.5 && i.cloth.z < 1.5 ? 1.0 - uv.x : min(edge.y, 1.0 - uv.x);
                if (i.cloth.z > 1.5) rim = edge.y;
                float wide = max(fwidth(rim), 1e-4);
                base *= 1.0 - 0.16 * (1.0 - smoothstep(0.045 - wide, 0.045 + wide, rim));
                float stitch = (1.0 - smoothstep(0.006, 0.006 + wide * 1.5, abs(rim - 0.038))) * step(0.45, frac((uv.x + uv.y) * 46.0));
                base = lerp(base, base * 0.6, stitch * near * 0.8);
                if (i.cloth.z < 0.5) base = lerp(base, half3(0.78, 0.77, 0.73), 0.75 * (1.0 - smoothstep(0.035, 0.035 + max(fwidth(uv.x), 1e-4), uv.x)));
                float2 thread = frac(uv * float2(260.0, 170.0)) - 0.5;
                base *= 1.0 + (abs(thread.x) + abs(thread.y) - 0.5) * 0.10 * near * near;
                half3 colour = base * (SampleSH(n) + sun.color * lit * sun.shadowAttenuation);
                return half4(MixFog(colour, i.cloth.w), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            float3 _LightDirection;
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p, n;
                Wave(v, p, n);
                float4 c = TransformWorldToHClip(p + _LightDirection * 0.02);
                #if UNITY_REVERSED_Z
                    c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p, n;
                Wave(v, p, n);
                return TransformWorldToHClip(p);
            }
            half frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }

        // With SSAO on, the depth texture comes from this pass: without it the flags were missing
        // from it and picked up the occlusion of whatever stood behind them.
        Pass
        {
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct NormalVaryings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            NormalVaryings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                NormalVaryings o;
                float3 p;
                Wave(v, p, o.normalWS);
                o.positionCS = TransformWorldToHClip(p);
                return o;
            }
            half4 frag(NormalVaryings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5);
                    return half4(PackFloat2To888(oct), 0.0);
                #else
                    return half4(n, 0.0);
                #endif
            }
            ENDHLSL
        }
    }
}
