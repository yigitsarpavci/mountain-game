// Snow: lit like any URP surface, plus small-scale relief, glitter in the sun, and the
// light of the piste floodlights read from a texture, so hundreds of lamps cost one sample.
Shader "Mountain/Snow"
{
    Properties
    {
        _BaseMap ("Detail", 2D) = "white" {}
        _BaseColor ("Colour", Color) = (0.92, 0.95, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.22
        _Relief ("Relief", Range(0, 6)) = 2.2
        _Glitter ("Glitter", Range(0, 4)) = 1.4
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
            TEXTURE2D(_PisteLight); SAMPLER(sampler_PisteLight);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Smoothness;
                half _Relief;
                half _Glitter;
                float _PisteLightArea;
                half4 _LampColor;
            CBUFFER_END

            float _MountainNight;       // set globally by the environment

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 groom : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
                float2 groom : TEXCOORD4;       // x: metres to the side of the run's middle, y: how groomed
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

            half Height(float2 uv) { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).r; }

            half4 Frag(Varyings i) : SV_Target
            {
                // Two scales of the same pattern hide the repetition.
                half3 near = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half3 far = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * 0.137 + 0.31).rgb;
                half3 albedo = _BaseColor.rgb * lerp(near, near * far * 1.06, 0.55);

                // Relief from the slope of the pattern (skipped on flat tracks or far snow).
                float distanceToEye = length(GetCameraPositionWS() - i.positionWS);
                float closeness = saturate(1 - distanceToEye / 140);
                half groomed = saturate(i.groom.y);
                float3 normal = normalize(i.normalWS);
                if (_Relief > 0.001 && closeness > 0.001)
                {
                    const float e = 0.004;
                    float h = Height(i.uv);
                    float2 slope = float2(Height(i.uv + float2(e, 0)) - h, Height(i.uv + float2(0, e)) - h);
                    normal = normalize(i.normalWS + float3(-slope.x, 0, -slope.y) * _Relief * closeness * (1 - 0.75 * groomed));
                }
                albedo = lerp(albedo, _BaseColor.rgb * 1.015, groomed * 0.5);
                // The piste machine's corduroy: fine ridges running the way of the run. They fade
                // out before they grow too fine on screen to draw cleanly.
                float ridge = i.groom.x * (6.2831853 / 0.17);
                float tooFine = saturate(1.6 - fwidth(ridge) * 0.9);
                albedo *= 1 + sin(ridge) * 0.055 * groomed * tooFine * saturate(1 - distanceToEye / 55);

                InputData data = (InputData)0;
                data.positionWS = i.positionWS;
                data.positionCS = i.positionCS;
                data.normalWS = normal;
                data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                data.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                data.fogCoord = i.fog;
                data.bakedGI = SampleSH(normal);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = _Smoothness;
                surface.occlusion = 1;
                surface.alpha = 1;

                // Floodlit piste at night.
                float2 mapUV = i.positionWS.xz / (_PisteLightArea * 2) + 0.5;
                half lamps = SAMPLE_TEXTURE2D(_PisteLight, sampler_PisteLight, mapUV).r;
                surface.emission = albedo * _LampColor.rgb * (lamps * _MountainNight * 0.95);

                // Glitter: only close to the eye where grains are visible (avoids double shadow sample on >85% of pixels).
                if (_Glitter > 0.001 && distanceToEye < 45.0)
                {
                    Light sun = GetMainLight(data.shadowCoord);
                    float2 cell = floor(i.positionWS.xz * 22);
                    float3 facet = normalize(float3(Hash(cell) - 0.5, 0.55, Hash(cell + 17.3) - 0.5));
                    float flash = pow(max(saturate(dot(reflect(-sun.direction, facet), data.viewDirectionWS)), 1e-4), 90.0);
                    // Each grain is a small round point in its cell, not the whole square.
                    float grain = saturate(1.0 - length(frac(i.positionWS.xz * 22) - 0.5) * 3.2);
                    float rare = step(0.93, Hash(cell + 5.1)) * grain * 1.6;
                    surface.emission += sun.color * (flash * rare * _Glitter * sun.shadowAttenuation * saturate(1 - distanceToEye / 45));
                }

                half4 colour = UniversalFragmentPBR(data, surface);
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
