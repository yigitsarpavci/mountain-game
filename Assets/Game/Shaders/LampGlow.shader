// A floodlight's lens: dull by day, bright enough to bloom at night.
Shader "Mountain/LampGlow"
{
    Properties
    {
        _DayColor ("By day", Color) = (0.75, 0.76, 0.72, 1)
        [HDR] _NightColor ("At night", Color) = (6, 4.8, 3, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DayColor, _NightColor;
            CBUFFER_END
            float _MountainNight;

            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 colour = lerp(_DayColor.rgb, _NightColor.rgb, _MountainNight);
                return half4(MixFog(colour, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
