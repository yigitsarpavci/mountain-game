// Flag cloth in the wind. uv.x says how free each point is: 0 where it is sewn to its pole or
// cord, 1 at the loose end. Waves run out from the fixed edge and grow as they go.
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
        float4 _FlagWind;       // the wind, m/s, set from script

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

        void Wave(Attributes v, out float3 positionWS, out float3 normalWS)
        {
            positionWS = TransformObjectToWorld(v.positionOS.xyz);
            float3 n = normalize(TransformObjectToWorldNormal(v.normalOS));
            float3 along = normalize(cross(float3(0, 1, 0), n) + float3(1e-4, 0, 0));
            float blow = length(_FlagWind.xz);
            float free = v.uv.x;
            float where = dot(positionWS.xz, float2(0.83, 0.61));
            float rate = 3.2 + 0.75 * blow;
            // Two waves of different length, so it never repeats itself plainly.
            float a = _Time.y * rate - free * 7.5 + where * 1.9 + v.uv.y * 1.3;
            float b = _Time.y * rate * 1.63 - free * 12.0 + where * 3.7 - v.uv.y * 2.4;
            float height = (0.028 + 0.011 * min(blow, 12.0)) * free;
            float offset = (sin(a) + 0.45 * sin(b)) * height;
            positionWS += n * offset;
            positionWS.xz += _FlagWind.xz * (free * free * 0.006);
            positionWS.y -= free * free * 0.05 * saturate(1.0 - blow / 8.0) - sin(b) * height * 0.18;
            float slope = (-7.5 * cos(a) - 5.4 * cos(b)) * height;
            normalWS = normalize(n - along * clamp(slope * 0.8, -0.9, 0.9));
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
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float fog : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                Wave(v, o.positionWS, o.normalWS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half facing = dot(n, sun.direction);
                // Thin cloth: some of the sun behind it comes through.
                half lit = saturate(facing) + saturate(-facing) * 0.45;
                half3 colour = _BaseColor.rgb * (SampleSH(n) + sun.color * lit * sun.shadowAttenuation);
                return half4(MixFog(colour, i.fog), 1);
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
