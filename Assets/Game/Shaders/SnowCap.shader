// Snow caps, drifts and mounds: compact SRP-batcher-friendly lit snow preserving the daytime
// grain, ice-blue subsurface wrap, shadows, far-ridge shade, fog and DistanceFade of
// Mountain/Surface, while giving snow near the ground the same warm village and summit-hut
// night light as Mountain/Snow (leaving roofs, lamp caps, balconies and treetops cool).
Shader "Mountain/SnowCap"
{
    Properties
    {
        [HideInInspector] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Colour", Color) = (0.86, 0.9, 0.96, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.1
        _DetailSize ("Relief size (m)", Float) = 0.45
        _DetailRelief ("Relief strength", Range(0, 2)) = 0.3
        _Variation ("Colour variation", Range(0, 1)) = 0.03
        _RoughVariation ("Gloss variation", Range(0, 1)) = 0.1
        _Scatter ("Light under the surface", Range(0, 1)) = 0.35
        _ScatterColor ("Scatter colour", Color) = (0.5, 0.8, 1, 1)
        _WarmHeightMin ("Warm light full up to (m)", Float) = 0.75
        _WarmHeightMax ("Warm light fades out by (m)", Float) = 1.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        // Shared by every pass so the SRP Batcher sees one material layout.
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ScatterColor;
            float _DetailSize;
            half _Smoothness;
            half _DetailRelief;
            half _Variation;
            half _RoughVariation;
            half _Scatter;
            half _WarmHeightMin;
            half _WarmHeightMax;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _MOUNTAIN_DISTANCE_FADE   // on only while DistanceCuller crossfades
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_SnowDriftMap); SAMPLER(sampler_SnowDriftMap);
            TEXTURE2D(_SnowGrainMap); SAMPLER(sampler_SnowGrainMap);
            TEXTURE2D(_VillageLight); SAMPLER(sampler_VillageLight);
            #include "TerrainLight.hlsl"
            #include "DistanceFade.hlsl"

            float _MountainNight;           // set globally by EnvironmentController
            float4 _VillageLightRect;       // corner (x, z), one over size; zero when none
            float _VillageGroundY;          // village ground height (WarmSnowLights)
            float4 _WarmLightPools[16];     // xy: centre, z: 1/radius^2, w: strength
            float4 _WarmLightPlanes[16];    // x: groundY at centre, yz: dh/dx, dh/dz
            float _WarmLightCount;

            struct SnowCapAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct SnowCapVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   fog        : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                float3 normalOS   : TEXCOORD4;
            };

            SnowCapVaryings Vert(SnowCapAttributes input)
            {
                SnowCapVaryings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.positionOS = input.positionOS.xyz;
                o.normalOS = input.normalOS;
                return o;
            }

            float3 ProjectedSlope(float3 p, float3 dpdx, float3 dpdy, float3 alongU, float3 alongV,
                                  float inverseSize, inout half height, half weight)
            {
                float2 uv = float2(dot(p, alongU), dot(p, alongV)) * inverseSize;
                float2 dx = float2(dot(dpdx, alongU), dot(dpdx, alongV)) * inverseSize;
                float2 dy = float2(dot(dpdy, alongU), dot(dpdy, alongV)) * inverseSize;
                half4 s = SAMPLE_TEXTURE2D_GRAD(_SnowGrainMap, sampler_SnowGrainMap, uv, dx, dy);
                height += s.r * weight;
                half2 g = (s.gb - 0.5h) * 2.0h;
                return (alongU * g.x + alongV * g.y) * weight;
            }

            half4 Frag(SnowCapVaryings i) : SV_Target
            {
                DistanceFade(i.positionCS);     // near/far woods crossfading (DistanceCuller)
                float3 baseN = normalize(i.normalWS);
                float3 toEye = GetCameraPositionWS() - i.positionWS;
                float distanceToEye = length(toEye);
                float3 viewDir = toEye / max(distanceToEye, 1e-4);
                half night = saturate((half)_MountainNight);

                // Gentle broad colour variation, matching Mountain/Surface's SnowCap daytime look.
                float3 p = i.positionOS;
                half4 broad = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, p.xz * (1.0 / 11.0));
                half patch = broad.r - 0.5h;
                half hue = saturate(0.5h + (broad.g - 0.5h) * 2.0h);
                half3 albedo = _BaseColor.rgb * (1.0h + patch * _Variation * 1.6h);
                albedo *= lerp(half3(1.0h, 1.0h, 1.0h), lerp(half3(0.93h, 1.0h, 1.07h), half3(1.08h, 1.02h, 0.88h), hue), _Variation);

                // Fine snow-grain relief up close. Derivatives stay outside the branch for WebGL/GLES3.
                #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                    const float reliefReach = 30.0;
                #else
                    const float reliefReach = 60.0;
                #endif
                half relief = saturate((half)(1.0 - distanceToEye / reliefReach)) * _DetailRelief;
                float3 dpdx = ddx(p), dpdy = ddy(p);
                float3 normal = baseN;
                half height = 0.5h;
                if (relief > 0.001h)
                {
                    float3 nOS = normalize(i.normalOS);
                    float3 w = nOS * nOS;
                    w *= w;
                    w /= max(w.x + w.y + w.z, 1e-4);
                    float inverseSize = 1.0 / max(_DetailSize, 0.01);
                    half h = 0.0h;
                    float3 slope;
                    #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                        float3 alongU = float3(0, 0, 1), alongV = float3(0, 1, 0);
                        if (w.y >= w.x && w.y >= w.z) alongV = float3(1, 0, 0);
                        else if (w.z > w.x) alongU = float3(1, 0, 0);
                        slope = ProjectedSlope(p, dpdx, dpdy, alongU, alongV, inverseSize, h, 1.0h);
                    #else
                        slope = ProjectedSlope(p, dpdx, dpdy, float3(0, 0, 1), float3(0, 1, 0), inverseSize, h, (half)w.x);
                        slope += ProjectedSlope(p, dpdx, dpdy, float3(1, 0, 0), float3(0, 1, 0), inverseSize, h, (half)w.z);
                        slope += ProjectedSlope(p, dpdx, dpdy, float3(0, 0, 1), float3(1, 0, 0), inverseSize, h, (half)w.y);
                    #endif
                    height = lerp(0.5h, h, saturate(relief * 4.0h));
                    float3 slopeWS = TransformObjectToWorldNormal(slope, false);
                    slopeWS -= normal * dot(normal, slopeWS);
                    normal = normalize(normal - slopeWS * (relief * 0.5));
                }

                half smoothness = _Smoothness + (height - 0.5h) * _RoughVariation * 0.6h + patch * _RoughVariation * 0.4h;
                half occlusion = saturate(1.0h - (0.5h - height) * relief * 0.6h);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = normal;
                inputData.viewDirectionWS = viewDir;
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fog;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);
                half2 terrain = TerrainLightAt(i.positionWS);
                inputData.bakedGI = SampleSH(normal) * TerrainSkyShade(terrain.y);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = saturate(albedo);
                surface.metallic = 0.0h;
                surface.smoothness = saturate(smoothness);
                surface.occlusion = occlusion;
                surface.alpha = 1.0h;

                // Warm village street-lamp, window and summit-hut pools (matching Snow.shader),
                // gated to snow near the ground so roofs, lamp caps, balconies and trees stay cool.
                half dusk = saturate((half)_TerrainSunMix.z * 0.58h + (half)_TerrainSunMix.x * 0.24h);
                half windowLit = max(night, dusk);
                if (windowLit > 0.001h)
                {
                    half upCatch = lerp(0.76h, 1.0h, saturate((half)normal.y)) * smoothstep(-0.25h, -0.02h, (half)baseN.y);
                    if (upCatch > 0.001h)
                    {
                        float2 wp = i.positionWS.xz;
                        if (_VillageLightRect.z > 0.0)
                        {
                            half villageNear = 1.0h - smoothstep(_WarmHeightMin, _WarmHeightMax, (half)(i.positionWS.y - _VillageGroundY));
                            if (villageNear > 0.001h)
                            {
                                float2 vUV = (wp - _VillageLightRect.xy) * _VillageLightRect.zw;
                                if (vUV.x > 0.0 && vUV.x < 1.0 && vUV.y > 0.0 && vUV.y < 1.0)
                                {
                                    half2 warm = SAMPLE_TEXTURE2D_LOD(_VillageLight, sampler_VillageLight, vUV, 0).rg;
                                    half3 villageGlow = half3(1.06h, 0.72h, 0.34h) * (warm.r * night * 0.34h)
                                                      + half3(1.12h, 0.66h, 0.28h) * (warm.g * windowLit * 0.28h);
                                    surface.emission += surface.albedo * villageGlow * (villageNear * upCatch);
                                }
                            }
                        }
                        if (_WarmLightCount > 0.5)
                        {
                            half hutGlow = 0.0h;
                            for (int k = 0; k < 16; k++)
                            {
                                if ((float)k >= _WarmLightCount) break;
                                float4 pool = _WarmLightPools[k];
                                float2 delta = wp - pool.xy;
                                float d2 = dot(delta, delta) * pool.z;
                                if (d2 >= 1.0) continue;
                                float4 plane = _WarmLightPlanes[k];
                                float localGroundY = plane.x + dot(delta, plane.yz);
                                half hutNear = 1.0h - smoothstep(_WarmHeightMin, _WarmHeightMax, (half)(i.positionWS.y - localGroundY));
                                if (hutNear <= 0.001h) continue;
                                half t = saturate(1.0h - (half)d2);
                                hutGlow += t * t * (3.0h - 2.0h * t) * (half)pool.w * hutNear;
                            }
                            surface.emission += surface.albedo * half3(1.10h, 0.68h, 0.30h) * (min(1.0h, hutGlow) * windowLit * 0.34h * upCatch);
                        }
                    }
                }

                BRDFData brdf;
                InitializeBRDFData(surface, brdf);
                const BRDFData noCoat = (BRDFData)0;
                half4 shadowMask = CalculateShadowMask(inputData);
                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surface);
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);
                MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);
                mainLight.distanceAttenuation *= terrain.x;

                half3 colour = GlobalIllumination(brdf, noCoat, 0.0, inputData.bakedGI, aoFactor.indirectAmbientOcclusion,
                                                  inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS,
                                                  inputData.normalizedScreenSpaceUV);
                colour += LightingPhysicallyBased(brdf, mainLight, inputData.normalWS, inputData.viewDirectionWS);

                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
                        colour += LightingPhysicallyBased(brdf, light, inputData.normalWS, inputData.viewDirectionWS);
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
                        colour += LightingPhysicallyBased(brdf, light, inputData.normalWS, inputData.viewDirectionWS);
                    LIGHT_LOOP_END
                #endif
                colour += surface.emission;

                // Ice-blue subsurface wrap by day, matching SnowCap on Mountain/Surface.
                if (_Scatter > 0.001h)
                {
                    half3 sunLight = mainLight.color * (mainLight.shadowAttenuation * mainLight.distanceAttenuation);
                    half nDotL = (half)dot(normal, mainLight.direction);
                    half wrap = saturate((nDotL + 0.5h) / 1.5h) - saturate(nDotL);
                    colour += surface.albedo * _ScatterColor.rgb * sunLight * (wrap * _Scatter * 0.6h * (1.0h - night));
                }

                half aerial = smoothstep(190.0h, 1350.0h, (half)distanceToEye) * 0.13h * (1.0h - night);
                colour = lerp(colour, unity_FogColor.rgb, aerial);
                colour = MixFog(colour, inputData.fogCoord);
                return half4(max(colour, 0.0h), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
