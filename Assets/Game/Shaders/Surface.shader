// Everything solid that is not the snowfield: wood, stone, plaster, paint, steel, needles, cloth
// and skin. It reads the same settings as URP's Lit (_BaseMap, _BaseColor, _Smoothness, _Metallic,
// _BumpMap, _EmissionColor), so the builders keep setting them as before, and adds what makes
// those things look real in the mountains:
//  - fine relief from the shared snow grain pattern, projected from the sides and above, so it
//    needs no UVs or tangents (the generated trees, rocks and merged meshes carry neither);
//  - colour and gloss that wander a little from patch to patch, as no real surface is even;
//  - snow lying on whatever faces up, with a dark melt-water edge round it;
//  - light through needles, light under skin and snow, a soft sheen on cloth;
//  - the same far-ridge shade, sky shade and aerial haze as the snow, so nothing glows in a
//    valley the snow says is already in shadow.
Shader "Mountain/Surface"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        _Metallic ("Metallic", Range(0, 1)) = 0
        [NoScaleOffset][Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 1)
        _DetailSize ("Relief size (m)", Float) = 0.6
        _DetailRelief ("Relief strength", Range(0, 2)) = 0
        _Grain ("Grain stretch (wood)", Range(0, 1)) = 0
        _Variation ("Colour variation", Range(0, 1)) = 0.05
        _RoughVariation ("Gloss variation", Range(0, 1)) = 0.2
        _SnowCover ("Snow on faces turned up", Range(0, 1)) = 0
        _SnowStuck ("Snow stuck to cloth", Range(0, 1)) = 0
        _SnowColor ("Snow colour", Color) = (0.88, 0.91, 0.95, 1)
        _Translucency ("Light through leaves", Range(0, 1)) = 0
        _Scatter ("Light under the surface", Range(0, 1)) = 0
        _ScatterColor ("Scatter colour", Color) = (1, 0.45, 0.35, 1)
        _Sheen ("Cloth sheen", Range(0, 1)) = 0
        _Cavity ("Darker undersides", Range(0, 1)) = 0
        // Scanned surface (Poly Haven CC0 sets, see Textures/Scanned), laid on from three sides
        // like the relief, so it needs no UVs. Set up by ScannedTextures in the editor.
        [Toggle(_SCANNED)] _Scanned ("Scanned surface", Float) = 0
        [NoScaleOffset] _ScanAlbedo ("Scanned albedo", 2D) = "grey" {}
        [NoScaleOffset][Normal] _ScanNormal ("Scanned normal", 2D) = "bump" {}
        [NoScaleOffset] _ScanRough ("Scanned roughness", 2D) = "grey" {}
        _ScanScale ("Scanned tile (m)", Float) = 2
        _ScanStrength ("Scanned strength", Range(0, 1)) = 1
        _ScanAlbedoMean ("Scanned albedo mean (linear)", Vector) = (0.214, 0.214, 0.214, 1)
        _ScanRoughMean ("Scanned roughness mean", Range(0, 1)) = 0.5
        // Needle cards (Blender spruce): the albedo's alpha cuts the twig outline.
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Cut out by alpha", Float) = 0
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        [HideInInspector] _Cull ("Cull", Float) = 2
        // Clothes (_CLOTH): panels, seams, weave and creases, see ClothPanels.hlsl. Cut: which panels, which cloth, creases, printed.
        [Toggle(_CLOTH)] _Cloth ("Sewn cloth", Float) = 0
        _ClothCut ("Cut", Vector) = (0, 0, 0.8, 0)
        _ClothB ("Second cloth", Color) = (0.1, 0.1, 0.1, 1)
        _ClothC ("Third cloth", Color) = (0.9, 0.9, 0.9, 1)
        [NoScaleOffset] _ClothCreases ("Creases", 2D) = "grey" {}
        [HideInInspector] _ClothSway ("Cloth sway", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        // Shared by every pass, so the SRP Batcher sees one material layout.
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _SnowColor;
            half4 _ScatterColor;
            float _DetailSize;
            half _Smoothness;
            half _Metallic;
            half _BumpScale;
            half _DetailRelief;
            half _Grain;
            half _Variation;
            half _RoughVariation;
            half _SnowCover;
            half _SnowStuck;
            half _Translucency;
            half _Scatter;
            half _Sheen;
            half _Cavity;
            half4 _ScanAlbedoMean;
            float _ScanScale;
            half _ScanStrength;
            half _ScanRoughMean;
            half _Scanned;
            half _Cutoff;
            half _Cloth;
            float4 _ClothCut;
            half4 _ClothB;
            half4 _ClothC;
            float4 _ClothSway;      // LooseCloth: where the slack of the clothes swings to (world, metres); w: ripple in the wind
        CBUFFER_END

        /// What clothes carry in their fourth uv set. Anything without one is handed its first uv there instead, as (u, v, 0, 1):
        /// taken for cloth, half of every helmet, bag and wall saw next to no sky. That is told by its last two numbers.
        float4 Folds(float4 uv3) { return uv3.z == 0.0 && uv3.w == 1.0 ? float4(0, 0, 0, 0) : uv3; }

        /// Loose cloth out of its resting place: the same in every pass, or shadow and depth would miss it.
        float3 Swung(float3 positionOS, float3 normalOS, float4 folds)
        {
            folds = Folds(folds);
            float free = folds.y;
            if (folds.x <= 0.001 || free <= 0.004 || dot(_ClothSway, _ClothSway) < 1e-9) return positionOS;
            float t = _Time.y * 17.0;
// By where the point is, not by its place on the pattern: that jumps at every seam, and the two edges of it parted.
            float ripple = sin(t + dot(positionOS, float3(13.0, -19.0, 11.0))) * 0.6 + sin(t * 1.63 + dot(positionOS, float3(-23.0, 9.0, 17.0))) * 0.4;
            return positionOS + TransformWorldToObjectDir(_ClothSway.xyz, false) * free + normalOS * (ripple * _ClothSway.w * free);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _SCANNED
            #pragma shader_feature_local _CLOTH
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            // The snow already takes the screen-space occlusion; without this, cabins, trees and
            // rocks did not, and their corners and undersides stayed flat next to it.
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _MOUNTAIN_DISTANCE_FADE   // on only while DistanceCuller crossfades
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            // Drawn by SnowTextures when the game starts and shared with the snow shader:
            // height in R, its slope along u and v in G and B.
            TEXTURE2D(_SnowDriftMap); SAMPLER(sampler_SnowDriftMap);
            TEXTURE2D(_SnowGrainMap); SAMPLER(sampler_SnowGrainMap);
            #include "TerrainLight.hlsl"
            #include "DistanceFade.hlsl"
            #if defined(_CLOTH)
                #include "ClothPanels.hlsl"
            #endif
            // The warm pools round the village's lamps and windows, drawn once for the snow (WarmSnowLights).
            TEXTURE2D(_VillageLight); SAMPLER(sampler_VillageLight);
            float4 _VillageLightRect;
            float _VillageGroundY;

            #if defined(_SCANNED)
                // One sampler for all three: they tile and filter alike, and the light build has
                // few sampler slots to spare.
                TEXTURE2D(_ScanAlbedo); SAMPLER(sampler_ScanAlbedo);
                TEXTURE2D(_ScanNormal);
                TEXTURE2D(_ScanRough);

                // One side of the scanned box projection. uv is laid so the side's normal map
                // reads the right way round (mirrored sides flipped); the tangent-space normal is
                // whiteout-blended onto the surface normal as seen from that side.
                void ScanSide(float2 uv, float2 dx, float2 dy, half weight,
                              inout half3 albedo, inout half rough, out half3 tangentNormal)
                {
                    albedo += SAMPLE_TEXTURE2D_GRAD(_ScanAlbedo, sampler_ScanAlbedo, uv, dx, dy).rgb * weight;
                    rough += SAMPLE_TEXTURE2D_GRAD(_ScanRough, sampler_ScanAlbedo, uv, dx, dy).r * weight;
                    tangentNormal = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_ScanNormal, sampler_ScanAlbedo, uv, dx, dy));
                }
            #endif

            float _MountainNight;       // set globally by the environment
            float _MountainIndoor;      // 0 out of doors, 1 with the camera inside a building
            float4x4 _MountainRoomToLocal;  // that building's room: world to its own space
            float4 _MountainRoomSize;       // width, height, depth; zero when there is none

            struct SurfaceAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 folds      : TEXCOORD3;  // loose clothes only (LooseCloth): see ClothFolds
                #if defined(_CLOTH)
                    float4 place  : TEXCOORD5;  // where on the garment (ClothesPattern); 4 is Unity's own, for motion
                #endif
                #if defined(_NORMALMAP)
                    float4 tangentOS : TANGENT;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // Instanced woods (TreeInstancer) lay their pattern in the world, like fused scenery,
            // so no two trees of a kind come out alike; it is already world space there.
            #if defined(UNITY_INSTANCING_ENABLED)
                #define PATTERN_TO_WORLD(n, doNormalize) ((doNormalize) ? normalize(n) : (n))
            #else
                #define PATTERN_TO_WORLD(n, doNormalize) TransformObjectToWorldNormal(n, doNormalize)
            #endif

            struct SurfaceVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half   fog        : TEXCOORD3;
                // The pattern is laid in the object's own space, so on a cabin or a
                // helicopter it travels with the thing instead of swimming over it. Fused
                // scenery is stored in world space, so there it is the world.
                float3 positionOS : TEXCOORD4;
                float3 normalOS   : TEXCOORD5;
                #if defined(_NORMALMAP)
                    float4 tangentWS : TEXCOORD6;
                #endif
                float4 folds      : TEXCOORD7;
                #if defined(_CLOTH)
                    float4 place  : TEXCOORD8;
                #endif
            };

            SurfaceVaryings Vert(SurfaceAttributes input)
            {
                SurfaceVaryings o;
                UNITY_SETUP_INSTANCE_ID(input);
                input.positionOS.xyz = Swung(input.positionOS.xyz, input.normalOS, input.folds);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                o.folds = Folds(input.folds);
                #if defined(_CLOTH)
                    o.place = input.place;
                #endif
                o.fog = ComputeFogFactor(p.positionCS.z);
                #if defined(UNITY_INSTANCING_ENABLED)
                    o.positionOS = p.positionWS;
                    o.normalOS = o.normalWS;
                #else
                    o.positionOS = input.positionOS.xyz;
                    o.normalOS = input.normalOS;
                #endif
                #if defined(_NORMALMAP)
                    o.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
                #endif
                return o;
            }

            // One face of the box projection: the grain pattern's slope there, turned into the
            // object's space. A stretch below one draws the pattern out along v, as wood grain.
            float3 ProjectedSlope(float3 p, float3 dpdx, float3 dpdy, float3 alongU, float3 alongV,
                                  float inverseSize, half stretch, inout half height, half weight)
            {
                float2 scale = float2(inverseSize, inverseSize * stretch);
                float2 uv = float2(dot(p, alongU), dot(p, alongV)) * scale;
                float2 dx = float2(dot(dpdx, alongU), dot(dpdx, alongV)) * scale;
                float2 dy = float2(dot(dpdy, alongU), dot(dpdy, alongV)) * scale;
                half4 s = SAMPLE_TEXTURE2D_GRAD(_SnowGrainMap, sampler_SnowGrainMap, uv, dx, dy);
                height += s.r * weight;
                half2 g = (s.gb - 0.5h) * 2.0h;
                return (alongU * g.x + alongV * (g.y * stretch)) * weight;
            }

            half4 Frag(SurfaceVaryings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                DistanceFade(i.positionCS);     // near/far woods crossfading (DistanceCuller)
                float3 baseN = normalize(i.normalWS);
                // Drawn from both sides (open collars, cuffs, roof undersides, needle cards): a
                // face seen from behind is lit as the inside it is, not as a hole or a mirror.
                baseN = IS_FRONT_VFACE(face, baseN, -baseN);
                float3 toEye = GetCameraPositionWS() - i.positionWS;
                float distanceToEye = length(toEye);
                float3 viewDir = toEye / max(distanceToEye, 1e-4);
                half night = saturate((half)_MountainNight);

                half4 albedoAlpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                #if defined(_ALPHATEST_ON)
                    clip(albedoAlpha.a - _Cutoff);
                #endif
                half3 albedo = albedoAlpha.rgb * _BaseColor.rgb;
                float3 normal = baseN;
                #if defined(_NORMALMAP)
                    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    float3 bitangent = i.tangentWS.w * cross(baseN, i.tangentWS.xyz);
                    normal = normalize(TransformTangentToWorld(normalTS, half3x3(i.tangentWS.xyz, bitangent, baseN)));
                #endif

                // Clothes hung in Blender bring how much sky each place sees, folds and all.
                bool worn = i.folds.x > 0.001;
                half foldShade = worn ? saturate((half)i.folds.x) : 1.0h;
                if (worn) albedo *= lerp(0.72h, 1.0h, foldShade) * lerp(1.0h, (half)max(1.0, i.folds.x), 0.6h);
                half clothGloss = 0.0h, clothDark = 1.0h;
                #if defined(_CLOTH)
                    if (worn) SewnCloth(i.positionWS, baseN, i.folds.zw, i.place, distanceToEye, albedo, normal, clothGloss, clothDark);
                #endif

                // Patches a few metres across: no two boards, stones or trees quite alike.
                float3 p = i.positionOS;
                // On clothes the weave is laid out on the pattern: it stays in the cloth when the body moves.
                if (worn) p = float3(i.folds.zw, 0.0);
                half4 broad = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, p.xz * (1.0 / 11.0));
                half patch = broad.r - 0.5h;
                half hue = saturate(0.5h + (broad.g - 0.5h) * 2.0h);
                albedo *= 1.0h + patch * _Variation * 1.6h;
                albedo *= lerp(half3(1.0h, 1.0h, 1.0h), lerp(half3(0.93h, 1.0h, 1.07h), half3(1.08h, 1.02h, 0.88h), hue), _Variation);

                // Fine relief, close up only. The derivatives are taken outside the branch so
                // the texture reads inside it stay legal everywhere.
                #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                    const float reliefReach = 30.0;
                #else
                    const float reliefReach = 60.0;
                #endif
                half relief = saturate((half)(1.0 - distanceToEye / reliefReach)) * _DetailRelief;
                float3 dpdx = ddx(p), dpdy = ddy(p);
                half height = 0.5h;
                if (relief > 0.001h)
                {
                    float3 nOS = worn ? float3(0, 0, 1) : normalize(i.normalOS);
                    float3 w = nOS * nOS;
                    w *= w;
                    w /= max(w.x + w.y + w.z, 1e-4);
                    float inverseSize = 1.0 / max(_DetailSize, 0.01);
                    half stretch = lerp(1.0h, 0.12h, _Grain);
                    half h = 0.0h;
                    float3 slope;
                    #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                        // The light build reads only the face the surface turns most toward.
                        float3 alongU = float3(0, 0, 1), alongV = float3(0, 1, 0);
                        if (w.y >= w.x && w.y >= w.z) alongV = float3(1, 0, 0);
                        else if (w.z > w.x) alongU = float3(1, 0, 0);
                        slope = ProjectedSlope(p, dpdx, dpdy, alongU, alongV, inverseSize, stretch, h, 1.0h);
                    #else
                        // Sides with the grain running up them; tops with it running along x.
                        slope = ProjectedSlope(p, dpdx, dpdy, float3(0, 0, 1), float3(0, 1, 0), inverseSize, stretch, h, (half)w.x);
                        slope += ProjectedSlope(p, dpdx, dpdy, float3(1, 0, 0), float3(0, 1, 0), inverseSize, stretch, h, (half)w.z);
                        slope += ProjectedSlope(p, dpdx, dpdy, float3(0, 0, 1), float3(1, 0, 0), inverseSize, stretch, h, (half)w.y);
                    #endif
                    height = lerp(0.5h, h, saturate(relief * 4.0h));
                    float3 slopeWS;
                    if (worn)
                    {
                        // The pattern's two directions as they lie on the cloth here.
                        float3 px = ddx(i.positionWS), py = ddy(i.positionWS);
                        float2 ux = dpdx.xy, uy = dpdy.xy;
                        float det = ux.x * uy.y - ux.y * uy.x;
                        float3 alongU = (px * uy.y - py * ux.y) * sign(det), alongV = (py * ux.x - px * uy.x) * sign(det);
                        slopeWS = normalize(alongU + 1e-9) * slope.x + normalize(alongV + 1e-9) * slope.y;
                    }
                    else slopeWS = PATTERN_TO_WORLD(slope, false);
                    slopeWS -= normal * dot(normal, slopeWS);       // keep it along the surface
                    normal = normalize(normal - slopeWS * (relief * 0.5));
                }

                half smoothness = _Smoothness + clothGloss + (height - 0.5h) * _RoughVariation * 0.6h + patch * _RoughVariation * 0.4h;

                // Scanned surface: the real thing's colour, relief and gloss up close, around the
                // material's own colour and gloss (so builders and runtime dyes still rule), fading
                // out with distance where it would only shimmer.
                #if defined(_SCANNED)
                {
                    #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                        const float scanNear = 24.0, scanFar = 54.0;
                    #else
                        const float scanNear = 40.0, scanFar = 90.0;
                    #endif
                    half scanW = saturate((half)((scanFar - distanceToEye) / (scanFar - scanNear))) * _ScanStrength;
                    if (scanW > 0.001h)
                    {
                        float3 nOS = normalize(i.normalOS);
                        float inv = 1.0 / max(_ScanScale, 0.01);
                        float3 sp = p * inv, sdx = dpdx * inv, sdy = dpdy * inv;
                        float3 axisSign = step(0.0, nOS) * 2.0 - 1.0;
                        half3 scanAlbedo = 0.0h;
                        half scanRough = 0.0h;
                        float3 scanN;
                        #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                            // The light build reads only the side the surface faces most.
                            float3 an = abs(nOS);
                            half3 tn;
                            if (an.x >= an.y && an.x >= an.z)
                            {
                                ScanSide(float2(sp.z * axisSign.x, sp.y), float2(sdx.z * axisSign.x, sdx.y), float2(sdy.z * axisSign.x, sdy.y), 1.0h, scanAlbedo, scanRough, tn);
                                scanN = float3(abs(tn.z) * nOS.x, tn.y + nOS.y, tn.x * axisSign.x + nOS.z);
                            }
                            else if (an.y >= an.z)
                            {
                                ScanSide(float2(sp.x * axisSign.y, sp.z), float2(sdx.x * axisSign.y, sdx.z), float2(sdy.x * axisSign.y, sdy.z), 1.0h, scanAlbedo, scanRough, tn);
                                scanN = float3(tn.x * axisSign.y + nOS.x, abs(tn.z) * nOS.y, tn.y + nOS.z);
                            }
                            else
                            {
                                ScanSide(float2(-sp.x * axisSign.z, sp.y), float2(-sdx.x * axisSign.z, sdx.y), float2(-sdy.x * axisSign.z, sdy.y), 1.0h, scanAlbedo, scanRough, tn);
                                scanN = float3(-tn.x * axisSign.z + nOS.x, tn.y + nOS.y, abs(tn.z) * nOS.z);
                            }
                        #else
                            float3 bw = nOS * nOS;
                            bw *= bw;
                            bw /= max(bw.x + bw.y + bw.z, 1e-4);
                            half3 tnX, tnY, tnZ;
                            ScanSide(float2(sp.z * axisSign.x, sp.y), float2(sdx.z * axisSign.x, sdx.y), float2(sdy.z * axisSign.x, sdy.y), (half)bw.x, scanAlbedo, scanRough, tnX);
                            ScanSide(float2(sp.x * axisSign.y, sp.z), float2(sdx.x * axisSign.y, sdx.z), float2(sdy.x * axisSign.y, sdy.z), (half)bw.y, scanAlbedo, scanRough, tnY);
                            ScanSide(float2(-sp.x * axisSign.z, sp.y), float2(-sdx.x * axisSign.z, sdx.y), float2(-sdy.x * axisSign.z, sdy.y), (half)bw.z, scanAlbedo, scanRough, tnZ);
                            // Whiteout blend per side, each put back into object space.
                            float3 nx = float3(abs(tnX.z) * nOS.x, tnX.y + nOS.y, tnX.x * axisSign.x + nOS.z);
                            float3 ny = float3(tnY.x * axisSign.y + nOS.x, abs(tnY.z) * nOS.y, tnY.y + nOS.z);
                            float3 nz = float3(-tnZ.x * axisSign.z + nOS.x, tnZ.y + nOS.y, abs(tnZ.z) * nOS.z);
                            scanN = nx * bw.x + ny * bw.y + nz * bw.z;
                        #endif
                        // Its tilt from the plain surface, added onto whatever relief is there already.
                        float3 scanNWS = PATTERN_TO_WORLD(scanN, true);       // normalised
                        normal = normalize(normal + (scanNWS - baseN) * (float)scanW);

                        half3 ratio = scanAlbedo / max(_ScanAlbedoMean.rgb, 0.02h);
                        albedo *= lerp(half3(1.0h, 1.0h, 1.0h), min(ratio, 2.5h), scanW);
                        smoothness += (_ScanRoughMean - scanRough) * scanW;
                        // Its hollows see less sky, as the grain's do.
                        height = lerp(height, saturate(0.5h - (_ScanAlbedoMean.g - scanAlbedo.g) * 0.8h), scanW * 0.5h);
                    }
                }
                #endif
                half metallic = _Metallic;
                // Hollows in the grain see less sky; so do undersides and the inside of a crown.
                half occlusion = saturate(1.0h - (0.5h - height) * relief * 0.6h);
                occlusion *= lerp(1.0h, 0.35h + 0.65h * saturate((half)baseN.y * 0.5h + 0.5h), _Cavity);
                occlusion *= foldShade;

                // Snow lies where the face turns up enough, in drifts rather than a straight line,
                // and thins naturally on sun-baked south-facing rock faces (midday winter sun ~ (+0.766, -0.643)).
                half snow = 0.0h;
                if (_SnowCover > 0.001h)
                {
                    half threshold = lerp(1.02h, 0.3h, _SnowCover);
                    half southThin = saturate((half)dot(baseN.xz, float2(0.766, -0.643))) * (1.0h - saturate((half)baseN.y * 1.15h)) * 0.28h;
                    half lie = (half)baseN.y + patch * 0.45h + (height - 0.5h) * 0.25h - threshold - southThin;
                    snow = smoothstep(0.0h, 0.1h, lie);
                    // Melt-water darkens the wood or stone just past the snow's edge.
                    half wet = saturate(1.0h - abs(lie + 0.06h) * 20.0h) * (1.0h - snow);
                    albedo *= 1.0h - wet * 0.3h;
                    // Damp, not glazed: a bright wet line along every snow edge read as a white streak.
                    smoothness = lerp(smoothness, max(smoothness, 0.42h), wet);

                    float3 snowNormal = normalize(baseN + float3(0.5 - broad.g, 0.0, 0.5 - broad.b) * 0.25);
                    normal = normalize(lerp(normal, snowNormal, (float)snow));
                    albedo = lerp(albedo, _SnowColor.rgb * (1.0h + patch * 0.06h), snow);
                    smoothness = lerp(smoothness, 0.3h, snow);
                    metallic = lerp(metallic, 0.0h, snow);
                    occlusion = lerp(occlusion, 1.0h, snow);
                }

                // Snow beaten into cloth by a fall: clumps and crumbs held by the weave, so they stay on their
                // place on the garment however it turns, get smaller as they drop off, and leave a fine dust round them.
                if (_SnowStuck > 0.001h)
                {
                    half big = SAMPLE_TEXTURE2D(_SnowDriftMap, sampler_SnowDriftMap, i.uv * 3.1).r;
                    half mid = SAMPLE_TEXTURE2D(_SnowGrainMap, sampler_SnowGrainMap, i.uv * 4.3 + 0.37).r;
                    half fine = SAMPLE_TEXTURE2D(_SnowGrainMap, sampler_SnowGrainMap, i.uv * 15.0).r;
                    half lump = big * 0.5h + mid * 0.34h + fine * 0.16h + (half)baseN.y * 0.04h;
                    half edge = lerp(0.74h, 0.43h, _SnowStuck);
                    half stuck = smoothstep(edge, edge + 0.045h, lump);
                    half dust = smoothstep(edge - 0.13h, edge + 0.03h, lump) * (0.35h + 0.65h * fine) * 0.5h;
                    // The clump stands off the cloth: its sides catch the light.
                    float rise = smoothstep(edge, edge + 0.12h, lump) * 0.006 * saturate(1.0 - distanceToEye / 12.0);
                    float3 px = ddx(i.positionWS), py = ddy(i.positionWS);
                    float3 r1 = cross(py, baseN), r2 = cross(baseN, px);
                    float det = dot(px, r1);
                    float3 grad = sign(det) * (ddx(rise) * r1 + ddy(rise) * r2);
                    normal = normalize(lerp(normal, normalize(abs(det) * baseN - grad + baseN * 1e-9), (float)stuck * 0.85));
                    half3 white = _SnowColor.rgb * (0.86h + 0.16h * fine);
                    albedo = lerp(albedo, white, max(stuck * 0.96h, dust));
                    smoothness = lerp(smoothness, 0.18h, max(stuck, dust));
                    metallic *= 1.0h - stuck;
                    occlusion *= 1.0h - 0.35h * saturate(1.0h - abs(lump - edge + 0.02h) * 28.0h);
                }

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
                half3 sky = SampleSH(normal);
                // Skin keeps its own warmth in the shade: the blood under it answers the blue of the sky, and the
                // snow in front of a face throws the day's white back at it. Blue as it came, faces looked ill.
                half warmSkin = saturate(_Scatter * (_ScatterColor.r - _ScatterColor.b) * 2.0h);
                sky = lerp(sky, dot(sky, half3(0.3h, 0.5h, 0.2h)) * half3(1.16h, 0.99h, 0.90h), warmSkin);
                inputData.bakedGI = sky * TerrainSkyShade(terrain.y);

                // Specular anti-aliasing: where the normal turns a lot within one pixel (small
                // round parts, edges, anything a way off) a sharp highlight can only show as
                // white specks that flicker. Widen it to what the pixel really covers instead.
                {
                    float3 dU = ddx(normal), dV = ddy(normal);
                    float variance = 0.25 * (dot(dU, dU) + dot(dV, dV));
                    float kernel = min(2.0 * variance, 0.18);
                    float rough = 1.0 - saturate((float)smoothness);
                    float r2 = rough * rough;
                    float filtered = sqrt(sqrt(saturate(r2 * r2 + kernel)));
                    smoothness = (half)(1.0 - filtered);
                    // Nothing out here but glass is a mirror: paint, metal and wood all have some grain.
                    smoothness = min(smoothness, _Smoothness >= 0.9h ? 1.0h : 0.82h);
                }

                SurfaceData surface = (SurfaceData)0;
                // Nothing is blacker than coal: black rubber, plastic and cloth still send back some 3 % of the light,
                // enough to show their shape. Paint mixed darker than that looked like holes cut in the picture.
                half deep = saturate(1.0h - dot(albedo, half3(0.3h, 0.5h, 0.2h)) * 22.0h) * (1.0h - metallic);
                albedo += deep * half3(0.026h, 0.027h, 0.029h);
                surface.albedo = saturate(albedo);
                surface.metallic = metallic;
                surface.smoothness = saturate(smoothness);
                surface.occlusion = occlusion;
                surface.alpha = 1;
                #if defined(_EMISSION)
                    surface.emission = _EmissionColor.rgb;
                #endif

                // URP's own PBR, written out so the sun's shadow is read once and shared with
                // the extra terms below, and so the far ridges' shade can dim the sun.
                BRDFData brdf;
                InitializeBRDFData(surface, brdf);
                bool glass = _Smoothness >= 0.9h;
                // The sky in a reflection does not come back as strongly as a mirror's at a glancing
                // angle off paint, wood or cloth: full-strength it ringed every edge in white.
                if (!glass) brdf.grazingTerm = lerp(brdf.reflectivity, brdf.grazingTerm, 0.45h);
                // The sun is a disc in a hazy sky, not a point: its glint on anything but glass
                // spreads wider and softer than a perfect highlight would.
                BRDFData sunBrdf = brdf;
                if (!glass)
                {
                    SurfaceData broad = surface;
                    broad.smoothness = min(surface.smoothness * 0.85h, 0.7h);
                    InitializeBRDFData(broad, sunBrdf);
                }
                const BRDFData noCoat = (BRDFData)0;
                // Indoors there is no sky to see in a table top or a brass rail, only a dim warm
                // room: the sky's reflection (there are no reflection probes) is mostly taken out.
                half indoor = saturate((half)_MountainIndoor);
                BRDFData giBrdf = brdf;
                if (!glass)
                {
                    giBrdf.specular *= 1.0h - 0.75h * indoor;
                    giBrdf.grazingTerm *= 1.0h - 0.8h * indoor;
                }
                half4 shadowMask = CalculateShadowMask(inputData);
                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surface);
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);
                MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);
                mainLight.distanceAttenuation *= terrain.x;
                // Inside the room the camera is in, no sun: its shadow map is too coarse to keep it
                // out through walls and roof, and it lit patches of tables and people glaring white.
                if (_MountainRoomSize.x > 0.0)
                {
                    float3 roomPoint = mul(_MountainRoomToLocal, float4(i.positionWS, 1.0)).xyz;
                    // 15 cm over the room's box takes in the walls' and ceiling's inner faces
                    // (the walls are 30 cm thick, so their outer faces stay out of it).
                    bool inRoom = abs(roomPoint.x) < _MountainRoomSize.x * 0.5 + 0.15 && abs(roomPoint.z) < _MountainRoomSize.z * 0.5 + 0.15
                                  && roomPoint.y > -1.0 && roomPoint.y < _MountainRoomSize.y + 0.15;
                    if (inRoom) mainLight.distanceAttenuation = 0.0h;
                }

                // Sunlit snow throws most of the day's light back up: it fills undersides, boots and the shaded side of
                // everything standing on it. Without it dark parts sank to flat black and lost their shape.
                half below = 0.5h - 0.5h * (half)normal.y;
                half litSnow = saturate((half)mainLight.direction.y) * terrain.x * lerp(0.6h, 1.0h, mainLight.shadowAttenuation);
                inputData.bakedGI += mainLight.color * half3(0.97h, 0.99h, 1.0h) * (0.72h * below * litSnow * (1.0h - indoor));

                half3 colour = GlobalIllumination(giBrdf, noCoat, 0.0, inputData.bakedGI, aoFactor.indirectAmbientOcclusion,
                                                  inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS,
                                                  inputData.normalizedScreenSpaceUV);
                colour += LightingPhysicallyBased(sunBrdf, mainLight, inputData.normalWS, inputData.viewDirectionWS);

                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
                        colour += LightingPhysicallyBased(sunBrdf, light, inputData.normalWS, inputData.viewDirectionWS);
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
                        colour += LightingPhysicallyBased(sunBrdf, light, inputData.normalWS, inputData.viewDirectionWS);
                    LIGHT_LOOP_END
                #endif
                colour += surface.emission;

                // Street lamps and lit windows: the same light the snow at their feet gets, on what stands
                // in it, less the higher up it is, and less on what is turned to the sky.
                half warmTime = max(saturate((half)_MountainNight), saturate((half)_TerrainSunMix.z * 0.58h));
                if (warmTime > 0.01h && _VillageLightRect.z > 0.0)
                {
                    float2 vUV = (i.positionWS.xz + baseN.xz * 1.2 - _VillageLightRect.xy) * _VillageLightRect.zw;
                    float above = i.positionWS.y - _VillageGroundY;
                    if (all(vUV > 0.0) && all(vUV < 1.0) && above > -1.5 && above < 8.0)
                    {
                        half2 warm = SAMPLE_TEXTURE2D_LOD(_VillageLight, sampler_VillageLight, vUV, 0).rg;
                        half reach = saturate(1.0h - (half)max(above - 2.5, 0.0) / 5.5h);
                        half turned = 0.75h + 0.25h * (half)(above < 0.6 ? 1.0 : -normal.y);
                        colour += surface.albedo * occlusion * (reach * turned * (1.0h - indoor))
                                  * (half3(1.06h, 0.72h, 0.34h) * (warm.r * saturate((half)_MountainNight) * 0.34h) + half3(1.12h, 0.66h, 0.28h) * (warm.g * warmTime * 0.28h));
                    }
                }

                half3 sunLight = mainLight.color * (mainLight.shadowAttenuation * mainLight.distanceAttenuation);
                half nDotL = (half)dot(normal, mainLight.direction);
                half3 albedoNow = surface.albedo;

                // Skin, ice and snow: light goes in, spreads and comes out a little past where
                // the sun stops reaching, tinted by what it went through.
                half scatter = max(_Scatter * (1.0h - snow), snow * 0.3h);
                if (scatter > 0.001h)
                {
                    half wrap = saturate((nDotL + 0.5h) / 1.5h) - saturate(nDotL);
                    half3 tint = lerp(_ScatterColor.rgb, half3(0.55h, 0.75h, 1.0h), snow);
                    colour += albedoNow * tint * sunLight * (wrap * scatter * 0.6h);
                }

                // Needles glow when seen against the sun; a crown's own shadow only dims them.
                if (_Translucency > 0.001h)
                {
                    half through = pow(max((half)saturate(dot(viewDir, -mainLight.direction)), 1e-4h), 4.0h) * 0.9h
                                 + saturate(-nDotL) * 0.25h;
                    half lit = lerp(0.35h, 1.0h, mainLight.shadowAttenuation) * mainLight.distanceAttenuation;
                    colour += albedoNow * half3(1.1h, 1.35h, 0.6h) * mainLight.color
                              * (through * lit * _Translucency * (1.0h - snow) * (1.0h - night * 0.8h));
                }

                // Cloth: fibres catch light at a grazing angle, a soft rim round the shape.
                if (_Sheen > 0.001h)
                {
                    // Only on faces turned toward the eye. A normal turned away (the edge of a strap,
                    // a fold, a low-poly silhouette) used to count as the most grazing of all and lit
                    // up in full: jagged white lines and specks over every jacket and pair of skis.
                    half facing = (half)dot(normal, viewDir);
                    half rim = pow(max(1.0h - saturate(facing), 1e-4h), 4.0h) * smoothstep(0.0h, 0.25h, facing);
                    colour += albedoNow * (sky * occlusion * 0.5h + sunLight * saturate(nDotL))
                              * (rim * _Sheen * 0.35h * (1.0h - snow));
                }

                // The same gentle aerial perspective as the snow before the fog proper.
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex SwungShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma shader_feature_local _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            Varyings SwungShadowPassVertex(Attributes input, float4 folds : TEXCOORD3)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                input.positionOS.xyz = Swung(input.positionOS.xyz, input.normalOS, folds);
                return ShadowPassVertex(input);
            }
            ENDHLSL
        }

        // How each thing moved since the last frame. Without it the temporal upscale took a rider for standing still
        // and smeared them as soon as the camera moved along fast.
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull [_Cull]
            HLSLPROGRAM
            #pragma shader_feature_local _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex SwungDepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            Varyings SwungDepthOnlyVertex(Attributes input, float3 normalOS : NORMAL, float4 folds : TEXCOORD3)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                input.position.xyz = Swung(input.position.xyz, normalOS, folds);
                return DepthOnlyVertex(input);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex SwungDepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma shader_feature_local _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            Varyings SwungDepthNormalsVertex(Attributes input, float4 folds : TEXCOORD3)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                input.positionOS.xyz = Swung(input.positionOS.xyz, input.normal, folds);
                return DepthNormalsVertex(input);
            }
            ENDHLSL
        }
    }
    // Fallback for graphics cards without the features above.
    FallBack "Universal Render Pipeline/Lit"
}
