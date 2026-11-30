// Snow: URP PBR surface with multi-scale wind/grain detail normals, corduroy ridges on
// groomed pistes, soft powder feel off piste, cool alpine shadows, subtle subsurface
// scattering, anti-aliased view-dependent crystal sparkle, night floodlights and fog.
Shader "Mountain/Snow"
{
    Properties
    {
        _BaseMap ("Detail", 2D) = "white" {}
        _SnowMap ("Packed Detail (H, dHx, dHz, Grain)", 2D) = "gray" {}
        _BaseColor ("Colour", Color) = (0.96, 0.975, 1, 1)
        _ShadowTint ("Shadow tint", Color) = (0.76, 0.86, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.24
        _Relief ("Relief", Range(0, 4)) = 1.0
        _Corduroy ("Corduroy", Range(0, 2)) = 1.0
        _Glitter ("Glitter", Range(0, 4)) = 1.35
        [NoScaleOffset] _PisteLight ("Floodlight map", 2D) = "black" {}
        _PisteLightArea ("Map half size (m)", Float) = 768
        _LampColor ("Floodlight colour", Color) = (1, 0.86, 0.62, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
            TEXTURE2D(_SnowMap);    SAMPLER(sampler_SnowMap);
            TEXTURE2D(_PisteLight); SAMPLER(sampler_PisteLight);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half _Smoothness;
                half _Relief;
                half _Corduroy;
                half _Glitter;
                float _PisteLightArea;
                half4 _LampColor;
            CBUFFER_END

            float _MountainNight;       // set globally by the environment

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

                half density = (half)smoothstep(0.75, 0.94, Hash(cell + seedOffset + 23.1));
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
                half4 macroS = SAMPLE_TEXTURE2D(_SnowMap, sampler_SnowMap, uvMacro);
                half2 dMacro = (macroS.gb - 0.5h) * 2.0h;
                half2 gradMacroWS = half2(dMacro.x * 0.866h + dMacro.y * 0.5h,
                                          -dMacro.x * 0.5h + dMacro.y * 0.866h);

                // Scale 2: mid wind-packed ripples / sastrugi (~9 m), softly stretched across wind.
                float2 uvMid = float2(wp.x * 0.94 + wp.y * 0.34,
                                      (-wp.x * 0.34 + wp.y * 0.94) * 1.65) * 0.115;
                half4 midS = SAMPLE_TEXTURE2D(_SnowMap, sampler_SnowMap, uvMid);
                half2 dMid = (midS.gb - 0.5h) * 2.0h;
                half2 gradMidWS = half2(dMid.x * 0.94h - dMid.y * 0.561h,
                                        dMid.x * 0.34h + dMid.y * 1.551h);

                // Scale 3: close crystalline grain (~1.2 m); skipped on WebGL 2 / mobile to stay at 3 taps total.
                #if !defined(SHADER_API_GLES3) && !defined(SHADER_API_MOBILE)
                    half fineFade = saturate((half)(1.0 - distanceToEye / 38.0));
                    float2 uvFine = float2(wp.x * 0.7071 - wp.y * 0.7071, wp.x * 0.7071 + wp.y * 0.7071) * 0.82;
                    half4 fineS = SAMPLE_TEXTURE2D(_SnowMap, sampler_SnowMap, uvFine);
                    half2 dFine = (fineS.gb - 0.5h) * 2.0h;
                    half2 gradFineWS = half2(dFine.x * 0.7071h + dFine.y * 0.7071h,
                                             -dFine.x * 0.7071h + dFine.y * 0.7071h);
                    half microGrain = fineS.a - 0.5h;
                #else
                    half fineFade = 0.0h;
                    half2 gradFineWS = half2(0.0h, 0.0h);
                    half microGrain = (midS.a - 0.5h) * saturate((half)(1.0 - distanceToEye / 26.0));
                #endif

                half macroFade = saturate((half)(1.0 - distanceToEye / 760.0)) * (0.36h + 0.64h * offPiste);
                half midFade = saturate((half)(1.0 - distanceToEye / 145.0)) * (0.26h + 0.74h * offPiste);
                half fineWeight = fineFade * (0.42h + 0.58h * offPiste);

                half2 totalGrad = gradMacroWS * (0.30h * macroFade)
                                + gradMidWS * (0.48h * midFade)
                                + gradFineWS * (0.28h * fineWeight);
                float3 detailSlope = float3(-totalGrad.x, 0.0, -totalGrad.y) * (float)(_Relief * 0.62h);
                float3 normal = normalize(baseN + detailSlope - baseN * dot(baseN, detailSlope));

                // Groomed piste corduroy: physical tilted normal ridges (~18 cm spacing) with
                // subtle snowcat pass variation, strictly on groomed pistes and anti-aliased cleanly.
                half cordAO = 1.0h;
                half cordMask = smoothstep(0.55h, 0.82h, groomed) * _Corduroy;
                half cordDist = saturate((half)(1.0 - distanceToEye / 62.0));
                if (cordMask * cordDist > 0.002h)
                {
                    float ridge = i.groom.x * (6.2831853 / 0.18);
                    float ridgeFw = max(fwidth(ridge), 1e-4);
                    half aa = saturate((half)(1.45 - ridgeFw * 0.65));
                    half catPass = 0.82h + 0.18h * saturate((half)(abs(sin(i.groom.x * (3.14159265 / 4.2))) * 6.0));
                    half cordW = cordMask * cordDist * aa * catPass;

                    float3 px = ddx(i.positionWS);
                    float3 py = ddy(i.positionWS);
                    float gx = ddx(i.groom.x);
                    float gy = ddy(i.groom.x);
                    float areaSign = dot(cross(px, py), baseN) >= 0.0 ? 1.0 : -1.0;
                    float3 acrossRaw = (cross(py, baseN) * gx + cross(baseN, px) * gy) * areaSign;
                    float acrossLen = length(acrossRaw);
                    float3 acrossWS = acrossLen > 1e-5 ? acrossRaw / acrossLen : float3(1.0, 0.0, 0.0);

                    normal = normalize(normal + acrossWS * (cos(ridge) * 0.24 * (float)cordW));
                    cordAO = 1.0h - (0.5h - 0.5h * (half)sin(ridge)) * 0.055h * cordW;
                }

                // Subtle multi-scale snow colour variation: wind crests slightly cleaner/warmer,
                // hollows & packed depressions slightly cooler, groomed pistes slightly crisper.
                half macroH = macroS.r - 0.5h;
                half midH = midS.r - 0.5h;
                half nearFade = saturate((half)(1.0 - distanceToEye / 95.0));
                half shadeVar = macroH * 0.055h + midH * (0.045h * nearFade * (0.35h + 0.65h * offPiste))
                              + microGrain * (0.032h * nearFade);

                half3 warmCool = lerp(half3(0.975h, 0.99h, 1.02h), half3(1.015h, 1.005h, 0.99h),
                                      saturate(0.5h + macroH * 1.4h + midH * 0.6h));
                half3 albedo = _BaseColor.rgb * warmCool * (1.0h + shadeVar);
                albedo = lerp(albedo, _BaseColor.rgb * 1.015h, groomed * 0.35h);
                albedo = saturate(albedo);

                half cavityAO = saturate(1.0h + (midH * 0.09h * offPiste + microGrain * 0.04h) * nearFade) * cordAO;

                // Wind-scoured steep faces & packed groomed runs catch slightly crisper sheen;
                // off-piste powder reads softer and more velvety.
                half windScour = smoothstep(0.88h, 0.66h, (half)baseN.y) * offPiste;
                half smoothness = saturate(_Smoothness + groomed * 0.08h - offPiste * 0.06h
                                           + windScour * 0.07h + microGrain * 0.05h * nearFade);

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
                data.bakedGI = rawGI * shadowShift * cavityTint;
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = smoothness;
                surface.occlusion = cavityAO;
                surface.alpha = 1;

                // Night floodlit pistes.
                float2 mapUV = wp / (_PisteLightArea * 2.0) + 0.5;
                half lamps = SAMPLE_TEXTURE2D(_PisteLight, sampler_PisteLight, mapUV).r;
                surface.emission = albedo * _LampColor.rgb * (lamps * (half)_MountainNight * 0.95h);

                // Main light for subsurface snow wrap, grazing powder sheen and anti-aliased sparkle.
                // Only read shadow map within shadow range to avoid wasted shadow taps on far snow.
                #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                    const float shadowDetailDist = 58.0;
                    const float sparkleDist = 32.0;
                #else
                    const float shadowDetailDist = 145.0;
                    const float sparkleDist = 42.0;
                #endif

                // HLSL has no ?: between two structs.
                Light sun = GetMainLight();
                if (distanceToEye < shadowDetailDist) sun = GetMainLight(data.shadowCoord);
                half rawNdotL = (half)dot(normal, sun.direction);
                half sunVis = sun.shadowAttenuation * sun.distanceAttenuation * nightMask;

                // Subtle subsurface wrap & forward-scatter glow in snow crystals.
                half wrap = saturate((rawNdotL + 0.36h) / 1.36h) - saturate(rawNdotL);
                half fresnel = pow(max(1.0h - (half)saturate(dot(normal, viewDir)), 1e-4h), 4.0h);
                half backScatter = pow(max((half)saturate(dot(viewDir, -sun.direction + normal * 0.45)), 1e-4h), 3.0h);
                surface.emission += albedo * sun.color
                                    * ((wrap * 0.13h + backScatter * (0.05h + 0.08h * offPiste) * (0.45h + 0.55h * fresnel)) * sunVis);
                surface.emission += rawGI * shadowShift * (fresnel * (0.05h + 0.05h * offPiste) * nightMask);

                // Anti-aliased view-dependent crystal sparkle close to the camera.
                if (_Glitter > 0.001h && distanceToEye < sparkleDist && sunVis > 0.02h && rawNdotL > 0.02h)
                {
                    float footprint = max(length(fwidth(wp)), 1e-4);
                    float3 halfVec = normalize(sun.direction + viewDir);
                    #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                        half glint = SparkleOctave(wp, 0.24, footprint, baseN, halfVec, 0.0);
                    #else
                        half glint = SparkleOctave(wp, 0.13, footprint, baseN, halfVec, 0.0) * 0.95h
                                   + SparkleOctave(wp, 0.30, footprint, baseN, halfVec, 41.2) * 0.70h;
                    #endif
                    half distFade = saturate((half)(1.0 - distanceToEye / sparkleDist));
                    half powderBoost = lerp(1.18h, 0.72h, groomed);
                    surface.emission += sun.color * (glint * _Glitter * sunVis * saturate(rawNdotL * 3.5h)
                                                     * distFade * powderBoost * 1.6h);
                }

                half4 colour = UniversalFragmentPBR(data, surface);

                // Gentle alpine aerial perspective on mid-to-far slopes before full linear fog.
                half aerial = smoothstep(190.0h, 1350.0h, (half)distanceToEye) * 0.13h * nightMask;
                colour.rgb = lerp(colour.rgb, unity_FogColor.rgb, aerial);
                colour.rgb = MixFog(colour.rgb, data.fogCoord);
                return colour;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
