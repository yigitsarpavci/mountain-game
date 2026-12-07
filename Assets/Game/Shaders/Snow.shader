// Snow: URP PBR surface with multi-scale wind/grain detail normals, corduroy ridges on
// groomed pistes, soft powder feel off piste, cool alpine shadows, subtle subsurface
// scattering, anti-aliased view-dependent crystal sparkle, night floodlights and fog.
Shader "Mountain/Snow"
{
    Properties
    {
        _BaseMap ("Detail", 2D) = "white" {}
        _BaseColor ("Colour", Color) = (0.96, 0.975, 1, 1)
        _ShadowTint ("Shadow tint", Color) = (0.76, 0.86, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.24
        _Relief ("Relief", Range(0, 4)) = 1.0
        _Corduroy ("Corduroy", Range(0, 2)) = 1.0
        _Grain ("Grain", Range(0, 2)) = 1.0
        _Glitter ("Glitter", Range(0, 4)) = 1.35
        [NoScaleOffset] _PisteLight ("Floodlight map", 2D) = "black" {}
        _PisteLightRect ("Floodlight map: corner, one over size", Vector) = (-768, -768, 0.00065, 0.00065)
        _LampColor ("Floodlight colour", Color) = (1, 0.86, 0.62, 1)
        // Scanned snow (Poly Haven snow_02, CC0): one more, finer octave of relief up close,
        // desktop only. Set up by ScannedTextures.ApplySnow in the editor.
        [Toggle(_SCANNED)] _Scanned ("Scanned snow", Float) = 0
        [NoScaleOffset] _ScanAlbedo ("Scanned albedo", 2D) = "grey" {}
        [NoScaleOffset][Normal] _ScanNormal ("Scanned normal", 2D) = "bump" {}
        [NoScaleOffset] _ScanRough ("Scanned roughness", 2D) = "grey" {}
        _ScanScale ("Scanned tile (m)", Float) = 2.5
        _ScanStrength ("Scanned strength", Range(0, 1)) = 1
        _ScanAlbedoMean ("Scanned albedo mean (linear)", Vector) = (0.214, 0.214, 0.214, 1)
        _ScanRoughMean ("Scanned roughness mean", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        // Shared by every pass so the SRP Batcher sees one material layout (UsePass from Lit
        // brought Lit's own, different UnityPerMaterial and made the snow unbatchable).
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadowTint;
            half _Smoothness;
            half _Relief;
            half _Corduroy;
            half _Grain;
            half _Glitter;
            float4 _PisteLightRect;
            half4 _LampColor;
            half4 _ScanAlbedoMean;
            float _ScanScale;
            half _ScanStrength;
            half _ScanRoughMean;
            half _Scanned;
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
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma shader_feature_local_fragment _SCANNED

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #if defined(_SCANNED) && !defined(SHADER_API_GLES3) && !defined(SHADER_API_MOBILE)
                #define SNOW_SCANNED 1
                TEXTURE2D(_ScanAlbedo); SAMPLER(sampler_ScanAlbedo);    // shared by all three
                TEXTURE2D(_ScanNormal);
                TEXTURE2D(_ScanRough);
            #endif

            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
            // Drawn by SnowTextures when the game starts, shared by every snow material.
            TEXTURE2D(_SnowDriftMap); SAMPLER(sampler_SnowDriftMap);
            TEXTURE2D(_SnowGrainMap); SAMPLER(sampler_SnowGrainMap);
            TEXTURE2D(_PisteLight); SAMPLER(sampler_PisteLight);
            #include "TerrainLight.hlsl"

            float _MountainNight;       // set globally by the environment
            // Soft warm pools from village street lamps, chalet windows and summit huts (WarmSnowLights).
            TEXTURE2D(_VillageLight); SAMPLER(sampler_VillageLight);
            float4 _VillageLightRect;   // corner (x, z), one over size; zero when none
            float4 _WarmLightPools[16]; // xy: centre, z: 1/radius^2, w: strength
            float _WarmLightCount;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float2 groom      : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half   fog        : TEXCOORD3;
                float2 groom      : TEXCOORD4;  // x: metres from run centre, y: groomed weight 0..1
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.groom = input.groom;
                return o;
            }

            // Sin-free hash: avoids WebGL/GLES3 precision banding at large world coordinates.
            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Anti-aliased crystal sparkle octave: fades out before cells shrink below pixel
            // resolution so glints swell and fade smoothly instead of shimmering.
            half SparkleOctave(float2 wp, float cellSize, float footprint, float3 baseN, float3 halfVec, float seedOffset)
            {
                half nyquist = (half)smoothstep(cellSize * 0.55, cellSize * 0.16, footprint);
                if (nyquist <= 0.001h) return 0.0h;

                float2 scaled = wp / cellSize;
                float2 cell = floor(scaled);
                float2 local = frac(scaled) - 0.5;
                float2 jitter = (float2(Hash(cell + seedOffset + 1.7), Hash(cell + seedOffset + 9.3)) - 0.5) * 0.56;
                float d = length(local - jitter);

                float spotRadius = max(0.16, (footprint / cellSize) * 0.65);
                half spot = (half)smoothstep(spotRadius, spotRadius * 0.22, d);

                float2 facetTilt = (float2(Hash(cell + seedOffset + 3.1), Hash(cell + seedOffset + 13.7)) - 0.5) * 0.92;
                float3 facet = normalize(baseN + float3(facetTilt.x, 0.0, facetTilt.y));
                half ndh = (half)saturate(dot(facet, halfVec));
                half glint = smoothstep(0.942h, 0.996h, ndh);
                glint *= glint;

                half density = (half)smoothstep(0.66, 0.9, Hash(cell + seedOffset + 23.1));
                return glint * spot * density * nyquist;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 baseN = normalize(i.normalWS);
                float3 toEye = GetCameraPositionWS() - i.positionWS;
                float distanceToEye = length(toEye);
                float3 viewDir = toEye / max(distanceToEye, 1e-4);

                half groomed = saturate((half)i.groom.y);
                half offPiste = 1.0h - groomed;
                half nightMask = 1.0h - saturate((half)_MountainNight);
                float2 wp = i.positionWS.xz;

                // Multi-scale packed snow detail (R: height, G/B: analytical dH/dx, dH/dz, A: fine grain).
                // Scale 1: macro wind drifts & snow pillows (~58 m), readable near and far.
                float2 uvMacro = float2(wp.x * 0.866 - wp.y * 0.5, wp.x * 0.5 + wp.y * 0.866) * 0.0172;
                half4 macroS = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, uvMacro);
                half2 dMacro = (macroS.gb - 0.5h) * 2.0h;
                half2 gradMacroWS = half2(dMacro.x * 0.866h + dMacro.y * 0.5h,
                                          -dMacro.x * 0.5h + dMacro.y * 0.866h);

                // Scale 2: mid wind-packed ripples / sastrugi (~9 m), softly stretched across wind.
                float2 uvMid = float2(wp.x * 0.94 + wp.y * 0.34,
                                      (-wp.x * 0.34 + wp.y * 0.94) * 1.65) * 0.115;
                half4 midS = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, uvMid);
                half2 dMid = (midS.gb - 0.5h) * 2.0h;
                half2 gradMidWS = half2(dMid.x * 0.94h - dMid.y * 0.561h,
                                        dMid.x * 0.34h + dMid.y * 1.551h);

                // Scale 3: loose snow, grain by grain. One tile of 1.25 m (granules of a centimetre
                // or two, a few clods of five); on the desktop a second, wider one breaks up the
                // repeat, and the grains are given depth and cast small shadows of their own.
                Light sunNow = GetMainLight();
                half grainFade = saturate((half)(1.15 - distanceToEye / 70.0));
                float2 uvGrain = float2(wp.x * 0.7071 - wp.y * 0.7071, wp.x * 0.7071 + wp.y * 0.7071) / 1.25;
                float2 grainDx = ddx(uvGrain), grainDy = ddy(uvGrain);
                half grainShadow = 0.0h;
                #if !defined(SHADER_API_GLES3) && !defined(SHADER_API_MOBILE)
                    // Depth: the pattern shifts against the view, as lumps do.
                    half deep = SAMPLE_TEXTURE2D_GRAD(_SnowGrainMap, sampler_SnowGrainMap, uvGrain, grainDx, grainDy).r;
                    float2 viewFlat = float2(viewDir.x * 0.7071 - viewDir.z * 0.7071, viewDir.x * 0.7071 + viewDir.z * 0.7071);
                    uvGrain += viewFlat / max(viewDir.y, 0.35) * ((deep - 0.5h) * 0.022 / 1.25) * grainFade;
                    half4 fineS = SAMPLE_TEXTURE2D_GRAD(_SnowGrainMap, sampler_SnowGrainMap, uvGrain, grainDx, grainDy);
                    float2 sunFlat = float2(sunNow.direction.x * 0.7071 - sunNow.direction.z * 0.7071,
                                            sunNow.direction.x * 0.7071 + sunNow.direction.z * 0.7071);
                    sunFlat /= max(length(sunFlat), 1e-3);
                    half toward = SAMPLE_TEXTURE2D_GRAD(_SnowGrainMap, sampler_SnowGrainMap, uvGrain + sunFlat * (0.016 / 1.25), grainDx, grainDy).r;
                    grainShadow = saturate((toward - fineS.r - 0.035h) * 4.2h) * grainFade;

                    float2 uvClod = float2(wp.x * 0.9397 + wp.y * 0.3420, -wp.x * 0.3420 + wp.y * 0.9397) / 4.3;
                    half4 clodS = SAMPLE_TEXTURE2D(_SnowGrainMap, sampler_SnowGrainMap, uvClod);
                    half2 dClod = (clodS.gb - 0.5h) * 2.0h;
                    half2 gradClodWS = half2(dClod.x * 0.9397h - dClod.y * 0.3420h, dClod.x * 0.3420h + dClod.y * 0.9397h);
                #else
                    half4 fineS = SAMPLE_TEXTURE2D(_SnowGrainMap, sampler_SnowGrainMap, uvGrain);
                    half4 clodS = fineS;
                    half2 gradClodWS = half2(0.0h, 0.0h);
                #endif
                half2 dFine = (fineS.gb - 0.5h) * 2.0h;
                half2 gradFineWS = half2(dFine.x * 0.7071h + dFine.y * 0.7071h,
                                         -dFine.x * 0.7071h + dFine.y * 0.7071h);
                // Rolled snow is finer and flatter than what the wind and skiers leave beside it.
                half grainWeight = _Grain * grainFade * (0.66h + 0.34h * offPiste);
                half microGrain = (fineS.a - 0.5h) * _Grain * grainFade;
                half hollow = saturate((0.46h - fineS.r) * 2.4h) * grainWeight;
                // Untouched powder lies in soft pillows, not wind-packed clods: off the runs the lumps are low and round.
                half clodH = (clodS.r - 0.42h) * saturate((half)(1.0 - distanceToEye / 120.0)) * _Grain * offPiste * 0.4h;

                // Scanned snow: a finer octave of real crust and grain at your feet (desktop only).
                // Laid flat from above, turned off the grid of the other layers.
                float3 scanSlope = float3(0.0, 0.0, 0.0);
                half scanTone = 1.0h, scanGloss = 0.0h;
                #if defined(SNOW_SCANNED)
                {
                    float inv = 1.0 / max(_ScanScale, 0.01);
                    float2 uvScan = float2(wp.x * 0.9205 - wp.y * 0.3907, wp.x * 0.3907 + wp.y * 0.9205) * inv;
                    float2 scanDx = ddx(uvScan), scanDy = ddy(uvScan);
                    half scanW = saturate((half)((60.0 - distanceToEye) / 35.0)) * _ScanStrength;
                    if (scanW > 0.001h)
                    {
                        half3 tn = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_ScanNormal, sampler_ScanAlbedo, uvScan, scanDx, scanDy));
                        half3 sa = SAMPLE_TEXTURE2D_GRAD(_ScanAlbedo, sampler_ScanAlbedo, uvScan, scanDx, scanDy).rgb;
                        half sr = SAMPLE_TEXTURE2D_GRAD(_ScanRough, sampler_ScanAlbedo, uvScan, scanDx, scanDy).r;
                        // Back from the turned frame to the world's x and z. Groomed snow is
                        // rolled flatter than the loose snow beside the runs.
                        half lay = scanW * (0.55h + 0.45h * offPiste);
                        scanSlope = float3(tn.x * 0.9205 + tn.y * 0.3907, 0.0, -tn.x * 0.3907 + tn.y * 0.9205) * (float)(lay * 0.6h);
                        // Only a little of its light and dark: the snow stays white.
                        half lum = dot(sa, half3(0.2126h, 0.7152h, 0.0722h));
                        half meanLum = max(dot(_ScanAlbedoMean.rgb, half3(0.2126h, 0.7152h, 0.0722h)), 0.05h);
                        scanTone = lerp(1.0h, clamp(lum / meanLum, 0.88h, 1.08h), lay * 0.5h);
                        scanGloss = (_ScanRoughMean - sr) * 0.25h * lay;
                    }
                }
                #endif

                half macroFade = saturate((half)(1.0 - distanceToEye / 760.0)) * (0.36h + 0.64h * offPiste);
                half midFade = saturate((half)(1.0 - distanceToEye / 145.0)) * (0.26h + 0.74h * offPiste);
                half2 totalGrad = gradMacroWS * (0.40h * macroFade)
                                + gradMidWS * (0.62h * midFade)
                                + gradFineWS * (0.80h * grainWeight)
                                + gradClodWS * (0.42h * saturate((half)(1.0 - distanceToEye / 95.0)) * _Grain * (0.15h + 0.3h * offPiste));
                float3 detailSlope = float3(-totalGrad.x, 0.0, -totalGrad.y) * (float)(_Relief * 0.62h) + scanSlope * (float)_Relief;
                float3 normal = normalize(baseN + detailSlope - baseN * dot(baseN, detailSlope));

                // Groomed piste corduroy: physical tilted normal ridges (~18 cm spacing) with
                // subtle snowcat pass variation, strictly on groomed pistes and anti-aliased cleanly.
                half cordAO = 1.0h;
                half cordMask = smoothstep(0.55h, 0.82h, groomed) * _Corduroy;
                half cordDist = saturate((half)(1.0 - distanceToEye / 62.0));
                if (cordMask * cordDist > 0.002h)
                {
                    float ridge = i.groom.x * (6.2831853 / 0.14);
                    float ridgeFw = max(fwidth(ridge), 1e-4);
                    half aa = saturate((half)(1.45 - ridgeFw * 0.65));
                    half catPass = 0.82h + 0.18h * saturate((half)(abs(sin(i.groom.x * (3.14159265 / 4.2))) * 6.0));
                    half broken = saturate(0.35h + midS.r * 0.9h + (clodS.r - 0.5h) * 0.8h);
                    half cordW = cordMask * cordDist * aa * catPass * broken * (1.0h - hollow * 0.5h);

                    float3 px = ddx(i.positionWS);
                    float3 py = ddy(i.positionWS);
                    float gx = ddx(i.groom.x);
                    float gy = ddy(i.groom.x);
                    float areaSign = dot(cross(px, py), baseN) >= 0.0 ? 1.0 : -1.0;
                    float3 acrossRaw = (cross(py, baseN) * gx + cross(baseN, px) * gy) * areaSign;
                    float acrossLen = length(acrossRaw);
                    float3 acrossWS = acrossLen > 1e-5 ? acrossRaw / acrossLen : float3(1.0, 0.0, 0.0);

                    ridge += (fineS.r - 0.5) * 1.6;              // ragged edges, crumbs spilt over them
                    normal = normalize(normal + acrossWS * (cos(ridge) * 0.20 * (float)cordW));
                    cordAO = 1.0h - (0.5h - 0.5h * (half)sin(ridge)) * 0.055h * cordW;
                }

                // Subtle multi-scale snow colour variation: wind crests slightly cleaner/warmer,
                // hollows & packed depressions slightly cooler, groomed pistes slightly crisper.
                half macroH = macroS.r - 0.5h;
                half midH = midS.r - 0.5h;
                half nearFade = saturate((half)(1.0 - distanceToEye / 95.0));
                half shadeVar = macroH * 0.055h + midH * (0.045h * nearFade * (0.35h + 0.65h * offPiste))
                              + microGrain * 0.075h + clodH * 0.07h;

                half3 warmCool = lerp(half3(0.975h, 0.99h, 1.02h), half3(1.015h, 1.005h, 0.99h),
                                      saturate(0.5h + macroH * 1.4h + midH * 0.6h));
                half3 albedo = _BaseColor.rgb * warmCool * (1.0h + shadeVar) * scanTone;
                albedo = lerp(albedo, _BaseColor.rgb * 1.015h, groomed * 0.35h);
                // Between the grains the light is blue; so is the little shade each one throws.
                albedo *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.865h, 0.905h, 0.97h), hollow * 0.75h);
                albedo *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.80h, 0.865h, 0.96h),
                               grainShadow * _Grain * nightMask * saturate((half)sunNow.direction.y * 4.0h));
                albedo = saturate(albedo);

                half cavityAO = saturate(1.0h + midH * 0.09h * offPiste * nearFade - hollow * 0.22h) * cordAO;

                // Wind-scoured steep faces & packed groomed runs catch slightly crisper sheen;
                // off-piste powder reads softer and more velvety.
                half windScour = smoothstep(0.88h, 0.66h, (half)baseN.y) * offPiste;
                half smoothness = saturate(_Smoothness + groomed * 0.08h - offPiste * 0.06h
                                           + windScour * 0.07h + microGrain * 0.12h + scanGloss);

                InputData data = (InputData)0;
                data.positionWS = i.positionWS;
                data.positionCS = i.positionCS;
                data.normalWS = normal;
                data.viewDirectionWS = viewDir;
                data.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                data.fogCoord = i.fog;
                half3 rawGI = SampleSH(normal);
                // Cool alpine sky bounce in shadows (disabled at night so floodlights stay warm).
                half3 shadowShift = lerp(half3(1.0h, 1.0h, 1.0h), _ShadowTint.rgb * 1.14h, nightMask * 0.78h);
                half3 cavityTint = lerp(half3(0.91h, 0.96h, 1.05h), half3(1.0h, 1.0h, 1.0h), cavityAO);
                half2 terrain = TerrainLightAt(i.positionWS);
                data.bakedGI = rawGI * shadowShift * cavityTint * TerrainSkyShade(terrain.y);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = smoothness;
                surface.occlusion = cavityAO;
                surface.alpha = 1;

                // Night floodlit pistes, plus warm street-lamp, chalet-window and summit-hut snow pools.
                float2 mapUV = (wp - _PisteLightRect.xy) * _PisteLightRect.zw;
                half lamps = SAMPLE_TEXTURE2D(_PisteLight, sampler_PisteLight, mapUV).r;
                half night = saturate((half)_MountainNight);
                surface.emission = albedo * _LampColor.rgb * (lamps * night * 0.95h);

                // Matches LampGlow: street lamps come on at night; chalet windows warm up at dusk too.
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

                // Main light for subsurface snow wrap, grazing powder sheen and anti-aliased sparkle.
                // Only read shadow map within shadow range to avoid wasted shadow taps on far snow.
                #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                    const float shadowDetailDist = 58.0;
                    const float sparkleDist = 32.0;
                #else
                    const float shadowDetailDist = 145.0;
                    const float sparkleDist = 75.0;
                #endif

                // HLSL has no ?: between two structs.
                Light sun = sunNow;
                if (distanceToEye < shadowDetailDist) sun = GetMainLight(data.shadowCoord);
                half rawNdotL = (half)dot(normal, sun.direction);
                half sunVis = sun.shadowAttenuation * sun.distanceAttenuation * nightMask * terrain.x;

                // Subtle subsurface wrap & forward-scatter glow in snow crystals, with dawn/dusk
                // alpenglow warmth on sunlit crests and glacial blue subsurface bounce in shadows.
                half alpenglow = saturate((half)_TerrainSunMix.x * 0.65h + (half)_TerrainSunMix.z) * nightMask;
                half wrap = saturate((rawNdotL + 0.36h) / 1.36h) - saturate(rawNdotL);
                half fresnel = pow(max(1.0h - (half)saturate(dot(normal, viewDir)), 1e-4h), 4.0h);
                half backScatter = pow(max((half)saturate(dot(viewDir, -sun.direction + normal * 0.45)), 1e-4h), 3.0h);
                half shadowBleed = lerp(0.28h, 1.0h, sun.shadowAttenuation) * sun.distanceAttenuation * nightMask * lerp(0.25h, 1.0h, terrain.x);
                half3 litWrap = lerp(half3(1.0h, 0.98h, 0.95h), half3(1.06h, 0.90h, 0.80h), alpenglow * 0.65h);
                half3 wrapTint = lerp(half3(0.76h, 0.90h, 1.05h), litWrap, saturate(sunVis * saturate(rawNdotL + 0.25h)));
                surface.emission += albedo * sun.color * wrapTint * (wrap * (0.14h + 0.08h * offPiste) * shadowBleed);
                surface.emission += albedo * sun.color * (backScatter * (0.05h + 0.14h * offPiste) * (0.45h + 0.55h * fresnel) * sunVis);
                surface.emission += rawGI * shadowShift * (fresnel * (0.05h + 0.05h * offPiste) * nightMask);

                // Soft subsurface tint inside shadows so shaded snow reads as translucent ice rather than flat grey.
                half inShadow = (1.0h - saturate(sun.shadowAttenuation * terrain.x * saturate(rawNdotL * 2.5h))) * nightMask;
                half3 sssShadowTint = lerp(half3(0.70h, 0.85h, 1.04h), half3(0.66h, 0.78h, 1.08h), alpenglow * 0.55h);
                half sssLift = (0.045h + 0.035h * offPiste) * inShadow * TerrainSkyShade(terrain.y) * lerp(0.62h, 1.0h, cavityAO);
                surface.emission += albedo * (rawGI * sssShadowTint * (sssLift * 2.1h)
                                              + sun.color * sssShadowTint * (sssLift * 0.20h * saturate((half)sun.direction.y * 3.0h)));

                // Anti-aliased view-dependent crystal sparkle close to the camera: crisp by day, faint silver-blue under clear moonlight.
                half moonVis = sun.shadowAttenuation * sun.distanceAttenuation * night * terrain.x
                             * saturate((half)_TerrainShadowStrength * 5.5h) * 0.28h;
                half sparkleVis = sunVis + moonVis;
                if (_Glitter > 0.001h && distanceToEye < sparkleDist && sparkleVis > 0.02h && rawNdotL > 0.02h)
                {
                    float footprint = max(length(fwidth(wp)), 1e-4);
                    float3 halfVec = normalize(sun.direction + viewDir);
                    #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                        half glint = SparkleOctave(wp, 0.14, footprint, baseN, halfVec, 0.0) * 0.85h
                                   + SparkleOctave(wp, 0.28, footprint, baseN, halfVec, 41.2) * 0.80h;
                    #else
                        // Single grains at your feet, crystals a stride away, and further out the
                        // big glints of wind crust: real snow glitters grain by grain at every range.
                        half glint = SparkleOctave(wp, 0.065, footprint, baseN, halfVec, 77.7) * 0.85h
                                   + SparkleOctave(wp, 0.13, footprint, baseN, halfVec, 0.0) * 0.95h
                                   + SparkleOctave(wp, 0.30, footprint, baseN, halfVec, 41.2) * 0.75h
                                   + SparkleOctave(wp, 0.62, footprint, baseN, halfVec, 19.9) * 0.6h;
                    #endif
                    half distFade = sqrt(saturate((half)(1.0 - distanceToEye / sparkleDist)));
                    half powderBoost = lerp(1.20h, 0.75h, groomed);
                    // Glints flare brightest along the forward sun-path and stay quieter looking away.
                    half towardSun = (half)saturate(dot(-viewDir, sun.direction));
                    half sunPath = 0.62h + 1.28h * towardSun * towardSun;
                    half3 glintTint = lerp(lerp(half3(0.95h, 0.98h, 1.06h), half3(1.08h, 1.03h, 0.93h), towardSun),
                                           half3(0.82h, 0.92h, 1.08h), night);
                    surface.emission += sun.color * glintTint * (glint * _Glitter * sparkleVis * saturate(rawNdotL * 3.5h)
                                                                 * distFade * powderBoost * sunPath * 1.65h);
                }

                half4 colour = UniversalFragmentPBR(data, surface);
                // The far ridges' shade on the direct sun, which the lighting above knows nothing of.
                {
                    BRDFData brdf;
                    half alpha = surface.alpha;
                    InitializeBRDFData(surface.albedo, surface.metallic, surface.specular, surface.smoothness, alpha, brdf);
                    // Take back only sun that was put in: just past the detail range the lighting above
                    // still has real shadows, so read them there too.
                    Light shadeSun = sun;
                    if (terrain.x < 0.999h && distanceToEye >= shadowDetailDist && distanceToEye < shadowDetailDist * 1.5) shadeSun = GetMainLight(data.shadowCoord);
                    colour.rgb = max(colour.rgb + LightingPhysicallyBased(brdf, shadeSun, normal, viewDir) * (terrain.x - 1.0h), 0.0h);
                }

                // Gentle alpine aerial perspective on mid-to-far slopes before full linear fog.
                half aerial = smoothstep(190.0h, 1350.0h, (half)distanceToEye) * 0.13h * nightMask;
                colour.rgb = lerp(colour.rgb, unity_FogColor.rgb, aerial);
                colour.rgb = MixFog(colour.rgb, data.fogCoord);
                return colour;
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
