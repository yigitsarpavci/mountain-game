// Glacier ice: white and rough where frost and snow hold to it, blue where it is clean and deep,
// with cracks and bubbles seen inside it at a depth. The mesh's uv is in metres: across, up.
Shader "Mountain/GlacierIce"
{
    Properties
    {
        _Shallow ("Clean ice", Color) = (0.62, 0.80, 0.90, 1)
        _Deep ("Deep ice", Color) = (0.10, 0.36, 0.55, 1)
        _Frost ("Frost and snow", Color) = (0.90, 0.94, 0.98, 1)
        _FrostCover ("Frost cover", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Shallow;
            half4 _Deep;
            half4 _Frost;
            half _FrostCover;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_SnowDriftMap); SAMPLER(sampler_SnowDriftMap);
            TEXTURE2D(_SnowGrainMap); SAMPLER(sampler_SnowGrainMap);
            #include "TerrainLight.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 baseN = normalize(i.normalWS);
                float3 toEye = GetCameraPositionWS() - i.positionWS;
                float away = length(toEye);
                float3 view = toEye / max(away, 1e-4);
                // Across the face and up it, as directions in the world.
                float3 across = normalize(cross(float3(0, 1, 0), baseN) + float3(1e-4, 0, 0));
                float3 up = cross(baseN, across);
                float2 uv = i.uv;

                // Water froze as it ran down: everything is drawn out along the fall line.
                half4 run = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, uv * float2(0.42, 0.07));
                half4 lumps = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, uv * float2(1.3, 0.45) + 0.31);
                half4 grain = SAMPLE_TEXTURE2D(_SnowGrainMap, sampler_SnowGrainMap, uv * 0.9);
                half near = saturate((half)(1.0 - away / 70.0));
                half2 slope = (run.gb - 0.5h) * 1.1h + (lumps.gb - 0.5h) * 1.2h * near + (grain.gb - 0.5h) * 0.5h * near;
                float3 normal = normalize(baseN - across * slope.x - up * (slope.y * 0.6h));

                // Seen inside the ice: the line of sight goes on past the surface, bent toward it.
                float3 inward = refract(-view, normal, 0.76);
                float2 shift = float2(dot(inward, across), dot(inward, up)) / max(0.25, -dot(inward, baseN));
                half veil = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, (uv + shift * 0.35) * float2(0.55, 0.35) + 0.7).r;
                half crackA = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, (uv + shift * 0.18) * float2(0.9, 0.6)).r;
                half crackB = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, (uv + shift * 0.5) * float2(0.47, 0.8) + 0.13).r;
                half cracks = max(saturate(1.0h - abs(crackA - 0.52h) * 46.0h), saturate(1.0h - abs(crackB - 0.47h) * 34.0h) * 0.6h);
                half bubbles = saturate((SAMPLE_TEXTURE2D(_SnowGrainMap, sampler_SnowGrainMap, (uv + shift * 0.1) * 1.7).r - 0.66h) * 5.0h) * near;

                half depth = saturate(veil * 1.25h - 0.12h + (0.5h - run.r) * 0.9h);
                half3 ice = lerp(_Shallow.rgb, _Deep.rgb, depth);
                ice = lerp(ice, half3(0.86h, 0.94h, 0.98h), saturate(cracks * 0.5h + bubbles * 0.35h));

                // Frost on the swells, snow on every ledge that faces up.
                half ledge = smoothstep(0.30h, 0.55h, (half)normal.y + (lumps.r - 0.5h) * 0.3h);
                half frost = smoothstep(0.62h, 0.80h, run.r * 0.55h + lumps.r * 0.35h + grain.r * 0.25h + (_FrostCover - 0.5h) * 0.5h);
                half white = max(ledge, frost * 0.85h);
                half3 albedo = lerp(ice, _Frost.rgb, white);

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = normal;
                input.viewDirectionWS = view;
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fog;
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);
                half2 terrain = TerrainLightAt(i.positionWS);
                half3 sky = SampleSH(normal);
                input.bakedGI = sky * TerrainSkyShade(terrain.y);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = lerp(0.80h - 0.2h * grain.r, 0.28h, white);
                surface.occlusion = saturate(0.6h + run.r * 0.5h);
                surface.alpha = 1;
                // Light that has been through the ice comes out blue, most where it is thin and toward the sun.
                Light sun = GetMainLight(input.shadowCoord);
                half through = pow(saturate(dot(view, -normalize(sun.direction + normal * 0.5))), 3.0) * 0.5h + 0.10h;
                surface.emission = (sun.color * through * sun.shadowAttenuation + sky * 0.20h) * _Deep.rgb * (1.0h - white) * (1.15h - depth * 0.6h);
                half4 lit = UniversalFragmentPBR(input, surface);
                lit.rgb = MixFog(lit.rgb, i.fog);
                return half4(lit.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL) : SV_POSITION
            {
                float4 cs = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(positionOS.xyz), TransformObjectToWorldNormal(normalOS), _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            V Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL) { V o; o.cs = TransformObjectToHClip(positionOS.xyz); o.n = TransformObjectToWorldNormal(normalOS); return o; }
            half4 Frag(V i) : SV_Target { return half4(NormalizeNormalPerPixel(i.n), 0); }
            ENDHLSL
        }
    }
}
