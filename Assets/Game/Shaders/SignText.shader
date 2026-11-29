// Lettering on signs: paint, lit like everything else, so it dims at dusk and never glows.
// (Unity's built-in text shader also draws through walls; this one doesn't.)
Shader "Mountain/SignText"
{
    Properties
    {
        _MainTex ("Font", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _MountainNight;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; half fog : TEXCOORD1; float3 normalWS : TEXCOORD2; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.colour = i.colour;
                // A TextMesh faces its local -z.
                o.normalWS = TransformObjectToWorldNormal(float3(0, 0, -1));
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.colour.a;
                float3 normal = normalize(i.normalWS);
                Light sun = GetMainLight();
                half3 light = SampleSH(normal) + sun.color * saturate(dot(normal, sun.direction)) * 0.55;
                // At night a little spill from the floodlights keeps signs readable.
                light += half3(0.16, 0.14, 0.11) * _MountainNight;
                half3 colour = i.colour.rgb * min(light, 0.95);
                return half4(MixFog(colour, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
