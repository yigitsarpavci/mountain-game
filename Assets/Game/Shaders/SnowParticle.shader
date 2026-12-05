// Lightweight volumetric snow particle shader: per-vertex alpine hemisphere lighting,
// sun forward-scattering lift, soft self-shaded procedural sprite volume, night floodlight
// pickup and fog integration. Zero shadow-map taps so it stays fast on WebGL 2.
Shader "Mountain/SnowParticle"
{
    Properties
    {
        _BaseMap ("Sprite", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (0.97, 0.985, 1, 1)
        [NoScaleOffset] _PisteLight ("Floodlight map", 2D) = "black" {}
        _PisteLightRect ("Floodlight map: corner, one over size", Vector) = (-768, -768, 0.00065, 0.00065)
        _LampColor ("Floodlight colour", Color) = (1, 0.86, 0.62, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
            TEXTURE2D(_PisteLight); SAMPLER(sampler_PisteLight);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _PisteLightRect;
                half4 _LampColor;
            CBUFFER_END

            float _MountainNight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : TEXCOORD1;
                half3  litTop     : TEXCOORD2;
                half3  litBottom  : TEXCOORD3;
                float2 worldXZ    : TEXCOORD4;
                half   fog        : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                o.color = input.color;
                o.worldXZ = p.positionWS.xz;
                o.fog = ComputeFogFactor(p.positionCS.z);

                half nightMask = 1.0h - saturate((half)_MountainNight);
                Light sun = GetMainLight();
                float3 viewDir = GetWorldSpaceNormalizeViewDir(p.positionWS);
                half forwardScatter = pow(max((half)saturate(dot(-viewDir, sun.direction)), 1e-4h), 3.0h);

                half3 skyAmb = SampleSH(float3(0.0, 1.0, 0.0));
                half3 gndAmb = SampleSH(float3(0.0, -1.0, 0.0));
                half3 coolShadow = lerp(half3(1.0h, 1.0h, 1.0h), half3(0.84h, 0.93h, 1.12h), nightMask * 0.7h);

                half3 direct = sun.color * (0.72h + 0.42h * forwardScatter) * nightMask;
                o.litTop = (skyAmb * 0.95h + direct) * _BaseColor.rgb;
                o.litBottom = (lerp(gndAmb, skyAmb, 0.45h) * coolShadow + direct * 0.38h) * _BaseColor.rgb;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 sprite = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half alpha = sprite.a * i.color.a * _BaseColor.a;
                if (alpha < 0.005h) discard;

                // Sprite R carries top-to-bottom 3D puff shading in [0.72, 1.0] (also safe on unlit fallback).
                half topBlend = saturate((sprite.r - 0.72h) / 0.28h);
                half3 colour = lerp(i.litBottom, i.litTop, topBlend) * i.color.rgb;

                if (_MountainNight > 0.01)
                {
                    float2 mapUV = (i.worldXZ - _PisteLightRect.xy) * _PisteLightRect.zw;
                    half lamps = SAMPLE_TEXTURE2D(_PisteLight, sampler_PisteLight, mapUV).r;
                    colour += _LampColor.rgb * (lamps * (half)_MountainNight * 0.85h) * i.color.rgb;
                }

                colour = MixFog(colour, i.fog);
                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }
}
