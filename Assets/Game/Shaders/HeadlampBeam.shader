// Volumetric head-torch cone at night: soft Fresnel-feathered additive beam with
// inverse-distance falloff, near-camera fade, and subtle cold-air / falling-snow haze.
Shader "Mountain/HeadlampBeam"
{
    Properties
    {
        _BeamColor ("Beam colour", Color) = (0.92, 0.95, 1.0, 1)
        _Intensity ("Intensity", Range(0, 2)) = 0.25
        _HazeDensity ("Air haze density", Range(0, 2)) = 0.65
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                float _Intensity;
                float _HazeDensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                return o;
            }

            float Hash2(float2 p)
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
                return lerp(lerp(Hash2(i), Hash2(i + float2(1.0, 0.0)), u.x),
                            lerp(Hash2(i + float2(0.0, 1.0)), Hash2(i + float2(1.0, 1.0)), u.x), u.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (_Intensity <= 0.001) discard;

                float3 viewVec = GetCameraPositionWS() - i.positionWS;
                float camDist = length(viewVec);
                float3 viewDir = viewVec / max(camDist, 1e-4);

                // Smooth Fresnel edge feathering so the cone never reads as hard geometry.
                float fresnel = pow(saturate(abs(dot(normalize(i.normalWS), viewDir))), 1.75);

                // Longitudinal falloff: bright near the headlamp lens, fading smoothly to zero at tip.
                float along = saturate(i.uv.y);
                float startFade = smoothstep(0.0, 0.06, along);
                float endFade = pow(1.0 - along, 1.85);

                // Avoid blocking first-person / close camera angles.
                float camFade = smoothstep(0.45, 1.8, camDist);

                // Subtle swirling snow-mote / mist filaments inside the beam.
                float2 hazeUV = float2(i.uv.x * 5.0 + _Time.y * 0.18, along * 3.5 - _Time.y * 0.45);
                float haze = lerp(0.82, 1.18, Noise2(hazeUV));

                half alpha = (half)(fresnel * startFade * endFade * camFade * haze * _Intensity * (0.45 + 0.55 * _HazeDensity));
                return half4(_BeamColor.rgb * alpha, 1.0h);
            }
            ENDHLSL
        }
    }
}
