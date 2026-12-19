// Recessed snow grooves for ski ribbons, snowboard carves, boot prints and hoof prints.
// Uses vertex tangent (world right + groove depth in w) and local 2D UV ([-1,1] across a
// ribbon, or unit disc for prints) to sculpt inward-facing groove walls, raised outer snow
// rims, cavity ambient occlusion, and soft feathered edges instead of flat painted stripes.
// Deep powder trenches, postholes and vehicle ruts are real raised geometry (SkiTrack, PostholeTrail):
// tangent.w >= 1.6 tags them (w = 2 + berm height / 0.5 m) and the fragment shades a flat dark-blue
// floor, a steep wall and sunlit berms to match TrackGeometry.TrenchU/H.
Shader "Mountain/SnowTrack"
{
    Properties
    {
        _BaseColor ("Snow colour", Color) = (0.94, 0.965, 1, 1)
        _ShadowTint ("Cavity tint", Color) = (0.72, 0.84, 1, 1)
        _Smoothness ("Compressed smoothness", Range(0, 1)) = 0.36
        _GrooveDepth ("Groove depth", Range(0, 2)) = 1.0
        [NoScaleOffset] _PisteLight ("Floodlight map", 2D) = "black" {}
        _PisteLightRect ("Floodlight map: corner, one over size", Vector) = (-768, -768, 0.00065, 0.00065)
        _LampColor ("Floodlight colour", Color) = (1, 0.86, 0.62, 1)
    }
    SubShader
    {
        // Drawn late in the opaque pass (<= 2500) so terrain, skis and boots are already in depth,
        // main-light shadows stay enabled on Mobile, and snow particles draw cleanly on top.
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+450" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            // No depth write: the marks float 1.1 cm over the snow, and that step in the depth texture made
            // screen-space AO draw a dark jagged line round every print (deep powder is SnowDeformation now).
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -2

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile _ _SNOW_DEFORM      // global: deep-powder field has marks (SnowDeformation)

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_PisteLight); SAMPLER(sampler_PisteLight);
            #include "TerrainLight.hlsl"
            #include "SnowDeform.hlsl"
            TEXTURE2D(_SnowGrainMap); SAMPLER(sampler_SnowGrainMap);   // the loose snow, from SnowTextures

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowTint;
                half _Smoothness;
                half _GrooveDepth;
                float4 _PisteLightRect;
                half4 _LampColor;
            CBUFFER_END

            float _MountainNight;
            float _SnowTrackFade;       // 0 crisp fresh tracks .. 1 filled by snowfall or smoothed by night grooming
            // Soft warm pools from village street lamps, chalet windows and summit huts (WarmSnowLights).
            TEXTURE2D(_VillageLight); SAMPLER(sampler_VillageLight);
            float4 _VillageLightRect;
            float4 _WarmLightPools[16];
            float _WarmLightCount;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;    // xyz: lateral right axis, w: groove depth 0..1
                float2 uv         : TEXCOORD0;  // ribbon: (-1..+1, 0); stamp: unit-disc coords
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 tangentWS  : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                half   fog        : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // A direction along the surface: transformed as a direction, not as a normal.
                o.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w);
                o.uv = input.uv;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise2(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1.0, 0.0)), u.x),
                            lerp(Hash(i + float2(0.0, 1.0)), Hash(i + float2(1.0, 1.0)), u.x), u.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 toEye = GetCameraPositionWS() - i.positionWS;
                float distanceToEye = length(toEye);
                half distFade = saturate((half)(1.0 - distanceToEye / 145.0));
                if (distFade <= 0.005h) discard;
                #if defined(_SNOW_DEFORM)
                    // Where deep powder has been pressed down (or heaped up) the snow is drawn by the deform
                    // patch: a flat mark left at the old surface would float over the hollow, so it goes.
                    if (abs(SnowDeformOffset(i.positionWS.xz)) > SNOW_DEFORM_CUT_PATCH) discard;
                #endif

                float rRaw = length(i.uv);
                float2 dir2D = rRaw > 1e-4 ? i.uv / rRaw : float2(0.0, 0.0);

                // Subtle crumbled-snow edge breakup so borders never look like straight painted stripes.
                float edgeJitter = (Noise2(i.positionWS.xz * 7.5) - 0.5) * 0.11 * smoothstep(0.35, 0.90, rRaw);
                float r = saturate(rRaw + edgeJitter);

                // The same grains the snow around is made of, so a track is cut into them.
                float2 uvGrain = float2(i.positionWS.x * 0.7071 - i.positionWS.z * 0.7071,
                                        i.positionWS.x * 0.7071 + i.positionWS.z * 0.7071) / 1.25;
                half4 grains = SAMPLE_TEXTURE2D(_SnowGrainMap, sampler_SnowGrainMap, uvGrain);
                half grainFade = saturate((half)(1.1 - distanceToEye / 60.0));
                // Along the rims it breaks up into crumbs.
                r = saturate(r + (grains.r - 0.45) * 0.42 * smoothstep(0.45, 0.85, rRaw) * grainFade);

                float tagW = i.tangentWS.w;
                bool trench = tagW >= 1.6;
                float trackKeep = saturate(1.0 - _SnowTrackFade);
                float trenchAmt = saturate(tagW - 2.0) * trackKeep;     // berm height / 0.5 m
                float depth = (trench ? 1.0 : saturate(tagW)) * (float)_GrooveDepth * trackKeep;
                half alpha = (half)(1.0 - smoothstep(0.74, 0.99, r)) * saturate((half)(depth * 1.45)) * distFade;
                if (trench)
                    alpha = (half)(1.0 - smoothstep(0.90, 1.0, r)) * (half)smoothstep(0.0, 0.22, trenchAmt) * distFade;
                if (alpha < 0.01h) discard;

                float3 N = normalize(i.normalWS);
                float3 tRaw = i.tangentWS.xyz - N * dot(i.tangentWS.xyz, N);
                float tLen = length(tRaw);
                float3 T = tLen > 1e-5 ? tRaw / tLen : float3(1.0, 0.0, 0.0);
                // In Unity left-handed space: right x up = forward.
                float3 B = cross(T, N);
                float3 outwardWS = T * dir2D.x + B * dir2D.y;

                // Cross-section normal profile: concave inner wall tilts inward (-outwardWS) to
                // create sunlit/shadowed groove banks; outer raised berm tilts outward (+outwardWS).
                float wall = sin(saturate((r - 0.14) / 0.56) * 3.14159265);
                float lip = sin(saturate((r - 0.64) / 0.30) * 3.14159265);
                float tilt = (-wall * 0.80 + lip * 0.34) * depth;
                if (trench)
                {
                    // Steep wall (r 0.40-0.50), small shoulder up to the crest (0.56-0.68), then the berm falls away.
                    float sWall = smoothstep(0.38, 0.42, r) * (1.0 - smoothstep(0.49, 0.55, r));
                    float sLip = smoothstep(0.55, 0.59, r) * (1.0 - smoothstep(0.65, 0.70, r));
                    float sOut = smoothstep(0.68, 0.72, r) * (1.0 - smoothstep(0.95, 1.0, r));
                    tilt = (-(sWall * 2.6 + sLip * 0.45) + sOut * 0.80) * (0.45 + 0.55 * trenchAmt);
                }
                float2 slope = (grains.gb - 0.5) * 2.0;
                float2 slopeWS = float2(slope.x * 0.7071 + slope.y * 0.7071, -slope.x * 0.7071 + slope.y * 0.7071);
                // Packed smooth on the floor of the groove, loose on the walls and the rim.
                float loose = (0.30 + 0.55 * saturate((r - 0.2) / 0.5)) * grainFade;
                float3 grooveN = normalize(N + outwardWS * tilt - float3(slopeWS.x, 0.0, slopeWS.y) * loose);

                half cavity = (half)(1.0 - smoothstep(0.12, 0.68, r));
                half pit = 0.0h;       // trench interior: floor and lower wall
                if (trench)
                {
                    pit = (half)((1.0 - smoothstep(0.38, 0.62, r)) * saturate(0.25 + trenchAmt * 1.6));
                    cavity = pit;
                    lip = smoothstep(0.50, 0.68, r) * (1.0 - smoothstep(0.68, 0.95, r));
                }
                half lipMask = (half)lip;
                half nightMask = 1.0h - saturate((half)_MountainNight);
                half grain = (grains.a - 0.5h) * 0.075h * grainFade - saturate((0.46h - grains.r) * 2.4h) * 0.07h * grainFade;

                half depthH = trench ? 1.0h : saturate((half)depth);
                half ao = lerp(1.0h, trench ? 0.40h : 0.52h, cavity * depthH);
                half3 albedo = _BaseColor.rgb * lerp(1.0h, 0.76h, cavity * depthH)
                             * (1.0h + lipMask * 0.012h * depthH + grain);
                if (trench) albedo *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.80h, 0.89h, 1.0h), pit) * (1.0h + (half)lip * 0.035h);
                albedo = saturate(albedo);

                InputData data = (InputData)0;
                data.positionWS = i.positionWS;
                data.positionCS = i.positionCS;
                data.normalWS = grooveN;
                data.viewDirectionWS = toEye / max(distanceToEye, 1e-4);
                data.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                data.fogCoord = i.fog;
                half3 rawGI = SampleSH(grooveN);
                half3 cavityShift = lerp(half3(1.0h, 1.0h, 1.0h), _ShadowTint.rgb * 1.10h,
                                         nightMask * (0.78h + 0.22h * cavity));   // the rim matches the snow round it (0.78), no pale outline in shade
                half2 terrain = TerrainLightAt(i.positionWS);
                data.bakedGI = rawGI * cavityShift * ao * TerrainSkyShade(terrain.y);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = lerp(0.18h, _Smoothness, cavity);
                surface.occlusion = ao;
                surface.alpha = alpha;

                // Night floodlights and warm village/hut pools light ski grooves just like the surrounding snow.
                float2 wp = i.positionWS.xz;
                float2 mapUV = (wp - _PisteLightRect.xy) * _PisteLightRect.zw;
                half lamps = SAMPLE_TEXTURE2D(_PisteLight, sampler_PisteLight, mapUV).r;
                half night = saturate((half)_MountainNight);
                surface.emission = albedo * _LampColor.rgb * (lamps * night * 0.95h);

                half dusk = saturate((half)_TerrainSunMix.z * 0.58h + (half)_TerrainSunMix.x * 0.24h);
                half windowLit = max(night, dusk);
                if (windowLit > 0.001h)
                {
                    if (_VillageLightRect.z > 0.0)
                    {
                        float2 vUV = (wp - _VillageLightRect.xy) * _VillageLightRect.zw;
                        if (vUV.x > 0.0 && vUV.x < 1.0 && vUV.y > 0.0 && vUV.y < 1.0)
                        {
                            half2 warm = SAMPLE_TEXTURE2D_LOD(_VillageLight, sampler_VillageLight, vUV, 0).rg;
                            surface.emission += albedo * half3(1.06h, 0.72h, 0.34h) * (warm.r * night * 0.34h);
                            surface.emission += albedo * half3(1.12h, 0.66h, 0.28h) * (warm.g * windowLit * 0.28h);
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
                            half t = saturate(1.0h - (half)(dot(delta, delta) * pool.z));
                            hutGlow += t * t * (3.0h - 2.0h * t) * (half)pool.w;
                        }
                        surface.emission += albedo * half3(1.10h, 0.68h, 0.30h) * (min(1.0h, hutGlow) * windowLit * 0.34h);
                    }
                }

                // Match the surrounding snow's soft glacial subsurface tint in shadows.
                Light sun = GetMainLight(data.shadowCoord);
                half rawNdotL = (half)dot(grooveN, sun.direction);
                half inShadow = (1.0h - saturate(sun.shadowAttenuation * terrain.x * saturate(rawNdotL * 2.5h))) * nightMask;
                half sssLift = 0.045h * inShadow * TerrainSkyShade(terrain.y) * lerp(0.55h, 1.0h, ao);
                surface.emission += albedo * rawGI * half3(0.70h, 0.85h, 1.04h) * (sssLift * 2.1h);

                half4 colour = UniversalFragmentPBR(data, surface);
                {
                    BRDFData brdf;
                    half a = surface.alpha;
                    InitializeBRDFData(surface.albedo, surface.metallic, surface.specular, surface.smoothness, a, brdf);
                    colour.rgb = max(colour.rgb + LightingPhysicallyBased(brdf, sun, grooveN, data.viewDirectionWS) * (terrain.x - 1.0h), 0.0h);
                }
                // The trench floor sits in the shade of its own walls: deep blue, the lit wall and sunny berm stay bright.
                if (trench) colour.rgb *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.50h, 0.64h, 0.92h), pit * saturate((half)(0.35 + trenchAmt * 1.4)));
                colour.rgb = MixFog(colour.rgb, data.fogCoord);
                return half4(colour.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
